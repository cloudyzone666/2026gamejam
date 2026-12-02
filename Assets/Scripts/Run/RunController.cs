using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CardCards.Battle;
using UnityEngine;

namespace CardCards.Run
{
    /// <summary>Owns one run. Encounter setup never constructs a fresh player party.</summary>
    public sealed class RunController : MonoBehaviour
    {
        [SerializeField] private RunChapterDefinition chapter;
        [SerializeField] private BattleController battle;
        [SerializeField] private BattleView battleView;
        [SerializeField] private RunView view;
        [SerializeField] private SaveMenuView saveMenu;
        private RunSaveService saves;
        private bool changingState;
        private bool initialized;
        private bool rewardTransaction;
        private RunProgress savePreview;
        private bool allowQuit;
        private float savedHintUntil;
        private string saveStatus = string.Empty;
        public RunProgress Progress { get; private set; }
        public RunChapterDefinition Chapter => chapter;
        public BattleController Battle => battle;
        public BattleView BattleView => battleView;
        public RunView View => view;
        public SaveMenuView SaveMenu => saveMenu;
        public bool IsAtTitle { get; private set; } = true;
        public bool IsPaused { get; private set; }
        public bool HasPendingSave { get; private set; }
        public bool CanContinue
        {
            get
            {
                RunProgress available = IsAtTitle ? savePreview : Progress;
                return !HasPendingSave && available != null && available.stage != RunStage.Won && available.stage != RunStage.Lost;
            }
        }
        public string MenuMessage { get; private set; } = string.Empty;
        public string SaveStatusText => saveStatus;
        private bool CanAdvance => initialized && !IsAtTitle && !IsPaused && !HasPendingSave && !battle.IsPresenting;
        public string SaveSummary
        {
            get
            {
                RunProgress available = IsAtTitle ? savePreview : Progress;
                if (available == null) return "暂无可继续的冒险";
                string state = available.stage == RunStage.Won ? "已通关" : available.stage == RunStage.Lost ? "已败北" : "进行中";
                string time = DateTimeOffset.TryParse(available.savedAtUtc, out DateTimeOffset saved)
                    ? saved.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "未知";
                return $"{chapter.displayName} · {state}\n已完成 {available.completedNodeIds.Count}/{available.map.battleCount} 战 · 队伍 {available.party.allies.Count}/4\n最后保存 {time} · 游玩 {(int)(available.playedSeconds / 60)} 分钟";
            }
        }
        public string LastMessage { get; private set; } = string.Empty;
        public string SavePath => saves == null ? string.Empty : saves.MainPath;
        public bool IsInitialized => initialized;
        public RunMapNode CurrentNode => Progress == null ? null : Progress.map.GetNode(Progress.currentNodeId);

        private IEnumerator Start()
        {
            if (chapter == null || battle == null || battleView == null || view == null || saveMenu == null)
            { Debug.LogError("RunController 的章节、战斗、局内或存档菜单引用缺失。", this); yield break; }
            while (!battle.IsInitialized) yield return null;
            string directory = Argument("-runSaveDirectory", Path.Combine(Application.persistentDataPath, "CardCards", chapter.chapterId));
            saves = new RunSaveService(directory);
            battleView.SuppressResultPanel = true;
            battle.BattleStarting += OnBattleStarting;
            battle.BattleEnded += OnBattleEnded;
            battle.PartyChanged += OnPartyChanged;
            battleView.ResultPresentationComplete += OnResultPresentationComplete;
            view.Initialize(this);
            saveMenu.Initialize(this);
            initialized = true;
            Application.wantsToQuit += HandleWantsToQuit;
            RefreshSavePreview();
            RefreshMenuState();
        }

        private void OnDestroy()
        {
            Application.wantsToQuit -= HandleWantsToQuit;
            if (battle != null)
            {
                battle.BattleStarting -= OnBattleStarting;
                battle.BattleEnded -= OnBattleEnded;
                battle.PartyChanged -= OnPartyChanged;
            }
            if (battleView != null) battleView.ResultPresentationComplete -= OnResultPresentationComplete;
        }

        private void OnResultPresentationComplete()
        {
            if (initialized && !IsAtTitle) view.Refresh();
        }

