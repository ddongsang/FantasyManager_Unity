using System;
using System.Collections.Generic;
using FantasyManager.Data;

namespace FantasyManager.UI
{
    /// <summary>
    /// Parent-pick mode of the collection screen (acquisition spec §10.9). null passed to
    /// CollectionScreen = normal browse mode.
    /// </summary>
    public sealed class CollectionPickArgs
    {
        public string Title;                                 // "부모 선택"
        public string ExcludeHeroId;                         // the other, already chosen parent — hidden from the list
        public Func<HeroInfo, string> DisabledReason;        // null result = selectable, text = greyed + reason label
        public Action<string> OnPicked;                      // called with the HeroId; the screen then pops itself
    }

    /// <summary>
    /// Pure decisions behind pick mode, static so they are unit-testable without a panel
    /// (CollectionScreen only wires them to cards and clicks).
    /// </summary>
    public static class CollectionPickRules
    {
        /// <summary>The list shown in pick mode: everything except <see cref="CollectionPickArgs.ExcludeHeroId"/>. Browse (null) = unchanged.</summary>
        public static IReadOnlyList<HeroInfo> Exclude(IReadOnlyList<HeroInfo> heroes, CollectionPickArgs pick)
        {
            if (heroes == null) return Array.Empty<HeroInfo>();
            if (pick == null || string.IsNullOrEmpty(pick.ExcludeHeroId)) return heroes;

            var result = new List<HeroInfo>(heroes.Count);
            for (int i = 0; i < heroes.Count; i++)
            {
                HeroInfo hero = heroes[i];
                if (hero == null || string.Equals(hero.HeroId, pick.ExcludeHeroId, StringComparison.Ordinal)) continue;
                result.Add(hero);
            }
            return result;
        }

        /// <summary>Why a hero cannot be picked (null = selectable). Evaluated on every card bind and again at click time.</summary>
        public static string ReasonOf(CollectionPickArgs pick, HeroInfo hero)
        {
            if (pick == null || hero == null) return null;
            return pick.DisabledReason?.Invoke(hero);
        }

        /// <summary>
        /// A card tap in pick mode: selectable → <c>OnPicked(heroId)</c> exactly once and returns true (the screen
        /// then pops); greyed / unknown hero → ignored, returns false.
        /// </summary>
        public static bool TryPick(CollectionPickArgs pick, HeroInfo hero)
        {
            if (pick == null || hero == null || string.IsNullOrEmpty(hero.HeroId)) return false;
            if (!string.IsNullOrEmpty(ReasonOf(pick, hero))) return false;

            pick.OnPicked?.Invoke(hero.HeroId);
            return true;
        }
    }
}
