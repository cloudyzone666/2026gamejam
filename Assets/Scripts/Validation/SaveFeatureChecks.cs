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
using UnityEngine.UI;

namespace CardCards.Validation
{
    /// <summary>Opt-in integration checks; every file operation is confined to the explicitly isolated run directory.</summary>
    public static class SaveFeatureChecks
    {
        public static IEnumerator Run(RunController run, BattleVerificationReport report, string reportPath)
        {
            RequireIsolated(run);
            Require(run.IsAtTitle && run.Progress == null && !run.CanContinue && !File.Exists(run.SavePath),
                "A fresh launch must show the title without creating or continuing an adventure.");
            Require(run.SaveMenu != null && run.SaveMenu.transform.IsChildOf(run.BattleView.transform),
                "The save menu is not wired under the real battle Canvas.");
            Require(!MenuButton(run, "ContinueRun").interactable, "Continue must be disabled when no save exists.");
            yield return Capture(report, reportPath, "Save-01-empty-title");

            yield return Click(run, "NewRun", report);
            yield return Click(run, "ConfirmNewRun", report);
            Require(!run.IsAtTitle && !run.IsPaused && run.Progress != null && run.Progress.stage == RunStage.Map &&
                File.Exists(run.SavePath) && !run.HasPendingSave, "The actual new-adventure controls did not create a saved map.");
            string firstId = run.Progress.runId;
            string map = JsonUtility.ToJson(run.Progress.map);
            string party = JsonUtility.ToJson(run.CaptureParty());
            Require(!string.IsNullOrWhiteSpace(run.SaveSummary), "A saved adventure has no player-facing summary.");

            run.OpenPauseMenu();
            Require(run.IsPaused && run.Battle.IsSuspended, "Opening the pause menu did not suspend battle input and advancement.");
            yield return Capture(report, reportPath, "Save-02-pause");
            yield return Click(run, "SaveAndReturn", report);
            Require(run.IsAtTitle && run.CanContinue, "Saving and returning did not expose the saved adventure on the title.");
            string unchangedSave = File.ReadAllText(run.SavePath);
            yield return Click(run, "NewRun", report);
            yield return Capture(report, reportPath, "Save-03-replace-confirmation");
            yield return Click(run, "CancelNewRun", report);
            Require(run.IsAtTitle && File.ReadAllText(run.SavePath) == unchangedSave,
                "Cancelling replacement changed the existing adventure file.");
            yield return Click(run, "ContinueRun", report);
            Require(!run.IsAtTitle && !run.IsPaused && run.Progress.runId == firstId &&
                JsonUtility.ToJson(run.Progress.map) == map && JsonUtility.ToJson(run.CaptureParty()) == party,
                "The real continue control did not restore the exact saved map and party.");
            run.OpenPauseMenu();
            yield return Click(run, "SaveAndReturn", report);
            yield return Capture(report, reportPath, "Save-04-saved-title");
            yield return Click(run, "NewRun", report);
            yield return Click(run, "ConfirmNewRun", report);
            Require(!run.IsAtTitle && run.Progress.runId != firstId && run.Progress.completedNodeIds.Count == 0 &&
                run.Progress.stage == RunStage.Map && !run.HasPendingSave,
                "Confirmed replacement failed to create a separate, saved adventure.");
            report.checks.Add("Save UI: fresh title creates no run; disabled empty Continue; actual new/confirm/cancel, pause/save-return and continue buttons; exact map/party restore and deliberate single-slot replacement");

            // Force an actual file-sharing failure at the temporary writer, retaining the good primary and backup.
            string protectedId = run.Progress.runId;
            string protectedParty = JsonUtility.ToJson(run.CaptureParty());
            string protectedMap = JsonUtility.ToJson(run.Progress.map);
            string protectedFile = File.ReadAllText(run.SavePath);
            using (var lockedWriter = LockTemporarySave(run))
            {
                run.StartNewRun(818);
                Require(run.Progress.runId == protectedId && JsonUtility.ToJson(run.CaptureParty()) == protectedParty &&
                    JsonUtility.ToJson(run.Progress.map) == protectedMap && File.ReadAllText(run.SavePath) == protectedFile,
                    "A failed replacement discarded the current adventure or its last valid disk save.");
            }
            report.checks.Add("Failed new-adventure write: an exclusive temporary-file lock preserves the live run ID, map, party and last valid primary");

            run.StartNewRun(109);
            EnterNext(run);
            run.Battle.Allies[0].ApplyDamage(3);
            string checkpoint = JsonUtility.ToJson(run.CaptureParty());
            map = JsonUtility.ToJson(run.Progress.map);
            run.Battle.StartBattle();
            Require(run.Progress.stage == RunStage.Battle, "The checkpoint fixture could not start its encounter.");
            run.Battle.Allies[0].ApplyDamage(3);
            Require(JsonUtility.ToJson(run.CaptureParty()) != checkpoint, "The interrupted battle fixture did not change live resources.");
            run.OpenPauseMenu();
            yield return Click(run, "SaveAndReturn", report);
            yield return Click(run, "ContinueRun", report);
            Require(run.Progress.stage == RunStage.Preparation && run.Battle.Phase == BattlePhase.Preparation &&
                JsonUtility.ToJson(run.CaptureParty()) == checkpoint && JsonUtility.ToJson(run.Progress.map) == map,
                "Leaving an active battle failed to restore exactly its pre-battle party and route.");
            report.checks.Add("Interrupted encounter: actual save-return/continue controls restore pre-battle health, shield, equipment, skills, identities and the same map instead of the damaged live battle state");

            float previousDelay = Read<float>(run.Battle, "enemyActionDelay");
            Write(run.Battle, "enemyActionDelay", .08f);
            try
            {
                yield return VerifyPausedEnemyTurn(run, report);
                // These are flow fixtures, matching the existing suite: reducing enemies does not validate balance.
                FinishBattle(run.Battle);
                Require(run.Progress.stage == RunStage.Rewards, "The save-failure fixture did not reach real victory rewards.");
                int choice = FindEquipmentThatFits(run);
                Require(choice >= 0, "No equipment reward fits the save-failure fixture's backpack.");
                int count = run.Battle.Backpack.Placements.Count;
                string rewardsBeforeClaim = JsonUtility.ToJson(run.Progress.rewards);
                using (var lockedWriter = LockTemporarySave(run))
                {
                    Require(!run.ClaimEquipment(choice), "The equipment claim reported durable success while its save writer was locked.");
                    Require(run.HasPendingSave && run.Progress.rewards.equipmentResolved &&
                        run.Battle.Backpack.Placements.Count == count + 1 &&
                        JsonUtility.ToJson(run.Progress.rewards) != rewardsBeforeClaim,
                        "A failed reward write did not retain the complete in-memory claim for retry.");
                    string committedParty = JsonUtility.ToJson(run.CaptureParty());
                    string committedRewards = JsonUtility.ToJson(run.Progress.rewards);
                    Require(!run.ClaimEquipment(choice), "A pending reward save allowed duplicate equipment.");
                    run.SkipSkill();
                    run.ContinueAfterRewards();
                    Require(run.Progress.stage == RunStage.Rewards && !run.SaveAndReturnToTitle() && !run.IsAtTitle &&
                        !run.ContinueRun() && !run.RetrySave() && run.HasPendingSave &&
                        JsonUtility.ToJson(run.CaptureParty()) == committedParty &&
                        JsonUtility.ToJson(run.Progress.rewards) == committedRewards,
                        "A locked save allowed leaving the reward transaction, additional reward changes or false retry success.");
                }
                Require(run.RetrySave() && !run.HasPendingSave && run.Battle.Backpack.Placements.Count == count + 1 &&
                    !run.ClaimEquipment(choice), "Retry did not save the original claim exactly once.");
                if (run.IsPaused) run.ClosePauseMenu();
                string savedRewards = JsonUtility.ToJson(run.Progress.rewards);
                string savedParty = JsonUtility.ToJson(run.CaptureParty());
                Require(run.SaveAndReturnToTitle() && run.ContinueRun() &&
                    JsonUtility.ToJson(run.Progress.rewards) == savedRewards &&
                    JsonUtility.ToJson(run.CaptureParty()) == savedParty &&
                    run.Battle.Backpack.Placements.Count == count + 1 && !run.ClaimEquipment(choice),
                    "A fresh load lost the claimed flag, rerolled candidates or repeated the equipment grant.");
                run.SkipSkill();
                run.ContinueAfterRewards();
                Require(run.Progress.stage == RunStage.Map && !run.HasPendingSave,
                    "Resolving the remaining reward did not release normal progression after retry.");
                report.checks.Add("Exclusive temporary-file lock: reward grant and claimed flag remain one transaction; failed writes block further rewards, next stage and exit; retry and reload preserve exactly one equipment instance and unchanged candidates");

                yield return PrepareTerminalForColdStart(run, report);
                var reader = new RunSaveService(RunVerification.RequireIsolatedSaveDirectory());
                Require(reader.TryLoad(out RunProgress ended, out _) && ended.stage == RunStage.Lost &&
                    !run.CanContinue && !run.ContinueRun(),
                    "A fresh save reader or the title continue action resurrected a defeated adventure.");
                report.checks.Add("Defeat persists a terminal adventure; returning to title retains its summary and disables continuation; a fresh file reader restores Lost");
            }
            finally { Write(run.Battle, "enemyActionDelay", previousDelay); }
            run.StartNewRun(321);
            Require(run.Progress.stage == RunStage.Map && !run.IsAtTitle && !run.HasPendingSave,
                "Save feature checks did not leave a normal new adventure for the full regression suite.");
        }

