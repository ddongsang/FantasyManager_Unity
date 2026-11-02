using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.Genetics;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// AlleleExpression weighted-draw + mutation tests (genetics-breeding §11).
    /// Calls AlleleExpression directly with an injected dominance dict + tuning
    /// — no provider mock needed. The rate>0 mutation case uses GeneticsTuning's
    /// internal test ctor (exposed via InternalsVisibleTo).
    /// </summary>
    public class AlleleExpressionTests
    {
        private static GeneticsTuning DefaultTuning() => new GeneticsTuning(3, 1, 8, 0f, 2f);

        private static AllelePool Pool(params (int id, int count)[] entries)
        {
            var pool = new AllelePool();
            foreach (var e in entries) pool.AddAllele(e.id, e.count);
            return pool;
        }

        [Test]
        public void ExpressPersonality_EmptyPool_ReturnsZero()
        {
            var dom = new Dictionary<int, AlleleDominance>();
            var rng = new GeneticsRng(1);
            Assert.AreEqual(0, AlleleExpression.ExpressPersonality(new AllelePool(), dom, DefaultTuning(), ref rng));
        }

        [Test]
        public void ExpressPersonality_SingleDominant_ReturnsThatId()
        {
            var dom = new Dictionary<int, AlleleDominance> { { 5, AlleleDominance.Dominant } };
            AllelePool pool = Pool((5, 2));
            for (uint seed = 0; seed < 8; seed++)
            {
                var rng = new GeneticsRng(seed);
                Assert.AreEqual(5, AlleleExpression.ExpressPersonality(pool, dom, DefaultTuning(), ref rng));
            }
        }

        [Test]
        public void ExpressPersonality_DominantVsRecessive_75to25()
        {
            // {1:2 dominant (w3→6), 4:2 recessive (w1→2)} total 8 → P(1)=6/8=0.75.
            var dom = new Dictionary<int, AlleleDominance>
            {
                { 1, AlleleDominance.Dominant },
                { 4, AlleleDominance.Recessive },
            };
            AllelePool pool = Pool((1, 2), (4, 2));
            GeneticsTuning tuning = DefaultTuning();
            var rng = new GeneticsRng(12345);

            int oneCount = 0;
            const int trials = 10000;
            for (int i = 0; i < trials; i++)
            {
                if (AlleleExpression.ExpressPersonality(pool, dom, tuning, ref rng) == 1) oneCount++;
            }

            float ratio = oneCount / (float)trials;
            Assert.That(ratio, Is.InRange(0.72f, 0.78f));
        }

        [Test]
        public void ExpressPersonality_SameSeed_Reproduces()
        {
            var dom = new Dictionary<int, AlleleDominance>
            {
                { 1, AlleleDominance.Dominant },
                { 3, AlleleDominance.Dominant },
                { 4, AlleleDominance.Recessive },
            };
            AllelePool pool = Pool((1, 2), (3, 1), (4, 2));
            GeneticsTuning tuning = DefaultTuning();

            var a = new GeneticsRng(9999);
            var b = new GeneticsRng(9999);
            for (int i = 0; i < 100; i++)
            {
                int ra = AlleleExpression.ExpressPersonality(pool, dom, tuning, ref a);
                int rb = AlleleExpression.ExpressPersonality(pool, dom, tuning, ref b);
                Assert.AreEqual(ra, rb);
            }
        }

        [Test]
        public void ExpressPersonality_PoolOrderIrrelevant()
        {
            var dom = new Dictionary<int, AlleleDominance>
            {
                { 1, AlleleDominance.Dominant },
                { 4, AlleleDominance.Recessive },
            };
            AllelePool forward = Pool((1, 2), (4, 2));
            AllelePool reversed = Pool((4, 2), (1, 2)); // reversed insertion order
            GeneticsTuning tuning = DefaultTuning();

            for (uint seed = 1; seed <= 50; seed++)
            {
                var ra = new GeneticsRng(seed);
                var rb = new GeneticsRng(seed);
                Assert.AreEqual(
                    AlleleExpression.ExpressPersonality(forward, dom, tuning, ref ra),
                    AlleleExpression.ExpressPersonality(reversed, dom, tuning, ref rb),
                    $"seed {seed}: pool order changed the result (sort determinism broken)");
            }
        }

        [Test]
        public void ExpressFromPool_UnknownAllele_SkipsWithWarn()
        {
            // id 99 has no dominance entry → skipped (with a warn); only id 1
            // remains, so the result is always 1.
            var dom = new Dictionary<int, AlleleDominance> { { 1, AlleleDominance.Dominant } };
            AllelePool pool = Pool((1, 2), (99, 2));
            for (uint seed = 0; seed < 16; seed++)
            {
                var rng = new GeneticsRng(seed);
                Assert.AreEqual(1, AlleleExpression.ExpressPersonality(pool, dom, DefaultTuning(), ref rng));
            }
        }

        [Test]
        public void ExpressBasicSkill_RateZero_NeverMutates()
        {
            // rate=0 (disabled). Pool total 8 ≥ threshold, so only the rate guard keeps
            // mutation off. A mutated result would be ≥ 100 (baseId+100).
            var dom = new Dictionary<int, AlleleDominance>
            {
                { 1, AlleleDominance.Dominant },
                { 4, AlleleDominance.Dominant },
            };
            AllelePool pool = Pool((1, 5), (4, 3));
            GeneticsTuning tuning = DefaultTuning(); // rate 0
            var rng = new GeneticsRng(2024);
            for (int i = 0; i < 5000; i++)
            {
                int r = AlleleExpression.ExpressBasicSkill(pool, dom, tuning, ref rng);
                Assert.Less(r, 100, "rate=0 must never mutate (v1 disabled)");
            }
        }

        [Test]
        public void ExpressBasicSkill_Mutation_ExpressesBasePlus100_PoolKeepsOriginalOnly()
        {
            // rate 100 / cap 100 = certain mutation (pool total 8 >= threshold 8, K2 §14).
            var dom = new Dictionary<int, AlleleDominance> { { 1, AlleleDominance.Dominant } };
            AllelePool pool = Pool((1, 8));
            var tuning = new GeneticsTuning(3, 1, 8, 100f, 100f);
            var rng = new GeneticsRng(5);

            Assert.AreEqual(101, AlleleExpression.ExpressBasicSkill(pool, dom, tuning, ref rng));
            Assert.AreEqual(8, pool.GetCount(1));
            Assert.AreEqual(0, pool.GetCount(101), "the enhanced id is not carried into the pool");
        }

        [Test]
        public void ExpressBasicSkill_BelowThreshold_NeverMutatesEvenWithRate()
        {
            var dom = new Dictionary<int, AlleleDominance> { { 1, AlleleDominance.Dominant } };
            AllelePool pool = Pool((1, 7)); // total 7 < threshold 8
            var tuning = new GeneticsTuning(3, 1, 8, 100f, 100f);
            var rng = new GeneticsRng(5);

            for (int i = 0; i < 200; i++) Assert.AreEqual(1, AlleleExpression.ExpressBasicSkill(pool, dom, tuning, ref rng));
        }

        [Test]
        public void ExpressBasicSkill_RateEnabled_Statistical()
        {
            // Test-only tuning rate=0.4, cap=2, threshold=8. Pool {1:5,4:3}=8,
            // both dominant → P(express=1)=15/24=0.625, P(4)=0.375.
            // chance(1)=min(0.4*5,2)=2%, chance(4)=min(0.4*3,2)=1.2% →
            // overall mutation rate ≈ 0.625*0.02 + 0.375*0.012 = 0.017.
            var dom = new Dictionary<int, AlleleDominance>
            {
                { 1, AlleleDominance.Dominant },
                { 4, AlleleDominance.Dominant },
            };
            AllelePool pool = Pool((1, 5), (4, 3));
            var tuning = new GeneticsTuning(3, 1, 8, 0.4f, 2f);
            var rng = new GeneticsRng(777);

            int mutations = 0;
            const int trials = 100000;
            for (int i = 0; i < trials; i++)
            {
                if (AlleleExpression.ExpressBasicSkill(pool, dom, tuning, ref rng) >= 100) mutations++;
            }

            float rate = mutations / (float)trials;
            Assert.That(rate, Is.InRange(0.012f, 0.020f));
        }
    }
}
