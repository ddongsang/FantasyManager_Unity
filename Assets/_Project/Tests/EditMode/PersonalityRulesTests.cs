using System.Collections.Generic;
using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>hero-roster §12.1 / §12.8 — the pure personality rules shared by sim and UI.</summary>
    public class PersonalityRulesTests
    {
        private static readonly PersonalityTierData Light = Tier(1, 1.3f, 0.7f, 0.12f);
        private static readonly PersonalityTierData Clear = Tier(4, 1.5f, 0.5f, 0.15f);
        private static readonly PersonalityTierData Strong = Tier(8, 1.7f, 0.3f, 0.18f);
        private static readonly List<PersonalityTierData> Tiers = new() { Light, Clear, Strong };

        private static PersonalityTierData Tier(int min, float boost, float reduce, float shift) =>
            new PersonalityTierData { Id = min, MinCount = min, BoostMul = boost, ReduceMul = reduce, PreserveShift = shift };

        [TestCase(0, 1)]
        [TestCase(1, 1)]
        [TestCase(2, 1)]
        [TestCase(3, 1)]
        [TestCase(4, 4)]
        [TestCase(7, 4)]
        [TestCase(8, 8)]
        [TestCase(100, 8)]
        public void ResolveTier_Boundaries(int count, int expectedMinCount) =>
            Assert.AreEqual(expectedMinCount, PersonalityRules.ResolveTier(Tiers, count).MinCount);

        [Test]
        public void ResolveTier_NoRows_IsNull()
        {
            Assert.IsNull(PersonalityRules.ResolveTier(null, 2));
            Assert.IsNull(PersonalityRules.ResolveTier(new List<PersonalityTierData>(), 2));
        }

        [Test]
        public void Judge_BoostReducedNormal()
        {
            var row = new PersonalityAlleleData { BoostTactics = new[] { "Preserve" }, ReducedTactics = new[] { "AllIn" } };

            Assert.AreEqual(PersonalityFollow.Boost, PersonalityRules.Judge(row, "Preserve"));
            Assert.AreEqual(PersonalityFollow.Reduced, PersonalityRules.Judge(row, "AllIn"));
            Assert.AreEqual(PersonalityFollow.Normal, PersonalityRules.Judge(row, "Phalanx"));
            Assert.AreEqual(PersonalityFollow.Normal, PersonalityRules.Judge(row, "None"));
            Assert.AreEqual(PersonalityFollow.Normal, PersonalityRules.Judge(row, null));
            Assert.AreEqual(PersonalityFollow.Normal, PersonalityRules.Judge(null, "Preserve"));
            Assert.AreEqual(PersonalityFollow.Normal, PersonalityRules.Judge(new PersonalityAlleleData(), "Preserve"));
        }

        [Test]
        public void TacticMul_PerFollow()
        {
            Assert.AreEqual(1.3f, PersonalityRules.TacticMul(PersonalityFollow.Boost, Light, out _));
            Assert.AreEqual(0.3f, PersonalityRules.TacticMul(PersonalityFollow.Reduced, Strong, out _));
            Assert.AreEqual(1f, PersonalityRules.TacticMul(PersonalityFollow.Normal, Strong, out _));
            Assert.AreEqual(1f, PersonalityRules.TacticMul(PersonalityFollow.Boost, null, out bool replaced));
            Assert.IsFalse(replaced);
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        public void SanitizeMul_InvalidBecomesOne(float mul)
        {
            Assert.AreEqual(1f, PersonalityRules.SanitizeMul(mul, out bool replaced));
            Assert.IsTrue(replaced);
            Assert.AreEqual(100f, PersonalityRules.ApplyStatMul(100f, mul, out _));
        }

        [Test]
        public void ApplyStatMul_PinsToFloat_AndOneIsUnchanged()
        {
            Assert.AreEqual((float)(4800f * 1.08f), PersonalityRules.ApplyStatMul(4800f, 1.08f, out bool replaced));
            Assert.IsFalse(replaced);
            Assert.AreEqual(123.456f, PersonalityRules.ApplyStatMul(123.456f, 1f, out _));
        }

        [Test]
        public void ScaleFactorAndTerm()
        {
            Assert.AreEqual(0.805f, PersonalityRules.ScaleFactor(0.85f, 1.3f, out _), 1e-6f); // phalanx speed
            Assert.AreEqual(-0.104f, PersonalityRules.ScaleTerm(-0.08f, 1.3f), 1e-6f);
            Assert.AreEqual(1.05f, PersonalityRules.ScaleFactor(1.1f, 0.5f, out bool replaced), 1e-6f);
            Assert.IsFalse(replaced);
        }

        [Test]
        public void MulOne_ReturnsInputUnchanged()
        {
            Assert.AreEqual(0.85f, PersonalityRules.ScaleFactor(0.85f, 1f, out _));
            Assert.AreEqual(0.07f, PersonalityRules.ScaleTerm(0.07f, 1f));
            Assert.AreEqual(0.4f, PersonalityRules.ScaleDifference(0.1234567f, 0.4f, 1f));
        }

        [Test]
        public void ScaleFactor_NonPositiveResult_BecomesOne()
        {
            Assert.AreEqual(1f, PersonalityRules.ScaleFactor(0.2f, 1.7f, out bool replaced));
            Assert.IsTrue(replaced);
        }

        [Test]
        public void SkirmishDifference_AndClamps()
        {
            Assert.AreEqual(0.99f, PersonalityRules.ScaleDifference(0.6f, 0.9f, 1.3f), 1e-6f);
            Assert.AreEqual(0.75f, PersonalityRules.ScaleDifference(0.6f, 0.9f, 0.5f), 1e-6f);
            Assert.AreEqual(0f, PersonalityRules.ClampStopSeconds(-0.1f));
            Assert.AreEqual(0.2f, PersonalityRules.ClampStopSeconds(0.2f));
            Assert.AreEqual(1f, PersonalityRules.ClampBackstepSpeed(1.11f));
            Assert.AreEqual(0.9f, PersonalityRules.ClampBackstepSpeed(0.9f));
        }

        [Test]
        public void PreserveThreshold_ShiftAndClamp()
        {
            Assert.AreEqual(0.52f, PersonalityRules.PreserveThreshold(0.4f, PersonalityFollow.Boost, Light), 1e-6f);
            Assert.AreEqual(0.58f, PersonalityRules.PreserveThreshold(0.4f, PersonalityFollow.Boost, Strong), 1e-6f);
            Assert.AreEqual(0.28f, PersonalityRules.PreserveThreshold(0.4f, PersonalityFollow.Reduced, Light), 1e-6f);
            Assert.AreEqual(1f, PersonalityRules.PreserveThreshold(0.95f, PersonalityFollow.Boost, Light));
            Assert.AreEqual(0f, PersonalityRules.PreserveThreshold(0.05f, PersonalityFollow.Reduced, Light));
            Assert.AreEqual(0.4f, PersonalityRules.PreserveThreshold(0.4f, PersonalityFollow.Normal, Strong));
            Assert.AreEqual(0.4f, PersonalityRules.PreserveThreshold(0.4f, PersonalityFollow.Boost, null));
        }
    }
}
