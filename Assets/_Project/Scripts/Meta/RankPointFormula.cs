using System;
using FantasyManager.Data;

namespace FantasyManager.Meta
{
    /// <summary>One rank-point evaluation (rewards-season spec §5.2).</summary>
    public readonly struct RankPointBreakdown
    {
        public readonly MatchOutcome Outcome;
        public readonly float Team0Ratio;
        public readonly float Team1Ratio;
        public readonly int BaseDelta;
        public readonly int WipeBonus;

        public RankPointBreakdown(MatchOutcome outcome, float team0Ratio, float team1Ratio, int baseDelta, int wipeBonus)
        {
            Outcome = outcome;
            Team0Ratio = team0Ratio;
            Team1Ratio = team1Ratio;
            BaseDelta = baseDelta;
            WipeBonus = wipeBonus;
        }

        /// <summary>Base + Wipe — no final clamp (max ±(Max + Bonus)).</summary>
        public int RequestedDelta => BaseDelta + WipeBonus;
    }

    /// <summary>
    /// Rank-point formula (rewards-season spec §5.2, ADR 2026-10-14 "승점 base = 정규화 HP 비율 차").
    /// Pure static, server-authoritative tier (v2 re-computes it server-side).
    /// <code>
    /// outcome = MatchVerdict.Judge(...)                       // same r0/r1 rule as the verdict
    /// Base    = Draw ? 0 : sign(outcome) × round(clamp(|r0 − r1| × Max, Min, Max), AwayFromZero)
    /// Wipe    = (Team1Wiped ? +Bonus : 0) + (Team0Wiped ? −Bonus : 0)
    /// </code>
    /// The sign comes from the verdict and the magnitude is clamped to ≥ Min, so
    /// "Win ⇒ Base ≥ +Min" and "Lose ⇒ Base ≤ −Min" hold structurally.
    /// The magnitude uses the double-precision ratio so exact midpoints survive (0.45 × 10 = 4.5 → 5).
    /// </summary>
    public static class RankPointFormula
    {
        public static RankPointBreakdown Compute(MatchSettlementInput input, int min, int max, int wipeBonus)
        {
            if (min > max) min = max; // RewardTuning already corrects (with an Error); defensive for direct callers

            MatchOutcome outcome = MatchVerdict.Judge(input.Team0Hp, input.Team0MaxHp, input.Team1Hp, input.Team1MaxHp);
            float r0 = MatchVerdict.Ratio(input.Team0Hp, input.Team0MaxHp);
            float r1 = MatchVerdict.Ratio(input.Team1Hp, input.Team1MaxHp);

            int baseDelta = 0;
            if (outcome != MatchOutcome.Draw)
            {
                double d0 = MatchVerdict.Ratio((double)input.Team0Hp, input.Team0MaxHp);
                double d1 = MatchVerdict.Ratio((double)input.Team1Hp, input.Team1MaxHp);
                double scaled = Math.Abs(d0 - d1) * max;
                if (double.IsNaN(scaled)) scaled = min;
                double clamped = Math.Max(min, Math.Min(scaled, max));
                int magnitude = (int)Math.Round(clamped, MidpointRounding.AwayFromZero);
                baseDelta = outcome == MatchOutcome.Win ? magnitude : -magnitude;
            }

            int wipe = (input.Team1Wiped ? wipeBonus : 0) - (input.Team0Wiped ? wipeBonus : 0);
            return new RankPointBreakdown(outcome, r0, r1, baseDelta, wipe);
        }

        public static RankPointBreakdown Compute(MatchSettlementInput input, RewardTuning tuning) =>
            Compute(input, tuning.RankPointMin, tuning.RankPointMax, tuning.FullWipeBonus);
    }
}
