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
using UnityEngine.UI;

namespace CardCards.Validation
{
    // Opt-in, new-rules-only runner. Ordinary player saves are never read or written.
    public sealed class BlessingVerification : MonoBehaviour
    {
        private BattleVerificationReport report;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "--blessing-smoke") < 0) return;
            Application.runInBackground = true;
            try { RunVerification.RequireIsolatedSaveDirectory(); }
            catch { foreach (RunController run in FindObjectsOfType<RunController>()) run.enabled = false; }
            new GameObject("Blessing Verification").AddComponent<BlessingVerification>();
        }
        private IEnumerator Start()
        {
            report = new BattleVerificationReport { source = "Windows Development Player blessing suite" };
            Application.logMessageReceived += OnLog;
            var stack = new Stack<IEnumerator>();
            stack.Push(Suite(report, Argument("-blessingVerificationReport", "Logs/BlessingVerification-Player.json")));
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
            RunVerification.WriteReport(report, Argument("-blessingVerificationReport", "Logs/BlessingVerification-Player.json"));
            Application.logMessageReceived -= OnLog;
            Application.Quit(report.success ? 0 : 1);
        }
        private void OnLog(string message, string trace, LogType kind)
        { if (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert) report.runtimeErrors.Add(message + "\n" + trace); }

        public static IEnumerator Suite(BattleVerificationReport report, string reportPath)
        {
            string isolated = RunVerification.RequireIsolatedSaveDirectory();
            report.unityVersion = Application.unityVersion;
            report.graphicsDevice = SystemInfo.graphicsDeviceType.ToString();
            report.screenWidth = Screen.width; report.screenHeight = Screen.height;
            float deadline = Time.realtimeSinceStartup + 30;
            RunController run;
            while ((run = UnityEngine.Object.FindObjectOfType<RunController>()) == null || !run.IsInitialized)
            { Require(Time.realtimeSinceStartup < deadline, "SampleScene did not initialize."); yield return null; }
            Require(Path.GetDirectoryName(Path.GetFullPath(run.SavePath)) == isolated, "Scene uses a non-isolated save path.");
            Require(run.Chapter.skills.Length == 19, "Chapter must reference exactly nineteen approved blessings.");
            foreach (SkillDefinition blessing in run.Chapter.skills)
                Require(blessing != null && blessing.TryValidate(out _), "Invalid authored blessing.");
            Require(run.Chapter.partyTemplate.TryValidate(out _), "Invalid authored party.");
            Require(EventSystem.current != null, "Missing scene EventSystem.");
            while (!(EventSystem.current.currentInputModule is InputSystemUIInputModule))
            { Require(Time.realtimeSinceStartup < deadline, "Missing New Input System UI module."); yield return null; }
            yield return RunVerification.Capture(report, reportPath, "Blessings-01-title");
            RunServiceChecks.RunAll();
            report.checks.Add("RunServiceChecks: 512 seeded maps, enemy-template health budgets, weighted distinct blessing rewards, save checksums/backups and recovery safety; permanent-death snapshots discard owned equipment/blessings, preserve surviving items, allow later recruitment and save terminal Lost with an empty party");
            run.StartNewRun(141);
            Require(run.Progress != null && run.Progress.formatVersion == 4 && run.Battle.Allies.Count == 1,
                "New rules must create an isolated v4 one-person adventure.");
            Require(run.Progress.ChoosingStartingBlessing && run.Progress.startingBlessingOptions.Count == 3,
                "New run must expose three starting blessing choices.");
            string starterOptions = string.Join("|", run.Progress.startingBlessingOptions);
            Require(run.SaveAndReturnToTitle() && run.ContinueRun(), "Could not reload starting blessing checkpoint.");
            Require(run.Progress.ChoosingStartingBlessing && starterOptions == string.Join("|", run.Progress.startingBlessingOptions),
                "Save/reload changed starting choices.");
            AssertStartingUi(run);
            yield return RunVerification.Capture(report, reportPath, "Blessings-02-starting-choice");
            yield return SelectStartingViaUi(run, report, reportPath);
            RunMapNode node = run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId)[0];
            Require(run.EnterNode(node.id), "Could not enter authored first encounter: " + run.LastMessage);
            while (run.Battle.IsPresenting) yield return null;
            Require(run.Progress.stage == RunStage.Preparation && run.BattleView.InfoPanel != null,
                "Preparation / production book binding is incomplete.");
            yield return RunVerification.Capture(report, reportPath, "Blessings-03-preparation");
            string description = (string)typeof(BattleInfoPanelView).GetMethod("DescribeCharacter", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(run.BattleView.InfoPanel, new object[] { run.Battle.Allies[0] });
            Require(description.Contains("静置祝福") && description.Contains("旋转祝福") && description.Contains("翻面祝福") && description.Contains("治疗次数"),
                "Production character inspection does not show three blessing slots and healing charges.");
            run.BattleView.InfoPanel.PreviewCharacter(run.Battle.Allies[0], run.BattleView, new Vector2(Screen.width / 2, Screen.height / 2));
            yield return RunVerification.Capture(report, reportPath, "Blessings-04-three-slots");
            run.BattleView.InfoPanel.CloseTooltip();
            Require(run.Save() && File.Exists(run.SavePath), "New run could not save.");
            report.checks.Add("Real SampleScene: v4 isolated Turn run, 19 authored blessings, preparation UI, New Input System, three-slot inspection and saved file");
            yield return CheckMapBackgrounds(run, report, reportPath, isolated);
            SkillRuleChecks.Run(report.checks);
            yield return CheckRules(run.Chapter, report);
            yield return CheckSceneBattle(run, report, reportPath);
            yield return BalanceSamples(run.Chapter, report);
            yield return FullRunSamples(run, report);
            report.warnings.Add("Balance samples are fresh-party encounter cross-sections with a deterministic heuristic, not full-run reward simulations or human playability evidence. No enemy HP or authored attack values are reduced.");
            report.warnings.Add("UI bindings and production descriptions were checked; physical pointer feel, layout readability and subjective surprise still require human playtesting.");
            report.checks.Add("Blessing suite completed; old FourActions and pressure-budget checks intentionally excluded because their rules are superseded.");
        }

        private static IEnumerator CheckMapBackgrounds(RunController run, BattleVerificationReport report, string reportPath, string isolated)
        {
            RunProgress original = run.Progress;
            RunSaveService originalSaves = Get<RunSaveService>(run, "saves");
            var fixtureSaves = new RunSaveService(Path.Combine(isolated, "map-background-fixture-" + Guid.NewGuid().ToString("N")));
            var path = new List<RunMapNode>();
            RunMapNode node = original.map.GetAvailableNodes(null)[0];
            while (node != null)
            {
                path.Add(node);
                node = node.nextIds.Count == 0 ? null : original.map.GetNode(node.nextIds[0]);
            }
            Require(path.Count == 24, "Background fixture needs a connected 24-battle route.");
            try
            {
                foreach (int fight in new[] { 1, 8, 9, 16, 17, 24 })
                {
                    RunProgress preparation = BackgroundProbe(run, original, path, fight);
                    Require(preparation.TryValidate(out string preparationValidation), "Invalid background battle " + fight + " fixture: " + preparationValidation);
                    Set(run, "<Progress>k__BackingField", preparation);
                    run.View.Refresh();
                    AssertMapBackground(run, (fight - 1) / 8, "battle " + fight);
                }

                RunProgress bossReward = BackgroundProbe(run, original, path, 8);
                bossReward.completedNodeIds.Add(path[7].id);
                bossReward.stage = RunStage.Rewards;
                bossReward.rewards = new RunRewardState { nodeId = path[7].id, recruitRequired = true };
                foreach (AllyDefinition ally in run.Chapter.partyTemplate.allies)
                    if (bossReward.rewards.recruitOptions.Count < 3) bossReward.rewards.recruitOptions.Add(ally.contentId);
                foreach (SkillDefinition blessing in run.Chapter.skills)
                    if (bossReward.rewards.recruitBlessingOptions.Count < 3) bossReward.rewards.recruitBlessingOptions.Add(blessing.contentId);
                Require(bossReward.TryValidate(out string rewardValidation), "Invalid Boss reward background fixture: " + rewardValidation);
                Set(run, "<Progress>k__BackingField", bossReward);
                run.View.Refresh();
                AssertMapBackground(run, 0, "battle 8 Boss recruitment reward");

                RunProgress nextMap = BackgroundProbe(run, original, path, 9);
                nextMap.stage = RunStage.Map;
                nextMap.currentNodeId = path[7].id;
                nextMap.rewards = JsonUtility.FromJson<RunRewardState>(JsonUtility.ToJson(bossReward.rewards));
                nextMap.rewards.equipmentResolved = nextMap.rewards.skillResolved = true;
                nextMap.rewards.recruitResolved = nextMap.rewards.recruitBlessingResolved = true;
                nextMap.rewards.chosenRecruitId = nextMap.party.allies[nextMap.party.allies.Count - 1].definitionId;
                nextMap.rewards.chosenRecruitBlessingId = nextMap.rewards.recruitBlessingOptions[0];
                SkillDefinition recruitedBlessing = run.Chapter.FindSkill(nextMap.rewards.chosenRecruitBlessingId);
                nextMap.party.allies[nextMap.party.allies.Count - 1].blessingIds[(int)recruitedBlessing.triggers[0].action] = recruitedBlessing.contentId;
                Require(nextMap.TryValidate(out string mapValidation), "Invalid next-map background fixture: " + mapValidation);
                Set(run, "<Progress>k__BackingField", nextMap);
                run.View.Refresh();
                AssertMapBackground(run, 1, "map after battle 8 Boss");
                Require(Get<Text>(run.View, "mapTitle").text.Contains("汹涌暗泉"), "Second map title lost its supplied name.");

                Set(run, "saves", fixtureSaves);
                foreach (int fight in new[] { 9, 17 })
                {
                    RunProgress fixture = BackgroundProbe(run, original, path, fight);
                    Require(fixture.TryValidate(out string validation), "Invalid background save fixture: " + validation);
                    Require(fixtureSaves.Save(fixture, out string saveError), "Could not save background fixture: " + saveError);
                    // Keep the wrong stage visible before loading so a stale Sprite cannot pass this check.
                    Get<Image>(run.View, "stageBackground").sprite = Get<Sprite[]>(run.View, "stageBackgrounds")[0];
                    Require(run.Resume(), "Production Resume could not load background fixture: " + run.MenuMessage);
                    AssertMapBackground(run, (fight - 1) / 8, "resumed battle " + fight + " preparation");
                    Require(run.Progress.stage == RunStage.Preparation && run.CurrentNode.layer == fight - 1,
                        "Production Resume changed the background fixture checkpoint.");
                    yield return RunVerification.Capture(report, reportPath, fight == 9 ? "Blessings-04b-dark-spring" : "Blessings-04c-skeleton-lair");
                }
                report.checks.Add("Real RunView.Refresh selects supplied stage backgrounds at battles 1/8/9/16/17/24; battle 8 Boss rewards retain forest, next map uses Dark Spring; production save/Resume restores battle 9/17 backgrounds and non-blocking Image bindings");
            }
            finally
            {
                Set(run, "saves", originalSaves);
                Set(run, "<Progress>k__BackingField", original);
                Require(run.Resume(), "Could not restore original preparation after background probes: " + run.MenuMessage);
            }
        }

        private static RunProgress BackgroundProbe(RunController run, RunProgress source, List<RunMapNode> path, int fight)
        {
            var progress = new RunProgress
            {
                runId = source.runId, seed = source.seed, randomState = source.randomState, map = source.map,
                stage = RunStage.Preparation, currentNodeId = path[fight - 1].id, party = source.party.Clone()
            };
            for (int i = 0; i < fight - 1; i++) progress.completedNodeIds.Add(path[i].id);
            int partySize = RunProgress.ExpectedPartySize(fight - 1);
            foreach (AllyDefinition ally in run.Chapter.partyTemplate.allies)
            {
                if (progress.party.allies.Count >= partySize) break;
                if (progress.party.allies.Exists(saved => saved.definitionId == ally.contentId)) continue;
                progress.party.allies.Add(new RunAllySnapshot
                {
                    definitionId = ally.contentId, instanceId = Guid.NewGuid().ToString("N"),
                    formationIndex = progress.party.allies.Count, health = ally.baseHealth
                });
            }
            Require(progress.party.allies.Count == partySize, "Background fixture is missing recruitment templates.");
            return progress;
        }

        private static void AssertMapBackground(RunController run, int stage, string context)
        {
            string[] names = { "ForestBackground", "汹涌暗泉", "骷髅巢穴" };
            Image background = Get<Image>(run.View, "stageBackground");
            Sprite[] sprites = Get<Sprite[]>(run.View, "stageBackgrounds");
            Require(background != null && sprites != null && sprites.Length == 3 && sprites[stage] != null,
                "Missing map background bindings at " + context);
            Require(background.sprite == sprites[stage] && background.sprite.name == names[stage] &&
                background.sprite.texture != null && !background.raycastTarget && background.preserveAspect &&
                background.transform.GetSiblingIndex() == 0,
                "Wrong supplied map background, rendering settings or UI blocking at " + context);
        }

        private static IEnumerator CheckRules(RunChapterDefinition chapter, BattleVerificationReport report)
        {
            var host = new GameObject("Blessing Isolated Rule Controller");
            BattleController battle = host.AddComponent<BattleController>();
            Set(battle, "enemyActionDelay", 0f);
            try
            {
                BattleUnitState solo = FixtureActor();
                Restore(battle, new[] { solo }, new[] { Enemy(500) });
                battle.StartBattle();
                Require(battle.ActionPoints == 2, "Solo party must receive 2 AP.");
                Act(battle, solo, BattleActionKind.Flip);
                Require(solo.IsBack && battle.ActionPoints == 0 && battle.Phase == BattlePhase.PlayerTurn,
                    "Solo flip must be affordable and AP0 must wait for manual end.");
                battle.SelectAlly(solo);
                Require(!battle.CanBeginAction(BattleActionKind.Flip, out _), "Repeated flip accepted.");
                battle.EndPlayerTurn();
                yield return WaitForPlayer(battle);
                Require(solo.IsBack && battle.ActionPoints == 2, "Back form did not persist into next turn.");
                Act(battle, solo, BattleActionKind.Standby);
                Require(solo.HasUsedStandby && battle.Phase == BattlePhase.PlayerTurn, "Back-form standby was unavailable.");
                battle.SelectAlly(solo);
                Require(!battle.CanBeginAction(BattleActionKind.Flip, out _), "Standby did not lock further form actions.");
                report.checks.Add("Solo 2 AP flip, back-form standby, per-turn flip limit, standby closes actor, AP0 manual end");

                var party = new[] { FixtureActor(), FixtureActor(), FixtureActor(), FixtureActor() };
                Restore(battle, party, new[] { Enemy(500) }); battle.StartBattle();
                Act(battle, party[0], BattleActionKind.Flip); Act(battle, party[1], BattleActionKind.Flip);
                Require(battle.ActionPoints == 0 && battle.Phase == BattlePhase.PlayerTurn, "AP0 auto-ended player turn.");
                Act(battle, party[2], BattleActionKind.Standby);
                Require(party[2].HasUsedStandby && battle.Phase == BattlePhase.PlayerTurn, "Unused ally lost free standby at AP0.");
                report.checks.Add("Four-party AP0 retains unused ally free standby; only explicit end advances the side");

                solo = FixtureActor();
                solo.GainArmor(1000); solo.Rotate();
                Require(solo.CurrentArmor == 1000, "Temporary shield was capped or lost on form change.");
                Restore(battle, new[] { solo }, new[] { Enemy(500) }); battle.StartBattle();
                Require(solo.CurrentArmor == 0, "New battle did not clear temporary shield.");
                solo.GainArmor(15); battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Require(solo.CurrentArmor == 0, "Shield did not expire at next allied turn.");
                report.checks.Add("Temporary shields are uncapped, survive form change, clear at battle and next allied turn boundaries");

                solo = FixtureActor();
                Require(solo.TryEquipSkill(chapter.FindSkill("blessing_soothe"), out _), "Could not equip authored healing blessing.");
                Restore(battle, new[] { solo }, new[] { Enemy(500) }); battle.StartBattle();
                Act(battle, solo, BattleActionKind.Standby);
                Require(solo.HealingChargesRemaining == 2, "Full-health healing consumed a charge.");
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                solo.ApplyDamage(30); int initialHealth = solo.CurrentHealth;
                Act(battle, solo, BattleActionKind.Standby);
                Require(solo.CurrentHealth == initialHealth + solo.Support && solo.HealingChargesRemaining == 1,
                    "Healing must read support and consume one charge.");
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Act(battle, solo, BattleActionKind.Standby);
                Require(solo.HealingChargesRemaining == 0, "Second healing did not consume final charge.");
                int afterTwo = solo.CurrentHealth;
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Act(battle, solo, BattleActionKind.Standby);
                Require(solo.CurrentHealth == afterTwo && solo.HealingChargesRemaining == 0, "Exhausted healing still restored health.");
                report.checks.Add("Authored healing blessing: full health is free, injured targets consume one charge, two per battle, later healing suppressed");

                solo = FixtureActor();
                solo.TryEquipSkill(chapter.FindSkill("blessing_sharp"), out _);
                Restore(battle, new[] { solo }, new[] { Enemy(500) }); battle.StartBattle();
                BattleUnitState enemy = battle.Enemies[0]; enemy.ApplyVulnerability();
                Act(battle, solo, BattleActionKind.Standby);
                Require(enemy.CurrentHealth == 491 && !enemy.HasVulnerability,
                    "Vulnerability must add +4 once to the blessing's replacement damage (5+4).");
                solo = FixtureActor(); solo.TryEquipSkill(chapter.FindSkill("blessing_opening"), out _);
                Restore(battle, new[] { solo }, new[] { Enemy(500) }); battle.StartBattle();
                enemy = battle.Enemies[0]; Act(battle, solo, BattleActionKind.Standby);
                Require(enemy.CurrentHealth == 495 && enemy.HasVulnerability,
                    "Newly applied vulnerability must not be consumed by its own action.");
                enemy.ApplyVulnerability(); enemy.AdvanceVulnerability();
                Require(enemy.HasVulnerability, "Vulnerability expired before next player opportunity.");
                enemy.AdvanceVulnerability(); Require(!enemy.HasVulnerability, "Vulnerability failed to expire.");
                report.checks.Add("Vulnerability: +4 once across damage effects, no self-consumption on application, refresh without stacks, expires after next opportunity");

                solo = FixtureActor(); solo.TryEquipSkill(chapter.FindSkill("blessing_resolve"), out _);
                Restore(battle, new[] { solo }, new[] { Enemy(500) }); battle.StartBattle();
                battle.Enemies[0].ApplyVulnerability(); Act(battle, solo, BattleActionKind.Standby);
                Require(solo.CurrentArmor == solo.Defense, "Resolve failed to reward an action-start vulnerable target after consuming its mark.");
                solo = FixtureActor(); solo.TryEquipSkill(chapter.FindSkill("blessing_resolve"), out _);
                Restore(battle, new[] { solo }, new[] { Enemy(500) }); battle.StartBattle();
                Act(battle, solo, BattleActionKind.Standby);
                Require(solo.CurrentArmor == 0, "Resolve granted conditional shield without a vulnerable target.");
                solo = FixtureActor(); BattleUnitState partner = FixtureActor();
                solo.TryEquipSkill(chapter.FindSkill("blessing_bastion"), out _);
                Restore(battle, new[] { solo, partner }, new[] { Enemy(500) }); battle.StartBattle();
                int destinationShield = solo.GetDefense(solo.FrontBottom);
                Act(battle, solo, BattleActionKind.Rotate);
                Require(solo.CurrentArmor == destinationShield + destinationShield * 3 / 2 &&
                    partner.CurrentArmor == destinationShield / 2,
                    "Bastion must shield self once at 150% plus profession, and only other allies at 50%.");
                report.checks.Add("Authored conditional blessings: Resolve uses action-start vulnerability and Bastion excludes self from its other-allies effect");

                var charger = new BattleUnitState(new EnemyDefinition { maxHealth = 100, maxArmor = 0, archetype = EnemyArchetype.Charger,
                    attackDamage = 2, heavyDamage = 8, breakThreshold = 6, shieldValue = 4, supportBonus = 2 });
                charger.BeginCharge(); charger.GainArmor(4); charger.ApplyDamage(8);
                Require(charger.ChargeDamage == 4 && !charger.HasVulnerability, "Absorbed shield damage counted toward charge break.");
                charger.ApplyDamage(2);
                Require(charger.ChargeDamage == 6 && charger.HasVulnerability, "Life damage at break threshold did not interrupt.");
                report.checks.Add("Charge break counts actual life damage, ignores shield absorption and grants vulnerability exactly at threshold");

                solo = FixtureActor();
                var bossSource = new EnemyDefinition { name = "Phase transition regression", maxHealth = 100, maxArmor = 0,
                    archetype = EnemyArchetype.BossFinal, phasedBoss = true, attackDamage = 4, heavyDamage = 12,
                    breakThreshold = 6, shieldValue = 4, supportBonus = 2, attackRange = 7 };
                Restore(battle, new[] { solo }, new[] { bossSource }); battle.StartBattle();
                BattleUnitState boss = battle.Enemies[0];
                Require(boss.NextIntentKind == EnemyIntentKind.Attack && boss.NextIntentAmount == 4,
                    "Final boss must initially expose its normal attack.");
                boss.ApplyDamage(50);
                Require(boss.CurrentHealth == 50 && boss.NextIntentKind == EnemyIntentKind.Attack && boss.NextIntentAmount == 4 &&
                    boss.NextIntentDescription.Contains("当前意图结算后进入阶段二"),
                    "Crossing 50% changed an already advertised boss action instead of scheduling phase two.");
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Require(solo.CurrentHealth == 96 && boss.NextIntentKind == EnemyIntentKind.Charge &&
                    boss.NextIntentDescription.StartsWith("阶段二") && !boss.NextIntentDescription.Contains("当前意图结算后"),
                    "Phase transition must execute exactly the advertised attack once, then expose phase-two charge.");
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Require(solo.CurrentHealth == 96 && boss.IsCharging && boss.NextIntentKind == EnemyIntentKind.Attack && boss.NextIntentAmount == 12,
                    "Phase-two entry inserted damage, skipped charge, or failed to advertise the following heavy attack.");
                report.checks.Add("Final boss 50% phase regression: advertised attack survives threshold crossing, commits once, then phase-two charge and next heavy attack are exposed without an inserted action");

                solo = FixtureActor(); Restore(battle, new[] { solo }, new[] { bossSource }); battle.StartBattle();
                boss = battle.Enemies[0];
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Require(boss.NextIntentKind == EnemyIntentKind.Charge && !boss.IsCharging && solo.CurrentHealth == 96,
                    "Charge-threshold fixture did not reach the advertised first-phase charge.");
                boss.ApplyDamage(50);
                Require(boss.NextIntentKind == EnemyIntentKind.Charge && boss.NextIntentDescription.Contains("当前意图结算后进入阶段二"),
                    "Crossing 50% during advertised charge changed the queued action.");
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Require(solo.CurrentHealth == 96 && boss.IsCharging && boss.NextIntentKind == EnemyIntentKind.Attack &&
                    boss.NextIntentAmount == 12 && boss.ChargeDamage == 0,
                    "Phase transition after charge must carry the existing charge into heavy attack instead of advertising a second charge.");
                boss.ApplyDamage(6);
                Require(boss.ChargeDamage == 6 && boss.HasVulnerability && boss.NextIntentKind == EnemyIntentKind.Recover,
                    "Threshold damage failed to interrupt the carried charge.");
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Require(solo.CurrentHealth == 96 && !boss.IsCharging && boss.ChargeDamage == 6,
                    "Interrupted carried charge dealt heavy damage or reset its break progress through a duplicate charge.");
                report.checks.Add("Final boss charge-boundary regression: advertised charge survives 50%, carries into heavy intent once, threshold life damage interrupts to recovery, no duplicate charge/reset or heavy damage");

                var shortRange = new BattleUnitState(new AllyDefinition { baseHealth = 100, baseArmor = 0, attackRange = 1 });
                Require(shortRange.TryEquipSkill(chapter.FindSkill("blessing_sweep"), out _), "Could not equip authored all-enemy blessing.");
                Restore(battle, new[] { shortRange }, new[] { Enemy(1), Enemy(50) }); battle.StartBattle();
                Require(battle.CanReach(shortRange, battle.Enemies[0]) && !battle.CanReach(shortRange, battle.Enemies[1]),
                    "All-target range fixture must begin with only the front enemy reachable.");
                Act(battle, shortRange, BattleActionKind.Rotate);
                Require(!battle.Enemies[0].IsAlive && battle.Enemies[1].CurrentHealth == 50 &&
                    battle.CanReach(shortRange, battle.Enemies[1]),
                    "One all-target step swept an enemy that entered range only after its front target died.");
                report.checks.Add("All-enemy step snapshots eligible range: front kill compacts formation, but the same step never sweeps previously unreachable rear enemies");

                solo = FixtureActor();
                var supporter = new EnemyDefinition { name = "Self empowerment regression", maxHealth = 100, maxArmor = 0,
                    archetype = EnemyArchetype.Support, attackDamage = 2, heavyDamage = 8, breakThreshold = 6,
                    shieldValue = 4, supportBonus = 2, attackRange = 7 };
                Restore(battle, new[] { solo }, new[] { supporter }); battle.StartBattle();
                BattleUnitState support = battle.Enemies[0];
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Require(solo.CurrentHealth == 98 && support.NextIntentKind == EnemyIntentKind.Empower,
                    "Single support did not reach its scheduled empowerment after normal attack.");
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Require(solo.CurrentHealth == 98 && support.NextIntentKind == EnemyIntentKind.Recover,
                    "Self empowerment should not deal damage or skip recovery.");
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Require(solo.CurrentHealth == 98 && support.NextIntentKind == EnemyIntentKind.Attack && support.NextIntentAmount == 4,
                    "Self empowerment expired on its own casting action instead of surviving recovery into the next attack.");
                battle.EndPlayerTurn(); yield return WaitForPlayer(battle);
                Require(solo.CurrentHealth == 94, "Single support's following real attack did not include its +2 self buff.");
                report.checks.Add("Single support self empowerment: casting action preserves duration, recovery consumes one future action, following real attack applies +2 damage");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static IEnumerator CheckSceneBattle(RunController run, BattleVerificationReport report, string reportPath)
        {
            BattleController battle = run.Battle;
            float previousDelay = Get<float>(battle, "enemyActionDelay");
            Set(battle, "enemyActionDelay", 0f);
            try
            {
                BattleUnitState actor = battle.Allies[0];
                var originalBlessings = new SkillDefinition[actor.Blessings.Count];
                for (int i = 0; i < originalBlessings.Length; i++) originalBlessings[i] = actor.Blessings[i];
                try
                {
                    SkillDefinition mirrorBlade = run.Chapter.FindSkill("blessing_mirror_blade");
                    Require(actor.Attack == 8 && mirrorBlade != null && actor.TryEquipSkill(mirrorBlade, out _),
                        "Production mirror-blade hover needs the unchanged attack-8 starter and authored blessing.");
                    battle.SelectAlly(actor);
                    run.BattleView.InfoPanel.InspectUnit(actor);
                    run.View.Refresh();
                    Button oldSlot = Get<Button>(run.View, "equippedSkillButton");
                    Require(oldSlot != null && !oldSlot.gameObject.activeSelf,
                        "The redundant lower-left blessing slot reappeared during production refresh.");
                    BattleInfoPanelView info = run.BattleView.InfoPanel;
                    info.CloseTooltip();
                    Button flipButton = Get<Button>(run.BattleView, "flipButton");
                    info.PreviewAction(BattleActionKind.Flip, flipButton, new Vector2(Screen.width * .7f, Screen.height * .45f));
                    string description = (string)typeof(BattleInfoPanelView)
                        .GetMethod("DescribeAction", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(info, new object[] { BattleActionKind.Flip });
                    string body = Get<Text>(info.Tooltip, "bodyText").text;
                    Require(info.Tooltip.IsVisible && body == description && body.Contains("镜刃") && body.Contains("伤害12") &&
                        body.Contains(mirrorBlade.description) && !System.Text.RegularExpressions.Regex.IsMatch(body, @"射程\s*\d"),
                        "Real flip hover must include mirror blade's effect, show final damage12 once, and omit range numbers.");
                    Require(body.IndexOf("伤害12", StringComparison.Ordinal) == body.LastIndexOf("伤害12", StringComparison.Ordinal),
                        "Production mirror-blade hover repeated its final single-target damage.");
                    report.textSnapshot.Add("PRODUCTION MIRROR-BLADE HOVER: " + body.Replace('\n', '|'));
                    yield return RunVerification.Capture(report, reportPath, "PlaytestFixes-mirror-blade-hover");
                    report.checks.Add("Production preparation hover: temporary authored mirror blade on the selected attack-8 starter shows its effect and one final damage12, no range numbers; lower-left blessing slot stays hidden after RunView.Refresh; original blessings restored without save operations");
                }
                finally
                {
                    actor.RestoreBlessings(originalBlessings);
                    run.BattleView.InfoPanel.CloseTooltip();
                    run.BattleView.Refresh();
                }
                int originalMaximum = battle.Allies[0].MaxHealth;
                battle.StartBattle();
                while (battle.IsPresenting) yield return null;
                yield return RunVerification.Capture(report, reportPath, "Blessings-05-battle-intent");
                BattleUnitState inspectedEnemy = battle.Enemies[0];
                run.BattleView.InfoPanel.PreviewEnemy(inspectedEnemy, run.BattleView,
                    new Vector2(Screen.width * .65f, Screen.height * .35f));
                string enemyBody = Get<Text>(run.BattleView.InfoPanel.Tooltip, "bodyText").text;
                Require(run.BattleView.InfoPanel.Tooltip.IsVisible && enemyBody.Contains("普攻前排 4") &&
                    enemyBody.Contains("普攻 4 → 重击 8 → 恢复") && enemyBody.Contains("射程 2"),
                    "Production enemy details must explain current attack, the 4/8 cycle and role range.");
                yield return RunVerification.Capture(report, reportPath, "PlaytestFixes-enemy-details");
                run.BattleView.InfoPanel.CloseTooltip();
                report.checks.Add("Production enemy details explain ordinary 4/heavy 8/recovery and melee range 2; action damage and UI bindings retained");
                int healthBeforeFinalAction = battle.Allies[0].CurrentHealth;
                yield return AutomatedBattle(battle, () => healthBeforeFinalAction = battle.Allies[0].CurrentHealth);
                Require(battle.Phase == BattlePhase.Victory, "Authored first encounter failed basic policy.");
                while (battle.IsPresenting) yield return null;
                Require(run.Progress.stage == RunStage.Rewards && run.Progress.completedNodeIds.Count == 1,
                    "Real first encounter did not reach reward settlement.");
                Require(battle.Allies[0].CurrentHealth <= originalMaximum && battle.Allies[0].CurrentArmor == 0,
                    "Settlement exceeded life cap or kept shield.");
                Require(battle.Allies[0].CurrentHealth == Mathf.Min(originalMaximum, healthBeforeFinalAction + 2),
                    "Ordinary victory did not apply exactly two life recovery capped at maximum.");
                Require(run.Progress.rewards.skillOptions.Count == 3 && run.Progress.rewards.equipmentOptions.Count == 3,
                    "Real rewards must contain three choices per group.");
                yield return RunVerification.Capture(report, reportPath, "Blessings-06-rewards");
                Require(run.ClaimSkill(run.Progress.rewards.skillOptions[0], 0), "Could not install real blessing reward: " + run.LastMessage);
                run.SkipEquipment(); run.ContinueAfterRewards();
                Require(run.Progress.stage == RunStage.Map && run.Save(), "Reward continuation/save failed.");
                report.checks.Add("Production first encounter, unchanged enemy HP, win/recovery/reward transition, real blessing claim, map continuation and saved snapshot");
            }
            finally { Set(battle, "enemyActionDelay", previousDelay); }
        }

        private static IEnumerator BalanceSamples(RunChapterDefinition chapter, BattleVerificationReport report)
        {
            var host = new GameObject("Blessing Balance Samples");
            BattleController battle = host.AddComponent<BattleController>(); Set(battle, "enemyActionDelay", 0f);
            try
            {
                foreach (int seed in new[] { 141, 271, 811 })
                {
                    RunMap map = RunMapGenerator.Generate(seed, 3, 24, 8);
                    for (int tier = 0; tier < 3; tier++)
                    {
                        int wins = 0, losses = 0, timedOut = 0, totalTurns = 0, totalDeaths = 0;
                        for (int layer = 0; layer < 24; layer++)
                        {
                            RunMapNode node = map.nodes.Find(x => x.layer == layer && (x.isBoss || x.column == seed % 3));
                            int count = layer < 4 ? 1 : layer < 8 ? 2 : layer < 16 ? 3 : 4;
                            var party = new BattleUnitState[count];
                            int openingHealth = 0;
                            for (int i = 0; i < count; i++)
                            {
                                party[i] = new BattleUnitState(chapter.partyTemplate.allies[i % chapter.partyTemplate.allies.Length]);
                                EquipSample(party[i], chapter, tier, layer, i);
                                openingHealth += party[i].CurrentHealth;
                            }
                            EnemyDefinition[] enemies = chapter.EncounterFor(node).enemies;
                            int enemyHealth = 0; foreach (EnemyDefinition enemy in enemies) enemyHealth += enemy.maxHealth;
                            Restore(battle, party, enemies); battle.StartBattle();
                            yield return AutomatedBattle(battle);
                            int dead = 0, remaining = 0;
                            foreach (BattleUnitState ally in battle.Allies) { if (!ally.IsAlive) dead++; remaining += ally.CurrentHealth; }
                            if (battle.Phase == BattlePhase.Victory) wins++;
                            else if (battle.Phase == BattlePhase.Defeat) losses++;
                            else timedOut++;
                            totalTurns += battle.TurnNumber; totalDeaths += dead;
                            string result = battle.Phase == BattlePhase.PlayerTurn ? "TurnLimit" : battle.Phase.ToString();
                            report.textSnapshot.Add($"BALANCE seed={seed} loadout={tier} battle={layer + 1} party={count} enemyHP={enemyHealth} result={result} turns={battle.TurnNumber} deaths={dead} healthLost={openingHealth - remaining}");
                        }
                        report.textSnapshot.Add($"BALANCE SUMMARY seed={seed} loadout={tier} wins={wins} losses={losses} turnLimit={timedOut} turnsTotal={totalTurns} deaths={totalDeaths}");
                    }
                }
                report.checks.Add("216 unchanged-HP encounter samples: seeds 141/271/811, 24 battle positions, baseline/normal/strong loadouts; outcome, turns, casualties and net health loss logged");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static IEnumerator FullRunSamples(RunController run, BattleVerificationReport report)
        {
            float delay = Get<float>(run.Battle, "enemyActionDelay");
            Set(run.Battle, "enemyActionDelay", 0f);
            try
            {
                foreach (int seed in new[] { 141, 271, 811 })
                {
                    run.StartNewRun(seed); SelectStartingBlessing(run);
                    int fights = 0, totalTurns = 0, casualties = 0;
                    while (run.Progress.stage == RunStage.Map && fights < 24)
                    {
                        List<RunMapNode> choices = run.Progress.map.GetAvailableNodes(run.Progress.currentNodeId);
                        Require(choices.Count > 0, "Full-run map has no legal next node.");
                        RunMapNode node = choices[(seed + fights) % choices.Count];
                        Require(run.EnterNode(node.id), "Full-run encounter entry failed: " + run.LastMessage);
                        run.BattleView.CompletePresentationForVerification();
                        while (run.Battle.IsPresenting) yield return null;
                        AutoEquipBackpack(run.Battle);
                        run.Battle.StartBattle();
                        var chargingTurns = new HashSet<int>();
                        var phaseTwoTurns = new HashSet<int>();
                        Action observeAndComplete = () =>
                        {
                            foreach (BattleUnitState enemy in run.Battle.Enemies)
                            {
                                if (enemy.IsCharging) chargingTurns.Add(run.Battle.TurnNumber);
                                if (enemy.NextIntentDescription.StartsWith("阶段二")) phaseTwoTurns.Add(run.Battle.TurnNumber);
                            }
                            run.BattleView.CompletePresentationForVerification();
                        };
                        yield return AutomatedBattle(run.Battle, null, observeAndComplete);
                        totalTurns += run.Battle.TurnNumber;
                        foreach (BattleUnitState ally in run.Battle.Allies) if (!ally.IsAlive) casualties++;
                        run.BattleView.CompletePresentationForVerification();
                        while (run.Battle.IsPresenting) yield return null;
                        report.textSnapshot.Add($"FULLRUN seed={seed} battle={node.layer + 1} stage={run.Progress.stage} turns={run.Battle.TurnNumber} party={run.Battle.Allies.Count} observedChargingTurns={chargingTurns.Count} observedPhaseTwoTurns={phaseTwoTurns.Count}");
                        if (run.Progress.stage != RunStage.Rewards) break;
                        fights++;
                        if (!run.Progress.rewards.IsRecruitmentComplete)
                        {
                            Require(run.ClaimRecruit(0), "Full-run recruit could not be claimed: " + run.LastMessage);
                            string recruitBlessing = BestBlessing(run, run.Progress.rewards.recruitBlessingOptions, run.Battle.Allies.Count - 1);
                            Require(run.ClaimSkill(recruitBlessing, run.Battle.Allies.Count - 1), "Recruit blessing could not be claimed: " + run.LastMessage);
                        }
                        ChooseEquipmentReward(run);
                        ChooseBlessingReward(run);
                        run.ContinueAfterRewards();
                        Require(run.Progress.stage == RunStage.Map || run.Progress.stage == RunStage.Won,
                            "Resolved real rewards did not advance adventure.");
                        if (fights == 4 || fights == 8 || fights == 16)
                        {
                            string before = JsonUtility.ToJson(run.CaptureParty());
                            Require(run.SaveAndReturnToTitle() && run.ContinueRun(), "Could not resume recruited party.");
                            Require(before == JsonUtility.ToJson(run.CaptureParty()), "Reload changed recruited party/equipment/blessing state.");
                        }
                    }
                    report.textSnapshot.Add($"FULLRUN SUMMARY seed={seed} completed={fights} stage={run.Progress.stage} totalTurns={totalTurns} observedDeaths={casualties}");
                }
                report.checks.Add("Three real seeded adventures attempted through production routes/rewards/recruitment/equipment/recovery and save/reload; terminal outcome recorded, never forced to win");
                report.warnings.Add("Only the three full-adventure samples complete presentation animations through CompletePresentationForVerification; combat rules, enemy HP, rewards, equipment and recovery remain unchanged. The production first-battle screenshots retain real presentation timing.");
            }
            finally { Set(run.Battle, "enemyActionDelay", delay); }
        }

        private static void SelectStartingBlessing(RunController run)
        {
            Require(run.Progress.ChoosingStartingBlessing, "Starting blessing already resolved unexpectedly.");
            string selected = BestBlessing(run, run.Progress.startingBlessingOptions, 0);
            Require(run.ClaimSkill(selected, 0), "Could not claim offered starting blessing " + selected + ": " + run.LastMessage + " / " + run.MenuMessage);
        }

        private static void AssertStartingUi(RunController run)
        {
            Require(run.Progress.ChoosingStartingBlessing && run.View.RewardsVisible, "Starting blessing panel is not active.");
            foreach (Text label in run.View.GetComponentsInChildren<Text>(true))
                if (label.gameObject.activeInHierarchy)
                    Require(!label.text.Contains("技能"), "Active production UI retained old terminology: " + label.name + " / " + label.text);
            foreach (Button choice in Get<Button[]>(run.View, "equipmentChoices"))
                Require(!choice.gameObject.activeInHierarchy, "Starting panel exposed an equipment choice.");
            foreach (string field in new[] { "skipEquipment", "skipSkill", "continueButton" })
                Require(!Get<Button>(run.View, field).gameObject.activeInHierarchy, "Starting panel exposed an invalid control: " + field);
            GameObject panel = Get<GameObject>(run.View, "rewardPanel");
            Transform title = panel.transform.Find("Title");
            Require(title != null && title.gameObject.activeInHierarchy && title.GetComponent<Text>().text.Contains("开局"),
                "Starting blessing title does not identify opening choice.");
        }

        private static IEnumerator SelectStartingViaUi(RunController run, BattleVerificationReport report, string reportPath)
        {
            string id = BestBlessing(run, run.Progress.startingBlessingOptions, 0);
            int index = run.Progress.startingBlessingOptions.IndexOf(id);
            Button choice = Get<Button[]>(run.View, "skillChoices")[index];
            yield return DispatchUiButton(choice, report, "Select offered starting blessing " + id);
            Require(run.Progress.ChoosingStartingBlessing, "Selecting a blessing skipped recipient confirmation.");
            Button[] recipients = Get<Button[]>(run.View, "recipientChoices");
            Require(recipients[0].gameObject.activeInHierarchy && recipients[0].IsInteractable(),
                "Selected starting blessing did not expose a usable recipient.");
            for (int other = 1; other < recipients.Length; other++)
                Require(!recipients[other].gameObject.activeInHierarchy, "Starting panel exposed a nonexistent recipient.");
            AssertStartingUi(run);
            yield return RunVerification.Capture(report, reportPath, "Blessings-02b-starting-recipient");
            yield return DispatchUiButton(recipients[0], report, "Confirm starting blessing recipient");
            Require(!run.Progress.ChoosingStartingBlessing && run.Progress.chosenStartingBlessingId == id &&
                run.Battle.Allies[0].GetBlessing(run.Chapter.FindSkill(id).triggers[0].action) == run.Chapter.FindSkill(id),
                "Real starting choice/recipient button events did not equip the selected blessing: " + run.LastMessage);
            report.checks.Add("Production starting UI: no obsolete skill text, no equipment/skip/continue controls, opening title, real raycastable choice and recipient click handlers equip the selected blessing");
        }

        private static IEnumerator DispatchUiButton(Button button, BattleVerificationReport report, string operation)
        {
            yield return null; yield return null;
            Require(button != null && button.gameObject.activeInHierarchy && button.IsInteractable(), operation + ": button unavailable.");
            Canvas.ForceUpdateCanvases();
            RectTransform rect = (RectTransform)button.transform;
            Canvas canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 center = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
            var pointer = new PointerEventData(EventSystem.current) { position = center, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
            string top = hits.Count == 0 ? "none" : hits[0].gameObject.name;
            Require(hits.Count > 0 && (hits[0].gameObject == button.gameObject || hits[0].gameObject.transform.IsChildOf(button.transform)),
                operation + ": production Canvas raycast is blocked by " + top);
            Require(ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler), operation + ": no real button click handler.");
            report.inputDiagnostics.Add($"Production UI raycast and pointer-click event: {operation}; center={center}; top={top}; OS pointer injected=false");
            yield return null;
        }

        private static string BestBlessing(RunController run, List<string> options, int actorIndex)
        {
            string selected = null; int best = int.MinValue;
            foreach (string id in options)
            {
                SkillDefinition blessing = run.Chapter.FindSkill(id);
                if (blessing == null) continue;
                SkillDefinition old = run.Battle.Allies[actorIndex].GetBlessing(blessing.triggers[0].action);
                int score = BlessingRating(blessing) - (old == null ? -100 : BlessingRating(old));
                if (score > best) { best = score; selected = id; }
            }
            Require(selected != null, "Reward offers no usable blessing.");
            return selected;
        }

        private static int BlessingRating(SkillDefinition blessing)
        {
            int rating = (int)blessing.rarity * 3;
            foreach (SkillEffectDefinition effect in blessing.effects)
            {
                rating += Mathf.RoundToInt(effect.scaling * (effect.kind == EffectKind.Damage ? 20 : effect.kind == EffectKind.Heal ? 8 : 6)) + effect.amount;
                if (effect.target == EffectTarget.EnemyAll) rating += 12;
                if (effect.applyVulnerable) rating += 8;
                if (effect.executeBonus) rating += 8;
            }
            return rating;
        }

        private static void ChooseBlessingReward(RunController run)
        {
            int bestActor = -1, best = 0; string selected = null;
            foreach (string id in run.Progress.rewards.skillOptions)
            {
                SkillDefinition blessing = run.Chapter.FindSkill(id);
                for (int i = 0; i < run.Battle.Allies.Count; i++)
                {
                    BattleUnitState actor = run.Battle.Allies[i];
                    if (!actor.IsAlive) continue;
                    SkillDefinition old = actor.GetBlessing(blessing.triggers[0].action);
                    int score = BlessingRating(blessing) - (old == null ? -100 : BlessingRating(old));
                    if (score > best) { best = score; bestActor = i; selected = id; }
                }
            }
            if (selected != null) Require(run.ClaimSkill(selected, bestActor), "Could not claim real blessing reward " + selected + ": " + run.LastMessage);
            else run.SkipSkill();
        }

        private static int EquipmentRating(EquipmentDefinition item) => item == null ? 0 : item.attack * 4 + item.armor * 2 + item.health + item.support;

        private static void ChooseEquipmentReward(RunController run)
        {
            int best = 0, choice = -1;
            for (int option = 0; option < run.Progress.rewards.equipmentOptions.Count; option++)
            {
                EquipmentDefinition item = run.Chapter.FindEquipment(run.Progress.rewards.equipmentOptions[option]);
                foreach (BattleUnitState actor in run.Battle.Allies)
                    foreach (InventoryGridState grid in actor.EquipmentGrids)
                        if (grid.AllowedKind == item.kind)
                        {
                            int old = grid.Placements.Count == 0 ? 0 : EquipmentRating(grid.Placements[0].Item.Definition);
                            if (EquipmentRating(item) - old > best) { best = EquipmentRating(item) - old; choice = option; }
                        }
            }
            if (choice >= 0 && run.ClaimEquipment(choice)) AutoEquipBackpack(run.Battle);
            else run.SkipEquipment();
        }

        private static void AutoEquipBackpack(BattleController battle)
        {
            var available = new List<EquipmentInstance>();
            foreach (InventoryPlacement placement in battle.Backpack.Placements) available.Add(placement.Item);
            foreach (EquipmentInstance item in available)
            {
                if (battle.Backpack.Find(item) == null) continue;
                BattleUnitState recipient = null; int best = 0;
                foreach (BattleUnitState actor in battle.Allies)
                    if (actor.IsAlive)
                        foreach (InventoryGridState grid in actor.EquipmentGrids)
                            if (grid.AllowedKind == item.Definition.kind)
                            {
                                int old = grid.Placements.Count == 0 ? 0 : EquipmentRating(grid.Placements[0].Item.Definition);
                                int score = EquipmentRating(item.Definition) - old;
                                if (score > best) { best = score; recipient = actor; }
                            }
                if (recipient == null) continue;
                Require(battle.TryAutoMoveEquipment(item, battle.Backpack, recipient, out _), "Could not equip claimed reward through production API.");
            }
        }

        private static void EquipSample(BattleUnitState actor, RunChapterDefinition chapter, int tier, int layer, int index)
        {
            string[] ids = tier == 0 ? new[] { "blessing_sharp", "blessing_pursuit", "blessing_mirror_blade" }
                : tier == 1 ? new[] { index % 2 == 0 ? "blessing_sharp" : "blessing_soothe", "blessing_pursuit", "blessing_mirror_blade" }
                : layer < 8 ? new[] { "blessing_opening", "blessing_pursuit", "blessing_mirror_blade" }
                : layer < 16 ? new[] { "blessing_opening", index % 2 == 0 ? "blessing_clash" : "blessing_sweep", "blessing_echo" }
                : new[] { index % 2 == 0 ? "blessing_opening" : "blessing_resolve", index % 2 == 0 ? "blessing_clash" : "blessing_sweep", "blessing_echo" };
            foreach (string id in ids) Require(actor.TryEquipSkill(chapter.FindSkill(id), out _), "Missing sample blessing: " + id);
            if (tier == 0) return;
            int rarity = tier == 2 ? Mathf.Min(4, layer / 5) : Mathf.Min(3, layer / 8);
            foreach (EquipmentSlotKind kind in new[] { EquipmentSlotKind.Handheld, EquipmentSlotKind.Worn, EquipmentSlotKind.Accessory })
            {
                EquipmentDefinition selected = null;
                foreach (EquipmentDefinition item in chapter.rewardEquipment)
                    if (item != null && item.kind == kind && (int)item.rarity == rarity &&
                        (selected == null || (kind == EquipmentSlotKind.Handheld ? item.attack > selected.attack : kind == EquipmentSlotKind.Worn ? item.armor > selected.armor : item.support > selected.support))) selected = item;
                if (selected == null) continue;
                foreach (InventoryGridState grid in actor.EquipmentGrids)
                    if (grid.AllowedKind == kind) Require(grid.TryAdd(new EquipmentInstance(selected), 0, 0, false, out _), "Could not place sample equipment.");
            }
            actor.RecalculateStats();
            // Samples begin full at their authored equipment maximum; no enemy values are changed.
            actor.Heal(actor.MaxHealth);
        }

        private static IEnumerator AutomatedBattle(BattleController battle, Action beforeAction = null, Action completePresentation = null)
        {
            int safety = 0;
            float progressDeadline = Time.realtimeSinceStartup + 90f;
            int lastTurn = battle.TurnNumber;
            while (battle.Phase != BattlePhase.Victory && battle.Phase != BattlePhase.Defeat && battle.TurnNumber <= 40)
            {
                completePresentation?.Invoke();
                if (battle.Phase == BattlePhase.Victory || battle.Phase == BattlePhase.Defeat) yield break;
                if (battle.TurnNumber != lastTurn)
                {
                    lastTurn = battle.TurnNumber;
                    progressDeadline = Time.realtimeSinceStartup + 90f;
                }
                Require(Time.realtimeSinceStartup < progressDeadline,
                    $"Automated battle made no turn progress for 90s: phase={battle.Phase} turn={battle.TurnNumber} presenting={battle.IsPresenting} suspended={battle.IsSuspended} message={battle.LastMessage}");
                if (battle.IsPresenting || battle.Phase == BattlePhase.EnemyTurn) { yield return null; continue; }
                Require(safety++ < 5000,
                    $"Automated battle exceeded 5000 action cycles: phase={battle.Phase} turn={battle.TurnNumber} presenting={battle.IsPresenting} suspended={battle.IsSuspended} message={battle.LastMessage}");
                Require(battle.Phase == BattlePhase.PlayerTurn, "Automated battle found unexpected phase.");
                // Spend AP on the best immediate legal gain; retain free actions for actors left unused.
                bool used;
                do
                {
                    used = false; BattleUnitState bestActor = null; BattleActionKind bestAction = BattleActionKind.Rotate; int bestScore = -1;
                    foreach (BattleUnitState actor in battle.Allies)
                    {
                        if (!actor.IsAlive) continue;
                        battle.SelectAlly(actor);
                        foreach (BattleActionKind action in new[] { BattleActionKind.Rotate, BattleActionKind.Flip })
                        {
                            if (!battle.CanBeginAction(action, out _)) continue;
                            int score = Score(battle, actor, action);
                            if (score > bestScore) { bestScore = score; bestActor = actor; bestAction = action; }
                        }
                    }
                    if (bestActor != null && bestScore > 0) { beforeAction?.Invoke(); Act(battle, bestActor, bestAction); used = true; }
                }
                while (used && battle.Phase == BattlePhase.PlayerTurn);
                foreach (BattleUnitState actor in battle.Allies)
                {
                    if (battle.Phase != BattlePhase.PlayerTurn) break;
                    battle.SelectAlly(actor);
                    if (battle.CanBeginAction(BattleActionKind.Standby, out _)) { beforeAction?.Invoke(); Act(battle, actor, BattleActionKind.Standby); }
                }
                if (battle.Phase == BattlePhase.PlayerTurn) battle.EndPlayerTurn();
                yield return null;
            }
        }
        private static int Score(BattleController battle, BattleUnitState actor, BattleActionKind action)
        {
            int score = 0;
            BattleActionPlan plan = BattleActionResolver.BuildPlan(actor, action);
            foreach (BattleEffectStep step in plan.Steps)
            {
                if (step.Kind == EffectKind.Damage)
                {
                    int count = 0; foreach (BattleUnitState enemy in battle.Enemies) if (enemy.IsAlive && battle.CanReach(actor, enemy)) count++;
                    score += step.Value * (step.Target == EffectTarget.EnemyAll ? count : 1);
                }
                else if (step.Kind == EffectKind.Heal && actor.HealingChargesRemaining > 0)
                {
                    int missing = 0; foreach (BattleUnitState ally in battle.Allies) if (ally.IsAlive) missing = Mathf.Max(missing, ally.MaxHealth - ally.CurrentHealth);
                    score += Mathf.Min(missing, step.Value);
                }
                else if (step.Kind == EffectKind.GainArmor)
                {
                    BattleUnitState front = null; foreach (BattleUnitState ally in battle.Allies) if (ally.IsAlive) { front = ally; break; }
                    if (step.Target != EffectTarget.Self || actor == front)
                    {
                        int incoming = 0; foreach (BattleUnitState enemy in battle.Enemies) if (enemy.IsAlive) incoming += enemy.NextIntentDamage;
                        score += Mathf.Min(step.Value, Mathf.Max(0, incoming - (front == null ? 0 : front.CurrentArmor)));
                    }
                }
            }
            return score / (action == BattleActionKind.Flip ? 2 : 1);
        }
        private static void Act(BattleController battle, BattleUnitState actor, BattleActionKind action)
        {
            battle.SelectAlly(actor);
            Require(battle.BeginAction(action), "Action refused: " + action + " / " + battle.LastMessage);
            int safety = 0;
            while (battle.Phase == BattlePhase.SelectingTarget)
            {
                Require(safety++ < 10, "Target selection stalled.");
                BattleUnitState selected = null;
                bool enemy = battle.PendingTargetRule == EffectTarget.EnemySingle;
                foreach (BattleUnitState candidate in enemy ? battle.Enemies : battle.Allies)
                    if (battle.CanTarget(candidate) && (selected == null || (enemy ? candidate.CurrentHealth < selected.CurrentHealth : candidate.MaxHealth - candidate.CurrentHealth > selected.MaxHealth - selected.CurrentHealth))) selected = candidate;
                Require(selected != null, "No legal target after action approval.");
                battle.SelectTarget(selected);
            }
        }
        private static IEnumerator WaitForPlayer(BattleController battle)
        {
            int frames = 0;
            while (battle.Phase == BattlePhase.EnemyTurn)
            { Require(frames++ < 120, "Enemy turn did not finish."); yield return null; }
            Require(battle.Phase == BattlePhase.PlayerTurn, "Fixture unexpectedly ended.");
        }
        private static BattleUnitState FixtureActor()
        {
            var source = new AllyDefinition { baseHealth = 100, baseArmor = 0, attackRange = 7 };
            source.frontTop = new FormDefinition { initialAttack = 10, initialDefense = 4, initialSupport = 4,
                standby = new[] { new EffectDefinition { scaling = 0.5f } }, rotation = Array.Empty<EffectDefinition>(), flip = Array.Empty<EffectDefinition>() };
            source.frontBottom = FormDefinition.Guard(); source.back = FormDefinition.Mirror();
            return new BattleUnitState(source);
        }
        private static EnemyDefinition Enemy(int health) => new EnemyDefinition { maxHealth = health, maxArmor = 0, intentDamage = new[] { 0 }, attackRange = 7 };
        private static void Restore(BattleController battle, IReadOnlyList<BattleUnitState> party, EnemyDefinition[] enemies)
        { Require(battle.RestoreParty(party, new InventoryGridState(5, 3, "Blessing Fixture"), enemies), "Could not restore isolated fixture."); }
        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
        private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, value);
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException("BlessingVerification: " + message); }
        private static string Argument(string name, string fallback)
        { string[] args = Environment.GetCommandLineArgs(); for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1]; return fallback; }
    }
}
#endif
