using System;

namespace CardCards.Run
{
    // Local, persisted PRNG: no dependency on UnityEngine.Random's global state.
    public sealed class RunRandom
    {
        private uint state;
        public uint State => state;

        public RunRandom(int seed) : this(unchecked((uint)seed) ^ 0xA341316Cu) { }
        public RunRandom(uint savedState) { state = savedState == 0 ? 0x6D2B79F5u : savedState; }

        public uint NextUInt()
        {
            uint value = state;
            value ^= value << 13;
            value ^= value >> 17;
            value ^= value << 5;
            state = value;
            return value;
        }

        public int Next(int exclusiveMax)
        {
            if (exclusiveMax <= 0) throw new ArgumentOutOfRangeException(nameof(exclusiveMax));
            uint bound = (uint)exclusiveMax;
            uint threshold = unchecked(0u - bound) % bound;
            uint sample;
            do { sample = NextUInt(); } while (sample < threshold);
            return (int)(sample % bound);
        }
    }

    public static class RunMapGenerator
    {
        public static RunMap Generate(int seed, int width = 3, int battleCount = 8)
        {
            if (width < 1 || width > 8) throw new ArgumentOutOfRangeException(nameof(width));
            if (battleCount < 2 || battleCount > 100) throw new ArgumentOutOfRangeException(nameof(battleCount));
            var random = new RunRandom(seed);
            var map = new RunMap { seed = seed, width = width, battleCount = battleCount };
            for (int layer = 0; layer < battleCount - 1; layer++)
                for (int column = 0; column < width; column++)
                    map.nodes.Add(new RunMapNode { id = NodeId(layer, column), layer = layer, column = column });
            var boss = new RunMapNode
            {
                id = "boss", layer = battleCount - 1, column = width / 2, isBoss = true
            };
            map.nodes.Add(boss);

            for (int layer = 0; layer < battleCount - 2; layer++)
            {
                // Straight links preserve reachability. An optional diagonal on
                // each neighboring boundary creates forks/merges without crossing.
                for (int column = 0; column < width; column++)
                    map.GetNode(NodeId(layer, column)).nextIds.Add(NodeId(layer + 1, column));
                int forcedBoundary = width > 1 ? random.Next(width - 1) : -1;
                for (int boundary = 0; boundary < width - 1; boundary++)
                {
                    int direction = random.Next(3);
                    if (boundary == forcedBoundary && direction == 0) direction = 1 + random.Next(2);
                    if (direction == 1)
                        map.GetNode(NodeId(layer, boundary)).nextIds.Add(NodeId(layer + 1, boundary + 1));
                    else if (direction == 2)
                        map.GetNode(NodeId(layer, boundary + 1)).nextIds.Add(NodeId(layer + 1, boundary));
                }
            }
            for (int column = 0; column < width; column++)
                map.GetNode(NodeId(battleCount - 2, column)).nextIds.Add(boss.id);
            if (!map.TryValidate(out string error)) throw new InvalidOperationException(error);
            return map;
        }

        private static string NodeId(int layer, int column) => "f" + layer + "_c" + column;
    }
}
