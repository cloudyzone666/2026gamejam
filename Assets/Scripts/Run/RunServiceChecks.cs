using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using CardCards.Battle;
using UnityEngine;

namespace CardCards.Run
{
    // Invoked by the project's Unity validation entry point. Save tests use only
    // a unique temporary directory; they never touch Application.persistentDataPath.
    public static class RunServiceChecks
    {
        public static void RunAll()
        {
            CheckMaps();
            CheckPressureBehavior();
            CheckRewards();
            CheckSaves();
            CheckSaveSafety();
        }

        private static void CheckMaps()
        {
            var preferenceCounts = new int[3];
            for (int width = 1; width <= 4; width++)
            {
                for (int seed = -8; seed < 120; seed++)
                {
                    RunMap map = RunMapGenerator.Generate(seed, width, 24, 8);
                    Require(map.TryValidate(out string error), "地图校验：" + error);
                    Require(JsonUtility.ToJson(map) == JsonUtility.ToJson(RunMapGenerator.Generate(seed, width, 24, 8)), "相同种子生成不同地图或敌人。");
                    int bosses = 0;
                    foreach (RunMapNode node in map.nodes)
                    {
                        Require(node.isBoss == ((node.layer + 1) % 8 == 0), "Boss 不在第 8/16/24 层。");
                        if (node.isBoss) bosses++;
                        int budget = PressureForBattle(node.layer + 1);
                        Require(node.enemySpawns != null && node.enemySpawns.Count >= 1 && node.enemySpawns.Count <= Math.Min(4, budget), "敌人数超过压力约束。");
                        int sum = 0;
                        foreach (RunEnemySpawnSnapshot spawn in node.enemySpawns)
                        {
                            Require(spawn.pressure > 0 && spawn.behaviorIndex >= 0 && spawn.behaviorIndex <= 2, "敌人压力或偏好无效。");
                            sum += spawn.pressure;
                            preferenceCounts[spawn.behaviorIndex]++;
                        }
                        Require(sum == budget && RunEncounterGenerator.PressureForBattle(node.layer + 1) == budget, "敌人压力总和与策划表不一致。");
                    }
                    Require(bosses == 3, "24 战地图没有恰好三个 Boss 节点。");
                    RunMapNode current = null;
                    for (int fight = 0; fight < 24; fight++)
                    {
                        List<RunMapNode> choices = map.GetAvailableNodes(current == null ? null : current.id);
                        Require(choices.Count > 0, "路线在 24 战前中断。");
                        current = choices[(seed & int.MaxValue) % choices.Count];
                        Require(current.layer == fight, "路线跳过了战斗层。");
                    }
                    Require(map.GetAvailableNodes(current.id).Count == 0, "24 战后仍有下一场。");
                }
            }
            int totalEnemies = preferenceCounts[0] + preferenceCounts[1] + preferenceCounts[2];
            foreach (int count in preferenceCounts)
                Require(Mathf.Abs(count / (float)totalEnemies - 1f / 3f) < 0.025f, "三种敌人偏好生成概率不均等。");
            RunMap invalidPressure = RunMapGenerator.Generate(12, 3, 24, 8);
            invalidPressure.nodes[0].enemySpawns[0].pressure++;
            Require(!invalidPressure.TryValidate(out _), "超出总压力的敌人存档未被拒绝。");
            RunMap broken = RunMapGenerator.Generate(12, 3, 24, 8);
            broken.nodes[0].nextIds[0] = broken.nodes[broken.nodes.Count - 1].id;
            Require(!broken.TryValidate(out _), "跳过战斗层的地图未被拒绝。");
            var random = new RunRandom(34);
            random.NextUInt();
            var restored = new RunRandom(random.State);
            for (int i = 0; i < 32; i++) Require(random.NextUInt() == restored.NextUInt(), "随机进度恢复后序列改变。");
        }

        private static int PressureForBattle(int fight)
        {
            int[] expected = { 1, 1, 1, 2, 3, 4, 5, 6, 6, 7, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20 };
            return expected[fight - 1];
        }

