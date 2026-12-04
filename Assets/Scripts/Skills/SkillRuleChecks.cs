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
                CheckHealingTargetRequests(controller, temporary, checks);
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

        private static void CheckHealingTargetRequests(BattleController controller, List<UnityEngine.Object> temporary,
            List<string> checks)
        {
            // Standby, rotation and both flip directions share the same real controller path.
            // StartBattle restores the normal two charges; fixture consumption happens afterwards.
            var actions = new[] { BattleActionKind.Standby, BattleActionKind.Rotate, BattleActionKind.Flip, BattleActionKind.Flip };
            for (int operation = 0; operation < actions.Length; operation++)
            {
                BattleActionKind action = actions[operation];
                for (int charges = 0; charges <= 1; charges++)
                {
                    BattleUnitState actor = Actor();
                    actor.FrontTop.standby = new[] { new EffectDefinition() };
                    actor.FrontBottom.rotation = new[] { new EffectDefinition() };
                    actor.FrontTop.flip = new[] { new EffectDefinition() };
                    if (operation == 3) actor.Flip();
                    SkillDefinition healing = Blessing(temporary, action, EffectKind.Heal, EffectTarget.AllySingle, 1f);
                    Require(actor.TryEquipSkill(healing, out _), "Could not equip mixed damage/healing fixture.");
                    BattleUnitState recipient = Actor();
                    RestoreHealingFixture(controller, actor, recipient, charges);
                    bool wasBack = actor.IsBack, wasRotated = actor.IsRotated;
                    BattleActionPlan plan = BattleActionResolver.BuildPlan(actor, action);
                    Require(plan.Steps.Count == 2 && plan.Steps[0].Kind == EffectKind.Damage &&
                        plan.Steps[1].Kind == EffectKind.Heal && plan.TargetRules.Count == (charges == 0 ? 1 : 2) &&
                        plan.TargetRules[0] == EffectTarget.EnemySingle &&
                        (charges == 0 ? plan.Steps[1].TargetIndex == -1 : plan.TargetRules[1] == EffectTarget.AllySingle),
                        "Mixed healing target requests do not match remaining charges for " + action + "/back=" + wasBack + "/charges=" + charges);
                    string preview = controller.PreviewAction(actor, action);
                    Require(preview.Contains("回复生命") && (charges != 0 || preview.Contains("回复生命0（治疗次数耗尽）")),
                        "Exhausted healing must remain in the preview with its zero result and reason.");
                    controller.SelectAlly(actor);
                    Require(controller.BeginAction(action) && controller.Phase == BattlePhase.SelectingTarget &&
                        controller.PendingTargetRule == EffectTarget.EnemySingle && controller.CanTarget(controller.Enemies[0]) &&
                        !controller.CanTarget(recipient), "Mixed damage/healing must first request only an enemy.");
                    controller.CancelSelection();
                    Require(controller.Phase == BattlePhase.PlayerTurn && controller.ActionPoints == 4 &&
                        actor.IsBack == wasBack && actor.IsRotated == wasRotated && !actor.HasChangedFormThisTurn &&
                        actor.HealingChargesRemaining == charges && recipient.CurrentHealth == 50 && controller.Enemies[0].CurrentHealth == 200,
                        "Cancelling a healing action changed AP, pose, charges or health.");
                    controller.SelectAlly(actor);
                    Require(controller.BeginAction(action), "Could not retry mixed damage/healing action.");
                    controller.SelectTarget(controller.Enemies[0]);
                    if (charges > 0)
                    {
                        Require(controller.Phase == BattlePhase.SelectingTarget && controller.PendingTargetRule == EffectTarget.AllySingle &&
                            controller.CanTarget(recipient) && !controller.CanTarget(controller.Enemies[0]) &&
                            controller.ActionPoints == 4 && actor.IsBack == wasBack && actor.IsRotated == wasRotated &&
                            actor.HealingChargesRemaining == charges && recipient.CurrentHealth == 50 && controller.Enemies[0].CurrentHealth == 200,
                            "An available heal must request a second allied target before committing any effect.");
                        controller.SelectTarget(recipient);
                    }
                    int expectedHealth = charges == 0 ? 50 : 50 + plan.Steps[1].Value;
                    Require(controller.Phase == BattlePhase.PlayerTurn && controller.Enemies[0].CurrentHealth == 190 &&
                        recipient.CurrentHealth == expectedHealth && actor.HealingChargesRemaining == 0 &&
                        controller.ActionPoints == (action == BattleActionKind.Standby ? 4 : action == BattleActionKind.Rotate ? 3 : 2) &&
                        actor.IsBack == (action == BattleActionKind.Flip ? !wasBack : wasBack) &&
                        actor.IsRotated == (action == BattleActionKind.Rotate ? !wasRotated : wasRotated) &&
                        (action == BattleActionKind.Standby ? actor.HasUsedStandby :
                            actor.HasChangedFormThisTurn && (action == BattleActionKind.Rotate ? actor.HasUsedRotation : actor.HasUsedFlip)),
                        "Mixed healing settlement requested a redundant target, reset charges, or changed damage/AP/pose/operation marks.");
                    controller.SelectAlly(actor);
                    Require(!controller.CanBeginAction(action, out _), "Healing selection refreshed the operation's per-turn allowance.");
                }
            }
            checks.Add("Healing target requests through production controller: standby, rotation and both flip directions preserve explicit enemy+ally selection with charges; exhausted healing keeps its zero/reason preview but commits after one enemy selection; cancellation is atomic and AP/pose/operation limits/charges settle once without refresh");

            CheckExhaustedPureHealing(controller, temporary, checks);
            CheckExhaustedProfessionHealing(controller, checks);
            CheckExhaustedHealingWithShield(controller, temporary, checks);
            CheckHealingBetweenEnemyEffects(controller, temporary, checks);
        }

        private static void CheckExhaustedPureHealing(BattleController controller, List<UnityEngine.Object> temporary,
            List<string> checks)
        {
            foreach (BattleActionKind action in new[] { BattleActionKind.Standby, BattleActionKind.Rotate, BattleActionKind.Flip })
            {
                BattleUnitState actor = Actor();
                actor.FrontBottom.rotation = Array.Empty<EffectDefinition>();
                actor.BackForm.flip = Array.Empty<EffectDefinition>();
                Require(actor.TryEquipSkill(Blessing(temporary, action, EffectKind.Heal, EffectTarget.AllySingle, 1f), out _),
                    "Could not equip pure-healing fixture.");
                BattleUnitState recipient = Actor();
                RestoreHealingFixture(controller, actor, recipient, 0);
                BattleActionPlan plan = BattleActionResolver.BuildPlan(actor, action);
                Require(plan.Steps.Count == 1 && plan.Steps[0].Kind == EffectKind.Heal && plan.TargetRules.Count == 0,
                    "Exhausted pure healing must retain its preview step without a target request.");
                controller.SelectAlly(actor);
                Require(controller.BeginAction(action) && controller.Phase == BattlePhase.PlayerTurn &&
                    recipient.CurrentHealth == 50 && actor.HealingChargesRemaining == 0 && controller.Enemies[0].CurrentHealth == 200 &&
                    controller.ActionPoints == (action == BattleActionKind.Standby ? 4 : action == BattleActionKind.Rotate ? 3 : 2) &&
                    actor.IsRotated == (action == BattleActionKind.Rotate) && actor.IsBack == (action == BattleActionKind.Flip) &&
                    (action == BattleActionKind.Standby ? actor.HasUsedStandby : actor.HasChangedFormThisTurn),
                    "Exhausted pure healing must perform the operation immediately without healing, targets or resource reset.");
            }
            checks.Add("Exhausted pure-healing standby/rotation/flip: no target selection, no heal, normal AP/pose/operation consumption and zero charges retained");
        }

        private static void CheckExhaustedProfessionHealing(BattleController controller, List<string> checks)
        {
            BattleUnitState actor = Actor(), recipient = Actor();
            actor.FrontTop.standby = new[] { new EffectDefinition { kind = EffectKind.Heal, target = EffectTarget.AllySingle } };
            RestoreHealingFixture(controller, actor, recipient, 0);
            BattleActionPlan plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Standby);
            Require(plan.Steps.Count == 1 && !plan.Steps[0].IsSkill && plan.TargetRules.Count == 0 &&
                controller.PreviewAction(actor, BattleActionKind.Standby).Contains("回复生命0（治疗次数耗尽）"),
                "Exhausted profession healing must use the same preview and target rules as blessing healing.");
            controller.SelectAlly(actor);
            Require(controller.BeginAction(BattleActionKind.Standby) && controller.Phase == BattlePhase.PlayerTurn &&
                actor.HealingChargesRemaining == 0 && actor.HasUsedStandby && controller.ActionPoints == 4 && recipient.CurrentHealth == 50,
                "An exhausted profession heal requested a useless target or changed healing/AP/operation rules.");
            checks.Add("Profession healing obeys the same exhausted zero/reason preview, no-target settlement and charge/operation rules as blessing healing");
        }

        private static void CheckExhaustedHealingWithShield(BattleController controller, List<UnityEngine.Object> temporary,
            List<string> checks)
        {
            BattleUnitState actor = Actor(), recipient = Actor();
            SkillDefinition blessing = Blessing(temporary, BattleActionKind.Standby, EffectKind.Heal, EffectTarget.AllySingle, 1f);
            blessing.effects = new[]
            {
                blessing.effects[0],
                new SkillEffectDefinition { kind = EffectKind.GainArmor, target = EffectTarget.AllySingle, scaling = 1f }
            };
            blessing.triggers[0].effectIndices = new[] { 0, 1 };
            Require(actor.TryEquipSkill(blessing, out _), "Could not equip healing/shield fixture.");
            RestoreHealingFixture(controller, actor, recipient, 0);
            BattleActionPlan plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Standby);
            Require(plan.TargetRules.Count == 1 && plan.TargetRules[0] == EffectTarget.AllySingle &&
                plan.Steps[0].TargetIndex == -1 && plan.Steps[1].TargetIndex == 0,
                "Skipping exhausted healing must preserve the allied shield target request.");
            controller.SelectAlly(actor);
            Require(controller.BeginAction(BattleActionKind.Standby) && controller.Phase == BattlePhase.SelectingTarget &&
                controller.PendingTargetRule == EffectTarget.AllySingle && controller.CanTarget(recipient) && !controller.CanTarget(controller.Enemies[0]),
                "A surviving shield effect still requires an allied target.");
            controller.SelectTarget(recipient);
            Require(controller.Phase == BattlePhase.PlayerTurn && recipient.CurrentHealth == 50 && recipient.CurrentArmor == 8 &&
                actor.HealingChargesRemaining == 0 && actor.HasUsedStandby && controller.ActionPoints == 4,
                "Exhausted healing blocked or changed the remaining shield effect.");
            checks.Add("Exhausted healing plus allied shield retains one required allied selection, grants the shield and consumes standby without healing or refreshing charges");
        }

        private static void CheckHealingBetweenEnemyEffects(BattleController controller, List<UnityEngine.Object> temporary,
            List<string> checks)
        {
            foreach (int charges in new[] { 0, 1 })
            {
                BattleUnitState actor = Actor(), recipient = Actor();
                SkillDefinition blessing = Blessing(temporary, BattleActionKind.Standby, EffectKind.Damage, EffectTarget.EnemySingle, 1f);
                blessing.effects = new[]
                {
                    blessing.effects[0],
                    new SkillEffectDefinition { kind = EffectKind.Heal, target = EffectTarget.AllySingle, scaling = 1f },
                    new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemySingle, scaling = 1f }
                };
                blessing.triggers[0].effectIndices = new[] { 0, 1, 2 };
                Require(actor.TryEquipSkill(blessing, out _), "Could not equip damage/heal/damage fixture.");
                RestoreHealingFixture(controller, actor, recipient, charges);
                BattleActionPlan plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Standby);
                Require(plan.TargetRules.Count == (charges == 0 ? 1 : 3) &&
                    plan.Steps[2].TargetIndex == (charges == 0 ? 0 : 2),
                    "Only effective allied healing should split enemy effects into separate target segments.");
                controller.SelectAlly(actor);
                Require(controller.BeginAction(BattleActionKind.Standby), "Could not begin damage/heal/damage fixture.");
                controller.SelectTarget(controller.Enemies[0]);
                if (charges > 0)
                {
                    Require(controller.Phase == BattlePhase.SelectingTarget && controller.PendingTargetRule == EffectTarget.AllySingle,
                        "An available intervening heal lost its allied request.");
                    controller.SelectTarget(recipient);
                    Require(controller.Phase == BattlePhase.SelectingTarget && controller.PendingTargetRule == EffectTarget.EnemySingle &&
                        controller.Enemies[0].CurrentHealth == 200 && recipient.CurrentHealth == 50,
                        "A real healing segment must retain a final enemy request and atomic settlement.");
                    controller.SelectTarget(controller.Enemies[1]);
                }
                Require(controller.Phase == BattlePhase.PlayerTurn && actor.HealingChargesRemaining == 0 &&
                    actor.HasUsedStandby && controller.ActionPoints == 4 && recipient.CurrentHealth == (charges == 0 ? 50 : 56) &&
                    controller.Enemies[0].CurrentHealth == (charges == 0 ? 180 : 190) &&
                    controller.Enemies[1].CurrentHealth == (charges == 0 ? 200 : 190),
                    "Exhausted intervening healing requested another enemy or changed ordered multi-effect settlement.");
            }
            checks.Add("Damage/heal/damage controller sequence: available healing keeps enemy/ally/enemy requests and atomic settlement; exhausted healing needs one enemy click for both hits, no duplicate enemy request and no heal");
        }

        private static void RestoreHealingFixture(BattleController controller, BattleUnitState actor,
            BattleUnitState recipient, int remainingCharges)
        {
            Require(controller.RestoreParty(new[] { actor, recipient, Actor(), Actor() },
                new InventoryGridState(5, 3, "Healing Target Checks"), new[] { Enemy(200), Enemy(200) }),
                "Could not restore healing-target controller fixture.");
            controller.StartBattle();
            while (actor.HealingChargesRemaining > remainingCharges) actor.ConsumeHealingCharge();
            recipient.ApplyDamage(50);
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
