namespace FantasyManager.Combat
{
    /// <summary>
    /// Per-hero path state (map-terrain §3.5): the corner list, the current corner index and the cached goal cell.
    /// Bound to one <see cref="SimMap"/> (buffers sized to its grid, allocated once — the sim binds every hero in its
    /// ctor, so the tick never allocates). Round-scoped state is reset by <see cref="ResetRound"/>
    /// (HeroCombatant.ResetRoundAiState).
    ///
    /// <see cref="Step"/> per call:
    /// 1. step ≤ 0 → nothing (same as MoveTowards' no-capacity rule).
    /// 2. Obstacle map only (§3.5, ✅S4): the goal is first clamped into the arena (the same bounds as the sim's
    ///    ClampToArena — the map's half extents, which the sim ctor checks equal the tuning's), and everything below
    ///    tests and walks toward the CLAMPED goal (tested line = walked line). An obstacle-free map skips this step.
    /// 3. Straight first: the segment position → goal is clear on the grid → plain <see cref="SimVec2.MoveTowards"/>
    ///    (identical to the open-map movement), and the cached path is dropped.
    /// 4. Otherwise re-search when ① the goal cell differs from the cached one, ② this is the round's first path
    ///    move (no path yet), ③ <see cref="Dirty"/> (a non-path move changed the hero's cell), or ④ the last move
    ///    was straight (step 3 dropped the corner list). A* + smoothing,
    ///    with the hero's team for the mirrored tie order (§3.3/§3.4, ✅S2).
    /// 5. A* failed (disconnected) → straight MoveTowards (the push-out handles the wall, §3.4/§3.7).
    /// 6. Follow: MoveTowards the current corner with the remaining step; on reaching it the leftover distance
    ///    continues to the next corner (several corners per tick possible). The last corner is always the LIVE goal.
    /// No RNG, no allocation; <c>Math.Sqrt</c> only for the consumed distance (movement finalization, §3.6).
    /// </summary>
    public sealed class PathFollower
    {
        private readonly SimMap _map;
        private readonly SimVec2[] _corners;
        private int _count;
        private int _index;
        private int _goalCell = -1;
        private bool _hasPath;
        private bool _failed;

        /// <summary>§3.5 ③ — set when a non-path move (backpedal, retreat, push-out) changed the hero's cell.</summary>
        public bool Dirty;

        public PathFollower(SimMap map)
        {
            _map = map ?? throw new System.ArgumentNullException(nameof(map));
            _corners = new SimVec2[map.Grid.CellCount + 1];
        }

        public SimMap Map => _map;

        /// <summary>True while a searched path (not a straight move, not a failure) is being followed.</summary>
        public bool HasPath => _hasPath && !_failed;

        /// <summary>Corners of the current path (read-only diagnostics / tests; the last is the goal at search time).</summary>
        public int CornerCount => HasPath ? _count : 0;
        public SimVec2 Corner(int k) => _corners[k];
        public int CornerIndex => _index;

        /// <summary>Round start (§3.5 ②): no path, next blocked move searches.</summary>
        public void ResetRound()
        {
            _count = 0;
            _index = 0;
            _goalCell = -1;
            _hasPath = false;
            _failed = false;
            Dirty = false;
        }

        /// <summary>Re-searches run so far by this follower (tests: §11 PathFollower_RepathTriggers).</summary>
        public int SearchCount { get; private set; }

        public void Step(HeroCombatant c, SimVec2 goal, float step)
        {
            if (step <= 0f) return;

            // §3.5 ✅S4 — obstacle maps only: test and walk toward the arena-clamped goal.
            if (_map.HasObstacles) goal = _map.ClampToArena(goal);

            SimVec2 pos = c.Position;
            NavGrid grid = _map.Grid;
            int team = c.TeamId; // §3.3 ✅S2 — every cell lookup / tie below uses the hero's team convention

            if (grid.IsSegmentClear(pos, goal, team))
            {
                c.Position = SimVec2.MoveTowards(pos, goal, step);
                // §3.5 trigger ④ — a straight tick DROPS the stored corner list: the old corners no longer start where
                // the hero is, so the next blocked tick searches afresh even if the goal cell is unchanged.
                _hasPath = false;
                Dirty = false;
                return;
            }

            int goalCell = grid.CellOf(goal, team);
            if (!_hasPath || Dirty || goalCell != _goalCell)
            {
                Search(pos, goal, goalCell, team);
            }

            if (_failed)
            {
                c.Position = SimVec2.MoveTowards(pos, goal, step);
                return;
            }

            float remaining = step;
            while (_index < _count)
            {
                bool last = _index == _count - 1;
                SimVec2 target = last ? goal : _corners[_index];
                float sqr = SimVec2.SqrDistance(pos, target);
                if (sqr <= remaining * remaining)
                {
                    pos = target;
                    if (last) break; // at the goal — stay on the last corner (the goal may move inside its cell)
                    remaining -= (float)System.Math.Sqrt(sqr);
                    _index++;
                    if (!(remaining > 0f)) break;
                }
                else
                {
                    pos = SimVec2.MoveTowards(pos, target, remaining);
                    break;
                }
            }
            c.Position = pos;
        }

        private void Search(SimVec2 pos, SimVec2 goal, int goalCell, int team)
        {
            NavGrid grid = _map.Grid;
            _goalCell = goalCell;
            _hasPath = true;
            Dirty = false;
            _index = 0;
            SearchCount++;

            int[] path = _map.PathScratch;
            if (!_map.Pathfinder.FindPath(pos, goal, team, path, out int length))
            {
                _failed = true;
                _count = 0;
                return;
            }

            _failed = false;
            _count = PathSmoother.Smooth(grid, pos, path, length, goal, team, _map.CandidateScratch, _corners);
        }
    }
}
