using System;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Seed suppliers for Meta operations (acquisition spec §5.3). Services take a
    /// <c>Func&lt;int&gt; nextSeed</c> so tests inject fixed seeds; the bootstrap uses
    /// <see cref="Default"/>. Seed GENERATION is the one place a non-deterministic
    /// source is allowed — every draw after it goes through the seeded MetaRng.
    /// Shared by gacha now and recruit/breeding later.
    /// </summary>
    public static class SeedSource
    {
        /// <summary>
        /// TickCount XOR (++counter × golden-ratio constant): two calls within the
        /// same millisecond still get different seeds. One counter per returned
        /// delegate (not thread-safe — Meta operations run on the main thread).
        /// </summary>
        public static Func<int> Default()
        {
            uint counter = 0;
            return () => unchecked(Environment.TickCount ^ (int)(++counter * 0x9E3779B9u));
        }
    }
}
