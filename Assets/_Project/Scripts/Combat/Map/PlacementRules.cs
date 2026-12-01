namespace FantasyManager.Combat
{
    /// <summary>
    /// Result of <see cref="PlacementRules.RelocateIfBlocked"/> (map-terrain §6.4 ✅N8).
    /// </summary>
    public enum PlacementRelocation
    {
        /// <summary>No map / no obstacles / the point's cell is free — the point is returned unchanged.</summary>
        Unchanged,
        /// <summary>The point's cell was blocked — moved to the centre of the nearest free cell inside the zone.</summary>
        Relocated,
        /// <summary>Blocked, but the zone has no free cell — the original point is returned (caller warns).</summary>
        NoFreeCell,
    }

    /// <summary>
    /// Hero placement vs blocked cells (map-terrain §6.4 ✅N8 rules 1–2) — ONE pure rule for the enemy placement
    /// (MatchAssembler, team 1, mirrored zone) and the player placement (FormationScreen, team 0, PlayerZone).
    /// <list type="number">
    /// <item>Blocked = the team's cell of the point (<see cref="NavGrid.CellOf(SimVec2, int)"/>) is blocked. A point
    ///   in a free cell is kept as is (not pulled to the cell centre).</item>
    /// <item>Blocked → the centre of <see cref="NavGrid.NearestFreeInRect"/> with the zone as the rectangle; no free
    ///   cell in the zone → the original point (<see cref="PlacementRelocation.NoFreeCell"/>).</item>
    /// </list>
    /// No RNG, no allocation, no UnityEngine — the enemy result is a sim input (deterministic for the same map + deck).
    /// </summary>
    public static class PlacementRules
    {
        /// <summary>
        /// §6.4 rule 1 — true when <paramref name="map"/> has obstacles and the team's cell of <paramref name="p"/> is
        /// blocked. Null map / no obstacles → false.
        /// </summary>
        public static bool IsBlocked(SimMap map, SimVec2 p, int team)
        {
            if (map == null || !map.HasObstacles) return false;
            NavGrid grid = map.Grid;
            return grid.IsBlocked(grid.CellOf(p, team));
        }

        /// <summary>
        /// §6.4 rules 1–2. Rectangle = the team's placement zone in sim coordinates (bounds in either order, edges
        /// inclusive). Null map / no obstacles / free cell → <paramref name="p"/> unchanged.
        /// </summary>
        public static SimVec2 RelocateIfBlocked(SimMap map, SimVec2 p, int team, float xMin, float xMax, float yMin,
            float yMax, out PlacementRelocation outcome)
        {
            outcome = PlacementRelocation.Unchanged;
            if (!IsBlocked(map, p, team)) return p;

            NavGrid grid = map.Grid;
            int cell = grid.NearestFreeInRect(p, team, xMin, xMax, yMin, yMax);
            if (grid.IsBlocked(cell))
            {
                // NearestFreeInRect found no candidate and returned the (blocked) cell of p.
                outcome = PlacementRelocation.NoFreeCell;
                return p;
            }
            outcome = PlacementRelocation.Relocated;
            return grid.CellCenter(cell);
        }
    }
}
