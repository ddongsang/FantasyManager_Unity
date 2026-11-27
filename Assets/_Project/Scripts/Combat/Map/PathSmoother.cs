namespace FantasyManager.Combat
{
    /// <summary>
    /// §3.5 path smoothing ("string pulling"): from the A* cell path to a short corner list. Candidates = the path
    /// cell centres in order, then the REAL goal point (the goal cell's own centre is dropped when the path ends in
    /// it — the last corner is always the actual goal, never a cell centre). From the current anchor (first the
    /// hero's own position) the FARTHEST candidate visible by the same grid segment test
    /// (<see cref="NavGrid.IsSegmentClear"/>) becomes the next corner and the next anchor; when none is visible the
    /// next candidate is taken anyway (progress guaranteed). Pure, allocation-free (caller-owned buffers).
    /// </summary>
    public static class PathSmoother
    {
        /// <summary>
        /// Writes the corners into <paramref name="cornersOut"/> (length ≥ pathLength + 1) and returns their count
        /// (≥ 1; the last one = <paramref name="goal"/>). <paramref name="candidates"/> is scratch of the same length.
        /// <paramref name="team"/> = the searching hero's team: the goal's own cell and every segment test use the
        /// team's cell convention (§3.3 ✅S2 supplement), matching the A* search that produced <paramref name="path"/>.
        /// </summary>
        public static int Smooth(NavGrid grid, SimVec2 start, int[] path, int pathLength, SimVec2 goal, int team,
            SimVec2[] candidates, SimVec2[] cornersOut)
        {
            int goalCell = grid.CellOf(goal, team);
            int cellCount = pathLength;
            if (cellCount > 0 && path[cellCount - 1] == goalCell) cellCount--; // goal's own cell → the real goal

            int n = 0;
            for (int k = 0; k < cellCount; k++) candidates[n++] = grid.CellCenter(path[k]);
            candidates[n++] = goal;

            int corners = 0;
            SimVec2 anchor = start;
            int next = 0;
            while (next < n)
            {
                int pick = next; // fallback when nothing is visible
                for (int k = n - 1; k >= next; k--)
                {
                    if (grid.IsSegmentClear(anchor, candidates[k], team))
                    {
                        pick = k;
                        break;
                    }
                }
                cornersOut[corners++] = candidates[pick];
                anchor = candidates[pick];
                next = pick + 1;
            }
            return corners;
        }
    }
}
