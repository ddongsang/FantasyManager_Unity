using System;
using System.Collections.Generic;
using System.IO;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// Input model of <see cref="MapValidator"/> (map-terrain §8.1) — plain data, so EditMode tests feed fake maps
    /// without real prefabs. The Unity-facing layer (<see cref="MapSourceCollector"/>) fills it from prefabs +
    /// the Addressables settings.
    /// </summary>
    public sealed class MapPrefabInfo
    {
        public string PrefabPath = "";
        public string MapId = "";
        public string DisplayName = "";

        /// <summary>Exported obstacle footprints (already mirror-snapped, §5.2) — the rows that go to MapTable.json.</summary>
        public List<MapObstacleData> Obstacles = new List<MapObstacleData>();

        /// <summary>Extraction problems (no collider / unsupported collider / lying capsule, …) — each is a validation Error.</summary>
        public List<string> ExtractErrors = new List<string>();

        /// <summary>Extraction notes (non-Y rotation ignored, …) — each is a validation Warn.</summary>
        public List<string> ExtractWarnings = new List<string>();
    }

    /// <summary>One Addressables entry (address → asset path).</summary>
    public sealed class AddressEntryInfo
    {
        public string Address = "";
        public string AssetPath = "";
    }

    /// <summary>Deployment zone rectangle in sim coordinates (player side; the enemy zone is its X mirror, §8.1).</summary>
    public readonly struct MapZoneRect
    {
        // Same fallbacks as Meta.PlayerZone.Default* — kept as literals so the map tools stay independent of the Meta
        // zone type (the Editor assembly does reference Meta since M6b, for DeckLeaderRules). Keep in sync.
        public const float DefaultXMin = -1000f;
        public const float DefaultXMax = -200f;
        public const float DefaultYMin = -700f;
        public const float DefaultYMax = 700f;

        public readonly float XMin;
        public readonly float XMax;
        public readonly float YMin;
        public readonly float YMax;

        public MapZoneRect(float xMin, float xMax, float yMin, float yMax)
        {
            XMin = xMin;
            XMax = xMax;
            YMin = yMin;
            YMax = yMax;
        }

        public static MapZoneRect Default => new MapZoneRect(DefaultXMin, DefaultXMax, DefaultYMin, DefaultYMax);

        /// <summary>The X mirror (enemy zone).</summary>
        public MapZoneRect Mirrored => new MapZoneRect(-XMax, -XMin, YMin, YMax);

        public bool Contains(float x, float y) =>
            x >= Math.Min(XMin, XMax) && x <= Math.Max(XMin, XMax) &&
            y >= Math.Min(YMin, YMax) && y <= Math.Max(YMin, YMax);
    }

    /// <summary>Sim tuning the map tools need: the combat tuning (arena, cell size, hero radius) + the player zone.</summary>
    public sealed class MapTuningInfo
    {
        public CombatTuning Combat = CombatTuning.Default;
        public MapZoneRect PlayerZone = MapZoneRect.Default;

        /// <summary>Set by <see cref="MapTuningReader"/> when the ConstantTable could not be read (defaults used).</summary>
        public string LoadWarning;
    }

    public sealed class MapValidationInput
    {
        public List<MapPrefabInfo> Maps = new List<MapPrefabInfo>();

        /// <summary>Addressables entries (address → path). Only meaningful when <see cref="AddressablesAvailable"/>.</summary>
        public List<AddressEntryInfo> Addresses = new List<AddressEntryInfo>();

        /// <summary>False when the project has no Addressables settings → one Error (nothing can be registered).</summary>
        public bool AddressablesAvailable = true;

        /// <summary>MapTable rows to cross-check against the prefabs (§8.1 row ↔ prefab). Null = skip that rule.</summary>
        public List<MapData> TableRows;

        /// <summary>EnemyDeckTable rows for the §8.1 last row (enemy deck placement on a blocked cell = Warn). Null = skip that rule.</summary>
        public List<EnemyDeckData> EnemyDecks;

        public MapTuningInfo Tuning = new MapTuningInfo();
    }

    /// <summary>Reads the ConstantTable keys the map tools need from the generated <c>ConstantTable.json</c>.</summary>
    public static class MapTuningReader
    {
        public static string DefaultConstantTablePath =>
            Path.Combine(Application.streamingAssetsPath, "GameData", "ConstantTable.json");

        /// <summary>Reads the file; a missing/unparsable file yields defaults + <see cref="MapTuningInfo.LoadWarning"/>.</summary>
        public static MapTuningInfo Load(string constantTablePath = null)
        {
            string path = constantTablePath ?? DefaultConstantTablePath;
            try
            {
                if (!File.Exists(path))
                    return WithWarning($"ConstantTable.json not found at {path} — map tools use built-in defaults.");

                var table = JsonUtility.FromJson<ConstantTable>(File.ReadAllText(path));
                if (table == null || table.rows == null)
                    return WithWarning($"ConstantTable.json at {path} has no rows — map tools use built-in defaults.");
                return FromConstants(table.rows);
            }
            catch (Exception e)
            {
                Log.Warn($"MapTuningReader: cannot read {path} — {e.Message}");
                return WithWarning($"ConstantTable.json unreadable ({e.Message}) — map tools use built-in defaults.");
            }
        }

        private static MapTuningInfo WithWarning(string warning) => new MapTuningInfo { LoadWarning = warning };

        /// <summary>Same per-key fallback as <c>CombatTuning.Resolve</c> / <c>PlayerZone.FromData</c> (missing key → default).</summary>
        public static MapTuningInfo FromConstants(IReadOnlyList<ConstantData> rows)
        {
            CombatTuning d = CombatTuning.Default;
            var combat = new CombatTuning(
                d.ReactionTimeoutSeconds, d.SlotWeightBase, d.SlotWeightStep, d.SlotWeightMin, d.RoleWeight,
                d.HoldLineOffset, d.FlankOffset, d.HoldHysteresis,
                arenaHalfX: Get(rows, "Combat_Arena_HalfX", d.ArenaHalfX),
                arenaHalfY: Get(rows, "Combat_Arena_HalfY", d.ArenaHalfY),
                navCellSize: Get(rows, "Combat_Nav_CellSize", d.NavCellSize),
                heroRadius: Get(rows, "Combat_Hero_Radius", d.HeroRadius),
                routeArriveRadius: Get(rows, "Combat_Route_ArriveRadius", d.RouteArriveRadius));

            var zone = new MapZoneRect(
                Get(rows, "Match_PlayerZone_XMin", MapZoneRect.DefaultXMin),
                Get(rows, "Match_PlayerZone_XMax", MapZoneRect.DefaultXMax),
                Get(rows, "Match_PlayerZone_YMin", MapZoneRect.DefaultYMin),
                Get(rows, "Match_PlayerZone_YMax", MapZoneRect.DefaultYMax));

            return new MapTuningInfo { Combat = combat, PlayerZone = zone };
        }

        private static float Get(IReadOnlyList<ConstantData> rows, string key, float fallback)
        {
            if (rows == null) return fallback;
            for (int i = 0; i < rows.Count; i++)
            {
                ConstantData c = rows[i];
                if (c != null && string.Equals(c.Key, key, StringComparison.Ordinal)) return c.FloatValue;
            }
            return fallback;
        }
    }
}
