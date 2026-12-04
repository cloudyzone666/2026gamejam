using System;

namespace CardCards.Battle
{
    public enum BattleWheelResult { HalfCut, FormationTurn, DarkWhisper, ReverseIntent }

    // This stream belongs only to the wheel. It never advances the adventure reward stream.
    public static class BattleWheelRules
    {
        public const float SpinDuration = 1.8f;
        private const string RulesVersion = "turn_wheel_v1";

        public static uint CreateRandomState(int runSeed, string nodeId, int turnNumber = 1)
        {
            if (turnNumber < 1) throw new ArgumentOutOfRangeException(nameof(turnNumber));
            // String.GetHashCode is deliberately avoided: its value need not survive a restart.
            uint hash = 2166136261u;
            unchecked
            {
                for (int shift = 0; shift < 32; shift += 8)
                    hash = (hash ^ ((uint)runSeed >> shift & 255u)) * 16777619u;
                string text = (nodeId ?? string.Empty) + ":" + RulesVersion;
                foreach (char character in text)
                {
                    hash = (hash ^ (byte)character) * 16777619u;
                    hash = (hash ^ (byte)(character >> 8)) * 16777619u;
                }
                // Keep opening outcomes stable; later turns have their own stream even if the
                // player skipped an earlier spin or reversal consumed a different number of draws.
                if (turnNumber > 1)
                    for (int shift = 0; shift < 32; shift += 8)
                        hash = (hash ^ ((uint)turnNumber >> shift & 255u)) * 16777619u;
                hash ^= hash >> 16;
                hash *= 0x7FEB352Du;
                hash ^= hash >> 15;
                hash *= 0x846CA68Bu;
                hash ^= hash >> 16;
            }
            return hash == 0 ? 0x6D2B79F5u : hash;
        }

        public static BattleWheelResult NextResult(ref uint state) => (BattleWheelResult)NextIndex(ref state, 4);

        public static int NextIndex(ref uint state, int count)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            uint size = (uint)count;
            uint threshold = unchecked(0u - size) % size;
            uint value;
            do
            {
                if (state == 0) state = 0x6D2B79F5u;
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                value = state;
            }
            while (value < threshold);
            return (int)(value % size);
        }

        public static string Name(BattleWheelResult result)
        {
            switch (result)
            {
                case BattleWheelResult.HalfCut: return "斩半";
                case BattleWheelResult.FormationTurn: return "轮转";
                case BattleWheelResult.DarkWhisper: return "暗语";
                case BattleWheelResult.ReverseIntent: return "反转";
                default: return string.Empty;
            }
        }
    }
}
