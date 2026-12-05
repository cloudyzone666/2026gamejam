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
    /// <summary>Real map/menu input against the authored run, confined to an explicitly isolated save directory.</summary>
    public static class BookUiNavigationChecks
    {
        public static IEnumerator Run(RunController run, BattleVerificationReport report, string reportPath)
        {
            string directory = RunVerification.RequireIsolatedSaveDirectory();
            Require(Path.GetDirectoryName(Path.GetFullPath(run.SavePath)) == directory,
                "Navigation fixture must never use the ordinary player save directory.");
            Require(run.IsAtTitle && run.Progress == null && !run.CanContinue && !File.Exists(run.SavePath),
                "Navigation checks need a fresh isolated RunVerification* directory.");
            var module = EventSystem.current.currentInputModule as InputSystemUIInputModule;
            Require(module != null && module.actionsAsset != null, "The real Input System UI module is missing.");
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
            var suspended = new List<InputDevice>();
            try
            {
                InputSystem.settings = settings;
                foreach (InputDevice device in InputSystem.devices)
                {
                    if (!(device is Mouse) && !(device is Keyboard) || !device.enabled) continue;
                    suspended.Add(device);
                    InputSystem.DisableDevice(device);
                }
                mouse = InputSystem.AddDevice<Mouse>("BookNavigationMouse");
                keyboard = InputSystem.AddDevice<Keyboard>("BookNavigationKeyboard");
                actions.devices = new InputDevice[] { mouse, keyboard };
                mouse.MakeCurrent(); keyboard.MakeCurrent();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return Move(mouse, Vector2.zero);
                report.inputDiagnostics.Add("Book navigation: real authored run/save/menu, isolatedDirectory=" + directory +
                    ", virtualMouse=" + mouse.deviceId + ", virtualKeyboard=" + keyboard.deviceId +
                    ", nativeInputSuspended=" + suspended.Count);
                yield return Verify(run, report, reportPath, mouse, keyboard);
            }
            finally
            {
                actions.devices = previousDevices;
                if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
                if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
                InputSystem.settings = previousSettings;
                foreach (InputDevice device in suspended) if (device.added) InputSystem.EnableDevice(device);
                if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
                if (previousKeyboard != null && previousKeyboard.added) previousKeyboard.MakeCurrent();
                UnityEngine.Object.Destroy(settings);
            }
        }

        private static IEnumerator Verify(RunController run, BattleVerificationReport report, string reportPath,
            Mouse mouse, Keyboard keyboard)
        {
            yield return Click(mouse, Read<Button>(run.SaveMenu, "newRun"), report, "New adventure");
            yield return Click(mouse, Read<Button>(run.SaveMenu, "confirmNewRun"), report, "Confirm new adventure");
            Require(!run.IsAtTitle && run.Progress != null && run.Progress.ChoosingStartingBlessing &&
                File.Exists(run.SavePath), "The real new-adventure buttons did not create the isolated opening choice.");
            yield return Click(mouse, Read<Button[]>(run.View, "skillChoices")[0], report, "Select starting blessing");
            yield return Click(mouse, Read<Button[]>(run.View, "recipientChoices")[0], report, "Confirm starting recipient");
            Require(!run.Progress.ChoosingStartingBlessing && run.Progress.stage == RunStage.Map && run.View.MapVisible,
                "The real opening choice did not reach the saved map.");
            Button pause = Read<Button>(run.SaveMenu, "pauseButton");
            Button map = Read<Button>(run.View, "viewMapButton");
            VerifyNavigationControls(run, map, pause);
            List<RunMapNode> choices = run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId);
            Require(choices.Count > 0, "The opening map has no accessible encounter.");
            string nodeId = choices[0].id;
            Button node = null;
            foreach (Button candidate in Read<RectTransform>(run.View, "mapGraph").GetComponentsInChildren<Button>())
                if (candidate.name == "Node_" + nodeId) { node = candidate; break; }
            Require(node != null, "No authored map button exists for the first available node.");
            yield return Click(mouse, node, report, "Enter first encounter");
            run.BattleView.CompletePresentationForVerification();
            yield return null; yield return null;
            Require(run.Progress.stage == RunStage.Preparation && !run.View.MapVisible && run.Battle.CanModifyEquipment,
                "The actual map-node click did not enter preparation.");
            VerifyNavigationControls(run, map, pause);
            string before = JsonUtility.ToJson(run.CaptureParty());
            string route = JsonUtility.ToJson(run.Progress.map);
            yield return Click(mouse, map, report, "Top-left view map");
            Require(run.View.MapVisible && run.Progress.stage == RunStage.Preparation,
                "The relocated map control did not open the current route.");
            yield return RunVerification.Capture(report, reportPath, "BookUiRound2-05-relocated-map");
            yield return Click(mouse, Read<Button>(run.View, "mapBack"), report, "Return to preparation");
            Require(!run.View.MapVisible && run.Battle.CanModifyEquipment && JsonUtility.ToJson(run.CaptureParty()) == before &&
                JsonUtility.ToJson(run.Progress.map) == route, "Returning from the map changed the party, route or preparation state.");
            report.checks.Add("Real isolated pointer input: new/confirmation/starting-blessing/recipient/map-node controls; relocated 130x34 view-map control at (200,-20) opens route preview and the return control restores preparation with identical party and route");

            // Pointer leaves the page first so Esc does not intentionally consume a hover tooltip.
            yield return Move(mouse, new Vector2(Screen.width - 8f, 8f));
            run.BattleView.InfoPanel.CloseTooltip();
            run.View.CloseTransientDetails();
            yield return PressEscape(keyboard);
            Require(run.IsPaused && run.SaveMenu.IsMenuOpen && run.Battle.IsSuspended && !pause.gameObject.activeInHierarchy,
                "Keyboard Esc did not open the pause menu while the visible menu button was removed.");
            yield return RunVerification.Capture(report, reportPath, "BookUiRound2-06-keyboard-pause");
            yield return PressEscape(keyboard);
            Require(!run.IsPaused && !run.SaveMenu.IsMenuOpen && !run.Battle.IsSuspended &&
                JsonUtility.ToJson(run.CaptureParty()) == before && run.Progress.stage == RunStage.Preparation,
                "Keyboard Esc did not resume exactly the same preparation state.");
            run.SaveMenu.Refresh(); run.View.Refresh();
            VerifyNavigationControls(run, map, pause);
            yield return Click(mouse, map, report, "Map after keyboard resume");
            yield return Click(mouse, Read<Button>(run.View, "mapBack"), report, "Return after keyboard resume");
            Require(!run.View.MapVisible && run.Battle.CanModifyEquipment,
                "The relocated map control did not remain usable after the keyboard menu cycle.");
            report.checks.Add("Real isolated Keyboard Escape opens pause and suspends battle, then resumes the same party/preparation without a visible menu button; repeated menu/run Refresh keeps that button hidden and map navigation stays usable");
            report.warnings.Add("Navigation check uses real production input handlers with isolated virtual Input System devices and an explicitly named verification save directory; physical keyboard/mouse feel still requires human review.");
        }

        private static void VerifyNavigationControls(RunController run, Button map, Button pause)
        {
            RectTransform rect = (RectTransform)map.transform;
            Require(rect.anchorMin == new Vector2(0f, 1f) && rect.anchorMax == new Vector2(0f, 1f) &&
                (rect.anchoredPosition - new Vector2(200f, -20f)).sqrMagnitude < .1f &&
                (rect.sizeDelta - new Vector2(130f, 34f)).sqrMagnitude < .1f,
                "View-map control did not take the former top-left menu position and size.");
            Require(pause != null && !pause.gameObject.activeInHierarchy,
                "The removed visible menu button reappeared after a production refresh.");
            foreach (Text label in run.BattleView.GetComponentsInChildren<Text>())
                Require(!label.text.Contains("菜单  Esc"), "The obsolete visible menu label remains on the Canvas.");
        }

        private static IEnumerator Click(Mouse mouse, Button button, BattleVerificationReport report, string operation)
        {
            Require(button != null && button.gameObject.activeInHierarchy && button.IsInteractable(), operation + ": unavailable button.");
            Canvas.ForceUpdateCanvases();
            RectTransform rect = (RectTransform)button.transform;
            Vector2 point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            Require(hits.Count > 0 && (hits[0].gameObject == button.gameObject || hits[0].gameObject.transform.IsChildOf(button.transform)),
                operation + ": actual button center is blocked by " + (hits.Count == 0 ? "nothing" : hits[0].gameObject.name));
            report.inputDiagnostics.Add(operation + ": actual virtual-pointer click at " + point + ", top=" + hits[0].gameObject.name);
            yield return Move(mouse, point);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null; yield return null;
        }

        private static IEnumerator Move(Mouse mouse, Vector2 point)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null; yield return null;
        }

        private static IEnumerator PressEscape(Keyboard keyboard)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null; yield return null;
        }

        private static T Read<T>(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Require(field != null, "Missing actual scene binding: " + name);
            return (T)field.GetValue(owner);
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("Book UI navigation: " + message);
        }
    }
}
#endif
