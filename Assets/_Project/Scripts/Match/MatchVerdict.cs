using System;

namespace FantasyManager.Match
{
    /// <summary>
    /// Match verdict (meta-ui spec §8.10, design §5.3 2026-06-30): compares the
    /// NORMALIZED remaining HP (hp / maxHp per team), never the absolute HP — a
    /// small team that kept 60% beats a big team that kept 40% of a larger pool.
    /// Pure static, Team0 = player. max ≤ 0 → ratio 0. |r0 − r1| ≤ DrawEpsilon → Draw.
    /// Display/reward input only — never feeds the sim.
    /// </summary>
    public static class MatchVerdict
    {
        public const float DrawEpsilon = 0.001f;

        public static MatchOutcome Judge(float hp0, float max0, float hp1, float max1)
        {
            float r0 = Ratio(hp0, max0);
            float r1 = Ratio(hp1, max1);
            float diff = r0 - r1;
            if (Math.Abs(diff) <= DrawEpsilon) return MatchOutcome.Draw;
            return diff > 0f ? MatchOutcome.Win : MatchOutcome.Lose;
        }

        /// <summary>Remaining-HP ratio; 0 when the team has no max HP (empty / broken data).</summary>
        public static float Ratio(float hp, float max) => max > 0f ? hp / max : 0f;
    }
}
