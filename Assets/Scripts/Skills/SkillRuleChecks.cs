#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using CardCards.Battle;
using UnityEngine;

namespace CardCards.Validation
{
    // Synchronous runtime checks use an isolated controller, never the live run or authored assets.
    public static class SkillRuleChecks
    {
        public static void Run(List<string> checks)
        {
            var temporary = new List<UnityEngine.Object>();
            var host = new GameObject("SkillRuleChecks_Temporary");
            temporary.Add(host);
            BattleController controller = host.AddComponent<BattleController>();
            try
            {
                SkillDefinition shared = MakeSkill(temporary, BattleActionKind.Rotate, EffectKind.Damage,
                    EffectTarget.EnemySingle, 0.8f);
                shared.triggers = new[]
                {
                    new SkillTriggerDefinition { action = BattleActionKind.Standby },
                    new SkillTriggerDefinition { action = BattleActionKind.Rotate }
                };
                Require(shared.TryValidate(out _) && SkillBudget.CalculateCost(shared) == 48,
                    "Shared effect must cost once: standby12 + rotation6 + effect30 = 48.");
                shared.effects[0].scaling = 0.5f;
                Require(!shared.TryValidate(out _), "Underfilled skill budget was accepted.");
                shared.effects[0].scaling = 1.5f;
                Require(!shared.TryValidate(out _), "Over-budget skill was accepted.");
                shared.effects[0].scaling = 0.85f;
                Require(!shared.TryValidate(out _), "Fractional multiplier step was accepted.");
                shared.effects[0].scaling = 0.8f;
                checks.Add("Skill budget: shared effects charged once, 90–100% range, multiplier steps and over-budget rejection");

                CheckProfessionTerms(controller, temporary, checks);
                CheckSharedSingleTarget(controller, temporary, checks);

                // This fixture explicitly excludes profession terms to isolate each new skill's stat source.
                BattleUnitState actor = MakeActor();
                Require(actor.EquippedSkill == null && BattleActionResolver.BuildPlan(actor, BattleActionKind.Standby).Steps.Count == 0 &&
                    actor.StandbyDamage == 0, "Skill-only fixture unexpectedly contains a profession effect.");
                Require(actor.TryEquipSkill(shared, out _), "Generic skill could not be equipped.");
                BattleActionPlan plannedRotation = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
                Require(plannedRotation.Steps.Count == 1 && plannedRotation.Steps[0].Value == 8 &&
                    !actor.IsRotated && !actor.IsBack && actor.Attack == 10,
                    "BuildPlan must read the current attack without changing form.");
                Load(controller, actor, 100);
                controller.StartBattle();
                controller.SelectAlly(actor);
                Require(controller.BeginAction(BattleActionKind.Rotate), "Rotation could not begin.");
                Require(!actor.IsRotated && controller.ActionPoints == 4, "Target planning mutated actor or AP.");
                controller.CancelSelection();
                Require(controller.Phase == BattlePhase.PlayerTurn && !actor.IsRotated && controller.ActionPoints == 4,
                    "Cancellation changed form or spent AP.");
                controller.SelectAlly(actor);
                controller.BeginAction(BattleActionKind.Rotate);
                controller.SelectTarget(controller.Enemies[0]);
                Require(actor.IsRotated && actor.Attack == 20 && controller.Enemies[0].CurrentHealth == 92 &&
                    controller.ActionPoints == 3, "Rotation skill did not read the attack before rotation.");
                controller.SelectAlly(actor);
                Require(!controller.CanBeginAction(BattleActionKind.Standby, out _), "Rotation standby restriction changed.");
                checks.Add("Skill-only rotation reads the current form without mutating planning; target cancellation/AP and standby restrictions remain");

                SkillDefinition split = MakeSkill(temporary, BattleActionKind.Rotate, EffectKind.Damage,
                    EffectTarget.EnemySingle, 0.8f);
                split.rarity = SkillRarity.Epic;
                split.triggers = new[]
                {
                    new SkillTriggerDefinition { action = BattleActionKind.Rotate, effectIndices = new[] { 0 } },
                    new SkillTriggerDefinition { action = BattleActionKind.Flip, effectIndices = new[] { 1 } }
                };
                split.effects = new[]
                {
                    new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemySingle, scaling = 0.8f },
                    new SkillEffectDefinition { kind = EffectKind.Heal, target = EffectTarget.Self, scaling = 1.2f }
                };
                Require(split.TryValidate(out _) && SkillBudget.CalculateCost(split) == 93,
                    "Two-trigger/two-effect fixture must fit the Epic budget.");
                actor = MakeActor();
                actor.RestorePersistentState(50, 0, false, false, split);
                Load(controller, actor, 100);
                controller.StartBattle();
                Submit(controller, actor, BattleActionKind.Rotate, controller.Enemies[0]);
                Require(controller.Enemies[0].CurrentHealth == 92 && actor.CurrentHealth == 50,
                    "Rotation executed a healing effect bound only to flip.");
                controller.SelectAlly(actor);
                Require(controller.BeginAction(BattleActionKind.Flip) && actor.IsBack && actor.CurrentHealth == 64 &&
                    controller.Enemies[0].CurrentHealth == 92,
                    "Flip did not execute only its own healing branch using support before the flip.");
                checks.Add("Independent trigger bindings: rotate executes damage only; flip executes healing only; unbound effects never execute");

                SkillDefinition flip = MakeSkill(temporary, BattleActionKind.Flip, EffectKind.Damage,
                    EffectTarget.EnemySingle, 1f);
                actor = MakeActor();
                Require(actor.TryEquipSkill(flip, out _), "Valid flip skill could not equip.");
                Load(controller, actor, 200);
                controller.StartBattle();
                Submit(controller, actor, BattleActionKind.Flip, controller.Enemies[0]);
                Require(actor.IsBack && controller.Enemies[0].CurrentHealth == 190,
                    "Front-to-back skill did not read front attack before the flip.");
                // A fresh encounter keeps back orientation and resets action points for the return test.
                controller.BeginEncounter(new[] { Enemy(200) });
                controller.StartBattle();
                Submit(controller, actor, BattleActionKind.Flip, controller.Enemies[0]);
                Require(!actor.IsBack && controller.Enemies[0].CurrentHealth == 170,
                    "Back-to-front skill must trigger once, not once for each profession.");
                checks.Add("Flip skill reads the form before flipping in both directions and triggers once on return");

                SkillDefinition doubleRepeat = MakeSkill(temporary, BattleActionKind.Standby, EffectKind.Damage,
                    EffectTarget.EnemySingle, 0.9f);
                doubleRepeat.rarity = SkillRarity.Epic;
                doubleRepeat.effects[0].targetCount = 2;
                doubleRepeat.effects[0].additionalRepeats = 1;
                Require(doubleRepeat.TryValidate(out _) && SkillBudget.CalculateCost(doubleRepeat) == 96,
                    "Double/repeat fixture budget is invalid.");
                actor = MakeActor();
                actor.TryEquipSkill(doubleRepeat, out _);
                Load(controller, actor, 5, 100, 100);
                controller.StartBattle();
                controller.SelectAlly(actor);
                controller.BeginAction(BattleActionKind.Standby);
                BattleUnitState first = controller.Enemies[0], second = controller.Enemies[1], unselected = controller.Enemies[2];
                controller.SelectTarget(first);
                Require(!controller.CanTarget(first), "Double-target selection accepted the same unit twice.");
                controller.SelectTarget(second);
                Require(!first.IsAlive && second.CurrentHealth == 82 && unselected.CurrentHealth == 100 &&
                    actor.HasUsedStandby && controller.ActionPoints == 4,
                    "Repeat targets changed after a death, or standby/AP rules changed.");
                actor = MakeActor();
                actor.TryEquipSkill(doubleRepeat, out _);
                Load(controller, actor, 100);
                controller.StartBattle();
                Submit(controller, actor, BattleActionKind.Standby, controller.Enemies[0]);
                Require(controller.Phase == BattlePhase.PlayerTurn && controller.Enemies[0].CurrentHealth == 82,
                    "Double-target skill failed to degrade to the one available target.");
                checks.Add("Double targets are distinct, degrade to available units, and repeats skip dead selections without replacement");

                SkillDefinition all = MakeSkill(temporary, BattleActionKind.Standby, EffectKind.Damage,
                    EffectTarget.EnemyAll, 0.8f);
                all.rarity = SkillRarity.Epic;
                Require(all.TryValidate(out _) && SkillBudget.CalculateCost(all) == 90,
                    "All-target fixture must fit the Epic budget.");
                actor = MakeActor(1);
                Require(actor.TryEquipSkill(all, out _), "All-target fixture skill could not equip.");
                Load(controller, actor, 5, 100, 100);
                controller.StartBattle();
                first = controller.Enemies[0]; second = controller.Enemies[1]; unselected = controller.Enemies[2];
                Require(!controller.CanReach(actor, second) && !controller.CanReach(actor, unselected),
                    "All-target range fixture must begin with only the front enemy in range.");
                controller.SelectAlly(actor);
                Require(controller.BeginAction(BattleActionKind.Standby) && !first.IsAlive &&
                    second.CurrentHealth == 92 && unselected.CurrentHealth == 100,
                    "An all-target hit must recalculate range after the front enemy dies, without hitting an enemy still out of range.");
                checks.Add("All-target damage reevaluates range per enemy: a rear enemy enters range after the front dies in the same effect");

                SkillDefinition heal = MakeSkill(temporary, BattleActionKind.Flip, EffectKind.Heal, EffectTarget.Self, 1f);
                actor = MakeActor();
                actor.RestorePersistentState(50, 0, false, false, heal);
                BattleActionPlan plannedHeal = BattleActionResolver.BuildPlan(actor, BattleActionKind.Flip);
                Require(plannedHeal.Steps.Count == 1 && plannedHeal.Steps[0].Value == 6 && !actor.IsBack &&
                    actor.CurrentHealth == 50 && actor.Support == 6,
                    "Healing planning must read current support and leave form/resources untouched.");
                Load(controller, actor, 100);
                controller.StartBattle();
                controller.SelectAlly(actor);
                controller.BeginAction(BattleActionKind.Flip);
                Require(actor.IsBack && actor.CurrentHealth == 56 && actor.Support == 18,
                    "Skill healing must read support before the flip, not attack or destination support.");
                SkillDefinition shield = MakeSkill(temporary, BattleActionKind.Flip, EffectKind.GainArmor, EffectTarget.Self, 1f);
                actor = MakeActor();
                actor.RestorePersistentState(50, 0, false, false, shield);
                BattleActionPlan plannedShield = BattleActionResolver.BuildPlan(actor, BattleActionKind.Flip);
                Require(plannedShield.Steps.Count == 1 && plannedShield.Steps[0].Value == 8 && !actor.IsBack &&
                    actor.CurrentArmor == 0 && actor.Defense == 8,
                    "Armor planning must read current defense and leave form/resources untouched.");
                Load(controller, actor, 100);
                controller.StartBattle();
                controller.SelectAlly(actor);
                controller.BeginAction(BattleActionKind.Flip);
                Require(actor.IsBack && actor.CurrentArmor == 8 && actor.Defense == 16,
                    "Skill armor must read defense before the flip, not attack or destination defense.");
                shield.requiredProfession = "shield";
                Require(!actor.CanEquipSkill(shield, out _), "Back profession incorrectly grants equip eligibility.");
                shared.requiredProfession = "melee";
                Require(actor.CanEquipSkill(shared, out _), "Matching either front profession must permit equip.");
                actor.RestorePersistentState(0, 3, true, true, shared);
                Require(!actor.IsAlive && actor.CurrentHealth == 0 && actor.IsBack && actor.IsRotated &&
                    actor.EquippedSkill == shared, "Persistent restoration revived or reset a dead ally.");
                checks.Add("Healing uses support, shields use defense, front-only profession eligibility and dead-unit persistence");

                CheckEffectBeforeFormChange(controller, temporary, checks);

                EquipmentDefinition item = ScriptableObject.CreateInstance<EquipmentDefinition>();
                temporary.Add(item);
                item.contentId = "verification_blade";
                item.attack = 2;
                actor = MakeProfessionActor();
                Require(actor.EquipmentGrids[0].TryAdd(new EquipmentInstance(item, "restored-item-id"), 0, 0, false, out _),
                    "Equipment could not be installed.");
                actor.RecalculateStats();
                actor.RestorePersistentState(45, 7, false, false, shared);
                Load(controller, actor, 5);
                InventoryGridState backpack = controller.Backpack;
                int victories = 0;
                controller.BattleEnded += phase => { if (phase == BattlePhase.Victory) victories++; };
                controller.StartBattle();
                controller.SelectAlly(actor);
                controller.BeginAction(BattleActionKind.Standby);
                controller.SelectTarget(controller.Enemies[0]); // profession and skill share this single selection
                Require(victories == 1 && controller.Phase == BattlePhase.Victory,
                    "Victory event was missing or repeated.");
                Require(controller.BeginEncounter(new[] { Enemy(100) }) && ReferenceEquals(controller.Allies[0], actor) &&
                    ReferenceEquals(backpack, controller.Backpack) && actor.CurrentHealth == 45 && actor.CurrentArmor == 7 &&
                    actor.EquippedSkill == shared && !actor.HasUsedStandby &&
                    actor.EquipmentGrids[0].Placements[0].Item.Id == "restored-item-id",
                    "Encounter entry recreated party, resources, inventory or skills.");
                BattleActionPlan order = BattleActionResolver.BuildPlan(actor, BattleActionKind.Standby);
                Require(order.Steps.Count == 2 && order.Steps[0].Source == actor.CurrentForm.name &&
                    order.Steps[0].Value == 8 && !order.Steps[0].IsSkill &&
                    order.Steps[1].IsSkill && order.Steps[1].Value == 8,
                    "Flat equipment attack must affect profession and skill values without creating an extra effect step.");
                checks.Add("Flat equipment attack affects profession/skill values with no extra trigger; single victory event and exact party/inventory/resource/skill identity persist between encounters");
            }
            finally
            {
                // This synchronous fixture is destroyed before Unity can invoke its Start method.
                foreach (UnityEngine.Object item in temporary)
                    if (item != null) UnityEngine.Object.DestroyImmediate(item);
            }
        }

