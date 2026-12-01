using System;
using System.Collections.Generic;

namespace CardCards.Run
{
    [Serializable]
    public sealed class RunMapNode
    {
        public string id;
        public int layer;
        public int column;
        public bool isBoss;
        public List<string> nextIds = new List<string>();
        public List<RunEnemySpawnSnapshot> enemySpawns = new List<RunEnemySpawnSnapshot>();

        public string Id => id;
        public int Layer => layer;
        public int Column => column;
        public bool IsBoss => isBoss;
        public IReadOnlyList<string> NextIds => nextIds;
    }

    // Save the actual graph as well as its seed. Future generator edits must not
    // change an existing run's paths when that run is loaded.
    [Serializable]
    public sealed class RunMap
    {
        public int seed;
        public int width;
        public int battleCount;
        // Zero retains the original one-map format used by the small service fixtures.
        public int stageLength;
        public List<RunMapNode> nodes = new List<RunMapNode>();
        public IReadOnlyList<RunMapNode> Nodes => nodes;
        public int BattlesPerStage => stageLength == 0 ? battleCount : stageLength;
        public int StageCount => BattlesPerStage > 0 ? battleCount / BattlesPerStage : 0;
        public bool UsesPressureEncounters => battleCount == 24 && stageLength == 8;

        public bool IsFinalNode(RunMapNode node) => node != null && node.isBoss && node.layer == battleCount - 1;

        public RunMapNode GetNode(string id)
        {
            if (nodes == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i] != null && nodes[i].id == id) return nodes[i];
            return null;
        }

        public List<RunMapNode> GetAvailableNodes(string currentNodeId)
        {
            var result = new List<RunMapNode>();
            if (nodes == null) return result;
            if (string.IsNullOrEmpty(currentNodeId))
            {
                foreach (RunMapNode node in nodes)
                    if (node != null && node.layer == 0) result.Add(node);
                return result;
            }
            RunMapNode current = GetNode(currentNodeId);
            if (current == null || current.nextIds == null) return result;
            foreach (string nextId in current.nextIds)
            {
                RunMapNode next = GetNode(nextId);
                if (next != null) result.Add(next);
            }
            return result;
        }

        public bool TryValidate(out string error)
        {
            if (width < 1 || width > 8 || battleCount < 2 || battleCount > 100 ||
                stageLength < 0 || (stageLength != 0 && (stageLength < 2 || battleCount % stageLength != 0)) ||
                nodes == null || nodes.Count == 0 || nodes.Count > width * battleCount)
                return Fail("地图尺寸或节点数量无效。", out error);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int bossCount = 0;
            var positions = new HashSet<string>(StringComparer.Ordinal);
            foreach (RunMapNode node in nodes)
            {
                if (node == null || string.IsNullOrWhiteSpace(node.id) || !ids.Add(node.id) ||
                    node.layer < 0 || node.layer >= battleCount || node.column < 0 ||
                    node.column >= width || !positions.Add(node.layer + ":" + node.column) || node.nextIds == null)
                    return Fail("地图存在空节点、重复 ID 或无效位置。", out error);
                if (node.isBoss)
                {
                    bossCount++;
                    if ((node.layer + 1) % BattlesPerStage != 0)
                        return Fail("Boss 必须位于每张地图的最后一层。", out error);
                }
                else if ((node.layer + 1) % BattlesPerStage == 0)
                    return Fail("每张地图的最后一层只能是 Boss。", out error);
                if ((node.layer == battleCount - 1) != (node.nextIds.Count == 0))
                    return Fail("只有最终层可以没有后续路线。", out error);
                if (UsesPressureEncounters && !RunEncounterGenerator.TryValidateSpawns(node, out error)) return false;
            }
            if (bossCount != StageCount) return Fail("每张地图必须恰有一个 Boss。", out error);

            var reachable = new HashSet<string>(StringComparer.Ordinal);
            for (int layer = 0; layer < battleCount; layer++)
            {
                bool hasLayer = false;
                foreach (RunMapNode node in nodes)
                {
                    if (node.layer != layer) continue;
                    hasLayer = true;
                    if (layer == 0) reachable.Add(node.id);
                    if (!reachable.Contains(node.id))
                        return Fail("地图存在无法从起点到达的节点。", out error);
                    var uniqueLinks = new HashSet<string>(StringComparer.Ordinal);
                    foreach (string nextId in node.nextIds)
                    {
                        RunMapNode next = GetNode(nextId);
                        if (next == null || next.layer != layer + 1 || !uniqueLinks.Add(nextId))
                            return Fail("地图连线必须唯一且只通向下一层。", out error);
                        reachable.Add(nextId);
                    }
                }
                if (!hasLayer) return Fail("地图不能缺少战斗层。", out error);
            }
            // Intermediate Bosses connect to the next map's opening layer. Every
            // route still passes through exactly one node per global battle layer.
            error = string.Empty;
            return true;
        }

        private static bool Fail(string message, out string error)
        {
            error = message;
            return false;
        }
    }
}