        private static void CheckPressureBehavior()
        {
            for (int preference = 0; preference < 3; preference++)
            {
                var definition = new EnemyDefinition
                {
                    name = "Pressure fixture", usePressureBehavior = true, pressure = 7,
                    maxHealth = 126, maxArmor = 0, attackRange = 4, intentSeed = 440 + preference,
                    behaviorPreference = (EnemyBehaviorPreference)preference
                };
                var enemy = new BattleUnitState(definition);
                var identical = new BattleUnitState(definition);
                Require(enemy.CurrentHealth == 126 && enemy.CurrentArmor == 0 && enemy.Attack == 21 && enemy.Defense == 21, "压力属性或开场护盾错误。");
                enemy.GainArmor(10000);
                enemy.GainArmor(10000);
                Require(enemy.CurrentArmor == 20000, "压力敌人护盾被上限夹取。");
                enemy.ClearTemporaryEnemyArmor();
                Require(enemy.CurrentArmor == 0, "临时护盾未清除。");
                int attacks = 0;
                for (int i = 0; i < 12000; i++)
                {
                    Require(enemy.NextIntentKind == identical.NextIntentKind && enemy.NextIntentAmount == 21 &&
                        enemy.NextIntentDescription == identical.NextIntentDescription, "敌人意图种子或展示数值不一致。");
                    if (enemy.NextIntentKind == EnemyIntentKind.Attack) attacks++;
                    enemy.AdvanceIntent(); identical.AdvanceIntent();
                }
                float expected = preference == 0 ? 2f / 3f : preference == 1 ? 1f / 3f : 0.5f;
                Require(Mathf.Abs(attacks / 12000f - expected) < 0.025f, "攻击防御概率偏离已确认权重。");
            }
        }

        private static void CheckRewards()
        {
            var skills = new List<RunSkillRewardEntry>
            {
                new RunSkillRewardEntry("general", -1), new RunSkillRewardEntry("a", 0),
                new RunSkillRewardEntry("b", 1), new RunSkillRewardEntry("c", 2), new RunSkillRewardEntry("d", 3)
            };
            RunRewardState first = RunRewardService.Generate(new RunRandom(55), new[] { "eq1", "eq2", "eq3", "eq1" }, skills);
            RunRewardState second = RunRewardService.Generate(new RunRandom(55), new[] { "eq1", "eq2", "eq3", "eq1" }, skills);
            Require(JsonUtility.ToJson(first) == JsonUtility.ToJson(second), "奖励生成不确定。");
            Require(first.equipmentOptions.Count == 3 && new HashSet<string>(first.equipmentOptions).Count == 3, "装备候选重复。");
            Require(first.skillOptions.Count == 3 && new HashSet<string>(first.skillOptions).Count == 3, "技能候选重复。");
            Require(first.TryResolveEquipment(first.equipmentOptions[0], out _), "有效装备奖励无法选择。");
            Require(!first.TryResolveEquipment(first.equipmentOptions[1], out _), "同组奖励能重复兑现。");
            Require(first.TryResolveSkill(null, out _) && first.IsComplete && string.IsNullOrEmpty(first.chosenSkillId), "独立跳过技能奖励失败。");
            RunRewardState small = RunRewardService.Generate(new RunRandom(10), new[] { "only" }, new[] { skills[0] });
            Require(small.equipmentOptions.Count == 1 && small.skillOptions.Count == 1, "小奖励池未返回现有候选。");
            var recruitment = new RunRewardState
            {
                recruitRequired = true, recruitOptions = new List<string> { "a", "b", "c" }
            };
            Require(!recruitment.IsRecruitmentComplete && !recruitment.TryResolveRecruit(null, out _) &&
                !recruitment.TryResolveRecruit("absent", out _), "必选招募可跳过或选择池外角色。");
            Require(recruitment.TryResolveRecruit("a", out _) && recruitment.IsRecruitmentComplete &&
                !recruitment.TryResolveRecruit("b", out _), "招募无法选择或能重复兑现。");
            // Deliberately unbalanced content counts: category probability must
            // remain stable even when one profession has many more definitions.
            var weightedPool = new List<RunSkillRewardEntry>(skills);
            for (int i = 0; i < 19; i++) weightedPool.Add(new RunSkillRewardEntry("extra_" + i, 0));
            var categories = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (RunSkillRewardEntry entry in weightedPool) categories.Add(entry.id, entry.category + 1);
            var categoryCounts = new int[5];
            var random = new RunRandom(90);
            for (int i = 0; i < 4500; i++)
            {
                RunRewardState sample = RunRewardService.Generate(random, null, weightedPool, 1);
                categoryCounts[categories[sample.skillOptions[0]]]++;
            }
            Require(categoryCounts[0] > 350 && categoryCounts[0] < 650, "通用类别权重明显偏离 0.5。");
            for (int i = 1; i < categoryCounts.Length; i++)
                Require(categoryCounts[i] > 800 && categoryCounts[i] < 1200, "职业类别概率受定义数量影响或偏离权重 1。");
        }

