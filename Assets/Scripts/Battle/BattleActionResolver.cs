using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardCards.Battle
{
    internal sealed class BattleEffectStep
    {
        public EffectKind Kind;
        public EffectTarget Target;
        public int Value;
        public string Source;
        public int TargetIndex = -1;
        public int TargetCount = 1;
        public int Repetitions = 1;
        public bool IsSkill;
        public bool RequiresVulnerable;
        public bool ApplyVulnerable;
        public bool ExecuteBonus;
        public bool ExcludeSelf;
        public int AttackValue;
        public bool GrantMirrorReflection;
        public int ReflectionLimit;
    }

    internal sealed class BattleActionPlan
    {
        public readonly List<BattleEffectStep> Steps = new List<BattleEffectStep>();
        public readonly List<EffectTarget> TargetRules = new List<EffectTarget>();
        public readonly List<int> TargetGroups = new List<int>();
    }

    internal static class BattleActionResolver
    {
        // Planning reads destination attributes but never mutates forms, resources or targets.
        // The controller resolves profession terms, changes form once, then resolves blessings.
        internal static BattleActionPlan BuildPlan(BattleUnitState actor, BattleActionKind action,
            Func<EffectTarget, EffectKind, int> availableTargets = null)
        {
            var plan = new BattleActionPlan();
            FormDefinition destination = actor.CurrentForm;
            switch (action)
            {
                case BattleActionKind.Standby:
                    Add(plan, actor, actor.CurrentForm, actor.CurrentForm.standby);
                    break;
                case BattleActionKind.Rotate:
                    destination = actor.IsRotated ? actor.FrontTop : actor.FrontBottom;
                    Add(plan, actor, destination, destination.rotation);
                    break;
                case BattleActionKind.Flip:
                    if (!actor.IsBack)
                    {
                        destination = actor.BackForm;
                        Add(plan, actor, destination, destination.flip);
                    }
                    else
                    {
                        destination = actor.IsRotated ? actor.FrontBottom : actor.FrontTop;
                        Add(plan, actor, destination, destination.flip);
                        FormDefinition lower = actor.IsRotated ? actor.FrontTop : actor.FrontBottom;
                        Add(plan, actor, lower, lower.flip);
                    }
                    break;
            }
            SkillDefinition blessing = actor.GetBlessing(action);
            if (blessing != null && blessing.triggers != null)
            {
                // A blessing that says "deal damage" defines this operation's damage.
                // Preserve profession shields/heals, but never silently add a second damage hit.
                bool replacesDamage = false;
                foreach (SkillTriggerDefinition trigger in blessing.triggers)
                    if (trigger != null && trigger.action == action)
                        foreach (int index in trigger.effectIndices)
                            replacesDamage |= blessing.effects[index].kind == EffectKind.Damage;
                if (replacesDamage) plan.Steps.RemoveAll(step => step.Kind == EffectKind.Damage);
                foreach (SkillTriggerDefinition trigger in blessing.triggers)
                {
                    if (trigger == null || trigger.action != action) continue;
                    foreach (int index in trigger.effectIndices)
                    {
                        SkillEffectDefinition effect = blessing.effects[index];
                        plan.Steps.Add(new BattleEffectStep
                        {
                            Kind = effect.kind, Target = effect.target, Source = blessing.displayName,
                            Value = Mathf.Max(0, Mathf.FloorToInt(Stat(actor, destination, effect.kind) * effect.scaling) + effect.amount),
                            IsSkill = true, RequiresVulnerable = effect.requiresVulnerable,
                            ApplyVulnerable = effect.applyVulnerable, ExecuteBonus = effect.executeBonus,
                            ExcludeSelf = effect.excludeSelf, AttackValue = actor.GetAttack(destination),
                            GrantMirrorReflection = effect.grantMirrorReflection, ReflectionLimit = effect.reflectionLimit
                        });
                    }
                }
            }
            AssignTargets(plan, actor.HealingChargesRemaining > 0);
            return plan;
        }

        // Vulnerability is an action-wide resource and is handled by the controller, not per hit.
        internal static void Apply(BattleEffectStep effect, BattleUnitState target)
        {
            int value = effect.Value;
            switch (effect.Kind)
            {
                case EffectKind.Damage:
                    if (effect.ExecuteBonus && target.CurrentHealth <= 2 * effect.AttackValue)
                        value += effect.AttackValue;
                    target.ApplyDamage(value);
                    break;
                case EffectKind.Heal: target.Heal(value); break;
                case EffectKind.GainArmor:
                    target.GainArmor(value);
                    if (effect.GrantMirrorReflection) target.GrantMirrorReflection(effect.ReflectionLimit);
                    break;
            }
        }

        private static int Stat(BattleUnitState actor, FormDefinition form, EffectKind kind) =>
            kind == EffectKind.Damage ? actor.GetAttack(form) :
            kind == EffectKind.Heal ? actor.GetSupport(form) : actor.GetDefense(form);

        private static bool IsSingle(EffectTarget target) =>
            target == EffectTarget.AllySingle || target == EffectTarget.EnemySingle;

        private static void AssignTargets(BattleActionPlan plan, bool canHeal)
        {
            BattleEffectStep previous = null;
            foreach (BattleEffectStep step in plan.Steps)
            {
                // Keep exhausted healing in previews, but it cannot request a target or
                // split two otherwise consecutive selections during actual resolution.
                if (step.Kind == EffectKind.Heal && !canHeal) continue;
                if (IsSingle(step.Target))
                {
                    // A self effect between two enemy effects does not request another enemy click.
                    // An ally single-target segment does, so mixed-team targeting stays explicit.
                    if (previous != null && previous.Target == step.Target)
                        step.TargetIndex = previous.TargetIndex;
                    else
                    {
                        step.TargetIndex = plan.TargetRules.Count;
                        plan.TargetRules.Add(step.Target);
                        plan.TargetGroups.Add(step.TargetIndex);
                    }
                    previous = step;
                }
            }
        }

        private static void Add(BattleActionPlan plan, BattleUnitState actor, FormDefinition form,
            EffectDefinition[] effects)
        {
            if (effects == null) return;
            foreach (EffectDefinition effect in effects)
            {
                if (effect == null) continue;
                plan.Steps.Add(new BattleEffectStep
                {
                    Kind = effect.kind, Target = effect.target, Source = form.name,
                    Value = Mathf.Max(0, Mathf.FloorToInt(Stat(actor, form, effect.kind) * effect.scaling) + effect.amount),
                    AttackValue = actor.GetAttack(form)
                });
            }
        }
    }
}