        private static void CheckProfessionTerms(BattleController controller, List<UnityEngine.Object> temporary,
            List<string> checks)
        {
            // Use the existing Unity profession definitions, with fixed expected results independent of BuildPlan.
            BattleUnitState actor = MakeProfessionActor();
            BattleActionPlan standby = BattleActionResolver.BuildPlan(actor, BattleActionKind.Standby);
            BattleActionPlan rotation = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            BattleActionPlan flip = BattleActionResolver.BuildPlan(actor, BattleActionKind.Flip);
            Require(actor.EquippedSkill == null && actor.StandbyDamage == 6 &&
                standby.Steps.Count == 1 && standby.Steps[0].Value == 6 &&
                rotation.Steps.Count == 1 && rotation.Steps[0].Value == 6 &&
                flip.Steps.Count == 1 && flip.Steps[0].Value == 7 &&
                !actor.IsBack && !actor.IsRotated && actor.Attack == 8,
                "Empty slots must retain old Unity sword standby 6, lower guard rotation 6 and mirror flip 7 without mutating planning.");
            Load(controller, actor, 100);
            controller.StartBattle();
            Submit(controller, actor, BattleActionKind.Standby, controller.Enemies[0]);
            Require(controller.Enemies[0].CurrentHealth == 94 && actor.HasUsedStandby,
                "The real sword profession's standby must damage with an empty skill slot.");

            actor = MakeProfessionActor();
            Load(controller, actor, 100);
            controller.StartBattle();
            Submit(controller, actor, BattleActionKind.Rotate, controller.Enemies[0]);
            Require(actor.IsRotated && actor.Attack == 3 && controller.Enemies[0].CurrentHealth == 94,
                "The real lower guard profession's rotation must damage before rotating with an empty skill slot.");

            actor = MakeProfessionActor();
            Load(controller, actor, 100);
            controller.StartBattle();
            Submit(controller, actor, BattleActionKind.Flip, controller.Enemies[0]);
            Require(actor.IsBack && actor.Attack == 6 && controller.Enemies[0].CurrentHealth == 93,
                "The real mirror profession's flip must damage before flipping with an empty skill slot.");
            Require(controller.BeginEncounter(new[] { Enemy(200) }), "Could not begin profession return encounter.");
            controller.StartBattle();
            Submit(controller, actor, BattleActionKind.Flip, controller.Enemies[0]);
            Require(!actor.IsBack && controller.Enemies[0].CurrentHealth == 192,
                "Returning to front without a skill must trigger both sword 5 and guard 3 profession effects.");

            SkillDefinition flipSkill = MakeSkill(temporary, BattleActionKind.Flip, EffectKind.Damage,
                EffectTarget.EnemySingle, 1f);
            actor = MakeProfessionActor();
            Require(actor.TryEquipSkill(flipSkill, out _), "Could not equip profession/skill flip fixture.");
            Load(controller, actor, 200);
            controller.StartBattle();
            Submit(controller, actor, BattleActionKind.Flip, controller.Enemies[0]);
            Require(actor.IsBack && controller.Enemies[0].CurrentHealth == 185,
                "Front-to-back must combine mirror profession 7 and one current-front skill hit 8.");
            Require(controller.BeginEncounter(new[] { Enemy(200) }), "Could not begin combined return encounter.");
            BattleActionPlan returnPlan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Flip);
            Require(returnPlan.Steps.Count == 3 && returnPlan.Steps[0].Value == 5 &&
                returnPlan.Steps[1].Value == 3 && returnPlan.Steps[2].IsSkill && returnPlan.Steps[2].Value == 6 &&
                actor.IsBack, "Return planning must contain two front profession effects and one pre-flip skill effect.");
            controller.StartBattle();
            Submit(controller, actor, BattleActionKind.Flip, controller.Enemies[0]);
            Require(!actor.IsBack && controller.Enemies[0].CurrentHealth == 186,
                "Returning front must combine sword 5, guard 3 and exactly one back-stat skill hit 6.");
            checks.Add("Empty slots retain actual Unity profession standby/rotation/flip; flip return executes two front terms and one equipped-skill hit");
        }

        private static void CheckSharedSingleTarget(BattleController controller, List<UnityEngine.Object> temporary,
            List<string> checks)
        {
            SkillDefinition skill = MakeSkill(temporary, BattleActionKind.Rotate, EffectKind.Damage,
                EffectTarget.EnemySingle, 1f);
            BattleUnitState actor = MakeProfessionActor();
            Require(actor.TryEquipSkill(skill, out _), "Could not equip combined rotation fixture.");
            Load(controller, actor, 100);
            controller.StartBattle();
            BattleActionPlan plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            Require(plan.Steps.Count == 2 && plan.TargetRules.Count == 1,
                "Consecutive profession and single-target skill effects must request one target.");
            controller.SelectAlly(actor);
            Require(controller.BeginAction(BattleActionKind.Rotate), "Combined rotation did not start.");
            controller.SelectTarget(controller.Enemies[0]);
            Require(actor.IsRotated && controller.ActionPoints == 3 && controller.Enemies[0].CurrentHealth == 86,
                "One target submission must resolve guard6 plus skill8, spend AP1 and rotate once.");
            controller.SelectTarget(controller.Enemies[0]);
            Require(controller.Enemies[0].CurrentHealth == 86 && controller.ActionPoints == 3,
                "A later click must not submit the completed rotation again.");

            skill.effects[0].targetCount = 2;
            plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate, (rule, kind) => 1);
            Require(plan.TargetRules.Count == 2 && plan.Steps[0].TargetIndex != plan.Steps[1].TargetIndex,
                "Explicit double-target skills must keep their own group even when only one target is available.");
            skill.effects[0].targetCount = 1;
            skill.effects = new[]
            {
                new SkillEffectDefinition { kind = EffectKind.Heal, target = EffectTarget.AllySingle, scaling = 1f },
                new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemySingle, scaling = 0.8f }
            };
            skill.triggers[0].effectIndices = new[] { 0, 1 };
            plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            Require(plan.TargetRules.Count == 3 && plan.TargetRules[0] == EffectTarget.EnemySingle &&
                plan.TargetRules[1] == EffectTarget.AllySingle && plan.TargetRules[2] == EffectTarget.EnemySingle,
                "Changing between enemy and ally selections must retain distinct ordered target segments.");
            checks.Add("Profession plus single-target skill rotation shares one click and resolves once; explicit double-target and mixed-team segments retain their own selection groups");
        }

        private static void CheckEffectBeforeFormChange(BattleController controller, List<UnityEngine.Object> temporary,
            List<string> checks)
        {
            SkillDefinition heal = MakeSkill(temporary, BattleActionKind.Rotate, EffectKind.Heal, EffectTarget.Self, 1f);
            BattleUnitState actor = MakeActor();
            actor.FrontBottom.healthMultiplier = 1.2f;
            actor.RestorePersistentState(95, 0, false, false, heal);
            Load(controller, actor, 100);
            controller.StartBattle();
            controller.SelectAlly(actor);
            Require(controller.BeginAction(BattleActionKind.Rotate) && actor.IsRotated &&
                actor.MaxHealth == 120 && actor.CurrentHealth == 100,
                "Healing must use the old 100-HP cap before rotation increases it to 120.");

            SkillDefinition shield = MakeSkill(temporary, BattleActionKind.Rotate, EffectKind.GainArmor, EffectTarget.Self, 1f);
            actor = MakeActor();
            actor.FrontBottom.armorMultiplier = 1.5f;
            actor.RestorePersistentState(50, 95, false, false, shield);
            Load(controller, actor, 100);
            controller.StartBattle();
            controller.SelectAlly(actor);
            Require(controller.BeginAction(BattleActionKind.Rotate) && actor.IsRotated &&
                actor.MaxArmor == 150 && actor.CurrentArmor == 100,
                "Armor gain must use the old 100-armor cap before rotation increases it to 150.");
            checks.Add("Every effect resolves before changing form: healing and armor use the old capacity before rotation raises maxima");
        }

        private static SkillDefinition MakeSkill(List<UnityEngine.Object> temporary, BattleActionKind action,
            EffectKind kind, EffectTarget target, float scaling)
        {
            SkillDefinition skill = ScriptableObject.CreateInstance<SkillDefinition>();
            temporary.Add(skill);
            skill.displayName = "Verification Skill";
            skill.triggers = new[] { new SkillTriggerDefinition { action = action } };
            skill.effects = new[] { new SkillEffectDefinition { kind = kind, target = target, scaling = scaling } };
            return skill;
        }

        private static BattleUnitState MakeActor(int attackRange = 4)
        {
            var source = new AllyDefinition { baseHealth = 100, baseArmor = 100, attackRange = attackRange };
            source.frontTop = Form(10, 8, 6, "melee");
            source.frontBottom = Form(20, 14, 12, "support");
            source.back = Form(30, 16, 18, "shield");
            return new BattleUnitState(source, false);
        }

        private static BattleUnitState MakeProfessionActor()
        {
            var source = new AllyDefinition { baseHealth = 100, baseArmor = 100, attackRange = 4 };
            source.frontTop.professionId = "melee";
            source.frontBottom.professionId = "shield";
            source.back.professionId = "ranged";
            return new BattleUnitState(source, false);
        }

        private static FormDefinition Form(int attack, int defense, int support, string profession)
        {
            return new FormDefinition { initialAttack = attack, initialDefense = defense,
                initialSupport = support, professionId = profession,
                standby = Array.Empty<EffectDefinition>(), rotation = Array.Empty<EffectDefinition>(),
                flip = Array.Empty<EffectDefinition>() };
        }

        private static EnemyDefinition Enemy(int health) => new EnemyDefinition
            { maxHealth = health, maxArmor = 0, intentDamage = new[] { 0 }, attackRange = 4 };

        private static void Load(BattleController controller, BattleUnitState actor, params int[] health)
        {
            var enemies = new EnemyDefinition[health.Length];
            for (int i = 0; i < health.Length; i++) enemies[i] = Enemy(health[i]);
            // These skill checks exercise repeated rotations/flips in one turn; use four allies
            // to give their isolation fixture four AP under the party-size rule.
            Require(controller.RestoreParty(new[] { actor, MakeActor(), MakeActor(), MakeActor() },
                new InventoryGridState(5, 3, "Verification Backpack"), enemies),
                "Could not restore fixture party.");
        }

        private static void Submit(BattleController controller, BattleUnitState actor, BattleActionKind action, BattleUnitState target)
        {
            controller.SelectAlly(actor);
            Require(controller.BeginAction(action), "Could not begin fixture action.");
            controller.SelectTarget(target);
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
#endif
