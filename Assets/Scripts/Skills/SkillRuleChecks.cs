#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using CardCards.Battle;
using UnityEngine;

namespace CardCards.Validation
{
    // Isolated fixtures use production state, planning and controller paths; no authored asset is changed.
    public static class SkillRuleChecks
    {
        public static void Run(List<string> checks)
        {
            var temporary = new List<UnityEngine.Object>();
            var host = new GameObject("BlessingRuleChecks_Temporary");
            temporary.Add(host);
            try
            {
                CheckAuthoring(temporary, checks);
                CheckDestinationStats(temporary, checks);
                CheckExecute(checks);
                CheckController(host.AddComponent<BattleController>(), temporary, checks);
            }
            finally
            {
                foreach (UnityEngine.Object item in temporary)
                    if (item != null) UnityEngine.Object.DestroyImmediate(item);
            }
        }

        private static void CheckAuthoring(List<UnityEngine.Object> temporary, List<string> checks)
        {
            SkillDefinition blessing = Blessing(temporary, BattleActionKind.Rotate, EffectKind.Damage,
                EffectTarget.EnemySingle, 1.5f);
            Require(blessing.TryValidate(out _), "A 150% single-operation blessing must validate.");
            blessing.effects[0].scaling = 0.9f;
            Require(!blessing.TryValidate(out _), "90% multiplier must be rejected.");
            blessing.effects[0].scaling = 1f;
            blessing.effects[0].additionalRepeats = 1;
            Require(!blessing.TryValidate(out _), "Repeated blessing triggers must be rejected.");
            blessing.effects[0].additionalRepeats = 0;
            blessing.triggers = new[] { new SkillTriggerDefinition(), new SkillTriggerDefinition { action = BattleActionKind.Flip } };
            Require(!blessing.TryValidate(out _), "A blessing cannot occupy two operation slots.");
            blessing.triggers = new[] { new SkillTriggerDefinition { action = BattleActionKind.Rotate } };
            blessing.effects[0].excludeSelf = true;
            Require(!blessing.TryValidate(out _), "Exclude-self enemy effect must be rejected.");
            checks.Add("Blessing authoring: one operation, 50% multiplier steps, no repeats, legal special-effect targets");
        }

        private static void CheckDestinationStats(List<UnityEngine.Object> temporary, List<string> checks)
        {
            BattleUnitState actor = Actor();
            SkillDefinition rotation = Blessing(temporary, BattleActionKind.Rotate, EffectKind.Damage,
                EffectTarget.EnemySingle, 1.5f);
            Require(actor.TryEquipSkill(rotation, out _), "Could not equip rotation fixture.");
            BattleActionPlan plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            Require(!actor.IsRotated && !actor.IsBack && actor.Attack == 10,
                "Planning changed the actor form or attributes.");
            Require(plan.Steps.Count == 2 && !plan.Steps[0].IsSkill && plan.Steps[0].Value == 14 &&
                plan.Steps[1].IsSkill && plan.Steps[1].Value == 30,
                "Profession shield must read destination defense, blessing damage destination attack.");
            Require(plan.TargetRules.Count == 1, "Self shield must not add a target request.");

            SkillDefinition flip = Blessing(temporary, BattleActionKind.Flip, EffectKind.Heal,
                EffectTarget.AllySingle, 1.5f);
            Require(actor.TryEquipSkill(flip, out _), "Could not equip separate flip blessing.");
            Require(actor.GetBlessing(BattleActionKind.Rotate) == rotation && actor.GetBlessing(BattleActionKind.Flip) == flip,
                "Equipping another operation replaced the wrong blessing slot.");
            plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Flip);
            Require(plan.Steps.Count == 2 && plan.Steps[0].Value == 30 && plan.Steps[1].Value == 27 &&
                plan.TargetRules.Count == 2 && plan.TargetRules[0] == EffectTarget.EnemySingle &&
                plan.TargetRules[1] == EffectTarget.AllySingle && !actor.IsBack,
                "Mixed-team plan must preselect both segments and read destination healing without mutation.");

            actor.FrontBottom.rotation = new[] { new EffectDefinition { scaling = 0.5f } };
            plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            Require(plan.Steps[0].Value == 10 && plan.TargetRules.Count == 1 &&
                plan.Steps[0].TargetIndex == plan.Steps[1].TargetIndex,
                "Consecutive profession/blessing damage must share the selected target.");
            checks.Add("Blessing plans: independent operation slots, profession then blessing, destination stats, mixed-team preselection and shared enemy selection");
        }

