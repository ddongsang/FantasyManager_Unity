using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Combat
{
    /// <summary>
    /// <see cref="MapData"/> (MapTable.json row) → <see cref="SimMap"/> (map-terrain §3.1), once per match.
    /// Tuning resolution uses the ArenaHalfX defensive pattern (§2.2 / combat-baseline §4): a non-positive arena half
    /// extent or cell size, or a negative hero radius (NaN included), falls back to the CombatTuning default.
    ///
    /// Invalid obstacles (§3.1 ✅S5) — whatever <see cref="MapShape.TryCreateCircle"/> /
    /// <see cref="MapShape.TryCreatePolygon"/> reject (non-convex, point count outside 3~8, NaN/infinite coordinate,
    /// radius ≤ 0), plus a null obstacle or an unknown Shape name:
    /// - <see cref="Create"/> (M1, lenient): drops each such shape with a <c>Log.Warn</c> and builds the map from the rest.
    /// - <see cref="TryCreate"/> (strict): returns false with every error and no map — M5 treats this as a map-load
    ///   failure (§6.2 popup → lobby). The M2 MapValidator uses the same MapShape checks.
    /// </summary>
    public static class MapFactory
    {
        /// <summary>
        /// M1 lenient build. Null <paramref name="data"/> → null (open map — no map picked, §6.1). Null/empty obstacle
        /// list → a map with no obstacles (also open for the sim). An invalid obstacle is skipped + Warn.
        /// </summary>
        public static SimMap Create(MapData data, CombatTuning tuning)
        {
            // TODO(M5): MatchAssembler/MatchLauncher must call TryCreate instead and treat false as a map-load failure
            // (§3.1 / §6.2, ✅S5) — skipping a shape leaves a rock on screen that the sim (and the v2 server re-sim)
            // lacks. This lenient path then remains only for tools / tests (or is removed).
            if (data == null) return null;

            List<string> errors = null;
            List<MapShape> shapes = BuildShapes(data, ref errors);
            if (errors != null)
            {
                for (int k = 0; k < errors.Count; k++)
                    Log.Warn($"[Combat] MapFactory: map '{data.MapId}' {errors[k]} — skipped.");
            }
            return Build(data, in tuning, shapes);
        }

        /// <summary>
        /// Strict build (§3.1 ✅S5, the M5 load path). True + <paramref name="map"/> when every obstacle is valid
        /// (null <paramref name="data"/> → true with a null map = open map, §6.1). False when any obstacle is invalid:
        /// <paramref name="map"/> = null and <paramref name="errors"/> lists each one ("obstacle #k: reason"). No log —
        /// the caller reports the failure. <paramref name="errors"/> is empty (never null) on success.
        /// </summary>
        public static bool TryCreate(MapData data, CombatTuning tuning, out SimMap map, out IReadOnlyList<string> errors)
        {
            map = null;
            errors = System.Array.Empty<string>();
            if (data == null) return true;

            List<string> found = null;
            List<MapShape> shapes = BuildShapes(data, ref found);
            if (found != null)
            {
                errors = found;
                return false;
            }
            map = Build(data, in tuning, shapes);
            return true;
        }

        public static float ResolveArenaHalfX(in CombatTuning t) => t.ArenaHalfX > 0f ? t.ArenaHalfX : CombatTuning.DefaultArenaHalfX;
        public static float ResolveArenaHalfY(in CombatTuning t) => t.ArenaHalfY > 0f ? t.ArenaHalfY : CombatTuning.DefaultArenaHalfY;
        public static float ResolveCellSize(in CombatTuning t) => t.NavCellSize > 0f ? t.NavCellSize : CombatTuning.DefaultNavCellSize;
        public static float ResolveHeroRadius(in CombatTuning t) => t.HeroRadius >= 0f ? t.HeroRadius : CombatTuning.DefaultHeroRadius;

        private static SimMap Build(MapData data, in CombatTuning tuning, List<MapShape> shapes) =>
            new SimMap(data.MapId, ResolveArenaHalfX(tuning), ResolveArenaHalfY(tuning),
                ResolveCellSize(tuning), ResolveHeroRadius(tuning), shapes);

        // Valid shapes in list order; each invalid one appends "obstacle #k: reason" to errors (created on first error).
        private static List<MapShape> BuildShapes(MapData data, ref List<string> errors)
        {
            var shapes = new List<MapShape>();
            List<MapObstacleData> obstacles = data.Obstacles;
            if (obstacles == null) return shapes;

            for (int k = 0; k < obstacles.Count; k++)
            {
                if (TryCreateShape(obstacles[k], out MapShape shape, out string error))
                {
                    shapes.Add(shape);
                }
                else
                {
                    if (errors == null) errors = new List<string>();
                    errors.Add($"obstacle #{k}: {error}");
                }
            }
            return shapes;
        }

        private static bool TryCreateShape(MapObstacleData o, out MapShape shape, out string error)
        {
            shape = null;
            if (o == null)
            {
                error = "null obstacle";
                return false;
            }

            if (o.Shape == MapObstacleData.ShapeCircle)
                return MapShape.TryCreateCircle(o.CX, o.CY, o.Radius, out shape, out error);

            if (o.Shape == MapObstacleData.ShapePolygon)
            {
                float[] xy = o.Points != null ? o.Points.ToArray() : null;
                return MapShape.TryCreatePolygon(xy, out shape, out error);
            }

            error = $"unknown Shape '{o.Shape}' (Polygon/Circle)";
            return false;
        }
    }
}
