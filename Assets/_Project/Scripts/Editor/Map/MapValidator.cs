using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// Map check (map-terrain §8.1) — a pure function over <see cref="MapValidationInput"/> (no Unity objects), run at
    /// export time, before a Player build and from EditMode tests. Shape rules use the same
    /// <see cref="MapFactory.TryCreate"/> / <see cref="MapShape.TryCreateCircle"/> checks the runtime loader uses
    /// (§3.1 ✅S5), so "passes at export, rejected at run time" cannot happen.
    /// Rules: MapId empty / duplicate; prefab not Addressable / address ≠ <c>Maps/{MapId}</c>; table row ↔ prefab
    /// (missing prefab / MapId mismatch); no / unsupported collider (from extraction); invalid shape; shape entirely
    /// outside the arena; every shape has an X-mirror partner; both deployment zones keep ≥ 70% free cells; the free
    /// cells of the two zones are connected. All Errors.
    /// </summary>
    public static class MapValidator
    {
        /// <summary>§8.1 (✅QA) — minimum free-cell ratio per deployment zone. TODO: provisional (re-tune with the M3 measurement).</summary>
        public const float MinZoneFreeRatio = 0.70f;

        public static List<DataIssue> Validate(MapValidationInput input)
        {
            var issues = new List<DataIssue>();
            if (input == null) return issues;

            if (!input.AddressablesAvailable)
                Error(issues, "Addressables settings not found — map prefabs cannot be registered (Window > Asset Management > Addressables).");

            CheckIds(input, issues);

            for (int m = 0; m < input.Maps.Count; m++)
            {
                MapPrefabInfo map = input.Maps[m];
                if (map == null) continue;
                string label = Label(map);

                if (input.AddressablesAvailable) CheckAddressable(input, map, label, issues);

                for (int k = 0; k < map.ExtractErrors.Count; k++) Error(issues, $"{label}: {map.ExtractErrors[k]}");
                for (int k = 0; k < map.ExtractWarnings.Count; k++) Warn(issues, $"{label}: {map.ExtractWarnings[k]}");

                CheckGeometry(input, map, label, issues);
            }

            if (input.TableRows != null && input.AddressablesAvailable) CheckTableRows(input, issues);

            return issues;
        }

        private static string Label(MapPrefabInfo map) =>
            string.IsNullOrEmpty(map.MapId) ? $"Map '(no MapId)' [{map.PrefabPath}]" : $"Map '{map.MapId}' [{map.PrefabPath}]";

        private static void Error(List<DataIssue> o, string message) => o.Add(new DataIssue(true, message));
        private static void Warn(List<DataIssue> o, string message) => o.Add(new DataIssue(false, message));

        // ── MapId ──────────────────────────────────────────────────────────
        private static void CheckIds(MapValidationInput input, List<DataIssue> o)
        {
            var seen = new Dictionary<string, MapPrefabInfo>(StringComparer.Ordinal);
            for (int m = 0; m < input.Maps.Count; m++)
            {
                MapPrefabInfo map = input.Maps[m];
                if (map == null) continue;

                if (string.IsNullOrEmpty(map.MapId))
                {
                    Error(o, $"{Label(map)}: MapId is empty (set MapAuthoring.MapId).");
                    continue;
                }
                if (seen.TryGetValue(map.MapId, out MapPrefabInfo first))
                    Error(o, $"{Label(map)}: duplicate MapId (also used by {first.PrefabPath}).");
                else
                    seen[map.MapId] = map;
            }
        }

        // ── Addressables (✅QD ①) ──────────────────────────────────────────
        private static void CheckAddressable(MapValidationInput input, MapPrefabInfo map, string label, List<DataIssue> o)
        {
            AddressEntryInfo entry = null;
            for (int k = 0; k < input.Addresses.Count; k++)
            {
                AddressEntryInfo e = input.Addresses[k];
                if (e != null && string.Equals(e.AssetPath, map.PrefabPath, StringComparison.Ordinal))
                {
                    entry = e;
                    break;
                }
            }

            if (entry == null)
            {
                Error(o, $"{label}: prefab is not registered as an Addressable (address must be 'Maps/{map.MapId}').");
                return;
            }

            string expected = $"Maps/{map.MapId}";
            if (!string.Equals(entry.Address, expected, StringComparison.Ordinal))
                Error(o, $"{label}: Addressable address is '{entry.Address}', must be '{expected}'.");
        }

        // ── MapTable row ↔ prefab (§8.1) ───────────────────────────────────
        private static void CheckTableRows(MapValidationInput input, List<DataIssue> o)
        {
            for (int r = 0; r < input.TableRows.Count; r++)
            {
                MapData row = input.TableRows[r];
                if (row == null) continue;
                string rowLabel = $"MapTable row '{row.MapId}'";

                AddressEntryInfo entry = null;
                if (!string.IsNullOrEmpty(row.PrefabAddress))
                {
                    for (int k = 0; k < input.Addresses.Count; k++)
                    {
                        AddressEntryInfo e = input.Addresses[k];
                        if (e != null && string.Equals(e.Address, row.PrefabAddress, StringComparison.Ordinal))
                        {
                            entry = e;
                            break;
                        }
                    }
                }
                if (entry == null)
                {
                    Error(o, $"{rowLabel}: PrefabAddress '{row.PrefabAddress}' does not point at a registered Addressable (prefab missing).");
                    continue;
                }

                MapPrefabInfo prefab = null;
                for (int m = 0; m < input.Maps.Count; m++)
                {
                    if (input.Maps[m] != null && string.Equals(input.Maps[m].PrefabPath, entry.AssetPath, StringComparison.Ordinal))
                    {
                        prefab = input.Maps[m];
                        break;
                    }
                }
                if (prefab == null)
                {
                    Error(o, $"{rowLabel}: address '{row.PrefabAddress}' points at '{entry.AssetPath}', which is not a map prefab (no MapAuthoring on its root, or the file is missing).");
                    continue;
                }
                if (!string.Equals(prefab.MapId, row.MapId, StringComparison.Ordinal))
                    Error(o, $"{rowLabel}: prefab '{entry.AssetPath}' has MapAuthoring.MapId '{prefab.MapId}' (≠ row MapId).");
            }
        }

        // ── Geometry: shapes, arena, symmetry, zones ───────────────────────
        private static void CheckGeometry(MapValidationInput input, MapPrefabInfo map, string label, List<DataIssue> o)
        {
            var data = new MapData { MapId = map.MapId, DisplayName = map.DisplayName, Obstacles = map.Obstacles };
            CombatTuning tuning = input.Tuning != null ? input.Tuning.Combat : CombatTuning.Default;

            if (!MapFactory.TryCreate(data, tuning, out SimMap sim, out IReadOnlyList<string> shapeErrors))
            {
                for (int k = 0; k < shapeErrors.Count; k++) Error(o, $"{label}: {shapeErrors[k]}");
                return; // the later rules need valid shapes
            }
            if (sim == null) return;

            float halfX = sim.HalfX, halfY = sim.HalfY;
            IReadOnlyList<MapShape> shapes = sim.Shapes;

            for (int k = 0; k < shapes.Count; k++)
            {
                MapShape s = shapes[k];
                if (s.MaxX < -halfX || s.MinX > halfX || s.MaxY < -halfY || s.MinY > halfY)
                    Error(o, $"{label}: obstacle #{k} lies completely outside the arena (±{halfX} × ±{halfY}).");
            }

            int[] partner = MapShape.FindMirrorPartners(shapes, MapShape.MirrorTolerance);
            for (int k = 0; k < shapes.Count; k++)
            {
                if (partner[k] == k && !MapShape.IsMirrorPair(shapes[k], shapes[k], MapShape.MirrorTolerance))
                    Error(o, $"{label}: obstacle #{k} has no left-right mirror partner (map must be X-symmetric, tolerance {MapShape.MirrorTolerance} sim unit).");
            }

            CheckZones(input, sim, label, o);
            CheckEnemyPlacements(input, sim, label, o);
        }

        // §8.1 last row (M6) — an enemy deck hero whose placement, X-mirrored (clamp into the player zone → flip, the
        // same two steps as MatchAssembler.EnemyStartPosition, WITHOUT the relocation), lies on a blocked team-1 cell.
        // Warn only: the match moves the hero to the nearest free cell.
        private static void CheckEnemyPlacements(MapValidationInput input, SimMap sim, string label, List<DataIssue> o)
        {
            if (input.EnemyDecks == null) return;

            MapZoneRect zone = input.Tuning != null ? input.Tuning.PlayerZone : MapZoneRect.Default;
            float xLo = Math.Min(zone.XMin, zone.XMax), xHi = Math.Max(zone.XMin, zone.XMax);
            float yLo = Math.Min(zone.YMin, zone.YMax), yHi = Math.Max(zone.YMin, zone.YMax);
            NavGrid grid = sim.Grid;

            for (int d = 0; d < input.EnemyDecks.Count; d++)
            {
                EnemyDeckData deck = input.EnemyDecks[d];
                List<LineupEntryData> lineup = deck?.Deck?.Heroes;
                if (lineup == null) continue;

                for (int k = 0; k < lineup.Count; k++)
                {
                    LineupEntryData e = lineup[k];
                    if (e == null || float.IsNaN(e.PosX) || float.IsNaN(e.PosY)) continue; // NaN is an enemy-deck Error (§8.2)

                    var p = new SimVec2(-Math.Clamp(e.PosX, xLo, xHi), Math.Clamp(e.PosY, yLo, yHi));
                    if (grid.IsBlocked(grid.CellOf(p, 1)))
                    {
                        Warn(o, $"{label}: enemy deck {deck.Id} hero '{e.HeroId}' starts on a blocked cell at ({p.X}, {p.Y}) " +
                                "(X-mirrored placement) — the match moves it to the nearest free cell.");
                    }
                }
            }
        }

        private static void CheckZones(MapValidationInput input, SimMap sim, string label, List<DataIssue> o)
        {
            MapZoneRect player = input.Tuning != null ? input.Tuning.PlayerZone : MapZoneRect.Default;
            MapZoneRect enemy = player.Mirrored;
            NavGrid grid = sim.Grid;

            ZoneStats p = Measure(grid, player);
            ZoneStats e = Measure(grid, enemy);

            bool ratioOk = true;
            ratioOk &= CheckRatio(o, label, "player", p);
            ratioOk &= CheckRatio(o, label, "enemy", e);
            if (!ratioOk) return; // an empty / mostly-blocked zone also fails connectivity — one message is enough

            if (!ZonesConnected(grid, player, enemy))
                Error(o, $"{label}: the free cells of the two deployment zones are not connected as one area (the armies cannot reach each other, or a zone has a sealed free pocket).");
        }

        private readonly struct ZoneStats
        {
            public readonly int Total;
            public readonly int Free;

            public ZoneStats(int total, int free)
            {
                Total = total;
                Free = free;
            }
        }

        private static ZoneStats Measure(NavGrid grid, MapZoneRect zone)
        {
            int total = 0, free = 0;
            for (int j = 0; j < grid.Height; j++)
            {
                for (int i = 0; i < grid.Width; i++)
                {
                    SimVec2 c = grid.CellCenter(i, j);
                    if (!zone.Contains(c.X, c.Y)) continue;
                    total++;
                    if (!grid.IsBlocked(i, j)) free++;
                }
            }
            return new ZoneStats(total, free);
        }

        private static bool CheckRatio(List<DataIssue> o, string label, string zoneName, ZoneStats z)
        {
            if (z.Total == 0)
            {
                Error(o, $"{label}: the {zoneName} deployment zone contains no grid cell (check Match_PlayerZone_* against the arena).");
                return false;
            }
            double ratio = (double)z.Free / z.Total;
            if (ratio < MinZoneFreeRatio)
            {
                Error(o, $"{label}: the {zoneName} deployment zone has only {z.Free}/{z.Total} free cells ({ratio * 100.0:0.#}% < {MinZoneFreeRatio * 100f:0}%).");
                return false;
            }
            return true;
        }

        // §8.1 R1: EVERY free cell of both deployment zones must lie in one connected component (a sealed free pocket
        // inside a zone is rejected — a hero placed there could never leave). BFS from the first free player-zone cell,
        // then every free zone cell must have been reached. Same movement rule as the A* (§3.4): 8 directions,
        // a diagonal needs both side cells open.
        private static bool ZonesConnected(NavGrid grid, MapZoneRect player, MapZoneRect enemy)
        {
            bool[] reached = FloodFromFirstFree(grid, player);
            if (reached == null) return false;

            int w = grid.Width;
            for (int j = 0; j < grid.Height; j++)
            {
                for (int i = 0; i < w; i++)
                {
                    if (grid.IsBlocked(i, j)) continue;
                    SimVec2 c = grid.CellCenter(i, j);
                    if (!player.Contains(c.X, c.Y) && !enemy.Contains(c.X, c.Y)) continue;
                    if (!reached[j * w + i]) return false;
                }
            }
            return true;
        }

        // Visited flags of the BFS from the first (row-major) free cell inside zone; null when the zone has none.
        private static bool[] FloodFromFirstFree(NavGrid grid, MapZoneRect zone)
        {
            int w = grid.Width, h = grid.Height;
            var visited = new bool[w * h];
            var queue = new int[w * h];
            int head = 0, tail = 0;

            for (int j = 0; j < h && tail == 0; j++)
            {
                for (int i = 0; i < w; i++)
                {
                    SimVec2 c = grid.CellCenter(i, j);
                    if (grid.IsBlocked(i, j) || !zone.Contains(c.X, c.Y)) continue;
                    int cell = j * w + i;
                    visited[cell] = true;
                    queue[tail++] = cell;
                    break;
                }
            }
            if (tail == 0) return null;

            while (head < tail)
            {
                int cur = queue[head++];
                int ci = cur % w, cj = cur / w;

                for (int d = 0; d < NavGrid.NeighborCount; d++)
                {
                    int di = Di[d], dj = Dj[d];
                    int ni = ci + di, nj = cj + dj;
                    if (ni < 0 || nj < 0 || ni >= w || nj >= h) continue;
                    if (grid.IsBlocked(ni, nj)) continue;
                    if (di != 0 && dj != 0 && (grid.IsBlocked(ci + di, cj) || grid.IsBlocked(ci, cj + dj))) continue;
                    int n = nj * w + ni;
                    if (visited[n]) continue;
                    visited[n] = true;
                    queue[tail++] = n;
                }
            }
            return visited;
        }

        private static readonly int[] Di = { 1, -1, 0, 0, 1, -1, 1, -1 };
        private static readonly int[] Dj = { 0, 0, 1, -1, 1, 1, -1, -1 };
    }
}
