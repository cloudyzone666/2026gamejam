using System;
using CardCards.Battle;
using UnityEngine;

namespace CardCards.Run
{
    [CreateAssetMenu(fileName = "Chapter", menuName = "Card Cards/Run Chapter")]
    public sealed class RunChapterDefinition : ScriptableObject
    {
        public string chapterId = "forest_blessings_v1";
        public string displayName = "林间歧路";
        [Tooltip("内容数值尚待策划审查；此配置用于原型和验证，不代表平衡定稿。")]
        public bool contentApproved;
        public BattleDefinition partyTemplate;
        [Min(1)] public int initialPartySize = 1;
        public string initialAllyId = "draft_ally_1";
        public bool usePressureEncounters;
        public EquipmentDefinition[] rewardEquipment = Array.Empty<EquipmentDefinition>();
        public SkillDefinition[] skills = Array.Empty<SkillDefinition>();
        public RunEncounterDefinition[] encounters = Array.Empty<RunEncounterDefinition>();
        public int[] rewardTiers = { 1, 1, 2, 2, 3, 3, 4, 5 };

        public RunEncounterDefinition EncounterFor(RunMapNode node)
        {
            if (node == null) return null;
            if (usePressureEncounters)
            {
                EnemyDefinition visual = partyTemplate != null && partyTemplate.enemies != null && partyTemplate.enemies.Length > 0
                    ? partyTemplate.enemies[0] : null;
                return RunEncounterGenerator.CreateEncounter(node, visual);
            }
            RunEncounterDefinition fallback = null;
            foreach (RunEncounterDefinition encounter in encounters)
            {
                if (encounter == null || encounter.layer != node.layer) continue;
                if (fallback == null) fallback = encounter;
                if (encounter.variant == node.column || node.isBoss) return encounter;
            }
            return fallback;
        }

        public EquipmentDefinition FindEquipment(string id)
        {
            foreach (EquipmentDefinition item in rewardEquipment)
                if (item != null && item.contentId == id) return item;
            if (partyTemplate != null)
            {
                foreach (EquipmentDefinition item in partyTemplate.backpackEquipment)
                    if (item != null && item.contentId == id) return item;
                foreach (AllyDefinition ally in partyTemplate.allies)
                    foreach (EquipmentDefinition item in ally.startingEquipment)
                        if (item != null && item.contentId == id) return item;
            }
            return null;
        }

        public SkillDefinition FindSkill(string id)
        {
            foreach (SkillDefinition skill in skills)
                if (skill != null && skill.contentId == id) return skill;
            return null;
        }

        public AllyDefinition FindAlly(string id)
        {
            if (partyTemplate != null)
                foreach (AllyDefinition ally in partyTemplate.allies)
                    if (ally.contentId == id) return ally;
            return null;
        }
    }

    [Serializable]
    public sealed class RunEncounterDefinition
    {
        public string id;
        public string displayName;
        public int layer;
        public int variant;
        public EnemyDefinition[] enemies;
    }
}
