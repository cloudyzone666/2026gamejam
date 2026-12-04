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
            CheckEncounterBalanceTargets();
            CheckPressureBehavior();
            CheckRewards();
            CheckPermanentDeaths();
            CheckSaves();
            CheckSaveSafety();
        }

        private static void CheckMaps()
        {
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
                        int budget = RunEncounterGenerator.HealthBudgetForBattle(node.layer + 1);
                        Require(node.enemySpawns != null && node.enemySpawns.Count >= 1 && node.enemySpawns.Count <= 4, "敌人数不在一至四范围内。");
                        int sum = 0;
                        foreach (RunEnemySpawnSnapshot spawn in node.enemySpawns)
                        {
                            Require(spawn.maxHealth > 0 && spawn.archetype >= 1 && spawn.archetype <= 7, "敌人生命或模板无效。");
                            sum += spawn.maxHealth;
                        }
                        Require(sum == budget, "敌群总生命与策划表不一致。");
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
            RunMap invalidPressure = RunMapGenerator.Generate(12, 3, 24, 8);
            invalidPressure.nodes[0].enemySpawns[0].maxHealth++;
            Require(!invalidPressure.TryValidate(out _), "超出生命预算的敌人存档未被拒绝。");
            RunMap broken = RunMapGenerator.Generate(12, 3, 24, 8);
            broken.nodes[0].nextIds[0] = broken.nodes[broken.nodes.Count - 1].id;
            Require(!broken.TryValidate(out _), "跳过战斗层的地图未被拒绝。");
            var random = new RunRandom(34);
            random.NextUInt();
            var restored = new RunRandom(random.State);
            for (int i = 0; i < 32; i++) Require(random.NextUInt() == restored.NextUInt(), "随机进度恢复后序列改变。");
        }

        private static void CheckEncounterBalanceTargets()
        {
            int[] expectedHealth = { 24,26,28,48,46,54,60,140,70,76,84,140,100,108,116,260,125,135,145,240,165,175,185,420 };
            for (int i = 0; i < expectedHealth.Length; i++)
                Require(RunEncounterGenerator.HealthBudgetForBattle(i + 1) == expectedHealth[i], "精英/Boss耐久修正或普通战预算发生偏移。");
            RunMap map = RunMapGenerator.Generate(141, 3, 24, 8);
            foreach (RunMapNode node in map.nodes)
            {
                int stage = node.layer / 8;
                for (int i = 0; i < node.enemySpawns.Count; i++)
                {
                    RunEnemySpawnSnapshot spawn = node.enemySpawns[i];
                    if (node.isBoss && i == 0)
                        Require(spawn.attackDamage == 6 + stage * 2 && spawn.heavyDamage == 12 + stage * 4 &&
                            spawn.shieldValue == 8 + stage * 4 && spawn.breakThreshold == new[] { 12, 20, 30 }[stage],
                            "Boss主体威胁或可打断重击的成本与配置不符。");
                    else
                    {
                        int attack = spawn.archetype == (int)EnemyArchetype.Support ? 2 + stage :
                            (node.enemySpawns.Count == 1 ? 4 : 2) + stage * 2;
                        Require(spawn.attackDamage == attack && spawn.heavyDamage == attack + 4 + stage * 2 &&
                            spawn.shieldValue == 4 + stage * 2 && spawn.breakThreshold == 6 + stage * 4,
                            "本轮修正不应提高普通敌人或Boss随从的基础威胁。");
                    }
                }
            }
        }

        private static void CheckPressureBehavior()
        {
            var map = RunMapGenerator.Generate(22, 3, 24, 8);
            foreach (RunMapNode node in map.nodes)
            {
                RunEncounterDefinition encounter = RunEncounterGenerator.CreateEncounter(node, null);
                foreach (EnemyDefinition definition in encounter.enemies)
                {
                    Require(definition.TryValidate(out string error), "模板敌人无效：" + error);
                    var enemy = new BattleUnitState(definition);
                    var identical = new BattleUnitState(definition);
                    Require(enemy.UsesPattern, "新版敌人仍在随机攻击防御。");
                    enemy.GainArmor(10000); enemy.GainArmor(10000);
                    Require(enemy.CurrentArmor == 20000, "临时护盾被旧上限截断。");
                    enemy.ClearArmor();
                    Require(enemy.CurrentArmor == 0, "临时护盾未清除。");
                    bool hasAttack = false, hasOpening = false;
                    for (int i = 0; i < 12; i++)
                    {
                        Require(enemy.NextIntentKind == identical.NextIntentKind && enemy.NextIntentAmount == identical.NextIntentAmount &&
                            enemy.NextIntentDescription == identical.NextIntentDescription, "敌人固定意图恢复不一致。");
                        if (enemy.NextIntentKind == EnemyIntentKind.Attack) hasAttack = true;
                        if (enemy.NextIntentKind == EnemyIntentKind.Recover) hasOpening = true;
                        enemy.AdvanceIntent(); identical.AdvanceIntent();
                    }
                    Require(hasAttack && hasOpening, "敌人缺少进攻或反击窗口。");
                }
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
            Require(first.skillOptions.Count == 3 && new HashSet<string>(first.skillOptions).Count == 3, "祝福候选重复。");
            Require(first.TryResolveEquipment(first.equipmentOptions[0], out _), "有效装备奖励无法选择。");
            Require(!first.TryResolveEquipment(first.equipmentOptions[1], out _), "同组奖励能重复兑现。");
            Require(first.TryResolveSkill(null, out _) && first.IsComplete && string.IsNullOrEmpty(first.chosenSkillId), "独立跳过祝福奖励失败。");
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
            var weightedPool = new List<RunSkillRewardEntry>();
            var tiers = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int rarity = 0; rarity < 5; rarity++)
                for (int i = 0; i < (rarity == 0 ? 20 : 3); i++)
                {
                    string id = rarity + "_" + i;
                    weightedPool.Add(new RunSkillRewardEntry(id, -1) { rarity = rarity });
                    tiers.Add(id, rarity);
                }
            int[] counts = new int[5];
            var random = new RunRandom(90);
            for (int i = 0; i < 6000; i++)
                counts[tiers[RunRewardService.Generate(random, null, weightedPool, 1).skillOptions[0]]]++;
            Require(counts[0] > 3400 && counts[0] < 3800 && counts[1] > 1600 && counts[1] < 2000 &&
                counts[2] > 400 && counts[2] < 800 && counts[3] == 0 && counts[4] == 0,
                "阶段稀有度权重不符或受候选数量影响。");
            RunRewardState elite = RunRewardService.Generate(new RunRandom(3), null, weightedPool, 3, 0, 2);
            Require(tiers[elite.skillOptions[0]] >= 2 && new HashSet<string>(elite.skillOptions).Count == 3,
                "精英保底或无重复失败。");
            RunRewardState boss = RunRewardService.Generate(new RunRandom(4), null, weightedPool, 3, 0, 3);
            Require(tiers[boss.skillOptions[0]] == 3, "早期Boss史诗保底失败或越阶段产出传说。");
            weightedPool[0].fillsEmptySlot = true;
            RunRewardState empty = RunRewardService.Generate(new RunRandom(8), null, weightedPool, 1);
            Require(empty.skillOptions[0] == weightedPool[0].id, "空操作槽未优先提供。");
            Require(recruitment.ChoosingRecruitBlessing && !recruitment.IsComplete, "新角色未选择祝福即可结束奖励。");
        }

        private static void CheckPermanentDeaths()
        {
            string testDirectory = Path.Combine(Path.GetTempPath(), "CardCardsDeaths_" + Guid.NewGuid().ToString("N"));
            var save = new RunSaveService(testDirectory);
            EquipmentDefinition equipment = ScriptableObject.CreateInstance<EquipmentDefinition>();
            SkillDefinition blessing = ScriptableObject.CreateInstance<SkillDefinition>();
            try
            {
                RunProgress loaded = null;
                equipment.contentId = "fallen_equipment";
                blessing.contentId = "fallen_blessing";
                blessing.triggers = new[] { new SkillTriggerDefinition { action = BattleActionKind.Standby } };
                blessing.effects = new[] { new SkillEffectDefinition() };
                var fallen = new BattleUnitState(new AllyDefinition { contentId = "fallen" });
                var survivor = new BattleUnitState(new AllyDefinition { contentId = "survivor" });
                var units = new List<BattleUnitState> { fallen, survivor };
                var backpack = new InventoryGridState(5, 3, "死亡检查背包");
                Require(fallen.EquipmentGrids[0].TryAdd(new EquipmentInstance(equipment, "lost_item"), 0, 0, false, out _), "死亡检查装备无法穿戴。");
                Require(fallen.TryEquipSkill(blessing, out _), "死亡检查祝福无法装配。");
                Require(backpack.TryAdd(new EquipmentInstance(equipment, "shared_item"), 0, 0, false, out _), "死亡检查背包无法装入装备。");
                RunPartySnapshot before = RunController.CaptureParty(units, backpack);
                fallen.ApplyDamage(fallen.CurrentHealth + fallen.CurrentArmor);
                fallen.Heal(999);
                RunPartySnapshot after = RunController.CaptureParty(units, backpack);
                Require(!fallen.IsAlive && units.Count == 2 && after.allies.Count == 1 &&
                    after.allies[0].instanceId == survivor.InstanceId && after.allies[0].formationIndex == 0,
                    "永久死亡快照未移除死者、紧凑站位，或提前删除了动画所需的战斗对象。");
                Require(after.allies[0].equipment.Count == 0 && string.IsNullOrEmpty(after.allies[0].blessingIds[0]) &&
                    after.backpack.Count == 1 && after.backpack[0].instanceId == "shared_item" &&
                    before.allies[0].equipment[0].instanceId == "lost_item" && before.allies[0].blessingIds[0] == blessing.contentId,
                    "死者的装备或祝福转移给了幸存者/背包，或改写了战前快照。");

                var progress = new RunProgress
                {
                    seed = 81, map = RunMapGenerator.Generate(81, 3, 24, 8),
                    stage = RunStage.Rewards, party = after, battleCheckpoint = before
                };
                RunMapNode node = null;
                for (int i = 0; i < 5; i++)
                {
                    node = progress.map.GetAvailableNodes(node == null ? null : node.id)[0];
                    progress.completedNodeIds.Add(node.id);
                }
                progress.currentNodeId = node.id;
                progress.rewards = new RunRewardState { nodeId = node.id };
                Require(save.Save(progress, out string error) && save.TryLoad(out loaded, out error) &&
                    loaded.party.allies.Count == 1 && loaded.party.allies[0].instanceId == survivor.InstanceId,
                    "伤亡胜利无法保存，或读档复活了死者：" + error);
                progress.rewards.equipmentResolved = progress.rewards.skillResolved = true;
                progress.stage = RunStage.Map;
                Require(save.Save(progress, out error), "伤亡后无法继续地图：" + error);

                for (int i = 5; i < 8; i++)
                {
                    node = progress.map.GetAvailableNodes(node.id)[0];
                    progress.completedNodeIds.Add(node.id);
                }
                progress.currentNodeId = node.id;
                progress.stage = RunStage.Rewards;
                progress.battleCheckpoint = after.Clone();
                progress.rewards = new RunRewardState
                {
                    nodeId = node.id, recruitRequired = true,
                    recruitOptions = new List<string> { "recruit", "other_1", "other_2" },
                    recruitBlessingOptions = new List<string> { "blessing_1", "blessing_2", "blessing_3" }
                };
                Require(progress.TryValidate(out error), "伤亡后下一里程碑待招募状态无效：" + error);
                progress.party.allies.Add(new RunAllySnapshot { definitionId = "recruit", instanceId = "new_recruit", health = 40, formationIndex = 1 });
                Require(progress.rewards.TryResolveRecruit("recruit", out _) && save.Save(progress, out error) &&
                    save.TryLoad(out loaded, out error) && loaded.party.allies.Count == 2 && loaded.rewards.ChoosingRecruitBlessing,
                    "伤亡后招募或招募祝福读档失败：" + error);

                progress.rewards.equipmentResolved = progress.rewards.skillResolved = progress.rewards.recruitBlessingResolved = true;
                progress.rewards.chosenRecruitBlessingId = "blessing_1";
                progress.currentNodeId = progress.map.GetAvailableNodes(node.id)[0].id;
                progress.rewards = null;
                progress.battleCheckpoint = progress.party.Clone();
                progress.party.allies.Clear();
                progress.stage = RunStage.Lost;
                Require(save.Save(progress, out error) && save.TryLoad(out loaded, out error) &&
                    loaded.stage == RunStage.Lost && loaded.party.allies.Count == 0 && loaded.party.backpack.Count == 1,
                    "全灭空队伍终局无法存取，或清除了公共背包：" + error);
                loaded.stage = RunStage.Preparation;
                Require(!loaded.TryValidate(out _), "空队伍可以继续战前整备。");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(equipment);
                UnityEngine.Object.DestroyImmediate(blessing);
                save.Delete(out _);
                if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, false);
            }
        }

        private static void CheckSaves()
        {
            string testDirectory = Path.Combine(Path.GetTempPath(), "CardCardsRunChecks_" + Guid.NewGuid().ToString("N"));
            var save = new RunSaveService(testDirectory);
            try
            {
                Require(!save.TryLoad(out _, out string emptyError) && string.IsNullOrEmpty(emptyError), "无存档被当作损坏存档。");
                RunProgress progress = SampleProgress();
                progress.party.allies[0].blessingIds = new[] { "standby", "rotate", "flip" };
                Require(save.Save(progress, out string error), "首次保存失败：" + error);
                progress.party.allies[0].health = 27;
                Require(save.Save(progress, out error), "更新保存失败：" + error);
                Require(save.TryLoad(out RunProgress loaded, out error) && loaded.party.allies[0].health == 27, "保存后未恢复最新生命。");
                Require(loaded.party.allies[0].blessingIds.Length == 3 && loaded.party.allies[0].blessingIds[0] == "standby" && loaded.party.allies[0].blessingIds[1] == "rotate" && loaded.party.allies[0].blessingIds[2] == "flip", "三操作祝福存取丢失。");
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
                Require(!legacy.TryLoad(out loaded, out error) && error.Contains("不兼容"), "旧规则存档被新版继续。");
                Require(File.ReadAllText(legacy.MainPath) == version2Main && File.ReadAllText(legacy.BackupPath) == version2Backup,
                    "拒绝旧版本时改写了原档。");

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
