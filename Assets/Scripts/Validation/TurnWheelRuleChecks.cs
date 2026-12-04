#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using CardCards.Battle;
using CardCards.Run;
using UnityEngine;

namespace CardCards.Validation
{
    // Isolated, opt-in fixtures. No RunController or save service is created here.
    public static class TurnWheelRuleChecks
    {
        private const string Node = "turn-rule-check-node";

        public static IEnumerator Run(RunChapterDefinition chapter, BattleVerificationReport report)
        {
            var host = new GameObject("TurnWheelRuleChecks_Isolated");
            BattleController battle = host.AddComponent<BattleController>();
            Set(battle, "enemyActionDelay", 0f);
            try
            {
                CheckContent(chapter, report.checks);
                CheckEquipmentRules(battle, report.checks);
                CheckAuthoredRewardPool(chapter, report);
                CheckLifecycle(battle, report.checks);
                yield return CheckTurnRefresh(battle, report.checks);
                yield return CheckEnemyPreviewsAndRange(battle, report.checks);
                CheckHalfCut(battle, report.checks);
                CheckFormation(battle, report.checks);
                yield return CheckDarkWhisper(battle, report.checks);
                CheckIntentOverrides(report.checks);
                yield return CheckReverseController(battle, report.checks);
                yield return CheckBossTransitions(battle, report.checks);
                yield return CheckMirror(battle, chapter.FindSkill("blessing_mirror_reflection"), report.checks);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void CheckContent(RunChapterDefinition chapter, List<string> checks)
        {
            Require(chapter.chapterId == "forest_turn_v1" && chapter.skills.Length == 19,
                "Turn chapter must be independent and reference nineteen blessings.");
            SkillDefinition mirror = chapter.FindSkill("blessing_mirror_reflection");
            Require(mirror != null && mirror.TryValidate(out _) && (int)mirror.rarity == 4 &&
                mirror.triggers.Length == 1 && mirror.triggers[0].action == BattleActionKind.Flip &&
                mirror.effects.Length == 1 && mirror.effects[0].kind == EffectKind.GainArmor &&
                mirror.effects[0].target == EffectTarget.Self && mirror.effects[0].scaling == 1.5f &&
                mirror.effects[0].amount == 0 && mirror.effects[0].grantMirrorReflection &&
                mirror.effects[0].reflectionLimit == 12, "Authored mirror blessing differs from the approved rules.");
            SkillDefinition invalid = UnityEngine.Object.Instantiate(mirror);
            try
            {
                invalid.triggers[0].action = BattleActionKind.Rotate;
                Require(!invalid.TryValidate(out _), "Mirror reflection cannot bind rotation.");
                invalid.triggers[0].action = BattleActionKind.Flip;
                invalid.effects[0].target = EffectTarget.AllySingle;
                Require(!invalid.TryValidate(out _), "Mirror reflection cannot bind another ally.");
                invalid.effects[0].target = EffectTarget.Self;
                invalid.effects[0].kind = EffectKind.Heal;
                Require(!invalid.TryValidate(out _), "Mirror reflection cannot bind healing.");
                invalid.effects[0].kind = EffectKind.GainArmor;
                invalid.effects[0].reflectionLimit = 0;
                Require(!invalid.TryValidate(out _), "Mirror reflection requires a positive limit.");
                invalid.effects[0].reflectionLimit = 12;
                invalid.effects[0].grantMirrorReflection = false;
                Require(!invalid.TryValidate(out _), "An inactive mirror flag cannot retain a limit.");
            }
            finally { UnityEngine.Object.DestroyImmediate(invalid); }
            checks.Add("Turn content: forest_turn_v1, nineteen valid blessings, highest-tier Flip/Self 150% shield + mirror cap 12; illegal mirror authoring rejected");
        }

        private static void CheckEquipmentRules(BattleController battle, List<string> checks)
        {
            var low = ScriptableObject.CreateInstance<EquipmentDefinition>();
            var high = ScriptableObject.CreateInstance<EquipmentDefinition>();
            var filler = ScriptableObject.CreateInstance<EquipmentDefinition>();
            low.displayName = "Equipment check low chest"; low.kind = EquipmentSlotKind.Worn; low.health = 20;
            high.displayName = "Equipment check high chest"; high.kind = EquipmentSlotKind.Worn; high.health = 40;
            high.rarity = EquipmentRarity.Rare;
            filler.displayName = "Equipment check filler"; filler.kind = EquipmentSlotKind.Accessory;
            try
            {
                // The same player rule applies in preparation, paid reorganization and rewards.
                for (int phase = 0; phase < 3; phase++)
                {
                    BattleUnitState actor = Actor("Equipment owner");
                    BattleUnitState recipient = Actor("Equipment recipient");
                    Restore(battle, new[] { actor, recipient }, new[] { Enemy(500) }, false);
                    if (phase == 1)
                    {
                        battle.StartBattle(); battle.SelectAlly(actor);
                        Require(battle.BeginAction(BattleActionKind.Reorganize), "Could not enter equipment reorganization fixture.");
                    }
                    else if (phase == 2)
                    {
                        battle.RestoreSettlementPhase(BattlePhase.Victory);
                        battle.SetExternalEquipmentPermission(true);
                    }
                    InventoryGridState bag = battle.Backpack;
                    InventoryGridState slot = actor.EquipmentGrids[1];
                    InventoryGridState otherSlot = recipient.EquipmentGrids[1];
                    var lowItem = new EquipmentInstance(low);
                    var highItem = new EquipmentInstance(high);
                    string lowId = lowItem.Id, highId = highItem.Id;
                    Require(bag.TryAdd(lowItem, 0, 0, false, out _) && bag.TryAdd(highItem, 1, 0, false, out _),
                        "Could not populate equipment swap fixture.");
                    actor.GainArmor(3);
                    Require(battle.TryAutoMoveEquipment(lowItem, bag, actor, out _) &&
                        actor.CurrentHealth == 120 && actor.MaxHealth == 120 && actor.CurrentArmor == 3,
                        "A full-health character must remain full after a health-cap increase, without changing shield.");

                    while (bag.Placements.Count < 15)
                    {
                        var item = new EquipmentInstance(filler);
                        Require(bag.TryFindSpace(item, false, out int x, out int y) && bag.TryAdd(item, x, y, false, out _),
                            "Could not fill backpack swap fixture.");
                    }
                    Require(InventoryGridState.CanTransfer(bag, slot, highItem, 0, 0, false, out _) &&
                        bag.Placements.Count == 15 && lowItem.Grid == slot && highItem.Grid == bag,
                        "Valid swap preview must not change either item or backpack occupancy.");
                    Require(battle.TryMoveEquipment(highItem, bag, slot, 0, 0, false, out _) &&
                        actor.MaxHealth == 140 && actor.CurrentHealth == 140 && actor.CurrentArmor == 3 &&
                        highItem.Grid == slot && lowItem.Grid == bag && lowItem.X == 1 && lowItem.Y == 0 &&
                        lowItem.Id == lowId && highItem.Id == highId && bag.Placements.Count == 15 && slot.Placements.Count == 1,
                        "Dragging into an occupied matching slot must swap into the vacated backpack cell, preserve IDs, and keep full health.");
                    actor.RestorePersistentState(73, 3, false, false, null);
                    Require(battle.TryAutoMoveEquipment(lowItem, bag, actor, out _) &&
                        actor.CurrentHealth == 73 && actor.MaxHealth == 120 && highItem.Grid == bag && highItem.X == 1,
                        "Automatic replacement must return the previous item and preserve missing health on a lower cap.");
                    Require(battle.TryAutoMoveEquipment(highItem, bag, actor, out _) &&
                        actor.CurrentHealth == 73 && actor.MaxHealth == 140 && actor.CurrentArmor == 3,
                        "Replacing health equipment on an injured character must only increase its maximum.");
                    Require(!battle.TryMoveEquipment(highItem, slot, actor.EquipmentGrids[0], 0, 0, false, out _) &&
                        !battle.TryMoveEquipment(lowItem, bag, slot, 1, 0, false, out _) &&
                        !battle.TryMoveEquipment(highItem, slot, bag, 0, 0, false, out _) &&
                        highItem.Grid == slot && lowItem.Grid == bag && lowItem.X == 1 &&
                        bag.Placements.Count == 15 && slot.Placements.Count == 1 && actor.CurrentHealth == 73 && actor.MaxHealth == 140,
                        "Wrong type, invalid swap coordinates and occupied backpack targets must leave both items and health unchanged.");
                    Require(battle.TryMoveEquipment(highItem, slot, slot, 0, 0, false, out _) && actor.CurrentHealth == 73,
                        "Dropping an item back on its own slot must not fill missing health.");

                    Require(battle.TryAutoMoveEquipment(lowItem, bag, recipient, out _) && recipient.CurrentHealth == 120,
                        "Full recipient fixture did not keep full health on equip.");
                    Require(battle.TryMoveEquipment(highItem, slot, otherSlot, 0, 0, false, out _) &&
                        highItem.Grid == otherSlot && lowItem.Grid == slot && bag.Placements.Count == 14 &&
                        actor.CurrentHealth == 73 && actor.MaxHealth == 120 &&
                        recipient.CurrentHealth == 140 && recipient.MaxHealth == 140,
                        "Cross-character matching-slot swaps must return the old item to the source slot and recalculate each owner's prior full-health state.");
                    recipient.RestorePersistentState(130, 0, false, false, null);
                    Require(battle.TryMoveEquipment(highItem, otherSlot, slot, 0, 0, false, out _) &&
                        actor.CurrentHealth == 73 && actor.MaxHealth == 140 &&
                        recipient.CurrentHealth == 120 && recipient.MaxHealth == 120,
                        "A lower equipment cap must clamp injured current health without adding health to the other owner.");
                    recipient.RestorePersistentState(29, 0, false, false, null);
                    recipient.RecalculateStats(); recipient.Rotate(); recipient.Flip();
                    Require(recipient.CurrentHealth == 29 && recipient.MaxHealth == 120,
                        "Save restoration, ordinary recalculation and pose changes must never invoke equipment full-health preservation.");
                }
                checks.Add("Equipment production API in preparation/reorganization/rewards: full health follows new cap; injured health preserved or clamped; shields/restore/pose unaffected; full-backpack and cross-owner same-kind swaps retain IDs and return old item to source; rejected moves and preview are atomic");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(low); UnityEngine.Object.DestroyImmediate(high);
                UnityEngine.Object.DestroyImmediate(filler);
            }
        }

        private static void CheckAuthoredRewardPool(RunChapterDefinition chapter, BattleVerificationReport report)
        {
            const string mirrorId = "blessing_mirror_reflection";
            const int seedCount = 4096;
            var pool = new List<RunSkillRewardEntry>();
            foreach (SkillDefinition blessing in chapter.skills)
                pool.Add(new RunSkillRewardEntry(blessing.contentId, -1)
                {
                    rarity = (int)blessing.rarity,
                    // A fully equipped party is a legal production state, with no empty-slot bias.
                    fillsEmptySlot = false
                });
            int firstMirrorSeed = -1, mirrorOffers = 0, generated = 0;
            for (int seed = 0; seed < seedCount; seed++)
                for (int stage = 0; stage < 3; stage++)
                {
                    RunRewardState reward = RunRewardService.Generate(new RunRandom(seed), null, pool,
                        count: 3, stage: stage, minimumRarity: 0);
                    generated++;
                    Require(reward.skillOptions.Count == 3 && new HashSet<string>(reward.skillOptions).Count == 3,
                        "Authored reward pool must produce three distinct blessings: seed=" + seed + " stage=" + stage);
                    bool hasMirror = reward.skillOptions.Contains(mirrorId);
                    if (stage < 2)
                        Require(!hasMirror, "Highest-tier mirror appeared before the third stage: seed=" + seed);
                    else if (hasMirror)
                    {
                        mirrorOffers++;
                        if (firstMirrorSeed < 0) firstMirrorSeed = seed;
                    }
                }
            Require(firstMirrorSeed >= 0, "The authored third-stage reward pool never offered mirror reflection.");
            report.checks.Add($"Authored nineteen-blessing reward pool: {seedCount} seeds across all three stages ({generated} generated three-choice rewards), distinct candidates throughout, no mirror in stages one/two, mirror offered {mirrorOffers} times in stage three; first seed {firstMirrorSeed}");
            report.textSnapshot.Add($"TURN MIRROR REWARD POOL seeds={seedCount} generated={generated} stage3MirrorOffers={mirrorOffers} firstMirrorSeed={firstMirrorSeed} fillsEmptySlot=false");
        }

        private static void CheckLifecycle(BattleController battle, List<string> checks)
        {
            BattleUnitState actor = Actor();
            Restore(battle, new[] { actor }, new[] { Enemy(51, 10) }, false);
            Require(!battle.CanSpinWheel(out _) && !battle.BeginWheelSpin(), "Preparation accepted a wheel spin.");
            battle.StartBattle();
            Require(battle.SelectedAlly == null && battle.CanSpinWheel(out _), "Wheel must not need a selected actor.");
            battle.SetSuspended(true);
            Require(!battle.BeginWheelSpin(), "Suspension accepted a wheel spin.");
            battle.SetSuspended(false);
            actor.FrontTop.standby = new[] { new EffectDefinition() };
            battle.SelectAlly(actor);
            Require(battle.BeginAction(BattleActionKind.Standby) && battle.Phase == BattlePhase.SelectingTarget,
                "Target-selection gate fixture did not enter selection.");
            Require(!battle.BeginWheelSpin(), "Target selection accepted a wheel spin.");
            battle.CancelSelection();
            Require(battle.BeginAction(BattleActionKind.Reorganize), "Could not enter reorganization.");
            Require(!battle.BeginWheelSpin(), "Reorganization accepted a wheel spin.");
            battle.ExitReorganization();
            actor.FrontTop.standby = Array.Empty<EffectDefinition>();
            actor.ConsumeHealingCharge();
            Begin(battle, BattleWheelResult.FormationTurn);
            Require(battle.ActionPoints == 0 && battle.Phase == BattlePhase.Resolving && battle.WheelUsed,
                "Spin must atomically charge the last AP, consume the turn use and lock actions.");
            Require(!battle.BeginWheelSpin() && !battle.BeginAction(BattleActionKind.Standby),
                "A second click or actor action escaped the animation lock.");
            battle.EndPlayerTurn();
            Require(battle.Phase == BattlePhase.Resolving, "End turn escaped the wheel lock.");
            Tick(battle, .4f);
            float progress = battle.WheelProgress;
            BattleWheelResult result = battle.WheelResult;
            battle.SetSuspended(true);
            Tick(battle, 2f);
            Require(battle.IsWheelSpinning && battle.WheelProgress == progress && battle.WheelResult == result,
                "Pause advanced or rerolled the wheel.");
            battle.enabled = false;
            battle.SetSuspended(false);
            Tick(battle, 2f);
            Require(battle.IsWheelSpinning && battle.WheelProgress == progress,
                "A disabled controller advanced the wheel.");
            battle.enabled = true;
            Complete(battle);
            Require(battle.Phase == BattlePhase.PlayerTurn && battle.ActionPoints == 0 &&
                actor.HealingChargesRemaining == 1 && battle.WheelMessage.Contains("只有一名"),
                "Single-person formation must still spend its use and preserve resources.");
            battle.SelectAlly(actor);
            Require(battle.BeginAction(BattleActionKind.Standby) && actor.HasUsedStandby,
                "Spending the last AP on the wheel must preserve legal free standby.");
            Require(!battle.BeginWheelSpin(), "A settled wheel accepted a second use.");

            Restore(battle, new[] { Actor() }, new[] { Enemy(51, 10) });
            Begin(battle, BattleWheelResult.HalfCut);
            battle.CancelPendingWheel();
            Tick(battle, 2f);
            Require(battle.Enemies[0].CurrentHealth == 51 && battle.Enemies[0].CurrentArmor == 10,
                "An exited wheel delivered its old result.");
            Require(battle.BeginEncounter(new[] { Enemy(90) }), "Could not replace the cancelled encounter.");
            Require(!battle.WheelUsed && !battle.IsWheelSpinning && !battle.DarkWhisperActive,
                "A fresh encounter did not reset transient wheel state.");
            battle.StartBattle();
            Tick(battle, 2f);
            Require(battle.Enemies[0].CurrentHealth == 90 && battle.ActionPoints == 2,
                "A cancelled result contaminated the next encounter.");

            int seed = SeedFor(BattleWheelResult.HalfCut);
            battle.ConfigureWheelContext(seed, Node);
            Require(battle.BeginWheelSpin(), "Determinism fixture could not start.");
            BattleWheelResult first = battle.WheelResult;
            battle.ConfigureWheelContext(seed + 1, "another-node");
            Require(battle.WheelResult == first, "Reconfiguration rerolled a committed result.");
            battle.CancelPendingWheel();
            Restore(battle, new[] { Actor() }, new[] { Enemy(90) });
            battle.ConfigureWheelContext(seed, Node);
            battle.SelectAlly(battle.Allies[0]);
            Require(battle.BeginAction(BattleActionKind.Reorganize), "Could not spend AP before deterministic spin.");
            battle.ExitReorganization();
            Require(battle.BeginWheelSpin() && battle.WheelResult == first,
                "A prior legal operation changed the seeded wheel result.");
            Complete(battle);
            battle.RestoreSettlementPhase(BattlePhase.Victory);
            Require(!battle.BeginWheelSpin(), "Victory accepted a wheel spin.");
            battle.RestoreSettlementPhase(BattlePhase.Defeat);
            Require(!battle.BeginWheelSpin(), "Defeat accepted a wheel spin.");
            checks.Add("Wheel lifecycle: preparation/selection/reorganization/pause/result gates, actor-independent use, 1 AP once per player turn, zero-AP free standby, pause/disable resume, cancellation and seeded operation-independent replay");
        }

        private static IEnumerator CheckTurnRefresh(BattleController battle, List<string> checks)
        {
            const int turns = 4;
            int seed = SeedFor(BattleWheelResult.FormationTurn);
            var expected = new BattleWheelResult[turns];
            // Replay a full sequence, then skip the opening spin: later turns must keep the
            // same outcomes and must never read the separate adventure reward random stream.
            for (int pass = 0; pass < 3; pass++)
            {
                BattleUnitState actor = Actor(health: 1000);
                Restore(battle, new[] { actor }, new[] { Enemy(1000) });
                battle.ConfigureWheelContext(seed, Node);
                actor.ConsumeHealingCharge();
                for (int turn = 1; turn <= turns; turn++)
                {
                    Require(battle.TurnNumber == turn && !battle.WheelUsed && !battle.IsWheelSpinning &&
                        battle.WheelProgress == 0f && string.IsNullOrEmpty(battle.WheelMessage) &&
                        battle.ActionPoints == battle.MaxActionPoints && battle.CanSpinWheel(out _),
                        "A new player turn did not restore exactly one wheel use: pass=" + pass + " turn=" + turn);
                    Require(actor.HealingChargesRemaining == 1, "Refreshing the wheel restored a battle healing charge.");
                    if (!(pass == 2 && turn == 1))
                    {
                        // Once a spin commits, changing context on a later unspent turn is forbidden.
                        if (turn > 1 && !(pass == 2 && turn == 2))
                            battle.ConfigureWheelContext(seed + 1, "changed-node");
                        int before = battle.ActionPoints;
                        Require(battle.BeginWheelSpin() && battle.ActionPoints == before - 1,
                            "A refreshed wheel did not spend exactly one AP.");
                        uint random = BattleWheelRules.CreateRandomState(seed, Node, turn);
                        Require(battle.WheelResult == BattleWheelRules.NextResult(ref random),
                            "A player turn reused the opening result instead of its own random stream.");
                        if (pass == 0) expected[turn - 1] = battle.WheelResult;
                        else Require(battle.WheelResult == expected[turn - 1],
                            "Seed/node/turn replay changed after another turn or a skipped opening spin.");
                        Complete(battle);
                        Require(!battle.CanSpinWheel(out _) && !battle.BeginWheelSpin() && battle.ActionPoints == before - 1,
                            "A settled wheel accepted a second use in the same player turn.");
                    }
                    if (turn == turns) break;
                    battle.EndPlayerTurn();
                    Require(!battle.CanSpinWheel(out _), "Enemy turn accepted a refreshed wheel.");
                    yield return UntilPlayer(battle);
                    Require(battle.Phase == BattlePhase.PlayerTurn && !battle.DarkWhisperActive,
                        "Turn refresh retained a pending enemy-turn wheel effect.");
                }
            }
            checks.Add("Per-turn wheel: four consecutive player turns each restore one 1-AP team use; second use refused, healing charges preserved, dark whisper expires, seed/node/turn replay stable across reload and skipped opening spin, committed context locked across turns");
        }

        private static IEnumerator CheckEnemyPreviewsAndRange(BattleController battle, List<string> checks)
        {
            RunMap map = RunMapGenerator.Generate(141, 3, 24, 8);
            var observed = new HashSet<EnemyArchetype>();
            foreach (RunMapNode node in map.nodes)
                foreach (EnemyDefinition source in RunEncounterGenerator.CreateEncounter(node, null).enemies)
                {
                    int expected = source.archetype == EnemyArchetype.Support ||
                        source.archetype == EnemyArchetype.BossCommander || source.archetype == EnemyArchetype.BossFinal ? 4 :
                        source.archetype == EnemyArchetype.BossRhythm ? 3 : 2;
                    Require(source.attackRange == expected, "Generated enemy range differs from its role: " + source.archetype);
                    observed.Add(source.archetype);
                }
            Require(observed.Count == 7, "Range fixture did not cover all seven generated enemy roles.");

            EnemyDefinition striker = Pattern(EnemyArchetype.Striker);
            striker.heavyDamage = 8;
            BattleUnitState actor = Actor();
            Restore(battle, new[] { actor }, new[] { striker });
            BattleUnitState enemy = battle.Enemies[0];
            Require(battle.DescribeEnemyIntent(enemy).Contains("普攻前排 4") &&
                enemy.PatternDescription.Contains("普攻 4 → 重击 8 → 恢复"),
                "Striker must explain its base 4/8/recover cycle.");
            int before = actor.CurrentHealth;
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            Require(actor.CurrentHealth == before - 4 && battle.EffectiveEnemyDamage(enemy) == 8 &&
                battle.DescribeEnemyIntent(enemy).Contains("重击前排 8"),
                "Ordinary attack damage or following heavy-attack preview disagreed with the cycle.");
            actor = Actor();
            Restore(battle, new[] { actor }, new[] { striker });
            enemy = battle.Enemies[0];
            enemy.AdvanceIntent();
            enemy.Empower(2);
            Begin(battle, BattleWheelResult.DarkWhisper); Complete(battle);
            Require(battle.EffectiveEnemyDamage(enemy) == 20 &&
                battle.DescribeEnemyIntent(enemy).Contains("重击前排 20") &&
                battle.DescribeEnemyIntent(enemy).Contains("鼓舞 +2") &&
                battle.DescribeEnemyIntent(enemy).Contains("暗语 ×2"),
                "Heavy/empower/dark-whisper preview must explain the effective (8+2)*2 damage.");
            before = actor.CurrentHealth;
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            Require(actor.CurrentHealth == before - 20 && enemy.NextIntentKind == EnemyIntentKind.Recover &&
                battle.EffectiveEnemyDamage(enemy) == 0 && !battle.DarkWhisperActive,
                "Combined preview disagreed with actual damage or the following nonattacking recovery.");

            EnemyDefinition first = Pattern(EnemyArchetype.Striker), second = Pattern(EnemyArchetype.Striker),
                rear = Pattern(EnemyArchetype.Striker);
            first.attackRange = second.attackRange = rear.attackRange = 2;
            actor = Actor();
            Restore(battle, new[] { actor }, new[] { first, second, rear });
            Require(battle.CanReach(battle.Enemies[0], actor) && battle.CanReach(battle.Enemies[1], actor) &&
                !battle.CanReach(battle.Enemies[2], actor) && battle.GetDistance(battle.Enemies[2], actor) == 3,
                "Role range must use compact one-based formation distance.");
            before = actor.CurrentHealth;
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            bool skipped = false;
            foreach (string log in battle.RecentLogs) if (log.Contains("射程内没有目标")) skipped = true;
            Require(actor.CurrentHealth == before - 8 && skipped,
                "An unreachable rear melee enemy attacked the front instead of skipping.");
            battle.Enemies[0].ApplyDamage(500);
            Require(battle.GetDistance(battle.Enemies[2], actor) == 2 && battle.CanReach(battle.Enemies[2], actor),
                "Removing the front enemy did not bring the compacted rear enemy into range.");
            checks.Add("Enemy previews/range: all seven generated roles use melee 2/support 4/boss 3-4; striker 4/8/recover is visible and actual; empowered dark-whisper heavy previews and deals 20; rear melee skips beyond range then becomes reachable after front death");
        }

        private static void CheckHalfCut(BattleController battle, List<string> checks)
        {
            Restore(battle, new[] { Actor(range: 1) }, new[]
            {
                Pattern(EnemyArchetype.Charger, 51, 10), Pattern(EnemyArchetype.BossFinal, 100),
                Enemy(1), Enemy(50)
            });
            BattleUnitState charging = battle.Enemies[0];
            Charged(charging);
            charging.ApplyVulnerability();
            battle.Enemies[3].ApplyDamage(40);
            Begin(battle, BattleWheelResult.HalfCut);
            Require(charging.CurrentHealth == 51 && charging.CurrentArmor == 10,
                "Half-cut applied before the wheel settled.");
            Complete(battle);
            Require(charging.CurrentHealth == 36 && charging.CurrentArmor == 0 && charging.ChargeDamage == 15 &&
                charging.HasVulnerability && charging.NextIntentKind == EnemyIntentKind.Recover,
                "51 HP + 10 shield must take 25 damage, count 15 health damage and interrupt without consuming vulnerability.");
            Require(battle.Enemies[1].CurrentHealth == 50 && battle.Enemies[1].NextIntentKind == EnemyIntentKind.Attack &&
                battle.Enemies[1].NextIntentDescription.Contains("当前意图结算后"),
                "Half-cut must affect a final boss and only mark its phase transition pending.");
            Require(battle.Enemies[2].CurrentHealth == 1 && !battle.Enemies[3].IsAlive,
                "Half-cut must floor odd health and reach every enemy regardless of actor range.");
            Tick(battle, 2f);
            Require(charging.CurrentHealth == 36, "A second animation completion applied half-cut twice.");

            Restore(battle, new[] { Actor() }, new[] { Enemy(10), Enemy(10) });
            foreach (BattleUnitState enemy in battle.Enemies) enemy.ApplyDamage(5);
            int endings = 0;
            Action<BattlePhase> ended = phase => endings++;
            battle.BattleEnded += ended;
            try
            {
                Begin(battle, BattleWheelResult.HalfCut);
                Complete(battle);
                Tick(battle, 2f);
                Require(battle.Phase == BattlePhase.Victory && endings == 1 &&
                    !battle.Enemies[0].IsAlive && !battle.Enemies[1].IsAlive,
                    "Half-cut must finish its full snapshot and issue exactly one victory.");
            }
            finally { battle.BattleEnded -= ended; }
            checks.Add("Half-cut: 51+10 shield -> 36 HP, health-only charge interruption, no vulnerability/range bonus, floor(1/2), final-boss pending phase, complete all-enemy snapshot and single victory");
        }

        private static void CheckFormation(BattleController battle, List<string> checks)
        {
            for (int count = 1; count <= 4; count++)
            {
                var party = new BattleUnitState[count];
                for (int i = 0; i < count; i++) party[i] = Actor("Rank " + i);
                Restore(battle, party, new[] { Enemy(500) });
                BattleUnitState selected = party[0];
                battle.SelectAlly(selected);
                selected.Rotate();
                selected.ConsumeHealingCharge();
                Begin(battle, BattleWheelResult.FormationTurn);
                Complete(battle);
                for (int i = 0; i < count; i++)
                    Require(ReferenceEquals(battle.Allies[i], party[count - i - 1]), "Living formation was not reversed.");
                Require(ReferenceEquals(battle.SelectedAlly, selected) && selected.HasUsedRotation &&
                    selected.HealingChargesRemaining == 1 && battle.GetDistance(party[count - 1], battle.Enemies[0]) == 1,
                    "Formation changed selected identity/resources or failed to refresh distance.");
            }
            var a = Actor("A"); var dead = Actor("Down"); var b = Actor("B"); var c = Actor("C");
            Restore(battle, new[] { a, dead, b, c }, new[] { Enemy(500) });
            dead.ApplyDamage(dead.MaxHealth);
            Begin(battle, BattleWheelResult.FormationTurn);
            Complete(battle);
            Require(ReferenceEquals(battle.Allies[0], c) && ReferenceEquals(battle.Allies[1], dead) &&
                ReferenceEquals(battle.Allies[2], b) && ReferenceEquals(battle.Allies[3], a) && battle.GetLivingOrder(dead) == 0,
                "Formation must retain the downed identity in place while reversing living slots.");
            checks.Add("Formation: 1/2/3/4 living members, dead-slot preservation, selected identity, pose/action/healing resources and refreshed front-rank distance");
        }

        private static IEnumerator CheckDarkWhisper(BattleController battle, List<string> checks)
        {
            BattleUnitState actor = Actor();
            Restore(battle, new[] { actor }, new[] { Enemy(500, damage: 4), Pattern(EnemyArchetype.Charger) });
            Charged(battle.Enemies[1]);
            actor.GainArmor(10);
            Begin(battle, BattleWheelResult.DarkWhisper); Complete(battle);
            Require(battle.DarkWhisperActive && battle.EffectiveEnemyDamage(battle.Enemies[0]) == 8 &&
                battle.EffectiveEnemyDamage(battle.Enemies[1]) == 24 &&
                battle.DescribeEnemyIntent(battle.Enemies[0]).Contains("8") &&
                battle.DescribeEnemyIntent(battle.Enemies[1]).Contains("24"),
                "Dark whisper previews must match doubled ordinary and heavy attack damage.");
            battle.EndPlayerTurn();
            Require(!battle.CanSpinWheel(out _), "Enemy phase accepted a wheel spin.");
            yield return UntilPlayer(battle);
            Require(actor.CurrentHealth == 78 && !battle.DarkWhisperActive && battle.EffectiveEnemyDamage(battle.Enemies[0]) == 4,
                "Dark whisper must double before shields and expire after the whole enemy turn.");

            actor = Actor();
            Restore(battle, new[] { actor }, new[] { Pattern(EnemyArchetype.Charger) });
            battle.Enemies[0].AdvanceIntent(); // Announced charge, no attack this turn.
            Begin(battle, BattleWheelResult.DarkWhisper); Complete(battle);
            Require(battle.EffectiveEnemyDamage(battle.Enemies[0]) == 0 && battle.Enemies[0].NextIntentAmount == 12,
                "Dark whisper changed charge magnitude or invented charge damage.");
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            Require(actor.CurrentHealth == 100 && !battle.DarkWhisperActive &&
                battle.EffectiveEnemyDamage(battle.Enemies[0]) == 12,
                "A pure-charge turn must consume dark whisper without doubling next turn's heavy hit.");

            Restore(battle, new[] { Actor() }, new[] { Pattern(EnemyArchetype.Guardian), Pattern(EnemyArchetype.Support) });
            battle.Enemies[1].AdvanceIntent(); // Empower.
            Begin(battle, BattleWheelResult.DarkWhisper); Complete(battle);
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            Require(battle.Enemies[1].CurrentArmor == 8 && battle.Enemies[0].NextIntentAmount == 6 && !battle.DarkWhisperActive,
                "Dark whisper must not double protective shields or empowerment bonuses.");
            checks.Add("Dark whisper: attack 4->8 / heavy 12->24 previews and actual damage, shield order, entire-side expiry, pure-charge expiry, unchanged shield/empower magnitudes");
        }

        private static void CheckIntentOverrides(List<string> checks)
        {
            var observed = new HashSet<EnemyIntentKind>();
            foreach (EnemyArchetype archetype in Enum.GetValues(typeof(EnemyArchetype)))
                for (int index = 0; index < 5; index++)
                {
                    var enemy = new BattleUnitState(Pattern(archetype));
                    for (int step = 0; step < index; step++)
                    {
                        if (enemy.NextIntentKind == EnemyIntentKind.Charge) enemy.BeginCharge();
                        enemy.CommitEnemyIntent(); enemy.AdvanceIntent();
                    }
                    EnemyIntentKind before = enemy.NextIntentKind;
                    observed.Add(before);
                    int hp = enemy.CurrentHealth, armor = enemy.CurrentArmor;
                    int cursor = Get<int>(enemy, "intentIndex");
                    uint random = (uint)(173 + index);
                    Require(enemy.OverrideIntent(ref random) && enemy.NextIntentKind != before &&
                        enemy.CurrentHealth == hp && enemy.CurrentArmor == armor && Get<int>(enemy, "intentIndex") == cursor,
                        "Intent override must visibly change type without executing or advancing it: " + archetype + "/" + before);
                    Require(!enemy.IsCharging && enemy.ChargeDamage == 0,
                        "A replacement inherited an old charge window or its progress.");
                    if (enemy.NextIntentKind == EnemyIntentKind.Attack)
                        Require(enemy.NextIntentAmount == 4, "A replacement attack inherited an unearned heavy attack.");
                    if (archetype == EnemyArchetype.Legacy)
                        Require(enemy.NextIntentKind == EnemyIntentKind.Defend, "Single-type legacy intent needs a defensive fallback.");
                }
            var defender = new BattleUnitState(Enemy(100)); uint fallbackRandom = 9;
            defender.OverrideIntent(ref fallbackRandom); observed.Add(defender.NextIntentKind);
            Require(observed.Count == 6, "Intent fixtures did not cover all six existing intent types.");

            var interrupted = new BattleUnitState(Pattern(EnemyArchetype.Charger));
            Charged(interrupted); interrupted.ApplyDamage(interrupted.BreakThreshold);
            Require(interrupted.NextIntentKind == EnemyIntentKind.Recover && interrupted.HasVulnerability,
                "Interrupted recovery fixture failed.");
            uint state = 735;
            Require(interrupted.OverrideIntent(ref state) && interrupted.NextIntentKind != EnemyIntentKind.Attack &&
                interrupted.NextIntentKind != EnemyIntentKind.Recover && interrupted.HasVulnerability,
                "Intent reversal restored an interrupted attack or erased its earned vulnerability.");

            var empowered = new BattleUnitState(Pattern(EnemyArchetype.Support));
            empowered.Empower(3); empowered.AdvanceIntent();
            int duration = Get<int>(empowered, "empowermentTurns");
            empowered.OverrideIntent(ref state);
            Require(Get<int>(empowered, "empowermentTurns") == duration,
                "Replacing an intent consumed an empowerment action lifetime.");
            checks.Add("Intent replacement: all six types and eight archetypes, legacy defensive fallback, no immediate action/cursor advance/heavy inheritance, preserved interrupted recovery/vulnerability and empowerment duration");
        }

        private static IEnumerator CheckReverseController(BattleController battle, List<string> checks)
        {
            Restore(battle, new[] { Actor() }, new[] { Pattern(EnemyArchetype.Charger),
                Pattern(EnemyArchetype.Guardian), Pattern(EnemyArchetype.Support), Enemy(500) });
            var before = new EnemyIntentKind[4];
            for (int i = 0; i < before.Length; i++) before[i] = battle.Enemies[i].NextIntentKind;
            Begin(battle, BattleWheelResult.ReverseIntent);
            for (int i = 0; i < before.Length; i++)
                Require(battle.Enemies[i].NextIntentKind == before[i], "Reversal executed before the wheel settled.");
            Complete(battle);
            for (int i = 0; i < before.Length; i++)
                Require(battle.Enemies[i].NextIntentKind != before[i] && battle.Enemies[i].CurrentHealth == 500 &&
                    battle.Enemies[i].CurrentArmor == 0 && Get<int>(battle.Enemies[i], "intentIndex") == 0,
                    "Reversal failed to replace every living enemy exactly once without an early action.");
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            foreach (BattleUnitState enemy in battle.Enemies)
                Require(Get<int>(enemy, "intentIndex") == (enemy.UsesPattern ? 1 : 0),
                    "A reversed action did not advance its underlying template exactly once.");
            checks.Add("Reversal controller: four living targets, delayed settlement, actual replacement execution once, original template advances once");
        }

        private static IEnumerator CheckBossTransitions(BattleController battle, List<string> checks)
        {
            BattleUnitState actor = Actor();
            Restore(battle, new[] { actor }, new[] { Pattern(EnemyArchetype.BossFinal, 100) });
            Begin(battle, BattleWheelResult.HalfCut); Complete(battle);
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            BattleUnitState boss = battle.Enemies[0];
            Require(actor.CurrentHealth == 96 && boss.NextIntentKind == EnemyIntentKind.Charge &&
                boss.NextIntentDescription.Contains("阶段二"),
                "Half-health boss must perform the old announced attack once, then enter phase two without an inserted hit.");

            actor = Actor();
            Restore(battle, new[] { actor }, new[] { Pattern(EnemyArchetype.BossFinal, 100) });
            boss = battle.Enemies[0]; boss.ApplyDamage(50);
            Begin(battle, BattleWheelResult.ReverseIntent); Complete(battle);
            EnemyIntentKind replaced = boss.NextIntentKind;
            Require(boss.CurrentHealth == 50 && boss.NextIntentDescription.Contains("当前意图结算后"),
                "Reversal discarded the pending boss phase boundary.");
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            Require(actor.CurrentHealth == 100 && boss.NextIntentDescription.Contains("阶段二") &&
                boss.NextIntentKind == (replaced == EnemyIntentKind.Charge ? EnemyIntentKind.Attack : EnemyIntentKind.Charge) &&
                boss.IsCharging == (replaced == EnemyIntentKind.Charge),
                "Boss phase transition must follow the action actually performed, without a ghost charge or inserted attack.");
            checks.Add("Final boss: half-health pending phase preserves the current announcement; reversed action owns the phase handoff and carries only an actually performed charge");
        }

        private static IEnumerator CheckMirror(BattleController battle, SkillDefinition mirror, List<string> checks)
        {
            for (int direction = 0; direction < 2; direction++)
            {
                BattleUnitState actor = Actor();
                if (direction == 1) actor.RestorePersistentState(100, 0, true, false, null);
                Require(actor.TryEquipSkill(mirror, out _), "Could not equip authored mirror reflection.");
                Restore(battle, new[] { actor }, new[] { Enemy(500, damage: 10) });
                battle.SelectAlly(actor);
                Require(battle.BeginAction(BattleActionKind.Flip) && actor.HasMirrorReflection &&
                    actor.CurrentArmor == (direction == 0 ? 12 : 6) && actor.HealingChargesRemaining == 2 &&
                    actor.IsBack == (direction == 0),
                    "Mirror blessing must use the completed flip's defense in both directions and never spend healing charges.");
                int expected = direction == 0 ? 10 : 6;
                battle.EndPlayerTurn(); yield return UntilPlayer(battle);
                Require(battle.Enemies[0].CurrentHealth == 500 - expected && !actor.HasMirrorReflection,
                    "Mirror reflection did not return exactly the absorbed amount once.");
            }

            BattleUnitState unit = Actor();
            unit.GrantMirrorReflection(12); unit.GrantMirrorReflection(12);
            Require(unit.ConsumeMirrorReflection(0) == 0 && unit.HasMirrorReflection &&
                unit.ConsumeMirrorReflection(18) == 12 && unit.ConsumeMirrorReflection(10) == 0,
                "Zero absorption must not consume reflection; repeated grants must not stack and cap must be 12.");
            Require(unit.TryEquipSkill(mirror, out _) && !unit.HasMirrorReflection,
                "Equipping a blessing must not grant an untriggered mirror charge.");
            unit.GrantMirrorReflection(12); unit.RecalculateStats();
            Require(unit.HasMirrorReflection, "A stat refresh unexpectedly consumed mirror reflection.");
            unit.ResetTurn(); Require(!unit.HasMirrorReflection, "Unused reflection must expire at the player's next turn.");

            unit = Actor();
            Restore(battle, new[] { unit }, new[] { Enemy(500, damage: 20), Enemy(500, damage: 7) });
            unit.GainArmor(18); unit.GrantMirrorReflection(12);
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            Require(unit.CurrentHealth == 91 && battle.Enemies[0].CurrentHealth == 488 &&
                battle.Enemies[1].CurrentHealth == 500 && unit.HealingChargesRemaining == 2,
                "18 shield absorption must reflect 12 once; a later hit must not reflect or spend healing charges.");

            unit = Actor();
            Restore(battle, new[] { unit }, new[] { Pattern(EnemyArchetype.Guardian, 500), Enemy(500, damage: 10) });
            unit.GainArmor(20); unit.GrantMirrorReflection(12);
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            Require(battle.Enemies[1].CurrentHealth == 498 && battle.Enemies[1].CurrentArmor == 0,
                "Reflected damage must pass through the attacker's actual protective shield.");

            unit = Actor();
            Restore(battle, new[] { unit }, new[] { Enemy(500, damage: 5) });
            unit.GainArmor(20); unit.GrantMirrorReflection(12);
            Begin(battle, BattleWheelResult.DarkWhisper); Complete(battle);
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            Require(unit.CurrentHealth == 100 && battle.Enemies[0].CurrentHealth == 490,
                "Dark whisper must double the attack before absorption, without multiplying reflection again.");

            unit = Actor();
            Restore(battle, new[] { unit }, new[] { Pattern(EnemyArchetype.Charger, 100) });
            BattleUnitState heavy = battle.Enemies[0]; Charged(heavy);
            unit.GainArmor(20); unit.GrantMirrorReflection(12);
            battle.EndPlayerTurn(); yield return UntilPlayer(battle);
            Require(heavy.CurrentHealth == 88 && !heavy.HasVulnerability && heavy.ChargeDamage == 0,
                "Reflection after a committed heavy hit must not retroactively interrupt it or award vulnerability.");

            unit = Actor(health: 3);
            Restore(battle, new[] { unit }, new[] { Enemy(5, damage: 10) });
            unit.GainArmor(5); unit.GrantMirrorReflection(12);
            int endings = 0;
            Action<BattlePhase> ended = phase => endings++;
            battle.BattleEnded += ended;
            try
            {
                battle.EndPlayerTurn(); yield return UntilPlayer(battle);
                Require(!unit.IsAlive && !battle.Enemies[0].IsAlive && battle.Phase == BattlePhase.Victory && endings == 1,
                    "A lethal shielded hit must still reflect and resolve simultaneous elimination as one victory.");
            }
            finally { battle.BattleEnded -= ended; }
            checks.Add("Mirror: authored Flip in both directions uses destination defense; absorption 10->10 / 18->12, one use/no grant stacking, normal enemy shields, dark-whisper order, no retroactive heavy interrupt, lethal simultaneous victory, no healing-charge cost and next-turn expiry");
        }

        private static void Restore(BattleController battle, IReadOnlyList<BattleUnitState> party,
            EnemyDefinition[] enemies, bool start = true)
        {
            battle.enabled = true;
            battle.SetSuspended(false);
            Require(battle.RestoreParty(party, new InventoryGridState(5, 3, "Turn Isolated Checks"), enemies),
                "Could not restore isolated Turn fixture.");
            if (start) battle.StartBattle();
        }

        private static void Begin(BattleController battle, BattleWheelResult result)
        {
            battle.ConfigureWheelContext(SeedFor(result), Node);
            Require(battle.BeginWheelSpin() && battle.WheelResult == result, "Could not start wheel result " + result);
        }

        private static int SeedFor(BattleWheelResult result)
        {
            for (int seed = 0; seed < 10000; seed++)
            {
                uint state = BattleWheelRules.CreateRandomState(seed, Node);
                if (BattleWheelRules.NextResult(ref state) == result) return seed;
            }
            throw new InvalidOperationException("Wheel result is unreachable: " + result);
        }

        private static void Complete(BattleController battle)
        { Tick(battle, 2f); Require(!battle.IsWheelSpinning, "Wheel failed to settle."); }

        // Only presentation time is skipped. All AP, effects, damage and completion use production paths.
        private static void Tick(BattleController battle, float delta) => typeof(BattleController)
            .GetMethod("TickWheel", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(battle, new object[] { delta });

        private static IEnumerator UntilPlayer(BattleController battle)
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            while (battle.Phase == BattlePhase.EnemyTurn)
            {
                Require(Time.realtimeSinceStartup < deadline, "Isolated enemy turn did not finish.");
                yield return null;
            }
            Require(battle.Phase == BattlePhase.PlayerTurn || battle.Phase == BattlePhase.Victory || battle.Phase == BattlePhase.Defeat,
                "Enemy turn ended in an invalid phase.");
        }

        private static void Charged(BattleUnitState enemy)
        {
            Require(enemy.NextIntentKind == EnemyIntentKind.Attack, "Charge fixture must start at its ordinary attack.");
            enemy.AdvanceIntent();
            Require(enemy.NextIntentKind == EnemyIntentKind.Charge, "Charge fixture has no charge step.");
            enemy.BeginCharge(); enemy.AdvanceIntent();
            Require(enemy.IsCharging && enemy.NextIntentKind == EnemyIntentKind.Attack && enemy.NextIntentAmount == 12,
                "Charge fixture failed to announce its heavy attack.");
        }

        private static BattleUnitState Actor(string name = "Turn fixture ally", int health = 100, int range = 7)
        {
            var source = new AllyDefinition { name = name, baseHealth = health, baseArmor = 0, attackRange = range,
                frontTop = Form(4), frontBottom = Form(6), back = Form(8) };
            return new BattleUnitState(source);
        }

        private static FormDefinition Form(int defense) => new FormDefinition
        {
            initialAttack = 8, initialDefense = defense, initialSupport = 4,
            standby = Array.Empty<EffectDefinition>(), rotation = Array.Empty<EffectDefinition>(), flip = Array.Empty<EffectDefinition>()
        };

        private static EnemyDefinition Enemy(int health, int armor = 0, int damage = 4) => new EnemyDefinition
        { name = "Turn fixture enemy", maxHealth = health, maxArmor = armor, attackRange = 7, intentDamage = new[] { damage } };

        private static EnemyDefinition Pattern(EnemyArchetype archetype, int health = 500, int armor = 0)
        {
            EnemyDefinition enemy = Enemy(health, armor);
            enemy.archetype = archetype; enemy.attackDamage = 4; enemy.heavyDamage = 12;
            enemy.shieldValue = 8; enemy.supportBonus = 2; enemy.breakThreshold = 8;
            enemy.phasedBoss = archetype == EnemyArchetype.BossFinal;
            return enemy;
        }

        private static T Get<T>(object target, string field) => (T)target.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        private static void Set(object target, string field, object value) => target.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
