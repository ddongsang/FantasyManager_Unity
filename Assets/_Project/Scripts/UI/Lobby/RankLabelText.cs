using System;
using System.Globalization;

namespace FantasyManager.UI
{
    /// <summary>
    /// Lobby rank chip text (rewards-season spec §8). Pure: "RP 1,007 · 시즌 1 · 27일 남음",
    /// under one day a countdown "RP 1,007 · 시즌 1 · 05:12:09 남음",
    /// expired "RP 1,007 · 시즌 1 종료 · 정산 대기". Days = ceil(Remaining.TotalDays).
    /// </summary>
    public static class RankLabelText
    {
        private static readonly TimeSpan OneDay = TimeSpan.FromDays(1);

        public static string Format(int rankPoint, int seasonId, TimeSpan remaining, bool isExpired)
        {
            string rp = rankPoint.ToString("N0", CultureInfo.InvariantCulture);
            string head = string.Format(CultureInfo.InvariantCulture, "RP {0} · 시즌 {1}", rp, seasonId);

            if (isExpired || remaining <= TimeSpan.Zero) return head + " 종료 · 정산 대기";
            if (remaining < OneDay)
            {
                // Ceil to the next whole second so the countdown never shows 00:00:00 while time is left.
                long secs = (long)Math.Ceiling(remaining.TotalSeconds);
                return string.Format(CultureInfo.InvariantCulture, "{0} · {1:00}:{2:00}:{3:00} 남음",
                    head, secs / 3600, secs / 60 % 60, secs % 60);
            }

            int days = (int)Math.Ceiling(remaining.TotalDays);
            return string.Format(CultureInfo.InvariantCulture, "{0} · {1}일 남음", head, days);
        }

        /// <summary>
        /// Time until the text would next change, or null when it never changes again (expired).
        /// ≥ 1 day: the moment ceil(days) drops (one wake-up per day). &lt; 1 day: the next whole second.
        /// </summary>
        public static TimeSpan? NextChangeIn(TimeSpan remaining, bool isExpired)
        {
            if (isExpired || remaining <= TimeSpan.Zero) return null;
            if (remaining < OneDay)
            {
                double frac = remaining.TotalSeconds - Math.Floor(remaining.TotalSeconds);
                return TimeSpan.FromSeconds(frac > 0d ? frac : 1d);
            }

            int days = (int)Math.Ceiling(remaining.TotalDays);
            return remaining - TimeSpan.FromDays(days - 1); // ∈ (0, 1 day]
        }
    }
}
