using System.Collections.Generic;
using FantasyManager.Combat;

namespace FantasyManager.Match
{
    /// <summary>
    /// Route line shape for the screen (map-terrain §7.3): hero position → ① → ② through the SAME grid search and
    /// smoothing the sim uses (GridPathfinder + PathSmoother, arena-clamped goal, straight-first test as in
    /// PathFollower.Step). Display only — owns its own pathfinder instance, so the sim's shared pathfinder and its
    /// SearchCount are never touched. <c>map == null</c> or a map without obstacles = straight legs (open map, lobby
    /// stage, all of M4). Pure C# (no UnityEngine), scratch buffers allocated once per map.
    /// </summary>
    public sealed class RoutePathPreview
    {
        private readonly SimMap _map;
        private readonly GridPathfinder _finder;   // null = open map (straight legs)
        private readonly int[] _cells;
        private readonly SimVec2[] _candidates;
        private readonly SimVec2[] _corners;

        public RoutePathPreview(SimMap map)
        {
            _map = map;
            if (map == null || !map.HasObstacles) return;

            _finder = new GridPathfinder(map.Grid);
            int n = map.Grid.CellCount;
            _cells = new int[n];
            _candidates = new SimVec2[n + 1];
            _corners = new SimVec2[n + 1];
        }

        /// <summary>true = obstacle map (legs may bend).</summary>
        public bool HasObstacles => _finder != null;

        /// <summary>
        /// <paramref name="output"/> = [start, corners of the leg to goals[firstGoal], …, the last goal]. Cleared first.
        /// <paramref name="team"/> = the walking hero's team (§3.3 cell convention). No goals = just [start].
        /// </summary>
        public void Build(SimVec2 start, IReadOnlyList<SimVec2> goals, int firstGoal, int team, List<SimVec2> output)
        {
            output.Clear();
            output.Add(start);
            if (goals == null) return;

            SimVec2 anchor = start;
            for (int k = firstGoal < 0 ? 0 : firstGoal; k < goals.Count; k++)
            {
                SimVec2 goal = goals[k];
                if (_finder == null)
                {
                    output.Add(goal);
                    anchor = goal;
                    continue;
                }

                goal = _map.ClampToArena(goal); // §3.5 S4: tested and walked line = the clamped goal
                NavGrid grid = _map.Grid;
                if (grid.IsSegmentClear(anchor, goal, team))
                {
                    output.Add(goal);
                }
                else if (_finder.FindPath(anchor, goal, team, _cells, out int length))
                {
                    int count = PathSmoother.Smooth(grid, anchor, _cells, length, goal, team, _candidates, _corners);
                    for (int i = 0; i < count; i++) output.Add(_corners[i]);
                }
                else
                {
                    output.Add(goal); // disconnected: the sim moves straight too (§3.4)
                }
                anchor = goal;
            }
        }
    }
}