        private static void CheckExecute(List<string> checks)
        {
            var normal = new BattleUnitState(Enemy(21));
            var threshold = new BattleUnitState(Enemy(20));
            var effect = new BattleEffectStep { Kind = EffectKind.Damage, Value = 10, AttackValue = 10, ExecuteBonus = true };
            BattleActionResolver.Apply(effect, normal);
            BattleActionResolver.Apply(effect, threshold);
            Require(normal.CurrentHealth == 11 && !threshold.IsAlive,
                "Execute bonus must use inclusive HP<=2A and add A, not unconditional kill.");
            var highHealth = new BattleUnitState(Enemy(100));
            effect.Value = 1;
            effect.AttackValue = 10;
            BattleActionResolver.Apply(effect, highHealth);
            Require(highHealth.CurrentHealth == 99, "Execute must not trigger above its threshold.");
            checks.Add("Execute: inclusive threshold, attack-scaled additional damage, no unconditional boss execution");
        }

        private static void CheckController(BattleController controller, List<UnityEngine.Object> temporary,
            List<string> checks)
        {
            BattleUnitState actor = Actor();
            SkillDefinition blessing = Blessing(temporary, BattleActionKind.Rotate, EffectKind.Damage,
                EffectTarget.EnemySingle, 1f);
            actor.TryEquipSkill(blessing, out _);
            Require(controller.RestoreParty(new[] { actor, Actor(), Actor(), Actor() },
                new InventoryGridState(5, 3, "Blessing Checks"), new[] { Enemy(200) }), "Could not load controller fixture.");
            controller.StartBattle();
            controller.SelectAlly(actor);
            Require(controller.BeginAction(BattleActionKind.Rotate), "Rotation could not start.");
            Require(!actor.IsRotated && controller.ActionPoints == 4, "Target selection changed form or spent AP.");
            controller.CancelSelection();
            Require(!actor.IsRotated && controller.ActionPoints == 4, "Cancellation changed form or spent AP.");
            controller.SelectAlly(actor);
            Require(controller.BeginAction(BattleActionKind.Rotate), "Second rotation selection could not start.");
            controller.SelectTarget(controller.Enemies[0]);
            Require(actor.IsRotated && controller.ActionPoints == 3 && controller.Enemies[0].CurrentHealth == 180 &&
                actor.CurrentArmor == 14, "Controller must resolve shield, change form once, apply destination blessing and charge AP once.");
            controller.SelectAlly(actor);
            Require(!controller.CanBeginAction(BattleActionKind.Rotate, out _), "Second rotation in the same turn was accepted.");
            Require(!controller.CanBeginAction(BattleActionKind.Standby, out _), "Standby after rotation was accepted.");
            checks.Add("Blessing controller: cancellation is free, integration uses destination stats once, rotation and standby limits enforced");
        }

        private static SkillDefinition Blessing(List<UnityEngine.Object> temporary, BattleActionKind action,
            EffectKind kind, EffectTarget target, float scaling)
        {
            SkillDefinition value = ScriptableObject.CreateInstance<SkillDefinition>();
            temporary.Add(value);
            value.displayName = "Verification Blessing";
            value.triggers = new[] { new SkillTriggerDefinition { action = action } };
            value.effects = new[] { new SkillEffectDefinition { kind = kind, target = target, scaling = scaling } };
            return value;
        }

        private static BattleUnitState Actor()
        {
            var source = new AllyDefinition { baseHealth = 100, baseArmor = 0, attackRange = 4 };
            source.frontTop = Form(10, 8, 6);
            source.frontBottom = Form(20, 14, 12);
            source.frontBottom.rotation = new[] { new EffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.Self } };
            source.back = Form(30, 16, 18);
            source.back.flip = new[] { new EffectDefinition() };
            return new BattleUnitState(source, false);
        }

        private static FormDefinition Form(int attack, int defense, int support) => new FormDefinition
        {
            initialAttack = attack, initialDefense = defense, initialSupport = support,
            standby = Array.Empty<EffectDefinition>(), rotation = Array.Empty<EffectDefinition>(), flip = Array.Empty<EffectDefinition>()
        };
        private static EnemyDefinition Enemy(int health) => new EnemyDefinition
            { maxHealth = health, maxArmor = 0, intentDamage = new[] { 0 }, attackRange = 4 };
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
