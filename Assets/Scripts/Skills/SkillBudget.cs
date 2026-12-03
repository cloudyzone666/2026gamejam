using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardCards.Battle
{
    // Structural authoring guardrails only. Costs are descriptive, never a proof of combat balance.
    public static class SkillBudget
    {
        public static int BudgetFor(SkillRarity rarity) => 50 + (int)rarity * 25;

        public static int CalculateCost(SkillDefinition skill)
        {
            if (skill == null || skill.effects == null) return 0;
            int total = 0;
            foreach (SkillEffectDefinition effect in skill.effects)
            {
                if (effect == null) continue;
                int targets = effect.target == EffectTarget.AllyAll || effect.target == EffectTarget.EnemyAll ? 2 : 1;
                total += Mathf.RoundToInt(effect.scaling * 20) * targets + effect.amount * 2;
                if (effect.applyVulnerable || effect.executeBonus) total += 10;
            }
            return total;
        }

        public static bool TryValidate(SkillDefinition skill, out string error)
        {
            if (skill == null || string.IsNullOrWhiteSpace(skill.displayName) ||
                !Enum.IsDefined(typeof(SkillRarity), skill.rarity))
                return Fail("祝福名称或稀有度无效。", out error);
            if (!string.IsNullOrEmpty(skill.requiredProfession))
                return Fail("新版祝福不限制职业。", out error);
            if (skill.triggers == null || skill.triggers.Length != 1 || skill.effects == null ||
                skill.effects.Length < 1 || skill.effects.Length > 3)
                return Fail("祝福必须绑定一种操作，并包含 1–3 个效果。", out error);
            SkillTriggerDefinition trigger = skill.triggers[0];
            if (trigger == null || trigger.action == BattleActionKind.Reorganize ||
                !Enum.IsDefined(typeof(BattleActionKind), trigger.action) || trigger.effectIndices == null ||
                trigger.effectIndices.Length != skill.effects.Length)
                return Fail("祝福的操作绑定无效。", out error);
            var indices = new HashSet<int>();
            foreach (int index in trigger.effectIndices)
                if (index < 0 || index >= skill.effects.Length || !indices.Add(index))
                    return Fail("祝福必须恰好引用每个效果一次。", out error);
            foreach (SkillEffectDefinition effect in skill.effects)
            {
                if (effect == null || !Enum.IsDefined(typeof(EffectKind), effect.kind) ||
                    !Enum.IsDefined(typeof(EffectTarget), effect.target) || effect.targetCount != 1 ||
                    effect.additionalRepeats != 0 || effect.amount < 0 || float.IsNaN(effect.scaling) ||
                    float.IsInfinity(effect.scaling) || effect.scaling < 0.5f || effect.scaling > 2f ||
                    Mathf.Abs(effect.scaling * 2f - Mathf.Round(effect.scaling * 2f)) > 0.001f)
                    return Fail("祝福只使用整数追加值、50% 步进倍率、一次结算和单体/全体目标。", out error);
                bool enemyTarget = effect.target == EffectTarget.EnemySingle || effect.target == EffectTarget.EnemyAll;
                if ((effect.kind == EffectKind.Damage) != enemyTarget)
                    return Fail("伤害必须指向敌人，护盾与治疗必须指向队友或自身。", out error);
                if ((effect.applyVulnerable || effect.executeBonus) && effect.kind != EffectKind.Damage)
                    return Fail("破绽与斩杀只能绑定伤害效果。", out error);
                if (effect.requiresVulnerable && effect.kind != EffectKind.GainArmor)
                    return Fail("破绽奖励只能绑定护盾效果。", out error);
                if (effect.excludeSelf && effect.target != EffectTarget.AllyAll)
                    return Fail("排除自身只适用于全体队友效果。", out error);
                if (effect.grantMirrorReflection && (trigger.action != BattleActionKind.Flip ||
                    effect.kind != EffectKind.GainArmor || effect.target != EffectTarget.Self || effect.reflectionLimit < 1))
                    return Fail("镜反只能绑定翻面时的自身护盾，并须设置正整数返伤上限。", out error);
                if (!effect.grantMirrorReflection && effect.reflectionLimit != 0)
                    return Fail("未授予镜反的效果不能设置返伤上限。", out error);
            }
            error = string.Empty;
            return true;
        }

        private static bool Fail(string message, out string error) { error = message; return false; }
    }
}
