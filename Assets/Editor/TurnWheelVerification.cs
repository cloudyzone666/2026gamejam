using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CardCards.Validation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CardCards.Editor
{
    /// <summary>Real Play Mode run suite. This entry owns batch exit; do not pass -quit.</summary>
    [InitializeOnLoad]
    public static class TurnWheelVerification
    {
        private const string RunningKey = "CardCards.TurnWheelVerification.Running";
        private static BattleVerificationReport report;
        private static Stack<IEnumerator> stack;
        private static int previousFrame = -1;
        private static double deadline;
        private static string ReportPath => Argument("-turnVerificationReport", "Logs/TurnWheelVerification-PlayMode.json");

        static TurnWheelVerification()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (SessionState.GetBool(RunningKey, false)) EditorApplication.delayCall += ResumeAfterReload;
        }

        [MenuItem("Card Cards/Verification/Run Turn Wheel Play Mode Verification")]
        public static void RunPlayMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Start run verification from Edit Mode.");
            CardCards.Validation.RunVerification.RequireIsolatedSaveDirectory();
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            SessionState.SetBool(RunningKey, true);
            EditorApplication.EnterPlaymode();
        }

        private static void ResumeAfterReload()
        {
            if (SessionState.GetBool(RunningKey, false) && EditorApplication.isPlaying) Begin();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(RunningKey, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode) Begin();
            else if (state == PlayModeStateChange.ExitingPlayMode && report != null)
                Finish(new InvalidOperationException("Play Mode exited before run verification completed."));
        }

        private static void Begin()
        {
            if (stack != null) return;
            report = new BattleVerificationReport { source = "Unity Editor real Play Mode run suite" };
            stack = new Stack<IEnumerator>();
            stack.Push(CardCards.Validation.TurnWheelVerification.Suite(report, Path.GetFullPath(ReportPath)));
            previousFrame = -1;
            deadline = EditorApplication.timeSinceStartup + 600d;
            Application.logMessageReceived += ReceiveLog;
            EditorApplication.update += Update;
        }

        private static void Update()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            if (EditorApplication.timeSinceStartup > deadline)
            { Finish(new TimeoutException("Run verification exceeded 600 seconds.")); return; }
            if (!EditorApplication.isPlaying || previousFrame == Time.frameCount) return;
            previousFrame = Time.frameCount;
            try
            {
                while (stack.Count > 0)
                {
                    IEnumerator iterator = stack.Peek();
                    if (!iterator.MoveNext()) { stack.Pop(); continue; }
                    if (iterator.Current is IEnumerator nested) { stack.Push(nested); continue; }
                    return;
                }
                Finish(null);
            }
            catch (Exception exception) { Finish(exception); }
        }

        private static void ReceiveLog(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                report.runtimeErrors.Add(message + "\n" + trace);
        }

        private static void Finish(Exception failure)
        {
            SessionState.SetBool(RunningKey, false);
            EditorApplication.update -= Update;
            Application.logMessageReceived -= ReceiveLog;
            if (report == null) report = new BattleVerificationReport { source = "Unity Editor real Play Mode run suite" };
            if (failure != null) report.failure = failure.ToString();
            if (stack != null)
                while (stack.Count > 0)
                    try { (stack.Pop() as IDisposable)?.Dispose(); }
                    catch (Exception exception) { report.runtimeErrors.Add("Run fixture cleanup: " + exception); }
            stack = null;
            report.success = string.IsNullOrEmpty(report.failure) && report.runtimeErrors.Count == 0;
            CardCards.Validation.RunVerification.WriteReport(report, ReportPath);
            if (Application.isBatchMode) EditorApplication.Exit(report.success ? 0 : 1);
            else
            {
                EditorApplication.ExitPlaymode();
                Debug.Log("Run verification " + (report.success ? "passed" : "failed") + ": " + Path.GetFullPath(ReportPath));
            }
        }

        private static string Argument(string name, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
            return fallback;
        }
    }
}
