using System;
using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.UI;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// acquisition spec §10.10 — every acquisition enum value has Korean text.
    /// Success values (FailReason.None / ParentEligibility.Ok) are null by contract
    /// (pick mode: null reason = selectable, spec §10.9). Also covers the result
    /// summary line format (§10.4).
    /// </summary>
    public class AcquisitionTextTests
    {
        [Test]
        public void EveryFailReason_HasText_ExceptNone()
        {
            foreach (AcquisitionFailReason reason in Enum.GetValues(typeof(AcquisitionFailReason)))
            {
                string text = AcquisitionText.Of(reason);
                if (reason == AcquisitionFailReason.None)
                {
                    Assert.IsNull(text, "None = nothing to show");
                    continue;
                }
                Assert.IsFalse(string.IsNullOrEmpty(text), $"{reason} has no text");
                StringAssert.DoesNotContain("(", text, $"{reason} hit the unmapped fallback");
            }
        }

        [Test]
        public void EveryParentEligibility_HasText_ExceptOk()
        {
            foreach (ParentEligibility value in Enum.GetValues(typeof(ParentEligibility)))
            {
                string text = AcquisitionText.Of(value);
                if (value == ParentEligibility.Ok)
                {
                    Assert.IsNull(text, "Ok = selectable (no disabled reason)");
                    continue;
                }
                Assert.IsFalse(string.IsNullOrEmpty(text), $"{value} has no text");
                StringAssert.DoesNotContain("(", text, $"{value} hit the unmapped fallback");
            }
        }

        [Test]
        public void EveryHeroGrade_HasLabel()
        {
            foreach (HeroGrade grade in Enum.GetValues(typeof(HeroGrade)))
            {
                Assert.AreEqual(grade.ToString(), AcquisitionText.Of(grade));
            }
        }

        [Test]
        public void ResultSummary_HighestFirst_OmitsZeroGrades()
        {
            var results = new List<AcquiredHero>
            {
                new("a", 1, HeroGrade.R, true),
                new("b", 2, HeroGrade.SSR, true),
                new("c", 1, HeroGrade.R, false),
                new("d", 3, HeroGrade.SR, true),
            };

            Assert.AreEqual("SSR ×1 · SR ×1 · R ×2", AcquireResultScreen.Summary(results));
            Assert.AreEqual(string.Empty, AcquireResultScreen.Summary(new List<AcquiredHero>()));
        }
    }
}
