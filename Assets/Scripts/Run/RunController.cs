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
                if (available == null) return LegacySaveExists ? "旧祝福与更早规则冒险已保留，不能在轮盘规则中继续；请开始新冒险。" : "暂无可继续的冒险";
                string state = available.stage == RunStage.Won ? "已通关" : available.stage == RunStage.Lost ? "已败北" : "进行中";
                string time = DateTimeOffset.TryParse(available.savedAtUtc, out DateTimeOffset saved)
                    ? saved.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "未知";
                return $"{chapter.displayName} · {state}\n已完成 {available.completedNodeIds.Count}/{available.map.battleCount} 战 · 队伍 {available.party.allies.Count}/4\n最后保存 {time} · 游玩 {(int)(available.playedSeconds / 60)} 分钟";
            }
        }
        public string LastMessage { get; private set; } = string.Empty;
        public string SavePath => saves == null ? string.Empty : saves.MainPath;
        public bool LegacySaveExists
        {
            get
            {
                // Existence checks only: never load, migrate or rewrite another ruleset's saves.
                foreach (string legacyChapter in new[] { "forest_blessings_v1", "forest_run_24_v2", "forest_chapter_1", "forest_chapter_1_draft" })
                {
                    string path = Path.Combine(Application.persistentDataPath, "CardCards", legacyChapter, "run.json");
                    if (File.Exists(path) || File.Exists(path + ".bak") || File.Exists(path + ".terminal") ||
                        File.Exists(path + ".terminal.bak")) return true;
                }
                return false;
            }
        }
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
                battle.CancelPendingWheel();
                battle.BattleStarting -= OnBattleStarting;
                battle.BattleEnded -= OnBattleEnded;
                battle.PartyChanged -= OnPartyChanged;
            }
            if (battleView != null) battleView.ResultPresentationComplete -= OnResultPresentationComplete;
        }

        private void OnResultPresentationComplete()
        {
            if (!initialized || IsAtTitle) return;
            // Keep defeated battle objects until their individual dissolve has finished.
            battle.RemoveFallenAlliesAfterBattle();
            view.Refresh();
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
                var startingRandom = new RunRandom(next.randomState);
                next.startingBlessingResolved = false;
                foreach (BattleActionKind action in new[] { BattleActionKind.Standby, BattleActionKind.Rotate, BattleActionKind.Flip })
                {
                    var options = new List<SkillDefinition>();
                    foreach (SkillDefinition blessing in chapter.skills)
                        if (blessing != null && (int)blessing.rarity == 0 && blessing.triggers.Length == 1 && blessing.triggers[0].action == action)
                            options.Add(blessing);
                    if (options.Count == 0) throw new InvalidOperationException("缺少对应操作的普通开局祝福：" + action);
                    next.startingBlessingOptions.Add(options[startingRandom.Next(options.Count)].contentId);
                }
                next.randomState = startingRandom.State;
                // Construct and validate every runtime object before replacing the previous adventure.
                BuildRestoredParty(next.party, null, out var units, out var backpack, out var enemies);
                if (!saves.ReplaceWithNewRun(next, out string error))
                { MenuMessage = "新冒险未创建，原进度已保留。" + error; saveMenu.Refresh(); return; }
                if (!battle.RestoreParty(units, backpack, enemies)) throw new InvalidOperationException("无法接入新队伍。");
                battle.ConfigureWheelContext(seed, string.Empty);
                Progress = next;
                IsAtTitle = false;
                IsPaused = false;
                HasPendingSave = false;
                MenuMessage = error;
                MarkSaved();
                battle.SetExternalEquipmentPermission(false);
                view.ResetSelection();
                LastMessage = "先为初始角色选择一个普通祝福；三个选项分别对应静置、旋转、翻面。";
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
                RestoreParty(loaded.party, loaded.map.GetNode(loaded.currentNodeId), loaded.stage == RunStage.Lost);
                battle.ConfigureWheelContext(loaded.seed, loaded.currentNodeId);
                Progress = loaded;
                IsAtTitle = false;
                IsPaused = false;
                if (loaded.stage != RunStage.Preparation)
                    battle.RestoreSettlementPhase(loaded.stage == RunStage.Lost ? BattlePhase.Defeat : BattlePhase.Victory);
                battle.SetExternalEquipmentPermission(loaded.stage == RunStage.Rewards || loaded.ChoosingStartingBlessing);
                LastMessage = string.IsNullOrEmpty(error) ? "已继续上次旅程。" : error;
                MenuMessage = error;
                view.ResetSelection();
                view.Refresh();
                RefreshMenuState();
                return true;
            }
            catch (Exception exception)
            {
                MenuMessage = "存档所需的角色、装备或祝福配置无法接入当前章节，原文件已保留：" + exception.Message;
                saveMenu.Refresh();
                return false;
            }
            finally { changingState = false; }
        }

        public bool EnterNode(string id)
        {
            if (!CanAdvance || Progress == null || Progress.stage != RunStage.Map || Progress.ChoosingStartingBlessing) return false;
            RunMapNode node = Progress.map.GetNode(id);
            if (node == null || !Progress.map.GetAvailableNodes(Progress.currentNodeId).Contains(node)) return false;
            RunEncounterDefinition encounter = chapter.EncounterFor(node);
            if (encounter == null || encounter.enemies == null) { Show("该节点缺少敌方编成。" ); return false; }
            changingState = true;
            try
            {
                if (!battle.BeginEncounter(encounter.enemies)) { Show("无法开始本次遭遇。" ); return false; }
                battle.ConfigureWheelContext(Progress.seed, id);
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
                int battleNumber = CurrentNode.layer + 1;
                foreach (BattleUnitState ally in battle.Allies)
                {
                    if (!ally.IsAlive) continue;
                    ally.ClearArmor();
                    if (battleNumber == 8 || battleNumber == 16)
                        ally.Heal(Mathf.Max(0, ally.MaxHealth / 2 - ally.CurrentHealth));
                    else ally.Heal(battleNumber == 4 || battleNumber == 12 || battleNumber == 20 ? 4 : 2);
                }
                Progress.party = CaptureParty();
                Progress.completedNodeIds.Add(Progress.currentNodeId);
                int tier = chapter.rewardTiers[CurrentNode.layer];
                var equipment = new List<string>();
                foreach (EquipmentDefinition definition in chapter.rewardEquipment)
                    if (definition != null && (int)definition.rarity + 1 == tier) equipment.Add(definition.contentId);
                var skills = new List<RunSkillRewardEntry>();
                foreach (SkillDefinition definition in chapter.skills)
                    if (definition != null && definition.triggers != null && definition.triggers.Length == 1)
                    {
                        bool empty = false;
                        foreach (BattleUnitState ally in battle.Allies)
                            if (ally.IsAlive && ally.GetBlessing(definition.triggers[0].action) == null) empty = true;
                        skills.Add(new RunSkillRewardEntry(definition.contentId, -1) { rarity = (int)definition.rarity, fillsEmptySlot = empty });
                    }
                var random = new RunRandom(Progress.randomState);
                Progress.rewards = RunRewardService.Generate(random, equipment, skills, 3, CurrentNode.layer / 8, CurrentNode.isBoss ? 3 : battleNumber == 4 || battleNumber == 12 || battleNumber == 20 ? 2 : 0);
                Progress.rewards.nodeId = Progress.currentNodeId;
                int completed = Progress.completedNodeIds.Count;
                if (chapter.usePressureEncounters && (completed == 4 || completed == 8 || completed == 16))
                {
                    Progress.rewards.recruitRequired = true;
                    var normal = skills.FindAll(x => x.rarity == 0);
                    Progress.rewards.recruitBlessingOptions = RunRewardService.Generate(random, null, normal).skillOptions;
                    if (Progress.rewards.recruitBlessingOptions.Count != 3) throw new InvalidOperationException("普通招募祝福不足三个。");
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
                    ? "战斗胜利。阵亡角色及其装备、祝福已失去；两组奖励分别领取一项，或分别跳过。"
                    : "战斗胜利。阵亡角色及其装备、祝福已失去，请先选择一名角色加入队伍。";
                view.ResetSelection();
                Save();
            }
            if (battleView == null || !battleView.IsResultPresentationPlaying)
                battle.RemoveFallenAlliesAfterBattle();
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
            if (rewards == null || !rewards.IsRecruitmentComplete || rewards.ChoosingRecruitBlessing || rewards.equipmentResolved || index < 0 || index >= rewards.equipmentOptions.Count) return false;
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
            if (CanAdvance && Progress != null && Progress.ChoosingStartingBlessing)
            {
                if (allyIndex != 0 || !Progress.startingBlessingOptions.Contains(id)) return false;
                SkillDefinition blessing = chapter.FindSkill(id);
                rewardTransaction = true;
                try
                {
                    if (!battle.TryEquipSkill(battle.Allies[0], blessing, out string error)) { Show(error); return false; }
                    Progress.chosenStartingBlessingId = id;
                    Progress.startingBlessingResolved = true;
                    battle.SetExternalEquipmentPermission(false);
                    LastMessage = "开局祝福已装配，选择第一场战斗的路线。";
                    view.ResetSelection();
                    return CommitReward();
                }
                finally { rewardTransaction = false; }
            }
            RunRewardState rewards = ActiveRewards();
            if (rewards == null || !rewards.IsRecruitmentComplete ||
                (rewards.ChoosingRecruitBlessing ? !rewards.recruitBlessingOptions.Contains(id) || allyIndex != battle.Allies.Count - 1
                    : rewards.skillResolved || !rewards.skillOptions.Contains(id)) ||
                allyIndex < 0 || allyIndex >= battle.Allies.Count) return false;
            SkillDefinition skill = chapter.FindSkill(id);
            BattleUnitState ally = battle.Allies[allyIndex];
            rewardTransaction = true;
            try
            {
                string error = string.Empty;
                if (skill == null || !ally.IsAlive || !battle.TryEquipSkill(ally, skill, out error))
                { Show(skill == null ? "祝福定义不存在。" : !ally.IsAlive ? "阵亡角色不能接收祝福。" : error); return false; }
                if (rewards.ChoosingRecruitBlessing)
                {
                    rewards.chosenRecruitBlessingId = id;
                    rewards.recruitBlessingResolved = true;
                }
                else if (!rewards.TryResolveSkill(id, out error)) throw new InvalidOperationException(error);
                LastMessage = $"{ally.Name} 已装配 {skill.displayName}。";
                view.ResetSelection();
                return CommitReward();
            }
            finally { rewardTransaction = false; }
        }

        public void SkipEquipment()
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards != null && rewards.IsRecruitmentComplete && !rewards.ChoosingRecruitBlessing && rewards.TryResolveEquipment(null, out _))
            { LastMessage = "已跳过装备奖励。"; CommitReward(); }
        }

        public void SkipSkill()
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards != null && rewards.IsRecruitmentComplete && !rewards.ChoosingRecruitBlessing && rewards.TryResolveSkill(null, out _))
            { LastMessage = "已跳过祝福奖励，原祝福保留。"; CommitReward(); }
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
            if (rewards == null || rewards.recruitResolved || rewards.IsRecruitmentComplete || index < 0 || index >= rewards.recruitOptions.Count || battle.Allies.Count >= 4)
                return false;
            AllyDefinition definition = chapter.FindAlly(rewards.recruitOptions[index]);
            rewardTransaction = true;
            try
            {
                string error = string.Empty;
                if (definition == null || !battle.TryRecruit(definition, out error))
                { Show(definition == null ? "招募角色配置不存在。" : error); return false; }
                if (!rewards.TryResolveRecruit(definition.contentId, out error)) throw new InvalidOperationException(error);
                LastMessage = $"{definition.name} 已加入，队伍 {battle.Allies.Count}/4 人。请先为新队员选择一个普通祝福，再领取本战奖励。";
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

        internal static RunPartySnapshot CaptureParty(IReadOnlyList<BattleUnitState> allies, InventoryGridState backpack)
        {
            var snapshot = new RunPartySnapshot();
            for (int i = 0; i < allies.Count; i++)
            {
                BattleUnitState unit = allies[i];
                // Equipment and blessings belong to this instance; neither is moved to the shared backpack.
                if (!unit.IsAlive) continue;
                var ally = new RunAllySnapshot
                {
                    definitionId = unit.SourceDefinition.contentId, instanceId = unit.InstanceId,
                    formationIndex = snapshot.allies.Count, health = unit.CurrentHealth, armor = unit.CurrentArmor,
                    isBack = unit.IsBack, frontReversed = unit.IsRotated,
                    blessingIds = new[] {
                        unit.Blessings[0] == null ? string.Empty : unit.Blessings[0].contentId,
                        unit.Blessings[1] == null ? string.Empty : unit.Blessings[1].contentId,
                        unit.Blessings[2] == null ? string.Empty : unit.Blessings[2].contentId }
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

        private void RestoreParty(RunPartySnapshot snapshot, RunMapNode node, bool allowEmptyParty = false)
        {
            BuildRestoredParty(snapshot, node, out var units, out var backpack, out var enemies);
            if (!battle.RestoreParty(units, backpack, enemies, allowEmptyParty)) throw new InvalidOperationException("无法恢复战斗队伍。");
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
                var blessings = new SkillDefinition[3];
                if (saved.blessingIds == null || saved.blessingIds.Length != 3) throw new InvalidOperationException("祝福槽存档缺失。");
                for (int slot = 0; slot < 3; slot++)
                {
                    string id = saved.blessingIds[slot];
                    blessings[slot] = string.IsNullOrEmpty(id) ? null : chapter.FindSkill(id);
                    if (!string.IsNullOrEmpty(id) && blessings[slot] == null) throw new InvalidOperationException("祝福定义缺失：" + id);
                    if (blessings[slot] != null && (blessings[slot].triggers == null || blessings[slot].triggers.Length != 1 ||
                        (int)blessings[slot].triggers[0].action != slot)) throw new InvalidOperationException("祝福操作槽不匹配：" + id);
                }
                unit.RestorePersistentState(saved.health, saved.armor, saved.isBack, saved.frontReversed, null);
                unit.RestoreBlessings(blessings);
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
            battle.CancelPendingWheel();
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
            battle.CancelPendingWheel();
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
                MenuMessage = "存档所需的角色、装备或祝福配置缺失，原文件已保留：" + exception.Message;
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
            battle.CancelPendingWheel();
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