        private static void CheckSaves()
        {
            string testDirectory = Path.Combine(Path.GetTempPath(), "CardCardsRunChecks_" + Guid.NewGuid().ToString("N"));
            var save = new RunSaveService(testDirectory);
            try
            {
                Require(!save.TryLoad(out _, out string emptyError) && string.IsNullOrEmpty(emptyError), "无存档被当作损坏存档。");
                RunProgress progress = SampleProgress();
                Require(save.Save(progress, out string error), "首次保存失败：" + error);
                progress.party.allies[0].health = 27;
                Require(save.Save(progress, out error), "更新保存失败：" + error);
                Require(save.TryLoad(out RunProgress loaded, out error) && loaded.party.allies[0].health == 27, "保存后未恢复最新生命。");
                Require(loaded.battleCheckpoint == null && loaded.rewards == null, "可空快照或奖励被 JsonUtility 还原成空对象。");
                Require(loaded.party.allies[0].equipment.Count == 1 && loaded.party.allies[0].equipment[0].instanceId == "equipped_instance" &&
                    loaded.party.allies[0].equipment[0].definitionId == "equipped_definition" &&
                    loaded.party.allies[0].equipment[0].slotIndex == 2 && loaded.party.allies[0].equipment[0].rotated,
                    "穿戴装备继承 DTO 的定义、实例、槽位或转向丢失。");
                Require(loaded.party.backpack[0].instanceId == "backpack_instance" && loaded.party.backpack[0].x == 2 &&
                    loaded.party.backpack[0].y == 1 && loaded.party.backpack[0].rotated, "背包位置或实例丢失。");
                Require(loaded.party.allies[1].health == 0, "存档恢复时阵亡角色复活。");
                string originalBackupBytes = Convert.ToBase64String(File.ReadAllBytes(save.BackupPath));
                for (int recovery = 0; recovery < 3; recovery++)
                {
                    string corruptPrimary = "{broken_" + recovery;
                    File.WriteAllText(save.MainPath, corruptPrimary);
                    Require(save.TryLoad(out loaded, out error) && loaded.party.allies[0].health == 40 && !string.IsNullOrEmpty(error), "损坏主档未明确回退到备份。");
                    Require(save.Save(loaded, out error), "从备份恢复后的保存失败：" + error);
                    Require(Convert.ToBase64String(File.ReadAllBytes(save.BackupPath)) == originalBackupBytes, "恢复时有效备份字节发生变化。");
                    Require(File.ReadAllText(save.CorruptPath) == corruptPrimary, "替换时未保留损坏主档供排查。");
                    Require(save.TryLoad(out loaded, out error) && loaded.party.allies[0].health == 40 && string.IsNullOrEmpty(error), "恢复后新主档无法直接读取。");
                }

                progress = SampleProgress();
                progress.currentNodeId = progress.map.GetAvailableNodes(null)[0].id;
                progress.stage = RunStage.Battle;
                progress.battleCheckpoint = progress.party.Clone();
                progress.party.allies[0].health = 3;
                Require(save.Save(progress, out error), "战斗快照保存失败：" + error);
                Require(save.TryLoad(out loaded, out error) && loaded.stage == RunStage.Preparation &&
                    loaded.party.allies[0].health == 40, "退出战斗后未回到最近整备。");
                Require(loaded.rewards == null, "战斗档中不存在的奖励被反序列化生成。");
                loaded.party.allies[0].health = 22;
                Require(loaded.battleCheckpoint.allies[0].health == 40, "当前队伍与战前快照共享引用。");

                progress = SampleProgress();
                progress.currentNodeId = progress.map.GetAvailableNodes(null)[0].id;
                progress.completedNodeIds.Add(progress.currentNodeId);
                progress.stage = RunStage.Rewards;
                progress.rewards = RunRewardService.Generate(new RunRandom(progress.randomState), new[] { "eq1", "eq2", "eq3" },
                    new[] { new RunSkillRewardEntry("s1", -1), new RunSkillRewardEntry("s2", 0), new RunSkillRewardEntry("s3", 1) });
                progress.rewards.nodeId = progress.currentNodeId;
                progress.rewards.TryResolveEquipment("eq1", out _);
                string options = JsonUtility.ToJson(progress.rewards);
                Require(save.Save(progress, out error), "待领奖保存失败：" + error);
                Require(save.TryLoad(out loaded, out error) && JsonUtility.ToJson(loaded.rewards) == options &&
                    !loaded.rewards.TryResolveEquipment("eq2", out _), "读档后奖励重掷或可以重复领取。");

                File.WriteAllText(save.MainPath, "broken-primary");
                File.WriteAllText(save.BackupPath, "broken-backup");
                Require(!save.TryLoad(out _, out error) && !string.IsNullOrEmpty(error), "双坏档未报告错误。");
                Require(!save.Save(progress, out error) && File.ReadAllText(save.MainPath) == "broken-primary" &&
                    File.ReadAllText(save.BackupPath) == "broken-backup", "不可恢复旧档被静默覆盖。");
                Require(save.Delete(out error) && !File.Exists(save.MainPath) && !File.Exists(save.BackupPath) &&
                    !File.Exists(save.CorruptPath), "删除本局存档失败。");
                progress.formatVersion = 99;
                Require(!save.Save(progress, out error), "未知格式版本未被拒绝。");
            }
            finally
            {
                // This exact unique directory was created by this test, never a user save directory.
                save.Delete(out _);
                if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, false);
            }
        }