        public void StartNewRun(int? chosenSeed = null)
        {
            if (!initialized || HasPendingSave) return;
            changingState = true;
            try
            {
                int seed = chosenSeed ?? unchecked((int)DateTime.UtcNow.Ticks ^ Guid.NewGuid().GetHashCode());
                RunMap map = CreateMap(seed);
                var next = new RunProgress
                {
                    seed = seed, map = map,
                    randomState = new RunRandom(seed).State,
                    stage = RunStage.Map, party = CreateInitialParty()
                };
                // Construct and validate every runtime object before replacing the previous adventure.
                BuildRestoredParty(next.party, null, out var units, out var backpack, out var enemies);
                if (!saves.ReplaceWithNewRun(next, out string error))
                { MenuMessage = "新冒险未创建，原进度已保留。" + error; saveMenu.Refresh(); return; }
                if (!battle.RestoreParty(units, backpack, enemies)) throw new InvalidOperationException("无法接入新队伍。");
                Progress = next;
                IsAtTitle = false;
                IsPaused = false;
                HasPendingSave = false;
                MenuMessage = error;
                MarkSaved();
                battle.SetExternalEquipmentPermission(false);
                view.ResetSelection();
                LastMessage = "选择第一场战斗的路线。";
                view.Refresh();
                RefreshMenuState();
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            { MenuMessage = "无法开始新冒险：" + exception.Message; saveMenu.Refresh(); }
            finally { changingState = false; }
        }

        private RunPartySnapshot CreateInitialParty()
        {
            if (chapter.partyTemplate == null || !chapter.partyTemplate.TryValidate(out string validation))
                throw new InvalidOperationException("初始队伍配置无效。");
            var units = new List<BattleUnitState>();
            if (chapter.usePressureEncounters)
            {
                AllyDefinition first = chapter.FindAlly(chapter.initialAllyId);
                if (first == null) throw new InvalidOperationException("开局角色配置不存在。");
                units.Add(new BattleUnitState(first));
                foreach (AllyDefinition ally in chapter.partyTemplate.allies)
                    if (units.Count < chapter.initialPartySize && ally != first) units.Add(new BattleUnitState(ally));
            }
            else foreach (AllyDefinition ally in chapter.partyTemplate.allies) units.Add(new BattleUnitState(ally));
            var backpack = new InventoryGridState(5, 3, "全队背包");
            foreach (EquipmentDefinition definition in chapter.partyTemplate.backpackEquipment)
            {
                var item = new EquipmentInstance(definition);
                if (!backpack.TryFindSpace(item, false, out int x, out int y) || !backpack.TryAdd(item, x, y, false, out _))
                    throw new InvalidOperationException("初始背包放不下全部装备。");
            }
            return CaptureParty(units, backpack);
        }

        public bool Resume()
        {
            if (!initialized || HasPendingSave) return false;
            if (!saves.TryLoad(out RunProgress loaded, out string error))
            {
                MenuMessage = error;
                saveMenu.Refresh();
                return false;
            }
            changingState = true;
            try
            {
                RestoreParty(loaded.party, loaded.map.GetNode(loaded.currentNodeId));
                Progress = loaded;
                IsAtTitle = false;
                IsPaused = false;
                if (loaded.stage != RunStage.Preparation)
                    battle.RestoreSettlementPhase(loaded.stage == RunStage.Lost ? BattlePhase.Defeat : BattlePhase.Victory);
                battle.SetExternalEquipmentPermission(loaded.stage == RunStage.Rewards);
                LastMessage = string.IsNullOrEmpty(error) ? "已继续上次旅程。" : error;
                MenuMessage = error;
                view.ResetSelection();
                view.Refresh();
                RefreshMenuState();
                return true;
            }
            catch (Exception exception)
            {
                MenuMessage = "存档所需的角色、装备或技能配置无法接入当前章节，原文件已保留：" + exception.Message;
                saveMenu.Refresh();
                return false;
            }
            finally { changingState = false; }
        }

        public bool EnterNode(string id)
        {
            if (!CanAdvance || Progress == null || Progress.stage != RunStage.Map) return false;
            RunMapNode node = Progress.map.GetNode(id);
            if (node == null || !Progress.map.GetAvailableNodes(Progress.currentNodeId).Contains(node)) return false;
            RunEncounterDefinition encounter = chapter.EncounterFor(node);
            if (encounter == null || encounter.enemies == null) { Show("该节点缺少敌方编成。" ); return false; }
            changingState = true;
            try
            {
                if (!battle.BeginEncounter(encounter.enemies)) { Show("无法开始本次遭遇。" ); return false; }
                Progress.currentNodeId = id;
                Progress.stage = RunStage.Preparation;
                Progress.rewards = null;
                Progress.party = CaptureParty();
                Progress.battleCheckpoint = Progress.party.Clone();
                LastMessage = $"第 {node.layer + 1}/{Progress.map.battleCount} 战 · {encounter.displayName}：整备好后开始战斗。";
                bool saved = Save();
                view.Refresh();
                return saved;
            }
            finally { changingState = false; }
        }

        private void OnBattleStarting()
        {
            if (changingState || !CanAdvance || Progress == null || Progress.stage != RunStage.Preparation) return;
            Progress.party = CaptureParty();
            Progress.battleCheckpoint = Progress.party.Clone();
            Progress.stage = RunStage.Battle;
            LastMessage = $"第 {CurrentNode.layer + 1}/{Progress.map.battleCount} 战";
            if (!Save()) Progress.stage = RunStage.Preparation;
            view.Refresh();
        }

        private void OnBattleEnded(BattlePhase result)
        {
            if (changingState || Progress == null || Progress.stage != RunStage.Battle) return;
            Progress.party = CaptureParty();
            if (result == BattlePhase.Defeat)
            {
                Progress.stage = RunStage.Lost;
                LastMessage = "我方全灭，本局结束。";
                Save();
            }
            else if (result == BattlePhase.Victory)
            {
                if (Progress.completedNodeIds.Contains(Progress.currentNodeId)) return;
                foreach (BattleUnitState ally in battle.Allies) ally.ReviveAfterBattle();
                Progress.party = CaptureParty();
                Progress.completedNodeIds.Add(Progress.currentNodeId);
                int tier = chapter.rewardTiers[CurrentNode.layer];
                var equipment = new List<string>();
                foreach (EquipmentDefinition definition in chapter.rewardEquipment)
                    if (definition != null && (int)definition.rarity + 1 == tier) equipment.Add(definition.contentId);
                var skills = new List<RunSkillRewardEntry>();
                foreach (SkillDefinition definition in chapter.skills)
                    if (definition != null && (int)definition.rarity + 1 == tier)
                        skills.Add(new RunSkillRewardEntry(definition.contentId, ProfessionCategory(definition.requiredProfession)));
                var random = new RunRandom(Progress.randomState);
                Progress.rewards = RunRewardService.Generate(random, equipment, skills);
                Progress.rewards.nodeId = Progress.currentNodeId;
                int completed = Progress.completedNodeIds.Count;
                if (chapter.usePressureEncounters && (completed == 4 || completed == 8 || completed == 16))
                {
                    Progress.rewards.recruitRequired = true;
                    var candidates = new List<string>();
                    foreach (AllyDefinition ally in chapter.partyTemplate.allies)
                        if (ally != null && !candidates.Contains(ally.contentId)) candidates.Add(ally.contentId);
                    if (candidates.Count < 3) throw new InvalidOperationException("招募池至少需要三个不同角色配置。");
                    for (int i = 0; i < 3; i++)
                    {
                        int index = random.Next(candidates.Count);
                        Progress.rewards.recruitOptions.Add(candidates[index]);
                        candidates.RemoveAt(index);
                    }
                }
                Progress.randomState = random.State;
                Progress.stage = RunStage.Rewards;
                battle.SetExternalEquipmentPermission(true);
                LastMessage = Progress.rewards.IsRecruitmentComplete
                    ? "战斗胜利。倒下队友以 1 点生命回归；两组奖励分别领取一项，或分别跳过。"
                    : "战斗胜利。倒下队友已回归，请先选择一名角色加入队伍。";
                view.ResetSelection();
                Save();
            }
            view.Refresh();
        }

        private void OnPartyChanged()
        {
            if (changingState || rewardTransaction || !CanAdvance || Progress == null) return;
            if (Progress.stage != RunStage.Preparation && Progress.stage != RunStage.Rewards) return;
            Progress.party = CaptureParty();
            Save();
            view.Refresh();
        }

        public bool ClaimEquipment(int index)
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards == null || !rewards.IsRecruitmentComplete || rewards.equipmentResolved || index < 0 || index >= rewards.equipmentOptions.Count) return false;
            EquipmentDefinition definition = chapter.FindEquipment(rewards.equipmentOptions[index]);
            rewardTransaction = true;
            try
            {
                string error = string.Empty;
                if (definition == null || !battle.TryGrantEquipment(definition, out error))
                { Show(definition == null ? "装备定义不存在。" : error); return false; }
                if (!rewards.TryResolveEquipment(definition.contentId, out error)) throw new InvalidOperationException(error);
                LastMessage = $"已领取 {definition.displayName}。";
                return CommitReward();
            }
            finally { rewardTransaction = false; }
        }

