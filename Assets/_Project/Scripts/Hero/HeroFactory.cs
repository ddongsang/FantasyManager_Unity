using System;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Hero
{
    /// <summary>
    /// Gen-1 hero creation (hero-data-model spec §5). Used by this step's
    /// test/cheat wiring and reused by 9단계 gacha/recruit (Meta) — placed in
    /// Hero (below both Meta and App) so both can call it.
    /// </summary>
    public static class HeroFactory
    {
        public static HeroInfo CreateFirstGen(IGameDataProvider provider, string ownerId, int characterId)
        {
            var character = provider.GetById<CharacterData>(characterId);
            if (character == null)
            {
                Log.Warn($"HeroFactory.CreateFirstGen: unknown characterId={characterId}.");
                return null;
            }

            var hero = new HeroInfo();
            hero.InitializeFirstGen(
                Guid.NewGuid().ToString("N"),
                ownerId,
                characterId,
                character.InitialPersonalityId,
                character.InitialBasicSkillId,
                character.InitialLeaderTraitId);
            return hero;
        }
    }
}
