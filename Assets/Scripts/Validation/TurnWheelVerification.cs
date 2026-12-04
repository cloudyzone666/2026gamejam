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
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.UI;

namespace CardCards.Validation
{
    // Explicit opt-in; production saves and the normal startup path are never used by this runner.
    public sealed class TurnWheelVerification : MonoBehaviour
    {
        private BattleVerificationReport report;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "--turn-smoke") < 0) return;
            Application.runInBackground = true;
            try { RunVerification.RequireIsolatedSaveDirectory(); }
            catch { foreach (RunController run in FindObjectsOfType<RunController>()) run.enabled = false; }
            new GameObject("Turn Wheel Verification").AddComponent<TurnWheelVerification>();
        }

        private IEnumerator Start()
        {
            report = new BattleVerificationReport { source = "Windows Development Player turn wheel suite" };
            Application.logMessageReceived += OnLog;
            var stack = new Stack<IEnumerator>();
            stack.Push(Suite(report, Argument("-turnVerificationReport", "Logs/TurnWheel-Player.json")));
            while (stack.Count > 0)
            {
                object current = null;
                try
                {
                    IEnumerator next = stack.Peek();
                    if (!next.MoveNext()) stack.Pop();
                    else current = next.Current;
                }
                catch (Exception error) { report.failure = error.ToString(); break; }
                if (current is IEnumerator child) stack.Push(child);
                else if (stack.Count > 0) yield return current;
            }
            while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
            report.success = string.IsNullOrEmpty(report.failure) && report.runtimeErrors.Count == 0;
            RunVerification.WriteReport(report, Argument("-turnVerificationReport", "Logs/TurnWheel-Player.json"));
            Application.logMessageReceived -= OnLog;
            Application.Quit(report.success ? 0 : 1);
        }

        private void OnLog(string message, string trace, LogType kind)
        { if (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert) report.runtimeErrors.Add(message + "\n" + trace); }

        public static IEnumerator Suite(BattleVerificationReport report, string reportPath)
        {
            // Keep the prior complete blessing/rules/reward/adventure suite as the no-wheel regression.
            yield return BlessingVerification.Suite(report, reportPath);
            RunController run = UnityEngine.Object.FindObjectOfType<RunController>();
            Require(run != null && run.Chapter.chapterId == "forest_turn_v1", "Wrong active rules chapter.");
            Require(run.Chapter.skills.Length == 19, "Mirror must be the nineteenth blessing.");
            yield return TurnWheelRuleChecks.Run(run.Chapter, report);
            CheckDistribution(report);
            yield return CheckPlaytestUi(run, report, reportPath);
            yield return BattlePresentationChecks.VerifyIndividualEnemyFade(run, report, reportPath);
            yield return CheckPermanentDeathUi(run, report, reportPath);
            yield return SceneChecks(run, report, reportPath);
            yield return ComparisonSamples(run.Chapter, report);
            yield return FullRunsWithWheel(run, report, reportPath);
            report.warnings.Add("Wheel comparisons use the same immediate-gain policy as the no-wheel regression; the sample policy spends the opening-turn use and leaves later legal turns unused. Separate rule and real-UI checks verify the per-player-turn refresh. No policy inspects the hidden result before choosing to spin.");
            report.warnings.Add("Rule fixtures and balance samples skip wheel presentation through TickWheel only; real UI checks separately retain the full animation and pause/resume. These do not replace physical mouse playtesting or human balance evaluation.");
        }

        private static IEnumerator CheckPlaytestUi(RunController run, BattleVerificationReport report, string reportPath)
        {
            run.StartNewRun(141); InvokeBlessing("SelectStartingBlessing", run);
            Require(run.EnterNode(run.Progress.map.GetAvailableNodes(null)[0].id), "Could not enter the UI playtest fixture.");
            BattleView view = run.BattleView;
            BattleController battle = run.Battle;
            view.CompletePresentationForVerification();
            BattleUnitState actor = battle.Allies[0];
            foreach (string id in new[] { "blessing_resolve", "blessing_bastion", "blessing_mirror_reflection" })
                Require(battle.TryEquipSkill(actor, run.Chapter.FindSkill(id), out _), "Could not equip the full-description UI fixture: " + id);
            view.Refresh(); run.View.Refresh();
            yield return null; yield return null;
            foreach (string field in new[] { "cancelButton", "instructionText" })
            {
                Component control = Get<Component>(view, field);
                Require(control != null && !control.gameObject.activeInHierarchy, "Removed battlefield control is visible: " + field);
            }
            foreach (string path in new[] { "BackpackHint", "BookInfo/UnitName" })
            {
                Transform control = view.transform.Find(path);
                Require(control == null || !control.gameObject.activeInHierarchy, "Removed book label is visible: " + path);
            }
            foreach (string field in new[] { "runHeader", "messageText" })
                Require(!Get<Text>(run.View, field).gameObject.activeInHierarchy, "Removed run text reappeared after refresh: " + field);
            foreach (string path in new[] { "RunHeaderBacking", "MessageBacking" })
                Require(!run.View.transform.Find(path).gameObject.activeInHierarchy, "Removed status backing remains visible: " + path);
            Text ap = Get<Text>(view, "actionPointText");
            Button end = Get<Button>(view, "endTurnButton");
            Require(ap.gameObject.activeInHierarchy && end.gameObject.activeInHierarchy &&
                (ap.rectTransform.anchoredPosition - new Vector2(550f, -290f)).sqrMagnitude < 1f &&
                (((RectTransform)end.transform).anchoredPosition - new Vector2(730f, -290f)).sqrMagnitude < 1f,
                "AP and end-turn controls are not together in the middle row.");
            Require(ap.color.r >= .9f && ap.color.g >= .9f && ap.color.b >= .65f && ap.color.a >= .99f,
                "The middle-row AP text does not use the requested bright color.");

            var module = EventSystem.current.currentInputModule as InputSystemUIInputModule;
            Require(module != null && module.actionsAsset != null, "Playtest UI checks require the real Input System UI module.");
            InputActionAsset actions = module.actionsAsset;
            InputDevice[] previousDevices = actions.devices.HasValue ? actions.devices.Value.ToArray() : null;
            InputSettings previousSettings = InputSystem.settings;
            InputSettings settings = UnityEngine.Object.Instantiate(previousSettings);
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            Mouse previousMouse = Mouse.current;
            Keyboard previousKeyboard = Keyboard.current;
            Mouse mouse = null;
            Keyboard keyboard = null;
            var suspendedDevices = new List<InputDevice>();
            try
            {
                InputSystem.settings = settings;
                foreach (InputDevice device in InputSystem.devices)
                {
                    if (!(device is Mouse) && !(device is Keyboard) || !device.enabled) continue;
                    suspendedDevices.Add(device); InputSystem.DisableDevice(device);
                }
                mouse = InputSystem.AddDevice<Mouse>("PlaytestUiMouse");
                keyboard = InputSystem.AddDevice<Keyboard>("PlaytestUiKeyboard");
                actions.devices = new InputDevice[] { mouse, keyboard };
                mouse.MakeCurrent(); keyboard.MakeCurrent();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return MovePlaytestPointer(mouse, Vector2.zero);
                CharacterCardView card = null;
                foreach (CharacterCardView candidate in view.GetComponentsInChildren<CharacterCardView>())
                    if (ReferenceEquals(candidate.Unit, actor)) { card = candidate; break; }
                Require(card != null, "Playtest UI fixture has no visible ally card.");
                yield return MovePlaytestPointer(mouse, CardFormationChecks.ClickablePoint(card));
                Require(view.InfoPanel.HasCharacterTooltip, "Real card hover did not open the character description.");
                Text body = Get<Text>(view.InfoPanel.Tooltip, "bodyText");
                foreach (SkillDefinition blessing in actor.Blessings)
                    Require(body.text.Contains(blessing.displayName + "（" + blessing.description + "）"),
                        "Character hover omitted a blessing's parenthesized effect: " + blessing.displayName);
                RequirePlaytestTooltipFits(view.InfoPanel.Tooltip);
                yield return RunVerification.Capture(report, reportPath, "PlaytestUi-01-full-character-blessings");
                var operations = new[] { BattleActionKind.Standby, BattleActionKind.Rotate, BattleActionKind.Flip };
                var fields = new[] { "standbyButton", "rotateButton", "flipButton" };
                for (int index = 0; index < operations.Length; index++)
                {
                    view.InfoPanel.CloseTooltip();
                    Button button = Get<Button>(view, fields[index]);
                    yield return MovePlaytestPointer(mouse, PlaytestCenter((RectTransform)button.transform));
                    SkillDefinition blessing = actor.GetBlessing(operations[index]);
                    Require(view.InfoPanel.Tooltip.IsVisible && body.text.Contains(blessing.displayName + "（" + blessing.description + "）"),
                        "Real operation hover omitted its parenthesized blessing effect: " + fields[index]);
                    RequirePlaytestTooltipFits(view.InfoPanel.Tooltip);
                }
                yield return RunVerification.Capture(report, reportPath, "PlaytestUi-02-operation-effect");
                view.InfoPanel.CloseTooltip();
                Require(battle.TryEquipSkill(actor, run.Chapter.FindSkill("blessing_mirror_blade"), out _),
                    "Could not prepare the cancellable flip target selection.");
                yield return ClickPlaytestPointer(mouse, CardFormationChecks.ClickablePoint(card), report, "Preparation select ally");
                Require(ReferenceEquals(battle.SelectedAlly, actor), "Preparation did not select the actor.");
                yield return ClickPlaytestPointer(mouse, CardFormationChecks.BattlefieldEmptyPoint(view), report, "Preparation blank cancels actor");
                Require(battle.SelectedAlly == null && battle.Phase == BattlePhase.Preparation,
                    "Preparation blank cancellation retained the actor or started battle.");
                yield return ClickPlaytestPointer(mouse, PlaytestCenter((RectTransform)end.transform), report, "Start battle");
                view.CompletePresentationForVerification();
                yield return null; yield return null;
                Require(battle.Phase == BattlePhase.PlayerTurn, "The real middle-row start button did not start battle.");
                yield return MovePlaytestPointer(mouse, CardFormationChecks.ClickablePoint(card));
                yield return ClickPlaytestPointer(mouse, CardFormationChecks.ClickablePoint(card), report, "Select ally without blank cancellation");
                Require(ReferenceEquals(battle.SelectedAlly, actor), "Clicking the real ally card lost the selected actor.");
                Vector2 backpack = PlaytestCenter(view.BackpackGrid.Rect);
                Require(!(bool)typeof(BattleView).GetMethod("IsEmptyBattlefieldPoint", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(view, new object[] { backpack }), "The backpack was classified as empty battlefield.");
                string resources = PlaytestResources(run);
                yield return ClickPlaytestPointer(mouse, backpack, report, "Backpack preserves actor selection");
                Require(ReferenceEquals(battle.SelectedAlly, actor) && battle.Phase == BattlePhase.PlayerTurn,
                    "Clicking the backpack incorrectly cancelled the actor selection.");
                Button flip = Get<Button>(view, "flipButton");
                yield return ClickPlaytestPointer(mouse, PlaytestCenter((RectTransform)flip.transform), report, "Flip button preserves actor and opens target selection");
                Require(battle.Phase == BattlePhase.SelectingTarget && ReferenceEquals(battle.SelectedAlly, actor),
                    "The real operation button was cancelled before target selection.");
                Require(resources == PlaytestResources(run), "Opening target selection spent resources before confirmation.");
                yield return ClickPlaytestPointer(mouse, backpack, report, "Backpack preserves pending target selection");
                Require(battle.Phase == BattlePhase.SelectingTarget && ReferenceEquals(battle.SelectedAlly, actor),
                    "Clicking the backpack incorrectly cancelled a pending action.");
                Vector2 empty = CardFormationChecks.BattlefieldEmptyPoint(view);
                Require((bool)typeof(BattleView).GetMethod("IsEmptyBattlefieldPoint", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(view, new object[] { empty }), "The fixture's battlefield blank point is covered by a control.");
                yield return ClickPlaytestPointer(mouse, empty, report, "Blank battlefield cancels pending action");
                Require(battle.Phase == BattlePhase.PlayerTurn && battle.SelectedAlly == null && resources == PlaytestResources(run),
                    "A real blank click did not cancel the pending action for free.");
                yield return ClickPlaytestPointer(mouse, CardFormationChecks.ClickablePoint(card), report, "Reselect actor");
                Require(ReferenceEquals(battle.SelectedAlly, actor), "Could not reselect the actor for a simple cancellation.");
                yield return ClickPlaytestPointer(mouse, empty, report, "Blank battlefield clears actor selection");
                Require(battle.SelectedAlly == null && resources == PlaytestResources(run), "Blank cancellation spent resources or retained the actor.");
                yield return RunVerification.Capture(report, reportPath, "PlaytestUi-03-middle-controls-and-cancel");
                yield return ClickPlaytestPointer(mouse, CardFormationChecks.ClickablePoint(card), report, "Reorganization select ally");
                yield return ClickPlaytestPointer(mouse, PlaytestCenter((RectTransform)Get<Button>(view, "adjustButton").transform), report, "Enter reorganization");
                Require(battle.Phase == BattlePhase.Reorganizing, "Could not enter reorganization for blank cancellation.");
                resources = PlaytestResources(run);
                yield return ClickPlaytestPointer(mouse, empty, report, "Reorganization blank cancels actor only");
                Require(battle.SelectedAlly == null && battle.Phase == BattlePhase.Reorganizing && resources == PlaytestResources(run),
                    "Reorganization blank cancellation changed its phase or resources.");
                report.checks.Add("Playtest UI: obsolete battlefield/book/run labels hidden after refresh; bright AP and end-turn together in middle row; actual card/action hover includes every blessing effect in parentheses with unclipped body; isolated Input System mouse and real Canvas button/card/backpack clicks preserve selection, while battlefield blank clicks clear actor/pending action without HP/shield/AP/form/operation/healing/wheel changes");
                yield return CheckExhaustedHealingUi(run, report, reportPath, mouse);
            }
            finally
            {
                view.InfoPanel.CloseTooltip();
                actions.devices = previousDevices;
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                foreach (InputDevice device in suspendedDevices) if (device.added) InputSystem.EnableDevice(device);
                if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
                if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
                InputSystem.settings = previousSettings;
                UnityEngine.Object.Destroy(settings);
            }
        }

        private static IEnumerator CheckExhaustedHealingUi(RunController run, BattleVerificationReport report, string reportPath, Mouse mouse)
        {
            run.StartNewRun(141); InvokeBlessing("SelectStartingBlessing", run);
            Require(run.EnterNode(run.Progress.map.GetAvailableNodes(null)[0].id), "Could not enter the exhausted-healing UI fixture.");
            BattleController battle = run.Battle;
            BattleView view = run.BattleView;
            BattleUnitState actor = battle.Allies[0];
            Require(battle.TryEquipSkill(actor, run.Chapter.FindSkill("blessing_renewal"), out _),
                "Could not equip the authored Renewal blessing for real UI targeting.");
            for (int exhausted = 0; exhausted <= 1; exhausted++)
            {
                Require(battle.BeginEncounter(new[] { new EnemyDefinition { maxHealth = 500, maxArmor = 0, intentDamage = new[] { 1 } } }),
                    "Could not prepare the exhausted-healing UI target.");
                // Start upside down so this real rotation uses the sword's enemy damage,
                // followed by Renewal's ally heal and self shield. Only fixture setup mutates pose/resources.
                if (!actor.IsRotated) actor.Rotate();
                BattlePresentationChecks.StartRuleFixture(battle);
                if (exhausted != 0) { actor.ConsumeHealingCharge(); actor.ConsumeHealingCharge(); }
                actor.ApplyDamage(actor.CurrentArmor + actor.CurrentHealth - 10);
                view.Refresh(); run.View.Refresh();
                yield return null; yield return null;
                yield return MovePlaytestPointer(mouse, CardFormationChecks.BattlefieldEmptyPoint(view));
                CharacterCardView allyCard = FindUnitCard(view, actor);
                CharacterCardView enemyCard = FindUnitCard(view, battle.Enemies[0]);
                Button rotate = Get<Button>(view, "rotateButton");
                yield return ClickPlaytestPointer(mouse, CardFormationChecks.ClickablePoint(allyCard), report,
                    exhausted == 0 ? "Renewal with charges selects actor" : "Exhausted Renewal selects actor");
                Require(ReferenceEquals(battle.SelectedAlly, actor), "The healing UI fixture could not select its actor.");
                yield return MovePlaytestPointer(mouse, PlaytestCenter((RectTransform)rotate.transform));
                Text body = Get<Text>(view.InfoPanel.Tooltip, "bodyText");
                Require(view.InfoPanel.Tooltip.IsVisible && body.text.Contains("回春") &&
                    body.text.Contains(exhausted == 0 ? "本战剩余2次" : "治疗次数耗尽"),
                    "Real rotation hover lost the remaining-charge or exhausted-healing explanation.");
                if (exhausted != 0)
                    yield return RunVerification.Capture(report, reportPath, "HealingUi-01-exhausted-rotation-preview");
                int ap = battle.ActionPoints, health = actor.CurrentHealth, shield = actor.CurrentArmor;
                int enemyHealth = battle.Enemies[0].CurrentHealth;
                yield return ClickPlaytestPointer(mouse, PlaytestCenter((RectTransform)rotate.transform), report,
                    exhausted == 0 ? "Renewal with charges begins rotation" : "Exhausted Renewal begins rotation");
                Require(battle.Phase == BattlePhase.SelectingTarget && battle.PendingTargetRule == EffectTarget.EnemySingle &&
                    battle.ActionPoints == ap && !actor.HasUsedRotation,
                    "Mixed rotation must first request the enemy without spending AP or the operation.");
                yield return ClickPlaytestPointer(mouse, CardFormationChecks.ClickablePoint(enemyCard), report,
                    exhausted == 0 ? "Renewal with charges selects enemy" : "Exhausted Renewal enemy click commits immediately");
                if (exhausted == 0)
                {
                    Require(battle.Phase == BattlePhase.SelectingTarget && battle.PendingTargetRule == EffectTarget.AllySingle &&
                        battle.ActionPoints == ap && battle.Enemies[0].CurrentHealth == enemyHealth,
                        "Available healing must retain its explicit ally target and defer the complete action.");
                    yield return ClickPlaytestPointer(mouse, CardFormationChecks.ClickablePoint(allyCard), report,
                        "Renewal with charges confirms ally healing");
                }
                Require(battle.Phase == BattlePhase.PlayerTurn && actor.HasUsedRotation && !actor.IsRotated &&
                    battle.ActionPoints == ap - 1 && battle.Enemies[0].CurrentHealth < enemyHealth && actor.CurrentArmor > shield &&
                    actor.HealingChargesRemaining == (exhausted == 0 ? 1 : 0) &&
                    (exhausted == 0 ? actor.CurrentHealth > health : actor.CurrentHealth == health),
                    "Actual mixed-rotation clicks failed to commit damage/self shield once, heal only with charges, or skipped the exhausted ally-target cancellation.");
                view.InfoPanel.CloseTooltip();
            }
            report.checks.Add("Exhausted healing real UI: authored Renewal on a sword rotation uses actual Canvas/Input System mouse clicks; with charges enemy selection waits for an ally before spending one AP/healing charge; at zero charges actor -> rotation -> enemy immediately commits damage and self shield without an ally target or healing, while real hover retains the exhausted-healing explanation");
        }

        private static IEnumerator CheckPermanentDeathUi(RunController run, BattleVerificationReport report, string reportPath)
        {
            run.StartNewRun(141); InvokeBlessing("SelectStartingBlessing", run);
            BattleController battle = run.Battle;
            BattleView view = run.BattleView;
            // Reach an actual recruitment checkpoint so subsequent production saves remain legal.
            // These four setup victories weaken fixture enemies; they are not balance samples.
            for (int fight = 1; fight <= 4; fight++)
            {
                Require(run.EnterNode(run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId)[0].id),
                    "Could not enter the casualty setup encounter.");
                Require(battle.TryEquipSkill(battle.Allies[0], run.Chapter.FindSkill("blessing_sharp"), out _),
                    "Could not equip the casualty setup attack.");
                BattlePresentationChecks.StartRuleFixture(battle);
                BattlePresentationChecks.PrepareVictory(battle);
                view.CompletePresentationForVerification();
                Require(run.Progress.stage == RunStage.Rewards && !view.IsTransitionPlaying,
                    "Casualty setup victory did not settle.");
                if (fight == 4)
                {
                    Require(run.ClaimRecruit(0), "Casualty setup could not recruit its second ally.");
                    Require(run.ClaimSkill(run.Progress.rewards.recruitBlessingOptions[0], 1),
                        "Casualty setup could not resolve the recruited ally's blessing.");
                }
                run.SkipEquipment(); run.SkipSkill(); run.ContinueAfterRewards();
            }
            Require(battle.Allies.Count == 2 && run.Progress.stage == RunStage.Map,
                "Casualty UI fixture requires a legitimately recruited two-person party.");
            Require(run.EnterNode(run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId)[0].id),
                "Could not enter the permanent-death encounter.");
            BattleUnitState survivor = battle.Allies[0], fallen = battle.Allies[1];
            Require(battle.BeginEncounter(new[] { new EnemyDefinition { maxHealth = 500, maxArmor = 0, intentDamage = new[] { 1 } } }),
                "Could not prepare the deterministic one-hit casualty fixture.");
            Require(battle.TryEquipSkill(fallen, run.Chapter.FindSkill("blessing_mirror_reflection"), out _),
                "Could not prepare the casualty's owned blessing.");
            Require(battle.TryGrantEquipment(run.Chapter.rewardEquipment[0], out _), "Could not grant casualty-owned equipment.");
            EquipmentInstance lostItem = battle.Backpack.Placements[0].Item;
            Require(battle.TryAutoMoveEquipment(lostItem, battle.Backpack, fallen, out _), "Could not equip casualty-owned equipment.");
            Require(battle.TryGrantEquipment(run.Chapter.rewardEquipment[1], out _), "Could not grant surviving shared equipment.");
            EquipmentInstance keptItem = battle.Backpack.Placements[0].Item;
            string fallenId = fallen.InstanceId, lostItemId = lostItem.Id;
            var module = EventSystem.current.currentInputModule as InputSystemUIInputModule;
            Require(module != null && module.actionsAsset != null, "Permanent-death UI checks require the real Input System UI module.");
            InputActionAsset actions = module.actionsAsset;
            InputDevice[] previousDevices = actions.devices.HasValue ? actions.devices.Value.ToArray() : null;
            InputSettings previousSettings = InputSystem.settings;
            InputSettings settings = UnityEngine.Object.Instantiate(previousSettings);
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            Mouse previousMouse = Mouse.current;
            Keyboard previousKeyboard = Keyboard.current;
            Mouse mouse = null;
            Keyboard keyboard = null;
            var suspendedDevices = new List<InputDevice>();
            try
            {
                InputSystem.settings = settings;
                foreach (InputDevice device in InputSystem.devices)
                {
                    if (!(device is Mouse) && !(device is Keyboard) || !device.enabled) continue;
                    suspendedDevices.Add(device); InputSystem.DisableDevice(device);
                }
                mouse = InputSystem.AddDevice<Mouse>("PermanentDeathUiMouse");
                keyboard = InputSystem.AddDevice<Keyboard>("PermanentDeathUiKeyboard");
                actions.devices = new InputDevice[] { mouse, keyboard };
                mouse.MakeCurrent(); keyboard.MakeCurrent();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return MovePlaytestPointer(mouse, Vector2.zero);
                CharacterCardView fallenCard = FindUnitCard(view, fallen);
                CharacterCardView survivorCard = FindUnitCard(view, survivor);
                Vector2 front = view.AllyFormation.GetCardScreenPosition(survivorCard);
                yield return DragDeathCheckPointer(mouse, CardFormationChecks.ClickablePoint(fallenCard), front + Vector2.right * 70f);
                Require(ReferenceEquals(battle.Allies[0], fallen) && ReferenceEquals(battle.Allies[1], survivor),
                    "Real preparation drag must insert the recruit in front of the original ally.");
                yield return new WaitForSecondsRealtime(.2f);
                CharacterCardView enemyCard = FindUnitCard(view, battle.Enemies[0]);
                yield return ClickPlaytestPointer(mouse, CardFormationChecks.ClickablePoint(enemyCard), report, "Enemy introduction remains temporary after click");
                Require(view.InfoPanel.HasEnemyTooltip && !view.InfoPanel.Tooltip.IsPinned,
                    "A real enemy click pinned its introduction.");
                BattlePresentationChecks.VerifyTooltipAvoidance(view.InfoPanel.Tooltip, "Clicked enemy introduction");
                Vector2 empty = CardFormationChecks.BattlefieldEmptyPoint(view);
                yield return MovePlaytestPointer(mouse, empty);
                Require(!view.InfoPanel.Tooltip.IsVisible, "Enemy introduction remained visible after its clicked card lost hover.");

                BattlePresentationChecks.StartRuleFixture(battle);
                string resources = PlaytestResources(run);
                Require(!battle.CanReorderAllies && !view.CanReorderCards && !battle.TryMoveAlly(fallen, 1, out _),
                    "Ordinary player turns must reject formation changes.");
                yield return DragDeathCheckPointer(mouse, CardFormationChecks.ClickablePoint(fallenCard),
                    view.AllyFormation.GetCardScreenPosition(survivorCard) - Vector2.right * 70f, fallenCard);
                Require(resources == PlaytestResources(run) && ReferenceEquals(battle.Allies[0], fallen),
                    "A real combat drag changed formation or combat resources.");
                battle.SelectAlly(survivor);
                Require(battle.BeginAction(BattleActionKind.Reorganize) && battle.CanModifyEquipment &&
                    !battle.CanReorderAllies && !view.CanReorderCards, "Adjustment must permit equipment changes only.");
                resources = PlaytestResources(run);
                Require(!battle.TryMoveAlly(fallen, 1, out _), "Adjustment allowed a direct battle formation change.");
                yield return DragDeathCheckPointer(mouse, CardFormationChecks.ClickablePoint(fallenCard),
                    view.AllyFormation.GetCardScreenPosition(survivorCard) - Vector2.right * 70f, fallenCard);
                Require(resources == PlaytestResources(run) && ReferenceEquals(battle.Allies[0], fallen),
                    "Adjustment card drag changed formation or resources.");
                view.InfoPanel.InspectUnit(survivor);
                yield return null; yield return null;
                EquipmentItemView keptView = null;
                foreach (EquipmentItemView item in view.GetComponentsInChildren<EquipmentItemView>())
                    if (ReferenceEquals(item.Item, keptItem)) { keptView = item; break; }
                InventoryGridView destination = null;
                foreach (InventoryGridView grid in view.InfoPanel.GetComponentsInChildren<InventoryGridView>())
                    if (grid.Grid != null && ReferenceEquals(grid.Grid.Owner, survivor) && grid.Grid.AllowedKind == keptItem.Definition.kind)
                    { destination = grid; break; }
                Require(keptView != null && destination != null, "Adjustment equipment drag has no visible source or matching slot.");
                RectTransform slot = destination.Rect;
                Vector2 drop = RectTransformUtility.WorldToScreenPoint(null,
                    slot.TransformPoint(new Vector3(slot.rect.xMin + 20f, slot.rect.yMax - 20f, 0f)));
                int ap = battle.ActionPoints;
                yield return DragDeathCheckPointer(mouse, PlaytestCenter((RectTransform)keptView.transform), drop);
                Require(ReferenceEquals(keptItem.Grid, destination.Grid) && battle.ActionPoints == ap &&
                    ReferenceEquals(battle.Allies[0], fallen), "Adjustment failed to equip through the actual pointer drag or changed formation/AP.");
                battle.ExitReorganization();
                yield return MovePlaytestPointer(mouse, empty);

                yield return BattlePresentationChecks.WaitForFormationToSettle(view.AllyFormation);
                Vector2 survivorPosition = ((RectTransform)survivorCard.transform).anchoredPosition;
                Vector3 survivorScale = survivorCard.transform.localScale;
                fallen.ApplyDamage(fallen.CurrentArmor + fallen.CurrentHealth - 1);
                Vector2 deathOrigin = ((RectTransform)fallenCard.transform).anchoredPosition;
                battle.EndPlayerTurn(); view.CompletePresentationForVerification();
                float deadline = Time.realtimeSinceStartup + 8f;
                while (fallen.IsAlive)
                { Require(Time.realtimeSinceStartup < deadline, "The actual enemy attack did not kill the front ally."); yield return null; }
                Require(battle.Phase != BattlePhase.Defeat && survivor.IsAlive && fallenCard.gameObject.activeSelf && fallenCard.IsDefeatDissolving &&
                    !fallenCard.GetComponent<CanvasGroup>().blocksRaycasts, "Ordinary ally death vanished instantly, blocked input, or incorrectly ended the party.");
                BattlePresentationChecks.RequireRootPose(survivorCard, survivorPosition, survivorScale, "Ally death start");
                yield return new WaitForSecondsRealtime(.2f);
                CanvasGroup deathGroup = fallenCard.GetComponent<CanvasGroup>();
                Vector2 raised = ((RectTransform)fallenCard.transform).anchoredPosition;
                Require(deathGroup.alpha > 0f && deathGroup.alpha < 1f && raised.y > deathOrigin.y && Mathf.Abs(raised.x - deathOrigin.x) < .1f,
                    "An ordinary fallen ally must visibly rise vertically through intermediate alpha.");
                BattlePresentationChecks.RequireRootPose(survivorCard, survivorPosition, survivorScale, "Ally death intermediate frame");
                for (int i = 0; i < 3; i++) view.Refresh();
                BattlePresentationChecks.RequireRootPose(survivorCard, survivorPosition, survivorScale, "Ally death refresh");
                float frozenAlpha = deathGroup.alpha;
                run.OpenPauseMenu();
                yield return new WaitForSecondsRealtime(.2f);
                Require(fallenCard.IsDefeatDissolving && Mathf.Approximately(deathGroup.alpha, frozenAlpha) &&
                    ((RectTransform)fallenCard.transform).anchoredPosition == raised, "Pause/refresh restarted or advanced the ally death effect.");
                BattlePresentationChecks.RequireRootPose(survivorCard, survivorPosition, survivorScale, "Ally death pause");
                run.ClosePauseMenu();
                yield return RunVerification.Capture(report, reportPath, "DeathUi-01-ally-rises-and-fades");
                while (fallenCard.gameObject.activeSelf || battle.Phase == BattlePhase.EnemyTurn)
                {
                    Require(Time.realtimeSinceStartup < deadline, "Ally disappearance or the enemy turn never finished.");
                    if (fallenCard.gameObject.activeSelf)
                        BattlePresentationChecks.RequireRootPose(survivorCard, survivorPosition, survivorScale, "Ally death before completion");
                    yield return null;
                }
                yield return BattlePresentationChecks.WaitForCenteredCard(survivorCard,
                    "Ally formation did not compact automatically after its death effect.");
                view.CompletePresentationForVerification();
                Require(battle.Allies.Count == 2 && !fallen.IsAlive && run.CaptureParty().allies.Count == 1,
                    "A death must remain identifiable during battle while snapshots omit its owned loadout.");
                BattlePresentationChecks.PrepareVictory(battle);
                Require(run.Progress.stage == RunStage.Rewards && run.Progress.party.allies.Count == 1,
                    "Victory revived the casualty or saved it in the reward party.");
                view.CompletePresentationForVerification();
                Require(battle.Allies.Count == 1 && ReferenceEquals(battle.Allies[0], survivor) &&
                    !fallenCard.gameObject.activeSelf && ReferenceEquals(keptItem.Grid.Owner, survivor),
                    "Result completion failed to remove the casualty or preserve the surviving equipped item.");
                var saves = new RunSaveService(RunVerification.RequireIsolatedSaveDirectory());
                Require(saves.TryLoad(out RunProgress saved, out string loadError), "Casualty reward save could not load: " + loadError);
                Require(saved.stage == RunStage.Rewards && saved.party.allies.Count == 1 &&
                    !JsonUtility.ToJson(saved.party).Contains(fallenId) && !JsonUtility.ToJson(saved.party).Contains(lostItemId) &&
                    !JsonUtility.ToJson(saved.party).Contains("blessing_mirror_reflection") && JsonUtility.ToJson(saved.party).Contains(keptItem.Id),
                    "Durable reward save retained a casualty/loadout/blessing or lost the surviving equipment.");
                Require(run.SaveAndReturnToTitle() && run.ContinueRun() && battle.Allies.Count == 1,
                    "Rewards reload restored the fallen ally.");
                string restored = JsonUtility.ToJson(run.CaptureParty());
                Require(!restored.Contains(fallenId) && !restored.Contains(lostItemId) && !restored.Contains("blessing_mirror_reflection") && restored.Contains(keptItem.Id),
                    "Rewards reload returned the casualty's equipment/blessings to the party or backpack.");
                run.SkipEquipment(); run.SkipSkill(); run.ContinueAfterRewards();
                Require(run.EnterNode(run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId)[0].id) && battle.Allies.Count == 1 &&
                    battle.Allies[0].InstanceId == survivor.InstanceId, "The next encounter revived or replaced the surviving party.");
                Require(run.Progress.TryValidate(out string validation), "Permanent casualty checkpoint is invalid: " + validation);
                yield return RunVerification.Capture(report, reportPath, "DeathUi-02-next-encounter-one-survivor");

                Require(battle.BeginEncounter(new[] { new EnemyDefinition { maxHealth = 500, maxArmor = 0, intentDamage = new[] { 1 } } }),
                    "Could not prepare the terminal death fixture.");
                BattleUnitState lastAlly = battle.Allies[0];
                CharacterCardView lastCard = FindUnitCard(view, lastAlly);
                lastAlly.ApplyDamage(lastAlly.CurrentArmor + lastAlly.CurrentHealth - 1);
                BattlePresentationChecks.StartRuleFixture(battle);
                Vector2 lastOrigin = ((RectTransform)lastCard.transform).anchoredPosition;
                battle.EndPlayerTurn(); view.CompletePresentationForVerification();
                deadline = Time.realtimeSinceStartup + 8f;
                while (battle.Phase != BattlePhase.Defeat)
                { Require(Time.realtimeSinceStartup < deadline, "The final actual enemy attack did not defeat the party."); yield return null; }
                Require(lastCard.gameObject.activeSelf && lastCard.IsDefeatDissolving && run.Progress.stage == RunStage.Lost &&
                    run.Progress.party.allies.Count == 0 && !run.CanContinue, "Final ally death vanished instantly or retained a continuable party.");
                yield return new WaitForSecondsRealtime(.2f);
                Vector2 lastRaised = ((RectTransform)lastCard.transform).anchoredPosition;
                float lastAlpha = lastCard.GetComponent<CanvasGroup>().alpha;
                Require(lastAlpha > 0f && lastAlpha < 1f && lastRaised.y > lastOrigin.y && Mathf.Abs(lastRaised.x - lastOrigin.x) < .1f,
                    "The final ally must also rise vertically and fade through intermediate alpha during defeat.");
                yield return RunVerification.Capture(report, reportPath, "DeathUi-03-final-ally-defeat-fade");
                yield return BattlePresentationChecks.WaitForPresentation(view);
                Require((lastCard == null || !lastCard.gameObject.activeSelf) && battle.Allies.Count == 0 && !run.CanContinue,
                    "Defeat presentation failed to remove the final ally.");
                Require(saves.TryLoad(out saved, out loadError) && saved.stage == RunStage.Lost && saved.party.allies.Count == 0 &&
                    !JsonUtility.ToJson(saved.party).Contains(keptItem.Id), "The terminal durable save retained the final ally or its equipment: " + loadError);
                report.checks.Add("Production casualty path: four explicit setup wins and real recruitment create a legal two-person save; real preparation drag reorders; combat/adjustment reject direct and pointer movement without ghosts/resource changes while adjustment still equips by real drag; real enemy click details vanish on pointer exit; actual lethal enemy attack raises/fades one ally with pause/refresh stability, keeps the survivor's root position/scale fixed until completion, then compacts automatically through real frames; victory removes it and its owned equipment/blessings without returning them to backpack; surviving equipment, Rewards save/reload and next-encounter party remain intact; final actual defeat also rises/fades and commits an uncontinuable empty-party Lost save");
            }
            finally
            {
                if (run.IsPaused) run.ClosePauseMenu();
                view.InfoPanel.CloseTooltip();
                actions.devices = previousDevices;
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                foreach (InputDevice device in suspendedDevices) if (device.added) InputSystem.EnableDevice(device);
                if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
                if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
                InputSystem.settings = previousSettings;
                UnityEngine.Object.Destroy(settings);
            }
        }

        private static CharacterCardView FindUnitCard(BattleView view, BattleUnitState unit)
        {
            foreach (CharacterCardView card in view.GetComponentsInChildren<CharacterCardView>())
                if (ReferenceEquals(card.Unit, unit)) return card;
            throw new InvalidOperationException("TurnWheelVerification: No visible card for " + unit.Name);
        }

        private static IEnumerator DragDeathCheckPointer(Mouse mouse, Vector2 start, Vector2 end, CharacterCardView forbiddenCard = null)
        {
            yield return MovePlaytestPointer(mouse, start);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = start }.WithButton(MouseButton.Left));
            yield return null; yield return null;
            for (int step = 1; step <= 6; step++)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.Lerp(start, end, step / 6f) }.WithButton(MouseButton.Left));
                yield return null; yield return null;
                if (forbiddenCard != null)
                    Require(Get<RectTransform>(forbiddenCard, "dragGhost") == null,
                        "A character drag ghost appeared during combat or equipment-only adjustment.");
            }
            InputSystem.QueueStateEvent(mouse, new MouseState { position = end });
            yield return null; yield return null;
        }

        private static void RequirePlaytestTooltipFits(BookTooltipView tooltip)
        {
            Canvas.ForceUpdateCanvases();
            Text body = Get<Text>(tooltip, "bodyText");
            Require(body.preferredHeight <= body.rectTransform.rect.height + 1f, "The full blessing description is vertically clipped.");
            Require(tooltip.TryGetScreenRect(out Rect rect) && rect.xMin >= -1f && rect.yMin >= -1f &&
                rect.xMax <= Screen.width + 1f && rect.yMax <= Screen.height + 1f, "The expanded blessing tooltip extends off screen.");
        }

        private static Vector2 PlaytestCenter(RectTransform rect) => RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        private static IEnumerator MovePlaytestPointer(Mouse mouse, Vector2 point)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null; yield return null;
        }

        private static IEnumerator ClickPlaytestPointer(Mouse mouse, Vector2 point, BattleVerificationReport report, string operation)
        {
            yield return MovePlaytestPointer(mouse, point);
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            report.inputDiagnostics.Add("Playtest Input System mouse: " + operation + "; point=" + point +
                "; top=" + (hits.Count == 0 ? "none" : hits[0].gameObject.name) + "; OS pointer injected=false");
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null; yield return null;
        }

        private static string PlaytestResources(RunController run)
        {
            BattleController battle = run.Battle;
            string value = JsonUtility.ToJson(run.CaptureParty()) + "|" + battle.ActionPoints + ":" + battle.TurnNumber + ":" + battle.WheelUsed;
            foreach (BattleUnitState unit in battle.Allies)
                value += "|" + unit.CurrentArmor + ":" + unit.HasUsedStandby + ":" + unit.HasUsedRotation + ":" + unit.HasUsedFlip +
                    ":" + unit.HasChangedFormThisTurn + ":" + unit.HealingChargesRemaining + ":" + unit.MirrorReflectionLimit;
            foreach (BattleUnitState enemy in battle.Enemies)
                value += "|" + enemy.CurrentHealth + ":" + enemy.CurrentArmor + ":" + enemy.NextIntentKind + ":" + enemy.NextIntentAmount;
            return value;
        }

        private static void CheckDistribution(BattleVerificationReport report)
        {
            for (int turn = 1; turn <= 4; turn++)
            {
                var counts = new int[4];
                for (int seed = 0; seed < 4096; seed++)
                {
                    uint state = BattleWheelRules.CreateRandomState(seed, "distribution-node", turn);
                    uint repeat = BattleWheelRules.CreateRandomState(seed, "distribution-node", turn);
                    BattleWheelResult result = BattleWheelRules.NextResult(ref state);
                    Require(result == BattleWheelRules.NextResult(ref repeat), "Stable per-turn wheel result changed.");
                    counts[(int)result]++;
                }
                foreach (int count in counts) Require(count > 819 && count < 1229, "Seeded outcome distribution is unexpectedly biased.");
                report.textSnapshot.Add("WHEEL DISTRIBUTION turn=" + turn + " HalfCut/FormationTurn/DarkWhisper/ReverseIntent=" + string.Join("/", counts));
            }
            report.checks.Add("4096 seeds across four turns (16384 samples): per-turn outcomes reproducible and each within 20-30%; visual animation never draws random values");
        }

        private static IEnumerator SceneChecks(RunController run, BattleVerificationReport report, string reportPath)
        {
            foreach (BattleWheelResult wanted in Enum.GetValues(typeof(BattleWheelResult)))
            {
                int seed = FindOpeningSeed(wanted);
                run.StartNewRun(seed); InvokeBlessing("SelectStartingBlessing", run);
                RunMapNode node = run.Progress.map.GetAvailableNodes(null)[0];
                Require(run.EnterNode(node.id), "Could not enter wheel scene encounter.");
                run.BattleView.CompletePresentationForVerification();
                BattleController battle = run.Battle;
                battle.StartBattle();
                run.BattleView.CompletePresentationForVerification();
                yield return null; yield return null;
                Transform wheel = run.BattleView.transform.Find("BattleWheel");
                Require(wheel != null && wheel.gameObject.activeInHierarchy, "Runtime wheel is not connected.");
                Button spin = wheel.GetComponentInChildren<Button>(true);
                Require(spin != null, "Missing real wheel button.");
                if (wanted == BattleWheelResult.HalfCut)
                {
                    yield return RunVerification.Capture(report, reportPath, "TurnWheel-00-ready");
                    ExecuteEvents.Execute(wheel.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerEnterHandler);
                    yield return RunVerification.Capture(report, reportPath, "TurnWheel-00-details");
                    ExecuteEvents.Execute(wheel.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerExitHandler);
                }
                uint rewardRandom = run.Progress.randomState;
                int ap = battle.ActionPoints;
                yield return (IEnumerator)InvokeBlessing("DispatchUiButton", spin, report, "Spin " + wanted);
                Require(battle.IsWheelSpinning && battle.ActionPoints == ap - 1 && battle.WheelUsed, "Real wheel click did not commit once.");
                Require(battle.WheelResult == wanted, "Unexpected seeded scene outcome.");
                Require(!battle.BeginWheelSpin() && battle.ActionPoints == ap - 1, "Double click charged twice.");
                if (wanted == BattleWheelResult.HalfCut)
                {
                    float start = Time.realtimeSinceStartup;
                    while (battle.WheelProgress < .12f) { Require(Time.realtimeSinceStartup - start < 8, "Wheel never advanced."); yield return null; }
                    run.OpenPauseMenu();
                    float paused = battle.WheelProgress;
                    for (int frame = 0; frame < 8; frame++) yield return null;
                    Require(battle.WheelProgress == paused && battle.IsSuspended, "Pause did not freeze the wheel.");
                    yield return RunVerification.Capture(report, reportPath, "TurnWheel-01-paused");
                    run.ClosePauseMenu();
                }
                float deadline = Time.realtimeSinceStartup + 10;
                while (battle.IsWheelSpinning) { Require(Time.realtimeSinceStartup < deadline, "Real wheel animation did not settle."); yield return null; }
                Require(battle.Phase == BattlePhase.PlayerTurn && battle.ActionPoints == ap - 1, "Wheel failed to return control without extra AP cost.");
                Require(rewardRandom == run.Progress.randomState, "Wheel changed reward random state.");
                Require(!battle.CanSpinWheel(out _), "Second spin was available.");
                yield return RunVerification.Capture(report, reportPath, "TurnWheel-02-" + wanted);
                if (wanted == BattleWheelResult.DarkWhisper)
                {
                    Require(battle.DarkWhisperActive && battle.EffectiveEnemyDamage(battle.Enemies[0]) == battle.Enemies[0].NextIntentDamage * 2,
                        "Dark whisper effective preview missing.");
                }
                battle.EndPlayerTurn();
                deadline = Time.realtimeSinceStartup + 15f;
                while (battle.Phase == BattlePhase.EnemyTurn)
                {
                    run.BattleView.CompletePresentationForVerification();
                    Require(Time.realtimeSinceStartup < deadline, "Scene enemy turn did not reach the next wheel use.");
                    yield return null;
                }
                run.BattleView.CompletePresentationForVerification();
                yield return null;
                Require(battle.Phase == BattlePhase.PlayerTurn && battle.TurnNumber == 2 &&
                    !battle.WheelUsed && battle.CanSpinWheel(out _) && spin.interactable,
                    "The real wheel button did not refresh at the next player turn.");
                uint nextState = BattleWheelRules.CreateRandomState(seed, node.id, battle.TurnNumber);
                BattleWheelResult nextResult = BattleWheelRules.NextResult(ref nextState);
                ap = battle.ActionPoints;
                yield return (IEnumerator)InvokeBlessing("DispatchUiButton", spin, report, "Second-turn spin " + wanted);
                Require(battle.IsWheelSpinning && battle.WheelResult == nextResult && battle.ActionPoints == ap - 1,
                    "Second-turn real click did not use the deterministic turn result and one AP.");
                deadline = Time.realtimeSinceStartup + 10f;
                while (battle.IsWheelSpinning)
                { Require(Time.realtimeSinceStartup < deadline, "Second-turn real wheel did not settle."); yield return null; }
                Require(!battle.CanSpinWheel(out _) && rewardRandom == run.Progress.randomState,
                    "Second-turn wheel allowed a duplicate or changed reward randomness.");
                Require(run.SaveAndReturnToTitle() && run.ContinueRun(), "Wheel checkpoint reload failed.");
                Require(run.Progress.stage == RunStage.Preparation && !run.Battle.WheelUsed && !run.Battle.IsWheelSpinning,
                    "Resume did not restore preparation or retained a stale wheel callback.");
                run.Battle.StartBattle(); run.BattleView.CompletePresentationForVerification();
                Require(run.Battle.BeginWheelSpin() && run.Battle.WheelResult == wanted, "Reload rerolled the same encounter.");
                Require(run.SaveAndReturnToTitle() && run.ContinueRun(), "Mid-spin save/return failed.");
                Require(!run.Battle.IsWheelSpinning && run.Progress.stage == RunStage.Preparation, "Mid-spin exit kept a pending result.");
                report.checks.Add("Production wheel " + wanted + ": real Canvas raycast/click, 1 AP once per player turn, actual enemy-turn refresh and second-turn click, deterministic turn result with unchanged reward random state, full settle, opening result restored on checkpoint reload, pending spin safely cancelled on title exit");
            }

            run.StartNewRun(141); InvokeBlessing("SelectStartingBlessing", run);
            Require(run.EnterNode(run.Progress.map.GetAvailableNodes(null)[0].id), "Could not enter mirror scene.");
            BattleController mirrorBattle = run.Battle;
            Require(mirrorBattle.TryEquipSkill(mirrorBattle.Allies[0], run.Chapter.FindSkill("blessing_mirror_reflection"), out _), "Could not equip real mirror asset.");
            string before = JsonUtility.ToJson(run.CaptureParty());
            Require(run.SaveAndReturnToTitle() && run.ContinueRun(), "Could not save/reload real mirror slot.");
            Require(before == JsonUtility.ToJson(run.CaptureParty()), "Mirror blessing slot changed on reload.");
            mirrorBattle.StartBattle(); run.BattleView.CompletePresentationForVerification();
            InvokeBlessing("Act", mirrorBattle, mirrorBattle.Allies[0], BattleActionKind.Flip);
            Require(mirrorBattle.Allies[0].HasMirrorReflection, "Real flip did not grant mirror reflection.");
            run.BattleView.InfoPanel.PreviewCharacter(mirrorBattle.Allies[0], run.BattleView, new Vector2(Screen.width / 2f, Screen.height / 2f));
            yield return RunVerification.Capture(report, reportPath, "TurnWheel-03-mirror-status");
            run.BattleView.InfoPanel.CloseTooltip();
            report.checks.Add("Production mirror asset: highest rarity, flip slot persisted unchanged, real flip grants shield/reflection and character inspection displays status");
        }

        private static int FindOpeningSeed(BattleWheelResult wanted)
        {
            for (int seed = 200; seed < 1000; seed++)
            {
                RunMap map = RunMapGenerator.Generate(seed, 3, 24, 8);
                string nodeId = map.GetAvailableNodes(null)[0].id;
                uint state = BattleWheelRules.CreateRandomState(seed, nodeId);
                if (BattleWheelRules.NextResult(ref state) == wanted) return seed;
            }
            throw new InvalidOperationException("Could not find seeded outcome for " + wanted);
        }

        private static IEnumerator ComparisonSamples(RunChapterDefinition chapter, BattleVerificationReport report)
        {
            var host = new GameObject("Turn Wheel Paired Balance Samples");
            BattleController battle = host.AddComponent<BattleController>(); Set(battle, "enemyActionDelay", 0f);
            try
            {
                foreach (int seed in new[] { 141, 271, 811 })
                    for (int tier = 0; tier < 3; tier++)
                        for (int policy = 0; policy < 2; policy++)
                        {
                            RunMap map = RunMapGenerator.Generate(seed, 3, 24, 8);
                            int wins = 0, deaths = 0, turns = 0;
                            var outcomes = new int[4];
                            for (int layer = 0; layer < 24; layer++)
                            {
                                RunMapNode node = map.nodes.Find(x => x.layer == layer && (x.isBoss || x.column == seed % 3));
                                int count = layer < 4 ? 1 : layer < 8 ? 2 : layer < 16 ? 3 : 4;
                                var party = new BattleUnitState[count]; int opening = 0;
                                for (int i = 0; i < count; i++)
                                {
                                    party[i] = new BattleUnitState(chapter.partyTemplate.allies[i]);
                                    InvokeBlessing("EquipSample", party[i], chapter, tier, layer, i);
                                    opening += party[i].CurrentHealth;
                                }
                                Require(battle.RestoreParty(party, new InventoryGridState(5, 3, "Turn comparison"), chapter.EncounterFor(node).enemies), "Comparison fixture restore failed.");
                                battle.ConfigureWheelContext(seed, node.id); battle.StartBattle();
                                string result = "Unused";
                                var mirror = new MirrorLogObserver(battle);
                                if (policy == 1)
                                {
                                    Require(battle.BeginWheelSpin(), "Sample spin refused.");
                                    result = battle.WheelResult.ToString(); outcomes[(int)battle.WheelResult]++;
                                    TickWheel(battle);
                                }
                                yield return (IEnumerator)InvokeBlessing("AutomatedBattle", battle, null, (Action)mirror.Observe);
                                mirror.Observe();
                                int aliveHealth = 0, dead = 0;
                                foreach (BattleUnitState ally in battle.Allies) { aliveHealth += ally.CurrentHealth; if (!ally.IsAlive) dead++; }
                                if (battle.Phase == BattlePhase.Victory) wins++;
                                deaths += dead; turns += battle.TurnNumber;
                                Require(battle.Phase == BattlePhase.Victory || battle.Phase == BattlePhase.Defeat, "Sample hit turn limit.");
                                report.textSnapshot.Add($"TURN BALANCE seed={seed} tier={tier} policy={policy} battle={layer + 1} result={battle.Phase} wheel={result} turns={battle.TurnNumber} deaths={dead} netHealthLost={opening - aliveHealth} mirrorReflections={mirror.Count}");
                            }
                            report.textSnapshot.Add($"TURN BALANCE SUMMARY seed={seed} tier={tier} policy={policy} wins={wins}/24 turns={turns} deaths={deaths} outcomes={string.Join("/", outcomes)}");
                        }
                report.checks.Add("432 paired encounters using current role-specific ranges: 3 seeds x 3 loadouts x 24 battles x no-wheel/random-turn-one policies; wins/losses, turn counts, deaths, net health and actual outcomes recorded");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static IEnumerator FullRunsWithWheel(RunController run, BattleVerificationReport report, string reportPath)
        {
            float delay = Get<float>(run.Battle, "enemyActionDelay"); Set(run.Battle, "enemyActionDelay", 0f);
            bool capturedFullFormation = false;
            bool claimedMirrorReward = false;
            try
            {
                foreach (int seed in new[] { 141, 271, 811 })
                {
                    run.StartNewRun(seed); InvokeBlessing("SelectStartingBlessing", run);
                    int fights = 0, totalTurns = 0, casualties = 0, reflections = 0, spins = 0;
                    while (run.Progress.stage == RunStage.Map && fights < 24)
                    {
                        List<RunMapNode> choices = run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId);
                        RunMapNode node = choices[(seed + fights) % choices.Count];
                        Require(run.EnterNode(node.id), "Full wheel adventure entry failed.");
                        run.BattleView.CompletePresentationForVerification();
                        InvokeBlessing("AutoEquipBackpack", run.Battle);
                        run.Battle.StartBattle(); run.BattleView.CompletePresentationForVerification();
                        if (!capturedFullFormation && run.Battle.Allies.Count == 4 && run.Battle.Enemies.Count == 4)
                        {
                            yield return RunVerification.Capture(report, reportPath, "TurnWheel-04-full-formation");
                            capturedFullFormation = true;
                        }
                        Require(run.Battle.BeginWheelSpin(), "Real full-run first-turn spin refused.");
                        spins++;
                        BattleWheelResult outcome = run.Battle.WheelResult; TickWheel(run.Battle);
                        var mirror = new MirrorLogObserver(run.Battle);
                        Action complete = () =>
                        {
                            mirror.Observe();
                            run.BattleView.CompletePresentationForVerification();
                            if (run.Battle.CanSpinWheel(out _))
                            {
                                Require(run.Battle.BeginWheelSpin(), "Per-turn full-run wheel use refused.");
                                spins++;
                                TickWheel(run.Battle);
                                run.BattleView.CompletePresentationForVerification();
                            }
                        };
                        yield return (IEnumerator)InvokeBlessing("AutomatedBattle", run.Battle, null, complete);
                        mirror.Observe(); reflections += mirror.Count;
                        totalTurns += run.Battle.TurnNumber;
                        foreach (BattleUnitState ally in run.Battle.Allies) if (!ally.IsAlive) casualties++;
                        run.BattleView.CompletePresentationForVerification();
                        while (run.Battle.IsPresenting) yield return null;
                        report.textSnapshot.Add($"TURN FULLRUN seed={seed} battle={node.layer + 1} stage={run.Progress.stage} wheel={outcome} turns={run.Battle.TurnNumber} party={run.Battle.Allies.Count} mirrorReflections={mirror.Count}");
                        if (run.Progress.stage != RunStage.Rewards) break;
                        fights++;
                        if (!run.Progress.rewards.IsRecruitmentComplete)
                        {
                            Require(run.ClaimRecruit(0), "Wheel run recruitment failed.");
                            string id = (string)InvokeBlessing("BestBlessing", run, run.Progress.rewards.recruitBlessingOptions, run.Battle.Allies.Count - 1);
                            Require(run.ClaimSkill(id, run.Battle.Allies.Count - 1), "Wheel run recruit blessing failed.");
                        }
                        InvokeBlessing("ChooseEquipmentReward", run);
                        if (!claimedMirrorReward && run.Progress.rewards.skillOptions.Contains("blessing_mirror_reflection"))
                        {
                            Require(node.layer >= 16, "Mirror appeared before the highest-rarity reward stage.");
                            yield return RunVerification.Capture(report, reportPath, "TurnWheel-05-mirror-reward");
                            Require(run.ClaimSkill("blessing_mirror_reflection", 0), "Could not claim naturally generated mirror reward.");
                            Require(run.Battle.Allies[0].GetBlessing(BattleActionKind.Flip).contentId == "blessing_mirror_reflection",
                                "Mirror did not replace the recipient's flip slot.");
                            string party = JsonUtility.ToJson(run.CaptureParty());
                            Require(run.SaveAndReturnToTitle() && run.ContinueRun() && party == JsonUtility.ToJson(run.CaptureParty()),
                                "Claimed mirror reward did not survive save/reload.");
                            claimedMirrorReward = true;
                            report.checks.Add("Naturally generated highest-tier mirror reward: real claim replaces Flip slot, other slots retained, reward/party save and reload preserve the result");
                            report.textSnapshot.Add($"TURN MIRROR REAL CLAIM seed={seed} battle={node.layer + 1}");
                        }
                        else InvokeBlessing("ChooseBlessingReward", run);
                        run.ContinueAfterRewards();
                        Require(run.Progress.stage == RunStage.Map || run.Progress.stage == RunStage.Won, "Wheel run reward progression stalled.");
                        if (fights == 4 || fights == 8 || fights == 16)
                        {
                            string before = JsonUtility.ToJson(run.CaptureParty());
                            Require(run.SaveAndReturnToTitle() && run.ContinueRun(), "Wheel run save/reload failed.");
                            Require(before == JsonUtility.ToJson(run.CaptureParty()), "Wheel run party changed on save/reload.");
                        }
                    }
                    report.textSnapshot.Add($"TURN FULLRUN SUMMARY seed={seed} completed={fights} stage={run.Progress.stage} totalTurns={totalTurns} spins={spins} observedDeaths={casualties} mirrorReflections={reflections}");
                }
                report.checks.Add("Three production adventures spending the real random wheel once each available player turn, current enemies/rewards/recovery, recruitment and save/reload; terminal outcomes and spin counts recorded without forcing wins");
                Require(claimedMirrorReward, "The real adventure samples never exercised a naturally offered mirror reward.");
                report.warnings.Add("Full wheel adventures use the immediate-gain reward policy except that the first naturally offered mirror is claimed on the front ally to verify actual reward/slot/save integration. Later reward choices remain unchanged; this policy difference must be considered when comparing full-run totals.");
            }
            finally { Set(run.Battle, "enemyActionDelay", delay); }
        }

        // Poll every yielded enemy-action frame. Reference identity distinguishes equal log text
        // produced by separate hits, without adding metrics or events to production combat.
        private sealed class MirrorLogObserver
        {
            private readonly BattleController battle;
            private readonly List<string> seen = new List<string>();
            public int Count { get; private set; }
            public MirrorLogObserver(BattleController value) { battle = value; }
            public void Observe()
            {
                foreach (string message in battle.RecentLogs)
                {
                    if (!message.StartsWith("镜反 → ", StringComparison.Ordinal)) continue;
                    bool known = false;
                    foreach (string prior in seen) if (ReferenceEquals(prior, message)) { known = true; break; }
                    if (!known) { seen.Add(message); Count++; }
                }
            }
        }

        private static object InvokeBlessing(string name, params object[] args)
        {
            try { return typeof(BlessingVerification).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args); }
            catch (TargetInvocationException error) { throw error.InnerException ?? error; }
        }
        private static void TickWheel(BattleController battle) => typeof(BattleController).GetMethod("TickWheel", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(battle, new object[] { 2f });
        private static T Get<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException("TurnWheelVerification: " + message); }
        private static string Argument(string name, string fallback)
        { string[] args = Environment.GetCommandLineArgs(); for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1]; return fallback; }
    }
}
#endif
