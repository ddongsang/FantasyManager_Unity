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

    /// <summary>One enemy-preview pawn derived from an EnemyPresetData slot.</summary>
    public readonly struct EnemyPreviewSlot
    {
        public readonly string Id;          // = the assembled combatant id E{presetId}_{slot} (preview = actual)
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
        /// Non-empty slots of a preset in slot order, using the SAME id scheme and
        /// positions as MatchAssembler's enemy team (spec §8.7: preview = actual).
        /// </summary>
        public static void Collect(EnemyPresetData preset, List<EnemyPreviewSlot> into)
        {
            into.Clear();
            if (preset == null) return;
            Add(into, preset.Id, 0, preset.Slot0_CharId, preset.Slot0_PosX, preset.Slot0_PosY);
            Add(into, preset.Id, 1, preset.Slot1_CharId, preset.Slot1_PosX, preset.Slot1_PosY);
            Add(into, preset.Id, 2, preset.Slot2_CharId, preset.Slot2_PosX, preset.Slot2_PosY);
            Add(into, preset.Id, 3, preset.Slot3_CharId, preset.Slot3_PosX, preset.Slot3_PosY);
            Add(into, preset.Id, 4, preset.Slot4_CharId, preset.Slot4_PosX, preset.Slot4_PosY);
        }

        /// <summary>
        /// <see cref="Collect(EnemyPresetData, List{EnemyPreviewSlot})"/> + the battle assembly's blocked-cell
        /// relocation (map-terrain §6.4 ✅N8, M5a-Q1: preview = actual) — the SAME
        /// <see cref="MatchAssembler.RelocateEnemyPoint"/>. Null map → identical to the plain overload.
        /// </summary>
        public static void Collect(EnemyPresetData preset, List<EnemyPreviewSlot> into, SimMap map, PlayerZone playerZone)
        {
            Collect(preset, into);
            if (map == null || !map.HasObstacles) return;
            for (int i = 0; i < into.Count; i++)
            {
                EnemyPreviewSlot s = into[i];
                SimVec2 placed = MatchAssembler.RelocateEnemyPoint(map, new SimVec2(s.PosX, s.PosY), playerZone, out _);
                into[i] = new EnemyPreviewSlot(s.Id, s.CharacterId, placed.X, placed.Y);
            }
        }

        private static void Add(List<EnemyPreviewSlot> into, int presetId, int slot, int charId, float x, float y)
        {
            if (charId == 0) return; // empty slot (MatchAssembler.AddEnemySlot skips it too)
            into.Add(new EnemyPreviewSlot($"E{presetId}_{slot}", charId, x, y));
        }
    }
}
