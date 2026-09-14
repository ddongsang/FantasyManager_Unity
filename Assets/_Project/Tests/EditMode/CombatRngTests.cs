using FantasyManager.Combat;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class CombatRngTests
    {
        [Test]
        public void CombatRng_SameSeed_SameSequence()
        {
            var a = CombatRng.ForRound(42, 1);
            var b = CombatRng.ForRound(42, 1);

            for (int i = 0; i < 1000; i++)
            {
                Assert.AreEqual(a.NextUInt(), b.NextUInt());
            }
        }

        [Test]
        public void CombatRng_DifferentRound_DifferentSequence()
        {
            var a = CombatRng.ForRound(42, 1);
            var b = CombatRng.ForRound(42, 2);

            bool anyDifferent = false;
            for (int i = 0; i < 32; i++)
            {
                if (a.NextUInt() != b.NextUInt())
                {
                    anyDifferent = true;
                    break;
                }
            }

            Assert.IsTrue(anyDifferent, "Expected different round streams to diverge within the first 32 values.");
        }

        [Test]
        public void CombatRng_RollPercent_Statistical()
        {
            var rng = CombatRng.ForRound(7, 1);
            int hits = 0;
            const int trials = 100000;

            for (int i = 0; i < trials; i++)
            {
                if (rng.RollPercent(75f)) hits++;
            }

            float ratio = hits / (float)trials;
            Assert.That(ratio, Is.InRange(0.735f, 0.765f));
        }

        [Test]
        public void CombatRng_RollPercent_Bounds()
        {
            for (uint seed = 0; seed < 8; seed++)
            {
                var rng = CombatRng.ForRound((int)seed, 1);
                Assert.IsFalse(rng.RollPercent(0f));
                Assert.IsTrue(rng.RollPercent(100f));
            }
        }

        [Test]
        public void CombatRng_WeightedPick_Distribution()
        {
            var rng = CombatRng.ForRound(11, 1);
            float[] weights = { 1f, 3f, 6f };
            int[] counts = new int[3];
            const int trials = 60000;

            for (int i = 0; i < trials; i++)
            {
                int pick = rng.WeightedPick(weights);
                counts[pick]++;
            }

            Assert.That(counts[0] / (float)trials, Is.InRange(0.08f, 0.12f));
            Assert.That(counts[1] / (float)trials, Is.InRange(0.28f, 0.32f));
            Assert.That(counts[2] / (float)trials, Is.InRange(0.58f, 0.62f));

            var zeroRng = CombatRng.ForRound(11, 1);
            Assert.AreEqual(-1, zeroRng.WeightedPick(new float[] { 0f, 0f, 0f }));
        }

        [Test]
        public void CombatRng_Float01_Range()
        {
            var rng = CombatRng.ForRound(3, 1);

            for (int i = 0; i < 10000; i++)
            {
                float v = rng.NextFloat01();
                Assert.That(v, Is.GreaterThanOrEqualTo(0f));
                Assert.That(v, Is.LessThan(1f));
            }
        }
    }
}
