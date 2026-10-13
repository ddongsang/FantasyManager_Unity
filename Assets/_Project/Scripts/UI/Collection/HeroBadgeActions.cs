using System;
using FantasyManager.Data;

namespace FantasyManager.UI
{
    /// <summary>
    /// Decision helpers for clearing the NEW hero badge (acquisition spec §10.12, A3.2). Static so the
    /// "clear and save only when something changed" rule is unit-testable without a panel. Both helpers
    /// save in a finally block: ClearBadge mutates first and then fires Changed, so a throwing Changed
    /// subscriber must not skip the save of the already-cleared badge.
    /// </summary>
    public static class HeroBadgeActions
    {
        /// <summary>
        /// Opening a hero's detail clears NEW on that hero only. Saves once, only when the hero actually
        /// had the badge. Returns whether a clear happened.
        /// </summary>
        public static bool ClearNewOnView(IHeroCollection heroes, string heroId, Action save)
        {
            if (heroes == null || string.IsNullOrEmpty(heroId)) return false;

            HeroInfo hero = heroes.Get(heroId);
            if (hero == null || !hero.HasBadge(HeroBadge.New)) return false;

            try { heroes.ClearBadge(heroId, HeroBadge.New); }
            finally { save?.Invoke(); }
            return true;
        }

        /// <summary>"NEW 모두 확인": clears NEW on every hero and saves once, only when any hero had it.</summary>
        public static bool ClearAllNew(IHeroCollection heroes, Action save)
        {
            if (heroes == null || heroes.CountWithBadge(HeroBadge.New) == 0) return false;

            try { heroes.ClearBadge(HeroBadge.New); }
            finally { save?.Invoke(); }
            return true;
        }
    }
}