        public bool ClaimSkill(string id, int allyIndex)
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards == null || !rewards.IsRecruitmentComplete || rewards.skillResolved || !rewards.skillOptions.Contains(id) ||
                allyIndex < 0 || allyIndex >= battle.Allies.Count) return false;
            SkillDefinition skill = chapter.FindSkill(id);
            BattleUnitState ally = battle.Allies[allyIndex];
            rewardTransaction = true;
            try
            {
                string error = string.Empty;
                if (skill == null || !ally.IsAlive || !battle.TryEquipSkill(ally, skill, out error))
                { Show(skill == null ? "技能定义不存在。" : !ally.IsAlive ? "阵亡角色不能接收技能。" : error); return false; }
                if (!rewards.TryResolveSkill(id, out error)) throw new InvalidOperationException(error);
                LastMessage = $"{ally.Name} 已装配 {skill.displayName}。";
                return CommitReward();
            }
            finally { rewardTransaction = false; }
        }

        public void SkipEquipment()
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards != null && rewards.IsRecruitmentComplete && rewards.TryResolveEquipment(null, out _))
            { LastMessage = "已跳过装备奖励。"; CommitReward(); }
        }

        public void SkipSkill()
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards != null && rewards.IsRecruitmentComplete && rewards.TryResolveSkill(null, out _))
            { LastMessage = "已跳过技能奖励，原技能保留。"; CommitReward(); }
        }

        public void ContinueAfterRewards()
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards == null || !rewards.IsComplete) return;
            Progress.party = CaptureParty();
            bool finalBattle = CurrentNode.layer == Progress.map.battleCount - 1;
            Progress.stage = finalBattle ? RunStage.Won : RunStage.Map;
            battle.SetExternalEquipmentPermission(false);
            LastMessage = finalBattle ? "最终 Boss 已击败，二十四战旅程完成。"
                : CurrentNode.isBoss ? "阶段 Boss 已击败，进入下一张地图。" : "选择下一场相连的战斗。";
            view.ResetSelection();
            Save();
            view.Refresh();
        }

        private RunRewardState ActiveRewards() => CanAdvance && !rewardTransaction && Progress != null && Progress.stage == RunStage.Rewards ? Progress.rewards : null;
        private bool CommitReward() { Progress.party = CaptureParty(); bool saved = Save(); view.Refresh(); return saved; }

        public bool ClaimRecruit(int index)
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards == null || rewards.IsRecruitmentComplete || index < 0 || index >= rewards.recruitOptions.Count || battle.Allies.Count >= 4)
                return false;
            AllyDefinition definition = chapter.FindAlly(rewards.recruitOptions[index]);
            rewardTransaction = true;
            try
            {
                string error = string.Empty;
                if (definition == null || !battle.TryRecruit(definition, out error))
                { Show(definition == null ? "招募角色配置不存在。" : error); return false; }
                if (!rewards.TryResolveRecruit(definition.contentId, out error)) throw new InvalidOperationException(error);
                LastMessage = $"{definition.name} 已加入，队伍 {battle.Allies.Count}/4 人。现在领取装备与技能奖励。";
                return CommitReward();
            }
            finally { rewardTransaction = false; }
        }

        private RunMap CreateMap(int seed)
        {
            return chapter.usePressureEncounters ? RunMapGenerator.Generate(seed, 3, 24, 8) : RunMapGenerator.Generate(seed);
        }

        public RunPartySnapshot CaptureParty()
        {
            return CaptureParty(battle.Allies, battle.Backpack);
        }

        private static RunPartySnapshot CaptureParty(IReadOnlyList<BattleUnitState> allies, InventoryGridState backpack)
        {
            var snapshot = new RunPartySnapshot();
            for (int i = 0; i < allies.Count; i++)
            {
                BattleUnitState unit = allies[i];
                var ally = new RunAllySnapshot
                {
                    definitionId = unit.SourceDefinition.contentId, instanceId = unit.InstanceId,
                    formationIndex = i, health = unit.CurrentHealth, armor = unit.CurrentArmor,
                    isBack = unit.IsBack, frontReversed = unit.IsRotated,
                    skillId = unit.EquippedSkill == null ? string.Empty : unit.EquippedSkill.contentId
                };
                for (int slot = 0; slot < unit.EquipmentGrids.Count; slot++)
                    foreach (InventoryPlacement placement in unit.EquipmentGrids[slot].Placements)
                        ally.equipment.Add(new RunEquippedItemSnapshot
                        {
                            slotIndex = slot, definitionId = placement.Item.Definition.contentId,
                            instanceId = placement.Item.Id, x = placement.X, y = placement.Y, rotated = placement.Item.Rotated
                        });
                snapshot.allies.Add(ally);
            }
            foreach (InventoryPlacement placement in backpack.Placements)
                snapshot.backpack.Add(new RunItemSnapshot
                {
                    definitionId = placement.Item.Definition.contentId, instanceId = placement.Item.Id,
                    x = placement.X, y = placement.Y, rotated = placement.Item.Rotated
                });
            return snapshot;
        }

        private void RestoreParty(RunPartySnapshot snapshot, RunMapNode node)
        {
            BuildRestoredParty(snapshot, node, out var units, out var backpack, out var enemies);
            if (!battle.RestoreParty(units, backpack, enemies)) throw new InvalidOperationException("无法恢复战斗队伍。");
        }

        private void BuildRestoredParty(RunPartySnapshot snapshot, RunMapNode node,
            out List<BattleUnitState> units, out InventoryGridState backpack, out EnemyDefinition[] enemies)
        {
            units = new List<BattleUnitState>();
            var ordered = new List<RunAllySnapshot>(snapshot.allies);
            ordered.Sort((a, b) => a.formationIndex.CompareTo(b.formationIndex));
            foreach (RunAllySnapshot saved in ordered)
            {
                AllyDefinition definition = chapter.FindAlly(saved.definitionId);
                if (definition == null) throw new InvalidOperationException("角色定义缺失：" + saved.definitionId);
                var unit = new BattleUnitState(definition, false, saved.instanceId);
                foreach (RunEquippedItemSnapshot item in saved.equipment)
                {
                    if (item.slotIndex >= unit.EquipmentGrids.Count) throw new InvalidOperationException("装备槽无效。" );
                    AddRestoredItem(unit.EquipmentGrids[item.slotIndex], item);
                }
                SkillDefinition skill = string.IsNullOrEmpty(saved.skillId) ? null : chapter.FindSkill(saved.skillId);
                if (!string.IsNullOrEmpty(saved.skillId) && skill == null) throw new InvalidOperationException("技能定义缺失：" + saved.skillId);
                unit.RestorePersistentState(saved.health, saved.armor, saved.isBack, saved.frontReversed, skill);
                units.Add(unit);
            }
            backpack = new InventoryGridState(5, 3, "全队背包");
            foreach (RunItemSnapshot item in snapshot.backpack) AddRestoredItem(backpack, item);
            enemies = node == null ? chapter.partyTemplate.enemies : chapter.EncounterFor(node)?.enemies;
            if (enemies == null || enemies.Length < 1 || enemies.Length > 4)
                throw new InvalidOperationException("遭遇配置缺失。");
            foreach (EnemyDefinition enemy in enemies)
                if (enemy == null || !enemy.TryValidate(out _)) throw new InvalidOperationException("敌方配置无效。");
        }

        private void AddRestoredItem(InventoryGridState grid, RunItemSnapshot saved)
        {
            EquipmentDefinition definition = chapter.FindEquipment(saved.definitionId);
            if (definition == null) throw new InvalidOperationException("装备定义缺失：" + saved.definitionId);
            var item = new EquipmentInstance(definition, saved.instanceId);
            if (!grid.TryAdd(item, saved.x, saved.y, saved.rotated, out string error)) throw new InvalidOperationException(error);
        }

        public bool Save()
        {
            if (Progress == null || saves == null) return false;
            bool success = saves.Save(Progress, out string error);
            if (!success)
            {
                HasPendingSave = true;
                IsPaused = true;
                MenuMessage = "进度尚未保存，请重试。当前操作结果仍保留，重试不会重复领取奖励。\n" + error;
                LastMessage = "保存失败：" + error;
                saveStatus = "保存失败 · 请重试";
                Debug.LogWarning(LastMessage, this);
                battleView.CancelTransientInteractions();
            }
            else
            {
                if (HasPendingSave) LastMessage = "进度已成功保存，可以继续冒险。";
                HasPendingSave = false;
                MenuMessage = error;
                MarkSaved();
            }
            RefreshMenuState();
            return success;
        }

        public bool ContinueRun()
        {
            if (!initialized || !IsAtTitle || HasPendingSave) return false;
            RefreshSavePreview();
            if (!CanContinue) { saveMenu.Refresh(); return false; }
            return Resume();
        }

        public void OpenPauseMenu()
        {
            if (!initialized || IsAtTitle || Progress == null) return;
            battleView.CancelTransientInteractions();
            view.CloseTransientDetails();
            IsPaused = true;
            RefreshMenuState();
        }

        public void ClosePauseMenu()
        {
            if (!initialized || IsAtTitle || HasPendingSave) return;
            IsPaused = false;
            MenuMessage = string.Empty;
            RefreshMenuState();
        }

        public bool RetrySave()
        {
            if (!initialized || IsAtTitle || Progress == null) return false;
            bool success = Save();
            if (success) view.Refresh();
            return success;
        }

        public bool SaveAndReturnToTitle()
        {
            if (!initialized || HasPendingSave) return false;
            if (IsAtTitle) return true;
            if (!SaveCurrentForExit()) return false;
            battleView.CancelTransitions();
            IsAtTitle = true;
            IsPaused = false;
            Progress = null;
            view.ResetSelection();
            view.Refresh();
            RefreshSavePreview();
            RefreshMenuState();
            return true;
        }

        public bool SaveAndQuit()
        {
            if (!initialized || HasPendingSave) return false;
            if (!IsAtTitle && !SaveCurrentForExit()) return false;
            allowQuit = true;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
            return true;
        }

        private bool SaveCurrentForExit()
        {
            if (Progress == null) return false;
            battleView.CancelTransientInteractions();
            // Combat mutations are intentionally excluded: this save resumes at the battle checkpoint.
            if (Progress.stage != RunStage.Battle) Progress.party = CaptureParty();
            return Save();
        }

        private void RefreshSavePreview()
        {
            savePreview = null;
            if (!saves.TryLoad(out RunProgress loaded, out string error))
            { MenuMessage = error; return; }
            try
            {
                BuildRestoredParty(loaded.party, loaded.map.GetNode(loaded.currentNodeId), out _, out _, out _);
                savePreview = loaded;
                MenuMessage = error;
            }
            catch (Exception exception)
            {
                MenuMessage = "存档所需的角色、装备或技能配置缺失，原文件已保留：" + exception.Message;
            }
        }

        private void RefreshMenuState()
        {
            if (!initialized) return;
            battle.SetSuspended(IsAtTitle || IsPaused || HasPendingSave);
            if (saveMenu != null) saveMenu.Refresh();
        }

        private void MarkSaved()
        {
            saveStatus = "已保存";
            savedHintUntil = Time.realtimeSinceStartup + 3f;
        }

        private void Update()
        {
            if (!initialized) return;
            if (Progress != null && !IsAtTitle && !IsPaused && !HasPendingSave &&
                Progress.stage != RunStage.Won && Progress.stage != RunStage.Lost)
                Progress.playedSeconds += Time.unscaledDeltaTime;
            if (!HasPendingSave && saveStatus.Length > 0 && Time.realtimeSinceStartup > savedHintUntil)
            { saveStatus = string.Empty; saveMenu.Refresh(); }
        }

        private bool HandleWantsToQuit()
        {
            if (allowQuit || !initialized || IsAtTitle) return true;
            if (HasPendingSave || !SaveCurrentForExit()) return false;
            allowQuit = true;
            return true;
        }

        private void Show(string message) { LastMessage = message; if (view != null) view.Refresh(); }
        private void OnApplicationQuit()
        {
            // Edit Mode's Stop button does not run wantsToQuit. Keep that path best effort.
            if (!allowQuit && initialized && !IsAtTitle && Progress != null) SaveCurrentForExit();
        }

        private static int ProfessionCategory(string id)
        {
            switch (id) { case "melee": return 0; case "ranged": return 1; case "shield": return 2; case "support": return 3; default: return -1; }
        }

        private static string Argument(string name, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
            return fallback;
        }
    }
}
