using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Outcome of <see cref="MapLoader.Load"/> (map-terrain §6.2). Success with <see cref="Row"/> == null = no map
    /// in the table (open map, §6.1). On failure <see cref="Map"/> / <see cref="Prefab"/> are null and
    /// <see cref="Error"/> names the cause; <see cref="Row"/> is the picked row (for the log), if any.
    /// </summary>
    public sealed class MapLoadResult
    {
        public bool Failed { get; }
        public string Error { get; }
        public MapData Row { get; }
        public SimMap Map { get; }
        public GameObject Prefab { get; }

        private MapLoadResult(bool failed, string error, MapData row, SimMap map, GameObject prefab)
        {
            Failed = failed;
            Error = error;
            Row = row;
            Map = map;
            Prefab = prefab;
        }

        public static MapLoadResult OpenMap() => new(false, null, null, null, null);
        public static MapLoadResult Success(MapData row, SimMap map, GameObject prefab) => new(false, null, row, map, prefab);
        public static MapLoadResult Failure(MapData row, string error) => new(true, error, row, null, null);
    }

    /// <summary>
    /// The locator-free part of the match map load (map-terrain §6.1/§6.2, M5a): choose the row → build the sim map
    /// strictly (<see cref="MapFactory.TryCreate"/> — an invalid obstacle fails BEFORE any prefab load, ✅S5/✅N7) →
    /// <see cref="IAssetService.Load{T}"/> the prefab → verify its root <see cref="MapAuthoring.MapId"/>. Reports
    /// exactly once through the callback (synchronously when the prefab is cached). The scene work (Instantiate,
    /// default ground off, lighting, EnterFormation) and the failure popup stay with MatchLauncher / MatchEntry.
    /// No open-map fallback on failure (✅QD). No logging of the failure here — the caller logs it once.
    /// </summary>
    public static class MapLoader
    {
        /// <summary>
        /// §6.1 pick. Empty <paramref name="debugMapId"/> → <see cref="MatchAssembler.PickMap(IGameDataProvider, int)"/>
        /// (seeded). A debug id found in the table → that row; an unknown debug id → Warn + the seeded pick.
        /// 0 maps → null (open map).
        /// </summary>
        public static MapData Choose(IGameDataProvider data, int matchSeed, string debugMapId)
        {
            if (data == null) return null;
            if (!string.IsNullOrEmpty(debugMapId))
            {
                IReadOnlyList<MapData> rows = data.GetRows<MapData>();
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] != null && string.Equals(rows[i].MapId, debugMapId, StringComparison.Ordinal)) return rows[i];
                }
                Log.Warn($"[Match] MapLoader: debug map id '{debugMapId}' is not in MapTable — using the seeded pick.");
            }
            return MatchAssembler.PickMap(data, matchSeed);
        }

        /// <summary>
        /// §6.2 load order (up to the prefab check). <paramref name="onDone"/> runs exactly once:
        /// failure when the provider reports an unreadable MapTable.json (<see cref="IMapTableStatus"/>, Row null) /
        /// open map (no rows) / success (row + SimMap + prefab asset) / failure (invalid obstacle, no asset service,
        /// empty address, load failure, prefab root without MapAuthoring, MapId mismatch).
        /// </summary>
        public static void Load(IGameDataProvider data, IAssetService assets, int matchSeed, string debugMapId,
            Action<MapLoadResult> onDone)
        {
            if (onDone == null) return;

            // §6.4 M5a 리뷰(b)1: MapTable.json exists but is unreadable → a load failure, NOT the open map.
            if (data is IMapTableStatus { MapTableUnreadable: true })
            {
                onDone(MapLoadResult.Failure(null, "MapTable.json exists but is unreadable"));
                return;
            }

            MapData row = Choose(data, matchSeed, debugMapId);
            if (row == null)
            {
                onDone(MapLoadResult.OpenMap());
                return;
            }

            // Sim map first: a data error needs no prefab download (§6.2 order summary).
            CombatTuning tuning = CombatTuning.Resolve(data);
            if (!MapFactory.TryCreate(row, tuning, out SimMap map, out IReadOnlyList<string> errors))
            {
                onDone(MapLoadResult.Failure(row, "invalid obstacle(s): " + string.Join("; ", errors)));
                return;
            }
            if (assets == null)
            {
                onDone(MapLoadResult.Failure(row, "no IAssetService"));
                return;
            }
            if (string.IsNullOrEmpty(row.PrefabAddress))
            {
                onDone(MapLoadResult.Failure(row, "empty PrefabAddress"));
                return;
            }

            assets.Load<GameObject>(row.PrefabAddress, prefab => onDone(Verify(row, map, prefab)));
        }

        /// <summary>The prefab check of §6.2 (internal = test seam): loaded, root MapAuthoring, same MapId as the row.</summary>
        internal static MapLoadResult Verify(MapData row, SimMap map, GameObject prefab)
        {
            if (prefab == null) return MapLoadResult.Failure(row, "prefab load failed");
            if (!prefab.TryGetComponent(out MapAuthoring authoring))
                return MapLoadResult.Failure(row, "prefab root has no MapAuthoring");
            if (!string.Equals(authoring.MapId, row.MapId, StringComparison.Ordinal))
                return MapLoadResult.Failure(row, $"prefab MapAuthoring.MapId '{authoring.MapId}' differs from the row");
            return MapLoadResult.Success(row, map, prefab);
        }
    }
}
