#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using CardCards.Battle;
using CardCards.Run;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace CardCards.Validation
{
    /// <summary>Opt-in run verification. Every destructive fixture operation uses a named isolated save directory.</summary>
    public sealed class RunVerification : MonoBehaviour
    {
        private BattleVerificationReport report;
        private string reportPath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartIfRequested()
        {
            if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "--run-smoke") < 0) return;
            Application.runInBackground = true;
            // Refuse before the scene's RunController.Start can open an ordinary player save.
            try { RequireIsolatedSaveDirectory(); }
            catch
            {
                foreach (RunController owner in FindObjectsOfType<RunController>()) owner.enabled = false;
            }
            new GameObject("Development Run Verification").AddComponent<RunVerification>();
        }

        private IEnumerator Start()
        {
            reportPath = Path.GetFullPath(Argument("--run-smoke-report", "Logs/RunVerification-Player.json"));
            report = new BattleVerificationReport { source = "Windows Development Player run suite" };
            Application.logMessageReceived += ReceiveLog;
            var stack = new Stack<IEnumerator>();
            stack.Push(Suite(report, reportPath));
            while (stack.Count > 0)
            {
                object current = null;
                Exception failure = null;
                try
                {
                    IEnumerator iterator = stack.Peek();
                    if (!iterator.MoveNext()) stack.Pop();
                    else current = iterator.Current;
                }
                catch (Exception exception) { failure = exception; }
                if (failure != null) { report.failure = failure.ToString(); break; }
                if (current is IEnumerator nested) stack.Push(nested);
                else if (stack.Count > 0) yield return current;
            }
            while (stack.Count > 0)
            {
                try { (stack.Pop() as IDisposable)?.Dispose(); }
                catch (Exception exception) { report.runtimeErrors.Add("Run fixture cleanup: " + exception); }
            }
            report.success = string.IsNullOrEmpty(report.failure) && report.runtimeErrors.Count == 0;
            WriteReport(report, reportPath);
            Application.logMessageReceived -= ReceiveLog;
            Application.Quit(report.success ? 0 : 1);
        }

        private void ReceiveLog(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                report.runtimeErrors.Add(message + "\n" + trace);
        }

        public static IEnumerator Suite(BattleVerificationReport report, string reportPath)
        {
            string isolatedDirectory = RequireIsolatedSaveDirectory();
            report.unityVersion = Application.unityVersion;
            report.graphicsDevice = SystemInfo.graphicsDeviceType.ToString();
            report.screenWidth = Screen.width;
            report.screenHeight = Screen.height;
            report.warnings.Add("Combat fixtures reduce enemy health and force selected casualties; this verifies flow and persistence, not encounter balance or 30–40 minute pacing.");
            RunServiceChecks.RunAll();
            report.checks.Add("RunServiceChecks: seeded maps, eight-fight routes, weighted distinct rewards, checksum/backup saves and battle checkpoints");
            SkillRuleChecks.Run(report.checks);

            float timeout = Time.realtimeSinceStartup + 30f;
            RunController run;
            while ((run = FindObjectOfType<RunController>()) == null || !run.IsInitialized)
            {
                Require(Time.realtimeSinceStartup < timeout, "SampleScene RunController initialization timed out.");
                yield return null;
            }
            Require(Path.GetDirectoryName(Path.GetFullPath(run.SavePath)) == isolatedDirectory,
                "Scene RunController is not using the explicitly isolated save directory.");
            BattleController battle = run.Battle;
            Require(run.Chapter != null && run.View != null && run.BattleView != null && battle != null,
                "Run root references are incomplete.");
            // Player Start can run before EventSystem's first Update selects its input module.
            // Wait for the real module; never install or activate a replacement for the fixture.
            float inputDeadline = Time.realtimeSinceStartup + 5f;
            while (EventSystem.current == null || EventSystem.current.currentInputModule == null)
            {
                Require(Time.realtimeSinceStartup < inputDeadline, "Scene UI input module activation timed out.");
                yield return null;
            }
            Require(EventSystem.current != null && EventSystem.current.currentInputModule is InputSystemUIInputModule,
                "Scene must use its existing New Input System UI module.");
            Canvas canvas = run.BattleView.GetComponent<Canvas>();
            Require(canvas != null && run.BattleView.GetComponent<CanvasScaler>().referenceResolution == new Vector2(1280, 720),
                "Battle Canvas and 1280x720 reference resolution are missing.");
            Transform backgroundObject = canvas.transform.Find("Background");
            Image background = backgroundObject == null ? null : backgroundObject.GetComponent<Image>();
            Require(background != null && background.sprite != null && background.sprite.texture.width == 1280 &&
                background.sprite.texture.height == 720 && background.sprite.texture.name == "ForestBackground" &&
                !background.raycastTarget && background.preserveAspect && backgroundObject.GetSiblingIndex() == 0,
                "Supplied forest background, image import or non-blocking bottom layer is incorrect.");
            Require(background.rectTransform.anchorMin == Vector2.zero && background.rectTransform.anchorMax == Vector2.one,
                "Background is not anchored to the full Canvas.");
            foreach (string field in new[] { "mapPanel", "rewardPanel", "endingPanel", "detailsPanel" })
            {
                GameObject panel = ReadField<GameObject>(run.View, field);
                Require(panel != null && panel.transform.IsChildOf(canvas.transform), "Unbound run panel: " + field);
            }
            report.checks.Add("Real SampleScene run root, New Input UI module, map/reward/result/detail panel bindings and full-screen non-blocking forest background");

            float previousDelay = ReadField<float>(battle, "enemyActionDelay");
            SetField(battle, "enemyActionDelay", 0.01f);
            try
            {
                yield return VerifyBattleActionUi(run, report);
                // UI regression fixtures are independent; the main persistence suite starts from a fresh party.
                run.StartNewRun(141);
                int seed = FindUsableFirstRewardSeed(run);
                run.StartNewRun(seed);
                Require(run.Progress.stage == RunStage.Map && run.View.MapVisible && !run.View.RewardsVisible,
                    "New run did not show the route map.");
                foreach (BattleUnitState ally in battle.Allies)
                    Require(ally.EquippedSkill == null, "New run must begin with empty skill slots.");
                Require(battle.Allies.Count >= 2, "Persistence fixture requires at least two authored allies.");
                string mapJson = JsonUtility.ToJson(run.Progress.map);
                yield return Capture(report, reportPath, "Run-01-map");
                yield return CaptureBackground(canvas, background, report, reportPath);

                yield return EnterNextViaButton(run, report);
                Require(run.Progress.stage == RunStage.Preparation && battle.Phase == BattlePhase.Preparation &&
                    !run.View.MapVisible && battle.CanModifyEquipment, "EnterNode did not enter preparation.");
                Button viewMap = ReadField<Button>(run.View, "viewMapButton");
                yield return DispatchButton(viewMap, report, "Preparation: view map");
                Require(run.View.MapVisible && run.Progress.stage == RunStage.Preparation,
                    "Preparation map button did not show the route preview.");
                VerifyButtonRaycast(viewMap, report, "Preparation: view-map remains above the map panel");
                yield return DispatchButton(ReadField<Button>(run.View, "mapBack"), report, "Preparation: return from map");
                Require(!run.View.MapVisible && battle.Phase == BattlePhase.Preparation,
                    "Map return button did not restore the current preparation.");
                report.checks.Add("UI raycast + button dispatch: reachable map node enters preparation; view-map stays above its panel; map return preserves preparation (no physical mouse injection)");
                BattleInfoPanelView information = run.BattleView.InfoPanel;
                BattleUnitState previouslyInspected = information.InspectedAlly;
                EquipmentInstance tooltipSword = null;
                foreach (EquipmentInstance item in battle.Allies[2].GetEquippedItems())
                    if (item.Definition.contentId == "equipment_ironsword") { tooltipSword = item; break; }
                Require(tooltipSword != null, "Equipment tooltip capture requires the third ally's authored IronSword.");
                try
                {
                    information.InspectUnit(battle.Allies[2]);
                    information.InspectItem(tooltipSword);
                    yield return Capture(report, reportPath, "ActionFix-equipment-tooltip");
                }
                finally
                {
                    information.CloseTooltip();
                    if (previouslyInspected != null) information.InspectUnit(previouslyInspected);
                }
                // A casualty and damaged survivor are deliberate fixture state, captured by the real battle-start event.
                BattleUnitState survivor = battle.Allies[0];
                BattleUnitState casualty = battle.Allies[battle.Allies.Count - 1];
                survivor.ApplyDamage(Mathf.Min(5, Mathf.Max(0, survivor.CurrentHealth + survivor.CurrentArmor - 1)));
                casualty.ApplyDamage(casualty.CurrentHealth + casualty.CurrentArmor);
                string checkpoint = JsonUtility.ToJson(run.CaptureParty());
                yield return DispatchButton(ReadField<Button>(run.BattleView, "endTurnButton"), report, "Preparation: start battle");
                Require(run.Progress.stage == RunStage.Battle && battle.Phase == BattlePhase.PlayerTurn &&
                    JsonUtility.ToJson(run.Progress.battleCheckpoint) == checkpoint,
                    "StartBattle did not synchronously capture preparation before combat.");
                yield return null;
                yield return Capture(report, reportPath, "Run-02-battle");
                survivor.ApplyDamage(1);
                Require(run.Resume() && run.Progress.stage == RunStage.Preparation && battle.Phase == BattlePhase.Preparation &&
                    JsonUtility.ToJson(run.CaptureParty()) == checkpoint && JsonUtility.ToJson(run.Progress.map) == mapJson,
                    "Resuming an interrupted battle did not restore its exact preparation checkpoint and seeded map.");
                Require(!battle.Allies[battle.Allies.Count - 1].IsAlive, "Checkpoint load resurrected the casualty.");
                report.checks.Add("New run empty slots; node→preparation→battle; synchronous checkpoint; interrupted battle resumes exact preparation without resurrection or map reroll");

                battle.StartBattle();
                WinBattle(battle);
                Require(run.Progress.stage == RunStage.Rewards && run.View.RewardsVisible &&
                    run.Progress.rewards.equipmentOptions.Count == 3 && run.Progress.rewards.skillOptions.Count == 3,
                    "Actual battle victory did not produce separate equipment/skill three-choice groups.");
                run.ContinueAfterRewards();
                Require(run.Progress.stage == RunStage.Rewards, "Incomplete rewards allowed leaving the screen.");
                string rewardJson = JsonUtility.ToJson(run.Progress.rewards);
                Require(run.Resume() && run.Progress.stage == RunStage.Rewards && battle.Phase == BattlePhase.Victory &&
                    JsonUtility.ToJson(run.Progress.rewards) == rewardJson,
                    "Reward resume rerolled options or restored an actionable preparation phase.");
                battle.StartBattle();
                Require(run.Progress.stage == RunStage.Rewards && battle.Phase == BattlePhase.Victory,
                    "Restored rewards incorrectly permit starting another battle.");
                yield return DispatchButton(viewMap, report, "Rewards: arrange backpack");
                Require(!run.View.RewardsVisible && battle.CanModifyEquipment && run.Progress.stage == RunStage.Rewards,
                    "Reward arrange button did not expose the editable backpack.");
                battle.StartBattle();
                Require(run.Progress.stage == RunStage.Rewards && battle.Phase == BattlePhase.Victory &&
                    !ReadField<Button>(run.BattleView, "endTurnButton").IsInteractable(),
                    "Hiding rewards incorrectly enabled a new battle.");
                yield return DispatchButton(viewMap, report, "Rewards: return from backpack");
                Require(run.View.RewardsVisible, "Reward arrange toggle could not return to the reward panel.");
                report.checks.Add("UI raycast + button dispatch: reward arrange/return remains reachable above panels; exposing backpack keeps combat settled and StartBattle rejected");
                yield return Capture(report, reportPath, "Run-03-rewards");

                int equipmentIndex = FindEquipmentThatFits(run);
                Require(equipmentIndex >= 0, "No authored equipment reward fits in the starting backpack.");
                yield return DispatchButton(ReadField<Button[]>(run.View, "equipmentChoices")[equipmentIndex], report, "Rewards: claim equipment");
                Require(run.Progress.rewards.equipmentResolved, "Equipment reward button did not consume its group.");
                int claimedItemCount = battle.Backpack.Placements.Count;
                Require(!run.ClaimEquipment(equipmentIndex) && !run.Progress.rewards.skillResolved &&
                    battle.Backpack.Placements.Count == claimedItemCount, "Equipment could be claimed twice or resolved the skill group.");
                Require(run.Resume() && run.Progress.rewards.equipmentResolved && !run.ClaimEquipment(equipmentIndex) &&
                    battle.Backpack.Placements.Count == claimedItemCount,
                    "Partially claimed reward resume duplicated equipment or lost the consumed flag.");
                string claimedSkill = null;
                yield return ClaimUsableSkillViaButtons(run, report, id => claimedSkill = id);
                Require(!string.IsNullOrEmpty(claimedSkill), "Known usable seeded skill reward could not be equipped.");
                string claimedParty = JsonUtility.ToJson(run.CaptureParty());
                Require(!run.ClaimSkill(claimedSkill, 0) && JsonUtility.ToJson(run.CaptureParty()) == claimedParty,
                    "Skill reward could be claimed twice.");
                run.SkipEquipment(); run.SkipSkill();
                Require(JsonUtility.ToJson(run.CaptureParty()) == claimedParty, "Repeated skips changed already resolved rewards.");
                report.checks.Add("Real victory gives independent three-choice groups; incomplete rewards block continuation; resume preserves candidates and partial claims; equipment/skill claims cannot repeat");

                // Explicitly exercise both saved orientation flags while keeping all original equipment and skill identities.
                survivor = battle.Allies[0];
                survivor.RestorePersistentState(survivor.CurrentHealth, survivor.CurrentArmor, true, true, survivor.EquippedSkill);
                string crossing = JsonUtility.ToJson(run.CaptureParty());
                yield return DispatchButton(ReadField<Button>(run.View, "continueButton"), report, "Rewards: continue after both claims");
                Require(run.Progress.stage == RunStage.Map, "Completed rewards did not return to map.");
                EnterNext(run);
                Require(JsonUtility.ToJson(run.CaptureParty()) == crossing && !battle.Allies[battle.Allies.Count - 1].IsAlive,
                    "Next encounter changed HP, shield, orientation, order, equipment, skill, backpack or dead-unit state.");
                battle.StartBattle();
                WinBattle(battle);
                string beforeSkip = JsonUtility.ToJson(run.CaptureParty());
                yield return DispatchButton(ReadField<Button>(run.View, "skipEquipment"), report, "Rewards: skip equipment");
                Require(run.Progress.rewards.equipmentResolved && !run.Progress.rewards.skillResolved &&
                    !run.ClaimEquipment(0), "Equipment skip did not independently consume its own group.");
                yield return DispatchButton(ReadField<Button>(run.View, "skipSkill"), report, "Rewards: skip skill");
                Require(run.Progress.rewards.IsComplete && JsonUtility.ToJson(run.CaptureParty()) == beforeSkip &&
                    !run.ClaimSkill(run.Progress.rewards.skillOptions[0], 0), "Skill skip changed equipped skill or allowed a later claim.");
                yield return DispatchButton(ReadField<Button>(run.View, "continueButton"), report, "Rewards: continue after both skips");
                report.checks.Add("UI raycast + button dispatch: equipment claim, skill selection then eligible recipient, independent equipment/skill skips and continue after both groups (no physical mouse injection)");
                report.checks.Add("Encounter boundaries preserve resources, both form flags, formation, equipment IDs, skill and backpack; casualties stay dead; independent skips preserve the current skill");

                while (run.Progress.completedNodeIds.Count < 8)
                {
                    EnterNext(run);
                    bool expectedBoss = run.Progress.completedNodeIds.Count == 7;
                    Require(run.CurrentNode.isBoss == expectedBoss, "Boss did not appear as the eighth fight.");
                    battle.StartBattle();
                    WinBattle(battle);
                    Require(run.Progress.stage == RunStage.Rewards, "A later victory did not enter rewards.");
                    run.SkipEquipment(); run.SkipSkill(); run.ContinueAfterRewards();
                    yield return null;
                }
                Require(run.Progress.stage == RunStage.Won && run.Progress.completedNodeIds.Count == 8,
                    "Seven normal encounters plus Boss did not complete the run.");
                Require(run.Resume() && run.Progress.stage == RunStage.Won && battle.Phase == BattlePhase.Victory,
                    "Completed run did not restore its result phase.");
                battle.StartBattle();
                Require(run.Progress.stage == RunStage.Won && battle.Phase == BattlePhase.Victory,
                    "Completed run could restart the final encounter without a new run.");
                yield return Capture(report, reportPath, "Run-04-won");
                report.checks.Add("Real controller progression completes exactly seven normal fights and one Boss; saved victory remains settled and cannot start combat");

                run.StartNewRun(109);
                EnterNext(run);
                for (int i = 1; i < battle.Allies.Count; i++)
                    battle.Allies[i].ApplyDamage(battle.Allies[i].CurrentHealth + battle.Allies[i].CurrentArmor);
                survivor = battle.Allies[0];
                survivor.ApplyDamage(survivor.CurrentHealth + survivor.CurrentArmor - 1);
                battle.StartBattle();
                battle.EndPlayerTurn();
                timeout = Time.realtimeSinceStartup + 12f;
                while (run.Progress.stage == RunStage.Battle)
                {
                    Require(Time.realtimeSinceStartup < timeout, "Enemy-turn defeat fixture timed out.");
                    if (battle.Phase == BattlePhase.PlayerTurn) battle.EndPlayerTurn();
                    yield return null;
                }
                Require(run.Progress.stage == RunStage.Lost && battle.Phase == BattlePhase.Defeat &&
                    !File.Exists(run.SavePath), "Actual enemy turn did not produce defeat and clear this isolated run save.");
                yield return Capture(report, reportPath, "Run-05-lost");
                report.checks.Add("Actual enemy AI defeats the final 1-HP survivor, enters failure and clears only the isolated run save");
                run.StartNewRun(109);
                Require(run.Progress.stage == RunStage.Map && run.Progress.completedNodeIds.Count == 0,
                    "Failure could not restart as a fresh map.");
                foreach (BattleUnitState ally in battle.Allies)
                    Require(ally.IsAlive && ally.EquippedSkill == null, "New run did not reset casualties and skill slots.");
                report.checks.Add("Restart after defeat creates a fresh living party with empty skill slots");
            }
            finally { SetField(battle, "enemyActionDelay", previousDelay); }
        }

        private static IEnumerator VerifyBattleActionUi(RunController run, BattleVerificationReport report)
        {
            BattleController battle = run.Battle;
            Button rotate = ReadField<Button>(run.BattleView, "rotateButton");
            report.warnings.Add("Battle action UI fixtures use independent fresh runs, equip authored shield_2/shield_1 and a distinct recipient skill during preparation, and remove recipient shields with armor-only damage. No asset is changed; the main suite then starts another fresh run. Card/button listeners are dispatched after real raycasts, without OS or virtual mouse injection.");

            run.StartNewRun(271);
            yield return EnterNextViaButton(run, report);
            Require(battle.Allies.Count >= 3, "Battle action UI fixture requires the authored third ally.");
            BattleUnitState actor = battle.Allies[2];
            Require(actor.EquippedSkill == null && !actor.IsBack && !actor.IsRotated,
                "Default rotation regression must use the unchanged third ally with an empty skill slot.");
            yield return DispatchButton(ReadField<Button>(run.BattleView, "endTurnButton"), report, "Rotation regression: start default battle");
            yield return DispatchCharacter(run, actor, report, "Rotation regression: select default third ally");
            BattleUnitState firstEnemy = battle.Enemies[0];
            int beforeResource = firstEnemy.CurrentHealth + firstEnemy.CurrentArmor;
            int beforeAp = battle.ActionPoints;
            BattleActionPlan plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            var targets = new List<BattleUnitState>();
            yield return DispatchButton(rotate, report, "Rotation regression: default first rotation");
            Require(battle.Phase == BattlePhase.SelectingTarget && !actor.IsRotated && battle.ActionPoints == beforeAp,
                "Beginning a targeted rotation changed form/AP before all targets were selected.");
            yield return CompleteUiTargets(run, report, plan, targets, null, null);
            int expectedDamage = PlannedValueFor(plan, targets, actor, firstEnemy, EffectKind.Damage);
            Require(targets.Count == plan.TargetRules.Count && expectedDamage > 0 &&
                beforeResource - firstEnemy.CurrentHealth - firstEnemy.CurrentArmor == Mathf.Min(beforeResource, expectedDamage) &&
                battle.ActionPoints == beforeAp - 1 && actor.IsRotated && !actor.IsBack,
                "Default third ally rotation did not settle its planned damage, spend exactly 1 AP and change form.");
            report.checks.Add("Real card/button dispatch: default third ally first rotation selects every planned target, damages the first enemy's HP+shield by the snapshot amount, spends 1 AP and changes form (no mouse injection)");

            run.StartNewRun(272);
            yield return EnterNextViaButton(run, report);
            actor = battle.Allies[2];
            BattleUnitState recipient = battle.Allies[0];
            SkillDefinition single = run.Chapter.FindSkill("shield_2");
            SkillDefinition recipientSkill = run.Chapter.FindSkill("melee_1");
            Require(single != null && recipientSkill != null && battle.TryEquipSkill(actor, single, out _) &&
                battle.TryEquipSkill(recipient, recipientSkill, out _), "Single-ally UI fixture skills could not be legally equipped in preparation.");
            recipient.ApplyDamage(recipient.CurrentArmor);
            yield return DispatchButton(ReadField<Button>(run.BattleView, "endTurnButton"), report, "Single-ally regression: start fixture battle");
            yield return DispatchCharacter(run, actor, report, "Single-ally regression: select caster A");
            beforeAp = battle.ActionPoints;
            int beforeArmor = recipient.CurrentArmor;
            plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            Require(CountAllyPrompts(plan) == 1, "Authored shield_2 no longer exercises one ally target.");
            targets.Clear();
            yield return DispatchButton(rotate, report, "Single-ally regression: begin A rotation");
            yield return CompleteUiTargets(run, report, plan, targets, new[] { recipient },
                count => RequireActorPage(run, actor, recipient, "single ally target " + count));
            int armorGain = PlannedValueFor(plan, targets, actor, recipient, EffectKind.GainArmor);
            Require(armorGain > 0 && recipient.CurrentArmor == Mathf.Min(recipient.MaxArmor, beforeArmor + armorGain) &&
                battle.ActionPoints == beforeAp - 1 && actor.IsRotated && !recipient.IsRotated,
                "Single-ally action did not apply the planned shield and change only the caster's form/AP.");
            RequireActorPage(run, actor, recipient, "single-ally action completed");
            // Do not click A again: the following action must still belong to the caster after clicking B as a target.
            plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            targets.Clear();
            yield return DispatchButton(rotate, report, "Single-ally regression: rotate again without reselecting A");
            yield return CompleteUiTargets(run, report, plan, targets, new[] { recipient },
                count => RequireActorPage(run, actor, recipient, "second single ally target " + count));
            Require(!actor.IsRotated && !recipient.IsRotated && battle.ActionPoints == beforeAp - 2,
                "The action after choosing B targeted the wrong character or spent the wrong AP.");
            RequireActorPage(run, actor, recipient, "second rotation completed");
            report.checks.Add("Real card/button dispatch: A with shield_2 selects B, applies snapshot shield, keeps SelectedAlly/left page/skill slot/highlight on A, and the next rotation still changes A without reselecting it");

            run.StartNewRun(273);
            yield return EnterNextViaButton(run, report);
            actor = battle.Allies[2];
            recipient = battle.Allies[0];
            BattleUnitState secondRecipient = battle.Allies[1];
            SkillDefinition dual = run.Chapter.FindSkill("shield_1");
            Require(dual != null && battle.TryEquipSkill(actor, dual, out _) &&
                battle.TryEquipSkill(recipient, recipientSkill, out _), "Double-ally UI fixture skills could not be legally equipped in preparation.");
            recipient.ApplyDamage(recipient.CurrentArmor);
            secondRecipient.ApplyDamage(secondRecipient.CurrentArmor);
            yield return DispatchButton(ReadField<Button>(run.BattleView, "endTurnButton"), report, "Double-ally regression: start fixture battle");
            yield return DispatchCharacter(run, actor, report, "Double-ally regression: select caster A");
            beforeAp = battle.ActionPoints;
            string beforeCancel = JsonUtility.ToJson(run.CaptureParty());
            plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            Require(CountAllyPrompts(plan) == 2, "Authored shield_1 no longer exercises two distinct ally targets.");
            targets.Clear();
            yield return DispatchButton(rotate, report, "Double-ally regression: begin cancellable rotation");
            yield return CompleteUiTargets(run, report, plan, targets, new[] { recipient, secondRecipient },
                count => RequireActorPage(run, actor, recipient, "cancellable intermediate ally target " + count), 1);
            Require(battle.Phase == BattlePhase.SelectingTarget && battle.ActionPoints == beforeAp && !actor.IsRotated &&
                JsonUtility.ToJson(run.CaptureParty()) == beforeCancel,
                "An incomplete double-target action applied effects or consumed form/AP.");
            yield return DispatchButton(ReadField<Button>(run.BattleView, "cancelButton"), report, "Double-ally regression: cancel after first ally target");
            Require(battle.Phase == BattlePhase.PlayerTurn && battle.SelectedAlly == null &&
                ReferenceEquals(run.BattleView.InfoPanel.InspectedAlly, actor) && battle.ActionPoints == beforeAp &&
                JsonUtility.ToJson(run.CaptureParty()) == beforeCancel &&
                !ReadField<Image>(FindCharacter(run, actor), "borderImage").enabled,
                "Cancelling a partial double-target action changed the party, retained an active actor or displayed its recipient as caster.");
            RequireSkillSlot(run, actor, "cancelled double-ally action");

            yield return DispatchCharacter(run, actor, report, "Double-ally regression: reselect A after cancel");
            targets.Clear();
            yield return DispatchButton(rotate, report, "Double-ally regression: begin complete rotation");
            yield return CompleteUiTargets(run, report, plan, targets, new[] { recipient, secondRecipient }, count =>
            {
                RequireActorPage(run, actor, recipient, "double ally target " + count);
                if (count == 1) Require(battle.Phase == BattlePhase.SelectingTarget && !actor.IsRotated && battle.ActionPoints == beforeAp,
                    "The first of two ally targets prematurely committed the action.");
            });
            Require(battle.Phase == BattlePhase.PlayerTurn && actor.IsRotated && battle.ActionPoints == beforeAp - 1 &&
                recipient.CurrentArmor == Mathf.Min(recipient.MaxArmor, PlannedValueFor(plan, targets, actor, recipient, EffectKind.GainArmor)) &&
                secondRecipient.CurrentArmor == Mathf.Min(secondRecipient.MaxArmor, PlannedValueFor(plan, targets, actor, secondRecipient, EffectKind.GainArmor)),
                "Completed double-ally action did not apply the snapshot shields to both recipients exactly once.");
            RequireActorPage(run, actor, recipient, "double-ally action completed");
            report.checks.Add("Real card/button dispatch: double-ally intermediate/final clicks preserve caster information; cancellation spends nothing and clears selection; retry applies both snapshot shields once and keeps the caster selected");

            // Reduced reproduction of the inspected player save: retain the authored third ally's
            // sword/armor and upright front, equip melee_3 legally, and retain three living allies.
            // This fresh first encounter is isolated from the player's actual fourth-battle save.
            report.warnings.Add("Saved-configuration UI regression recreates draft_ally_3 upright with its authored IronSword/LeatherArmor and melee_3, with the first ally defeated and three survivors. It uses a fresh first encounter as a reduced reproduction, not the player's fourth encounter or save files.");
            run.StartNewRun(274);
            yield return EnterNextViaButton(run, report);
            actor = battle.Allies[2];
            SkillDefinition twinStrike = run.Chapter.FindSkill("melee_3");
            Require(actor.SourceDefinition.contentId == "draft_ally_3" && !actor.IsBack && !actor.IsRotated &&
                twinStrike != null && battle.TryEquipSkill(actor, twinStrike, out _),
                "Saved-configuration regression could not equip melee_3 on the upright authored third ally.");
            var equipmentIds = new HashSet<string>();
            foreach (EquipmentInstance item in actor.GetEquippedItems()) equipmentIds.Add(item.Definition.contentId);
            Require(equipmentIds.Contains("equipment_ironsword") && equipmentIds.Contains("equipment_leatherarmor"),
                "Saved-configuration regression no longer has the player's authored sword/armor combination.");
            BattleUnitState fallenFirst = battle.Allies[0];
            fallenFirst.ApplyDamage(fallenFirst.CurrentHealth + fallenFirst.CurrentArmor);
            int livingCount = 0;
            foreach (BattleUnitState ally in battle.Allies) if (ally.IsAlive) livingCount++;
            Require(livingCount == 3 && !fallenFirst.IsAlive, "Saved-configuration regression requires three survivors and the first ally defeated.");
            yield return DispatchButton(ReadField<Button>(run.BattleView, "endTurnButton"), report, "Saved-config regression: start three-survivor battle");
            yield return DispatchCharacter(run, actor, report, "Saved-config regression: select third ally with melee_3");
            plan = BattleActionResolver.BuildPlan(actor, BattleActionKind.Rotate);
            BattleEffectStep twinStep = null;
            var baseTargetIndices = new HashSet<int>();
            foreach (BattleEffectStep step in plan.Steps)
            {
                if (step.IsSkill && step.Kind == EffectKind.Damage && step.Target == EffectTarget.EnemySingle && step.TargetCount == 2)
                    twinStep = step;
                else if (!step.IsSkill && step.Target == EffectTarget.EnemySingle) baseTargetIndices.Add(step.TargetIndex);
            }
            Require(twinStep != null && baseTargetIndices.Count == 1 && baseTargetIndices.Contains(0) &&
                twinStep.TargetIndex == baseTargetIndices.Count,
                "Saved-config rotation must share one profession/equipment target before the skill's distinct enemy pair.");
            var enemyResources = new Dictionary<BattleUnitState, int>();
            foreach (BattleUnitState enemy in battle.Enemies) enemyResources.Add(enemy, enemy.CurrentHealth + enemy.CurrentArmor);
            beforeAp = battle.ActionPoints;
            string beforeTargetParty = JsonUtility.ToJson(run.CaptureParty());
            firstEnemy = battle.Enemies[0];
            targets.Clear();
            yield return DispatchButton(rotate, report, "Saved-config regression: begin melee_3 rotation");
            Require(battle.Phase == BattlePhase.SelectingTarget && battle.CanTarget(firstEnemy),
                "Saved-config rotation did not request its first profession/equipment enemy target.");
            targets.Add(firstEnemy);
            yield return DispatchCharacter(run, firstEnemy, report, "Saved-config regression: choose first enemy for profession/equipment");
            RequirePendingRotationUnchanged(run, actor, beforeAp, beforeTargetParty, enemyResources,
                "first enemy chosen; skill targets still pending");
            Require(targets.Count == twinStep.TargetIndex && battle.CanTarget(firstEnemy),
                "The shared base target incorrectly prohibited reusing that enemy for the separate skill group.");
            targets.Add(firstEnemy);
            yield return DispatchCharacter(run, firstEnemy, report, "Saved-config regression: reuse first enemy for first skill target");
            RequirePendingRotationUnchanged(run, actor, beforeAp, beforeTargetParty, enemyResources,
                "first of two skill enemies chosen");
            Require(!battle.CanTarget(firstEnemy), "The skill's two enemy selections incorrectly permit the same enemy twice.");
            int chosenBeforeDuplicate = ReadField<List<BattleUnitState>>(battle, "chosenTargets").Count;
            yield return DispatchCharacter(run, firstEnemy, report, "Saved-config regression: reject duplicate second skill target");
            Require(ReadField<List<BattleUnitState>>(battle, "chosenTargets").Count == chosenBeforeDuplicate,
                "Clicking a duplicate skill target appended another target through the real card handler.");
            RequirePendingRotationUnchanged(run, actor, beforeAp, beforeTargetParty, enemyResources,
                "duplicate second skill target rejected");
            yield return CompleteUiTargets(run, report, plan, targets, null, null);
            Require(!ReferenceEquals(targets[twinStep.TargetIndex], targets[twinStep.TargetIndex + 1]) &&
                battle.Phase == BattlePhase.PlayerTurn && battle.ActionPoints == beforeAp - 1 && actor.IsRotated && !actor.IsBack &&
                ReferenceEquals(battle.SelectedAlly, actor),
                "Saved-config melee_3 rotation did not complete two distinct skill targets and exactly one caster rotation/AP spend.");
            int totalDamage = 0;
            foreach (KeyValuePair<BattleUnitState, int> before in enemyResources)
            {
                int plannedDamage = PlannedValueFor(plan, targets, actor, before.Key, EffectKind.Damage);
                int actualDamage = before.Value - before.Key.CurrentHealth - before.Key.CurrentArmor;
                Require(actualDamage == Mathf.Min(before.Value, plannedDamage),
                    "Saved-config melee_3 damage differs from the full action snapshot for " + before.Key.Name);
                totalDamage += actualDamage;
            }
            Require(totalDamage > 0 && ReferenceEquals(run.BattleView.InfoPanel.InspectedAlly, actor),
                "Saved-config rotation completed without actual damage or lost the caster's information page.");
            RequireSkillSlot(run, actor, "saved-config melee_3 rotation completed");
            report.checks.Add("Real-save reduced UI reproduction: third ally with sword+armor/melee_3 and three survivors; first enemy click waits without damage/AP/form changes, separate skill group may reuse it, duplicate pair target is rejected, final distinct target settles snapshot damage and one rotation/AP spend (real card/button dispatch; no mouse injection)");
        }

        private static void RequirePendingRotationUnchanged(RunController run, BattleUnitState actor, int actionPoints,
            string party, Dictionary<BattleUnitState, int> enemyResources, string operation)
        {
            Require(run.Battle.Phase == BattlePhase.SelectingTarget && run.Battle.ActionPoints == actionPoints &&
                !actor.IsBack && !actor.IsRotated && ReferenceEquals(run.Battle.SelectedAlly, actor) &&
                JsonUtility.ToJson(run.CaptureParty()) == party,
                operation + ": an incomplete rotation changed AP, form or party state.");
            foreach (KeyValuePair<BattleUnitState, int> before in enemyResources)
                Require(before.Key.CurrentHealth + before.Key.CurrentArmor == before.Value,
                    operation + ": an enemy took damage before all targets were selected.");
        }

        private static int CountAllyPrompts(BattleActionPlan plan)
        {
            int count = 0;
            foreach (EffectTarget rule in plan.TargetRules) if (rule == EffectTarget.AllySingle) count++;
            return count;
        }

        private static IEnumerator CompleteUiTargets(RunController run, BattleVerificationReport report, BattleActionPlan plan,
            List<BattleUnitState> chosen, IReadOnlyList<BattleUnitState> recipients, Action<int> afterAlly,
            int stopAfterAllies = int.MaxValue)
        {
            BattleController battle = run.Battle;
            int allyCount = 0;
            while (battle.Phase == BattlePhase.SelectingTarget)
            {
                Require(chosen.Count < plan.TargetRules.Count && battle.PendingTargetRule == plan.TargetRules[chosen.Count],
                    "Real target sequence differs from the action snapshot.");
                bool ally = battle.PendingTargetRule == EffectTarget.AllySingle;
                BattleUnitState target = null;
                if (ally)
                {
                    Require(recipients != null && allyCount < recipients.Count, "UI fixture has no requested ally recipient.");
                    target = recipients[allyCount];
                }
                else foreach (BattleUnitState enemy in battle.Enemies) if (battle.CanTarget(enemy)) { target = enemy; break; }
                Require(target != null && battle.CanTarget(target), "UI fixture has no legal requested target.");
                chosen.Add(target);
                yield return DispatchCharacter(run, target, report, "Action target " + chosen.Count + "/" + plan.TargetRules.Count);
                if (ally)
                {
                    allyCount++;
                    afterAlly?.Invoke(allyCount);
                    if (allyCount == stopAfterAllies) yield break;
                }
            }
            Require(chosen.Count == plan.TargetRules.Count, "UI action committed before selecting all snapshot targets.");
        }

        private static int PlannedValueFor(BattleActionPlan plan, List<BattleUnitState> chosen,
            BattleUnitState actor, BattleUnitState target, EffectKind kind)
        {
            int total = 0;
            foreach (BattleEffectStep step in plan.Steps)
            {
                if (step.Kind != kind) continue;
                bool includes = step.Target == EffectTarget.Self && ReferenceEquals(actor, target) ||
                    step.Target == EffectTarget.AllyAll && !target.IsEnemy || step.Target == EffectTarget.EnemyAll && target.IsEnemy;
                if (step.Target == EffectTarget.AllySingle || step.Target == EffectTarget.EnemySingle)
                    for (int index = 0; index < step.TargetCount; index++)
                        if (ReferenceEquals(chosen[step.TargetIndex + index], target)) includes = true;
                if (includes) total += step.Value * step.Repetitions;
            }
            return total;
        }

        private static void RequireActorPage(RunController run, BattleUnitState actor, BattleUnitState recipient, string operation)
        {
            Require(ReferenceEquals(run.Battle.SelectedAlly, actor) &&
                ReferenceEquals(run.BattleView.InfoPanel.InspectedAlly, actor) &&
                ReadField<Text>(run.BattleView.InfoPanel, "unitNameText").text == actor.Name,
                operation + ": selected actor and displayed character page differ.");
            RequireSkillSlot(run, actor, operation);
            if (run.Battle.Phase == BattlePhase.PlayerTurn)
                Require(ReadField<Image>(FindCharacter(run, actor), "borderImage").enabled &&
                    !ReadField<Image>(FindCharacter(run, recipient), "borderImage").enabled,
                    operation + ": selection highlight moved from the caster to its recipient.");
        }

        private static void RequireSkillSlot(RunController run, BattleUnitState actor, string operation)
        {
            Text text = ReadField<Button>(run.View, "equippedSkillButton").GetComponentInChildren<Text>(true);
            Require(actor.EquippedSkill != null && text != null && text.text.Contains(actor.EquippedSkill.displayName) &&
                ReferenceEquals(ReadField<BattleUnitState>(run.View, "lastInspected"), actor),
                operation + ": equipped skill slot does not describe the acting character.");
        }

        private static CharacterCardView FindCharacter(RunController run, BattleUnitState unit)
        {
            foreach (CharacterCardView card in run.BattleView.GetComponentsInChildren<CharacterCardView>())
                if (ReferenceEquals(card.Unit, unit)) return card;
            throw new InvalidOperationException("RunVerification: Missing active scene card for " + unit.Name);
        }

        private static IEnumerator DispatchCharacter(RunController run, BattleUnitState unit,
            BattleVerificationReport report, string operation)
        {
            yield return null;
            yield return null;
            CharacterCardView card = FindCharacter(run, unit);
            Button button = ReadField<Button>(card, "cardButton");
            Require(button != null && button.gameObject.activeInHierarchy && button.IsInteractable(), operation + ": card button is disabled.");
            Canvas.ForceUpdateCanvases();
            CardPresentation presentation = card.GetComponent<CardPresentation>();
            Require(presentation != null, operation + ": real card presentation is missing.");
            Vector2 point = presentation.GetClickableScreenPoint();
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            string top = hits.Count == 0 ? "none" : hits[0].gameObject.name;
            report.inputDiagnostics.Add("UI card raycast + button dispatch: " + operation + ", unit=" + unit.Name +
                ", point=" + point + ", top=" + top + ", frame=" + Time.frameCount + ", physicalMouseInjected=false");
            Require(hits.Count > 0 && (hits[0].gameObject == card.gameObject || hits[0].gameObject.transform.IsChildOf(card.transform)),
                operation + ": card's exposed click point is blocked by " + top + ".");
            // Invoke the real CharacterCardView.HandleClicked listener, never BattleController.SelectAlly/SelectTarget directly.
            button.onClick.Invoke();
            yield return null;
        }

        private static void EnterNext(RunController run)
        {
            List<RunMapNode> choices = run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId);
            Require(run.Progress.stage == RunStage.Map && choices.Count > 0 && run.EnterNode(choices[0].id),
                "Could not enter the next connected map node.");
        }

        private static IEnumerator EnterNextViaButton(RunController run, BattleVerificationReport report)
        {
            List<RunMapNode> choices = run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId);
            Require(run.Progress.stage == RunStage.Map && choices.Count > 0, "No accessible node exists for the UI fixture.");
            string expectedId = choices[0].id;
            Button nodeButton = null;
            foreach (Button candidate in ReadField<RectTransform>(run.View, "mapGraph").GetComponentsInChildren<Button>())
                if (candidate.gameObject.activeInHierarchy && candidate.name == "Node_" + expectedId) { nodeButton = candidate; break; }
            yield return DispatchButton(nodeButton, report, "Map: enter connected node");
            Require(run.Progress.currentNodeId == expectedId && run.Progress.stage == RunStage.Preparation,
                "The map node button dispatched to the wrong encounter.");
        }

        private static void WinBattle(BattleController battle)
        {
            Require(battle.Phase == BattlePhase.PlayerTurn, "Victory fixture requires the real player phase.");
            BattleUnitState last = null;
            foreach (BattleUnitState enemy in battle.Enemies)
            {
                if (last == null) { last = enemy; enemy.ApplyDamage(enemy.CurrentArmor + enemy.CurrentHealth - 1); }
                else enemy.ApplyDamage(enemy.CurrentArmor + enemy.CurrentHealth);
            }
            for (int attempts = 0; attempts < 4 && battle.Phase != BattlePhase.Victory; attempts++)
            {
                bool submitted = false;
                foreach (BattleUnitState actor in battle.Allies)
                {
                    if (!actor.IsAlive || actor.HasUsedStandby) continue;
                    battle.SelectAlly(actor);
                    if (actor.IsBack)
                    {
                        Require(battle.BeginAction(BattleActionKind.Flip), "Back form could not return for the victory fixture.");
                        CompleteTargets(battle);
                        if (battle.Phase == BattlePhase.Victory) return;
                    }
                    foreach (BattleActionKind action in new[] { BattleActionKind.Standby, BattleActionKind.Rotate, BattleActionKind.Flip })
                    {
                        if (!battle.CanBeginAction(action, out _)) continue;
                        bool hitsEnemy = false;
                        foreach (BattleEffectStep step in BattleActionResolver.BuildPlan(actor, action).Steps)
                            if (step.Kind == EffectKind.Damage && step.Value > 0 &&
                                (step.Target == EffectTarget.EnemySingle || step.Target == EffectTarget.EnemyAll)) hitsEnemy = true;
                        if (!hitsEnemy) continue;
                        Require(battle.BeginAction(action), "Offensive action could not begin.");
                        CompleteTargets(battle);
                        submitted = true;
                        break;
                    }
                    if (submitted || battle.Phase == BattlePhase.Victory) break;
                }
                Require(submitted || battle.Phase == BattlePhase.Victory, "Authored living party has no legal offensive equipment/skill action.");
            }
            Require(battle.Phase == BattlePhase.Victory, "A real action did not settle the prepared last enemy.");
        }

        private static void CompleteTargets(BattleController battle)
        {
            for (int step = 0; step < 16 && battle.Phase == BattlePhase.SelectingTarget; step++)
            {
                BattleUnitState target = null;
                IReadOnlyList<BattleUnitState> team = battle.PendingTargetRule == EffectTarget.AllySingle ? battle.Allies : battle.Enemies;
                foreach (BattleUnitState unit in team) if (battle.CanTarget(unit)) { target = unit; break; }
                Require(target != null, "Prepared action has no selectable target.");
                battle.SelectTarget(target);
            }
            Require(battle.Phase != BattlePhase.SelectingTarget, "Target sequence exceeded the fixture limit.");
        }

        private static int FindUsableFirstRewardSeed(RunController run)
        {
            var equipment = new List<string>();
            foreach (EquipmentDefinition item in run.Chapter.rewardEquipment) if (item != null) equipment.Add(item.contentId);
            var skills = new List<RunSkillRewardEntry>();
            foreach (SkillDefinition skill in run.Chapter.skills)
            {
                if (skill == null || (int)skill.rarity + 1 != run.Chapter.rewardTiers[0]) continue;
                int category = skill.requiredProfession == "melee" ? 0 : skill.requiredProfession == "ranged" ? 1 :
                    skill.requiredProfession == "shield" ? 2 : skill.requiredProfession == "support" ? 3 : -1;
                skills.Add(new RunSkillRewardEntry(skill.contentId, category));
            }
            for (int seed = 1; seed <= 256; seed++)
            {
                RunRewardState rewards = RunRewardService.Generate(new RunRandom(seed), equipment, skills);
                foreach (string id in rewards.skillOptions)
                    for (int i = 0; i < run.Battle.Allies.Count - 1; i++)
                        if (run.Battle.Allies[i].CanEquipSkill(run.Chapter.FindSkill(id), out _)) return seed;
            }
            throw new InvalidOperationException("No first reward seed supplies an authored skill usable by a fixture survivor.");
        }

        private static int FindEquipmentThatFits(RunController run)
        {
            for (int index = 0; index < run.Progress.rewards.equipmentOptions.Count; index++)
            {
                EquipmentDefinition item = run.Chapter.FindEquipment(run.Progress.rewards.equipmentOptions[index]);
                if (item == null) continue;
                var candidate = new EquipmentInstance(item);
                if (run.Battle.Backpack.TryFindSpace(candidate, false, out _, out _) ||
                    item.canRotate && run.Battle.Backpack.TryFindSpace(candidate, true, out _, out _)) return index;
            }
            return -1;
        }

        private static IEnumerator ClaimUsableSkillViaButtons(RunController run, BattleVerificationReport report, Action<string> claimed)
        {
            for (int option = 0; option < run.Progress.rewards.skillOptions.Count; option++)
            {
                string id = run.Progress.rewards.skillOptions[option];
                for (int recipient = 0; recipient < run.Battle.Allies.Count; recipient++)
                {
                    BattleUnitState ally = run.Battle.Allies[recipient];
                    if (!ally.CanEquipSkill(run.Chapter.FindSkill(id), out _)) continue;
                    bool replacing = ally.EquippedSkill != null;
                    yield return DispatchButton(ReadField<Button[]>(run.View, "skillChoices")[option], report, "Rewards: select skill");
                    Require(!run.Progress.rewards.skillResolved, "Selecting a skill consumed the group before choosing a character.");
                    yield return DispatchButton(ReadField<Button[]>(run.View, "recipientChoices")[recipient], report,
                        replacing ? "Rewards: replace recipient skill" : "Rewards: fill recipient empty skill slot");
                    Require(run.Progress.rewards.skillResolved && ally.EquippedSkill != null && ally.EquippedSkill.contentId == id,
                        "Eligible recipient button did not equip the selected skill.");
                    claimed(id);
                    yield break;
                }
            }
            claimed(null);
        }

        // This checks the real canvas raycast stack, then dispatches the real button listener.
        // It intentionally does not claim OS or virtual pointer input coverage.
        private static IEnumerator DispatchButton(Button button, BattleVerificationReport report, string operation)
        {
            // Dynamic nodes and newly shown recipient panels need real Canvas render/rebuild frames.
            // Editor Null-graphics screenshots yield immediately, so captures cannot provide this delay.
            int createdFrame = Time.frameCount;
            yield return null;
            yield return null;
            Require(Time.frameCount > createdFrame, operation + ": UI verification did not advance a real frame.");
            VerifyButtonRaycast(button, report, operation);
            button.onClick.Invoke();
            yield return null;
        }

        private static void VerifyButtonRaycast(Button button, BattleVerificationReport report, string operation)
        {
            Require(button != null && button.gameObject.activeInHierarchy && button.IsInteractable(),
                operation + ": button is hidden, missing or disabled.");
            Canvas.ForceUpdateCanvases();
            RectTransform rect = button.transform as RectTransform;
            Canvas canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            string top = hits.Count == 0 ? "none" : hits[0].gameObject.name;
            report.inputDiagnostics.Add("UI raycast + button dispatch: " + operation + ", button=" + button.name +
                ", center=" + point + ", top=" + top + ", frame=" + Time.frameCount +
                ", graphicDepth=" + (button.targetGraphic == null ? -999 : button.targetGraphic.depth) +
                ", physicalMouseInjected=false");
            Require(hits.Count > 0 && (hits[0].gameObject == button.gameObject ||
                hits[0].gameObject.transform.IsChildOf(button.transform)), operation + ": button center is blocked by " + top + ".");
        }

        private static IEnumerator CaptureBackground(Canvas canvas, Image background, BattleVerificationReport report, string path)
        {
            var hidden = new List<Graphic>();
            foreach (Graphic graphic in canvas.GetComponentsInChildren<Graphic>(true))
                if (graphic != background && graphic.enabled) { graphic.enabled = false; hidden.Add(graphic); }
            try { yield return Capture(report, path, "Run-00-background"); }
            finally { foreach (Graphic graphic in hidden) if (graphic != null) graphic.enabled = true; }
        }

        private static IEnumerator Capture(BattleVerificationReport report, string reportPath, string name)
        {
            if (Application.isEditor || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                const string warning = "Graphical captures are deferred to the Windows player; Editor batch/Null graphics verify state and wiring only.";
                if (!report.warnings.Contains(warning)) report.warnings.Add(warning);
                yield break;
            }
            string directory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(reportPath)),
                Path.GetFileNameWithoutExtension(reportPath) + "-Screenshots");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".png");
            // Hidden Windows players can skip their window backbuffer. Render this opt-in
            // fixture's Canvas through URP into a texture, then restore every live setting.
            Canvas canvas = FindObjectOfType<RunController>().BattleView.GetComponent<Canvas>();
            RenderMode previousMode = canvas.renderMode;
            Camera previousCamera = canvas.worldCamera;
            float previousDistance = canvas.planeDistance;
            RenderTexture previousTarget = RenderTexture.active;
            var cameraObject = new GameObject("Run Verification Capture Camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = Screen.height * .5f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 1000f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);
            var target = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                target.Create();
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 100f;
                Canvas.ForceUpdateCanvases();
                yield return null;
                yield return new WaitForEndOfFrame();
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                Require(RenderPipeline.SupportsRenderRequest(camera, request), "Active URP cannot capture the fixture Canvas.");
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                int visible = 0;
                foreach (Color32 pixel in pixels.GetPixels32())
                    if (pixel.r > 8 || pixel.g > 8 || pixel.b > 8) visible++;
                Require(visible > target.width * target.height / 10, "Player capture is blank: " + name);
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                report.screenshots.Add(path);
                const string captureNote = "Screenshots use the actual D3D11 Player with a temporary URP camera/RenderTexture at 1280x720; hidden window backbuffer and physical mouse feel are not validated.";
                if (!report.warnings.Contains(captureNote)) report.warnings.Add(captureNote);
                Text label = canvas.GetComponentInChildren<Text>(true);
                if (label != null && label.font != null) report.font = label.font.name;
            }
            finally
            {
                canvas.renderMode = previousMode;
                canvas.worldCamera = previousCamera;
                canvas.planeDistance = previousDistance;
                RenderTexture.active = previousTarget;
                camera.targetTexture = null;
                target.Release();
                Destroy(target);
                Destroy(pixels);
                Destroy(cameraObject);
                Canvas.ForceUpdateCanvases();
            }
            yield return null;
        }

        public static string RequireIsolatedSaveDirectory()
        {
            string argument = Argument("-runSaveDirectory", null);
            Require(!string.IsNullOrWhiteSpace(argument), "Run verification requires -runSaveDirectory pointing to an isolated RunVerification* directory.");
            string full = Path.GetFullPath(argument).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            Require(Path.GetFileName(full).StartsWith("RunVerification", StringComparison.OrdinalIgnoreCase),
                "Verification save directory name must begin RunVerification; ordinary player saves are never used.");
            return full;
        }

        public static void WriteReport(BattleVerificationReport report, string path)
        {
            report.completedUtc = DateTime.UtcNow.ToString("O");
            string full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, JsonUtility.ToJson(report, true));
        }

        private static string Argument(string name, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
            return fallback;
        }

        private static T ReadField<T>(object owner, string field)
        {
            FieldInfo info = owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Require(info != null, "Missing verification field: " + field);
            return (T)info.GetValue(owner);
        }

        private static void SetField(object owner, string field, object value)
        {
            FieldInfo info = owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Require(info != null, "Missing verification field: " + field);
            info.SetValue(owner, value);
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("RunVerification: " + message);
        }
    }
}
#endif
