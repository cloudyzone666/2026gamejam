#if DEVELOPMENT_BUILD || UNITY_EDITOR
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
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CardCards.Validation
{
    // Opt-in verification only. Normal launches create no object and run no checks.
    public sealed class BattlePlayerSmoke : MonoBehaviour
    {
        private BattleVerificationReport report;
        private string reportPath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartIfRequested()
        {
            // AfterSceneLoad runs before scene Start methods: keep this standalone suite from
            // initializing the run/save service or registering its battle callbacks.
#if UNITY_EDITOR
            if (Application.isEditor && UnityEditor.SessionState.GetBool("CardCards.BattleVerification.Running", false))
            {
                BattleVerificationSuite.IsolateBattleScene();
                return;
            }
#endif
            if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "--battle-smoke") < 0)
                return;
            BattleVerificationSuite.IsolateBattleScene();
            // The automated player may start without OS focus; normal launches keep authored settings.
            Application.runInBackground = true;
            new GameObject("Development Battle Verification").AddComponent<BattlePlayerSmoke>();
        }

        private IEnumerator Start()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            int pathIndex = Array.IndexOf(arguments, "--battle-smoke-report");
            reportPath = pathIndex >= 0 && pathIndex + 1 < arguments.Length
                ? Path.GetFullPath(arguments[pathIndex + 1])
                : Path.Combine(Application.dataPath, "..", "Logs", "BookUI-PlayerVerification.json");
            report = new BattleVerificationReport { source = "Windows Development Player" };
            Application.logMessageReceived += ReceiveLog;
            yield return null;
            var stack = new Stack<IEnumerator>();
            stack.Push(BattleVerificationSuite.Run(report, reportPath));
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
                if (failure != null)
                {
                    report.failure = failure.ToString();
                    break;
                }
                if (current is IEnumerator nested) stack.Push(nested);
                else if (stack.Count > 0) yield return current;
            }
            while (stack.Count > 0)
            {
                try { (stack.Pop() as IDisposable)?.Dispose(); }
                catch (Exception exception) { report.runtimeErrors.Add("Verification cleanup: " + exception); }
            }
            report.success = string.IsNullOrEmpty(report.failure) && report.runtimeErrors.Count == 0;
            BattleVerificationSuite.WriteReport(report, reportPath);
            Application.logMessageReceived -= ReceiveLog;
            Application.Quit(report.success ? 0 : 1);
        }

        private void ReceiveLog(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                report.runtimeErrors.Add(message + "\n" + trace);
        }
    }

    [Serializable]
    public sealed class BattleVerificationReport
    {
        public string source;
        public bool success;
        public string failure;
        public string completedUtc;
        public string unityVersion;
        public string graphicsDevice;
        public int screenWidth;
        public int screenHeight;
        public string font;
        public string builtInFallbackFont;
        public List<string> checks = new List<string>();
        public List<string> warnings = new List<string>();
        public List<string> screenshots = new List<string>();
        public List<string> textSnapshot = new List<string>();
        public List<string> runtimeErrors = new List<string>();
        public List<string> inputDiagnostics = new List<string>();
    }

    /// <summary>Shared by the real Play Mode runner and the opt-in Windows player.</summary>
    public static class BattleVerificationSuite
    {
        public static void IsolateBattleScene()
        {
            foreach (RunController run in UnityEngine.Object.FindObjectsOfType<RunController>(true))
            {
                Require(!run.IsInitialized, "Standalone battle verification must isolate the run before its Start method.");
                if (run.View != null) run.View.gameObject.SetActive(false);
                if (run.SaveMenu != null) run.SaveMenu.gameObject.SetActive(false);
                if (run.BattleView != null)
                {
                    run.BattleView.gameObject.SetActive(true);
                    run.BattleView.SuppressResultPanel = false;
                }
                run.gameObject.SetActive(false);
            }
        }

        private sealed class Context
        {
            public BattleController controller;
            public BattleView view;
            public BattleVerificationReport report;
            public string reportPath;
            public Mouse mouse;
            public Keyboard keyboard;
            public Button Button(string field) => ReadField<Button>(view, field);
        }

        public static IEnumerator Run(BattleVerificationReport report, string reportPath)
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-battle-rules-only") >= 0)
            {
                yield return RunRulesOnly(report);
                yield break;
            }
            var suspendedDevices = new List<InputDevice>();
            var equipmentFixtures = new List<EquipmentDefinition>();
            Mouse previousMouse = Mouse.current;
            Keyboard previousKeyboard = Keyboard.current;
            InputSettings previousSettings = InputSystem.settings;
            InputSettings settings = UnityEngine.Object.Instantiate(previousSettings);
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var module = EventSystem.current == null ? null : EventSystem.current.currentInputModule as InputSystemUIInputModule;
            Require(module != null && module.actionsAsset != null, "Suite input isolation requires the real UI action asset.");
            InputActionAsset actions = module.actionsAsset;
            InputDevice[] previousDevices = actions.devices.HasValue ? actions.devices.Value.ToArray() : null;
            Mouse mouse = null;
            Keyboard keyboard = null;
            try
            {
                // Keep native input from reopening hover details between the suite's virtual devices.
                // This state is confined to opt-in verification and restored even if a nested check fails.
                InputSystem.settings = settings;
                foreach (InputDevice device in InputSystem.devices)
                {
                    if (!(device is Mouse) && !(device is Keyboard) || !device.enabled) continue;
                    suspendedDevices.Add(device);
                    InputSystem.DisableDevice(device);
                }
                mouse = InputSystem.AddDevice<Mouse>("SuiteVerificationMouse");
                keyboard = InputSystem.AddDevice<Keyboard>("SuiteVerificationKeyboard");
                actions.devices = new InputDevice[] { mouse, keyboard };
                mouse.MakeCurrent(); keyboard.MakeCurrent();
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.zero });
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                report.inputDiagnostics.Add("Suite input isolation persists until all checks/captures finish: suspendedNative="
                    + suspendedDevices.Count + ", mouse=" + mouse.name + "#" + mouse.deviceId
                    + ", keyboard=" + keyboard.name + "#" + keyboard.deviceId + ", background=" + settings.backgroundBehavior);
                yield return RunIsolated(report, reportPath, mouse, keyboard, equipmentFixtures);
            }
            finally
            {
                actions.devices = previousDevices;
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                InputSystem.settings = previousSettings;
                foreach (InputDevice device in suspendedDevices)
                    if (device.added) InputSystem.EnableDevice(device);
                if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
                if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
                foreach (EquipmentDefinition fixture in equipmentFixtures)
                    UnityEngine.Object.Destroy(fixture);
                UnityEngine.Object.Destroy(settings);
            }
        }

        private static IEnumerator RunRulesOnly(BattleVerificationReport report)
        {
            foreach (RunController run in UnityEngine.Object.FindObjectsOfType<RunController>(true))
                Require(!run.IsInitialized && !run.gameObject.activeInHierarchy,
                    "Rules-only battle verification requires isolation before the run/save service initializes.");
            float deadline = Time.realtimeSinceStartup + 30f;
            BattleController controller;
            while ((controller = UnityEngine.Object.FindObjectOfType<BattleController>()) == null || !controller.IsInitialized)
            {
                Require(Time.realtimeSinceStartup < deadline, "Rules-only battle initialization timed out.");
                yield return null;
            }
            Require(!controller.IsSuspended && controller.Phase == BattlePhase.Preparation,
                "Rules-only checks require an active standalone battle in preparation.");
            report.unityVersion = Application.unityVersion;
            report.graphicsDevice = SystemInfo.graphicsDeviceType.ToString();
            report.screenWidth = Screen.width;
            report.screenHeight = Screen.height;
            report.checks.Add("Standalone rules mode: run/menu disabled before Start; run save service and battle callbacks never initialized");
            yield return FourActionsRuleChecks.Run(controller, report.checks);
        }

        private static IEnumerator RunIsolated(BattleVerificationReport report, string reportPath, Mouse mouse, Keyboard keyboard,
            List<EquipmentDefinition> equipmentFixtures)
        {
            float deadline = Time.realtimeSinceStartup + 30f;
            BattleController controller;
            while ((controller = UnityEngine.Object.FindObjectOfType<BattleController>()) == null || controller.Backpack == null)
            {
                Require(Time.realtimeSinceStartup < deadline, "Battle scene initialization timed out.");
                yield return null;
            }
            var context = new Context { controller = controller, view = UnityEngine.Object.FindObjectOfType<BattleView>(), report = report, reportPath = reportPath, mouse = mouse, keyboard = keyboard };
            Require(context.view != null, "BattleView missing.");
            // Standalone isolation disables the scene's run/menu before Start. The view's
            // include-inactive lookup can still find that title owner; detach only this fixture.
            SetField(context.view, "runController", null);
            report.unityVersion = Application.unityVersion;
            report.graphicsDevice = SystemInfo.graphicsDeviceType.ToString();
            report.screenWidth = Screen.width; report.screenHeight = Screen.height;
            Require(EventSystem.current != null && EventSystem.current.currentInputModule is InputSystemUIInputModule,
                "New Input System UI module missing.");
            Require(context.view.GetComponent<CanvasScaler>().referenceResolution == new Vector2(1280, 720), "Reference resolution changed.");
            if (!Application.isEditor) Require(Screen.width == 1280 && Screen.height == 720 && !Screen.fullScreen, "Player window is not 1280x720.");
            SetField(controller, "enemyActionDelay", .01f);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-book-ui-polish-only") >= 0)
            {
                yield return BookUiPolishChecks.Run(controller, context.view, report, reportPath, mouse, keyboard);
                yield break;
            }
            yield return FourActionsRuleChecks.Run(controller, report.checks);
            Require(controller.Phase == BattlePhase.Preparation && controller.Allies.Count == 4 && controller.Enemies.Count == 4, "Default 4v4 preparation missing.");
            yield return null;
            Canvas.ForceUpdateCanvases();
            VerifyFont(context); VerifyLayout(context, "allyContainer", 4); VerifyLayout(context, "enemyContainer", 4);
            Require(controller.Backpack.Width == 5 && controller.Backpack.Height == 3 && controller.Backpack.Placements.Count == 0, "Starting 5x3 backpack must be empty.");
            foreach (BattleUnitState ally in controller.Allies)
            {
                Require(ally.EquipmentGrids.Count == 3, "Character must retain three empty equipment slots.");
                foreach (InventoryGridState slot in ally.EquipmentGrids)
                    Require(slot.Width == 1 && slot.Height == 1 && slot.IsEquipmentSlot && slot.Placements.Count == 0,
                        "Character must start with three empty single-item slots.");
            }
            VerifyBookBindings(context);
            VerifyShieldBars(context);
            yield return Capture(context, "BookUI-01-preparation");
            Check(context, "Authored battle starts with an empty backpack and no equipped items on any ally");
            InstallEquipmentFixtures(context, equipmentFixtures);
            yield return null;

            yield return FourActionsUiChecks.Run(controller, context.view, report.checks, report.inputDiagnostics);
            Require(ReferenceEquals(Mouse.current, mouse) && mouse.enabled,
                "Nested UI checks must restore the suite's persistent virtual mouse.");
            PreparePointer(context);
            yield return CaptureFormationStates(context);

            yield return PointerClick(context, CardButton(context, controller.Enemies[0]));
            Require(context.view.InfoPanel.HasEnemyTooltip && !context.view.InfoPanel.Tooltip.IsPinned,
                "Enemy click must retain temporary hover details without pinning them.");
            yield return PointerClick(context, CardButton(context, controller.Allies[0]));
            bool inspectedMatches = ReferenceEquals(context.view.InfoPanel.InspectedAlly, controller.Allies[0]);
            Require(inspectedMatches && !context.view.InfoPanel.Tooltip.IsVisible,
                "Ally inspection did not update the book and close floating details: inspectedMatches=" + inspectedMatches
                + ", inspected=" + (context.view.InfoPanel.InspectedAlly == null ? "none" : context.view.InfoPanel.InspectedAlly.Name)
                + ", expected=" + controller.Allies[0].Name + ", tooltipVisible=" + context.view.InfoPanel.Tooltip.IsVisible
                + ", tooltipPinned=" + context.view.InfoPanel.Tooltip.IsPinned + ", tooltipTitle=" + context.view.InfoPanel.Tooltip.Title
                + ", currentMouse=" + (Mouse.current == null ? "none" : Mouse.current.name + "#" + Mouse.current.deviceId));
            Check(context, "Virtual mouse selects allies in the book and leaves enemy details temporary without replacing the equipment page");

            BattleUnitState actor = controller.Allies[0];
            EquipmentInstance sword = actor.EquipmentGrids[0].Placements[0].Item;
            Require(controller.TryAutoMoveEquipment(sword, actor.EquipmentGrids[0], actor, out string moveError), moveError);
            EquipmentInstance dagger = null;
            foreach (InventoryPlacement placement in controller.Backpack.Placements)
                if (placement.Item.Definition.displayName == "短匕") dagger = placement.Item;
            Require(dagger != null, "Dagger missing.");
            yield return null;
            EquipmentItemView daggerView = FindItem(context, dagger);
            var handGrid = ReadField<InventoryGridView>(context.view.InfoPanel, "handheldGrid");
            Vector2 start = Center((RectTransform)daggerView.transform);
            Vector2 destination = handGrid.CellScreenCenter(0, 0);
            yield return PointerDrag(context, start, destination);
            Require(ReferenceEquals(dagger.Grid, actor.EquipmentGrids[0]), "Real UI drag did not equip dagger.");
            Check(context, "Virtual mouse drag equips backpack item into a real equipment grid without losing instances");
            context.view.InfoPanel.InspectItem(dagger);
            yield return Capture(context, "BookUI-02-item-tooltip");
            context.view.InfoPanel.InspectUnit(actor);
            yield return Capture(context, "BookUI-03-equipment");

            yield return PointerClick(context, context.Button("endTurnButton"));
            Require(controller.Phase == BattlePhase.PlayerTurn && controller.ActionPoints == 4 && !controller.CanModifyEquipment, "Start battle did not lock equipment.");
            yield return PointerClick(context, CardButton(context, actor));
            yield return PointerClick(context, context.Button("rotateButton"));
            Require(controller.Phase == BattlePhase.SelectingTarget, "Rotate did not request a target.");
            Require(!controller.CanTarget(controller.Enemies[3]), "Out-of-range target is legal.");
            yield return Capture(context, "BookUI-04-target-range");
            yield return PointerClick(context, context.Button("cancelButton"));
            Require(controller.Phase == BattlePhase.PlayerTurn && controller.ActionPoints == 4 && !actor.IsRotated,
                "Pointer cancellation changed AP or card orientation.");
            yield return PointerClick(context, CardButton(context, actor));
            Require(ReferenceEquals(controller.SelectedAlly, actor), "Pointer re-selection after cancellation did not restore the actor.");
            yield return PointerClick(context, context.Button("rotateButton"));
            var rotationSkill = ScriptableObject.CreateInstance<SkillDefinition>();
            try
            {
                rotationSkill.displayName = "单击旋转验证";
                rotationSkill.effects = new[]
                {
                    new SkillEffectDefinition { kind = EffectKind.Damage, target = EffectTarget.EnemySingle, scaling = 1f }
                };
                rotationSkill.triggers = new[]
                {
                    new SkillTriggerDefinition { action = BattleActionKind.Rotate, effectIndices = new[] { 0 } }
                };
                Require(actor.TryEquipSkill(rotationSkill, out _), "Could not install rotation pointer fixture.");
                controller.CancelSelection();
                yield return PointerClick(context, CardButton(context, actor));
                yield return PointerClick(context, context.Button("rotateButton"));
                BattleUnitState rotationTarget = controller.Enemies[0];
                int healthBeforeRotation = rotationTarget.CurrentHealth;
                int armorBeforeRotation = rotationTarget.CurrentArmor;
                int expectedRotationDamage = 8 + actor.Attack;
                yield return PointerClick(context, CardButton(context, rotationTarget));
                Require(actor.IsRotated && controller.ActionPoints == 3 && controller.Phase == BattlePhase.PlayerTurn &&
                    rotationTarget.CurrentHealth == healthBeforeRotation - Mathf.Max(0, expectedRotationDamage - armorBeforeRotation),
                    "One enemy mouse click must resolve profession plus skill rotation and spend AP exactly once.");
                Check(context, "One real enemy press/release resolves unnamed swordsman rotation with a single-target skill; profession and skill damage both apply and AP is spent once");
            }
            finally
            {
                actor.RestorePersistentState(actor.CurrentHealth, actor.CurrentArmor, actor.IsBack, actor.IsRotated, null);
                UnityEngine.Object.Destroy(rotationSkill);
            }
            Require(actor.IsRotated && controller.ActionPoints == 3, "Rotate failed through pointer input.");
            yield return new WaitForSecondsRealtime(.3f);
            VerifyShieldBars(context);
            yield return PointerClick(context, CardButton(context, controller.Allies[2]));
            yield return PointerClick(context, context.Button("standbyButton"));
            yield return PointerClick(context, CardButton(context, FirstLegalTarget(controller)));
            Require(controller.Allies[2].HasUsedStandby && controller.ActionPoints == 3,
                "The painted standby control did not commit a zero-AP action through real pointer input.");
            yield return PointerClick(context, CardButton(context, controller.Allies[1]));
            yield return PointerClick(context, context.Button("flipButton"));
            yield return PointerClick(context, CardButton(context, FirstLegalTarget(controller)));
            Require(controller.Allies[1].IsBack && controller.ActionPoints == 1, "Flip did not reach mirror form.");
            yield return PointerClick(context, context.Button("adjustButton"));
            Require(controller.Phase == BattlePhase.Reorganizing && controller.ActionPoints == 0, "Final AP did not enter persistent reorganization.");
            VerifyShieldBars(context);
            yield return Capture(context, "BookUI-05-reorganization");
            yield return PointerClick(context, context.Button("adjustButton"));
            yield return WaitForEnemy(context);
            Require(controller.Phase == BattlePhase.PlayerTurn && controller.ActionPoints == 4, "Reorganization exit did not advance/reset the turn.");
            VerifyShieldBars(context);
            Check(context, "All four painted controls use real pointer input: standby/rotate/flip/adjust, cancel is atomic, target clicks pass tooltips, shields stay upright, and final-AP adjustment waits for explicit exit");

            int rounds = 0;
            BattleUnitState pinnedEnemy = null;
            foreach (BattleUnitState enemy in controller.Enemies)
                if (enemy.IsAlive) { pinnedEnemy = enemy; break; }
            Require(pinnedEnemy != null, "Death cleanup verification requires a surviving enemy.");
            yield return PointerClick(context, CardButton(context, pinnedEnemy));
            Require(context.view.EnemyFormation.PinnedCard != null && ReferenceEquals(context.view.EnemyFormation.PinnedCard.Unit, pinnedEnemy),
                "Death cleanup verification requires a pinned enemy.");
            while (controller.Phase != BattlePhase.Victory && controller.Phase != BattlePhase.Defeat && rounds++ < 30)
            {
                Require(controller.Phase == BattlePhase.PlayerTurn, "Unexpected win helper phase.");
                foreach (BattleUnitState ally in controller.Allies)
                {
                    if (!ally.IsAlive || controller.Phase != BattlePhase.PlayerTurn) continue;
                    controller.SelectAlly(ally);
                    if (ally.IsBack)
                    {
                        if (controller.BeginAction(BattleActionKind.Flip)) ChooseAllTargets(controller);
                    }
                    else if (controller.BeginAction(BattleActionKind.Standby)) ChooseAllTargets(controller);
                }
                if (controller.Phase == BattlePhase.PlayerTurn) controller.EndPlayerTurn();
                yield return WaitForEnemy(context);
                if (!pinnedEnemy.IsAlive)
                    Require(context.view.EnemyFormation.PinnedCard == null,
                        "An enemy pin must be released when that character dies.");
            }
            Require(controller.Phase == BattlePhase.Victory, "Default 4v4 did not finish in victory.");
            yield return Capture(context, "BookUI-06-victory");
            yield return PointerClick(context, context.Button("restartButton"));
            Require(controller.Phase == BattlePhase.Preparation && controller.Backpack.Placements.Count == 0 && !controller.Allies[0].IsRotated, "Restart did not reset to empty equipment/preparation.");
            foreach (BattleUnitState ally in controller.Allies)
                foreach (InventoryGridState grid in ally.EquipmentGrids)
                    Require(grid.Placements.Count == 0, "Restart retained equipment injected only for UI verification.");
            Require(context.view.AllyFormation.PinnedCard == null && context.view.EnemyFormation.PinnedCard == null,
                "Restart must clear both card pins.");
            yield return PointerClick(context, CardButton(context, controller.Allies[0]));
            Require(context.view.AllyFormation.PinnedCard != null, "Ally death cleanup verification requires a pinned ally.");
            controller.StartBattle();
            yield return BattlePresentationChecks.WaitForPresentation(context.view);
            for (int round = 0; controller.Phase != BattlePhase.Defeat && round < 80; round++)
            {
                controller.EndPlayerTurn(); yield return WaitForEnemy(context);
            }
            Require(controller.Phase == BattlePhase.Defeat, "Default battle did not reach defeat.");
            Require(context.view.AllyFormation.PinnedCard == null,
                "An ally pin must be released when that character dies.");
            yield return Capture(context, "BookUI-07-defeat");
            controller.RestartBattle();
            Require(controller.Phase == BattlePhase.Preparation && controller.Allies[0].CurrentHealth == controller.Allies[0].MaxHealth, "Defeat restart failed.");
            Check(context, "Full 4v4 victory, defeat and both restart paths restore initial state");
            Check(context, "Pinned enemy/ally deaths and restart release presentation pins without changing the battle model");
            RecordText(context);
        }

        private static void InstallEquipmentFixtures(Context context, List<EquipmentDefinition> fixtures)
        {
            // Equipment interaction checks supply their own runtime-only items; authored starts stay empty.
            EquipmentDefinition sword = MakeEquipmentFixture(fixtures, "精铁剑", EquipmentSlotKind.Handheld, 2);
            EquipmentDefinition dagger = MakeEquipmentFixture(fixtures, "短匕", EquipmentSlotKind.Handheld, 2);
            EquipmentDefinition mark = MakeEquipmentFixture(fixtures, "战纹", EquipmentSlotKind.Accessory, 1);
            BattleController controller = context.controller;
            foreach (EquipmentDefinition definition in new[] { sword, dagger, mark })
                Require(controller.TryGrantEquipment(definition, out string error), "Could not add UI fixture: " + error);
            EquipmentInstance swordInstance = null;
            foreach (InventoryPlacement placement in controller.Backpack.Placements)
                if (ReferenceEquals(placement.Item.Definition, sword)) swordInstance = placement.Item;
            Require(swordInstance != null && controller.TryAutoMoveEquipment(swordInstance, controller.Backpack,
                controller.Allies[0], out _), "Could not equip the explicit UI sword fixture.");
            Check(context, "Equipment pointer checks inject three runtime-only fixtures after verifying the authored empty start");
        }

        private static EquipmentDefinition MakeEquipmentFixture(List<EquipmentDefinition> fixtures,
            string itemName, EquipmentSlotKind kind, int attack)
        {
            EquipmentDefinition result = ScriptableObject.CreateInstance<EquipmentDefinition>();
            result.displayName = itemName;
            result.kind = kind;
            result.attack = attack;
            fixtures.Add(result);
            return result;
        }

        private static void ChooseAllTargets(BattleController controller)
        {
            int guard = 0;
            while (controller.Phase == BattlePhase.SelectingTarget && guard++ < 20)
            {
                BattleUnitState target = null;
                foreach (BattleUnitState unit in controller.Enemies) if (controller.CanTarget(unit)) { target = unit; break; }
                if (target == null) foreach (BattleUnitState unit in controller.Allies) if (controller.CanTarget(unit)) { target = unit; break; }
                Require(target != null, "Action had no legal target."); controller.SelectTarget(target);
            }
        }

        private static BattleUnitState FirstLegalTarget(BattleController controller)
        {
            foreach (BattleUnitState unit in controller.Enemies) if (controller.CanTarget(unit)) return unit;
            foreach (BattleUnitState unit in controller.Allies) if (controller.CanTarget(unit)) return unit;
            throw new InvalidOperationException("The pointer action had no legal target.");
        }

        private static void VerifyBookBindings(Context context)
        {
            BattleInfoPanelView info = context.view.InfoPanel;
            Transform surface = context.view.transform.Find("BookSurface");
            Require(surface != null && surface.GetComponent<Image>() != null && surface.GetComponent<Image>().sprite != null,
                "The supplied book surface sprite is not connected to the Canvas.");
            foreach (string field in new[] { "unitNameText", "healthValueText", "attackValueText" })
                Require(ReadField<Text>(info, field) != null, "Book value binding missing: " + field);
            foreach (string field in new[] { "healthFill", "attackFill" })
                Require(ReadField<Image>(info, field) != null && ReadField<Image>(info, field).sprite != null,
                    "Painted book stat-bar binding missing: " + field);
            Require(info.Tooltip != null && ReadField<RectTransform>(info.Tooltip, "panel") != null,
                "The floating book tooltip is not wired.");
            foreach (string field in new[] { "handheldGrid", "wornGrid", "accessoryGrid" })
                Require(ReadField<InventoryGridView>(info, field) != null, "Single equipment-slot view missing: " + field);
            Check(context, "Supplied book surface, name/health/attack strips, three equipment slots and floating details have authored scene bindings");
        }

        private static void VerifyShieldBars(Context context)
        {
            foreach (CharacterCardView card in context.view.GetComponentsInChildren<CharacterCardView>())
            {
                if (card.Unit == null || !card.Unit.IsAlive) continue;
                Image track = ReadField<Image>(card, "armorTrack");
                Image fill = ReadField<Image>(card, "armorFill");
                RectTransform visual = ReadField<RectTransform>(card, "visualRoot");
                Require(track != null && fill != null && fill.gameObject.activeInHierarchy && !fill.transform.IsChildOf(visual),
                    "Every live ally/enemy needs a shield bar outside the rotating card art.");
                float expected = card.Unit.MaxArmor > 0 ? (float)card.Unit.CurrentArmor / card.Unit.MaxArmor : 0f;
                Require(Mathf.Abs(fill.fillAmount - expected) < .001f && fill.type == Image.Type.Filled &&
                    fill.fillMethod == Image.FillMethod.Horizontal && fill.fillOrigin == (int)Image.OriginHorizontal.Left,
                    "Shield fill must match the live shield amount and grow from the left.");
                Require(Quaternion.Angle(fill.transform.rotation, context.view.transform.rotation) < .1f &&
                    Quaternion.Angle(track.transform.rotation, context.view.transform.rotation) < .1f,
                    "Shield bars must remain upright when the character card rotates or flips.");
            }
        }

        private static EquipmentItemView FindItem(Context context, EquipmentInstance item)
        {
            foreach (EquipmentItemView view in context.view.GetComponentsInChildren<EquipmentItemView>())
            {
                // The model identity is stable even when moving between panels.
                foreach (FieldInfo field in typeof(EquipmentItemView).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
                    if (field.FieldType == typeof(EquipmentInstance) && ReferenceEquals(field.GetValue(view), item)) return view;
            }
            throw new InvalidOperationException("No item view for " + item.Definition.displayName);
        }

        private static Vector2 Center(RectTransform rect) => RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));

        private static IEnumerator PointerDrag(Context context, Vector2 start, Vector2 end)
        {
            Mouse mouse = context.mouse;
            Require(mouse != null && mouse.enabled, "Pointer drag requires the suite's persistent virtual mouse.");
            PreparePointer(context);
            mouse.MakeCurrent();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = start }); yield return null; yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = start }.WithButton(MouseButton.Left)); yield return null; yield return null;
            for (int step = 1; step <= 6; step++)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.Lerp(start, end, step / 6f) }.WithButton(MouseButton.Left));
                yield return null; yield return null;
            }
            InputSystem.QueueStateEvent(mouse, new MouseState { position = end }); yield return null; yield return null;
        }

        private static IEnumerator WaitForEnemy(Context context)
        {
            float deadline = Time.realtimeSinceStartup + 15f;
            while (context.controller.Phase == BattlePhase.EnemyTurn || context.controller.Phase == BattlePhase.Resolving || context.view.IsTransitionPlaying)
            {
                Require(Time.realtimeSinceStartup < deadline, "Enemy turn timed out."); yield return null;
            }
        }

        private static Button CardButton(Context context, BattleUnitState unit)
        {
            foreach (CharacterCardView card in context.view.GetComponentsInChildren<CharacterCardView>())
                if (ReferenceEquals(card.Unit, unit)) return ReadField<Button>(card, "cardButton");
            throw new InvalidOperationException("No active card for " + unit.Name);
        }

        private static IEnumerator PointerClick(Context context, Button button)
        {
            yield return BattlePresentationChecks.WaitForPresentation(context.view);
            Require(button != null && button.gameObject.activeInHierarchy && button.IsInteractable(),
                "Pointer click target unavailable: target=" + (button == null ? "null" : button.name)
                + ", active=" + (button != null && button.gameObject.activeInHierarchy)
                + ", interactable=" + (button != null && button.IsInteractable())
                + ", phase=" + context.controller.Phase + ", AP=" + context.controller.ActionPoints
                + ", selected=" + (context.controller.SelectedAlly == null ? "none" : context.controller.SelectedAlly.Name)
                + ", message=" + context.controller.LastMessage);
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            CharacterCardView card = button.GetComponentInParent<CharacterCardView>();
            Vector2 position = card == null ? Center(rect) : CardFormationChecks.ClickablePoint(card);
            Mouse mouse = context.mouse;
            Require(mouse != null && mouse.enabled, "Pointer click requires the suite's persistent virtual mouse.");
            PreparePointer(context);
            mouse.MakeCurrent();
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
            yield return null;
            yield return null;
            if (card != null)
            {
                position = CardFormationChecks.ClickablePoint(card);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
                yield return null;
                yield return null;
                Require(CardFormationChecks.HitsCard(card, position), "Hovered card moved away from its injected pointer click point.");
            }
            RecordInputDiagnostics(context, button, mouse, position, "move");
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position }.WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            RecordInputDiagnostics(context, button, mouse, position, "press");
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
            yield return null;
            yield return null;
            RecordInputDiagnostics(context, button, mouse, position, "release");
            yield return BattlePresentationChecks.WaitForPresentation(context.view);
        }

        private static void RecordInputDiagnostics(Context context, Button button, Mouse mouse, Vector2 position, string step)
        {
            EventSystem events = EventSystem.current;
            var module = events.currentInputModule as InputSystemUIInputModule;
            var hits = new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = position }, hits);
            string hit = hits.Count == 0 ? "none" : hits[0].gameObject.name;
            string point = module != null && module.point != null && module.point.action != null
                ? module.point.action.enabled + "/" + module.point.action.ReadValue<Vector2>() : "missing";
            string click = module != null && module.leftClick != null && module.leftClick.action != null
                ? module.leftClick.action.enabled + "/" + module.leftClick.action.ReadValue<float>() : "missing";
            context.report.inputDiagnostics.Add(button.name + " " + step + ": focused=" + Application.isFocused
                + ", eventFocused=" + events.isFocused + ", requested=" + position + ", mouse=" + mouse.position.ReadValue()
                + ", pointEnabled/value=" + point + ", clickEnabled/value=" + click + ", raycast=" + hit
                + ", screen=" + Screen.width + "x" + Screen.height + ", phase=" + context.controller.Phase
                + ", temporaryBackgroundBehavior=" + InputSystem.settings.backgroundBehavior
                + ", currentMouse=" + (Mouse.current == null ? "none" : Mouse.current.name + "#" + Mouse.current.deviceId)
                + ", enabledMouseDevices=" + EnabledMouseDevices()
                + ", moduleAsset=" + AssetIdentity(module == null ? null : module.actionsAsset)
                + ", pointAction=" + ActionIdentity(module == null ? null : module.point?.action, module)
                + ", clickAction=" + ActionIdentity(module == null ? null : module.leftClick?.action, module));
        }

        private static void PreparePointer(Context context)
        {
            var module = EventSystem.current.currentInputModule as InputSystemUIInputModule;
            Require(module != null && module.actionsAsset != null, "Persistent pointer needs the real UI action asset.");
            foreach (InputAction action in new[] { module.point?.action, module.leftClick?.action })
            {
                Require(action != null && action.enabled && action.actionMap != null
                    && ReferenceEquals(action.actionMap.asset, module.actionsAsset),
                    "Actual UI pointer actions must belong to the enabled module asset: " + ActionIdentity(action, module));
                bool bound = false;
                foreach (InputControl control in action.controls)
                    if (ReferenceEquals(control.device, context.mouse)) { bound = true; break; }
                Require(bound, "UI pointer action lost its persistent virtual mouse binding: " + ActionIdentity(action, module));
            }
        }

        private static string ActionIdentity(InputAction action, InputSystemUIInputModule module)
        {
            if (action == null) return "missing";
            InputActionMap map = action.actionMap;
            var controls = new List<string>();
            foreach (InputControl control in action.controls) controls.Add(control.path + "#" + control.device.deviceId);
            return action.name + ",asset=" + AssetIdentity(map == null ? null : map.asset)
                + ",sameModuleAsset=" + (map != null && module != null && ReferenceEquals(map.asset, module.actionsAsset))
                + ",assetDevices=" + DeviceIdentity(map == null || map.asset == null ? null : map.asset.devices)
                + ",mapDevices=" + DeviceIdentity(map == null ? null : map.devices)
                + ",controls=" + string.Join("|", controls);
        }

        private static string AssetIdentity(InputActionAsset asset) => asset == null ? "none" : asset.name + "#" + asset.GetInstanceID();

        private static string DeviceIdentity(ReadOnlyArray<InputDevice>? devices)
        {
            if (!devices.HasValue) return "all";
            var result = new List<string>();
            foreach (InputDevice device in devices.Value)
                result.Add(device == null ? "null" : device.name + "#" + device.deviceId);
            return string.Join("|", result);
        }

        private static string EnabledMouseDevices()
        {
            var result = new List<string>();
            foreach (InputDevice device in InputSystem.devices)
                if (device is Mouse) result.Add(device.name + "#" + device.deviceId + ":" + device.enabled);
            return string.Join(",", result);
        }

        private static void VerifyLayout(Context context, string field, int count)
        {
            RectTransform row = ReadField<RectTransform>(context.view, field);
            int visible = 0;
            foreach (CharacterCardView card in row.GetComponentsInChildren<CharacterCardView>())
            {
                if (!card.gameObject.activeInHierarchy) continue;
                visible++;
            }
            Require(visible == count, "Visible card count differs from formation.");
            CardFormationLayout formation = field == "allyContainer" ? context.view.AllyFormation : context.view.EnemyFormation;
            CardFormationChecks.VerifyVisualOrder(formation);
            CardFormationChecks.VerifyGeometry(formation);
        }

        private static void VerifyFont(Context context)
        {
            Text text = ReadField<Text>(context.view, "turnText");
            Require(text.font != null, "Battle UI has no font.");
            context.report.font = text.font.name;
            Font fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Require(fallback != null, "The Unity 2022 built-in LegacyRuntime font is unavailable.");
            context.report.builtInFallbackFont = fallback.name;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                context.report.warnings.Add("Null graphics device: Chinese glyph rendering and screenshots were not verified.");
                return;
            }
            const string characters = "回合静置战斗胜利失败剑客腐化史莱姆护甲生命";
            text.font.RequestCharactersInTexture(characters, 18, FontStyle.Normal);
            foreach (char character in characters)
                Require(text.font.HasCharacter(character), "UI font is missing Chinese character " + character);
            Check(context, "Active UI font contains the required Chinese glyphs (visual rendering requires screenshot review)");
        }

        private static void RecordText(Context context)
        {
            foreach (Text text in context.view.GetComponentsInChildren<Text>())
                if (!string.IsNullOrEmpty(text.text)) context.report.textSnapshot.Add(text.gameObject.name + ": " + text.text);
        }

        private static IEnumerator CaptureFormationStates(Context context)
        {
            Vector2 empty = CardFormationChecks.BattlefieldEmptyPoint(context.view);
            InputSystem.QueueStateEvent(context.mouse, new MouseState { position = empty });
            yield return null; yield return null;
            context.view.AllyFormation.ClearPin(); context.view.EnemyFormation.ClearPin();
            context.view.InfoPanel.CloseTooltip();
            yield return new WaitForSecondsRealtime(.35f);
            yield return Capture(context, "CardFormation-01-default");
            yield return PointerClick(context, CardButton(context, context.view.AllyFormation.Cards[1].Unit));
            yield return PointerClick(context, CardButton(context, context.view.EnemyFormation.Cards[1].Unit));
            InputSystem.QueueStateEvent(context.mouse, new MouseState { position = empty });
            yield return null; yield return null;
            context.view.InfoPanel.CloseTooltip();
            yield return Capture(context, "CardFormation-02-both-pinned");
            CharacterCardView hovered = context.view.AllyFormation.Cards[0];
            InputSystem.QueueStateEvent(context.mouse, new MouseState { position = CardFormationChecks.ClickablePoint(hovered) });
            yield return null; yield return null;
            Require(ReferenceEquals(context.view.AllyFormation.HoveredCard, hovered), "Hover capture must use a real isolated pointer.");
            yield return Capture(context, "CardFormation-03-hover-over-pin");
            InputSystem.QueueStateEvent(context.mouse, new MouseState { position = empty });
            yield return null; yield return null;
            context.view.AllyFormation.ClearPin(); context.view.EnemyFormation.ClearPin();
            context.view.InfoPanel.CloseTooltip();
        }

        private static IEnumerator Capture(Context context, string name)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            if (Application.isEditor)
            {
                if (!context.report.warnings.Contains("Editor batch Play Mode screenshots are deferred to the Windows player capture."))
                    context.report.warnings.Add("Editor batch Play Mode screenshots are deferred to the Windows player capture.");
                yield break;
            }
            string directory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(context.reportPath)),
                Path.GetFileNameWithoutExtension(context.reportPath) + "-Screenshots");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".png");
            Canvas.ForceUpdateCanvases();
            // Player initialization and Canvas rendering must both finish before capture.
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            int frames = 0;
            while (!File.Exists(path) && frames++ < 120) yield return null;
            if (File.Exists(path)) context.report.screenshots.Add(path);
            else context.report.warnings.Add("Screenshot was not produced: " + path);
        }

        private static void Check(Context context, string message) { context.report.checks.Add(message); }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

        private static T ReadField<T>(object owner, string field)
        {
            FieldInfo info = owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Require(info != null, "Missing verification binding: " + field);
            return (T)info.GetValue(owner);
        }

        private static void SetField(object owner, string field, object value)
        {
            FieldInfo info = owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Require(info != null, "Missing verification binding: " + field);
            info.SetValue(owner, value);
        }

        public static void WriteReport(BattleVerificationReport report, string path)
        {
            report.completedUtc = DateTime.UtcNow.ToString("O");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path, JsonUtility.ToJson(report, true));
        }
    }
}
#endif
