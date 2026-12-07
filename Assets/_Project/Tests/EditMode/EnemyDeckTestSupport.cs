using System.Collections.Generic;
using FantasyManager.Data;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Enemy deck snapshot builders (map-terrain §2.4/§10, M6) — replace the retired flat EnemyPresetData rows in tests.
    /// Each slot = one gen-1 default hero of that character (HeroInfo.InitializeFirstGen with the CharacterTable
    /// initial ids — exactly what the old CSV enemy used) + one lineup row.
    /// <c>enemyX</c> is the BATTLE-side X (positive, right — what the old preset stored); the snapshot stores the
    /// player-side −enemyX (§2.4) and assembly flips it back. Hero ids are <c>E{deckId}_{slotIndex}</c>; a charId of 0
    /// skips that slot but keeps the index (so migrated tests keep their old combatant ids).
    /// </summary>
    internal static class EnemyDeckTestSupport
    {
        public static HeroInfo Hero(IGameDataProvider data, string heroId, int charId)
        {
            CharacterData ch = charId != 0 && data != null ? data.GetById<CharacterData>(charId) : null;
            var hero = new HeroInfo();
            hero.InitializeFirstGen(heroId, "enemy", charId, ch?.InitialPersonalityId ?? 0, ch?.InitialBasicSkillId ?? 0,
                ch?.InitialLeaderTraitId ?? 0);
            return hero;
        }

        /// <summary>leaderSlot = the slot index of the leader (-1 = empty LeaderHeroId → first hero).</summary>
        public static EnemyDeckData Deck(IGameDataProvider data, int id, string move, string op, int leaderSlot,
            params (int charId, float enemyX, float y, string pos, string tgt, string rea)[] slots)
        {
            var deck = new EnemyDeckData
            {
                Id = id,
                Name = $"test deck {id}",
                Heroes = new List<HeroInfo>(),
                Deck = new DeckPresetData
                {
                    InUse = true,
                    MoveTactic = move,
                    OpTactic = op,
                    LeaderHeroId = leaderSlot >= 0 ? $"E{id}_{leaderSlot}" : string.Empty,
                    Heroes = new List<LineupEntryData>(),
                },
            };
            for (int k = 0; k < slots.Length; k++)
            {
                if (slots[k].charId == 0) continue;
                string heroId = $"E{id}_{k}";
                deck.Heroes.Add(Hero(data, heroId, slots[k].charId));
                deck.Deck.Heroes.Add(new LineupEntryData
                {
                    HeroId = heroId,
                    PosX = -slots[k].enemyX,
                    PosY = slots[k].y,
                    RolePosition = slots[k].pos,
                    RoleTarget = slots[k].tgt,
                    RoleReaction = slots[k].rea,
                });
            }
            return deck;
        }

        /// <summary>Single-hero deck (the most common test shape).</summary>
        public static EnemyDeckData Single(IGameDataProvider data, int id, int charId, float enemyX = 800f, float y = 0f,
            string move = "ForcedMarch", string op = "FocusFire") =>
            Deck(data, id, move, op, 0, (charId, enemyX, y, "HoldLine", "Nearest", "Independent"));
    }
}
