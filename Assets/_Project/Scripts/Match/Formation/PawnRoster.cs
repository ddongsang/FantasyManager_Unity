using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Meta;

namespace FantasyManager.Match
{
    /// <summary>
    /// Pawn ownership by team for FormationStage (meta-ui spec §8.6, S5): ally
    /// lineup pawns (team 0) vs Setup enemy-preview pawns (team 1). Lets a preset
    /// tab reload despawn/respawn ALLY pawns only while the enemy preview stays.
    /// Pure (ids only — the stage owns the GameObjects); tested.
    /// </summary>
    public sealed class PawnRoster
    {
        public const int AllyTeam = 0;
        public const int EnemyTeam = 1;

        private readonly Dictionary<string, int> _teamById = new();

        public int Count => _teamById.Count;

        public void Set(string heroId, int team)
        {
            if (!string.IsNullOrEmpty(heroId)) _teamById[heroId] = team;
        }

        public bool Remove(string heroId) => heroId != null && _teamById.Remove(heroId);

        public bool Contains(string heroId) => heroId != null && _teamById.ContainsKey(heroId);

        public bool TryGetTeam(string heroId, out int team)
        {
            team = -1;
            return heroId != null && _teamById.TryGetValue(heroId, out team);
        }

        /// <summary>Appends the ids of <paramref name="team"/> to <paramref name="into"/> (cleared first).</summary>
        public void IdsOfTeam(int team, List<string> into)
        {
            into.Clear();
            foreach (KeyValuePair<string, int> pair in _teamById)
            {
                if (pair.Value == team) into.Add(pair.Key);
            }
        }

        public void Clear() => _teamById.Clear();
    }

    /// <summary>One enemy-preview pawn derived from an EnemyDeckData lineup row (map-terrain §10.2).</summary>
    public readonly struct EnemyPreviewSlot
    {
        public readonly string Id;          // = the assembled combatant id = the snapshot HeroId E{deckId}_{k} (preview = actual)
        public readonly int CharacterId;
        public readonly float PosX;
        public readonly float PosY;

        public EnemyPreviewSlot(string id, int characterId, float posX, float posY)
        {
            Id = id;
            CharacterId = characterId;
            PosX = posX;
            PosY = posY;
        }

        /// <summary>
        /// The deck's assembled lineup rows in order — the SAME selection (MatchAssembler.SelectEnemyLineup: missing /
        /// duplicate heroes skipped, max 5), ids (the snapshot HeroId) and positions
        /// (<see cref="MatchAssembler.EnemyStartPosition"/>: clamp → X flip → blocked cell, ✅M6-D4) as the battle
        /// assembly (map-terrain §10.2, M5a-Q1: preview = actual). Character = HeroInfo.Genetic.CharacterId. Null map →
        /// no relocation. Null deck → empty.
        /// </summary>
        public static void Collect(EnemyDeckData deck, List<EnemyPreviewSlot> into, SimMap map, PlayerZone playerZone)
        {
            into.Clear();
            if (deck == null) return;

            var picks = new List<MatchAssembler.LineupPick>(LineupDefaults.MaxLineupSize);
            MatchAssembler.SelectEnemyLineup(deck, warn: false, picks); // the assembly warns once
            for (int i = 0; i < picks.Count; i++)
            {
                MatchAssembler.LineupPick pick = picks[i];
                SimVec2 pos = MatchAssembler.EnemyStartPosition(pick.Entry, playerZone, map, out _);
                into.Add(new EnemyPreviewSlot(pick.Hero.HeroId, pick.Hero.Genetic?.CharacterId ?? 0, pos.X, pos.Y));
            }
        }
    }
}
