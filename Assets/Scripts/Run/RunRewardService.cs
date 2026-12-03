using System;
using System.Collections.Generic;

namespace CardCards.Run
{
    [Serializable]
    public sealed class RunSkillRewardEntry
    {
        public string id;
        // -1 = universal; 0..3 = the four professions. Definitions are adapted by the caller.
        public int category;
        public int rarity;
        public bool fillsEmptySlot;

        public RunSkillRewardEntry() { }
        public RunSkillRewardEntry(string definitionId, int professionCategory)
        { id = definitionId; category = professionCategory; }
    }

    public static class RunRewardService
    {
        public static RunRewardState Generate(RunRandom random, IEnumerable<string> equipmentIds,
            IEnumerable<RunSkillRewardEntry> skills, int count = 3, int stage = 0, int minimumRarity = 0)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            if (count < 0 || count > 3) throw new ArgumentOutOfRangeException(nameof(count));
            var result = new RunRewardState();
            List<string> equipment = UniqueIds(equipmentIds);
            for (int i = 0; i < count && equipment.Count > 0; i++)
            {
                int index = random.Next(equipment.Count);
                result.equipmentOptions.Add(equipment[index]);
                equipment.RemoveAt(index);
            }

            var pool = new List<RunSkillRewardEntry>();
            var uniqueSkills = new HashSet<string>(StringComparer.Ordinal);
            if (skills != null)
                foreach (RunSkillRewardEntry entry in skills)
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.id) || entry.rarity < 0 || entry.rarity > 4)
                        throw new ArgumentException("祝福奖励池含空 ID 或无效稀有度。", nameof(skills));
                    if (!uniqueSkills.Add(entry.id)) throw new ArgumentException("祝福定义 ID 重复。", nameof(skills));
                    pool.Add(entry);
                }
            int[][] weights = { new[] { 6, 3, 1, 0, 0 }, new[] { 2, 4, 3, 1, 0 }, new[] { 1, 2, 3, 3, 1 } };
            int[] table = weights[Math.Max(0, Math.Min(2, stage))];
            for (int pick = 0; pick < count && pool.Count > 0; pick++)
            {
                bool guaranteed = pick == 0 && minimumRarity > 0 && pool.Exists(x => x.rarity >= minimumRarity);
                bool preferEmpty = !guaranteed && pool.Exists(x => x.fillsEmptySlot && table[x.rarity] > 0);
                bool weightedGuarantee = guaranteed && pool.Exists(x => x.rarity >= minimumRarity && table[x.rarity] > 0);
                int fallbackTier = 5;
                if (guaranteed && !weightedGuarantee)
                    foreach (RunSkillRewardEntry entry in pool)
                        if (entry.rarity >= minimumRarity) fallbackTier = Math.Min(fallbackTier, entry.rarity);
                var candidates = pool.FindAll(x => guaranteed
                    ? weightedGuarantee ? x.rarity >= minimumRarity && table[x.rarity] > 0 : x.rarity == fallbackTier
                    : table[x.rarity] > 0 && (!preferEmpty || x.fillsEmptySlot));
                if (candidates.Count == 0) break;
                // Choose rarity first, then one definition in that rarity. Pool size cannot distort tier weights.
                int total = 0;
                for (int tier = 0; tier < 5; tier++)
                    if (candidates.Exists(x => x.rarity == tier)) total += guaranteed ? Math.Max(1, table[tier]) : table[tier];
                int roll = random.Next(total);
                int chosenTier = 0;
                for (; chosenTier < 5; chosenTier++)
                {
                    if (!candidates.Exists(x => x.rarity == chosenTier)) continue;
                    roll -= guaranteed ? Math.Max(1, table[chosenTier]) : table[chosenTier];
                    if (roll < 0) break;
                }
                var tierPool = candidates.FindAll(x => x.rarity == chosenTier);
                RunSkillRewardEntry chosen = tierPool[random.Next(tierPool.Count)];
                result.skillOptions.Add(chosen.id);
                pool.Remove(chosen);
            }
            return result;
        }

        private static List<string> UniqueIds(IEnumerable<string> ids)
        {
            var result = new List<string>();
            if (ids == null) return result;
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in ids)
            {
                if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("装备奖励池不能含空 ID。", nameof(ids));
                if (unique.Add(id)) result.Add(id);
            }
            return result;
        }
    }
}
