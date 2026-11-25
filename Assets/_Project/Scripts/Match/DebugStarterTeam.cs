using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Match
{
    /// <summary>
    /// Debug-only starter-team grant (match-flow spec §3.2/§11) — stands in
    /// for the hero-acquisition path (gacha/recruit/breeding = 9단계) so a
    /// fresh save (0 heroes) can still enter a match. Idempotent: a no-op
    /// once the collection is non-empty. Data-layer only — does NOT reference
    /// the Hero asmdef (builds HeroInfo directly via InitializeFirstGen, the
    /// same pattern HeroFactory uses).
    /// </summary>
    public static class DebugStarterTeam
    {
        private const int DefaultGrantCount = 5; // first-playable Q1: every CharacterTable row (one per class) — no 3v5 first match

        // GameServices-bound convenience for MatchLauncher.
        public static void EnsureTeam() =>
            Grant(GameServices.Data, GameServices.Heroes, GameServices.Save, DefaultGrantCount);

        // Locator-free core (spec §13 test note) — every dependency is a
        // parameter so EditMode tests can inject fakes without touching the
        // GameServices statics.
        public static void Grant(IGameDataProvider data, IHeroCollection heroes, SaveService save, int count)
        {
            if (heroes == null || heroes.Count > 0) return; // idempotent — already populated

            IReadOnlyList<CharacterData> characters = data.GetRows<CharacterData>(); // file order
            int grantCount = Math.Min(count, characters.Count);
            string ownerId = save?.Data?.UserId ?? string.Empty;

            for (int i = 0; i < grantCount; i++)
            {
                CharacterData ch = characters[i];
                var hero = new HeroInfo();
                hero.InitializeFirstGen(Guid.NewGuid().ToString("N"), ownerId,
                    ch.Id, ch.InitialPersonalityId, ch.InitialBasicSkillId, ch.InitialLeaderTraitId);
                heroes.Add(hero);
            }

            save?.Save();
        }
    }
}
