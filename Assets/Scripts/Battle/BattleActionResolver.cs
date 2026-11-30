using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardCards.Battle
{
    // Planning never changes an actor. Every effect resolves before the action changes form.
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
    }

    internal sealed class BattleActionPlan
    {
        public readonly List<BattleEffectStep> Steps = new List<BattleEffectStep>();
        public readonly List<EffectTarget> TargetRules = new List<EffectTarget>();
        public readonly List<int> TargetGroups = new List<int>();
    }

    internal static class BattleActionResolver
    {
        internal static BattleActionPlan BuildPlan(BattleUnitState actor, BattleActionKind action,
            Func<EffectTarget, EffectKind, int> availableTargets = null)
        {
            var plan = new BattleActionPlan();
            // Profession terms keep their original triggering form and precede equipment and skills.
            switch (action)
            {
                case BattleActionKind.Standby:
                    Add(plan, actor.CurrentForm.standby, actor.Attack, actor.CurrentForm.name);
                    AddEquipment(plan, actor, action, actor.Attack);
                    break;
                case BattleActionKind.Rotate:
                    FormDefinition lower = actor.IsRotated ? actor.FrontTop : actor.FrontBottom;
                    int lowerAttack = actor.GetAttack(lower);
                    Add(plan, lower.rotation, lowerAttack, lower.name);
                    AddEquipment(plan, actor, action, lowerAttack);
                    break;
                case BattleActionKind.Flip:
                    if (!actor.IsBack)
                    {
                        Add(plan, actor.BackForm.flip, actor.GetAttack(actor.BackForm), actor.BackForm.name);
                    }
                    else
                    {
                        FormDefinition upper = actor.IsRotated ? actor.FrontBottom : actor.FrontTop;
                        FormDefinition bottom = actor.IsRotated ? actor.FrontTop : actor.FrontBottom;
                        Add(plan, upper.flip, actor.GetAttack(upper), upper.name);
                        Add(plan, bottom.flip, actor.GetAttack(bottom), bottom.name);
                    }
                    break;
            }
            AssignBaseTargets(plan);

            SkillDefinition skill = actor.EquippedSkill;
            if (skill == null) return plan;
            foreach (SkillTriggerDefinition trigger in skill.triggers)
            {
                if (trigger.action != action) continue;
                foreach (int index in trigger.effectIndices)
                {
                    SkillEffectDefinition effect = skill.effects[index];
                    int stat = effect.kind == EffectKind.Damage ? actor.GetAttack(actor.CurrentForm) :
                        effect.kind == EffectKind.Heal ? actor.Support : actor.Defense;
                    var step = new BattleEffectStep
                    {
                        Kind = effect.kind, Target = effect.target, Source = skill.displayName,
                        Value = Mathf.Max(0, Mathf.FloorToInt(stat * effect.scaling)),
                        TargetCount = effect.targetCount, Repetitions = 1 + effect.additionalRepeats, IsSkill = true
                    };
                    if (IsSingle(step.Target))
                    {
                        // Keep one impossible request when no target exists; the controller rejects it.
                        if (availableTargets != null)
                            step.TargetCount = Mathf.Max(1, Mathf.Min(step.TargetCount, availableTargets(step.Target, step.Kind)));
                        step.TargetIndex = plan.TargetRules.Count;
                        int group = step.TargetIndex;
                        for (int target = 0; target < step.TargetCount; target++)
                        {
                            plan.TargetRules.Add(step.Target);
                            plan.TargetGroups.Add(group);
                        }
                    }
                    plan.Steps.Add(step);
                }
            }
            return plan;
        }

        internal static void Apply(BattleEffectStep effect, BattleUnitState target)
        {
            switch (effect.Kind)
            {
                case EffectKind.Damage: target.ApplyDamage(effect.Value); break;
                case EffectKind.Heal: target.Heal(effect.Value); break;
                case EffectKind.GainArmor: target.GainArmor(effect.Value); break;
            }
        }

        private static bool IsSingle(EffectTarget target) =>
            target == EffectTarget.AllySingle || target == EffectTarget.EnemySingle;

        private static void AssignBaseTargets(BattleActionPlan plan)
        {
            EffectTarget? previousRule = null;
            int targetIndex = -1;
            foreach (BattleEffectStep step in plan.Steps)
            {
                if (IsSingle(step.Target))
                {
                    if (previousRule != step.Target)
                    {
                        targetIndex = plan.TargetRules.Count;
                        plan.TargetRules.Add(step.Target);
                        plan.TargetGroups.Add(targetIndex);
                    }
                    step.TargetIndex = targetIndex;
                }
                previousRule = step.Target;
            }
        }

        private static void AddEquipment(BattleActionPlan plan, BattleUnitState actor,
            BattleActionKind action, int attack)
        {
            foreach (EquipmentInstance item in actor.GetEquippedItems())
            {
                EquipmentEndDefinition end = action == BattleActionKind.Rotate
                    ? actor.IsRotated ? item.Definition.top : item.Definition.bottom
                    : actor.GetEquipmentEnd(item);
                if (end == null) continue;
                Add(plan, action == BattleActionKind.Rotate ? end.rotation : end.standby,
                    attack, item.Definition.displayName);
            }
        }

        private static void Add(BattleActionPlan plan, EffectDefinition[] effects, int attack, string source)
        {
            if (effects == null) return;
            foreach (EffectDefinition effect in effects)
            {
                if (effect == null) continue;
                plan.Steps.Add(new BattleEffectStep
                {
                    Kind = effect.kind, Target = effect.target, Source = source,
                    Value = Mathf.Max(0, Mathf.FloorToInt(attack * effect.scaling) + effect.amount)
                });
            }
        }
    }
}
