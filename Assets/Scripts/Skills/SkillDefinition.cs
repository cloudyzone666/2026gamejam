using System;
using UnityEngine;

namespace CardCards.Battle
{
    public enum SkillRarity { Common, Fine, Epic, Legendary, Mythic }

    [CreateAssetMenu(fileName = "Skill", menuName = "Card Cards/Skill Definition")]
    public sealed class SkillDefinition : ScriptableObject
    {
        public string contentId;
        public string displayName = "新技能";
        [TextArea] public string description;
        [Tooltip("空字符串为通用；职业技能只匹配角色两个正面形态的 professionId。")]
        public string requiredProfession;
        public SkillRarity rarity;
        public SkillTriggerDefinition[] triggers = Array.Empty<SkillTriggerDefinition>();
        public SkillEffectDefinition[] effects = Array.Empty<SkillEffectDefinition>();

        public bool TryValidate(out string error) => SkillBudget.TryValidate(this, out error);
    }

    [Serializable]
    public sealed class SkillTriggerDefinition
    {
        public BattleActionKind action;
        public int[] effectIndices = { 0 };
    }

    [Serializable]
    public sealed class SkillEffectDefinition
    {
        public EffectKind kind = EffectKind.Damage;
        public EffectTarget target = EffectTarget.EnemySingle;
        [Range(1, 2)] public int targetCount = 1;
        [Range(0.5f, 1.5f)] public float scaling = 1f;
        [Tooltip("额外重复次数；只允许 0、1、2、4。")]
        public int additionalRepeats;
    }
}