        public static IEnumerator VerifyTerminalColdStart(RunController run, BattleVerificationReport report)
        {
            RequireIsolated(run);
            Require(run.IsAtTitle && run.Progress == null && !run.CanContinue && run.SaveMenu != null,
                "A process cold start automatically restored or made an ended adventure continuable.");
            Require(!MenuButton(run, "ContinueRun").interactable && !run.ContinueRun(),
                "The cold-start title permits continuing the terminal save.");
            var reader = new RunSaveService(RunVerification.RequireIsolatedSaveDirectory());
            Require(reader.TryLoad(out RunProgress ended, out string message) &&
                (ended.stage == RunStage.Lost || ended.stage == RunStage.Won),
                "Cold-start verification requires a readable terminal save: " + message);
            Require(!string.IsNullOrWhiteSpace(run.SaveSummary), "The cold-start title lost the terminal adventure summary.");
            report.checks.Add("Separate-process cold launch: title appears without a live run; persisted Lost/Won summary remains available; Continue button and ContinueRun both refuse the ended adventure");
            yield return null;
        }

        public static IEnumerator PrepareTerminalForColdStart(RunController run, BattleVerificationReport report)
        {
            RequireIsolated(run);
            run.StartNewRun(109);
            EnterNext(run);
            BattleUnitState survivor = run.Battle.Allies[0];
            survivor.ApplyDamage(survivor.CurrentHealth + survivor.CurrentArmor - 1);
            run.Battle.StartBattle();
            yield return BattlePresentationChecks.WaitForPresentation(run.BattleView);
            run.Battle.EndPlayerTurn();
            float deadline = Time.realtimeSinceStartup + 15f;
            while (run.Progress.stage == RunStage.Battle)
            {
                Require(Time.realtimeSinceStartup < deadline, "The terminal-save enemy defeat fixture timed out.");
                if (run.Battle.Phase == BattlePhase.PlayerTurn) run.Battle.EndPlayerTurn();
                yield return null;
            }
            Require(run.Progress.stage == RunStage.Lost && run.Battle.Phase == BattlePhase.Defeat &&
                File.Exists(run.SavePath) && !run.HasPendingSave && !run.CanContinue,
                "Actual enemy defeat did not commit an uncontinuable terminal save.");
            Require(run.SaveAndReturnToTitle() && run.IsAtTitle && !run.CanContinue,
                "An ended adventure could not safely return to its noncontinuable title.");
            report.checks.Add("Prepared an actual enemy-turn Lost save in the isolated directory for the separate-process cold-start check");
        }

