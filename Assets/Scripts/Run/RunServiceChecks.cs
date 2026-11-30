using System;
using System.Collections.Generic;
using System.IO;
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
            CheckRewards();
            CheckSaves();
        }

        private static void CheckMaps()
        {
            for (int width = 1; width <= 4; width++)
            {
                for (int seed = -8; seed < 120; seed++)
                {
                    RunMap map = RunMapGenerator.Generate(seed, width);
                    Require(map.TryValidate(out string error), "地图校验：" + error);
                    Require(JsonUtility.ToJson(map) == JsonUtility.ToJson(RunMapGenerator.Generate(seed, width)), "相同种子生成不同地图。");
                    foreach (RunMapNode root in map.GetAvailableNodes(string.Empty)) CheckPathLength(map, root, 1);
                }
            }
            RunMap broken = RunMapGenerator.Generate(12);
            broken.nodes[0].nextIds[0] = "boss";
            Require(!broken.TryValidate(out _), "跳过战斗层的地图未被拒绝。");
            var random = new RunRandom(34);
            random.NextUInt();
            var restored = new RunRandom(random.State);
            for (int i = 0; i < 32; i++) Require(random.NextUInt() == restored.NextUInt(), "随机进度恢复后序列改变。");
        }

        private static void CheckPathLength(RunMap map, RunMapNode node, int fightCount)
        {
            if (node.isBoss)
            {
                Require(fightCount == 8, "通关路线未恰好经过 8 场战斗。");
                return;
            }
            foreach (RunMapNode next in map.GetAvailableNodes(node.id)) CheckPathLength(map, next, fightCount + 1);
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
