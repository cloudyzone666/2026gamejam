using System;
using System.Collections.Generic;
using CardCards.Battle;

namespace CardCards.Run
{
    // Only authored-independent values are saved. Sprites stay in Unity assets.
    [Serializable]
    public sealed class RunEnemySpawnSnapshot
    {
        public int pressure;
        public int behaviorIndex;
        public int intentSeed;
    }

    public static class RunEncounterGenerator
    {
        private static readonly int[] PressureByBattle =
        {
            1, 1, 1, 2, 3, 4, 5, 6, 6, 7, 7, 8,
            9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20
        };

        public static int PressureForBattle(int oneBasedBattle)
        {
            if (oneBasedBattle < 1 || oneBasedBattle > PressureByBattle.Length)
                throw new ArgumentOutOfRangeException(nameof(oneBasedBattle));
            return PressureByBattle[oneBasedBattle - 1];
        }

        public static void Populate(RunMap map)
        {
            if (map == null || !map.UsesPressureEncounters)
                throw new ArgumentException("压力遭遇需要三张八战地图。", nameof(map));
            // Encounter rolls do not consume reward RNG or modify the branch layout.
            var random = new RunRandom(unchecked(map.seed ^ 0x42F06731));
            foreach (RunMapNode node in map.nodes)
            {
                int total = PressureForBattle(node.layer + 1);
                int count = 1 + random.Next(Math.Min(4, total));
                var cuts = new List<int> { 0, total };
                while (cuts.Count < count + 1)
                {
                    int cut = 1 + random.Next(total - 1);
                    if (!cuts.Contains(cut)) cuts.Add(cut);
                }
                cuts.Sort();
                node.enemySpawns = new List<RunEnemySpawnSnapshot>(count);
                for (int i = 0; i < count; i++)
                    node.enemySpawns.Add(new RunEnemySpawnSnapshot
                    {
                        pressure = cuts[i + 1] - cuts[i],
                        behaviorIndex = random.Next(3),
                        intentSeed = unchecked((int)random.NextUInt())
                    });
            }
        }

        public static bool TryValidateSpawns(RunMapNode node, out string error)
        {
            if (node == null || node.layer < 0 || node.layer >= PressureByBattle.Length ||
                node.enemySpawns == null || node.enemySpawns.Count < 1 || node.enemySpawns.Count > 4)
            { error = "节点的敌人生成记录缺失或数量无效。"; return false; }
            int total = 0;
            foreach (RunEnemySpawnSnapshot spawn in node.enemySpawns)
            {
                if (spawn == null || spawn.pressure < 1 || spawn.pressure > PressureByBattle[node.layer] ||
                    spawn.behaviorIndex < 0 || spawn.behaviorIndex > 2)
                { error = "敌人的压力值或行为偏好无效。"; return false; }
                total += spawn.pressure;
            }
            if (total != PressureByBattle[node.layer])
            { error = "节点敌人压力之和与对应战次不符。"; return false; }
            error = string.Empty;
            return true;
        }

        // Pure reconstruction: opening a map, inspecting a node and loading a save
        // never consume RNG or replace the persisted pressure/preferences/seeds.
        public static RunEncounterDefinition CreateEncounter(RunMapNode node, EnemyDefinition visualTemplate)
        {
            if (!TryValidateSpawns(node, out string error)) throw new ArgumentException(error, nameof(node));
            var enemies = new EnemyDefinition[node.enemySpawns.Count];
            for (int i = 0; i < enemies.Length; i++)
            {
                RunEnemySpawnSnapshot spawn = node.enemySpawns[i];
                string preference = spawn.behaviorIndex == 0 ? "攻击型" : spawn.behaviorIndex == 1 ? "防御型" : "均衡型";
                enemies[i] = new EnemyDefinition
                {
                    name = (visualTemplate == null ? "林地敌人" : visualTemplate.name) + " · " + preference,
                    portrait = visualTemplate == null ? null : visualTemplate.portrait,
                    maxHealth = 18 * spawn.pressure,
                    maxArmor = 0,
                    attackRange = visualTemplate == null ? 4 : visualTemplate.attackRange,
                    intentDamage = new[] { 3 * spawn.pressure },
                    usePressureBehavior = true,
                    pressure = spawn.pressure,
                    behaviorPreference = (EnemyBehaviorPreference)spawn.behaviorIndex,
                    intentSeed = spawn.intentSeed
                };
            }
            return new RunEncounterDefinition
            {
                id = node.id + "_encounter", displayName = "林地敌群 · 压力 " + PressureForBattle(node.layer + 1),
                layer = node.layer, variant = node.column, enemies = enemies
            };
        }
    }
}
