using System;
using System.Collections.Generic;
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
        public string skillId;
        public List<RunEquippedItemSnapshot> equipment = new List<RunEquippedItemSnapshot>();
    }

    [Serializable]
    public sealed class RunPartySnapshot
    {
        public List<RunAllySnapshot> allies = new List<RunAllySnapshot>();
        public List<RunItemSnapshot> backpack = new List<RunItemSnapshot>();

        public RunPartySnapshot Clone() => JsonUtility.FromJson<RunPartySnapshot>(JsonUtility.ToJson(this));

        public bool TryValidate(out string error)
        {
            if (allies == null || allies.Count < 1 || allies.Count > 4 || backpack == null)
                return Fail("队伍或背包存档缺失。", out error);
            var unitIds = new HashSet<string>(StringComparer.Ordinal);
            var positions = new HashSet<int>();
            var itemIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (RunAllySnapshot ally in allies)
            {
                if (ally == null || string.IsNullOrWhiteSpace(ally.definitionId) ||
                    string.IsNullOrWhiteSpace(ally.instanceId) || !unitIds.Add(ally.instanceId) ||
                    ally.health < 0 || ally.armor < 0 || ally.formationIndex < 0 ||
                    !positions.Add(ally.formationIndex) || ally.equipment == null)
                    return Fail("角色存档的定义、实例、生命、护盾或站位无效。", out error);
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
        // An empty choice plus a resolved flag means this reward was skipped.
        public string chosenEquipmentId;
        public string chosenSkillId;
        public bool IsComplete => equipmentResolved && skillResolved;

        public bool TryResolveEquipment(string definitionId, out string error)
        {
            return TryResolve(definitionId, equipmentOptions, ref equipmentResolved, ref chosenEquipmentId, out error);
        }

        public bool TryResolveSkill(string definitionId, out string error)
        {
            return TryResolve(definitionId, skillOptions, ref skillResolved, ref chosenSkillId, out error);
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
        public const int CurrentFormatVersion = 1;
        public int formatVersion = CurrentFormatVersion;
        public int seed;
        public uint randomState = 0x6D2B79F5u;
        public RunMap map;
        public string currentNodeId;
        public RunStage stage;
        public List<string> completedNodeIds = new List<string>();
        public RunPartySnapshot party;
        public RunPartySnapshot battleCheckpoint;
        public RunRewardState rewards;

        public bool TryValidate(out string error)
        {
            if (formatVersion != CurrentFormatVersion)
                return Fail("存档版本不受支持：" + formatVersion + "。", out error);
            if (!Enum.IsDefined(typeof(RunStage), stage) || randomState == 0 || map == null || seed != map.seed ||
                completedNodeIds == null || party == null)
                return Fail("局内状态缺失或随机状态无效。", out error);
            if (!map.TryValidate(out error) || !party.TryValidate(out error)) return false;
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
            if (stage == RunStage.Won && (current == null || !current.isBoss || !completed.Contains(current.id)))
                return Fail("通关状态缺少章末 Boss 胜利记录。", out error);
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
