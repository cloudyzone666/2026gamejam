#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using CardCards.Battle;
using CardCards.Run;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CardCards.Validation
{
    /// <summary>Real presentation timing checks; rule fixture helpers finish only the current animation.</summary>
    public static class BattlePresentationChecks
    {
        public static void StartRuleFixture(BattleController battle)
        {
            battle.StartBattle();
            CompleteRuleFixture(battle);
        }

        public static void CompleteRuleFixture(BattleController battle)
        {
            // An explicit, one-shot fixture operation. Future transitions still play normally.
            BattleView view = Read<BattleView>(battle, "view");
            if (view != null) view.CompletePresentationForVerification();
        }

        public static IEnumerator WaitForPresentation(BattleView view)
        {
            float deadline = Time.realtimeSinceStartup + 8f;
            while (view.IsTransitionPlaying)
            {
                Require(Time.realtimeSinceStartup < deadline, "Presentation did not complete within eight seconds.");
                yield return null;
            }
        }

        public static void VerifyTooltipAvoidance(BookTooltipView tooltip, string operation)
        {
            Canvas.ForceUpdateCanvases();
            Require(tooltip.IsVisible && tooltip.IsAvoidingSource,
                operation + ": character details have no visible source avoidance bounds.");
            Require(tooltip.TryGetScreenRect(out Rect panel), operation + ": details bounds are unavailable.");
            Require(tooltip.TryGetAvoidedScreenRect(out Rect source), operation + ": source card bounds are unavailable.");
            Require(!panel.Overlaps(source), operation + ": character details overlap their source card: " + panel + " / " + source);
            Require(panel.xMin >= -1f && panel.yMin >= -1f && panel.xMax <= Screen.width + 1f && panel.yMax <= Screen.height + 1f,
                operation + ": character details extend outside the screen: " + panel);
        }

        public static IEnumerator Run(RunController run, BattleVerificationReport report, string reportPath)
        {
            Require(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(run.SavePath)) ==
                RunVerification.RequireIsolatedSaveDirectory(), "Presentation checks require the isolated run save.");
            BattleController battle = run.Battle;
            BattleView view = run.BattleView;
            int completedResults = 0;
            Action onResult = () => completedResults++;
            view.ResultPresentationComplete += onResult;
            try
            {
                FreshEncounter(run, 109);
                yield return VerifyCharacterTooltips(run, report, reportPath);
                battle.StartBattle();
                Require(battle.Phase == BattlePhase.PlayerTurn && view.IsTransitionPlaying && !view.IsResultPresentationPlaying,
                    "Starting battle did not play a player-turn banner.");
                Require(BannerTitle(view) == "我方回合", "The opening banner has the wrong player-turn label.");
                Require(!Read<Button>(view, "endTurnButton").IsInteractable() && !battle.CanModifyEquipment,
                    "The player-turn banner did not lock the end-turn button and equipment.");
                view.InfoPanel.PreviewCharacter(battle.Allies[0], view, Vector2.zero);
                view.InfoPanel.PreviewEnemy(battle.Enemies[0], view, Vector2.zero);
                view.InfoPanel.PreviewAction(BattleActionKind.Standby, view, Vector2.zero);
                view.InfoPanel.InspectUnit(battle.Allies[0]);
                Require(!view.InfoPanel.Tooltip.IsVisible, "Character, enemy or action details opened over the turn banner.");
                battle.SelectAlly(battle.Allies[0]);
                Require(!battle.BeginAction(BattleActionKind.Standby), "An action was accepted during the player-turn banner.");
                battle.EndPlayerTurn();
                Require(battle.Phase == BattlePhase.PlayerTurn, "The opening banner accepted end-turn input.");
                yield return new WaitForSecondsRealtime(.12f);
                CanvasGroup banner = BannerGroup(view);
                RectTransform band = Read<RectTransform>(Transition(view), "band");
                float frozenAlpha = banner.alpha;
                Vector3 frozenScale = band.localScale;
                run.OpenPauseMenu();
                yield return new WaitForSecondsRealtime(.25f);
                Require(run.IsPaused && view.IsTransitionPlaying && Mathf.Approximately(banner.alpha, frozenAlpha) &&
                    band.localScale == frozenScale, "Pausing did not freeze the current banner animation.");
                run.ClosePauseMenu();
                yield return RunVerification.Capture(report, reportPath, "Presentation-01-player-turn");
                yield return WaitForPresentation(view);
                for (int i = 0; i < 3; i++) { view.Refresh(); run.View.Refresh(); yield return null; }
                Require(!view.IsTransitionPlaying, "Refreshing the current phase replayed its banner.");
                battle.SelectAlly(battle.Allies[0]);
                Require(battle.CanBeginAction(BattleActionKind.Standby, out _), "Player controls did not unlock after the banner.");
                report.checks.Add("Real player-turn banner: exact Chinese label, action/end-turn/equipment lock, pause freezes animation, normal completion unlocks, same-phase refresh does not replay");

                string enemiesBefore = EnemyState(battle);
                string partyBefore = JsonUtility.ToJson(run.CaptureParty());
                battle.EndPlayerTurn();
                Require(battle.Phase == BattlePhase.EnemyTurn && view.IsTransitionPlaying && BannerTitle(view) == "敌方回合",
                    "Ending the player turn did not show the enemy-turn banner.");
                yield return new WaitForSecondsRealtime(.12f);
                Require(battle.ActiveEnemy == null && EnemyState(battle) == enemiesBefore &&
                    JsonUtility.ToJson(run.CaptureParty()) == partyBefore,
                    "Enemy AI changed resources or intents before the enemy-turn banner completed.");
                yield return RunVerification.Capture(report, reportPath, "Presentation-02-enemy-turn");
                float deadline = Time.realtimeSinceStartup + 8f;
                while (battle.Phase == BattlePhase.EnemyTurn)
                {
                    Require(Time.realtimeSinceStartup < deadline, "Enemy AI stalled after the banner.");
                    yield return null;
                }
                Require(battle.Phase == BattlePhase.PlayerTurn && view.IsTransitionPlaying && BannerTitle(view) == "我方回合",
                    "The next player turn did not show its own banner.");
                yield return WaitForPresentation(view);
                report.checks.Add("Real enemy-turn banner appears before AI wind-up/damage/intent changes; AI completes once and the next player-turn banner plays");

                yield return VerifyIndividualEnemyFade(run, report, reportPath);
                completedResults = 0;

                FreshEncounter(run, 109);
                battle.StartBattle();
                yield return WaitForPresentation(view);
                PrepareVictory(battle);
                Require(battle.Phase == BattlePhase.Victory && view.IsResultPresentationPlaying && BannerTitle(view) == "战斗胜利",
                    "Victory did not start the result banner immediately.");
                Require(run.Progress.stage == RunStage.Rewards && !run.HasPendingSave && !run.View.RewardsVisible &&
                    !run.View.RecruitmentVisible && !Read<GameObject>(run.View, "endingPanel").activeSelf,
                    "Victory rewards were not committed immediately and visually deferred.");
                var saves = new RunSaveService(RunVerification.RequireIsolatedSaveDirectory());
                Require(saves.TryLoad(out RunProgress saved, out _) && saved.stage == RunStage.Rewards &&
                    saved.completedNodeIds.Count == 1 && JsonUtility.ToJson(saved.rewards) == JsonUtility.ToJson(run.Progress.rewards),
                    "Victory presentation delayed or changed the durable reward save.");
                string rewardsBefore = JsonUtility.ToJson(run.Progress.rewards);
                Require(!run.ClaimEquipment(0), "Equipment could be claimed while the victory presentation was active.");
                run.SkipEquipment(); run.SkipSkill(); run.ContinueAfterRewards();
                Require(run.Progress.stage == RunStage.Rewards && JsonUtility.ToJson(run.Progress.rewards) == rewardsBefore,
                    "Victory presentation allowed hidden reward mutation or progression.");
                var retainedCards = new List<CharacterCardView>(Read<List<CharacterCardView>>(view, "resultCards"));
                Require(retainedCards.Count > 0, "Victory removed every monster card before the dissolve.");
                Require(Mathf.Approximately(CardAlpha(retainedCards[0]), 1f), "Monsters faded before the victory banner.");
                yield return new WaitForSecondsRealtime(.22f);
                Require(BannerGroup(view).alpha > .9f, "The victory banner did not become fully visible before capture.");
                yield return RunVerification.Capture(report, reportPath, "Presentation-03-victory-banner");
                deadline = Time.realtimeSinceStartup + 5f;
                while (CardAlpha(retainedCards[0]) > .55f)
                {
                    Require(view.IsResultPresentationPlaying && !run.View.RewardsVisible && Time.realtimeSinceStartup < deadline,
                        "Victory did not progress from its banner into a visible monster dissolve.");
                    yield return null;
                }
                Require(CardAlpha(retainedCards[0]) > 0f, "Monster cards disappeared without an intermediate fade.");
                run.OpenPauseMenu();
                float frozenCardAlpha = CardAlpha(retainedCards[0]);
                yield return new WaitForSecondsRealtime(.25f);
                Require(view.IsResultPresentationPlaying && Mathf.Approximately(CardAlpha(retainedCards[0]), frozenCardAlpha) &&
                    !run.View.RewardsVisible, "Pause did not freeze the monster dissolve and hidden rewards.");
                run.ClosePauseMenu();
                yield return RunVerification.Capture(report, reportPath, "Presentation-04-monster-dissolve");
                yield return WaitForPresentation(view);
                Require(run.View.RewardsVisible && completedResults == 1, "Rewards did not appear exactly once after the dissolve.");
                foreach (CharacterCardView card in retainedCards)
                    Require(!card.gameObject.activeSelf, "A dissolved monster card remained visible after rewards opened.");
                view.Refresh(); run.View.Refresh();
                Require(!view.IsTransitionPlaying && completedResults == 1, "Settlement refresh replayed or repeated the victory result.");
                yield return RunVerification.Capture(report, reportPath, "Presentation-05-deferred-rewards");
                report.checks.Add("Real victory order: durable Rewards save and fixed choices immediately; hidden/locked rewards during victory banner then gradual monster fade; pause freezes fade; one result callback reveals rewards and hides monsters");

                Require(run.Resume(), "Could not resume the durable Rewards save.");
                yield return null;
                Require(run.Progress.stage == RunStage.Rewards && run.View.RewardsVisible &&
                    JsonUtility.ToJson(run.Progress.rewards) == rewardsBefore &&
                    !view.IsTransitionPlaying && completedResults == 1,
                    "Rewards resume changed choices, hid rewards or replayed the completed result.");
                foreach (CharacterCardView card in view.GetComponentsInChildren<CharacterCardView>(true))
                    Require(card.Unit == null || !card.Unit.IsEnemy || !card.gameObject.activeSelf,
                        "Resuming Rewards restored a visible monster card behind settlement.");
                report.checks.Add("Real Rewards resume preserves fixed choices and the visible settlement, keeps all monster views hidden, and never replays or repeats its completed result");

                // Starting a new adventure while a result is playing must cancel its pending callback.
                FreshEncounter(run, 109);
                battle.StartBattle();
                yield return WaitForPresentation(view);
                PrepareVictory(battle);
                Require(view.IsResultPresentationPlaying, "Cancellation fixture did not start a real victory presentation.");
                run.StartNewRun(110);
                Require(!view.IsTransitionPlaying && run.Progress.stage == RunStage.Map && completedResults == 1,
                    "New adventure did not synchronously cancel the old result.");
                yield return new WaitForSecondsRealtime(2.2f);
                Require(!view.IsTransitionPlaying && run.Progress.stage == RunStage.Map && !run.View.RewardsVisible &&
                    completedResults == 1, "An old victory callback resurfaced rewards in the new adventure.");
                report.checks.Add("Rapid new-adventure replacement cancels the old result, restores presentation state and prevents stale reward/callback effects");

                FreshEncounter(run, 109);
                BattleUnitState survivor = battle.Allies[0];
                survivor.ApplyDamage(survivor.CurrentArmor + survivor.CurrentHealth - 1);
                battle.StartBattle();
                yield return WaitForPresentation(view);
                battle.EndPlayerTurn();
                deadline = Time.realtimeSinceStartup + 12f;
                while (battle.Phase != BattlePhase.Defeat)
                {
                    Require(Time.realtimeSinceStartup < deadline, "Real enemy defeat did not finish.");
                    if (battle.Phase == BattlePhase.PlayerTurn && !view.IsTransitionPlaying) battle.EndPlayerTurn();
                    yield return null;
                }
                Require(view.IsResultPresentationPlaying && BannerTitle(view) == "战斗失败" && run.Progress.stage == RunStage.Lost &&
                    !Read<GameObject>(run.View, "endingPanel").activeSelf,
                    "Defeat did not commit Lost immediately while showing its result banner before the ending.");
                Require(saves.TryLoad(out saved, out _) && saved.stage == RunStage.Lost && !run.CanContinue,
                    "The defeat banner delayed the terminal save.");
                yield return new WaitForSecondsRealtime(.22f);
                Require(BannerGroup(view).alpha > .9f, "The defeat banner did not become fully visible before capture.");
                yield return RunVerification.Capture(report, reportPath, "Presentation-06-defeat-banner");
                yield return WaitForPresentation(view);
                Require(Read<GameObject>(run.View, "endingPanel").activeSelf && completedResults == 2,
                    "The defeat ending did not appear after exactly one banner completion.");
                report.checks.Add("Real enemy defeat commits terminal Lost immediately, shows 战斗失败 first, then reveals the ending after one result callback");
            }
            finally
            {
                view.ResultPresentationComplete -= onResult;
                if (run.IsPaused) run.ClosePauseMenu();
                run.StartNewRun(321);
            }
        }

        private static void FreshEncounter(RunController run, int seed)
        {
            run.StartNewRun(seed);
            Require(run.Progress.ChoosingStartingBlessing && run.Progress.startingBlessingOptions.Count > 0 &&
                run.ClaimSkill(run.Progress.startingBlessingOptions[0], 0),
                "Could not resolve the mandatory starting blessing before the presentation encounter.");
            List<RunMapNode> nodes = run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId);
            Require(run.Progress.stage == RunStage.Map && nodes.Count > 0 && run.EnterNode(nodes[0].id),
                "Could not prepare the presentation encounter.");
        }

        public static IEnumerator VerifyIndividualEnemyFade(RunController run, BattleVerificationReport report, string path)
        {
            CharacterCardView defeated = PrepareIndividualDeathFixture(run);
            BattleView view = run.BattleView;
            CharacterCardView neighbour = FindCard(view, run.Battle.Enemies[1]);
            yield return WaitForFormationToSettle(view.EnemyFormation);
            Vector2 neighbourPosition = ((RectTransform)neighbour.transform).anchoredPosition;
            Vector3 neighbourScale = neighbour.transform.localScale;
            Vector2 initialPosition = ((RectTransform)defeated.transform).anchoredPosition;
            DefeatFixtureEnemy(run, defeated.Unit);
            Require(run.Battle.Phase == BattlePhase.PlayerTurn && !view.IsTransitionPlaying &&
                defeated.gameObject.activeSelf && defeated.IsDefeatDissolving && run.Battle.Enemies[1].IsAlive,
                "An ordinary enemy death disappeared immediately or incorrectly started victory.");
            Require(!defeated.GetComponent<CanvasGroup>().blocksRaycasts,
                "The dying enemy still blocks card selection.");
            float initialAlpha = CardAlpha(defeated);
            RequireRootPose(neighbour, neighbourPosition, neighbourScale, "Enemy death start");
            for (int i = 0; i < 3; i++) view.Refresh();
            Require(Mathf.Approximately(CardAlpha(defeated), initialAlpha),
                "Refreshing an ordinary death restarted its fade.");
            RequireRootPose(neighbour, neighbourPosition, neighbourScale, "Enemy death refresh");
            yield return new WaitForSecondsRealtime(.22f);
            Require(CardAlpha(defeated) > 0f && CardAlpha(defeated) < initialAlpha,
                "The ordinary defeated enemy has no intermediate fade.");
            Vector2 raisedPosition = ((RectTransform)defeated.transform).anchoredPosition;
            Vector2 drift = raisedPosition - initialPosition;
            Require(drift.x > 0f && drift.y > 0f && Mathf.Abs(drift.x * 12f - drift.y * 22f) < .5f,
                "A defeated enemy must retain its original (22, 12) diagonal dissolve, distinct from ally deaths.");
            RequireRootPose(neighbour, neighbourPosition, neighbourScale, "Enemy death intermediate frame");
            run.OpenPauseMenu();
            float frozenAlpha = CardAlpha(defeated);
            Vector2 frozenPosition = ((RectTransform)defeated.transform).anchoredPosition;
            yield return new WaitForSecondsRealtime(.25f);
            Require(defeated.IsDefeatDissolving && Mathf.Approximately(CardAlpha(defeated), frozenAlpha) &&
                ((RectTransform)defeated.transform).anchoredPosition == frozenPosition,
                "Pause did not freeze the individual enemy disappearance.");
            RequireRootPose(neighbour, neighbourPosition, neighbourScale, "Enemy death pause");
            run.ClosePauseMenu();
            yield return RunVerification.Capture(report, path, "Presentation-02-individual-monster-dissolve");
            float deadline = Time.realtimeSinceStartup + 3f;
            while (defeated.gameObject.activeSelf)
            {
                Require(Time.realtimeSinceStartup < deadline, "An ordinary defeated enemy never finished fading.");
                RequireRootPose(neighbour, neighbourPosition, neighbourScale, "Enemy death before completion");
                yield return null;
            }
            yield return WaitForCenteredCard(neighbour, "Enemy formation did not compact automatically after its death effect.");
            for (int i = 0; i < 3; i++) view.Refresh();
            Require(!defeated.gameObject.activeSelf && !defeated.IsDefeatDissolving && run.Battle.Enemies[1].IsAlive,
                "Refreshing revived the faded enemy or affected its living neighbour.");

            yield return VerifyConsecutiveEnemyDeaths(run);

            CharacterCardView overlapping = PrepareIndividualDeathFixture(run);
            yield return WaitForFormationToSettle(view.EnemyFormation);
            DefeatFixtureEnemy(run, overlapping.Unit);
            BattleController battle = run.Battle;
            BattleUnitState lastEnemy = battle.Enemies[1];
            CharacterCardView lastCard = null;
            foreach (CharacterCardView candidate in view.GetComponentsInChildren<CharacterCardView>())
                if (ReferenceEquals(candidate.Unit, lastEnemy)) { lastCard = candidate; break; }
            Require(lastCard != null, "No last-enemy card exists for the overlapping victory fixture.");
            lastEnemy.ApplyDamage(lastEnemy.CurrentArmor + lastEnemy.CurrentHealth - 1);
            // Fixture setup permits another real action immediately, while the first fade is still playing.
            battle.Allies[0].ResetTurn();
            battle.SelectAlly(battle.Allies[0]);
            Require(battle.BeginAction(BattleActionKind.Standby), "The overlapping victory action could not begin.");
            if (battle.Phase == BattlePhase.SelectingTarget) battle.SelectTarget(lastEnemy);
            List<CharacterCardView> retained = Read<List<CharacterCardView>>(view, "resultCards");
            Require(battle.Phase == BattlePhase.Victory && view.IsResultPresentationPlaying &&
                overlapping.IsDefeatDissolving && !retained.Contains(overlapping) && retained.Contains(lastCard),
                "Victory took over the already-fading card or lost the final defeated enemy.");
            yield return WaitForPresentation(view);
            Require(!overlapping.gameObject.activeSelf && !lastCard.gameObject.activeSelf &&
                !overlapping.IsDefeatDissolving && run.View.RewardsVisible,
                "Overlapping ordinary and victory disappearances did not finish before rewards.");

            CharacterCardView cancelled = PrepareIndividualDeathFixture(run);
            DefeatFixtureEnemy(run, cancelled.Unit);
            run.StartNewRun(110);
            yield return null;
            yield return new WaitForSecondsRealtime(1f);
            Require(run.Progress.stage == RunStage.Map && run.Progress.ChoosingStartingBlessing && !view.IsTransitionPlaying &&
                (cancelled == null || !cancelled.gameObject.activeSelf),
                "An old individual death animation survived replacement by a new adventure.");
            report.checks.Add("Ordinary enemy death: original diagonal (22,12) dissolve remains distinct from vertical ally death; surviving root position/scale stay fixed through fade, repeated refresh and pause; real-frame completion compacts automatically; staggered three-monster deaths retain each unfinished slot independently; overlapping final victory drives only the last card and reveals rewards after both disappear; new adventure cancels the old disappearance");
        }

        private static CharacterCardView PrepareIndividualDeathFixture(RunController run, int count = 2)
        {
            FreshEncounter(run, 109);
            BattleController battle = run.Battle;
            var enemies = new EnemyDefinition[count];
            for (int i = 0; i < count; i++) enemies[i] = new EnemyDefinition();
            Require(battle.BeginEncounter(enemies), "Could not prepare an individual monster death presentation fixture.");
            Require(battle.TryEquipSkill(battle.Allies[0], run.Chapter.FindSkill("blessing_sharp"), out string blessingError),
                "Could not equip the authored single-enemy damage blessing in preparation: " + blessingError);
            StartRuleFixture(battle);
            CharacterCardView card = FindCard(run.BattleView, battle.Enemies[0]);
            Require(card != null, "The ordinary death fixture has no visible target card.");
            return card;
        }

        private static void DefeatFixtureEnemy(RunController run, BattleUnitState target)
        {
            BattleController battle = run.Battle;
            target.ApplyDamage(target.CurrentArmor + target.CurrentHealth - 1);
            battle.SelectAlly(battle.Allies[0]);
            Require(battle.BeginAction(BattleActionKind.Standby), "The ordinary-death action could not begin.");
            Require(battle.Phase == BattlePhase.SelectingTarget && battle.PendingTargetRule == EffectTarget.EnemySingle,
                "The death fixture must use an explicit single-enemy target step.");
            if (battle.Phase == BattlePhase.SelectingTarget) battle.SelectTarget(target);
            Require(!target.IsAlive && battle.Phase == BattlePhase.PlayerTurn && battle.Allies[0].HasUsedStandby,
                "The actual single-enemy standby did not commit and defeat the one-HP ordinary enemy.");
        }

        private static IEnumerator VerifyConsecutiveEnemyDeaths(RunController run)
        {
            CharacterCardView first = PrepareIndividualDeathFixture(run, 3);
            BattleView view = run.BattleView;
            BattleController battle = run.Battle;
            CharacterCardView second = FindCard(view, battle.Enemies[1]);
            CharacterCardView survivor = FindCard(view, battle.Enemies[2]);
            yield return WaitForFormationToSettle(view.EnemyFormation);
            Vector2 survivorPosition = ((RectTransform)survivor.transform).anchoredPosition;
            Vector3 survivorScale = survivor.transform.localScale;
            DefeatFixtureEnemy(run, first.Unit);
            yield return new WaitForSecondsRealtime(.25f);
            RequireRootPose(survivor, survivorPosition, survivorScale, "First of consecutive enemy deaths");
            battle.Allies[0].ResetTurn();
            DefeatFixtureEnemy(run, second.Unit);
            float deadline = Time.realtimeSinceStartup + 3f;
            while (first.gameObject.activeSelf)
            {
                Require(Time.realtimeSinceStartup < deadline, "The first staggered enemy death never finished.");
                RequireRootPose(survivor, survivorPosition, survivorScale, "Both enemy deaths still playing");
                yield return null;
            }
            Require(second.gameObject.activeSelf && second.IsDefeatDissolving,
                "The staggered fixture did not preserve the second independent death effect.");
            while (second.gameObject.activeSelf)
            {
                Require(Time.realtimeSinceStartup < deadline, "The second staggered enemy death never finished.");
                Require(((RectTransform)survivor.transform).anchoredPosition.x > survivorPosition.x * .3f,
                    "The last monster filled the second enemy's slot before its effect finished.");
                yield return null;
            }
            yield return WaitForCenteredCard(survivor, "Consecutive enemy death completion did not compact without a refresh.");
        }

        internal static IEnumerator WaitForFormationToSettle(CardFormationLayout formation)
        {
            CardFormationSettings.SideSettings side = formation.IsEnemy ? formation.Settings.enemy : formation.Settings.ally;
            yield return new WaitForSecondsRealtime(Mathf.Max(.2f, side.transitionDuration * 3f));
        }

        internal static void RequireRootPose(CharacterCardView card, Vector2 position, Vector3 scale, string operation)
        {
            Require((((RectTransform)card.transform).anchoredPosition - position).sqrMagnitude < .01f &&
                (card.transform.localScale - scale).sqrMagnitude < .000001f,
                operation + ": a living neighbour changed root position/scale before the death effect completed.");
        }

        internal static IEnumerator WaitForCenteredCard(CharacterCardView card, string message)
        {
            float deadline = Time.realtimeSinceStartup + 3f;
            // Deliberately no BattleView.Refresh: slot removal must react to the completed effect itself.
            while (((RectTransform)card.transform).anchoredPosition.sqrMagnitude > .01f)
            {
                Require(Time.realtimeSinceStartup < deadline, message);
                yield return null;
            }
        }

        private static CharacterCardView FindCard(BattleView view, BattleUnitState unit)
        {
            foreach (CharacterCardView card in view.GetComponentsInChildren<CharacterCardView>())
                if (ReferenceEquals(card.Unit, unit)) return card;
            throw new InvalidOperationException("BattlePresentationChecks: No visible card for " + unit.Name);
        }

        private static IEnumerator VerifyCharacterTooltips(RunController run, BattleVerificationReport report, string path)
        {
            BattleView view = run.BattleView;
            BattleUnitState previousInspection = view.InfoPanel.InspectedAlly;
            foreach (BattleUnitState unit in new[] { run.Battle.Allies[0], run.Battle.Enemies[0] })
            {
                CharacterCardView card = null;
                foreach (CharacterCardView candidate in view.GetComponentsInChildren<CharacterCardView>())
                    if (ReferenceEquals(candidate.Unit, unit)) { card = candidate; break; }
                Require(card != null, "No real character card exists for hover inspection.");
                view.InfoPanel.CloseTooltip();
                Canvas.ForceUpdateCanvases();
                RectTransform rect = (RectTransform)card.transform;
                Vector2 point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                var pointer = new PointerEventData(EventSystem.current) { position = point };
                ExecuteEvents.Execute(card.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                yield return null;
                yield return null;
                Require(view.InfoPanel.Tooltip.Title == unit.Name &&
                    ReferenceEquals(view.InfoPanel.InspectedAlly, previousInspection),
                    "Character hover changed the selected book page or showed the wrong unit.");
                VerifyTooltipAvoidance(view.InfoPanel.Tooltip, unit.IsEnemy ? "Monster hover" : "Ally hover");
                yield return RunVerification.Capture(report, path,
                    unit.IsEnemy ? "Presentation-00-monster-details-beside-card" : "Presentation-00-character-details-beside-card");
                ExecuteEvents.Execute(card.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                Require(!view.InfoPanel.Tooltip.IsVisible, "Character details remained after pointer exit.");
            }
            report.checks.Add("Real ally and monster card enter/exit handlers show correct temporary details beside the complete source card bounds, inside the screen, without changing the selected book page");
        }

        internal static void PrepareVictory(BattleController battle)
        {
            BattleUnitState target = battle.Enemies[0];
            foreach (BattleUnitState enemy in battle.Enemies)
                enemy.ApplyDamage(enemy.CurrentArmor + enemy.CurrentHealth - (ReferenceEquals(enemy, target) ? 1 : 0));
            BattleUnitState actor = null;
            foreach (BattleUnitState ally in battle.Allies)
                if (ally.IsAlive) { actor = ally; break; }
            Require(actor != null, "The victory fixture requires a surviving actor.");
            battle.SelectAlly(actor);
            Require(battle.BeginAction(BattleActionKind.Standby), "The actual standby could not begin the victory fixture.");
            if (battle.Phase == BattlePhase.SelectingTarget) battle.SelectTarget(target);
            Require(battle.Phase == BattlePhase.Victory, "The real standby did not settle the last one-HP enemy.");
        }

        private static BattleTransitionView Transition(BattleView view) => view.GetComponentInChildren<BattleTransitionView>(true);
        private static string BannerTitle(BattleView view) => Read<Text>(Transition(view), "title").text;
        private static CanvasGroup BannerGroup(BattleView view) => Read<CanvasGroup>(Transition(view), "bannerGroup");
        private static float CardAlpha(CharacterCardView card)
        {
            CanvasGroup group = card.GetComponent<CanvasGroup>();
            return group == null ? 1f : group.alpha;
        }

        private static string EnemyState(BattleController battle)
        {
            string state = string.Empty;
            foreach (BattleUnitState enemy in battle.Enemies)
                state += enemy.CurrentHealth + ":" + enemy.CurrentArmor + ":" + enemy.NextIntentKind + ":" + enemy.NextIntentAmount + ";";
            return state;
        }

        private static T Read<T>(object owner, string field)
        {
            FieldInfo info = owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Require(info != null, "Verification field is missing: " + field);
            return (T)info.GetValue(owner);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("BattlePresentationChecks: " + message);
        }
    }
}
#endif
