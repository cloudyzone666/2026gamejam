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

        public RunSkillRewardEntry() { }
        public RunSkillRewardEntry(string definitionId, int professionCategory)
        { id = definitionId; category = professionCategory; }
    }

    public static class RunRewardService
    {
        public static RunRewardState Generate(RunRandom random, IEnumerable<string> equipmentIds,
            IEnumerable<RunSkillRewardEntry> skills, int count = 3)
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

            var byCategory = new List<string>[5];
            for (int i = 0; i < byCategory.Length; i++) byCategory[i] = new List<string>();
            var uniqueSkills = new HashSet<string>(StringComparer.Ordinal);
            if (skills != null)
            {
                foreach (RunSkillRewardEntry entry in skills)
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.id) || entry.category < -1 || entry.category > 3)
                        throw new ArgumentException("技能奖励池含空 ID 或无效职业类别。", nameof(skills));
                    if (!uniqueSkills.Add(entry.id))
                        throw new ArgumentException("技能奖励池中同一定义 ID 重复。", nameof(skills));
                    byCategory[entry.category + 1].Add(entry.id);
                }
            }
            for (int pick = 0; pick < count; pick++)
            {
                int totalWeight = 0;
                for (int category = 0; category < byCategory.Length; category++)
                    if (byCategory[category].Count > 0) totalWeight += category == 0 ? 1 : 2;
                if (totalWeight == 0) break;
                int roll = random.Next(totalWeight);
                for (int category = 0; category < byCategory.Length; category++)
                {
                    List<string> options = byCategory[category];
                    if (options.Count == 0) continue;
                    roll -= category == 0 ? 1 : 2;
                    if (roll >= 0) continue;
                    int index = random.Next(options.Count);
                    result.skillOptions.Add(options[index]);
                    options.RemoveAt(index);
                    break;
                }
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