        [Serializable]
        private sealed class FixtureEnvelope
        {
            public int envelopeVersion = 1;
            public string payload;
            public string checksum;
            public bool hasBattleCheckpoint;
            public bool hasRewards;
        }

        // An actual v2 payload has no run ID, UTC timestamp or play timer fields.
        [Serializable]
        private sealed class Version2Payload
        {
            public int formatVersion = 2;
            public int seed;
            public uint randomState;
            public RunMap map;
            public string currentNodeId;
            public RunStage stage;
            public List<string> completedNodeIds;
            public RunPartySnapshot party;
            public RunPartySnapshot battleCheckpoint;
            public RunRewardState rewards;

            public Version2Payload(RunProgress source)
            {
                seed = source.seed; randomState = source.randomState; map = source.map;
                currentNodeId = source.currentNodeId; stage = source.stage;
                completedNodeIds = source.completedNodeIds; party = source.party;
                battleCheckpoint = source.battleCheckpoint; rewards = source.rewards;
            }
        }

        private static void WriteFixture(string path, string payload, bool checkpoint = false, bool rewards = false)
        {
            string canonical = "1\n" + (checkpoint ? "1" : "0") + (rewards ? "1" : "0") + "\n" + payload;
            string checksum;
            using (SHA256 algorithm = SHA256.Create())
                checksum = Convert.ToBase64String(algorithm.ComputeHash(Encoding.UTF8.GetBytes(canonical)));
            File.WriteAllText(path, JsonUtility.ToJson(new FixtureEnvelope
            {
                payload = payload, checksum = checksum,
                hasBattleCheckpoint = checkpoint, hasRewards = rewards
            }), new UTF8Encoding(false));
        }

