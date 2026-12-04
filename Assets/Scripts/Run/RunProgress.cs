using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace CardCards.Run
{
    public enum RunStage { Map, Preparation, Battle, Rewards, Won, Lost }

    [Serializable]
    public class RunItemSnapshot
    {
        public string definitionId;
        public string instanceId;
        public int x;
        public int y;
        public bool rotated;
    }

    [Serializable]
    public sealed class RunEquippedItemSnapshot : RunItemSnapshot
    {
        public int slotIndex;
    }

    [Serializable]
    public sealed class RunAllySnapshot
    {
        public string definitionId;
        public string instanceId;
        public int health;
        public int armor;
        public int formationIndex;
        public bool isBack;
        public bool frontReversed;
        public string skillId; // Legacy only. New rules use the three operation slots.
        public string[] blessingIds = new string[3];
        public List<RunEquippedItemSnapshot> equipment = new List<RunEquippedItemSnapshot>();
    }

    [Serializable]
    public sealed class RunPartySnapshot
    {
        public List<RunAllySnapshot> allies = new List<RunAllySnapshot>();
        public List<RunItemSnapshot> backpack = new List<RunItemSnapshot>();

        public RunPartySnapshot Clone() => JsonUtility.FromJson<RunPartySnapshot>(JsonUtility.ToJson(this));

        public bool TryValidate(out string error, bool allowEmptyParty = false)
        {
            if (allies == null || allies.Count < (allowEmptyParty ? 0 : 1) || allies.Count > 4 || backpack == null)
                return Fail("队伍或背包存档缺失。", out error);
            var unitIds = new HashSet<string>(StringComparer.Ordinal);
            var positions = new HashSet<int>();
            var itemIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (RunAllySnapshot ally in allies)
            {
                if (ally == null || string.IsNullOrWhiteSpace(ally.definitionId) ||
                    string.IsNullOrWhiteSpace(ally.instanceId) || !unitIds.Add(ally.instanceId) ||
                    ally.health < 0 || ally.armor < 0 || ally.formationIndex < 0 || ally.formationIndex >= allies.Count ||
                    !positions.Add(ally.formationIndex) || ally.equipment == null)
                    return Fail("角色存档的定义、实例、生命、护盾或站位无效。", out error);
                if (ally.blessingIds == null || ally.blessingIds.Length != 3)
                    return Fail("角色祝福槽存档必须为三个操作槽。", out error);
                var slots = new HashSet<int>();
                foreach (RunEquippedItemSnapshot item in ally.equipment)
                {
                    if (!ValidItem(item, itemIds) || item.slotIndex < 0 || !slots.Add(item.slotIndex))
                        return Fail("穿戴装备存档无效或同一槽位存在多件装备。", out error);
                }
            }
            foreach (RunItemSnapshot item in backpack)
                if (!ValidItem(item, itemIds)) return Fail("背包装备存档无效或实例重复。", out error);
            error = string.Empty;
            return true;
        }

        private static bool ValidItem(RunItemSnapshot item, HashSet<string> ids)
        {
            return item != null && !string.IsNullOrWhiteSpace(item.definitionId) &&
                   !string.IsNullOrWhiteSpace(item.instanceId) && ids.Add(item.instanceId) && item.x >= 0 && item.y >= 0;
        }

        private static bool Fail(string message, out string error) { error = message; return false; }
    }

    [Serializable]
    public sealed class RunRewardState
    {
        public string nodeId;
        public List<string> equipmentOptions = new List<string>();
        public List<string> skillOptions = new List<string>();
        public bool equipmentResolved;
        public bool skillResolved;
        public bool recruitRequired;
        public List<string> recruitOptions = new List<string>();
        public bool recruitResolved;
        public string chosenRecruitId;
        public List<string> recruitBlessingOptions = new List<string>();
        public bool recruitBlessingResolved;
        public string chosenRecruitBlessingId;
        public bool ChoosingRecruitBlessing => recruitRequired && recruitResolved && !recruitBlessingResolved;
        // An empty choice plus a resolved flag means this reward was skipped.
        public string chosenEquipmentId;
        public string chosenSkillId;
        public bool IsRecruitmentComplete => !recruitRequired || recruitResolved;
        public bool IsComplete => equipmentResolved && skillResolved && IsRecruitmentComplete && !ChoosingRecruitBlessing;

        public bool TryResolveEquipment(string definitionId, out string error)
        {
            return TryResolve(definitionId, equipmentOptions, ref equipmentResolved, ref chosenEquipmentId, out error);
        }

        public bool TryResolveSkill(string definitionId, out string error)
        {
            return TryResolve(definitionId, skillOptions, ref skillResolved, ref chosenSkillId, out error);
        }

        public bool TryResolveRecruit(string definitionId, out string error)
        {
            if (!recruitRequired || string.IsNullOrWhiteSpace(definitionId))
            { error = "本战无需招募，或尚未选择角色；招募不能跳过。"; return false; }
            return TryResolve(definitionId, recruitOptions, ref recruitResolved, ref chosenRecruitId, out error);
        }

        private static bool TryResolve(string id, List<string> options, ref bool resolved, ref string chosen, out string error)
        {
            if (resolved) { error = "该组奖励已经领取或跳过。"; return false; }
            if (!string.IsNullOrEmpty(id) && (options == null || !options.Contains(id)))
            { error = "所选奖励不在本次候选中。"; return false; }
            chosen = id ?? string.Empty;
            resolved = true;
            error = string.Empty;
            return true;
        }

        public bool TryValidate(out string error)
        {
            if (string.IsNullOrWhiteSpace(nodeId) || !ValidOptions(equipmentOptions) || !ValidOptions(skillOptions) ||
                !ValidChoice(equipmentResolved, chosenEquipmentId, equipmentOptions) ||
                !ValidChoice(skillResolved, chosenSkillId, skillOptions))
            { error = "奖励存档存在空 ID、重复候选或非法兑现状态。"; return false; }
            if (!ValidOptions(recruitBlessingOptions) || (recruitRequired && recruitBlessingOptions.Count != 3) ||
                (!recruitResolved && recruitBlessingResolved) ||
                (recruitBlessingResolved && (string.IsNullOrEmpty(chosenRecruitBlessingId) || !recruitBlessingOptions.Contains(chosenRecruitBlessingId))))
            { error = "招募祝福候选或选择状态无效。"; return false; }
            if (!ValidOptions(recruitOptions) ||
                (recruitRequired && (recruitOptions.Count != 3 ||
                    (recruitResolved != !string.IsNullOrEmpty(chosenRecruitId)) ||
                    !ValidChoice(recruitResolved, chosenRecruitId, recruitOptions))) ||
                (!recruitRequired && (recruitOptions.Count != 0 || recruitResolved || !string.IsNullOrEmpty(chosenRecruitId))))
            { error = "招募候选或领取状态无效；招募必须三选一且不能跳过。"; return false; }
            error = string.Empty;
            return true;
        }

        private static bool ValidOptions(List<string> options)
        {
            if (options == null || options.Count > 3) return false;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in options)
                if (string.IsNullOrWhiteSpace(id) || !ids.Add(id)) return false;
            return true;
        }

        private static bool ValidChoice(bool resolved, string chosen, List<string> options)
        {
            return string.IsNullOrEmpty(chosen) || (resolved && options != null && options.Contains(chosen));
        }
    }

    [Serializable]
    public sealed class RunProgress
    {
        public const int CurrentFormatVersion = 4;
        public int formatVersion = CurrentFormatVersion;
        public string runId = Guid.NewGuid().ToString("N");
        public string savedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        public double playedSeconds;
        public int seed;
        public uint randomState = 0x6D2B79F5u;
        public RunMap map;
        public string currentNodeId;
        public RunStage stage;
        public List<string> completedNodeIds = new List<string>();
        public RunPartySnapshot party;
        public RunPartySnapshot battleCheckpoint;
        public RunRewardState rewards;
        public List<string> startingBlessingOptions = new List<string>();
        public bool startingBlessingResolved = true;
        public string chosenStartingBlessingId;
        public bool ChoosingStartingBlessing => !startingBlessingResolved;

        public bool TryValidate(out string error)
        {
            if (startingBlessingOptions == null || (startingBlessingOptions.Count != 0 && startingBlessingOptions.Count != 3) ||
                new HashSet<string>(startingBlessingOptions).Count != startingBlessingOptions.Count ||
                startingBlessingOptions.Exists(string.IsNullOrWhiteSpace) ||
                (!startingBlessingResolved && (startingBlessingOptions.Count != 3 || stage != RunStage.Map || completedNodeIds == null || completedNodeIds.Count != 0)) ||
                (!string.IsNullOrEmpty(chosenStartingBlessingId) && (!startingBlessingResolved || !startingBlessingOptions.Contains(chosenStartingBlessingId))))
                return Fail("开局祝福候选或选择状态无效。", out error);
            if (formatVersion != CurrentFormatVersion)
                return Fail("存档版本不受支持：" + formatVersion + "。", out error);
            if (!Guid.TryParseExact(runId, "N", out _) ||
                !DateTime.TryParseExact(savedAtUtc, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind,
                    out DateTime savedAt) || savedAt.Kind != DateTimeKind.Utc ||
                double.IsNaN(playedSeconds) || double.IsInfinity(playedSeconds) || playedSeconds < 0)
                return Fail("存档的一局标识、UTC 保存时间或游玩时长无效。", out error);
            if (!Enum.IsDefined(typeof(RunStage), stage) || randomState == 0 || map == null || seed != map.seed ||
                completedNodeIds == null || party == null)
                return Fail("局内状态缺失或随机状态无效。", out error);
            if (!map.TryValidate(out error) || !party.TryValidate(out error, stage == RunStage.Lost)) return false;
            if (battleCheckpoint != null && !battleCheckpoint.TryValidate(out error)) return false;
            if (stage == RunStage.Battle && battleCheckpoint == null)
                return Fail("战斗存档缺少战前整备快照。", out error);

            var completed = new HashSet<string>(StringComparer.Ordinal);
            RunMapNode previous = null;
            for (int i = 0; i < completedNodeIds.Count; i++)
            {
                RunMapNode node = map.GetNode(completedNodeIds[i]);
                if (node == null || !completed.Add(node.id) || node.layer != i ||
                    (previous != null && !previous.nextIds.Contains(node.id)))
                    return Fail("已完成路线重复、跳层或未连接。", out error);
                previous = node;
            }
            RunMapNode current = map.GetNode(currentNodeId);
            if (string.IsNullOrEmpty(currentNodeId))
            {
                if (completed.Count != 0 || stage != RunStage.Map)
                    return Fail("只有新一局的地图阶段可以没有当前节点。", out error);
            }
            else
            {
                if (current == null) return Fail("当前节点不存在。", out error);
                bool currentComplete = completed.Contains(currentNodeId);
                if (currentComplete)
                {
                    if (previous == null || previous.id != current.id || stage == RunStage.Preparation || stage == RunStage.Battle)
                        return Fail("当前节点与已完成路线或阶段不一致。", out error);
                }
                else if (current.layer != completed.Count ||
                         (previous != null && !previous.nextIds.Contains(current.id)) ||
                         stage == RunStage.Map || stage == RunStage.Rewards || stage == RunStage.Won)
                    return Fail("当前节点未由合法路线进入。", out error);
            }
            if (rewards != null)
            {
                if (!rewards.TryValidate(out error)) return false;
                if (!completed.Contains(rewards.nodeId)) return Fail("奖励不属于已完成战斗。", out error);
                if (!rewards.IsComplete && (stage != RunStage.Rewards || rewards.nodeId != currentNodeId))
                    return Fail("未领完的奖励必须停留在对应奖励阶段。", out error);
            }
            if (stage == RunStage.Rewards && (rewards == null || rewards.nodeId != currentNodeId))
                return Fail("奖励阶段缺少本战候选。", out error);
            if (stage == RunStage.Won && (current == null || !map.IsFinalNode(current) || !completed.Contains(current.id)))
                return Fail("通关状态缺少章末 Boss 胜利记录。", out error);
            if (map.UsesPressureEncounters && !ValidateRecruitment(current, out error)) return false;
            error = string.Empty;
            return true;
        }

        public static bool IsRecruitmentBattle(int oneBasedBattle) =>
            oneBasedBattle == 4 || oneBasedBattle == 8 || oneBasedBattle == 16;

        public static int ExpectedPartySize(int completedBattles)
        {
            return 1 + (completedBattles >= 4 ? 1 : 0) + (completedBattles >= 8 ? 1 : 0) +
                (completedBattles >= 16 ? 1 : 0);
        }

        private bool ValidateRecruitment(RunMapNode current, out string error)
        {
            int completed = completedNodeIds.Count;
            bool pendingRecruit = false;
            if (rewards != null)
            {
                RunMapNode rewardNode = map.GetNode(rewards.nodeId);
                if (rewardNode == null || rewards.recruitRequired != IsRecruitmentBattle(rewardNode.layer + 1))
                    return Fail("招募奖励与第 4、8、16 战里程碑不符。", out error);
                pendingRecruit = rewards.recruitRequired && !rewards.IsRecruitmentComplete;
                if (pendingRecruit && (stage != RunStage.Rewards || completed != rewardNode.layer + 1))
                    return Fail("待招募角色必须停留在刚获胜的奖励阶段。", out error);
                if (rewards.recruitResolved)
                {
                    bool found = false;
                    foreach (RunAllySnapshot ally in party.allies)
                        if (ally.definitionId == rewards.chosenRecruitId) found = true;
                    if (!found) return Fail("已领取的招募角色不在队伍中。", out error);
                }
            }
            if (current != null && completed == current.layer + 1 && IsRecruitmentBattle(completed) &&
                (rewards == null || rewards.nodeId != current.id || !rewards.recruitRequired))
                return Fail("招募里程碑缺少本战的招募记录。", out error);

            int expectedCount = ExpectedPartySize(completed) - (pendingRecruit ? 1 : 0);
            if (party.allies.Count > expectedCount)
                return Fail("队伍人数超出已完成招募里程碑；阵亡只会减少人数。", out error);
            if (stage != RunStage.Battle && stage != RunStage.Lost)
                foreach (RunAllySnapshot ally in party.allies)
                    if (ally.health <= 0) return Fail("阵亡角色不能留在战斗外的队伍中。", out error);

            if (battleCheckpoint != null && current != null)
            {
                int checkpointCount = ExpectedPartySize(current.layer);
                if (battleCheckpoint.allies.Count > checkpointCount)
                    return Fail("战前队伍人数超出该战开始前的招募进度。", out error);
                var checkpointIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (RunAllySnapshot before in battleCheckpoint.allies)
                {
                    checkpointIds.Add(before.instanceId);
                    bool found = false;
                    foreach (RunAllySnapshot after in party.allies)
                        if (before.instanceId == after.instanceId)
                        {
                            if (before.definitionId != after.definitionId)
                                return Fail("已有角色实例不能替换为其他角色定义。", out error);
                            found = true;
                        }
                    if (!found && (stage == RunStage.Preparation || stage == RunStage.Battle))
                        return Fail("战前及战斗快照必须保留开战队伍；阵亡在结算后离队。", out error);
                }
                // Exactly one new instance may appear when this battle's recruit was claimed.
                int allowedNewMembers = current.layer + 1 == completed && IsRecruitmentBattle(completed) &&
                    rewards != null && rewards.recruitResolved ? 1 : 0;
                int newMembers = 0;
                foreach (RunAllySnapshot ally in party.allies)
                    if (!checkpointIds.Contains(ally.instanceId))
                    {
                        newMembers++;
                        if (rewards == null || ally.definitionId != rewards.chosenRecruitId)
                            return Fail("新队员与已领取的招募候选不符。", out error);
                    }
                if (newMembers != allowedNewMembers)
                    return Fail("只有领取本战招募角色时才能增加一个新实例。", out error);
            }
            error = string.Empty;
            return true;
        }

        // Call only when loading a Battle save. Live battles keep their current state.
        public bool RestoreBattleCheckpoint()
        {
            if (stage != RunStage.Battle || battleCheckpoint == null) return false;
            party = battleCheckpoint.Clone();
            stage = RunStage.Preparation;
            return true;
        }

        private static bool Fail(string message, out string error) { error = message; return false; }
    }
}
