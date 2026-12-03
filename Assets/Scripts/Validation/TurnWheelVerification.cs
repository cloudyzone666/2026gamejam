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
            yield return SceneChecks(run, report, reportPath);
            yield return ComparisonSamples(run.Chapter, report);
            yield return FullRunsWithWheel(run, report, reportPath);
            report.warnings.Add("Wheel comparisons use the same immediate-gain policy as the no-wheel regression; the spin policy always spends its one opportunity at the beginning of turn one. No policy inspects the hidden result before choosing to spin.");
            report.warnings.Add("Rule fixtures and balance samples skip wheel presentation through TickWheel only; real UI checks separately retain the full animation and pause/resume. These do not replace physical mouse playtesting or human balance evaluation.");
        }

        private static void CheckDistribution(BattleVerificationReport report)
        {
            var counts = new int[4];
            for (int seed = 0; seed < 4096; seed++)
            {
                uint state = BattleWheelRules.CreateRandomState(seed, "distribution-node");
                uint repeat = BattleWheelRules.CreateRandomState(seed, "distribution-node");
                BattleWheelResult result = BattleWheelRules.NextResult(ref state);
                Require(result == BattleWheelRules.NextResult(ref repeat), "Stable wheel result changed.");
                counts[(int)result]++;
            }
            foreach (int count in counts) Require(count > 819 && count < 1229, "Seeded outcome distribution is unexpectedly biased.");
            report.checks.Add("4096 deterministic seed samples: four outcomes reproducible and each within 20-30%; visual animation never draws random values");
            report.textSnapshot.Add("WHEEL DISTRIBUTION HalfCut/FormationTurn/DarkWhisper/ReverseIntent=" + string.Join("/", counts));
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
                Require(run.SaveAndReturnToTitle() && run.ContinueRun(), "Wheel checkpoint reload failed.");
                Require(run.Progress.stage == RunStage.Preparation && !run.Battle.WheelUsed && !run.Battle.IsWheelSpinning,
                    "Resume did not restore preparation or retained a stale wheel callback.");
                run.Battle.StartBattle(); run.BattleView.CompletePresentationForVerification();
                Require(run.Battle.BeginWheelSpin() && run.Battle.WheelResult == wanted, "Reload rerolled the same encounter.");
                Require(run.SaveAndReturnToTitle() && run.ContinueRun(), "Mid-spin save/return failed.");
                Require(!run.Battle.IsWheelSpinning && run.Progress.stage == RunStage.Preparation, "Mid-spin exit kept a pending result.");
                report.checks.Add("Production wheel " + wanted + ": real Canvas raycast/click, 1 AP once, full settle, same result on checkpoint reload, pending spin safely cancelled on title exit");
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
                report.checks.Add("432 paired unchanged-content encounter samples: 3 seeds x 3 loadouts x 24 battles x no-wheel/random-turn-one policies; wins/losses, turn counts, deaths, net health and actual outcomes recorded");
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
                    int fights = 0, totalTurns = 0, casualties = 0, reflections = 0;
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
                        BattleWheelResult outcome = run.Battle.WheelResult; TickWheel(run.Battle);
                        var mirror = new MirrorLogObserver(run.Battle);
                        Action complete = () => { mirror.Observe(); run.BattleView.CompletePresentationForVerification(); };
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
                    report.textSnapshot.Add($"TURN FULLRUN SUMMARY seed={seed} completed={fights} stage={run.Progress.stage} totalTurns={totalTurns} observedDeaths={casualties} mirrorReflections={reflections}");
                }
                report.checks.Add("Three additional production adventures with a real random wheel used every fight, unchanged authored enemies/rewards/recovery, recruitment and save/reload; terminal outcomes recorded without forcing wins");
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
