using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardCards.Battle
{
    // This validates the design budget, not combat balance or reward frequency.
    public static class SkillBudget
    {
        public static int BudgetFor(SkillRarity rarity) => 50 + (int)rarity * 25;

        public static int CalculateCost(SkillDefinition skill)
        {
            if (skill == null) return 0;
            int total = 0;
            if (skill.triggers != null)
                foreach (SkillTriggerDefinition trigger in skill.triggers)
                    if (trigger != null)
                        total += trigger.action == BattleActionKind.Standby ? 12 :
                            trigger.action == BattleActionKind.Rotate ? 6 : 3;
            // A shared effect is stored once and charged once, even with two trigger references.
            if (skill.effects != null)
                foreach (SkillEffectDefinition effect in skill.effects)
                {
                    if (effect == null) continue;
                    int targets = effect.target == EffectTarget.AllyAll || effect.target == EffectTarget.EnemyAll
                        ? 48 : effect.targetCount == 2 ? 24 : 0;
                    int multiplier = 12 + Mathf.RoundToInt((effect.scaling - 0.5f) * 10f) * 6;
                    int repeats = effect.additionalRepeats == 4 ? 72 : effect.additionalRepeats * 24;
                    total += targets + multiplier + repeats;
                }
            return total;
        }

        public static bool TryValidate(SkillDefinition skill, out string error)
        {
            if (skill == null || string.IsNullOrWhiteSpace(skill.displayName) ||
                !Enum.IsDefined(typeof(SkillRarity), skill.rarity))
                return Fail("技能名称或档位无效。", out error);
            if (!string.IsNullOrEmpty(skill.requiredProfession) && skill.requiredProfession != "melee" &&
                skill.requiredProfession != "ranged" && skill.requiredProfession != "shield" && skill.requiredProfession != "support")
                return Fail("职业必须为空（通用）、近战、远程、盾卫或辅助。", out error);
            if (skill.triggers == null || skill.triggers.Length < 1 || skill.triggers.Length > 2 ||
                skill.effects == null || skill.effects.Length < 1 || skill.effects.Length > 2)
                return Fail("技能必须有 1–2 个触发与 1–2 个效果。", out error);
            var usedActions = new HashSet<BattleActionKind>();
            var usedEffects = new HashSet<int>();
            foreach (SkillTriggerDefinition trigger in skill.triggers)
            {
                if (trigger == null || trigger.action == BattleActionKind.Reorganize ||
                    !Enum.IsDefined(typeof(BattleActionKind), trigger.action) || !usedActions.Add(trigger.action) ||
                    trigger.effectIndices == null || trigger.effectIndices.Length < 1 || trigger.effectIndices.Length > 2)
                    return Fail("触发行动或绑定无效，不允许重复触发行动。", out error);
                var localIndices = new HashSet<int>();
                foreach (int index in trigger.effectIndices)
                {
                    if (index < 0 || index >= skill.effects.Length || !localIndices.Add(index))
                        return Fail("触发引用了不存在或重复的效果。", out error);
                    usedEffects.Add(index);
                }
            }
            if (usedEffects.Count != skill.effects.Length)
                return Fail("每个已计价效果都必须被至少一个触发引用。", out error);
            foreach (SkillEffectDefinition effect in skill.effects)
            {
                if (effect == null || !Enum.IsDefined(typeof(EffectKind), effect.kind) ||
                    !Enum.IsDefined(typeof(EffectTarget), effect.target) || effect.targetCount < 1 || effect.targetCount > 2 ||
                    float.IsNaN(effect.scaling) || float.IsInfinity(effect.scaling) || effect.scaling < 0.5f ||
                    effect.scaling > 1.5f || Mathf.Abs(effect.scaling * 10f - Mathf.Round(effect.scaling * 10f)) > 0.001f ||
                    (effect.additionalRepeats != 0 && effect.additionalRepeats != 1 &&
                        effect.additionalRepeats != 2 && effect.additionalRepeats != 4))
                    return Fail("技能效果的目标、0.1 倍率步长或额外重复次数无效。", out error);
                if ((effect.target == EffectTarget.Self || effect.target == EffectTarget.AllyAll ||
                    effect.target == EffectTarget.EnemyAll) && effect.targetCount != 1)
                    return Fail("自身或全体目标不应另填双目标。", out error);
                if (((skill.requiredProfession == "melee" || skill.requiredProfession == "ranged") && effect.kind != EffectKind.Damage) ||
                    (skill.requiredProfession == "shield" && effect.kind != EffectKind.GainArmor) ||
                    (skill.requiredProfession == "support" && effect.kind != EffectKind.Heal))
                    return Fail("职业的效果类型与技能说明不符。", out error);
            }
            int cost = CalculateCost(skill);
            int budget = BudgetFor(skill.rarity);
            if (cost > budget || cost * 10 < budget * 9)
                return Fail($"{skill.displayName} 成本 {cost}，预算 {budget}；要求填充 90%–100%。", out error);
            error = string.Empty;
            return true;
        }

        private static bool Fail(string message, out string error) { error = message; return false; }
    }
}
