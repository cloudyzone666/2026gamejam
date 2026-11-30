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
        private RunSaveService saves;
        private bool changingState;
        private bool initialized;
        private bool rewardTransaction;
        public RunProgress Progress { get; private set; }
        public RunChapterDefinition Chapter => chapter;
        public BattleController Battle => battle;
        public BattleView BattleView => battleView;
        public RunView View => view;
        public string LastMessage { get; private set; } = string.Empty;
        public string SavePath => saves == null ? string.Empty : saves.MainPath;
        public bool IsInitialized => initialized;
        public RunMapNode CurrentNode => Progress == null ? null : Progress.map.GetNode(Progress.currentNodeId);

        private IEnumerator Start()
        {
            if (chapter == null || battle == null || battleView == null || view == null)
            { Debug.LogError("RunController 的章节、战斗或界面引用缺失。", this); yield break; }
            while (!battle.IsInitialized) yield return null;
            string directory = Argument("-runSaveDirectory", Path.Combine(Application.persistentDataPath, "CardCards", chapter.chapterId));
            saves = new RunSaveService(directory);
            battleView.SuppressResultPanel = true;
            battle.BattleStarting += OnBattleStarting;
            battle.BattleEnded += OnBattleEnded;
            battle.PartyChanged += OnPartyChanged;
            view.Initialize(this);
            initialized = true;
            if (!Resume()) StartNewRun();
        }

        private void OnDestroy()
        {
            if (battle == null) return;
            battle.BattleStarting -= OnBattleStarting;
            battle.BattleEnded -= OnBattleEnded;
            battle.PartyChanged -= OnPartyChanged;
        }

        public void StartNewRun(int? chosenSeed = null)
        {
            if (!initialized) return;
            changingState = true;
            try
            {
                if (!saves.Delete(out string deleteError)) { Show(deleteError); return; }
                battle.NewRun();
                int seed = chosenSeed ?? unchecked((int)DateTime.UtcNow.Ticks ^ Guid.NewGuid().GetHashCode());
                Progress = new RunProgress
                {
                    seed = seed, map = RunMapGenerator.Generate(seed),
                    randomState = new RunRandom(seed).State,
                    stage = RunStage.Map, party = CaptureParty()
                };
                battle.SetExternalEquipmentPermission(false);
                view.ResetSelection();
                LastMessage = "选择第一场战斗的路线。";
                Save();
                view.Refresh();
            }
            finally { changingState = false; }
        }

        public bool Resume()
        {
            if (!saves.TryLoad(out RunProgress loaded, out string error))
            {
                if (!string.IsNullOrEmpty(error))
                {
                    LastMessage = error;
                    Debug.LogWarning(error, this);
                    // The user must use the explicit new-run action before replacing unreadable saves.
                    Progress = new RunProgress
                    {
                        seed = 1, map = RunMapGenerator.Generate(1), stage = RunStage.Lost,
                        party = CaptureParty()
                    };
                    battle.RestoreSettlementPhase(BattlePhase.Defeat);
                    view.Refresh();
                    return true;
                }
                return false;
            }
            changingState = true;
            try
            {
                RestoreParty(loaded.party, loaded.map.GetNode(loaded.currentNodeId));
                Progress = loaded;
                if (loaded.stage != RunStage.Preparation)
                    battle.RestoreSettlementPhase(loaded.stage == RunStage.Lost ? BattlePhase.Defeat : BattlePhase.Victory);
                battle.SetExternalEquipmentPermission(loaded.stage == RunStage.Rewards);
                LastMessage = string.IsNullOrEmpty(error) ? "已继续上次旅程。" : error;
                view.ResetSelection();
                view.Refresh();
                return true;
            }
            catch (Exception exception)
            {
                Progress = new RunProgress
                {
                    seed = 1, map = RunMapGenerator.Generate(1), stage = RunStage.Lost,
                    party = CaptureParty()
                };
                battle.RestoreSettlementPhase(BattlePhase.Defeat);
                Show("存档内容无法接入当前章节：" + exception.Message);
                return true;
            }
            finally { changingState = false; }
        }

        public bool EnterNode(string id)
        {
            if (Progress == null || Progress.stage != RunStage.Map) return false;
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
                LastMessage = $"第 {node.layer + 1}/8 战 · {encounter.displayName}：整备好后开始战斗。";
                Save();
                view.Refresh();
                return true;
            }
            finally { changingState = false; }
        }

        private void OnBattleStarting()
        {
            if (changingState || Progress == null || Progress.stage != RunStage.Preparation) return;
            Progress.party = CaptureParty();
            Progress.battleCheckpoint = Progress.party.Clone();
            Progress.stage = RunStage.Battle;
            LastMessage = $"第 {CurrentNode.layer + 1}/8 战";
            Save();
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
                if (!saves.Delete(out string error)) LastMessage += " " + error;
            }
            else if (result == BattlePhase.Victory)
            {
                if (Progress.completedNodeIds.Contains(Progress.currentNodeId)) return;
                Progress.completedNodeIds.Add(Progress.currentNodeId);
                var equipment = new List<string>();
                foreach (EquipmentDefinition definition in chapter.rewardEquipment)
                    if (definition != null) equipment.Add(definition.contentId);
                int tier = chapter.rewardTiers[CurrentNode.layer];
                var skills = new List<RunSkillRewardEntry>();
                foreach (SkillDefinition definition in chapter.skills)
                    if (definition != null && (int)definition.rarity + 1 == tier)
                        skills.Add(new RunSkillRewardEntry(definition.contentId, ProfessionCategory(definition.requiredProfession)));
                var random = new RunRandom(Progress.randomState);
                Progress.rewards = RunRewardService.Generate(random, equipment, skills);
                Progress.rewards.nodeId = Progress.currentNodeId;
                Progress.randomState = random.State;
                Progress.stage = RunStage.Rewards;
                battle.SetExternalEquipmentPermission(true);
                LastMessage = "战斗胜利。两组奖励分别领取一项，或分别跳过。";
                view.ResetSelection();
                Save();
            }
            view.Refresh();
        }

        private void OnPartyChanged()
        {
            if (changingState || rewardTransaction || Progress == null) return;
            if (Progress.stage != RunStage.Preparation && Progress.stage != RunStage.Rewards) return;
            Progress.party = CaptureParty();
            Save();
            view.Refresh();
        }

        public bool ClaimEquipment(int index)
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards == null || rewards.equipmentResolved || index < 0 || index >= rewards.equipmentOptions.Count) return false;
            EquipmentDefinition definition = chapter.FindEquipment(rewards.equipmentOptions[index]);
            rewardTransaction = true;
            try
            {
                string error = string.Empty;
                if (definition == null || !battle.TryGrantEquipment(definition, out error))
                { Show(definition == null ? "装备定义不存在。" : error); return false; }
                if (!rewards.TryResolveEquipment(definition.contentId, out error)) throw new InvalidOperationException(error);
                LastMessage = $"已领取 {definition.displayName}。";
                CommitReward();
                return true;
            }
            finally { rewardTransaction = false; }
        }

        public bool ClaimSkill(string id, int allyIndex)
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards == null || rewards.skillResolved || !rewards.skillOptions.Contains(id) ||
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
                CommitReward();
                return true;
            }
            finally { rewardTransaction = false; }
        }

        public void SkipEquipment()
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards != null && rewards.TryResolveEquipment(null, out _))
            { LastMessage = "已跳过装备奖励。"; CommitReward(); }
        }

        public void SkipSkill()
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards != null && rewards.TryResolveSkill(null, out _))
            { LastMessage = "已跳过技能奖励，原技能保留。"; CommitReward(); }
        }

        public void ContinueAfterRewards()
        {
            RunRewardState rewards = ActiveRewards();
            if (rewards == null || !rewards.IsComplete) return;
            Progress.party = CaptureParty();
            Progress.stage = CurrentNode.isBoss ? RunStage.Won : RunStage.Map;
            battle.SetExternalEquipmentPermission(false);
            LastMessage = CurrentNode.isBoss ? "章末 Boss 已击败，旅程完成。" : "选择下一场相连的战斗。";
            view.ResetSelection();
            Save();
            view.Refresh();
        }

        private RunRewardState ActiveRewards() => Progress != null && Progress.stage == RunStage.Rewards ? Progress.rewards : null;
        private void CommitReward() { Progress.party = CaptureParty(); Save(); view.Refresh(); }

        public RunPartySnapshot CaptureParty()
        {
            var snapshot = new RunPartySnapshot();
            for (int i = 0; i < battle.Allies.Count; i++)
            {
                BattleUnitState unit = battle.Allies[i];
                var ally = new RunAllySnapshot
                {
                    definitionId = unit.SourceDefinition.contentId, instanceId = unit.SourceDefinition.contentId,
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
            foreach (InventoryPlacement placement in battle.Backpack.Placements)
                snapshot.backpack.Add(new RunItemSnapshot
                {
                    definitionId = placement.Item.Definition.contentId, instanceId = placement.Item.Id,
                    x = placement.X, y = placement.Y, rotated = placement.Item.Rotated
                });
            return snapshot;
        }

        private void RestoreParty(RunPartySnapshot snapshot, RunMapNode node)
        {
            var units = new List<BattleUnitState>();
            var ordered = new List<RunAllySnapshot>(snapshot.allies);
            ordered.Sort((a, b) => a.formationIndex.CompareTo(b.formationIndex));
            foreach (RunAllySnapshot saved in ordered)
            {
                AllyDefinition definition = chapter.FindAlly(saved.definitionId);
                if (definition == null) throw new InvalidOperationException("角色定义缺失：" + saved.definitionId);
                var unit = new BattleUnitState(definition, false);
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
            var backpack = new InventoryGridState(5, 3, "全队背包");
            foreach (RunItemSnapshot item in snapshot.backpack) AddRestoredItem(backpack, item);
            EnemyDefinition[] enemies = node == null ? chapter.partyTemplate.enemies : chapter.EncounterFor(node).enemies;
            if (!battle.RestoreParty(units, backpack, enemies)) throw new InvalidOperationException("无法恢复战斗队伍。" );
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
            if (!success) { LastMessage = "保存失败：" + error; Debug.LogWarning(LastMessage, this); }
            return success;
        }

        private void Show(string message) { LastMessage = message; if (view != null) view.Refresh(); }
        private void OnApplicationQuit()
        {
            if (!initialized || Progress == null || Progress.stage == RunStage.Lost) return;
            if (Progress.stage != RunStage.Battle) Progress.party = CaptureParty();
            Save();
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
