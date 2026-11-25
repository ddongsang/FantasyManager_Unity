using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Genetics
{
    /// <summary>
    /// Weighted allele-expression draw (design §3, UE §3.3). Dominant alleles
    /// pull weight 3, recessive weight 1 (× copies held). Personality has no
    /// mutation; basic skill runs a mutation post-process (§5.4, disabled in v1
    /// via rate=0). Returns the expressed AlleleId, or 0 for an empty pool /
    /// zero total weight. Pure + engine-agnostic.
    /// </summary>
    public static class AlleleExpression
    {
        // Personality: straight weighted pick, no mutation.
        public static int ExpressPersonality(
            AllelePool pool, IReadOnlyDictionary<int, AlleleDominance> dominance,
            GeneticsTuning tuning, ref GeneticsRng rng)
        {
            return ExpressFromPool(pool, dominance, tuning, ref rng);
        }

        // Leader trait (deck-leader §2.2): same path as personality — straight weighted pick, NO mutation.
        public static int ExpressLeaderTrait(
            AllelePool pool, IReadOnlyDictionary<int, AlleleDominance> dominance,
            GeneticsTuning tuning, ref GeneticsRng rng)
        {
            return ExpressFromPool(pool, dominance, tuning, ref rng);
        }

        // Basic skill: weighted pick + mutation post-process (§5.3).
        public static int ExpressBasicSkill(
            AllelePool pool, IReadOnlyDictionary<int, AlleleDominance> dominance,
            GeneticsTuning tuning, ref GeneticsRng rng)
        {
            int expressed = ExpressFromPool(pool, dominance, tuning, ref rng);
            if (expressed == 0) return 0;

            // Mutation (§5.4). With rate=0 the guard is false, so this block
            // NEVER runs — no RollPercent, no extra draw, the rng stream is
            // identical to the personality-only path. Shipped data uses rate=0.4 (skills §12).
            if (tuning.MutationRatePercent > 0f && pool.TotalCount() >= tuning.MutationThreshold)
            {
                int count = pool.GetCount(expressed);
                float chance = Math.Min(tuning.MutationRatePercent * count, tuning.MutationCapPercent);
                if (rng.RollPercent(chance))
                {
                    int mutated = ApplyMutation(expressed);
                    // Mutation touches only the RETURNED (expressed) value — the
                    // child pool keeps the original allele, so the enhanced value
                    // is not carried to the next generation (UE §3.5).
                    Log.Info($"Genetics mutation: {expressed} -> {mutated}");
                    return mutated;
                }
            }
            return expressed;
        }

        // v1 placeholder mapping (no EnhancedSkillTable yet, §5.4).
        private static int ApplyMutation(int baseId) => baseId + 100;

        // Determinism core (§5.2). All weights are integers (weight × copies), so
        // the cumulative pick is pure integer arithmetic — no float residual.
        private static int ExpressFromPool(
            AllelePool pool, IReadOnlyDictionary<int, AlleleDominance> dominance,
            GeneticsTuning tuning, ref GeneticsRng rng)
        {
            if (pool == null || pool.IsEmpty())
            {
                Log.Warn("AlleleExpression: empty pool, expressing 0.");
                return 0;
            }

            // 1. Collect (id, weight). weight = WeightOf(dominance) × copies.
            var entries = new List<(int Id, int Weight)>(pool.Entries.Count);
            foreach (AlleleEntry e in pool.Entries)
            {
                if (!dominance.TryGetValue(e.Id, out AlleleDominance dom))
                {
                    Log.Warn($"AlleleExpression: unknown allele id {e.Id}, skipped.");
                    continue;
                }
                entries.Add((e.Id, tuning.WeightOf(dom) * e.Count));
            }

            // 2. Sort by AlleleId ascending. AllelePool.Entries is in merge /
            //    insertion order, which is NOT semantic — the same seed must map
            //    to the same expressed id regardless of how the pool was
            //    assembled, so we fix a canonical order before the pick.
            //    (Breeding is a rare user action, not a hot path — the small
            //    alloc/sort here is fine.)
            entries.Sort((a, b) => a.Id.CompareTo(b.Id));

            int total = 0;
            foreach (var en in entries) total += en.Weight;
            if (total <= 0) return 0;

            // 3. Integer cumulative pick over [0, total).
            int pick = rng.Range(0, total);
            int acc = 0;
            foreach (var en in entries)
            {
                acc += en.Weight;
                if (pick < acc) return en.Id;
            }
            return entries[entries.Count - 1].Id; // unreachable guard
        }
    }
}