        private static IEnumerator VerifyPausedEnemyTurn(RunController run, BattleVerificationReport report)
        {
            BattleController battle = run.Battle;
            battle.Allies[0].RestorePersistentState(battle.Allies[0].MaxHealth, battle.Allies[0].MaxArmor,
                false, false, battle.Allies[0].EquippedSkill);
            battle.StartBattle();
            yield return BattlePresentationChecks.WaitForPresentation(run.BattleView);
            battle.EndPlayerTurn();
            float deadline = Time.realtimeSinceStartup + 5f;
            while (battle.ActiveEnemy == null)
            {
                Require(Time.realtimeSinceStartup < deadline && battle.Phase == BattlePhase.EnemyTurn,
                    "The pause fixture never reached an active enemy wind-up.");
                yield return null;
            }
            int turn = battle.TurnNumber;
            int expectedResource = battle.Allies[0].CurrentHealth + battle.Allies[0].CurrentArmor;
            var expectedArmor = new List<int>();
            foreach (BattleUnitState enemy in battle.Enemies)
            {
                expectedArmor.Add(enemy.CurrentArmor + (enemy.NextIntentKind == EnemyIntentKind.Defend ? enemy.NextIntentAmount : 0));
                if (enemy.NextIntentKind == EnemyIntentKind.Attack && battle.CanReach(enemy, battle.Allies[0]))
                    expectedResource -= enemy.NextIntentAmount;
            }
            Require(expectedResource > 0, "The pause fixture requires the opening party to survive one enemy turn.");
            run.OpenPauseMenu();
            string frozenParty = JsonUtility.ToJson(run.CaptureParty());
            string frozenEnemies = EnemyState(battle);
            yield return new WaitForSecondsRealtime(.25f);
            Require(run.IsPaused && battle.IsSuspended && battle.Phase == BattlePhase.EnemyTurn &&
                JsonUtility.ToJson(run.CaptureParty()) == frozenParty && EnemyState(battle) == frozenEnemies,
                "Enemy damage, defenses or random intent progression continued while paused.");
            // A modal menu must also protect controller entry points, not just cover their buttons.
            battle.EndPlayerTurn();
            battle.StartBattle();
            Require(battle.Phase == BattlePhase.EnemyTurn && battle.TurnNumber == turn,
                "Paused controller entry points changed the battle phase.");
            yield return Click(run, "ResumeGame", report);
            Require(!run.IsPaused && !battle.IsSuspended, "The actual Resume button failed to resume the enemy turn.");
            deadline = Time.realtimeSinceStartup + 5f;
            while (battle.Phase == BattlePhase.EnemyTurn)
            {
                Require(Time.realtimeSinceStartup < deadline, "The resumed enemy turn stalled.");
                yield return null;
            }
            Require(battle.Phase == BattlePhase.PlayerTurn && battle.TurnNumber == turn + 1 &&
                battle.Allies[0].CurrentHealth + battle.Allies[0].CurrentArmor == expectedResource,
                "Resuming the enemy turn skipped or repeated incoming damage or player-turn advancement.");
            int commits = 0;
            foreach (string line in battle.RecentLogs)
                if (line.Contains("造成 ") || line.Contains("防御，获得 ") || line.Contains("跳过行动")) commits++;
            Require(commits == battle.Enemies.Count, "Paused/resumed enemies did not each commit exactly one action log.");
            for (int i = 0; i < battle.Enemies.Count; i++)
                Require(battle.Enemies[i].CurrentArmor == expectedArmor[i],
                    "Resuming repeated or skipped an enemy defense action.");
            report.checks.Add("Real enemy wind-up pause: 0.25 realtime seconds leave party resources, enemy shields and random intents frozen; actual Resume button completes exactly one action per enemy and one new player turn");
        }

