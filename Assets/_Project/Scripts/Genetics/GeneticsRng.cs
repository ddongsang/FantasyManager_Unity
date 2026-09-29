namespace FantasyManager.Genetics
{
    /// <summary>
    /// Deterministic xorshift128 RNG (Marsaglia 2003) seeded via SplitMix32 —
    /// the SAME algorithm as <c>FantasyManager.Combat.CombatRng</c>, but a
    /// separate type OWNED by Genetics. CombatRng is the combat sim's
    /// client/server shared-sim determinism contract and forbids Genetics/Meta
    /// from depending on it (ADR 2026-09-11); Genetics is a distinct
    /// server-authoritative determinism boundary, so it carries its own stream
    /// type rather than referencing Combat. Engine-agnostic (no UnityEngine):
    /// breeding/expression is server-authoritative logic destined for a
    /// headless .NET backend in v2.
    ///
    /// Struct (value type): BreedChild creates one instance and shares it by
    /// <c>ref</c> across every draw so the draw ORDER is fixed = deterministic.
    /// </summary>
    public struct GeneticsRng
    {
        private uint _x, _y, _z, _w;

        public GeneticsRng(uint seed)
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

        public int Range(int minInclusive, int maxExclusive) =>
            minInclusive + (int)(NextUInt() % (uint)(maxExclusive - minInclusive));

        // Percent roll 0~100. Mirrors CombatRng.RollPercent EXACTLY: chance<=0 →
        // false WITHOUT drawing (stream unchanged — critical for the v1 rate=0
        // mutation path, §5.4), >=100 → true, else NextFloat01*100 < chance.
        public bool RollPercent(float chancePercent)
        {
            if (chancePercent <= 0f) return false;
            if (chancePercent >= 100f) return true;
            return NextFloat01() * 100f < chancePercent;
        }
    }
}
