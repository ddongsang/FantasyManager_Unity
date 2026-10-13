using System.Collections.Generic;
using FantasyManager.Meta;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>acquisition spec §6.2/§16 — WeightedPick determinism, zero-weight skip, empty total, distribution.</summary>
    public class WeightedPickTests
    {
        [Test]
        public void SameSeed_SameSequence()
        {
            var weights = new List<int> { 5, 15, 30, 50 };
            var a = new MetaRng(1234u);
            var b = new MetaRng(1234u);

            for (int i = 0; i < 200; i++)
            {
                Assert.AreEqual(WeightedPick.Pick(weights, ref a), WeightedPick.Pick(weights, ref b));
            }
        }

        [Test]
        public void ZeroAndNegativeWeights_AreNeverPicked()
        {
            var weights = new List<int> { 0, 10, -5, 0, 20 };
            var rng = new MetaRng(7u);

            for (int i = 0; i < 2000; i++)
            {
                int picked = WeightedPick.Pick(weights, ref rng);
                Assert.IsTrue(picked == 1 || picked == 4, $"picked {picked}");
            }
        }

        [Test]
        public void TotalZero_ReturnsMinusOne_WithoutDrawing()
        {
            var rng = new MetaRng(99u);
            var untouched = new MetaRng(99u);

            Assert.AreEqual(-1, WeightedPick.Pick(new List<int>(), ref rng));
            Assert.AreEqual(-1, WeightedPick.Pick(new List<int> { 0, -1 }, ref rng));
            Assert.AreEqual(-1, WeightedPick.Pick(null, ref rng));

            Assert.AreEqual(untouched.NextUInt(), rng.NextUInt()); // stream not consumed
        }

        [Test]
        public void SinglePositiveWeight_AlwaysThatIndex()
        {
            var rng = new MetaRng(5u);
            var weights = new List<int> { 0, 0, 3 };

            for (int i = 0; i < 50; i++) Assert.AreEqual(2, WeightedPick.Pick(weights, ref rng));
        }

        [Test]
        public void Distribution_ApproximatesWeights()
        {
            var weights = new List<int> { 10, 30, 60 };
            var counts = new int[3];
            var rng = new MetaRng(20261012u);
            const int draws = 100000;

            for (int i = 0; i < draws; i++) counts[WeightedPick.Pick(weights, ref rng)]++;

            Assert.That(counts[0] / (double)draws, Is.EqualTo(0.10).Within(0.01));
            Assert.That(counts[1] / (double)draws, Is.EqualTo(0.30).Within(0.01));
            Assert.That(counts[2] / (double)draws, Is.EqualTo(0.60).Within(0.01));
        }

        [Test]
        public void MetaRng_MatchesGeneticsRngAlgorithm()
        {
            var meta = new MetaRng(42u);
            var genetics = new FantasyManager.Genetics.GeneticsRng(42u);

            for (int i = 0; i < 20; i++) Assert.AreEqual(genetics.NextUInt(), meta.NextUInt());
        }
    }
}