        private static string EnemyState(BattleController battle)
        {
            string state = string.Empty;
            foreach (BattleUnitState enemy in battle.Enemies)
                state += enemy.CurrentHealth + ":" + enemy.CurrentArmor + ":" + enemy.NextIntentKind + ":" +
                    Read<uint>(enemy, "enemyIntentState") + ";";
            return state;
        }

        private static FileStream LockTemporarySave(RunController run)
        {
            RequireIsolated(run);
            return new FileStream(run.SavePath + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        private static void RequireIsolated(RunController run)
        {
            Require(run != null && Path.GetDirectoryName(Path.GetFullPath(run.SavePath)) ==
                RunVerification.RequireIsolatedSaveDirectory(), "Save fixture is not using the explicit isolated directory.");
        }

        private static void EnterNext(RunController run)
        {
            List<RunMapNode> available = run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId);
            Require(run.Progress.stage == RunStage.Map && available.Count > 0 && run.EnterNode(available[0].id),
                "The fixture could not enter a connected encounter.");
        }

        private static int FindEquipmentThatFits(RunController run)
        {
            for (int i = 0; i < run.Progress.rewards.equipmentOptions.Count; i++)
            {
                EquipmentDefinition item = run.Chapter.FindEquipment(run.Progress.rewards.equipmentOptions[i]);
                if (item != null && run.Battle.Backpack.TryFindSpace(new EquipmentInstance(item), false, out _, out _)) return i;
            }
            return -1;
        }

        private static void FinishBattle(BattleController battle)
        {
            BattlePresentationChecks.CompleteRuleFixture(battle);
            Require(battle.Phase == BattlePhase.PlayerTurn, "Victory fixture requires a player turn.");
            BattleUnitState last = null;
            foreach (BattleUnitState enemy in battle.Enemies)
            {
                if (last == null) { last = enemy; enemy.ApplyDamage(enemy.CurrentHealth + enemy.CurrentArmor - 1); }
                else enemy.ApplyDamage(enemy.CurrentHealth + enemy.CurrentArmor);
            }
            foreach (BattleUnitState actor in battle.Allies)
            {
                if (!actor.IsAlive) continue;
                battle.SelectAlly(actor);
                foreach (BattleActionKind kind in new[] { BattleActionKind.Standby, BattleActionKind.Rotate, BattleActionKind.Flip })
                {
                    if (!battle.CanBeginAction(kind, out _)) continue;
                    bool damage = false;
                    foreach (BattleEffectStep effect in BattleActionResolver.BuildPlan(actor, kind).Steps)
                        if (effect.Kind == EffectKind.Damage && effect.Value > 0 &&
                            (effect.Target == EffectTarget.EnemyAll || effect.Target == EffectTarget.EnemySingle)) damage = true;
                    if (!damage || !battle.BeginAction(kind)) continue;
                    for (int i = 0; i < 16 && battle.Phase == BattlePhase.SelectingTarget; i++)
                    {
                        BattleUnitState target = null;
                        IReadOnlyList<BattleUnitState> team = battle.PendingTargetRule == EffectTarget.AllySingle ? battle.Allies : battle.Enemies;
                        foreach (BattleUnitState candidate in team) if (battle.CanTarget(candidate)) { target = candidate; break; }
                        Require(target != null, "The victory fixture could not select a legal target.");
                        battle.SelectTarget(target);
                    }
                    if (battle.Phase == BattlePhase.Victory)
                    { BattlePresentationChecks.CompleteRuleFixture(battle); return; }
                }
            }
            Require(false, "No real authored action settled the final one-HP enemy.");
        }

        private static Button MenuButton(RunController run, string name)
        {
            foreach (Button candidate in run.SaveMenu.GetComponentsInChildren<Button>(true))
                if (candidate.name == name) return candidate;
            throw new InvalidOperationException("SaveFeatureChecks: missing menu button " + name);
        }

        private static IEnumerator Click(RunController run, string name, BattleVerificationReport report)
        {
            yield return null;
            yield return null;
            Button button = MenuButton(run, name);
            Require(button.gameObject.activeInHierarchy && button.IsInteractable(), "Menu button is not available: " + name);
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            Canvas canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            string top = hits.Count == 0 ? "none" : hits[0].gameObject.name;
            report.inputDiagnostics.Add("Save UI raycast + actual listener: " + name + ", center=" + point + ", top=" + top +
                ", physicalMouseInjected=false");
            Require(hits.Count > 0 && (hits[0].gameObject == button.gameObject || hits[0].gameObject.transform.IsChildOf(button.transform)),
                "Menu button is blocked at its center: " + name + " by " + top);
            button.onClick.Invoke();
            yield return null;
        }

        private static IEnumerator Capture(BattleVerificationReport report, string path, string name)
        {
            return RunVerification.Capture(report, path, name);
        }

        private static T Read<T>(object owner, string field)
        {
            FieldInfo info = owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Require(info != null, "Missing fixture field: " + field);
            return (T)info.GetValue(owner);
        }

        private static void Write(object owner, string field, object value)
        {
            FieldInfo info = owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Require(info != null, "Missing fixture field: " + field);
            info.SetValue(owner, value);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("SaveFeatureChecks: " + message);
        }
    }
}
#endif