        private static void CheckSaveSafety()
        {
            string testDirectory = Path.Combine(Path.GetTempPath(), "CardCardsSaveSafety_" + Guid.NewGuid().ToString("N"));
            var safe = new RunSaveService(testDirectory, "safe.json");
            var legacy = new RunSaveService(testDirectory, "legacy.json");
            var terminal = new RunSaveService(testDirectory, "terminal.json");
            var lockedTerminal = new RunSaveService(testDirectory, "locked-terminal.json");
            var future = new RunSaveService(testDirectory, "future.json");
            var won = new RunSaveService(testDirectory, "won.json");
            var abandoned = new RunSaveService(testDirectory, "abandoned.json");
            var rollback = new RunSaveService(testDirectory, "rollback.json");
            var staleEnding = new RunSaveService(testDirectory, "stale-ending.json");
            var endedRollback = new RunSaveService(testDirectory, "ended-rollback.json");
            var services = new[] { safe, legacy, terminal, lockedTerminal, future, won, abandoned, rollback, staleEnding, endedRollback };
            try
            {
                RunProgress original = SampleProgress();
                original.playedSeconds = 125.5;
                Require(safe.Save(original, out string error), "安全保存初始档失败：" + error);
                string oldMain = File.ReadAllText(safe.MainPath);
                string oldBackup = File.ReadAllText(safe.BackupPath);
                string oldSavedAt = original.savedAtUtc;
                original.party.allies[0].health = 26;
                using (var writeLock = new FileStream(safe.MainPath + ".tmp", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    Require(!safe.Save(original, out error), "真实临时文件写锁未阻止保存。");
                Require(File.ReadAllText(safe.MainPath) == oldMain && File.ReadAllText(safe.BackupPath) == oldBackup &&
                    original.savedAtUtc == oldSavedAt, "写入失败改变旧主档、备份或最后成功保存时间。");
                RunProgress replacement = SampleProgress();
                using (var replaceLock = new FileStream(safe.MainPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Require(!safe.Save(original, out error), "真实主档替换锁未阻止保存。");
                    Require(!safe.ReplaceWithNewRun(replacement, out error), "主档被锁时仍报告安全开局成功。");
                    Require(File.ReadAllText(safe.MainPath) == oldMain, "安全开局失败提前删除或覆盖旧档。");
                }
                Require(safe.ReplaceWithNewRun(replacement, out error) &&
                    File.ReadAllText(safe.PreviousRunPath) == oldMain && safe.TryLoad(out RunProgress loaded, out error) &&
                    loaded.runId == replacement.runId, "安全开局未归档旧局或没有装载新局：" + error);
                File.WriteAllText(safe.MainPath, "broken-primary");
                File.WriteAllText(safe.BackupPath, "broken-backup");
                Require(safe.ReplaceWithNewRun(SampleProgress(), out error) &&
                    File.ReadAllText(safe.PreviousRunPath) == "broken-primary" &&
                    File.ReadAllText(safe.PreviousRunPath + ".bak") == "broken-backup",
                    "确认后替换坏档没有保留原文件：" + error);

                RunProgress abandonedOld = SampleProgress();
                Require(abandoned.Save(abandonedOld, out error), "旧局备份锁测试初始化失败：" + error);
                RunProgress abandonedNew = SampleProgress();
                using (var backupLock = new FileStream(abandoned.BackupPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Require(abandoned.ReplaceWithNewRun(abandonedNew, out error) && !string.IsNullOrEmpty(error),
                        "新局主档已提交而备份被锁时没有报告成功及备份警告。");
                File.WriteAllText(abandoned.MainPath, "broken-new-main-after-backup-failure");
                Require(!abandoned.TryLoad(out _, out error) && error.Contains("旧局"),
                    "新局主档和备份连续故障后恢复了被放弃的旧局。");
                RunProgress unrelatedEnding = BattleProgress();
                unrelatedEnding.stage = RunStage.Lost;
                WriteFixture(abandoned.TerminalPath, JsonUtility.ToJson(unrelatedEnding), true);
                Require(!abandoned.TryLoad(out _, out error), "主档坏时误认了另一局的终局摘要。");

                RunProgress retainedOld = SampleProgress();
                Require(rollback.Save(retainedOld, out error), "替换失败回退测试初始化失败：" + error);
                using (var replaceLock = new FileStream(rollback.MainPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Require(!rollback.ReplaceWithNewRun(SampleProgress(), out error), "替换锁未阻止新局。");
                File.WriteAllText(rollback.MainPath, "old-main-broken-after-failed-new-run");
                Require(rollback.TryLoad(out loaded, out error) && loaded.runId == retainedOld.runId,
                    "未提交的新局标识阻止了原旧局备份恢复。");

                RunProgress staleOld = BattleProgress();
                Require(staleEnding.Save(staleOld, out error), "旧终局锁初始化失败：" + error);
                staleOld.stage = RunStage.Lost;
                Require(staleEnding.Save(staleOld, out error), "旧终局锁结算初始化失败：" + error);
                File.WriteAllText(staleEnding.TerminalPath, "corrupt-abandoned-ending");
                File.WriteAllText(staleEnding.TerminalPath + ".bak", "corrupt-abandoned-ending-backup");
                RunProgress cleanNew = SampleProgress();
                using (var oldTerminalLock = new FileStream(staleEnding.TerminalPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Require(staleEnding.ReplaceWithNewRun(cleanNew, out error) && !string.IsNullOrEmpty(error),
                        "旧损坏终局清理被锁时没有保存新局及清理警告。");
                    Require(new RunSaveService(testDirectory, "stale-ending.json").TryLoad(out loaded, out error) &&
                        loaded.runId == cleanNew.runId && loaded.stage == RunStage.Map,
                        "确认放弃并归档的旧损坏终局污染了新局冷读。");
                    Require(staleEnding.Save(cleanNew, out error), "旧终局仍被锁时新局不能继续保存：" + error);
                }
                File.WriteAllText(staleEnding.MainPath, "new-main-broken-with-stale-terminal");
                Require(staleEnding.TryLoad(out loaded, out error) && loaded.runId == cleanNew.runId,
                    "旧终局清理失败阻止了新局自己的备份恢复。");
                cleanNew.currentNodeId = cleanNew.map.GetAvailableNodes(null)[0].id;
                cleanNew.stage = RunStage.Lost;
                Require(staleEnding.Save(cleanNew, out error), "清理警告后的新局终局不能保存：" + error);
                Require(staleEnding.TryLoad(out loaded, out error) && loaded.stage == RunStage.Lost,
                    "新局自己的终局被误认成已放弃旧记录而忽略。");

                RunProgress endedOld = BattleProgress();
                Require(endedRollback.Save(endedOld, out error), "终局替换回退初始化失败：" + error);
                endedOld.stage = RunStage.Lost;
                Require(endedRollback.Save(endedOld, out error), "终局替换回退结算初始化失败：" + error);
                using (var oldMainLock = new FileStream(endedRollback.MainPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Require(!endedRollback.ReplaceWithNewRun(SampleProgress(), out error), "终局主档被锁时新局仍提交。");
                File.WriteAllText(endedRollback.MainPath, "broken-ended-main-after-failed-new-run");
                Require(endedRollback.TryLoad(out loaded, out error) && loaded.stage == RunStage.Lost &&
                    loaded.runId == endedOld.runId, "新局替换失败后丢失旧终局保护并复活旧战斗。");

                RunProgress old = SampleProgress();
                WriteFixture(legacy.MainPath, JsonUtility.ToJson(new Version2Payload(old)));
                string version2Main = File.ReadAllText(legacy.MainPath);
                old.party.allies[0].health = 23;
                WriteFixture(legacy.BackupPath, JsonUtility.ToJson(new Version2Payload(old)));
                string version2Backup = File.ReadAllText(legacy.BackupPath);
                Require(legacy.TryLoad(out loaded, out error) && loaded.formatVersion == 3 &&
                    loaded.TryValidate(out _) && loaded.playedSeconds == 0 && !string.IsNullOrEmpty(error),
                    "真实缺少元数据的 v2 档未内存迁移：" + error);
                string migratedId = loaded.runId;
                Require(File.ReadAllText(legacy.MainPath) == version2Main && !File.Exists(legacy.LegacyV2Path),
                    "只读迁移提前改写了 v2 原档。");
                Require(legacy.Save(loaded, out error) && File.ReadAllText(legacy.LegacyV2Path) == version2Main &&
                    File.ReadAllText(legacy.LegacyV2Path + ".bak") == version2Backup,
                    "v3 首次保存未保留 v2 主档及备份字节：" + error);
                Require(legacy.TryLoad(out loaded, out error) && loaded.runId == migratedId,
                    "迁移落盘后的一局标识改变。");

                RunProgress dying = BattleProgress();
                Require(terminal.Save(dying, out error), "终局测试战前档失败：" + error);
                dying.stage = RunStage.Lost;
                foreach (RunAllySnapshot ally in dying.party.allies) ally.health = 0;
                Require(terminal.Save(dying, out error) && File.Exists(terminal.TerminalPath), "失败终局未持久化：" + error);
                File.WriteAllText(terminal.MainPath, "broken-terminal-primary");
                Require(new RunSaveService(testDirectory, "terminal.json").TryLoad(out loaded, out error) &&
                    loaded.stage == RunStage.Lost && loaded.runId == dying.runId,
                    "冷读主档损坏后从战斗备份复活了失败的一局。");
                Require(terminal.Save(dying, out error), "终局记录再次保存失败：" + error);
                File.WriteAllText(terminal.TerminalPath, "broken-terminal-marker");
                Require(terminal.TryLoad(out loaded, out error) && loaded.stage == RunStage.Lost,
                    "终局标记损坏时没有恢复同局的有效终局备份。");
                File.WriteAllText(terminal.MainPath, "broken-terminal-primary");
                File.WriteAllText(terminal.BackupPath, "broken-terminal-backup");
                Require(terminal.TryLoad(out loaded, out error) && loaded.stage == RunStage.Lost,
                    "主备均损坏时未显示独立终局摘要。");

                RunProgress lockedDying = BattleProgress();
                Require(lockedTerminal.Save(lockedDying, out error), "终局锁测试初始失败：" + error);
                string battleBytes = File.ReadAllText(lockedTerminal.MainPath);
                lockedDying.stage = RunStage.Lost;
                foreach (RunAllySnapshot ally in lockedDying.party.allies) ally.health = 0;
                using (var replaceLock = new FileStream(lockedTerminal.MainPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Require(!lockedTerminal.Save(lockedDying, out error) && File.Exists(lockedTerminal.TerminalPath),
                        "主档替换失败前没有先写入终局标记。");
                Require(File.ReadAllText(lockedTerminal.MainPath) == battleBytes &&
                    lockedTerminal.TryLoad(out loaded, out error) && loaded.stage == RunStage.Lost,
                    "终局主档替换失败后仍可恢复旧战斗。");
                RunProgress resurrected = BattleProgress();
                resurrected.runId = lockedDying.runId;
                Require(!lockedTerminal.Save(resurrected, out error), "已终局同 ID 仍可覆盖并复活。");
                Require(lockedTerminal.ReplaceWithNewRun(SampleProgress(), out error) &&
                    lockedTerminal.TryLoad(out loaded, out error) && loaded.stage == RunStage.Map,
                    "失败终局不能安全开始新局：" + error);

                Require(future.Save(SampleProgress(), out error), "未来版本测试初始失败：" + error);
                RunProgress unsupported = SampleProgress();
                unsupported.formatVersion = 99;
                WriteFixture(future.MainPath, JsonUtility.ToJson(unsupported));
                string futureBytes = File.ReadAllText(future.MainPath);
                Require(!future.TryLoad(out _, out error) && error.Contains("版本不兼容"),
                    "未来版本被当作坏档并偷偷回退旧备份。");
                Require(!future.Save(SampleProgress(), out error) && File.ReadAllText(future.MainPath) == futureBytes,
                    "普通保存覆盖了不支持版本。");
                Require(future.ReplaceWithNewRun(SampleProgress(), out error) &&
                    File.ReadAllText(future.PreviousRunPath) == futureBytes,
                    "明确开新局未保留不兼容原档。");

                RunProgress winner = SampleProgress();
                RunMapNode node = null;
                for (int i = 0; i < winner.map.battleCount; i++)
                {
                    node = winner.map.GetAvailableNodes(node == null ? null : node.id)[0];
                    winner.completedNodeIds.Add(node.id);
                }
                winner.currentNodeId = node.id;
                winner.stage = RunStage.Won;
                Require(won.Save(winner, out error), "通关终局未保存：" + error);
                File.WriteAllText(won.MainPath, "broken-won-main");
                Require(won.TryLoad(out loaded, out error) && loaded.stage == RunStage.Won,
                    "通关终局没有独立恢复。");

                RunProgress invalid = SampleProgress();
                invalid.playedSeconds = double.NaN;
                Require(!invalid.TryValidate(out _), "非有限游玩时长被接受。");
                invalid.playedSeconds = -1;
                Require(!invalid.TryValidate(out _), "负游玩时长被接受。");
                invalid.playedSeconds = double.PositiveInfinity;
                Require(!invalid.TryValidate(out _), "无限游玩时长被接受。");
                invalid.playedSeconds = 0; invalid.runId = "";
                Require(!invalid.TryValidate(out _), "空一局 ID 被接受。");
                invalid.runId = Guid.NewGuid().ToString("N"); invalid.savedAtUtc = "2026-12-01T12:00:00+08:00";
                Require(!invalid.TryValidate(out _), "非规范 UTC 保存时间被接受。");
            }
            finally
            {
                foreach (RunSaveService service in services) service.Delete(out _);
                if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, false);
            }
        }

        private static RunProgress BattleProgress()
        {
            RunProgress progress = SampleProgress();
            progress.currentNodeId = progress.map.GetAvailableNodes(null)[0].id;
            progress.stage = RunStage.Battle;
            progress.battleCheckpoint = progress.party.Clone();
            return progress;
        }

        private static RunProgress SampleProgress()
        {
            return new RunProgress
            {
                seed = 33,
                randomState = new RunRandom(33).State,
                map = RunMapGenerator.Generate(33),
                party = new RunPartySnapshot
                {
                    allies = new List<RunAllySnapshot>
                    {
                        new RunAllySnapshot
                        {
                            definitionId = "ally", instanceId = "a1", health = 40, armor = 6,
                            equipment = new List<RunEquippedItemSnapshot>
                            {
                                new RunEquippedItemSnapshot
                                {
                                    definitionId = "equipped_definition", instanceId = "equipped_instance",
                                    slotIndex = 2, rotated = true
                                }
                            }
                        },
                        new RunAllySnapshot { definitionId = "fallen_ally", instanceId = "a2", formationIndex = 1, health = 0 }
                    },
                    backpack = new List<RunItemSnapshot>
                    {
                        new RunItemSnapshot
                        {
                            definitionId = "backpack_definition", instanceId = "backpack_instance", x = 2, y = 1, rotated = true
                        }
                    }
                }
            };
        }

        private static void Require(bool condition, string error)
        {
            if (!condition) throw new InvalidOperationException("RunServiceChecks: " + error);
        }
    }
}
