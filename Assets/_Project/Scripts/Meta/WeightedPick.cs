using System.Collections.Generic;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Integer weighted pick (acquisition spec §6.2). Weights ≤ 0 are skipped.
    /// Exactly ONE <see cref="MetaRng.Range"/> draw per call (stream consumption is
    /// part of the determinism contract); a total of 0 draws nothing.
    /// </summary>
    public static class WeightedPick
    {
        /// <returns>Index into <paramref name="weights"/>, or -1 when no positive weight exists.</returns>
        public static int Pick(IReadOnlyList<int> weights, ref MetaRng rng)
        {
            if (weights == null) return -1;

            long total = 0;
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i] > 0) total += weights[i];
            }
            if (total <= 0) return -1;

            // Range takes int bounds; a total above int.MaxValue is not a realistic table.
            long roll = rng.Range(0, (int)System.Math.Min(total, int.MaxValue));
            long cumulative = 0;
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i] <= 0) continue;
                cumulative += weights[i];
                if (roll < cumulative) return i;
            }
            return -1; // unreachable (roll < total)
        }
    }
}
