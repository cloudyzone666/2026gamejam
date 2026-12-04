using System;
using System.Collections.Generic;
using CardCards.Battle;

namespace CardCards.Run
{
    // Persist each enemy's authored combat values: reconstruction consumes no random numbers.
    [Serializable]
    public sealed class RunEnemySpawnSnapshot
    {
        public int pressure; // Legacy save field; new rules store this enemy's health share.
        public int behaviorIndex;
        public int intentSeed;
        public int archetype;
        public int maxHealth;
        public int attackDamage;
        public int heavyDamage;
        public int shieldValue;
        public int supportBonus;
        public int breakThreshold;
    }

    public static class RunEncounterGenerator
    {
        private static readonly int[] HealthByBattle =
        { 24,26,28,48,46,54,60,140,70,76,84,140,100,108,116,260,125,135,145,240,165,175,185,420 };

        public static int HealthBudgetForBattle(int battle)
        {
            if (battle < 1 || battle > HealthByBattle.Length) throw new ArgumentOutOfRangeException(nameof(battle));
            return HealthByBattle[battle - 1];
        }
        // Kept for older callers; the UI must label this as health budget, not pressure.
        public static int PressureForBattle(int battle) => HealthBudgetForBattle(battle);

        public static void Populate(RunMap map)
        {
            if (map == null || !map.UsesPressureEncounters) throw new ArgumentException("祝福遭遇需要三张八战地图。", nameof(map));
            var random = new RunRandom(unchecked(map.seed ^ 0x42F06731));
            foreach (RunMapNode node in map.nodes)
            {
                int battle = node.layer + 1;
                int count = battle <= 4 ? 1 : battle <= 8 ? 2 : battle <= 16 ? 2 + random.Next(2) : 3 + random.Next(2);
                if (node.isBoss) count = battle == 16 ? 2 : 1;
                int budget = HealthBudgetForBattle(battle);
                node.enemySpawns = new List<RunEnemySpawnSnapshot>(count);
                for (int i = 0; i < count; i++)
                {
                    EnemyArchetype role;
                    if (node.isBoss && i == 0) role = battle == 8 ? EnemyArchetype.BossRhythm : battle == 16 ? EnemyArchetype.BossCommander : EnemyArchetype.BossFinal;
                    else if (node.isBoss) role = EnemyArchetype.Support;
                    else if (battle <= 2) role = EnemyArchetype.Striker;
                    else if (battle <= 4) role = EnemyArchetype.Charger;
                    else if (i == 0) role = random.Next(2) == 0 ? EnemyArchetype.Striker : EnemyArchetype.Guardian;
                    else if (i == 1) role = EnemyArchetype.Charger;
                    else role = i == 2 ? EnemyArchetype.Support : EnemyArchetype.Striker;
                    int health = node.isBoss && count == 2 ? (i == 0 ? budget * 3 / 4 : budget - budget * 3 / 4)
                        : budget / count + (i < budget % count ? 1 : 0);
                    int stage = node.layer / 8;
                    int attack = (count == 1 ? 4 : 2) + stage * 2;
                    if (role == EnemyArchetype.Support) attack = 2 + stage;
                    bool boss = node.isBoss && i == 0;
                    int heavy = attack + 4 + stage * 2;
                    int shield = 4 + stage * 2;
                    int interrupt = 6 + stage * 4;
                    // Increase stage-end endurance and telegraphed stakes, not ordinary enemy pressure.
                    if (boss)
                    {
                        attack = 6 + stage * 2;
                        heavy = 12 + stage * 4;
                        shield = 8 + stage * 4;
                        interrupt = new[] { 12, 20, 30 }[stage];
                    }
                    node.enemySpawns.Add(new RunEnemySpawnSnapshot
                    {
                        pressure = health, behaviorIndex = (int)role % 3, intentSeed = unchecked((int)random.NextUInt()),
                        archetype = (int)role, maxHealth = health, attackDamage = attack,
                        heavyDamage = heavy, shieldValue = shield,
                        supportBonus = 2, breakThreshold = interrupt
                    });
                }
            }
        }

        public static bool TryValidateSpawns(RunMapNode node, out string error)
        {
            if (node == null || node.layer < 0 || node.layer >= HealthByBattle.Length || node.enemySpawns == null ||
                node.enemySpawns.Count < 1 || node.enemySpawns.Count > 4)
            { error = "节点的敌人生成记录缺失或数量无效。"; return false; }
            int total = 0;
            foreach (RunEnemySpawnSnapshot spawn in node.enemySpawns)
            {
                if (spawn == null || spawn.maxHealth < 1 || spawn.maxHealth > HealthByBattle[node.layer] ||
                    spawn.archetype < 1 || spawn.archetype > 7 || spawn.attackDamage < 0 || spawn.heavyDamage < 0 ||
                    spawn.shieldValue < 0 || spawn.supportBonus < 0 || spawn.breakThreshold < 1)
                { error = "敌人模板、生命或效果数值无效；旧规则冒险不能在新版继续。"; return false; }
                total += spawn.maxHealth;
            }
            if (total != HealthByBattle[node.layer])
            { error = "节点敌人总生命与战次预算不符。"; return false; }
            error = string.Empty; return true;
        }

        public static RunEncounterDefinition CreateEncounter(RunMapNode node, EnemyDefinition visualTemplate)
        {
            if (!TryValidateSpawns(node, out string error)) throw new ArgumentException(error, nameof(node));
            var enemies = new EnemyDefinition[node.enemySpawns.Count];
            string[] names = { "旧敌人", "突击者", "蓄力者", "林地护卫", "腐化祭司", "林地巨兽", "护林统领", "镜林之心" };
            for (int i = 0; i < enemies.Length; i++)
            {
                RunEnemySpawnSnapshot spawn = node.enemySpawns[i];
                enemies[i] = new EnemyDefinition
                {
                    name = names[spawn.archetype], portrait = visualTemplate == null ? null : visualTemplate.portrait,
                    maxHealth = spawn.maxHealth, maxArmor = 0, attackRange = AttackRangeFor((EnemyArchetype)spawn.archetype),
                    intentDamage = new[] { spawn.attackDamage }, usePressureBehavior = false,
                    pressure = spawn.pressure, behaviorPreference = (EnemyBehaviorPreference)spawn.behaviorIndex,
                    intentSeed = spawn.intentSeed, archetype = (EnemyArchetype)spawn.archetype,
                    attackDamage = spawn.attackDamage, heavyDamage = spawn.heavyDamage, shieldValue = spawn.shieldValue,
                    supportBonus = spawn.supportBonus, breakThreshold = spawn.breakThreshold,
                    phasedBoss = spawn.archetype == (int)EnemyArchetype.BossFinal
                };
            }
            return new RunEncounterDefinition { id = node.id + "_encounter", displayName = "林地遭遇 · " + (node.layer + 1),
                layer = node.layer, variant = node.column, enemies = enemies };
        }

        private static int AttackRangeFor(EnemyArchetype archetype)
        {
            switch (archetype)
            {
                case EnemyArchetype.Support:
                case EnemyArchetype.BossCommander:
                case EnemyArchetype.BossFinal: return 4;
                case EnemyArchetype.BossRhythm: return 3;
                default: return 2;
            }
        }
    }
}
