using System.Text.RegularExpressions;
using FantasyManager.Data;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// rewards-season spec §5.2 / §15 — RankPointFormula: the §5.2 scenario table, verdict/sign
    /// consistency (Win ⇒ Base ≥ +Min, Lose ⇒ Base ≤ −Min, Draw ⇒ 0), AwayFromZero rounding,
    /// Min &gt; Max correction (RewardTuning) and max ≤ 0 teams.
    /// </summary>
    public class RankPointFormulaTests
    {
        private const int Min = 1;
        private const int Max = 10;
        private const int Bonus = 2;

        private static MatchSettlementInput In(float hp0, float max0, float hp1, float max1,
            bool wiped0 = false, bool wiped1 = false) =>
            new MatchSettlementInput(hp0, max0, hp1, max1, wiped0, wiped1);

        private static RankPointBreakdown Run(MatchSettlementInput input, int min = Min, int max = Max, int bonus = Bonus) =>
            RankPointFormula.Compute(input, min, max, bonus);

        // ── §5.2 table ───────────────────────────────────────────────────

        [Test]
        public void Table_TotalWin_Plus12()
        {
            RankPointBreakdown r = Run(In(1000f, 1000f, 0f, 1000f, wiped1: true));
            Assert.AreEqual(MatchOutcome.Win, r.Outcome);
            Assert.AreEqual(10, r.BaseDelta);
            Assert.AreEqual(2, r.WipeBonus);
            Assert.AreEqual(12, r.RequestedDelta);
        }

        [Test]
        public void Table_TotalLoss_Minus12()
        {
            RankPointBreakdown r = Run(In(0f, 1000f, 1000f, 1000f, wiped0: true));
            Assert.AreEqual(MatchOutcome.Lose, r.Outcome);
            Assert.AreEqual(-10, r.BaseDelta);
            Assert.AreEqual(-2, r.WipeBonus);
            Assert.AreEqual(-12, r.RequestedDelta);
        }

        [Test]
        public void Table_NarrowWin_ClampedToMin_Plus1()
        {
            RankPointBreakdown r = Run(In(400f, 1000f, 350f, 1000f)); // 0.05 × 10 = 0.5 → clamp Min 1
            Assert.AreEqual(MatchOutcome.Win, r.Outcome);
            Assert.AreEqual(1, r.BaseDelta);
            Assert.AreEqual(0, r.WipeBonus);
            Assert.AreEqual(1, r.RequestedDelta);
        }

        [Test]
        public void Table_MidWinWithEnemyWipe_Plus7()
        {
            RankPointBreakdown r = Run(In(450f, 1000f, 0f, 1000f, wiped1: true)); // 4.5 → 5 (AwayFromZero), +2
            Assert.AreEqual(MatchOutcome.Win, r.Outcome);
            Assert.AreEqual(5, r.BaseDelta);
            Assert.AreEqual(2, r.WipeBonus);
            Assert.AreEqual(7, r.RequestedDelta);
        }

        [Test]
        public void Table_MutualWipe_Draw_Zero()
        {
            RankPointBreakdown r = Run(In(0f, 1000f, 0f, 1000f, wiped0: true, wiped1: true));
            Assert.AreEqual(MatchOutcome.Draw, r.Outcome);
            Assert.AreEqual(0, r.BaseDelta);
            Assert.AreEqual(0, r.WipeBonus, "+2 − 2");
            Assert.AreEqual(0, r.RequestedDelta);
        }

        [Test]
        public void Table_SurvivingDraw_Zero()
        {
            RankPointBreakdown r = Run(In(500f, 1000f, 500f, 1000f));
            Assert.AreEqual(MatchOutcome.Draw, r.Outcome);
            Assert.AreEqual(0, r.RequestedDelta);
        }

        // ── Verdict / sign consistency ───────────────────────────────────

        [Test]
        public void Win_BaseAtLeastMin_Lose_BaseAtMostMinusMin_Draw_Zero_Sweep()
        {
            // Mixed team sizes on purpose: the verdict is normalized, so the base must be too.
            float[] hps = { 0f, 1f, 37f, 120f, 299f, 300f, 301f, 450f, 799f, 800f };
            foreach (float hp0 in hps)
            {
                foreach (float hp1 in hps)
                {
                    var input = In(hp0, 800f, hp1 * 2.5f, 2000f);
                    RankPointBreakdown r = Run(input);
                    Assert.AreEqual(MatchVerdict.Judge(input.Team0Hp, input.Team0MaxHp, input.Team1Hp, input.Team1MaxHp), r.Outcome);
                    switch (r.Outcome)
                    {
                        case MatchOutcome.Win:
                            Assert.That(r.BaseDelta, Is.InRange(Min, Max), $"{hp0} vs {hp1}");
                            break;
                        case MatchOutcome.Lose:
                            Assert.That(r.BaseDelta, Is.InRange(-Max, -Min), $"{hp0} vs {hp1}");
                            break;
                        default:
                            Assert.AreEqual(0, r.BaseDelta, $"{hp0} vs {hp1}");
                            break;
                    }
                }
            }
        }

        [Test]
        public void SmallTeamWinsOnRatio_GetsPositiveBase()
        {
            // UE absolute-HP formula would go negative here (ADR 2026-10-14): 300/500 (60%) vs 800/2000 (40%).
            RankPointBreakdown r = Run(In(300f, 500f, 800f, 2000f));
            Assert.AreEqual(MatchOutcome.Win, r.Outcome);
            Assert.AreEqual(2, r.BaseDelta); // 0.2 × 10
        }

        // ── Rounding ─────────────────────────────────────────────────────

        [Test]
        public void Rounding_IsAwayFromZero_NotBankers()
        {
            // 0.75 − 0.5 = 0.25 × 10 = 2.5 → 3 (banker's would give 2).
            Assert.AreEqual(3, Run(In(75f, 100f, 50f, 100f)).BaseDelta);
            Assert.AreEqual(-3, Run(In(50f, 100f, 75f, 100f)).BaseDelta);

            // 0.625 − 0.5 = 0.125 × 4 = 0.5 → 1 with Min 0 (banker's would give 0).
            Assert.AreEqual(1, Run(In(62.5f, 100f, 50f, 100f), min: 0, max: 4).BaseDelta);
        }

        // ── Tuning / data edge cases ─────────────────────────────────────

        [Test]
        public void MinGreaterThanMax_TuningCorrectsToMax_WithError()
        {
            LogAssert.Expect(LogType.Error, new Regex("Match_RankPoint_Min=12 > Match_RankPoint_Max=10"));
            var tuning = new RewardTuning(rankPointMax: 10, rankPointMin: 12);

            Assert.AreEqual(10, tuning.RankPointMin);
            Assert.AreEqual(10, tuning.RankPointMax);
            Assert.AreEqual(10, RankPointFormula.Compute(In(510f, 1000f, 500f, 1000f), tuning).BaseDelta,
                "every win is worth Max once Min = Max");
        }

        [Test]
        public void MaxBelowOne_TuningUsesDefault_WithError()
        {
            LogAssert.Expect(LogType.Error, new Regex("Match_RankPoint_Max=0 must be >= 1"));
            var tuning = new RewardTuning(rankPointMax: 0, rankPointMin: 1);

            Assert.AreEqual(RewardDataValidator.DefaultRankPointMax, tuning.RankPointMax);
            Assert.AreEqual(1, tuning.RankPointMin, "no Min > Max correction needed after the floor");
        }

        [Test]
        public void MinBelowOne_TuningUsesOne_WithWarning()
        {
            LogAssert.Expect(LogType.Warning, new Regex("Match_RankPoint_Min=0 is below 1"));
            var tuning = new RewardTuning(rankPointMax: 10, rankPointMin: 0);

            Assert.AreEqual(1, tuning.RankPointMin);
            Assert.AreEqual(10, tuning.RankPointMax);
        }

        [Test]
        public void BrokenMinAndMax_WinStillWorthAtLeastPlusOne()
        {
            LogAssert.Expect(LogType.Error, new Regex("Match_RankPoint_Max=-4"));
            LogAssert.Expect(LogType.Warning, new Regex("Match_RankPoint_Min=-9"));
            var tuning = new RewardTuning(rankPointMax: -4, rankPointMin: -9);

            // Smallest possible win (Δ just above the draw epsilon) and a loss mirror.
            Assert.GreaterOrEqual(RankPointFormula.Compute(In(502f, 1000f, 500f, 1000f), tuning).BaseDelta, 1);
            Assert.LessOrEqual(RankPointFormula.Compute(In(500f, 1000f, 502f, 1000f), tuning).BaseDelta, -1);
        }

        [Test]
        public void MinGreaterThanMax_DirectCall_IsDefensivelyClamped()
        {
            Assert.AreEqual(5, Run(In(510f, 1000f, 500f, 1000f), min: 9, max: 5).BaseDelta);
        }

        [Test]
        public void NonPositiveSeasonLength_TuningFallsBackToDefault_WithError()
        {
            LogAssert.Expect(LogType.Error, new Regex("Season_Length_Weeks=0"));
            Assert.AreEqual(RewardDataValidator.DefaultSeasonLengthWeeks, new RewardTuning(seasonLengthWeeks: 0).SeasonLengthWeeks);
        }

        [Test]
        public void TeamWithNonPositiveMaxHp_HasRatioZero()
        {
            RankPointBreakdown lose = Run(In(10f, 0f, 50f, 100f)); // r0 = 0 (broken data), r1 = 0.5
            Assert.AreEqual(MatchOutcome.Lose, lose.Outcome);
            Assert.AreEqual(-5, lose.BaseDelta);
            Assert.AreEqual(0f, lose.Team0Ratio);

            RankPointBreakdown draw = Run(In(10f, 0f, 0f, -5f));
            Assert.AreEqual(MatchOutcome.Draw, draw.Outcome);
            Assert.AreEqual(0, draw.BaseDelta);
        }

        [Test]
        public void WipeBonus_IsIndependentOfBase_NoFinalClamp()
        {
            // Team0 wiped yet the verdict is a draw-ish loss: base from ratios, wipe always −Bonus.
            RankPointBreakdown r = Run(In(0f, 1000f, 1f, 1000f, wiped0: true)); // 0.001 diff ≤ epsilon → Draw
            Assert.AreEqual(MatchOutcome.Draw, r.Outcome);
            Assert.AreEqual(-2, r.RequestedDelta);

            Assert.AreEqual(15, Run(In(1000f, 1000f, 0f, 1000f, wiped1: true), bonus: 5).RequestedDelta, "10 + 5, no clamp");
        }
    }
}
