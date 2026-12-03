using System;
using UnityEngine;

namespace CardCards.Battle
{
    public enum SkillRarity { Common, Fine, Epic, Legendary, Mythic }

    // Keep the serialized type and asset GUIDs stable; the player-facing concept is a blessing.
    [CreateAssetMenu(fileName = "Blessing", menuName = "Card Cards/Blessing Definition")]
    public sealed class SkillDefinition : ScriptableObject
    {
        public string contentId;
        public string displayName = "新祝福";
        [TextArea] public string description;
        [Tooltip("旧资产兼容字段；新版祝福不限制职业。")]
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
        [Range(0.5f, 2f)] public float scaling = 1f;
        public int amount;
        public bool requiresVulnerable;
        public bool applyVulnerable;
        public bool executeBonus;
        public bool excludeSelf;
        [Tooltip("仅翻面时的自身护盾可授予一次镜反；下一次我方回合开始时到期。")]
        public bool grantMirrorReflection;
        [Min(0)] public int reflectionLimit;
        [Tooltip("旧资产兼容字段；新版祝福必须为 0。")]
        public int additionalRepeats;
    }
}
