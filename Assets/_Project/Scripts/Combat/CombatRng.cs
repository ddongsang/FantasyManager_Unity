using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Deterministic xorshift128 RNG (Marsaglia 2003) seeded via SplitMix32.
    /// Owned by FantasyManager.Combat — the combat sim's client/server shared
    /// determinism contract. Not Core/shared: server-authoritative logic
    /// (Genetics/Meta) must not depend on this.
    /// Struct (value type): callers hold the stream by value (per-round stream).
    /// </summary>
    public struct CombatRng
    {
        private uint _x, _y, _z, _w;

        public CombatRng(uint seed)
        {
            // Expand a single seed into 128 bits of state (small seed
            // differences fan out into large state differences). All-zero
            // state is forbidden.
            _x = SplitMix32(ref seed);
            _y = SplitMix32(ref seed);
            _z = SplitMix32(ref seed);
            _w = SplitMix32(ref seed);
            if ((_x | _y | _z | _w) == 0u) _x = 0x9E3779B9u;
        }

        // Match+round stream factory. Ported from UE FRandomStream(MatchSeed ^ RoundIndex).
        public static CombatRng ForRound(int matchSeed, int roundIndex)
            => new CombatRng(unchecked((uint)matchSeed ^ (uint)roundIndex));

        /// <summary>
        /// combat-sim-core §6.8 rule 2 — the team that goes first on an equal-speed cross-team pair in round
        /// <paramref name="roundIndex"/>: (SplitMix32(matchSeed ^ 0x7F4A7C15) &amp; 1) ^ (roundIndex &amp; 1). Round 0 is
        /// decided by the seed, then it alternates every round. Pure separate hash — consumes no round stream,
        /// so every other draw is unchanged. Returns 0 or 1.
        /// </summary>
        public static int TieFirstTeam(int matchSeed, int roundIndex)
        {
            unchecked
            {
                uint s = (uint)(matchSeed ^ 0x7F4A7C15);
                return (int)(SplitMix32(ref s) & 1u) ^ (roundIndex & 1);
            }
        }

        private static uint SplitMix32(ref uint s)
        {
            unchecked
            {
                s += 0x9E3779B9u;
                uint z = s;
                z = (z ^ (z >> 16)) * 0x85EBCA6Bu;
                z = (z ^ (z >> 13)) * 0xC2B2AE35u;
                return z ^ (z >> 16);
            }
        }

        public uint NextUInt()
        {
            unchecked
            {
                uint t = _x ^ (_x << 11);
                _x = _y; _y = _z; _z = _w;
                _w = _w ^ (_w >> 19) ^ (t ^ (t >> 8));
                return _w;
            }
        }

        // [0,1) — 24-bit mantissa (platform-independent int→float conversion).
        public float NextFloat01() => (NextUInt() & 0xFFFFFFu) / 16777216f;

        public float Range(float min, float max) => min + (max - min) * NextFloat01();

        public int Range(int minInclusive, int maxExclusive) =>
            minInclusive + (int)(NextUInt() % (uint)(maxExclusive - minInclusive));
    }

    /// <summary>
    /// Roll helpers ported from the UE API, provided as extension methods.
    /// </summary>
    public static class CombatRngRolls
    {
        // Percent roll 0~100. Ported from UE RollHit/RollEvade/RollCritical.
        // chance<=0 → false, >=100 → true.
        public static bool RollPercent(this ref CombatRng rng, float chancePercent)
        {
            if (chancePercent <= 0f) return false;
            if (chancePercent >= 100f) return true;
            return rng.NextFloat01() * 100f < chancePercent;
        }

        // Weighted pick (§4 three-tier AI decision). Cumulative sum + uniform random.
        // sum<=0 → -1.
        public static int WeightedPick(this ref CombatRng rng, IReadOnlyList<float> weights)
        {
            float sum = 0f;
            for (int i = 0; i < weights.Count; i++) if (weights[i] > 0f) sum += weights[i];
            if (sum <= 0f) return -1;

            float r = rng.NextFloat01() * sum, acc = 0f;
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i] <= 0f) continue;
                acc += weights[i];
                if (r < acc) return i;
            }
            return weights.Count - 1; // floating-point residual guard
        }

        // Count-bounded overload (combat-ai §6.1) — reads weights[0..count) of a
        // reused fixed buffer, so the AI's per-tick WeightedPick allocates
        // nothing (no array slice). Identical single-draw stream behavior as the
        // list overload; sum <= 0 -> -1. Callers keep every candidate's target
        // valid over [0..count), so the residual-guard index is always valid.
        public static int WeightedPick(this ref CombatRng rng, float[] weights, int count)
        {
            float sum = 0f;
            for (int i = 0; i < count; i++) if (weights[i] > 0f) sum += weights[i];
            if (sum <= 0f) return -1;

            float r = rng.NextFloat01() * sum, acc = 0f;
            for (int i = 0; i < count; i++)
            {
                if (weights[i] <= 0f) continue;
                acc += weights[i];
                if (r < acc) return i;
            }
            return count - 1; // floating-point residual guard
        }
    }
}
