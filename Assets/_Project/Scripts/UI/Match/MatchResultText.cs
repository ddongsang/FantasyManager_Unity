using System;
using System.Globalization;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Meta;

namespace FantasyManager.UI
{
    /// <summary>
    /// Pure text formatting for MatchResultScreen (rewards-season spec §7.1). Numbers use N0 +
    /// InvariantCulture ("1,234"), time is mm:ss. Unit-testable without a panel.
    /// </summary>
    public static class MatchResultText
    {
        public const string Dash = "—";
        public const string NoSettlementTest = "정산 없음 (테스트 실행)";
        public const string NoSettlement = "정산 없음";
        public const string RewardMissing = "보상 데이터 없음";

        private const string Minus = "−"; // U+2212, spec example "−5"

        public static string Verdict(MatchOutcome outcome) => outcome switch
        {
            MatchOutcome.Win => "승리",
            MatchOutcome.Lose => "패배",
            _ => "무승부",
        };

        /// <summary>"아군 HP 1,234 (62%) · 적 HP 567 (28%)" — percent = normalized remaining HP (verdict scale).</summary>
        public static string ScoreLine(float hp0, float max0, float hp1, float max1)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "아군 HP {0:N0} ({1}%) · 적 HP {2:N0} ({3}%)",
                hp0, Percent(hp0, max0), hp1, Percent(hp1, max1));
        }

        public static int Percent(float hp, float max) =>
            (int)Math.Round(MatchVerdict.Ratio(hp, max) * 100f, MidpointRounding.AwayFromZero);

        public static string Number(double value) => value.ToString("N0", CultureInfo.InvariantCulture);

        /// <summary>mm:ss of a sim-second count (floor; negative → 00:00).</summary>
        public static string Time(float seconds)
        {
            int whole = seconds > 0f ? (int)seconds : 0;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", whole / 60, whole % 60);
        }

        /// <summary>"N / M".</summary>
        public static string Rounds(int played, int max) =>
            string.Format(CultureInfo.InvariantCulture, "{0} / {1}", played, max);

        /// <summary>"+100" for a reward amount (always shown with a plus).</summary>
        public static string Plus(long amount) => "+" + Number(amount);

        /// <summary>Signed rank-point delta: "+7" / "−5" (U+2212) / "0".</summary>
        public static string SignedDelta(int delta)
        {
            if (delta > 0) return "+" + Number(delta);
            if (delta < 0) return Minus + Number(-(long)delta);
            return "0";
        }

        /// <summary>"1,000 → 1,007".</summary>
        public static string RankTransition(int before, int after) => Number(before) + " → " + Number(after);

        /// <summary>
        /// Wipe line, only when the bonus is non-zero: "전멸 보너스 +2 포함" / "전멸 페널티 −2 포함";
        /// null when zero (line hidden).
        /// </summary>
        public static string WipeLine(int wipeBonus)
        {
            if (wipeBonus > 0) return "전멸 보너스 " + SignedDelta(wipeBonus) + " 포함";
            if (wipeBonus < 0) return "전멸 페널티 " + SignedDelta(wipeBonus) + " 포함";
            return null;
        }

        /// <summary>Reward-panel body for a missing settlement (test run vs service missing).</summary>
        public static string NoSettlementText(bool isTestRun) => isTestRun ? NoSettlementTest : NoSettlement;
    }
}
