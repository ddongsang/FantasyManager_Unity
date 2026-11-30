using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Waypoint clean-up (map-terrain §4.3) — ONE pure rule shared by the three callers: MatchAssembler (match-start
    /// assembly), MatchController.ApplyPlayerTactics (30 s window) and FormationScreen (when a point is dropped).
    /// <list type="number">
    /// <item>NaN / infinite points are dropped (Warn), then only the first 2 remaining are kept (Warn when more).</item>
    /// <item>Each point is clamped into the arena (the sim's ClampToArena bounds).</item>
    /// <item>Obstacle map only: a point inside any inflated shape (blocked OR free cell, J1) moves to a free cell centre
    ///   with the hero's team (§3.3 mirrored order) — see SnapOutOfInflated.</item>
    /// </list>
    /// <c>map == null</c> or a map without obstacles (open map, lobby stage) = steps 1–2 only.
    /// Input = the saved DTO list (<see cref="WaypointData"/>, null = empty — old saves); output = a fixed two-slot
    /// <see cref="RoutePoints"/> (HeroCombatant.PendingWaypoints) or, for draft/UI write-back, a DTO list via
    /// <see cref="WriteTo"/>. No RNG, no UnityEngine.
    /// </summary>
    public static class WaypointRules
    {
        /// <summary>
        /// §4.3 steps 1–3. Arena bounds: the map's half extents when a map is given (the sim ctor requires them equal to
        /// the tuning's), else the tuning's arena resolved like the sim (a non-positive value → the CombatTuning
        /// default). <paramref name="context"/> only labels the warnings (e.g. the hero id).
        /// </summary>
        public static RoutePoints Normalize(IReadOnlyList<WaypointData> points, SimMap map, int team,
            in CombatTuning tuning, string context = null)
        {
            var result = new RoutePoints();
            if (points == null || points.Count == 0) return result;

            float halfX = map != null ? map.HalfX : MapFactory.ResolveArenaHalfX(tuning);
            float halfY = map != null ? map.HalfY : MapFactory.ResolveArenaHalfY(tuning);
            bool snap = map != null && map.HasObstacles;

            int valid = 0;
            for (int k = 0; k < points.Count; k++)
            {
                WaypointData wp = points[k];
                if (wp == null || !IsFinite(wp.X) || !IsFinite(wp.Y))
                {
                    Log.Warn($"[Combat] WaypointRules: {Label(context)} waypoint #{k} is null/NaN/infinite — dropped.");
                    continue;
                }

                valid++;
                if (valid > RoutePoints.Capacity) continue; // counted for the warning below, not kept

                SimVec2 p = ClampToArena(new SimVec2(wp.X, wp.Y), halfX, halfY);
                if (snap) p = SnapOutOfInflated(map, p, team);
                result.TryAdd(p);
            }

            if (valid > RoutePoints.Capacity)
            {
                Log.Warn($"[Combat] WaypointRules: {Label(context)} has {valid} waypoints — only the first " +
                         $"{RoutePoints.Capacity} are used.");
            }
            return result;
        }

        /// <summary>Replaces <paramref name="dest"/>'s contents with <paramref name="points"/> (draft / UI write-back).</summary>
        public static void WriteTo(in RoutePoints points, List<WaypointData> dest)
        {
            dest.Clear();
            for (int k = 0; k < points.Count; k++)
            {
                SimVec2 p = points[k];
                dest.Add(new WaypointData(p.X, p.Y));
            }
        }

        // §4.3 step 3 (J1): a point inside any inflated shape — even in a FREE cell (a cell is blocked only when its
        // centre is inside, so a free cell's rim can sit ~35 units inside) — moves to a free cell centre: its own cell's
        // when free, else NearestFree's (team-mirrored order). A free cell centre is outside every inflated shape by
        // definition, so the hero can always arrive (§4.2) instead of being pushed back out every tick. Points outside
        // every inflated shape stay where they are. "Inside" = ObstaclePush.PushOut would move a copy of the point.
        private static SimVec2 SnapOutOfInflated(SimMap map, SimVec2 p, int team)
        {
            SimVec2 probe = p;
            if (!ObstaclePush.PushOut(map, ref probe, team)) return p;

            NavGrid grid = map.Grid;
            int cell = grid.CellOf(p, team);
            return grid.IsBlocked(cell) ? grid.CellCenter(grid.NearestFree(p, team)) : grid.CellCenter(cell);
        }

        // Same arithmetic as CombatSimulation.ClampToArena / SimMap.ClampToArena (Min(Max(v, −half), half)).
        private static SimVec2 ClampToArena(SimVec2 p, float halfX, float halfY)
        {
            float x = System.Math.Min(System.Math.Max(p.X, -halfX), halfX);
            float y = System.Math.Min(System.Math.Max(p.Y, -halfY), halfY);
            return x != p.X || y != p.Y ? new SimVec2(x, y) : p;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static string Label(string context) => string.IsNullOrEmpty(context) ? "hero" : $"hero '{context}'";
    }
}
