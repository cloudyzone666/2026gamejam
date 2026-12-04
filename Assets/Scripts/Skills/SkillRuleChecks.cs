#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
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
                CheckFixedAttack(temporary, checks);
                CheckOperationPlans(temporary, checks);
                CheckExecute(checks);
                BattleController controller = host.AddComponent<BattleController>();
                CheckController(controller, temporary, checks);
                CheckMirrorBladeController(controller, temporary, checks);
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

        private static void CheckFixedAttack(List<UnityEngine.Object> temporary, List<string> checks)
        {
            EquipmentDefinition sword = ScriptableObject.CreateInstance<EquipmentDefinition>();
            temporary.Add(sword);
            sword.attack = 5;
            sword.kind = EquipmentSlotKind.Handheld;
            foreach (int baseAttack in new[] { 8, 10, 13 })
            {
                foreach (EquipmentDefinition equipment in new[] { null, sword })
                {
                    BattleUnitState actor = Actor(baseAttack, equipment);
                    int expected = baseAttack + (equipment == null ? 0 : 5);
                    Require(actor.Attack == expected, "Opening attack must be character base plus fixed equipment bonus.");
                    // Deliberately different lower/back values catch a return to pose-based attack.
                    actor.FrontBottom.attackMultiplier = 1.5f;
                    actor.BackForm.attackMultiplier = 2f;
                    actor.Rotate();
                    Require(actor.IsRotated && actor.Attack == expected, "Rotation changed character attack.");
                    actor.Flip();
                    Require(actor.IsBack && actor.Attack == expected, "Front-to-back flip changed character attack.");
                    actor.Flip();
                    Require(!actor.IsBack && actor.IsRotated && actor.Attack == expected,
                        "Back-to-front flip changed attack or forgot the prior rotation.");
                    actor.Rotate();
                    Require(!actor.IsRotated && actor.Attack == expected &&
                        actor.GetAttack(actor.FrontTop) == expected && actor.GetAttack(actor.FrontBottom) == expected &&
                        actor.GetAttack(actor.BackForm) == expected,
                        "Returning to the original pose or planning another pose changed fixed attack.");
                }
            }
            checks.Add("Character attack: three different bases, fixed equipment +5, both rotations and both flip directions keep the same attack despite different pose values/multipliers");
        }

        private static void CheckOperationPlans(List<UnityEngine.Object> temporary, List<string> checks)
        {
            BattleUnitState actor = Actor();
            SkillDefinition rotation = Blessing(temporary, BattleActionKind.Rotate, EffectKind.Damage,
                EffectTarget.EnemySingle, 1.5f);
            Require(actor.TryEquipSkill(rotation, out _), "Could not equip rotation fixture.");
            BattleActionPlan plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            Require(!actor.IsRotated && !actor.IsBack && actor.Attack == 10,
                "Planning changed the actor form or attributes.");
            Require(plan.Steps.Count == 2 && !plan.Steps[0].IsSkill && plan.Steps[0].Value == 14 &&
                plan.Steps[1].IsSkill && plan.Steps[1].Value == 15,
                "Profession shield must read destination defense while blessing damage uses fixed character attack.");
            Require(plan.TargetRules.Count == 1, "Self shield must not add a target request.");

            SkillDefinition flip = Blessing(temporary, BattleActionKind.Flip, EffectKind.Heal,
                EffectTarget.AllySingle, 1.5f);
            Require(actor.TryEquipSkill(flip, out _), "Could not equip separate flip blessing.");
            Require(actor.GetBlessing(BattleActionKind.Rotate) == rotation && actor.GetBlessing(BattleActionKind.Flip) == flip,
                "Equipping another operation replaced the wrong blessing slot.");
            plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Flip);
            Require(plan.Steps.Count == 2 && plan.Steps[0].Value == 10 && plan.Steps[1].Value == 27 &&
                plan.TargetRules.Count == 2 && plan.TargetRules[0] == EffectTarget.EnemySingle &&
                plan.TargetRules[1] == EffectTarget.AllySingle && !actor.IsBack,
                "A healing blessing must preserve profession damage, preselect both teams and read destination support without mutation.");

            actor.FrontBottom.rotation = new[] { new EffectDefinition { scaling = 0.5f } };
            plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            Require(plan.Steps.Count == 1 && plan.Steps[0].IsSkill && plan.Steps[0].Value == 15 &&
                plan.TargetRules.Count == 1 && plan.Steps[0].TargetIndex == 0,
                "A damage blessing must replace profession damage with one hit and one target request.");
            checks.Add("Blessing plans: independent operation slots, destination shield/support, fixed attack, mixed-team targeting; damage blessings replace base damage while retaining non-damage profession effects");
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
            Require(actor.IsRotated && actor.Attack == 10 && controller.ActionPoints == 3 && controller.Enemies[0].CurrentHealth == 190 &&
                actor.CurrentArmor == 14, "Controller must preserve destination shield, change pose once, deal fixed-attack blessing damage and charge AP once.");
            controller.SelectAlly(actor);
            Require(!controller.CanBeginAction(BattleActionKind.Rotate, out _), "Second rotation in the same turn was accepted.");
            Require(!controller.CanBeginAction(BattleActionKind.Standby, out _), "Standby after rotation was accepted.");
            checks.Add("Blessing controller: cancellation is free, destination shield plus fixed-attack damage settle once, rotation and standby limits enforced");
        }

        private static void CheckMirrorBladeController(BattleController controller, List<UnityEngine.Object> temporary,
            List<string> checks)
        {
            SkillDefinition mirrorBlade = Blessing(temporary, BattleActionKind.Flip, EffectKind.Damage,
                EffectTarget.EnemySingle, 1.5f);
            mirrorBlade.displayName = "镜刃";
            EquipmentDefinition sword = ScriptableObject.CreateInstance<EquipmentDefinition>();
            temporary.Add(sword);
            sword.attack = 5;
            sword.kind = EquipmentSlotKind.Handheld;
            foreach (int baseAttack in new[] { 8, 10, 13 })
            {
                foreach (EquipmentDefinition equipment in new[] { null, sword })
                {
                    for (int pose = 0; pose < 4; pose++)
                    {
                        BattleUnitState actor = Actor(baseAttack, equipment);
                        // Both front professions have damage, so returning from the back catches
                        // an accidental second/third hit as well as the outward-flip regression.
                        actor.FrontTop.flip = new[] { new EffectDefinition { scaling = .5f } };
                        actor.FrontBottom.flip = new[] { new EffectDefinition { scaling = 1f } };
                        if ((pose & 1) != 0) actor.Rotate();
                        if ((pose & 2) != 0) actor.Flip();
                        bool wasBack = actor.IsBack;
                        bool wasRotated = actor.IsRotated;
                        int expectedAttack = baseAttack + (equipment == null ? 0 : 5);
                        int expectedDamage = expectedAttack * 3 / 2;
                        Require(actor.TryEquipSkill(mirrorBlade, out _), "Could not equip mirror-blade fixture.");
                        Require(controller.RestoreParty(new[] { actor, Actor(), Actor(), Actor() },
                            new InventoryGridState(5, 3, "Mirror Blade Checks"), new[] { Enemy(200) }),
                            "Could not load mirror-blade controller fixture.");
                        controller.StartBattle();
                        controller.SelectAlly(actor);
                        BattleActionPlan plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Flip);
                        Require(plan.Steps.Count == 1 && plan.Steps[0].Kind == EffectKind.Damage &&
                            plan.Steps[0].IsSkill && plan.Steps[0].Value == expectedDamage && plan.TargetRules.Count == 1,
                            "Mirror blade must be the only damage hit in either flip direction, using floor(1.5 * fixed attack).");
                        string preview = controller.PreviewAction(actor, BattleActionKind.Flip);
                        Require(preview.Contains("镜刃") && preview.Contains("伤害" + expectedDamage) &&
                            preview.Split('\n').Length == 2 && !preview.Contains("%") &&
                            !Regex.IsMatch(preview, @"射程\s*\d"),
                            "Mirror-blade preview must name the blessing and show only one final damage value without percentages/range numbers.");
                        Require(actor.IsBack == wasBack && actor.IsRotated == wasRotated && actor.Attack == expectedAttack,
                            "Planning/preview changed pose or fixed attack.");
                        Require(controller.BeginAction(BattleActionKind.Flip) && controller.Phase == BattlePhase.SelectingTarget,
                            "Mirror blade did not request its single enemy target.");
                        Require(actor.IsBack == wasBack && controller.ActionPoints == 4,
                            "Mirror-blade target selection changed pose or spent AP before confirmation.");
                        controller.SelectTarget(controller.Enemies[0]);
                        Require(controller.Enemies[0].CurrentHealth == 200 - expectedDamage &&
                            actor.Attack == expectedAttack && actor.IsBack != wasBack && actor.IsRotated == wasRotated &&
                            controller.ActionPoints == 2 && actor.HasUsedFlip,
                            "Mirror-blade actual damage differs from preview, adds a hidden profession hit, or changes fixed attack/pose/AP incorrectly.");
                        if (baseAttack == 8 && equipment == null)
                            Require(controller.Enemies[0].CurrentHealth == 188,
                                "An unequipped attack-8 character must deal exactly 12 with mirror blade.");
                    }
                }
            }
            checks.Add("Mirror blade production controller: bases 8/10/13, with/without +5 equipment, rotated/unrotated and both flip directions; attack 8 deals exactly 12 once, odd totals floor correctly, preview matches settlement and shows blessing/final value only");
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

        private static BattleUnitState Actor(int attack = 10, EquipmentDefinition equipment = null)
        {
            var source = new AllyDefinition { baseHealth = 100, baseArmor = 0, attackRange = 4 };
            source.frontTop = Form(attack, 8, 6);
            source.frontBottom = Form(20, 14, 12);
            source.frontBottom.rotation = new[] { new EffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.Self } };
            source.back = Form(30, 16, 18);
            source.back.flip = new[] { new EffectDefinition() };
            if (equipment != null) source.startingEquipment = new[] { equipment };
            return new BattleUnitState(source, equipment != null);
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
