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
            bool terminalColdStart = Array.IndexOf(Environment.GetCommandLineArgs(), "-run-save-terminal-check") >= 0;
            bool bookNavigationOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-book-ui-navigation-only") >= 0;
            if (!terminalColdStart && !bookNavigationOnly)
            {
                report.warnings.Add("Combat fixtures reduce enemy health, refill an ally for AI checks and force selected casualties; this verifies flow and persistence, not encounter balance or 30–40 minute pacing.");
                RunServiceChecks.RunAll();
                report.checks.Add("RunServiceChecks: 512 seeded 24-fight maps, pressure budgets, weighted AI intents, forced recruitment, distinct rewards, checksum/backup saves and checkpoints");
                SkillRuleChecks.Run(report.checks);
            }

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
            if (bookNavigationOnly)
            {
                yield return BookUiNavigationChecks.Run(run, report, reportPath);
                yield break;
            }
            if (terminalColdStart)
            {
                yield return SaveFeatureChecks.VerifyTerminalColdStart(run, report);
                yield break;
            }
            yield return SaveFeatureChecks.Run(run, report, reportPath);
            yield return BattlePresentationChecks.Run(run, report, reportPath);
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
            foreach (string field in new[] { "mapPanel", "rewardPanel", "recruitPanel", "endingPanel", "detailsPanel" })
            {
                GameObject panel = ReadField<GameObject>(run.View, field);
                Require(panel != null && panel.transform.IsChildOf(canvas.transform), "Unbound run panel: " + field);
            }
            report.checks.Add("Real SampleScene run root, New Input UI module, map/reward/result/detail panel bindings and full-screen non-blocking forest background");

            float previousDelay = ReadField<float>(battle, "enemyActionDelay");
            SetField(battle, "enemyActionDelay", 0.01f);
            try
            {
                yield return VerifySingleCellEquipment(run, report, reportPath);
                run.StartNewRun(141);
                int seed = FindUsableFirstRewardSeed(run);
                run.StartNewRun(seed);
                Require(run.Progress.stage == RunStage.Map && run.View.MapVisible && battle.Allies.Count == 1 &&
                    battle.Allies[0].SourceDefinition.contentId == "draft_ally_1" && battle.Allies[0].EquippedSkill == null,
                    "New run must start with exactly one unnamed swordsman and an empty skill slot.");
                RequireEmptyOpeningEquipment(battle);
                Require(run.Progress.formatVersion == 3 && run.Progress.map.battleCount == 24 && run.Progress.map.stageLength == 8,
                    "New run did not use the independent version-3 twenty-four-fight map.");
                string mapJson = JsonUtility.ToJson(run.Progress.map);
                yield return Capture(report, reportPath, "PressureRun-01-map");
                yield return CaptureBackground(canvas, background, report, reportPath);
                yield return EnterNextViaButton(run, report);
                Button viewMap = ReadField<Button>(run.View, "viewMapButton");
                yield return DispatchButton(viewMap, report, "Preparation: view map");
                Require(run.View.MapVisible && run.Progress.stage == RunStage.Preparation, "Preparation route preview did not open.");
                yield return DispatchButton(ReadField<Button>(run.View, "mapBack"), report, "Preparation: return from map");
                Require(!run.View.MapVisible && battle.CanModifyEquipment, "Map return did not restore preparation.");
                VerifyEncounter(run);
                VerifyWhiteCardBackgrounds(run);
                report.checks.Add("Real ally/enemy cards use opaque white plain rectangular backgrounds; front/back presentation retains the same background");
                BattleUnitState survivor = battle.Allies[0];
                survivor.ApplyDamage(5);
                string checkpoint = JsonUtility.ToJson(run.CaptureParty());
                yield return DispatchButton(ReadField<Button>(run.BattleView, "endTurnButton"), report, "Preparation: start battle");
                Require(run.Progress.stage == RunStage.Battle && JsonUtility.ToJson(run.Progress.battleCheckpoint) == checkpoint,
                    "Battle start failed to capture the preparation checkpoint.");
                yield return VerifyPressureEnemyTurn(run, report);
                Require(run.Resume() && run.Progress.stage == RunStage.Preparation && battle.Phase == BattlePhase.Preparation &&
                    JsonUtility.ToJson(run.CaptureParty()) == checkpoint && JsonUtility.ToJson(run.Progress.map) == mapJson,
                    "Interrupted battle resume changed party, enemy generation or map.");
                report.checks.Add("One-swordsman opening; three eight-fight maps; real map/start buttons and exact interrupted-battle checkpoint restore");
                BattlePresentationChecks.StartRuleFixture(battle);
                yield return Capture(report, reportPath, "PressureRun-02-battle");
                WinBattle(battle);
                Require(run.Progress.stage == RunStage.Rewards && run.View.RewardsVisible &&
                    run.Progress.rewards.equipmentOptions.Count == 3 && run.Progress.rewards.skillOptions.Count == 3,
                    "Victory did not produce independent equipment and skill choices.");
                VerifyEquipmentRewardTier(run, 1);
                string rewardJson = JsonUtility.ToJson(run.Progress.rewards);
                run.ContinueAfterRewards();
                Require(run.Progress.stage == RunStage.Rewards && run.Resume() &&
                    JsonUtility.ToJson(run.Progress.rewards) == rewardJson && battle.Phase == BattlePhase.Victory,
                    "Unresolved rewards were bypassed or changed by resume.");
                yield return DispatchButton(viewMap, report, "Rewards: arrange backpack");
                Require(!run.View.RewardsVisible && battle.CanModifyEquipment, "Reward backpack toggle failed.");
                BattlePresentationChecks.StartRuleFixture(battle);
                Require(battle.Phase == BattlePhase.Victory, "Reward backpack view allowed another battle.");
                yield return DispatchButton(viewMap, report, "Rewards: return from backpack");
                yield return VerifyEquipmentRewardIcons(run, report, reportPath);
                int equipmentIndex = FindEquipmentThatFits(run);
                Require(equipmentIndex >= 0, "No first equipment reward fits the backpack.");
                yield return DispatchEquipmentRewardIcon(run, equipmentIndex, report);
                report.checks.Add("Equipment reward art: all three visible candidates use their definition sprite without stretching or blocking input; clicking the real icon point claims the existing equipment reward once");
                int itemCount = battle.Backpack.Placements.Count;
                Require(run.Progress.rewards.equipmentResolved && !run.ClaimEquipment(equipmentIndex) && run.Resume() &&
                    run.Progress.rewards.equipmentResolved && battle.Backpack.Placements.Count == itemCount,
                    "Partial reward resume duplicated equipment.");
                string claimedSkill = null;
                yield return ClaimUsableSkillViaButtons(run, report, id => claimedSkill = id);
                Require(!string.IsNullOrEmpty(claimedSkill), "Seeded first skill reward has no usable option.");
                string claimedParty = JsonUtility.ToJson(run.CaptureParty());
                Require(!run.ClaimSkill(claimedSkill, 0), "Skill reward could be claimed twice.");
                run.SkipEquipment(); run.SkipSkill();
                Require(JsonUtility.ToJson(run.CaptureParty()) == claimedParty, "Repeated reward skips changed the party.");
                yield return Capture(report, reportPath, "PressureRun-03-rewards");
                yield return DispatchButton(ReadField<Button>(run.View, "continueButton"), report, "Rewards: continue");
                report.checks.Add("Real reward/backpack/claim/recipient buttons; independent three-choice groups; partial-claim resume and repeat-claim protection");

                bool duplicateRecruited = false;
                bool casualtyChecked = false;
                while (run.Progress.completedNodeIds.Count < 24)
                {
                    int fight = run.Progress.completedNodeIds.Count + 1;
                    int expectedParty = (fight <= 4 ? 1 : fight <= 8 ? 2 : fight <= 16 ? 3 : 4) - (casualtyChecked ? 1 : 0);
                    Require(battle.Allies.Count == expectedParty, "Party changed outside a recruitment milestone.");
                    string crossing = JsonUtility.ToJson(run.CaptureParty());
                    EnterNext(run);
                    Require(JsonUtility.ToJson(run.CaptureParty()) == crossing, "Encounter boundary changed the persistent party.");
                    Require(run.CurrentNode.layer + 1 == fight && run.CurrentNode.isBoss == (fight % 8 == 0), "Boss node or battle number is incorrect.");
                    VerifyEncounter(run);
                    int expectedTier = fight <= 4 ? 1 : fight <= 8 ? 2 : fight <= 12 ? 3 : fight <= 16 ? 4 : 5;
                    Require(run.Chapter.rewardTiers[fight - 1] == expectedTier, "Reward tier does not follow the approved progression.");
                    BattlePresentationChecks.StartRuleFixture(battle);
                    string casualtyId = null;
                    if (fight == 5)
                    {
                        BattleUnitState casualty = battle.Allies[battle.Allies.Count - 1];
                        casualtyId = casualty.InstanceId;
                        casualty.ApplyDamage(casualty.CurrentHealth + casualty.CurrentArmor);
                        casualty.Heal(99);
                        Require(!casualty.IsAlive, "Ordinary healing revived a combat casualty.");
                        Require(run.CaptureParty().allies.Count == expectedParty - 1,
                            "Live run snapshot retained the fallen member and their belongings.");
                        string checkpointBeforeFight = JsonUtility.ToJson(run.Progress.battleCheckpoint);
                        Require(run.Resume() && JsonUtility.ToJson(run.CaptureParty()) == checkpointBeforeFight &&
                            battle.Allies[battle.Allies.Count - 1].IsAlive,
                            "Interrupted battle did not restore the existing pre-combat checkpoint contract.");
                        BattlePresentationChecks.StartRuleFixture(battle);
                        casualty = battle.Allies[battle.Allies.Count - 1];
                        casualty.ApplyDamage(casualty.CurrentHealth + casualty.CurrentArmor);
                        expectedParty--;
                    }
                    WinBattle(battle);
                    Require(run.Progress.stage == RunStage.Rewards && battle.Allies.Count == expectedParty, "Victory did not retain exactly the surviving party.");
                    VerifyEquipmentRewardTier(run, fight);
                    if (casualtyId != null)
                    {
                        foreach (BattleUnitState ally in battle.Allies)
                            Require(ally.IsAlive && ally.InstanceId != casualtyId, "Victory revived or retained a fallen member.");
                        string survivingParty = JsonUtility.ToJson(run.CaptureParty());
                        Require(run.Resume() && JsonUtility.ToJson(run.CaptureParty()) == survivingParty && battle.Allies.Count == expectedParty,
                            "Reward resume restored the fallen member or changed surviving belongings.");
                        casualtyChecked = true;
                    }
                    bool recruit = fight == 4 || fight == 8 || fight == 16;
                    Require(run.Progress.rewards.recruitRequired == recruit, "Recruitment triggered at the wrong victory.");
                    if (recruit)
                    {
                        RunRewardState rewards = run.Progress.rewards;
                        Require(rewards.recruitOptions.Count == 3 && new HashSet<string>(rewards.recruitOptions).Count == 3,
                            "Recruitment did not contain three different templates.");
                        string recruitJson = JsonUtility.ToJson(rewards);
                        Require(!run.ClaimEquipment(0) && !run.ClaimSkill(rewards.skillOptions[0], 0), "Normal rewards were claimable before mandatory recruitment.");
                        run.SkipEquipment(); run.SkipSkill(); run.ContinueAfterRewards();
                        Require(run.Progress.stage == RunStage.Rewards && JsonUtility.ToJson(run.Progress.rewards) == recruitJson,
                            "Recruitment was skippable via reward operations.");
                        Require(run.Resume() && JsonUtility.ToJson(run.Progress.rewards) == recruitJson && battle.Allies.Count == expectedParty,
                            "Pending recruitment resume rerolled candidates or added a member.");
                        int choice = 0;
                        for (int i = 0; i < run.Progress.rewards.recruitOptions.Count; i++)
                            foreach (BattleUnitState existing in battle.Allies)
                                if (existing.SourceDefinition.contentId == run.Progress.rewards.recruitOptions[i]) { choice = i; duplicateRecruited = true; }
                        string chosen = run.Progress.rewards.recruitOptions[choice];
                        if (fight == 4)
                        {
                            yield return VerifyRecruitmentHover(run, report, reportPath);
                            yield return Capture(report, reportPath, "CardSlots-recruit-cards");
                        }
                        bool reentered = false;
                        bool reentryRejected = false;
                        Action onRecruitChanged = () =>
                        {
                            if (reentered) return;
                            reentered = true;
                            reentryRejected = !run.ClaimRecruit(choice);
                        };
                        battle.PartyChanged += onRecruitChanged;
                        try
                        {
                            yield return DispatchButton(ReadField<Button[]>(run.View, "recruitChoices")[choice], report, "Recruitment: mandatory choice after fight " + fight);
                        }
                        finally { battle.PartyChanged -= onRecruitChanged; }
                        Require(reentered && reentryRejected, "A synchronous PartyChanged callback could recruit a second member from the same reward.");
                        Require(!ReadField<BookTooltipView>(run.View, "recruitTooltip").IsVisible,
                            "Recruitment transition left a stale candidate tooltip visible.");
                        BattleUnitState joined = battle.Allies[battle.Allies.Count - 1];
                        Require(battle.Allies.Count == expectedParty + 1 && joined.SourceDefinition.contentId == chosen &&
                            joined.CurrentHealth == joined.MaxHealth && !joined.IsBack && !joined.IsRotated && joined.EquippedSkill == null,
                            "Recruited member did not append with full health/default front/empty skill.");
                        foreach (InventoryGridState grid in joined.EquipmentGrids)
                            Require(grid.Placements.Count == 0, "A recruited member must have empty equipment slots.");
                        Require(run.CaptureParty().TryValidate(out _), "Duplicate-template recruitment reused member or equipment instance IDs.");
                        string afterRecruit = JsonUtility.ToJson(run.CaptureParty());
                        Require(!run.ClaimRecruit(choice) && run.Resume() && JsonUtility.ToJson(run.CaptureParty()) == afterRecruit &&
                            !run.ClaimRecruit(choice), "Recruitment was repeatable or lost on resume.");
                    }
                    if (fight == 17) yield return VerifyHighTierEquipmentPersistence(run, report, reportPath);
                    if (fight == 18) yield return VerifyLegacyPendingEquipment(run, report);
                    string beforeSkip = JsonUtility.ToJson(run.CaptureParty());
                    run.SkipEquipment(); run.SkipSkill();
                    Require(run.Progress.rewards.IsComplete && JsonUtility.ToJson(run.CaptureParty()) == beforeSkip, "Reward skips changed party state.");
                    run.ContinueAfterRewards();
                    Require(run.Progress.stage == (fight == 24 ? RunStage.Won : RunStage.Map), "A stage Boss ended the run early or the final Boss failed to finish it.");
                    if (fight == 8 || fight == 16) yield return Capture(report, reportPath, "PressureRun-map-after-" + fight);
                    yield return null;
                }
                Require(casualtyChecked && duplicateRecruited && battle.Allies.Count == 3, "Permanent casualty or later recruitment coverage was not reached.");
                Require(run.Resume() && run.Progress.stage == RunStage.Won && run.Progress.completedNodeIds.Count == 24 && battle.Phase == BattlePhase.Victory,
                    "Completed 24-fight run did not restore its settlement.");
                BattlePresentationChecks.StartRuleFixture(battle);
                Require(battle.Phase == BattlePhase.Victory, "Final settlement allowed restarting the battle.");
                yield return Capture(report, reportPath, "PressureRun-05-won");
                report.checks.Add("All 24 real controller victories; 8/16 transition and 24-only win; exact pressure stats and reward tiers; mandatory 4/8/16 recruit UI, permanent loss after fight 5 and later recruit growth to three survivors, duplicate templates with distinct instances, candidate/claim persistence and PartyChanged reentry rejection");
                report.checks.Add("All 24 actual equipment reward groups contain three distinct IDs of the fight's exact rarity tier: 1–4 common, 5–8 uncommon, 9–12 rare, 13–16 epic, 17–24 legendary");
                report.checks.Add("Combat casualty cannot heal or act; interrupted battles retain the pre-combat checkpoint contract; settled victory removes the fallen member and attached belongings permanently, reward resume retains only survivors and later recruitment remains available");

                yield return VerifyBattleActionUi(run, report);
                run.StartNewRun(109);
                EnterNext(run);
                survivor = battle.Allies[0];
                survivor.ApplyDamage(survivor.CurrentHealth + survivor.CurrentArmor - 1);
                BattlePresentationChecks.StartRuleFixture(battle); battle.EndPlayerTurn();
                timeout = Time.realtimeSinceStartup + 12f;
                while (run.Progress.stage == RunStage.Battle)
                {
                    Require(Time.realtimeSinceStartup < timeout, "Enemy-turn defeat fixture timed out.");
                    if (battle.Phase == BattlePhase.PlayerTurn) battle.EndPlayerTurn();
                    yield return null;
                }
                Require(run.Progress.stage == RunStage.Lost && battle.Phase == BattlePhase.Defeat && File.Exists(run.SavePath) &&
                    !run.HasPendingSave && !run.CanContinue,
                    "All-party defeat must persist an uncontinuable terminal save without victory revival.");
                yield return BattlePresentationChecks.WaitForPresentation(run.BattleView);
                yield return Capture(report, reportPath, "PressureRun-06-lost");
                run.StartNewRun(109);
                Require(run.Progress.stage == RunStage.Map && run.Progress.completedNodeIds.Count == 0 && battle.Allies.Count == 1 &&
                    battle.Allies[0].IsAlive && battle.Allies[0].EquippedSkill == null, "Restart did not reset to one living unnamed swordsman.");
                report.checks.Add("Actual weighted enemy AI defeats the final one-HP member; defeat persists an uncontinuable terminal save; restart restores exactly one living member and empty skill");
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-run-save-terminal-prepare") >= 0)
                    yield return SaveFeatureChecks.PrepareTerminalForColdStart(run, report);
            }
            finally { SetField(battle, "enemyActionDelay", previousDelay); }
        }

        private static void VerifyWhiteCardBackgrounds(RunController run)
        {
            BattleUnitState ally = run.Battle.Allies[0];
            bool wasBack = ally.IsBack;
            bool wasRotated = ally.IsRotated;
            int health = ally.CurrentHealth, armor = ally.CurrentArmor;
            try
            {
                for (int form = 0; form < 2; form++)
                {
                    ally.RestorePersistentState(health, armor, form != 0, false, ally.EquippedSkill);
                    run.BattleView.Refresh();
                    int checkedCards = 0;
                    foreach (CharacterCardView card in run.BattleView.GetComponentsInChildren<CharacterCardView>())
                    {
                        if (card.Unit == null || !card.Unit.IsAlive) continue;
                        Image background = ReadField<Image>(card, "cardBackground");
                        Require(background != null && background.sprite == null && background.type == Image.Type.Simple &&
                            background.color == Color.white, "A live card has a tinted, rounded or transparent background: " + card.Unit.Name);
                        checkedCards++;
                    }
                    Require(checkedCards == run.Battle.Allies.Count + run.Battle.Enemies.Count,
                        "White-background fixture did not inspect every live ally and enemy.");
                }
            }
            finally
            {
                ally.RestorePersistentState(health, armor, wasBack, wasRotated, ally.EquippedSkill);
                run.BattleView.Refresh();
            }
        }

        private static void RequireEmptyOpeningEquipment(BattleController battle)
        {
            Require(battle.Backpack.Placements.Count == 0, "A new adventure must start with an empty backpack.");
            foreach (BattleUnitState ally in battle.Allies)
                foreach (InventoryGridState grid in ally.EquipmentGrids)
                    Require(grid.Placements.Count == 0, "A new ally must start without equipped items.");
        }

        private static IEnumerator VerifySingleCellEquipment(RunController run, BattleVerificationReport report, string reportPath)
        {
            run.StartNewRun(313);
            EnterNext(run);
            BattleController battle = run.Battle;
            RequireEmptyOpeningEquipment(battle);
            // Equipment UI checks populate their own inventory after verifying the real empty opening.
            foreach (EquipmentSlotKind kind in Enum.GetValues(typeof(EquipmentSlotKind)))
            {
                EquipmentDefinition definition = null;
                foreach (EquipmentDefinition candidate in run.Chapter.rewardEquipment)
                    if (candidate.kind == kind && candidate.rarity == EquipmentRarity.Common) { definition = candidate; break; }
                Require(definition != null, "Missing a common reward definition for the equipment UI fixture.");
                var item = new EquipmentInstance(definition);
                Require(battle.Backpack.TryFindSpace(item, false, out int x, out int y) &&
                    battle.Backpack.TryAdd(item, x, y, false, out _), "Could not populate the isolated equipment UI fixture.");
                if (kind == EquipmentSlotKind.Handheld)
                    Require(battle.TryAutoMoveEquipment(item, battle.Backpack, battle.Allies[0], out _),
                        "Could not equip the isolated UI fixture's handheld item.");
            }
            var definitions = new HashSet<EquipmentDefinition>();
            foreach (EquipmentDefinition definition in run.Chapter.rewardEquipment)
                if (definition != null) definitions.Add(definition);
            foreach (AllyDefinition ally in run.Chapter.partyTemplate.allies)
                foreach (EquipmentDefinition definition in ally.startingEquipment)
                    if (definition != null) definitions.Add(definition);
            foreach (EquipmentDefinition definition in run.Chapter.partyTemplate.backpackEquipment)
                if (definition != null) definitions.Add(definition);
            Require(definitions.Count > 0, "No authored equipment was inspected.");
            foreach (EquipmentDefinition definition in definitions)
            {
                var item = new EquipmentInstance(definition);
                Require(definition.width == 1 && definition.height == 1 && item.Width == 1 && item.Height == 1 && !item.Rotated,
                    "Authored equipment has not adopted the single-cell rule: " + definition.displayName);
            }
            VerifyEquipmentIconBindings(definitions);
            yield return VerifyEquipmentRarityPreview(run, report, reportPath);
            EquipmentDefinition legacy = ScriptableObject.CreateInstance<EquipmentDefinition>();
            try
            {
                legacy.displayName = "Legacy oversized equipment fixture";
                legacy.width = 3; legacy.height = 2; legacy.canRotate = true;
                var bag = new InventoryGridState(5, 3, "Single-cell capacity fixture");
                for (int i = 0; i < 15; i++)
                {
                    var item = new EquipmentInstance(legacy, "legacy_capacity_" + i);
                    Require(bag.TryAdd(item, i % 5, i / 5, true, out _) && item.Width == 1 && item.Height == 1 && !item.Rotated,
                        "Legacy footprint or saved rotation prevented an item occupying exactly one cell.");
                }
                var overflow = new EquipmentInstance(legacy);
                Require(bag.Placements.Count == 15 && !bag.TryFindSpace(overflow, false, out _, out _) &&
                    !bag.TryAdd(overflow, 0, 0, false, out _) && overflow.Grid == null,
                    "A 5x3 backpack did not hold exactly fifteen separate items or rejected placement lost the item.");
            }
            finally { Destroy(legacy); }

            BattleUnitState owner = battle.Allies[0];
            run.BattleView.InfoPanel.InspectUnit(owner);
            run.BattleView.Refresh();
            yield return null;
            yield return null;
            var visibleKinds = new HashSet<EquipmentSlotKind>();
            foreach (EquipmentItemView itemView in run.BattleView.GetComponentsInChildren<EquipmentItemView>())
            {
                RequireEquipmentIcon(ReadField<Image>(itemView, "icon"), itemView.Item.Definition, "Equipped/backpack item");
                RequireCenteredEquipmentIcon(ReadField<Image>(itemView, "icon"), "Equipped/backpack item");
                visibleKinds.Add(itemView.Item.Definition.kind);
            }
            Require(visibleKinds.Count == 3, "Icon fixture did not inspect equipped and backpack items from all three equipment categories.");
            yield return Capture(report, reportPath, "EquipmentArt-01-inventory-icons");
            EquipmentInstance equipped = null;
            foreach (EquipmentInstance item in owner.GetEquippedItems()) { equipped = item; break; }
            Require(equipped != null, "Real equipment UI fixture requires its explicitly equipped test item.");
            InventoryGridState slot = equipped.Grid;
            string id = equipped.Id;
            string beforeRightClick = JsonUtility.ToJson(run.CaptureParty());
            yield return DispatchEquipmentPointer(run, equipped, PointerEventData.InputButton.Right, 1, report, "Equipment: hover previews; right-click does not rotate");
            Require(JsonUtility.ToJson(run.CaptureParty()) == beforeRightClick && !equipped.Rotated && equipped.Grid == slot &&
                run.BattleView.InfoPanel.HasItemTooltip && !battle.TryRotateEquipment(equipped, slot, out _),
                "Equipment hover failed to preview, or right-click/the legacy rotation API changed the single-cell item.");
            run.BattleView.InfoPanel.CloseTooltip();
            yield return DispatchEquipmentPointer(run, equipped, PointerEventData.InputButton.Left, 2, report, "Equipment: double-click unequips one cell");
            Require(equipped.Grid == battle.Backpack && equipped.Id == id && equipped.Width == 1 && equipped.Height == 1 && !equipped.Rotated,
                "Double-click unequip changed identity or created a multi-cell item.");
            EquipmentItemView bagItem = FindEquipmentView(run, equipped);
            Require(Vector2.Distance(((RectTransform)bagItem.transform).sizeDelta,
                run.BattleView.BackpackGrid.CellDisplaySize(equipped.X, equipped.Y)) < .01f,
                "Backpack equipment view does not occupy one displayed cell.");
            yield return DispatchEquipmentPointer(run, equipped, PointerEventData.InputButton.Left, 2, report, "Equipment: double-click equips same instance");
            Require(equipped.Grid == slot && equipped.Id == id && slot.Placements.Count == 1 && !equipped.Rotated,
                "Double-click equip did not restore the same item to its typed slot.");

            yield return VerifySingleCellDrag(run, report, reportPath);

            // JsonUtility materializes null nested DTOs as empty objects; preserve the
            // same presence semantics as RunSaveService before constructing this fixture.
            // Only this suite's explicitly isolated directory is written; ordinary player saves are never opened.
            var oldProgress = JsonUtility.FromJson<RunProgress>(JsonUtility.ToJson(run.Progress));
            if (run.Progress.rewards == null) oldProgress.rewards = null;
            if (run.Progress.battleCheckpoint == null) oldProgress.battleCheckpoint = null;
            oldProgress.party = run.CaptureParty();
            RunPartySnapshot normalized = oldProgress.party.Clone();
            int legacyItems = 0;
            foreach (RunAllySnapshot ally in oldProgress.party.allies)
                foreach (RunEquippedItemSnapshot item in ally.equipment) { item.rotated = true; legacyItems++; }
            foreach (RunItemSnapshot item in oldProgress.party.backpack) { item.rotated = true; legacyItems++; }
            Require(legacyItems > 0, "Old-save compatibility fixture did not contain any legacy rotated equipment.");
            var saves = new RunSaveService(RequireIsolatedSaveDirectory());
            Require(saves.Save(oldProgress, out string saveError) && run.Resume(), "Legacy equipment save failed to resume: " + saveError);
            Require(JsonUtility.ToJson(run.CaptureParty()) == JsonUtility.ToJson(normalized),
                "Legacy saved rotation normalization changed member/item IDs, positions, health, armor, form, skills or backpack contents.");
            report.checks.Add("Equipment art: thirty base/rarity sprite variants, six original common copies, all real equipped/backpack icons and drag ghost use centered symmetric insets with hidden labels, retain their sprite/aspect and never block pointer input; helmet remains unbound reserve art");
            report.checks.Add("Single-cell equipment: authored sizes, legacy oversized/rotated input normalization, exact fifteen-item capacity, real hover details with inert right-click, double-click equip/unequip, offset-grab valid drag and occupied-cell drag rollback, rejected rotate API, isolated legacy-save resume preserves identity/resources");
        }

        private static IEnumerator VerifyEquipmentRewardIcons(RunController run, BattleVerificationReport report, string reportPath)
        {
            yield return null;
            yield return null;
            Button[] choices = ReadField<Button[]>(run.View, "equipmentChoices");
            Require(run.View.RewardsVisible && run.Progress.rewards.equipmentOptions.Count == 3,
                "Equipment icon reward fixture requires the real three-choice reward panel.");
            for (int i = 0; i < run.Progress.rewards.equipmentOptions.Count; i++)
            {
                EquipmentDefinition definition = run.Chapter.FindEquipment(run.Progress.rewards.equipmentOptions[i]);
                Image icon = FindRewardEquipmentIcon(choices[i], definition);
                RequireEquipmentIcon(icon, definition, "Equipment reward option " + i);
                Text label = choices[i].GetComponentInChildren<Text>(true);
                Require(label != null && label.text == definition.displayName + " · " + definition.RarityName +
                    (definition.StatBonusDescription.Length == 0 ? string.Empty : "\n" + definition.StatBonusDescription),
                    "Equipment reward must contain only its name, rarity and nonzero fixed bonuses.");
                RequireRewardIconRaycast(choices[i], icon, report, "Equipment reward icon remains clickable " + i);
            }
            yield return Capture(report, reportPath, "EquipmentArt-03-reward-icons");
        }

        private static Image FindRewardEquipmentIcon(Button button, EquipmentDefinition definition)
        {
            foreach (Image image in button.GetComponentsInChildren<Image>())
                if (image != button.image && image.sprite == definition.icon) return image;
            throw new InvalidOperationException("RunVerification: Reward icon missing for " + definition.displayName);
        }

        private static Vector2 RequireRewardIconRaycast(Button button, Image icon, BattleVerificationReport report, string operation)
        {
            Canvas.ForceUpdateCanvases();
            Vector2 point = RectTransformUtility.WorldToScreenPoint(null, icon.rectTransform.TransformPoint(icon.rectTransform.rect.center));
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            Require(hits.Count > 0 && (hits[0].gameObject == button.gameObject || hits[0].gameObject.transform.IsChildOf(button.transform)),
                operation + ": equipment reward is blocked at the icon centre.");
            report.inputDiagnostics.Add("UI reward icon raycast: " + operation + ", top=" + hits[0].gameObject.name
                + ", physicalMouseInjected=false");
            return point;
        }

        private static IEnumerator DispatchEquipmentRewardIcon(RunController run, int index, BattleVerificationReport report)
        {
            yield return null;
            yield return null;
            Button choice = ReadField<Button[]>(run.View, "equipmentChoices")[index];
            EquipmentDefinition definition = run.Chapter.FindEquipment(run.Progress.rewards.equipmentOptions[index]);
            Image icon = FindRewardEquipmentIcon(choice, definition);
            Vector2 point = RequireRewardIconRaycast(choice, icon, report, "Rewards: click imported equipment art");
            int before = run.Battle.Backpack.Placements.Count;
            ExecuteEvents.Execute(choice.gameObject,
                new PointerEventData(EventSystem.current) { position = point, button = PointerEventData.InputButton.Left },
                ExecuteEvents.pointerClickHandler);
            Require(run.Progress.rewards.equipmentResolved && run.Progress.rewards.chosenEquipmentId == definition.contentId &&
                run.Battle.Backpack.Placements.Count == before + 1,
                "Clicking imported reward art failed to claim exactly one matching equipment item.");
            yield return null;
        }

        private static void VerifyEquipmentIconBindings(HashSet<EquipmentDefinition> runDefinitions)
        {
            var definitions = new HashSet<EquipmentDefinition>(runDefinitions);
            Require(runDefinitions.Count == 30, "Run equipment must contain all six base items in all five rarity tiers.");
#if UNITY_EDITOR
            // Player references its thirty run assets. The Editor additionally
            // checks the six original common definitions retained for older scenes.
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:EquipmentDefinition",
                new[] { "Assets/Data/Equipment", "Assets/Data/Run/Equipment" }))
            {
                EquipmentDefinition definition = UnityEditor.AssetDatabase.LoadAssetAtPath<EquipmentDefinition>(
                    UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (definition != null) definitions.Add(definition);
            }
            Require(definitions.Count == 36, "Equipment art fixture expected thirty run plus six original equipment definitions.");
            foreach (string name in new[] { "Sword", "Breastplate", "Ring", "Helmet" })
            {
                Sprite imported = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Equipment/" + name + ".png");
                Require(imported != null && imported.texture != null && imported.texture.name == name,
                    "Equipment artwork did not import as a sprite: " + name);
            }
#endif
            var common = new Dictionary<string, EquipmentDefinition>(StringComparer.Ordinal);
            foreach (EquipmentDefinition definition in runDefinitions)
                if (definition.rarity == EquipmentRarity.Common) common.Add(definition.contentId, definition);
            Require(common.Count == 6, "Each rarity tier requires all six base equipment definitions.");
            var sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            foreach (EquipmentDefinition definition in definitions)
            {
                int tier = (int)definition.rarity + 1;
                Require(tier >= 1 && tier <= 5, "Equipment has an invalid rarity: " + definition.contentId);
                string suffix = "_r" + tier;
                string baseId = tier == 1 ? definition.contentId : definition.contentId.EndsWith(suffix, StringComparison.Ordinal)
                    ? definition.contentId.Substring(0, definition.contentId.Length - suffix.Length) : string.Empty;
#if UNITY_EDITOR
                if (tier == 1 && string.IsNullOrEmpty(baseId) && !runDefinitions.Contains(definition))
                    baseId = "equipment_" + definition.name.ToLowerInvariant();
#endif
                Require(common.TryGetValue(baseId, out EquipmentDefinition baseline), "Upgrade has no matching common definition: " + definition.contentId);
                string expected = EquipmentArtBaseName(baseId) + "_R" + tier;
                Require(definition.icon != null && definition.icon.texture != null && definition.icon.texture.name == expected,
                    "Equipment base/rarity uses the wrong imported art: " + definition.contentId);
                Require(definition.kind == baseline.kind && definition.width == 1 && definition.height == 1 && !definition.canRotate,
                    "Rarity upgrade changed equipment slot or single-cell rules: " + definition.contentId);
                if (sprites.TryGetValue(expected, out Sprite previous))
                    Require(previous == definition.icon, "Original and run common equipment do not share their assigned variant sprite.");
                else sprites.Add(expected, definition.icon);
                float multiplier = new[] { 1f, 1.5f, 2f, 2.75f, 3.5f }[tier - 1];
                RequireScaledEquipment(baseline, definition, multiplier, definition.contentId);
            }
            Require(sprites.Count == 30 && new HashSet<Sprite>(sprites.Values).Count == 30,
                "All thirty base/rarity equipment variants must use distinct imported sprites.");
            foreach (EquipmentDefinition baseline in common.Values)
                for (int tier = 1; tier <= 5; tier++)
                    Require(sprites.ContainsKey(EquipmentArtBaseName(baseline.contentId) + "_R" + tier),
                        "An equipment base is missing a rarity tier.");
        }

        private static string EquipmentArtBaseName(string baseId)
        {
            switch (baseId)
            {
                case "equipment_charm": return "Charm";
                case "equipment_dagger": return "Dagger";
                case "equipment_ironsword": return "IronSword";
                case "equipment_leatherarmor": return "LeatherArmor";
                case "equipment_scalearmor": return "ScaleArmor";
                case "equipment_warmark": return "WarMark";
                default: throw new InvalidOperationException("RunVerification: Unknown equipment base ID: " + baseId);
            }
        }

        private static void RequireScaledEquipment(EquipmentDefinition common, EquipmentDefinition upgrade, float multiplier, string operation)
        {
            Require(common != null && upgrade != null && upgrade.attack == Mathf.CeilToInt(common.attack * multiplier) &&
                upgrade.health == Mathf.CeilToInt(common.health * multiplier) && upgrade.armor == Mathf.CeilToInt(common.armor * multiplier),
                operation + ": rarity stats do not match the common item's multiplier with upward rounding.");
        }

        private static void RequireEquipmentIcon(Image icon, EquipmentDefinition definition, string operation)
        {
            Require(icon != null && icon.gameObject.activeInHierarchy && icon.enabled && icon.sprite == definition.icon &&
                icon.sprite != null && icon.type == Image.Type.Simple &&
                (icon.preserveAspect || icon.GetComponent<BookPageMeshEffect>() != null) && !icon.raycastTarget,
                operation + ": missing, mismatched, stretched or pointer-blocking equipment icon for " + definition.displayName);
        }

        private static void RequireCenteredEquipmentIcon(Image icon, string operation)
        {
            EquipmentItemView item = icon.GetComponentInParent<EquipmentItemView>();
            if (item != null)
                BookUiPolishChecks.VerifyEquipmentCutout(item, operation);
            else
            {
                RectTransform rect = icon.rectTransform;
                Require(rect.rect.width > 0f && rect.rect.height > 0f,
                    operation + ": drag icon has no visible display area.");
            }
            Text label = icon.transform.parent.Find("Label")?.GetComponent<Text>();
            Require(label != null && !label.enabled && !label.raycastTarget,
                operation + ": an item with art still shows its fallback label or intercepts input.");
        }

        private static void VerifyEquipmentRewardTier(RunController run, int fight)
        {
            int tier = fight <= 4 ? 1 : fight <= 8 ? 2 : fight <= 12 ? 3 : fight <= 16 ? 4 : 5;
            List<string> options = run.Progress.rewards.equipmentOptions;
            Require(run.Chapter.rewardTiers[fight - 1] == tier && options.Count == 3 &&
                new HashSet<string>(options, StringComparer.Ordinal).Count == 3,
                "Fight " + fight + " did not generate three distinct equipment rewards at the configured tier.");
            foreach (string id in options)
            {
                EquipmentDefinition definition = run.Chapter.FindEquipment(id);
                Require(definition != null && (int)definition.rarity + 1 == tier,
                    "Fight " + fight + " generated equipment of the wrong rarity: " + id);
            }
        }

        private static IEnumerator VerifyEquipmentRarityPreview(RunController run, BattleVerificationReport report, string reportPath)
        {
            Canvas canvas = run.BattleView.GetComponent<Canvas>();
            Image panel = BattleUiFactory.Image("Verification Only Equipment Rarity Preview", canvas.transform,
                new Color(.94f, .90f, .79f, 1f));
            RectTransform rect = panel.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(700f, 590f);
            try
            {
                Font font = BattleView.GetInterfaceFont();
                Text heading = BattleUiFactory.Text("Heading", rect, font, 24);
                heading.rectTransform.anchoredPosition = new Vector2(20f, -12f);
                heading.rectTransform.sizeDelta = new Vector2(660f, 42f);
                heading.color = new Color(.24f, .18f, .12f, 1f);
                heading.text = "装备五档图标 · 验证预览";
                RectTransform gridRect = BattleUiFactory.Rect("Thirty Real Equipment Icons", rect);
                gridRect.anchoredPosition = new Vector2(248f, -110f);
                gridRect.sizeDelta = new Vector2(368f, 444f);
                InventoryGridView gridView = gridRect.gameObject.AddComponent<InventoryGridView>();
                SetField(gridView, "cellSize", new Vector2(64f, 64f));
                SetField(gridView, "cellGap", new Vector2(12f, 12f));
                var grid = new InventoryGridState(5, 6, "Verification-only rarity preview");
                string[] bases = { "equipment_ironsword", "equipment_dagger", "equipment_leatherarmor",
                    "equipment_scalearmor", "equipment_charm", "equipment_warmark" };
                for (int row = 0; row < bases.Length; row++)
                {
                    EquipmentDefinition common = run.Chapter.FindEquipment(bases[row]);
                    Require(common != null, "Rarity preview is missing a common base item.");
                    Text baseLabel = BattleUiFactory.Text("Base " + row, rect, font, 20);
                    baseLabel.text = common.displayName;
                    baseLabel.color = heading.color;
                    baseLabel.rectTransform.anchoredPosition = new Vector2(18f, -110f - row * 76f);
                    baseLabel.rectTransform.sizeDelta = new Vector2(210f, 64f);
                    for (int tier = 1; tier <= 5; tier++)
                    {
                        EquipmentDefinition definition = run.Chapter.FindEquipment(bases[row] + (tier == 1 ? "" : "_r" + tier));
                        Require(definition != null && grid.TryAdd(new EquipmentInstance(definition), tier - 1, row, false, out _),
                            "Rarity preview could not place a real authored equipment variant.");
                        VerifyEquipmentTooltipContent(new EquipmentInstance(definition));
                        if (row != 0) continue;
                        Text rarityLabel = BattleUiFactory.Text("Tier " + tier, rect, font, 19);
                        rarityLabel.text = definition.RarityName;
                        rarityLabel.color = definition.RarityColor;
                        rarityLabel.rectTransform.anchoredPosition = new Vector2(240f + (tier - 1) * 76f, -60f);
                        rarityLabel.rectTransform.sizeDelta = new Vector2(80f, 42f);
                    }
                }
                gridView.Initialize(run.BattleView);
                gridView.Bind(grid);
                gridView.Refresh();
                yield return null;
                yield return null;
                EquipmentItemView armor = null;
                int checkedIcons = 0;
                foreach (EquipmentItemView itemView in gridView.GetComponentsInChildren<EquipmentItemView>())
                {
                    RequireEquipmentIcon(ReadField<Image>(itemView, "icon"), itemView.Item.Definition, "Rarity preview");
                    RequireCenteredEquipmentIcon(ReadField<Image>(itemView, "icon"), "Rarity preview");
                    if (itemView.Item.Definition.contentId == "equipment_scalearmor_r5") armor = itemView;
                    checkedIcons++;
                }
                Require(checkedIcons == 30 && armor != null, "Rarity preview did not display all thirty authored icons.");
                yield return Capture(report, reportPath, "EquipmentRarity-01-five-tier-preview");
                Vector2 point = RectTransformUtility.WorldToScreenPoint(null,
                    ((RectTransform)armor.transform).TransformPoint(((RectTransform)armor.transform).rect.center));
                ExecuteEvents.Execute(armor.gameObject, new PointerEventData(EventSystem.current) { position = point },
                    ExecuteEvents.pointerEnterHandler);
                BookTooltipView tooltip = run.BattleView.InfoPanel.Tooltip;
                string body = ReadField<Text>(tooltip, "bodyText").text;
                Require(tooltip.IsVisible && tooltip.Title == armor.Item.Definition.displayName &&
                    body.Contains("稀有度：传说") && body.Contains("生命 +7") && body.Contains("护甲 +14") &&
                    !body.Contains("攻击") && !body.Contains("静置") && !body.Contains("旋转"),
                    "Real legendary armor hover tooltip omitted its positive stats or retained empty stat/effect sections.");
                yield return Capture(report, reportPath, "EquipmentRarity-02-filtered-tooltip");
                VerifyEmptyEquipmentTooltip();
                report.checks.Add("Five rarity tiers: thirty real authored icon previews, exact 1/1.5/2/2.75/3.5 upward-rounded integer stats/effect amounts with unchanged effect kinds/targets/scaling; real armor hover tooltip shows rarity and meaningful stats only");
            }
            finally
            {
                run.BattleView.InfoPanel.CloseTooltip();
                panel.gameObject.SetActive(false);
                Destroy(panel.gameObject);
            }
            yield return null;
        }

        private static string EquipmentTooltipBody(EquipmentInstance item)
        {
            MethodInfo method = typeof(BattleInfoPanelView).GetMethod("DescribeItem", BindingFlags.Static | BindingFlags.NonPublic);
            Require(method != null, "Real equipment tooltip formatter is unavailable.");
            return (string)method.Invoke(null, new object[] { item });
        }

        private static void VerifyEquipmentTooltipContent(EquipmentInstance item)
        {
            string body = EquipmentTooltipBody(item);
            Require(body == item.Definition.BonusDescription && !body.Contains("上端") && !body.Contains("下端") &&
                !body.Contains("静置") && !body.Contains("旋转") && !body.Contains("双击") && !body.Contains("拖"),
                "Equipment tooltip must contain only rarity and fixed bonuses: " + item.Definition.contentId);
        }

        private static void VerifyEmptyEquipmentTooltip()
        {
            EquipmentDefinition empty = ScriptableObject.CreateInstance<EquipmentDefinition>();
            try
            {
                empty.displayName = "Empty stats fixture";
                string body = EquipmentTooltipBody(new EquipmentInstance(empty));
                Require(body == "稀有度：普通", "Zero stats must leave only rarity in the equipment tooltip.");
            }
            finally { Destroy(empty); }
        }

        private static IEnumerator VerifyHighTierEquipmentPersistence(RunController run, BattleVerificationReport report, string reportPath)
        {
            Require(run.Progress.completedNodeIds.Count == 17, "High-tier persistence fixture must use an earned seventeenth victory.");
            int choice = FindEquipmentThatFits(run);
            Require(choice >= 0, "No real legendary reward fits the backpack.");
            EquipmentDefinition definition = run.Chapter.FindEquipment(run.Progress.rewards.equipmentOptions[choice]);
            Require(definition.rarity == EquipmentRarity.Legendary && definition.contentId.EndsWith("_r5", StringComparison.Ordinal),
                "High-tier fixture did not select a real legendary variant.");
            yield return VerifyEquipmentRewardIcons(run, report, reportPath);
            yield return DispatchEquipmentRewardIcon(run, choice, report);
            EquipmentInstance item = null;
            foreach (InventoryPlacement placement in run.Battle.Backpack.Placements)
                if (placement.Item.Definition.contentId == definition.contentId) { item = placement.Item; break; }
            Require(item != null, "Claimed legendary reward was not added to the backpack.");
            string instanceId = item.Id;
            yield return DispatchButton(ReadField<Button>(run.View, "viewMapButton"), report, "Legendary equipment: open real backpack");
            BattleUnitState recipient = run.Battle.Allies[0];
            run.BattleView.InfoPanel.InspectUnit(recipient);
            run.BattleView.Refresh();
            yield return null;
            yield return null;
            EquipmentItemView bagView = FindEquipmentView(run, item);
            RequireEquipmentIcon(ReadField<Image>(bagView, "icon"), definition, "Legendary backpack item");
            RequireCenteredEquipmentIcon(ReadField<Image>(bagView, "icon"), "Legendary backpack item");
            yield return Capture(report, reportPath, "EquipmentRarity-03-high-tier-backpack");
            EquipmentInstance previous = null;
            foreach (EquipmentInstance equipped in recipient.GetEquippedItems())
                if (equipped.Definition.kind == definition.kind) { previous = equipped; break; }
            if (previous != null)
                Require(run.Battle.TryAutoMoveEquipment(previous, previous.Grid, recipient, out _),
                    "Legendary equip fixture could not free the matching real equipment slot.");
            int beforeAttack = recipient.Attack, beforeHealth = recipient.MaxHealth, beforeArmor = recipient.MaxArmor;
            yield return DispatchEquipmentPointer(run, item, PointerEventData.InputButton.Left, 2, report,
                "Legendary equipment: double-click earned variant into matching slot");
            Require(item.Grid.Owner == recipient && item.Id == instanceId &&
                (recipient.Attack > beforeAttack || recipient.MaxHealth > beforeHealth || recipient.MaxArmor > beforeArmor),
                "Equipping the legendary reward did not apply its authored positive stats to the recipient.");
            string snapshot = JsonUtility.ToJson(run.CaptureParty());
            int attack = recipient.Attack, maxHealth = recipient.MaxHealth, maxArmor = recipient.MaxArmor;
            string definitionStats = JsonUtility.ToJson(definition);
            Require(run.Resume() && run.Progress.stage == RunStage.Rewards &&
                run.Progress.rewards.chosenEquipmentId == definition.contentId && JsonUtility.ToJson(run.CaptureParty()) == snapshot,
                "Legendary reward claim/equip or its complete party state was lost during isolated save/resume.");
            recipient = run.Battle.Allies[0];
            EquipmentInstance restored = null;
            foreach (EquipmentInstance equipped in recipient.GetEquippedItems()) if (equipped.Id == instanceId) restored = equipped;
            Require(restored != null && restored.Definition.contentId == definition.contentId &&
                restored.Definition.rarity == EquipmentRarity.Legendary && JsonUtility.ToJson(restored.Definition) == definitionStats &&
                recipient.Attack == attack && recipient.MaxHealth == maxHealth && recipient.MaxArmor == maxArmor,
                "Resuming a legendary item changed its instance/variant ID, rarity, authored stats or applied combat stats.");
            report.checks.Add("Earned fight-17 legendary reward: real icon claim, centered icon without name in the actual backpack, double-click equip applies positive stats, isolated save/resume preserves variant/instance IDs, rarity, authored effects and recipient combat stats");
        }

        private static IEnumerator VerifyLegacyPendingEquipment(RunController run, BattleVerificationReport report)
        {
            Require(run.Progress.completedNodeIds.Count == 18, "Legacy pending-reward fixture requires an earned high-tier victory.");
            // Only the explicitly isolated test save is replaced. This models a saved
            // pre-rarity pending common reward; generation itself was checked first.
            RunProgress legacy = JsonUtility.FromJson<RunProgress>(JsonUtility.ToJson(run.Progress));
            if (run.Progress.battleCheckpoint == null) legacy.battleCheckpoint = null;
            legacy.party = run.CaptureParty();
            legacy.rewards.equipmentOptions = new List<string>
                { "equipment_ironsword", "equipment_scalearmor", "equipment_charm" };
            legacy.rewards.equipmentResolved = false;
            legacy.rewards.chosenEquipmentId = string.Empty;
            var saves = new RunSaveService(RequireIsolatedSaveDirectory());
            Require(saves.Save(legacy, out string error) && run.Resume() && run.Progress.stage == RunStage.Rewards,
                "Legacy pending common reward failed isolated resume: " + error);
            string candidates = JsonUtility.ToJson(run.Progress.rewards);
            Require(run.Resume() && JsonUtility.ToJson(run.Progress.rewards) == candidates,
                "Resuming an old pending reward rerolled or replaced its saved common candidates with the new high-tier pool.");
            yield return DispatchEquipmentRewardIcon(run, 0, report);
            Require(run.Progress.rewards.chosenEquipmentId == "equipment_ironsword" && run.Resume() &&
                run.Progress.rewards.equipmentResolved && run.Progress.rewards.chosenEquipmentId == "equipment_ironsword",
                "A saved common reward could not be claimed/persisted at a later legendary reward tier.");
            report.checks.Add("Legacy saved common pending equipment rewards remain claimable at fight 18; resume retains candidates and claim state while rarity filtering affects only newly generated rewards");
        }

        private static IEnumerator VerifySingleCellDrag(RunController run, BattleVerificationReport report, string reportPath)
        {
            InventoryGridState bag = run.Battle.Backpack;
            Require(bag.Width == 5 && bag.Height == 3 && bag.Placements.Count >= 2,
                "Single-cell drag fixture requires at least two authored backpack items.");
            EquipmentInstance moving = bag.Placements[0].Item;
            EquipmentInstance occupied = bag.Placements[1].Item;
            int originalX = moving.X, originalY = moving.Y;
            string originalParty = JsonUtility.ToJson(run.CaptureParty());
            int freeX = -1, freeY = -1;
            for (int y = bag.Height - 1; y >= 0 && freeX < 0; y--)
                for (int x = bag.Width - 1; x >= 0; x--)
                    if (bag.CanPlace(moving, x, y, false, out _) && (x != originalX || y != originalY))
                    { freeX = x; freeY = y; break; }
            Require(freeX >= 0, "Single-cell drag fixture has no separate empty destination.");
            try
            {
                yield return DispatchEquipmentDrag(run, moving, freeX, freeY, true, report,
                    "Equipment drag: offset grab to empty backpack cell", reportPath);
                Require(ReferenceEquals(moving.Grid, bag) && moving.X == freeX && moving.Y == freeY &&
                    moving.Width == 1 && moving.Height == 1 && !moving.Rotated,
                    "Single-cell drag failed to commit the target cell without changing the footprint.");
                string beforeRejected = JsonUtility.ToJson(run.CaptureParty());
                yield return DispatchEquipmentDrag(run, moving, occupied.X, occupied.Y, false, report,
                    "Equipment drag: occupied cell rejects and rolls back");
                Require(JsonUtility.ToJson(run.CaptureParty()) == beforeRejected && ReferenceEquals(moving.Grid, bag),
                    "Dropping on an occupied cell changed party resources, identity or placement.");
            }
            finally
            {
                foreach (EquipmentItemView view in run.BattleView.GetComponentsInChildren<EquipmentItemView>(true)) view.CancelDrag();
                Require(run.Battle.TryMoveEquipment(moving, moving.Grid, bag, originalX, originalY, false, out _),
                    "Single-cell drag fixture could not restore its starting placement.");
            }
            yield return null;
            Require(JsonUtility.ToJson(run.CaptureParty()) == originalParty && !run.BattleView.IsDraggingEquipment,
                "Single-cell drag cleanup did not restore the exact party baseline.");
        }

        private static IEnumerator DispatchEquipmentDrag(RunController run, EquipmentInstance item, int targetX, int targetY,
            bool expectedValid, BattleVerificationReport report, string operation, string captureReportPath = null)
        {
            yield return null;
            yield return null;
            EquipmentItemView source = FindEquipmentView(run, item);
            InventoryGridView destination = run.BattleView.BackpackGrid;
            Canvas.ForceUpdateCanvases();
            RectTransform sourceRect = (RectTransform)source.transform;
            // An off-centre grab catches assumptions retained from multi-cell footprints.
            Vector2 localGrab = sourceRect.rect.center + new Vector2(sourceRect.rect.width * .22f, sourceRect.rect.height * .18f);
            Vector2 press = RectTransformUtility.WorldToScreenPoint(null, sourceRect.TransformPoint(localGrab));
            Vector2 target = destination.CellScreenCenter(targetX, targetY);
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = press, pressPosition = press, button = PointerEventData.InputButton.Left,
                pointerDrag = source.gameObject
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Require(hits.Count > 0 && (hits[0].gameObject == source.gameObject || hits[0].gameObject.transform.IsChildOf(source.transform)),
                operation + ": source equipment is blocked at the actual grab point.");
            pointer.pointerPressRaycast = hits[0];
            pointer.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.initializePotentialDrag);
            ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.beginDragHandler);
            Require(source.IsDragging && run.BattleView.IsDraggingEquipment, operation + ": real begin-drag handler did not start a drag.");
            RectTransform ghost = ReadField<RectTransform>(source, "ghost");
            Require(ghost != null && ghost.rect.width > 0f && ghost.rect.height > 0f && ghost.GetComponent<Image>().color.a <= .001f,
                operation + ": ghost has no projected display area or still paints a square background.");
            CanvasGroup ghostGroup = ghost.GetComponent<CanvasGroup>();
            Require(ghostGroup != null && !ghostGroup.blocksRaycasts && !ghostGroup.interactable, operation + ": drag ghost blocks input.");
            Transform ghostIconObject = ghost.Find("Icon");
            Require(ghostIconObject != null, operation + ": drag ghost omitted the equipment icon.");
            RequireEquipmentIcon(ghostIconObject.GetComponent<Image>(), item.Definition, "Equipment drag ghost");
            RequireCenteredEquipmentIcon(ghostIconObject.GetComponent<Image>(), "Equipment drag ghost");
            pointer.position = target;
            pointer.dragging = true;
            ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.dragHandler);
            Image preview = ReadField<Image>(destination, "placementPreview");
            Require(ReferenceEquals(ReadField<InventoryGridView>(source, "hoveredGrid"), destination) &&
                ReadField<int>(source, "hoveredX") == targetX && ReadField<int>(source, "hoveredY") == targetY &&
                ReadField<bool>(source, "validPlacement") == expectedValid && preview != null && preview.gameObject.activeInHierarchy &&
                preview.GetComponent<BookPageMeshEffect>() != null &&
                preview.rectTransform.rect.width > 0f && preview.rectTransform.rect.height > 0f &&
                (expectedValid ? preview.color.g > preview.color.r : preview.color.r > preview.color.g),
                operation + ": target cell, single-cell preview or valid/invalid colour differs from the actual drop.");
            report.inputDiagnostics.Add("UI equipment source raycast + initialize/begin/drag/end handler dispatch: " + operation
                + ", target=" + targetX + "," + targetY + ", physicalMouseInjected=false");
            if (!string.IsNullOrEmpty(captureReportPath)) yield return Capture(report, captureReportPath, "EquipmentArt-02-drag-icon");
            ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.endDragHandler);
            Require(!run.BattleView.IsDraggingEquipment && !source.IsDragging && ReadField<RectTransform>(source, "ghost") == null &&
                !preview.gameObject.activeSelf, operation + ": end-drag did not clear ghost, preview and drag state.");
            yield return null;
        }

        private static EquipmentItemView FindEquipmentView(RunController run, EquipmentInstance item)
        {
            foreach (EquipmentItemView view in run.BattleView.GetComponentsInChildren<EquipmentItemView>())
                if (ReferenceEquals(view.Item, item)) return view;
            throw new InvalidOperationException("RunVerification: No active UI for equipment " + item.Definition.displayName);
        }

        private static IEnumerator DispatchEquipmentPointer(RunController run, EquipmentInstance item,
            PointerEventData.InputButton button, int clickCount, BattleVerificationReport report, string operation)
        {
            yield return null;
            yield return null;
            EquipmentItemView view = FindEquipmentView(run, item);
            Canvas.ForceUpdateCanvases();
            Vector2 point = RectTransformUtility.WorldToScreenPoint(null, view.transform.TransformPoint(((RectTransform)view.transform).rect.center));
            var pointer = new PointerEventData(EventSystem.current) { position = point, button = button, clickCount = clickCount };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Require(hits.Count > 0 && (hits[0].gameObject == view.gameObject || hits[0].gameObject.transform.IsChildOf(view.transform)),
                operation + ": equipment is blocked at its real click point.");
            report.inputDiagnostics.Add("UI equipment raycast + pointer enter/click handler dispatch: " + operation + ", physicalMouseInjected=false");
            ExecuteEvents.Execute(view.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(view.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            yield return null;
        }

        private static IEnumerator VerifyRecruitmentHover(RunController run, BattleVerificationReport report, string reportPath)
        {
            // Victory/resume can activate this panel in the current frame. Canvas
            // raycast depths require real render/rebuild frames, as with DispatchButton.
            int openedFrame = Time.frameCount;
            yield return null;
            yield return null;
            Require(Time.frameCount > openedFrame, "Recruitment hover verification did not advance a real frame.");
            Button[] choices = ReadField<Button[]>(run.View, "recruitChoices");
            Image[] portraits = ReadField<Image[]>(run.View, "recruitPortraits");
            BookTooltipView tooltip = ReadField<BookTooltipView>(run.View, "recruitTooltip");
            Require(choices.Length == 3 && portraits.Length == 3 && tooltip != null,
                "Recruitment card-only UI or dedicated tooltip is unbound.");
            // Establish a pointer-out state explicitly; a stationary physical cursor may
            // already be over a newly opened card before this fixture dispatches events.
            foreach (Button choice in choices)
                ExecuteEvents.Execute(choice.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerExitHandler);
            Require(!tooltip.IsVisible, "Pointer-out recruitment UI exposes candidate details.");
            string party = JsonUtility.ToJson(run.CaptureParty());
            string rewards = JsonUtility.ToJson(run.Progress.rewards);
            RectTransform tooltipPanel = ReadField<RectTransform>(tooltip, "panel");
            foreach (Graphic graphic in tooltipPanel.GetComponentsInChildren<Graphic>(true))
                Require(!graphic.raycastTarget, "Recruitment hover details block UI raycasts.");
            CanvasGroup group = tooltipPanel.GetComponent<CanvasGroup>();
            Require(group != null && !group.blocksRaycasts && !group.interactable, "Recruitment tooltip is interactive.");
            for (int i = 0; i < choices.Length; i++)
            {
                AllyDefinition definition = run.Chapter.FindAlly(run.Progress.rewards.recruitOptions[i]);
                Require(choices[i].image.sprite == null && choices[i].image.type == Image.Type.Simple && choices[i].image.color == Color.white &&
                    portraits[i].enabled && portraits[i].sprite == definition.portrait, "Recruitment card is not an opaque white rectangle with its candidate portrait.");
                foreach (Text text in choices[i].GetComponentsInChildren<Text>(true))
                    Require(!text.gameObject.activeInHierarchy || string.IsNullOrEmpty(text.text), "Recruitment card displays details before hovering.");
                RecruitCardTooltipTarget target = choices[i].GetComponent<RecruitCardTooltipTarget>();
                Require(target != null, "Recruitment card has no real hover event component.");
                Canvas.ForceUpdateCanvases();
                Vector2 point = RectTransformUtility.WorldToScreenPoint(null, choices[i].transform.TransformPoint(((RectTransform)choices[i].transform).rect.center));
                var pointer = new PointerEventData(EventSystem.current) { position = point };
                VerifyButtonRaycast(choices[i], report, "Recruitment hover: card " + i);
                ExecuteEvents.Execute(choices[i].gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                var preview = new BattleUnitState(definition);
                Text body = ReadField<Text>(tooltip, "bodyText");
                Require(tooltip.IsVisible && !tooltip.IsPinned && ReferenceEquals(tooltip.Source, target) && tooltip.Title == definition.name &&
                    body.text.Contains("初始生命 " + preview.MaxHealth) && body.text.Contains("初始护盾 " + preview.MaxArmor) &&
                    body.text.Contains("攻击 " + preview.Attack) && body.text.Contains("防御 " + preview.Defense) &&
                    body.text.Contains("辅助 " + preview.Support) && body.text.Contains("射程 " + preview.AttackRange) &&
                    body.text.Contains(definition.frontTop.name) && body.text.Contains(definition.frontBottom.name) &&
                    body.text.Contains(definition.back.name) && body.text.Contains("技能：空槽"),
                    "Hover did not show the selected template's actual starting stats, professions, range and empty skill.");
                Require(body.text.Contains("初始装备：无"), "Recruit tooltip must show no starting equipment.");
                BattlePresentationChecks.VerifyTooltipAvoidance(tooltip, "Recruitment candidate " + i);
                Require(JsonUtility.ToJson(run.CaptureParty()) == party && JsonUtility.ToJson(run.Progress.rewards) == rewards,
                    "Hover inspection changed the party, candidates or reward state.");
                VerifyButtonRaycast(choices[i], report, "Recruitment hover: tooltip leaves card clickable " + i);
                if (i == 0) yield return Capture(report, reportPath, "CardSlots-recruit-hover");
                ExecuteEvents.Execute(choices[i].gameObject, pointer, ExecuteEvents.pointerExitHandler);
                Require(!tooltip.IsVisible, "Pointer exit left recruitment details visible.");
            }
            // Disable cleanup is the same path used when a candidate is recruited.
            var lastPointer = new PointerEventData(EventSystem.current) { position = Vector2.zero };
            ExecuteEvents.Execute(choices[0].gameObject, lastPointer, ExecuteEvents.pointerEnterHandler);
            choices[0].gameObject.SetActive(false);
            Require(!tooltip.IsVisible, "A disabled recruit card retained its hover details.");
            choices[0].gameObject.SetActive(true);
            run.View.Refresh();
            yield return null;
            yield return null;
            VerifyButtonRaycast(choices[0], report, "Recruitment hover: re-enabled card remains clickable");
            report.checks.Add("Recruitment shows only three white portrait cards; real enter/exit handlers show accurate nonblocking candidate details, hover changes no state, disable and selection transitions close the tooltip");
        }

        private static void VerifyEncounter(RunController run)
        {
            RunMapNode node = run.CurrentNode;
            Require(run.Battle.Enemies.Count == node.enemySpawns.Count, "Prepared encounter does not match saved enemy count.");
            for (int i = 0; i < node.enemySpawns.Count; i++)
            {
                int pressure = node.enemySpawns[i].pressure;
                BattleUnitState enemy = run.Battle.Enemies[i];
                Require(enemy.UsesPressureBehavior && enemy.MaxHealth == pressure * 18 && enemy.CurrentHealth == enemy.MaxHealth &&
                    enemy.CurrentArmor == 0 && enemy.Attack == pressure * 3 && enemy.Defense == pressure * 3 && enemy.NextIntentAmount == pressure * 3,
                    "Prepared pressure enemy has incorrect HP/attack/defense/opening shield/intent.");
            }
        }

        private static IEnumerator VerifyPressureEnemyTurn(RunController run, BattleVerificationReport report)
        {
            BattleController battle = run.Battle;
            BattleUnitState ally = battle.Allies[0];
            bool sawAttack = false;
            bool sawDefense = false;
            for (int turn = 0; turn < 64 && !(sawAttack && sawDefense); turn++)
            {
                // A resource fixture keeps the weighted-action checks independent of balance.
                // Resume immediately afterwards restores the untouched preparation checkpoint.
                ally.RestorePersistentState(ally.MaxHealth, ally.MaxArmor, false, false, ally.EquippedSkill);
                int before = ally.CurrentHealth + ally.CurrentArmor;
                int expectedDamage = 0;
                var expectedArmor = new Dictionary<BattleUnitState, int>();
                foreach (BattleUnitState enemy in battle.Enemies)
                {
                    int amount = enemy.NextIntentAmount;
                    bool attacks = enemy.NextIntentKind == EnemyIntentKind.Attack;
                    sawAttack |= attacks; sawDefense |= !attacks;
                    if (attacks) expectedDamage += amount;
                    expectedArmor.Add(enemy, attacks ? 0 : amount);
                    enemy.GainArmor(10000);
                    Require(enemy.CurrentArmor >= 10000, "Enemy shield fixture was capped.");
                }
                battle.EndPlayerTurn();
                float deadline = Time.realtimeSinceStartup + 8f;
                while (battle.Phase != BattlePhase.PlayerTurn || run.BattleView.IsTransitionPlaying)
                {
                    Require(Time.realtimeSinceStartup < deadline, "Pressure enemy action timed out.");
                    yield return null;
                }
                Require(before - ally.CurrentHealth - ally.CurrentArmor == expectedDamage, "Enemy execution differed from its announced attack intent.");
                foreach (KeyValuePair<BattleUnitState, int> expected in expectedArmor)
                    Require(expected.Key.CurrentArmor == expected.Value, "Old shield was not cleared at the next enemy-turn start, or defense did not apply its announced shield.");
            }
            Require(sawAttack && sawDefense, "Deterministic enemy fixture did not exercise both attack and defense.");
            report.checks.Add("Real enemy coroutine executes announced attack/defend intent; uncapped shields persist until next enemy-turn start, then clear before new defense");
        }

        private static IEnumerator VerifyBattleActionUi(RunController run, BattleVerificationReport report)
        {
            BattleController battle = run.Battle;
            Button rotate = ReadField<Button>(run.BattleView, "rotateButton");
            report.warnings.Add("Battle action UI fixtures reach four members through real 4/8/16 recruitment in isolated fresh runs, then equip authored shield_2/shield_1 and a distinct recipient skill during preparation, and remove recipient shields with armor-only damage. No asset is changed; the main suite then starts another fresh run. Card/button listeners are dispatched after real raycasts, without OS or virtual mouse injection.");

            yield return PrepareActionFixture(run, 271, report);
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

            yield return PrepareActionFixture(run, 272, report);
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
            report.checks.Add("Real card/button dispatch: A with shield_2 selects B, applies snapshot shield, keeps SelectedAlly/left page/operation blessing hover/highlight on A, and the next rotation still changes A without reselecting it");

            yield return PrepareActionFixture(run, 273, report);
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
            RequireBlessingInspection(run, actor, "cancelled double-ally action");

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

            // Reduced reproduction of a previously inspected save: explicitly install its sword/armor
            // on the now-unequipped third ally, equip melee_3, and retain three living allies.
            // This encounter after earned recruitment is isolated from all player save files.
            report.warnings.Add("Saved-configuration UI regression explicitly equips draft_ally_3 with common IronSword/LeatherArmor and melee_3, with the first ally defeated and three survivors. It uses an isolated encounter after the third recruitment, not a player save file or starting gear.");
            yield return PrepareActionFixture(run, 274, report);
            actor = battle.Allies[2];
            SkillDefinition twinStrike = run.Chapter.FindSkill("melee_3");
            Require(actor.SourceDefinition.contentId == "draft_ally_3" && !actor.IsBack && !actor.IsRotated &&
                twinStrike != null && battle.TryEquipSkill(actor, twinStrike, out _),
                "Saved-configuration regression could not equip melee_3 on the upright authored third ally.");
            foreach (string equipmentId in new[] { "equipment_ironsword", "equipment_leatherarmor" })
            {
                EquipmentDefinition equipment = run.Chapter.FindEquipment(equipmentId);
                Require(equipment != null, "Missing equipment for the isolated historical configuration fixture.");
                var item = new EquipmentInstance(equipment);
                Require(battle.Backpack.TryFindSpace(item, false, out int x, out int y) &&
                    battle.Backpack.TryAdd(item, x, y, false, out _) &&
                    battle.TryAutoMoveEquipment(item, battle.Backpack, actor, out _),
                    "Could not explicitly equip the isolated historical configuration fixture.");
            }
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
            RequireBlessingInspection(run, actor, "saved-config melee_3 rotation completed");
            report.checks.Add("Real-save reduced UI reproduction: third ally with sword+armor/melee_3 and three survivors; first enemy click waits without damage/AP/form changes, separate skill group may reuse it, duplicate pair target is rejected, final distinct target settles snapshot damage and one rotation/AP spend (real card/button dispatch; no mouse injection)");
        }

        private static IEnumerator PrepareActionFixture(RunController run, int firstSeed, BattleVerificationReport report)
        {
            // No party injection: every fixture earns members through the same victories,
            // required recruit choices and reward continuation exposed to the player.
            for (int attempt = 0; attempt < 32; attempt++)
            {
                run.StartNewRun(firstSeed + attempt);
                bool retry = false;
                while (run.Progress.completedNodeIds.Count < 16)
                {
                    EnterNext(run);
                    BattlePresentationChecks.StartRuleFixture(run.Battle);
                    WinBattle(run.Battle);
                    if (run.Progress.rewards.recruitRequired)
                    {
                        int choice = run.Progress.completedNodeIds.Count == 8
                            ? run.Progress.rewards.recruitOptions.IndexOf("draft_ally_3") : 0;
                        if (choice < 0) { retry = true; break; }
                        Require(run.ClaimRecruit(choice), "Action fixture could not claim its earned recruit.");
                    }
                    run.SkipEquipment(); run.SkipSkill(); run.ContinueAfterRewards();
                    yield return null;
                }
                if (retry) { yield return null; continue; }
                Require(run.Battle.Allies.Count == 4 && run.Battle.Allies[2].SourceDefinition.contentId == "draft_ally_3",
                    "Action fixture did not reach the required third-member template through recruitment.");
                while (run.Progress.stage == RunStage.Map)
                {
                    List<RunMapNode> choices = run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId);
                    RunMapNode suitable = choices.Find(node => node.enemySpawns.Count >= 2);
                    if (suitable != null)
                    {
                        Require(run.EnterNode(suitable.id), "Action fixture could not enter a multi-enemy encounter.");
                        yield return null;
                        yield break;
                    }
                    EnterNext(run); BattlePresentationChecks.StartRuleFixture(run.Battle); WinBattle(run.Battle);
                    run.SkipEquipment(); run.SkipSkill(); run.ContinueAfterRewards();
                }
                yield return null;
            }
            throw new InvalidOperationException("RunVerification: Could not reach a suitable earned-party action fixture.");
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
                !ReadField<Text>(run.BattleView.InfoPanel, "unitNameText").gameObject.activeInHierarchy,
                operation + ": selected actor and displayed character page differ.");
            RequireBlessingInspection(run, actor, operation);
            if (run.Battle.Phase == BattlePhase.PlayerTurn)
                Require(ReadField<Image>(FindCharacter(run, actor), "borderImage").enabled &&
                    !ReadField<Image>(FindCharacter(run, recipient), "borderImage").enabled,
                    operation + ": selection highlight moved from the caster to its recipient.");
        }

        private static void RequireBlessingInspection(RunController run, BattleUnitState actor, string operation)
        {
            Button oldSlot = ReadField<Button>(run.View, "equippedSkillButton");
            Require(oldSlot != null && !oldSlot.gameObject.activeSelf,
                operation + ": redundant lower-left blessing slot is still visible.");
            Require(actor.EquippedSkill != null && ReferenceEquals(run.BattleView.InfoPanel.InspectedAlly, actor),
                operation + ": blessing inspection lost the acting character.");
            run.BattleView.InfoPanel.CloseTooltip();
            BattleActionKind action = actor.EquippedSkill.triggers[0].action;
            run.BattleView.InfoPanel.PreviewAction(action, run.View, new Vector2(Screen.width / 2, Screen.height / 2));
            BookTooltipView tooltip = run.BattleView.InfoPanel.Tooltip;
            Require(tooltip.IsVisible && ReadField<Text>(tooltip, "bodyText").text.Contains(actor.EquippedSkill.displayName),
                operation + ": operation hover does not describe the acting character's blessing.");
            run.BattleView.InfoPanel.CloseTooltip();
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
            BattlePresentationChecks.CompleteRuleFixture(battle);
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
                        if (battle.Phase == BattlePhase.Victory)
                        { BattlePresentationChecks.CompleteRuleFixture(battle); return; }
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
            BattlePresentationChecks.CompleteRuleFixture(battle);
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
            foreach (EquipmentDefinition item in run.Chapter.rewardEquipment)
                if (item != null && (int)item.rarity + 1 == run.Chapter.rewardTiers[0]) equipment.Add(item.contentId);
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
                    for (int i = 0; i < run.Battle.Allies.Count; i++)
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
                if (run.Battle.Backpack.TryFindSpace(candidate, false, out _, out _)) return index;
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
            BattleView battleView = button == null ? null : button.GetComponentInParent<BattleView>();
            if (battleView != null) yield return BattlePresentationChecks.WaitForPresentation(battleView);
            // Dynamic nodes and newly shown recipient panels need real Canvas render/rebuild frames.
            // Editor Null-graphics screenshots yield immediately, so captures cannot provide this delay.
            int createdFrame = Time.frameCount;
            yield return null;
            yield return null;
            Require(Time.frameCount > createdFrame, operation + ": UI verification did not advance a real frame.");
            VerifyButtonRaycast(button, report, operation);
            button.onClick.Invoke();
            yield return null;
            if (battleView != null) yield return BattlePresentationChecks.WaitForPresentation(battleView);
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

        internal static IEnumerator Capture(BattleVerificationReport report, string reportPath, string name, Canvas captureCanvas = null)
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
            Canvas canvas = captureCanvas != null ? captureCanvas : FindObjectOfType<RunController>().BattleView.GetComponent<Canvas>();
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
