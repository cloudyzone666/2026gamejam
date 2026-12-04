using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace CardCards.Battle
{
    public enum BattlePhase { PlayerTurn, SelectingTarget, Resolving, EnemyTurn, Victory, Defeat, Preparation, Reorganizing }

    public sealed class BattleController : MonoBehaviour
    {
        [SerializeField] private BattleDefinition definition;
        [SerializeField] private BattleView view;
        [SerializeField, Min(0f)] private float enemyActionDelay = 0.5f;

        private readonly List<BattleUnitState> allies = new List<BattleUnitState>();
        private readonly List<BattleUnitState> enemies = new List<BattleUnitState>();
        private readonly List<string> recentLogs = new List<string>();
        private readonly List<BattleUnitState> chosenTargets = new List<BattleUnitState>();
        private Coroutine enemyTurnRoutine;
        private int enemyCursor;
        private bool battleInitialized;
        private bool externalEquipmentPermission;
        private int actionPoints;
        private int battleActionCapacity = 2;
        private bool hasReorganized;
        private BattleActionKind pendingAction;
        private BattleActionPlan pendingPlan;
        private int wheelSeed = 1;
        private string wheelNodeId = string.Empty;
        private uint wheelRandomState;
        private bool wheelContextCommitted;
        private float wheelElapsed;

        public event Action<BattlePhase> BattleEnded;
        public event Action BattleStarting;
        public event Action PartyChanged;
        public bool IsInitialized => battleInitialized;
        public bool IsSuspended { get; private set; }
        public bool IsPresenting => view != null && view.IsTransitionPlaying;
        public bool IsWheelSpinning { get; private set; }
        public bool WheelUsed { get; private set; }
        public BattleWheelResult WheelResult { get; private set; }
        public float WheelProgress => Mathf.Clamp01(wheelElapsed / BattleWheelRules.SpinDuration);
        public string WheelMessage { get; private set; } = string.Empty;
        public bool DarkWhisperActive { get; private set; }

        public BattlePhase Phase { get; private set; } = BattlePhase.Resolving;
        public int TurnNumber { get; private set; }
        public int ActionPoints
        {
            get => Mathf.Min(actionPoints, MaxActionPoints);
            private set => actionPoints = Mathf.Clamp(value, 0, MaxActionPoints);
        }
        public int MaxActionPoints => battleActionCapacity;
        // List order is the formation. Dead units remain identifiable and do not occupy a living rank.
        public IReadOnlyList<BattleUnitState> Allies => allies;
        public IReadOnlyList<BattleUnitState> Enemies => enemies;
        public BattleUnitState SelectedAlly { get; private set; }
        public BattleUnitState ActiveEnemy { get; private set; }
        public string LastMessage { get; private set; } = string.Empty;
        public InventoryGridState Backpack { get; private set; }
        public bool CanModifyEquipment => isActiveAndEnabled && battleInitialized && !IsSuspended && !IsPresenting &&
            (Phase == BattlePhase.Preparation || Phase == BattlePhase.Reorganizing ||
                externalEquipmentPermission && Phase == BattlePhase.Victory);
        public bool CanReorderAllies => CanModifyEquipment && Phase == BattlePhase.Preparation;
        public IReadOnlyList<string> RecentLogs => recentLogs;
        public EffectTarget PendingTargetRule => pendingPlan != null && chosenTargets.Count < pendingPlan.TargetRules.Count
            ? pendingPlan.TargetRules[chosenTargets.Count] : EffectTarget.EnemySingle;

        private void Start()
        {
            if (battleInitialized && view == null) return;
            if (view == null)
            {
                Debug.LogError("BattleController 缺少 BattleView 场景引用。", this);
                enabled = false;
                return;
            }
            view.Initialize(this);
            InitializeBattle();
        }

        private void OnEnable()
        {
            if (!battleInitialized) return;
            RefreshView();
            if (!IsSuspended && Phase == BattlePhase.EnemyTurn && enemyTurnRoutine == null)
                enemyTurnRoutine = StartCoroutine(RunEnemyTurn());
        }

        private void OnDisable()
        {
            if (enemyTurnRoutine != null)
            {
                StopCoroutine(enemyTurnRoutine);
                enemyTurnRoutine = null;
            }
            // Keep the phase and the next uncommitted enemy index. Re-enabling resumes this turn.
            ActiveEnemy = null;
        }

        private void Update() => TickWheel(Time.unscaledDeltaTime);

        private void TickWheel(float delta)
        {
            if (!isActiveAndEnabled || !IsWheelSpinning || IsSuspended || delta <= 0f) return;
            wheelElapsed = Mathf.Min(BattleWheelRules.SpinDuration, wheelElapsed + delta);
            if (wheelElapsed < BattleWheelRules.SpinDuration) return;
            // Clear the pending flag before any damage, event, or view refresh can re-enter.
            IsWheelSpinning = false;
            ResolveWheelResult();
        }

        public void ConfigureWheelContext(int seed, string nodeId)
        {
            // Changing presentation or a run's selection cannot replace a result already committed.
            if (wheelContextCommitted || IsWheelSpinning) return;
            wheelSeed = seed;
            wheelNodeId = nodeId ?? string.Empty;
        }

        public bool CanSpinWheel(out string reason)
        {
            if (!CanAct(BattlePhase.PlayerTurn)) return Refuse("当前阶段不能转动轮盘。", out reason);
            if (WheelUsed) return Refuse("本回合轮盘已经使用，下个我方回合恢复。", out reason);
            if (ActionPoints < 1) return Refuse("轮盘需要 1 行动点。", out reason);
            if (view != null && (view.IsDraggingEquipment || view.IsDraggingCard))
                return Refuse("请先结束拖拽。", out reason);
            reason = string.Empty;
            return true;
        }

        public bool BeginWheelSpin()
        {
            if (!CanSpinWheel(out string reason))
            {
                LastMessage = reason;
                RefreshView();
                return false;
            }
            wheelRandomState = BattleWheelRules.CreateRandomState(wheelSeed, wheelNodeId, TurnNumber);
            WheelResult = BattleWheelRules.NextResult(ref wheelRandomState);
            wheelContextCommitted = true;
            WheelUsed = true;
            IsWheelSpinning = true;
            wheelElapsed = 0f;
            Phase = BattlePhase.Resolving;
            ClearPendingAction();
            ActionPoints--;
            WheelMessage = "轮盘转动中……";
            Log("消耗 1 行动点，使用本回合的轮盘次数。");
            RefreshView();
            return true;
        }

        // Leaving an encounter cancels pending presentation without refunding this turn's use.
        // OnDisable deliberately does not call this: enabling the component resumes the same spin.
        public void CancelWheel()
        {
            IsWheelSpinning = false;
            wheelElapsed = 0f;
            DarkWhisperActive = false;
            foreach (BattleUnitState ally in allies) ally.ClearMirrorReflection();
        }

        public void CancelPendingWheel() => CancelWheel();

        public void ResetWheel()
        {
            CancelWheel();
            wheelContextCommitted = false;
            ResetTurnWheel();
        }

        private void ResetTurnWheel()
        {
            WheelUsed = false;
            wheelElapsed = 0f;
            WheelResult = default;
            WheelMessage = string.Empty;
        }

        public int EffectiveEnemyDamage(BattleUnitState enemy)
        {
            if (enemy == null || !enemy.IsEnemy || enemy.NextIntentKind != EnemyIntentKind.Attack) return 0;
            return (int)Math.Min(int.MaxValue, (long)enemy.NextIntentDamage * (DarkWhisperActive ? 2 : 1));
        }

        public int GetEffectiveEnemyDamage(BattleUnitState enemy) => EffectiveEnemyDamage(enemy);

        public string DescribeEnemyIntent(BattleUnitState enemy) => enemy == null ? string.Empty :
            enemy.DescribeIntent(DarkWhisperActive ? 2 : 1);

        private void ResolveWheelResult()
        {
            var results = new List<string>();
            switch (WheelResult)
            {
                case BattleWheelResult.HalfCut:
                    // Finish the full snapshot before deciding victory; no range or vulnerability bonus.
                    foreach (BattleUnitState enemy in new List<BattleUnitState>(enemies))
                    {
                        if (!enemy.IsAlive) continue;
                        int beforeHealth = enemy.CurrentHealth;
                        int beforeArmor = enemy.CurrentArmor;
                        enemy.ApplyDamage(enemy.MaxHealth / 2);
                        results.Add($"{enemy.Name}：生命 -{beforeHealth - enemy.CurrentHealth}，护盾 -{beforeArmor - enemy.CurrentArmor}");
                    }
                    WheelMessage = "斩半：" + string.Join("；", results);
                    break;
                case BattleWheelResult.FormationTurn:
                    var living = new List<BattleUnitState>();
                    foreach (BattleUnitState ally in allies) if (ally.IsAlive) living.Add(ally);
                    living.Reverse();
                    int cursor = 0;
                    for (int index = 0; index < allies.Count; index++)
                        if (allies[index].IsAlive) allies[index] = living[cursor++];
                    foreach (BattleUnitState ally in living) results.Add(ally.Name);
                    WheelMessage = living.Count < 2 ? "轮转：只有一名存活角色，阵型未变化。" :
                        "轮转：前 → 后 " + string.Join(" → ", results);
                    break;
                case BattleWheelResult.DarkWhisper:
                    DarkWhisperActive = true;
                    WheelMessage = "暗语：接下来的整个敌方回合，攻击伤害 ×2；该回合结束即到期。";
                    break;
                case BattleWheelResult.ReverseIntent:
                    // Encounter-list order is stable, unlike newly generated instance GUIDs.
                    foreach (BattleUnitState enemy in enemies)
                    {
                        if (!enemy.IsAlive) continue;
                        string before = DescribeEnemyIntent(enemy);
                        enemy.OverrideIntent(ref wheelRandomState);
                        results.Add($"{enemy.Name}：{before} → {DescribeEnemyIntent(enemy)}");
                    }
                    WheelMessage = "反转：" + string.Join("；", results);
                    break;
            }
            Log(WheelMessage);
            // Keep the new formation through settlement, without firing midway through a mutation.
            if (WheelResult == BattleWheelResult.FormationTurn) PartyChanged?.Invoke();
            if (!TryFinishBattle()) Phase = BattlePhase.PlayerTurn;
            RefreshView();
        }

        // Realtime enemy delays ignore timeScale, so suspension explicitly stops the coroutine.
        // enemyCursor advances only after an action commits and remains valid across suspension.
        public void SetSuspended(bool suspended)
        {
            if (IsSuspended == suspended) return;
            IsSuspended = suspended;
            if (suspended)
            {
                if (enemyTurnRoutine != null) StopCoroutine(enemyTurnRoutine);
                enemyTurnRoutine = null;
                ActiveEnemy = null;
            }
            else if (isActiveAndEnabled && battleInitialized && Phase == BattlePhase.EnemyTurn && enemyTurnRoutine == null)
                enemyTurnRoutine = StartCoroutine(RunEnemyTurn());
            RefreshView();
        }

        public void SelectAlly(BattleUnitState ally)
        {
            if (!isActiveAndEnabled || !battleInitialized || IsSuspended || IsPresenting || ally == null || !allies.Contains(ally) || !ally.IsAlive ||
                (Phase != BattlePhase.PlayerTurn && Phase != BattlePhase.Preparation && Phase != BattlePhase.Reorganizing)) return;
            SelectedAlly = ally;
            LastMessage = ally.HasUsedStandby ? $"{ally.Name} 本回合已收手，仍可查看信息。" : $"已选择 {ally.Name}。";
            RefreshView();
        }

        public void BeginStandby()
        {
            BeginAction(BattleActionKind.Standby);
        }

        public bool CanBeginAction(BattleActionKind kind, out string reason)
        {
            if (!CanAct(BattlePhase.PlayerTurn)) return Refuse("当前阶段不能执行行动。", out reason);
            if (!Enum.IsDefined(typeof(BattleActionKind), kind)) return Refuse("未知行动。", out reason);
            if (ActionPoints < ActionCost(kind)) return Refuse("行动点不足。", out reason);
            if (kind == BattleActionKind.Reorganize)
            {
                if (hasReorganized) return Refuse("本回合已经调整过。", out reason);
                reason = string.Empty;
                return true;
            }
            if (SelectedAlly == null || !allies.Contains(SelectedAlly) || !SelectedAlly.IsAlive)
                return Refuse("请先选择存活的我方角色。", out reason);
            if (SelectedAlly.HasUsedStandby) return Refuse("该角色静置后本回合已收手。", out reason);
            if (kind == BattleActionKind.Rotate && SelectedAlly.IsBack)
                return Refuse("背面不能旋转，可以静置或翻回正面。", out reason);
            if (kind == BattleActionKind.Rotate && SelectedAlly.HasUsedRotation)
                return Refuse("本回合已经旋转过。", out reason);
            if (kind == BattleActionKind.Flip && SelectedAlly.HasUsedFlip)
                return Refuse("本回合已经翻面过。", out reason);
            if (kind == BattleActionKind.Standby && SelectedAlly.HasChangedFormThisTurn)
                return Refuse("本回合旋转或翻面后不能静置。", out reason);
            return HasLegalPlanTargets(BuildActionPlan(SelectedAlly, kind), out reason);
        }

        public bool BeginAction(BattleActionKind kind)
        {
            if (!CanBeginAction(kind, out string reason))
            {
                LastMessage = reason;
                RefreshView();
                return false;
            }
            if (kind == BattleActionKind.Reorganize)
            {
                ActionPoints--;
                hasReorganized = true;
                Phase = BattlePhase.Reorganizing;
                Log("进入整顿：只能更换装备，站位仅可在战前整备时调整；完成后主动退出。");
                RefreshView();
                return true;
            }
            pendingAction = kind;
            pendingPlan = BuildActionPlan(SelectedAlly, kind);
            chosenTargets.Clear();
            if (pendingPlan.TargetRules.Count == 0)
            {
                CommitAction();
            }
            else
            {
                Phase = BattlePhase.SelectingTarget;
                SetTargetPrompt();
                RefreshView();
            }
            return true;
        }

        public bool CanTarget(BattleUnitState target)
        {
            if (!CanAct(BattlePhase.SelectingTarget) || pendingPlan == null || SelectedAlly == null ||
                !SelectedAlly.IsAlive || target == null || !target.IsAlive ||
                chosenTargets.Count >= pendingPlan.TargetRules.Count) return false;
            return IsValidSingleTarget(pendingPlan, chosenTargets.Count, target);
        }

        public void SelectTarget(BattleUnitState target)
        {
            if (!CanTarget(target)) return;
            chosenTargets.Add(target);
            if (chosenTargets.Count == pendingPlan.TargetRules.Count) CommitAction();
            else
            {
                SetTargetPrompt();
                RefreshView();
            }
        }

        public void CancelSelection()
        {
            if (!CanAct(BattlePhase.SelectingTarget) &&
                !((CanAct(BattlePhase.PlayerTurn) || CanAct(BattlePhase.Preparation) || CanAct(BattlePhase.Reorganizing))
                    && SelectedAlly != null)) return;
            SelectedAlly = null;
            ClearPendingAction();
            if (Phase == BattlePhase.SelectingTarget) Phase = BattlePhase.PlayerTurn;
            LastMessage = "已取消选择，没有消耗行动点或行动次数。";
            RefreshView();
        }

        public void StartBattle()
        {
            if (!CanAct(BattlePhase.Preparation)) return;
            BattleStarting?.Invoke();
            if (IsSuspended) return;
            externalEquipmentPermission = false;
            battleActionCapacity = Mathf.Max(2, allies.Count);
            hasReorganized = false;
            ActionPoints = MaxActionPoints;
            TurnNumber = 1;
            foreach (BattleUnitState ally in allies) ally.ResetBattleResources();
            Phase = BattlePhase.PlayerTurn;
            Log($"战斗开始：我方回合，行动点 {ActionPoints} / {MaxActionPoints}。");
            view?.BeginTurnPresentation(Phase);
            RefreshView();
        }

        public void EndPlayerTurn()
        {
            if (!CanAct(BattlePhase.PlayerTurn)) return;
            foreach (BattleUnitState enemy in enemies) enemy.AdvanceVulnerability();
            SelectedAlly = null;
            ClearPendingAction();
            ActiveEnemy = null;
            enemyCursor = 0;
            ActionPoints = 0;
            Phase = BattlePhase.EnemyTurn;
            Log("敌方回合。");
            view?.BeginTurnPresentation(Phase);
            RefreshView();
            enemyTurnRoutine = StartCoroutine(RunEnemyTurn());
        }

        public void ExitReorganization()
        {
            if (!CanAct(BattlePhase.Reorganizing)) return;
            Phase = BattlePhase.PlayerTurn;
            Log("已退出整顿。");
            RefreshView();
        }

        public void RestartBattle()
        {
            if (!isActiveAndEnabled || !battleInitialized || IsSuspended ||
                (Phase != BattlePhase.Victory && Phase != BattlePhase.Defeat)) return;
            if (enemyTurnRoutine != null)
            {
                StopCoroutine(enemyTurnRoutine);
                enemyTurnRoutine = null;
            }
            InitializeBattle();
        }

        public void NewRun() => InitializeBattle();

        // Recruitment appends one fresh instance; existing members and inventory are retained.
        public bool TryRecruit(AllyDefinition recruit, out string error)
        {
            if (!isActiveAndEnabled || !battleInitialized || IsSuspended || IsPresenting || Phase != BattlePhase.Victory || !externalEquipmentPermission || allies.Count >= 4)
                return Refuse("只能在战后招募，且队伍最多四人。", out error);
            if (recruit == null) return Refuse("招募角色配置不存在。", out error);
            BattleUnitState member;
            try { member = new BattleUnitState(recruit); }
            catch (ArgumentException exception) { return Refuse(exception.Message, out error); }
            allies.Add(member);
            error = string.Empty;
            PartyChanged?.Invoke();
            RefreshView();
            return true;
        }

        public void SetExternalEquipmentPermission(bool allowed)
        {
            externalEquipmentPermission = allowed;
            RefreshView();
        }

        public bool TryEquipSkill(BattleUnitState recipient, SkillDefinition skill, out string error)
        {
            if (!CanModifyEquipment || Phase == BattlePhase.Reorganizing) return OperationFailed("只能在战前或领奖时装配祝福。", out error);
            if (recipient == null || !allies.Contains(recipient))
                return OperationFailed("祝福接收者不属于当前队伍。", out error);
            if (!recipient.TryEquipSkill(skill, out error)) return OperationFailed(error, out error);
            Log($"{recipient.Name} 已装配 {skill.displayName}，替换对应操作祝福。");
            PartyChanged?.Invoke();
            RefreshView();
            return true;
        }

        public bool TryGrantEquipment(EquipmentDefinition equipment, out string error)
        {
            if (!CanModifyEquipment) return OperationFailed("当前不能领取装备。", out error);
            if (equipment == null) return OperationFailed("奖励装备不存在。", out error);
            if (!equipment.TryValidate(out error)) return OperationFailed(error, out error);
            var item = new EquipmentInstance(equipment);
            if (!TryFindDestination(item, Backpack, out int x, out int y, out bool rotated))
                return OperationFailed("背包空间不足，请先整理或跳过这项奖励。", out error);
            if (!Backpack.TryAdd(item, x, y, rotated, out error)) return OperationFailed(error, out error);
            Log($"已获得装备 {equipment.displayName}。");
            PartyChanged?.Invoke();
            RefreshView();
            return true;
        }

        // Beginning an encounter preserves the exact party objects, order and inventory.
        public bool BeginEncounter(EnemyDefinition[] encounter)
        {
            if (!battleInitialized || allies.Count == 0 || FirstAlive(allies) == null)
                return OperationFailed("没有可进入战斗的存活队伍。", out _);
            if (!TryCreateEnemies(encounter, out List<BattleUnitState> nextEnemies, out string error))
                return OperationFailed(error, out _);
            PrepareEncounter(nextEnemies);
            return true;
        }

        public bool RestoreParty(IReadOnlyList<BattleUnitState> restoredAllies, InventoryGridState restoredBackpack,
            EnemyDefinition[] encounter, bool allowEmptyParty = false)
        {
            if (restoredAllies == null || restoredAllies.Count < (allowEmptyParty ? 0 : 1) || restoredAllies.Count > 4 || restoredBackpack == null)
                return OperationFailed("存档队伍或背包无效。", out _);
            var restored = new List<BattleUnitState>();
            foreach (BattleUnitState ally in restoredAllies)
            {
                if (ally == null || ally.IsEnemy || restored.Contains(ally))
                    return OperationFailed("存档队伍存在空引用、敌人或重复角色。", out _);
                restored.Add(ally);
            }
            if (!TryCreateEnemies(encounter, out List<BattleUnitState> nextEnemies, out string error))
                return OperationFailed(error, out _);
            allies.Clear();
            allies.AddRange(restored);
            Backpack = restoredBackpack;
            battleInitialized = true;
            PrepareEncounter(nextEnemies);
            return true;
        }

        // Keep fallen units identifiable during combat; release them after their result presentation.
        public void RemoveFallenAlliesAfterBattle()
        {
            if (Phase != BattlePhase.Victory && Phase != BattlePhase.Defeat) return;
            allies.RemoveAll(ally => !ally.IsAlive);
            if (SelectedAlly != null && !SelectedAlly.IsAlive) SelectedAlly = null;
            RefreshView();
        }

        // Loading a reward/result screen restores its battle phase without firing BattleEnded again.
        public void RestoreSettlementPhase(BattlePhase phase)
        {
            if (phase != BattlePhase.Victory && phase != BattlePhase.Defeat)
                throw new ArgumentOutOfRangeException(nameof(phase), "结算只能恢复胜利或失败阶段。");
            if (!battleInitialized) throw new InvalidOperationException("请先恢复队伍，再恢复结算阶段。");
            CancelWheel();
            view?.CancelTransitions();
            if (enemyTurnRoutine != null) StopCoroutine(enemyTurnRoutine);
            enemyTurnRoutine = null;
            ClearPendingAction();
            SelectedAlly = null;
            ActiveEnemy = null;
            ActionPoints = 0;
            Phase = phase;
            RefreshView();
        }

        private void PrepareEncounter(List<BattleUnitState> nextEnemies)
        {
            ResetWheel();
            view?.CancelTransitions();
            if (enemyTurnRoutine != null) StopCoroutine(enemyTurnRoutine);
            enemyTurnRoutine = null;
            enemies.Clear();
            enemies.AddRange(nextEnemies);
            ClearPendingAction();
            recentLogs.Clear();
            SelectedAlly = null;
            ActiveEnemy = null;
            TurnNumber = 1;
            ActionPoints = 0;
            enemyCursor = 0;
            externalEquipmentPermission = false;
            foreach (BattleUnitState ally in allies) ally.ResetTurn();
            Phase = BattlePhase.Preparation;
            Log("战前整备：生命、形态、站位、装备和祝福延续；开战清盾并恢复治疗次数。");
            RefreshView();
        }

        private static bool TryCreateEnemies(EnemyDefinition[] encounter, out List<BattleUnitState> result, out string error)
        {
            result = new List<BattleUnitState>();
            if (encounter == null || encounter.Length < 1 || encounter.Length > 4)
                return Refuse("敌方编成必须为 1–4 名。", out error);
            foreach (EnemyDefinition enemy in encounter)
            {
                if (enemy == null) return Refuse("敌方配置缺失。", out error);
                if (!enemy.TryValidate(out error)) return false;
                result.Add(new BattleUnitState(enemy));
            }
            error = string.Empty;
            return true;
        }

        private void InitializeBattle()
        {
            ResetWheel();
            view?.CancelTransitions();
            if (enemyTurnRoutine != null)
            {
                StopCoroutine(enemyTurnRoutine);
                enemyTurnRoutine = null;
            }
            battleInitialized = false;
            externalEquipmentPermission = false;
            ClearPendingAction();
            string error = "BattleDefinition 引用为空。";
            if (definition == null || !definition.TryValidate(out error))
            {
                LastMessage = $"战斗配置错误：{error}";
                Debug.LogError(LastMessage, this);
                enabled = false;
                RefreshView();
                return;
            }

            allies.Clear();
            enemies.Clear();
            recentLogs.Clear();
            try
            {
                foreach (AllyDefinition ally in definition.allies) allies.Add(new BattleUnitState(ally));
                foreach (EnemyDefinition enemy in definition.enemies) enemies.Add(new BattleUnitState(enemy));
                Backpack = new InventoryGridState(5, 3, "全队背包");
                if (definition.backpackEquipment != null)
                    foreach (EquipmentDefinition equipment in definition.backpackEquipment)
                        AddBackpackEquipment(equipment);
            }
            catch (ArgumentException exception)
            {
                LastMessage = $"战斗配置错误：{exception.Message}";
                Debug.LogError(LastMessage, this);
                enabled = false;
                RefreshView();
                return;
            }
            TurnNumber = 1;
            ActionPoints = 0;
            SelectedAlly = null;
            ActiveEnemy = null;
            enemyCursor = 0;
            battleInitialized = true;
            Phase = BattlePhase.Preparation;
            Log("战前整备：可调整站位和装备，准备好后开始战斗。");
            RefreshView();
        }

        private IEnumerator RunEnemyTurn()
        {
            // Always yield once so StartCoroutine has assigned its handle before completion is possible.
            yield return null;
            // The announcement owns the screen before enemy intent or damage starts.
            while (IsPresenting) yield return null;
            // A shield survives the player's attack window and expires before this side acts again.
            if (enemyCursor == 0)
                foreach (BattleUnitState enemy in enemies) enemy.ClearTemporaryEnemyArmor();
            while (!IsSuspended && Phase == BattlePhase.EnemyTurn && enemyCursor < enemies.Count)
            {
                BattleUnitState enemy = enemies[enemyCursor];
                if (!enemy.IsAlive)
                {
                    enemyCursor++;
                    continue;
                }

                ActiveEnemy = enemy;
                LastMessage = $"{enemy.Name} 准备{DescribeEnemyIntent(enemy)}。";
                RefreshView();
                yield return WaitForEnemyAction();

                BattleUnitState target = FirstAlive(allies);
                if (target == null)
                {
                    TryFinishBattle();
                    RefreshView();
                    enemyTurnRoutine = null;
                    yield break;
                }

                EnemyIntentKind intent = enemy.NextIntentKind;
                int amount = intent == EnemyIntentKind.Attack ? EffectiveEnemyDamage(enemy) : enemy.NextIntentAmount;
                string intentDescription = DescribeEnemyIntent(enemy);
                bool defending = intent == EnemyIntentKind.Defend;
                // Advance the cursor at the commit point so disabling cannot repeat a resolved hit.
                enemyCursor++;
                bool reached = CanReach(enemy, target);
                enemy.CommitEnemyIntent();
                if (defending) enemy.GainArmor(amount);
                else if (intent == EnemyIntentKind.Protect)
                {
                    BattleUnitState protectedUnit = null;
                    foreach (BattleUnitState candidate in enemies)
                        if (candidate.IsAlive && candidate != enemy && (protectedUnit == null || candidate.CurrentHealth < protectedUnit.CurrentHealth)) protectedUnit = candidate;
                    (protectedUnit ?? enemy).GainArmor(amount);
                }
                else if (intent == EnemyIntentKind.Empower)
                {
                    BattleUnitState empowered = null;
                    foreach (BattleUnitState candidate in enemies)
                        if (candidate.IsAlive && candidate != enemy && (empowered == null || candidate.Attack > empowered.Attack)) empowered = candidate;
                    // A self-cast ends this same action; keep two subsequent actions.
                    (empowered ?? enemy).Empower(amount, empowered == null ? 3 : 2);
                }
                else if (intent == EnemyIntentKind.Charge) enemy.BeginCharge();
                else if (intent == EnemyIntentKind.Attack && reached)
                {
                    int absorbed = target.ApplyDamage(amount);
                    // A lethal hit can still reflect the shielded part. Resolve both before victory.
                    int reflected = target.ConsumeMirrorReflection(absorbed);
                    if (reflected > 0)
                    {
                        enemy.ApplyDamage(reflected);
                        Log($"镜反 → {enemy.Name}：返伤 {reflected}（本次护盾吸收 {absorbed}）。");
                    }
                }
                enemy.AdvanceIntent();
                Log(intent != EnemyIntentKind.Attack ? $"{enemy.Name} {intentDescription}。"
                    : reached ? $"{enemy.Name} 对前排 {target.Name} 造成 {amount} 点伤害。" +
                    (!target.IsAlive ? " 目标已倒下。" : string.Empty) : $"{enemy.Name} 射程内没有目标，跳过行动。");
                bool finished = TryFinishBattle();
                RefreshView();
                if (finished)
                {
                    enemyTurnRoutine = null;
                    yield break;
                }
                yield return WaitForEnemyAction();
            }

            ActiveEnemy = null;
            SelectedAlly = null;
            if (DarkWhisperActive)
            {
                DarkWhisperActive = false;
                Log("暗语已到期：敌方回合结束，伤害恢复正常。");
            }
            TurnNumber++;
            ResetTurnWheel();
            foreach (BattleUnitState ally in allies)
            {
                ally.ClearArmor();
                ally.ResetTurn();
            }
            hasReorganized = false;
            ActionPoints = MaxActionPoints;
            Phase = BattlePhase.PlayerTurn;
            Log($"我方新回合：行动点回满 {MaxActionPoints}，行动标记已清空。");
            enemyTurnRoutine = null;
            view?.BeginTurnPresentation(Phase);
            RefreshView();
        }

        private IEnumerator WaitForEnemyAction()
        {
            if (enemyActionDelay > 0f) yield return new WaitForSecondsRealtime(enemyActionDelay);
            else yield return null;
        }

        private bool TryFinishBattle()
        {
            if (Phase == BattlePhase.Victory || Phase == BattlePhase.Defeat) return true;
            if (FirstAlive(enemies) == null)
            {
                Phase = BattlePhase.Victory;
                Log("胜利！敌人已全部倒下。");
            }
            else if (FirstAlive(allies) == null)
            {
                Phase = BattlePhase.Defeat;
                Log("失败：我方角色已全部倒下。");
            }
            else return false;

            SelectedAlly = null;
            ActiveEnemy = null;
            DarkWhisperActive = false;
            IsWheelSpinning = false;
            foreach (BattleUnitState ally in allies) ally.ClearMirrorReflection();
            ClearPendingAction();
            // Begin synchronously before settlement listeners refresh or save the reward stage.
            view?.BeginResultPresentation(Phase);
            BattleEnded?.Invoke(Phase);
            return true;
        }

        public int GetLivingOrder(BattleUnitState unit)
        {
            if (unit == null || !unit.IsAlive) return 0;
            List<BattleUnitState> team = unit.IsEnemy ? enemies : allies;
            int order = 0;
            foreach (BattleUnitState candidate in team)
            {
                if (!candidate.IsAlive) continue;
                order++;
                if (ReferenceEquals(candidate, unit)) return order;
            }
            return 0;
        }

        public int GetDistance(BattleUnitState first, BattleUnitState second)
        {
            if (first == null || second == null || first.IsEnemy == second.IsEnemy) return 0;
            int firstOrder = GetLivingOrder(first);
            int secondOrder = GetLivingOrder(second);
            return firstOrder > 0 && secondOrder > 0 ? firstOrder + secondOrder - 1 : 0;
        }

        public bool CanReach(BattleUnitState attacker, BattleUnitState target)
        {
            int distance = GetDistance(attacker, target);
            return distance > 0 && distance <= attacker.AttackRange;
        }

        public bool TryMoveAlly(BattleUnitState unit, int livingIndex, out string error)
        {
            if (!CanReorderAllies) return OperationFailed("只能在战前整备时调整站位；战中调整仅可更换装备。", out error);
            if (unit == null || !unit.IsAlive || !allies.Contains(unit))
                return OperationFailed("只能移动当前队伍的存活角色。", out error);
            var living = new List<BattleUnitState>();
            foreach (BattleUnitState ally in allies)
                if (ally.IsAlive) living.Add(ally);
            if (livingIndex < 0 || livingIndex >= living.Count)
                return OperationFailed("目标位次不存在。", out error);
            living.Remove(unit);
            living.Insert(livingIndex, unit);
            int cursor = 0;
            for (int index = 0; index < allies.Count; index++)
                if (allies[index].IsAlive) allies[index] = living[cursor++];
            error = string.Empty;
            Log($"{unit.Name} 已移动至 {livingIndex + 1} 号位。");
            PartyChanged?.Invoke();
            RefreshView();
            return true;
        }

        public bool TryMoveEquipment(EquipmentInstance item, InventoryGridState source,
            InventoryGridState destination, int x, int y, bool rotated, out string error)
        {
            if (!AuthorizeEquipmentGrid(source, out error) || !AuthorizeEquipmentGrid(destination, out error))
                return OperationFailed(error, out error);
            bool sourceWasFull = source.Owner != null && source.Owner.CurrentHealth == source.Owner.MaxHealth;
            bool destinationWasFull = destination.Owner != null && destination.Owner.CurrentHealth == destination.Owner.MaxHealth;
            if (!InventoryGridState.TryTransfer(source, destination, item, x, y, rotated, out error))
                return OperationFailed(error, out error);
            source.Owner?.RecalculateAfterEquipmentChange(sourceWasFull);
            if (!ReferenceEquals(source.Owner, destination.Owner))
                destination.Owner?.RecalculateAfterEquipmentChange(destinationWasFull);
            Log($"{item.Definition.displayName} 已移至{destination.Name}。");
            PartyChanged?.Invoke();
            RefreshView();
            return true;
        }

        public bool TryRotateEquipment(EquipmentInstance item, InventoryGridState grid, out string error)
        {
            if (!AuthorizeEquipmentGrid(grid, out error)) return OperationFailed(error, out error);
            if (grid.Find(item) == null) return OperationFailed("来源网格中没有这件装备。", out error);
            return OperationFailed("装备固定占一格，无需转向。", out error);
        }

        public bool TryAutoMoveEquipment(EquipmentInstance item, InventoryGridState source,
            BattleUnitState recipient, out string error)
        {
            if (!AuthorizeEquipmentGrid(source, out error)) return OperationFailed(error, out error);
            if (item == null || source.Find(item) == null)
                return OperationFailed("来源网格中没有这件装备。", out error);
            if (ReferenceEquals(source, Backpack))
            {
                if (recipient == null || !recipient.IsAlive || !allies.Contains(recipient))
                    return OperationFailed("请先选择接收装备的存活我方角色。", out error);
                foreach (InventoryGridState destination in recipient.EquipmentGrids)
                {
                    if (destination.AllowedKind != item.Definition.kind) continue;
                    return TryMoveEquipment(item, source, destination, 0, 0, false, out error);
                }
                return OperationFailed("没有匹配的装备槽。", out error);
            }
            else if (TryFindDestination(item, Backpack, out int x, out int y, out bool rotated))
            {
                return TryMoveEquipment(item, source, Backpack, x, y, rotated, out error);
            }
            return OperationFailed("目标区域没有空格。", out error);
        }

        private bool AuthorizeEquipmentGrid(InventoryGridState grid, out string reason)
        {
            if (!CanModifyEquipment) return Refuse("当前只能查看装备，请先进入整顿。", out reason);
            if (grid == null) return Refuse("网格不存在。", out reason);
            if (ReferenceEquals(grid, Backpack))
            {
                reason = string.Empty;
                return true;
            }
            BattleUnitState owner = grid.Owner;
            if (owner == null || !owner.IsAlive || !allies.Contains(owner))
                return Refuse("不能操作非本局或已倒下角色的装备。", out reason);
            foreach (InventoryGridState equipmentGrid in owner.EquipmentGrids)
                if (ReferenceEquals(equipmentGrid, grid))
                {
                    reason = string.Empty;
                    return true;
                }
            return Refuse("网格不属于当前战斗。", out reason);
        }

        private static bool TryFindDestination(EquipmentInstance item, InventoryGridState destination,
            out int x, out int y, out bool rotated)
        {
            rotated = false;
            return destination.TryFindSpace(item, false, out x, out y);
        }

        private bool HasLegalPlanTargets(BattleActionPlan plan, out string reason)
        {
            for (int index = 0; index < plan.TargetRules.Count; index++)
            {
                List<BattleUnitState> team = plan.TargetRules[index] == EffectTarget.EnemySingle ? enemies : allies;
                bool found = false;
                foreach (BattleUnitState candidate in team)
                    if (IsValidSingleTarget(plan, index, candidate)) { found = true; break; }
                if (!found) return Refuse("当前射程内没有合法目标。", out reason);
            }
            foreach (BattleEffectStep step in plan.Steps)
            {
                if (step.Target != EffectTarget.EnemyAll || step.Kind != EffectKind.Damage) continue;
                bool found = false;
                foreach (BattleUnitState enemy in enemies)
                    if (CanReach(SelectedAlly, enemy)) { found = true; break; }
                if (!found) return Refuse("当前射程内没有合法目标。", out reason);
            }
            reason = string.Empty;
            return true;
        }

        private bool IsValidSingleTarget(BattleActionPlan plan, int targetIndex, BattleUnitState target)
        {
            if (target == null || !target.IsAlive || SelectedAlly == null) return false;
            EffectTarget rule = plan.TargetRules[targetIndex];
            bool enemyTarget = rule == EffectTarget.EnemySingle;
            if (enemyTarget ? !enemies.Contains(target) : !allies.Contains(target)) return false;
            // Only the targets belonging to the same double-target effect must differ.
            for (int previous = 0; previous < targetIndex && previous < chosenTargets.Count; previous++)
                if (plan.TargetGroups[previous] == plan.TargetGroups[targetIndex] &&
                    ReferenceEquals(chosenTargets[previous], target)) return false;
            foreach (BattleEffectStep step in plan.Steps)
                if (targetIndex >= step.TargetIndex && targetIndex < step.TargetIndex + step.TargetCount &&
                    step.Kind == EffectKind.Damage && enemyTarget &&
                    !CanReach(SelectedAlly, target)) return false;
            return true;
        }

        private BattleActionPlan BuildActionPlan(BattleUnitState actor, BattleActionKind action)
        {
            return BattleActionResolver.BuildPlan(actor, action, (rule, kind) =>
            {
                List<BattleUnitState> team = rule == EffectTarget.EnemySingle ? enemies : allies;
                int count = 0;
                foreach (BattleUnitState unit in team)
                    if (unit.IsAlive && (kind != EffectKind.Damage || !unit.IsEnemy || CanReach(actor, unit))) count++;
                return count;
            });
        }

        public string PreviewAction(BattleUnitState actor, BattleActionKind action)
        {
            if (actor == null || actor.IsEnemy || action == BattleActionKind.Reorganize) return string.Empty;
            BattleActionPlan plan = BuildActionPlan(actor, action);
            var parts = new List<string>();
            SkillDefinition blessing = actor.GetBlessing(action);
            parts.Add("祝福：" + (blessing == null ? "未装配" : $"{blessing.displayName}（{blessing.description}）"));
            for (int index = 0; index < plan.Steps.Count; index++)
            {
                BattleEffectStep step = plan.Steps[index];
                string target = step.Target == EffectTarget.Self ? "自身" :
                    step.Target == EffectTarget.AllySingle ? "我方单体" : step.Target == EffectTarget.AllyAll ? "我方全体" :
                    step.Target == EffectTarget.EnemyAll ? "敌方全体" : "敌方单体";
                if (step.ExcludeSelf) target += "（自身除外）";
                int value = step.Value;
                // Merge adjacent plain effects on the same selection; keep conditions and healing separate.
                while (CanMergePreviewEffect(step) && index + 1 < plan.Steps.Count)
                {
                    BattleEffectStep next = plan.Steps[index + 1];
                    if (!CanMergePreviewEffect(next) || next.Kind != step.Kind || next.Target != step.Target
                        || next.TargetIndex != step.TargetIndex || next.ExcludeSelf != step.ExcludeSelf) break;
                    value += next.Value;
                    index++;
                }
                string suffix = step.ApplyVulnerable ? "，施加破绽（下次伤害行动额外＋4）" :
                    step.ExecuteBonus ? $"（目标生命≤{2 * step.AttackValue}时额外伤害{step.AttackValue}）" : string.Empty;
                if (step.GrantMirrorReflection) suffix += $"；下次护盾吸收伤害时等量返伤，最多{step.ReflectionLimit}，一次，下次我方回合到期";
                if (step.RequiresVulnerable) suffix += "（命中破绽目标时）";
                if (step.Kind == EffectKind.Heal)
                {
                    if (actor.HealingChargesRemaining == 0) { value = 0; suffix += "（治疗次数耗尽）"; }
                    else suffix += $"（本战剩余{actor.HealingChargesRemaining}次，全满不消耗）";
                }
                parts.Add($"{target}：{EffectName(step.Kind)}{value}{suffix}");
            }
            return string.Join("\n", parts);
        }

        private static bool CanMergePreviewEffect(BattleEffectStep step) => step.Kind != EffectKind.Heal
            && !step.ApplyVulnerable && !step.ExecuteBonus && !step.RequiresVulnerable && !step.GrantMirrorReflection;

        private void CommitAction()
        {
            BattleUnitState actor = SelectedAlly;
            if (actor == null || !actor.IsAlive || pendingPlan == null ||
                chosenTargets.Count != pendingPlan.TargetRules.Count) return;
            // Rebuild the numeric snapshot at the commit point. Selecting targets has no side effects.
            BattleActionPlan plan = BuildActionPlan(actor, pendingAction);
            if (plan.TargetRules.Count != chosenTargets.Count) { CancelSelection(); return; }
            for (int index = 0; index < chosenTargets.Count; index++)
                if (!IsValidSingleTarget(plan, index, chosenTargets[index]))
                {
                    CancelSelection();
                    return;
                }
            BattleActionKind action = pendingAction;
            var targets = new List<BattleUnitState>(chosenTargets);
            // Lock before changing any number: another click cannot commit this action twice.
            Phase = BattlePhase.Resolving;
            ClearPendingAction();
            ActionPoints -= ActionCost(action);
            Log($"{actor.Name} {ActionName(action)}。");
            var vulnerableAtStart = new HashSet<BattleUnitState>();
            var vulnerabilityUsed = new HashSet<BattleUnitState>();
            var applyVulnerability = new HashSet<BattleUnitState>();
            foreach (BattleUnitState enemy in enemies)
                if (enemy.HasVulnerability) vulnerableAtStart.Add(enemy);
            bool hitVulnerable = false;
            bool formChanged = false;
            bool healed = false;
            bool canHeal = actor.HealingChargesRemaining > 0;
            foreach (BattleEffectStep step in plan.Steps)
            {
                if (!actor.IsAlive) break;
                if (step.IsSkill && !formChanged)
                {
                    ChangeForm(actor, action);
                    formChanged = true;
                }
                if (step.RequiresVulnerable && !hitVulnerable) continue;
                if (step.Kind == EffectKind.Heal && !canHeal) continue;
                // Repetitions keep this original selection; defeated targets are skipped without replacement.
                var originalTargets = new List<BattleUnitState>(ResolveTargets(actor, step, targets));
                if (step.Kind == EffectKind.Damage && step.Target == EffectTarget.EnemyAll)
                    originalTargets.RemoveAll(target => !target.IsAlive || !CanReach(actor, target));
                for (int repeat = 0; repeat < step.Repetitions && actor.IsAlive; repeat++)
                {
                    foreach (BattleUnitState target in originalTargets)
                    {
                        if (!target.IsAlive) continue;
                        if (step.ExcludeSelf && target == actor) continue;
                        // Group targets were fixed before this effect; kills cannot add new targets.
                        if (step.Kind == EffectKind.Damage && target.IsEnemy != actor.IsEnemy && !CanReach(actor, target))
                            continue;
                        if (step.Kind == EffectKind.Heal && target.CurrentHealth < target.MaxHealth && step.Value > 0) healed = true;
                        if (step.Kind == EffectKind.Damage && step.Value > 0 && vulnerableAtStart.Contains(target))
                        {
                            hitVulnerable = true;
                            if (vulnerabilityUsed.Add(target))
                            {
                                target.ConsumeVulnerability();
                                target.ApplyDamage(4);
                                Log($"破绽 → {target.Name}：追加伤害 4。");
                            }
                        }
                        int resolvedValue = step.Value;
                        if (step.ExecuteBonus && target.CurrentHealth <= 2 * step.AttackValue) resolvedValue += step.AttackValue;
                        BattleActionResolver.Apply(step, target);
                        if (step.ApplyVulnerable && target.IsAlive) applyVulnerability.Add(target);
                        Log($"{step.Source} → {target.Name}：{EffectName(step.Kind)} {resolvedValue}" +
                            (!target.IsAlive ? "，目标已倒下。" : "。"));
                    }
                }
            }
            if (!formChanged) ChangeForm(actor, action);
            if (healed) actor.ConsumeHealingCharge();
            foreach (BattleUnitState target in applyVulnerability)
                if (target.IsAlive) target.ApplyVulnerability();
            if (action == BattleActionKind.Standby) actor.UseStandby();
            if (TryFinishBattle()) { RefreshView(); return; }
            Phase = BattlePhase.PlayerTurn;
            if (!actor.IsAlive) SelectedAlly = null;
            RefreshView();
        }

        private IEnumerable<BattleUnitState> ResolveTargets(BattleUnitState actor, BattleEffectStep step,
            List<BattleUnitState> targets)
        {
            switch (step.Target)
            {
                case EffectTarget.Self:
                    yield return actor;
                    break;
                case EffectTarget.AllySingle:
                case EffectTarget.EnemySingle:
                    for (int index = 0; index < step.TargetCount; index++)
                        yield return targets[step.TargetIndex + index];
                    break;
                case EffectTarget.AllyAll:
                    foreach (BattleUnitState ally in allies) yield return ally;
                    break;
                case EffectTarget.EnemyAll:
                    foreach (BattleUnitState enemy in enemies) yield return enemy;
                    break;
            }
        }

        private static void ChangeForm(BattleUnitState actor, BattleActionKind action)
        {
            if (action == BattleActionKind.Rotate) actor.Rotate();
            else if (action == BattleActionKind.Flip) actor.Flip();
        }

        private void AddBackpackEquipment(EquipmentDefinition equipment)
        {
            if (equipment == null) throw new ArgumentException("初始背包包含空装备。");
            var item = new EquipmentInstance(equipment);
            if (TryFindDestination(item, Backpack, out int x, out int y, out bool rotated) &&
                Backpack.TryAdd(item, x, y, rotated, out _)) return;
            throw new ArgumentException($"初始背包无法放入“{equipment.displayName}”。");
        }

        private void SetTargetPrompt()
        {
            string team = PendingTargetRule == EffectTarget.AllySingle ? "我方" : "敌方";
            LastMessage = $"为 {SelectedAlly.Name} 选择{team}目标（{chosenTargets.Count + 1}/{pendingPlan.TargetRules.Count}）；可取消。";
        }

        private void ClearPendingAction()
        {
            pendingPlan = null;
            chosenTargets.Clear();
        }

        private void Log(string message)
        {
            LastMessage = message;
            recentLogs.Add(message);
            if (recentLogs.Count > 6) recentLogs.RemoveAt(0);
        }

        private bool OperationFailed(string message, out string error)
        {
            error = message;
            LastMessage = message;
            RefreshView();
            return false;
        }

        private static bool Refuse(string message, out string reason)
        {
            reason = message;
            return false;
        }

        private static int ActionCost(BattleActionKind kind)
        {
            return kind == BattleActionKind.Flip ? 2 : kind == BattleActionKind.Standby ? 0 : 1;
        }

        private static string ActionName(BattleActionKind kind)
        {
            return kind == BattleActionKind.Standby ? "静置" : kind == BattleActionKind.Rotate ? "旋转" : "翻面";
        }

        private static string EffectName(EffectKind kind)
        {
            return kind == EffectKind.Damage ? "伤害" : kind == EffectKind.Heal ? "回复生命" : "获得护盾";
        }

        private bool CanAct(BattlePhase requiredPhase)
        {
            return isActiveAndEnabled && battleInitialized && !IsSuspended && !IsPresenting && Phase == requiredPhase;
        }

        private static BattleUnitState FirstAlive(List<BattleUnitState> units)
        {
            foreach (BattleUnitState unit in units)
                if (unit.IsAlive) return unit;
            return null;
        }

        private void RefreshView()
        {
            if (view != null) view.Refresh();
        }
    }
}
