using System;

namespace FantasyManager.Combat
{
    /// <summary>
    /// A* over a <see cref="NavGrid"/> (map-terrain §3.4). 8 directions, integer costs (straight 10, diagonal 14),
    /// integer octile heuristic, no corner cutting (a diagonal step needs both side cells free). Ties (§3.4, ✅S2):
    /// smaller f → smaller h → smaller TEAM cell number — team 0 = j·W + i, team 1 = j·W + (W − 1 − i) (X-flipped);
    /// neighbours expanded in the team's mirrored order (<see cref="NavGrid"/>: team 0 E, W, N, S, NE, NW, SE, SW /
    /// team 1 W, E, N, S, NW, NE, SW, SE); a node's parent only changes on a STRICTLY smaller g. → the same input
    /// always yields the same path, and the mirrored input on an X-symmetric map yields the mirrored path.
    /// Team-less callers pass team 0. Blocked start / goal cells are replaced by
    /// <see cref="NavGrid.NearestFree(SimVec2, int)"/> (same team) first. No path (disconnected regions) → false; the
    /// caller falls back to straight movement + push-out (§3.7).
    ///
    /// Buffers (open heap, g, parent, closed / seen stamps) are allocated once per grid and reused — zero
    /// allocation per search. NOT thread-safe (one search at a time per instance).
    /// </summary>
    public sealed class GridPathfinder
    {
        public const int CostStraight = 10;
        public const int CostDiagonal = 14;

        private struct HeapNode
        {
            public int F;
            public int H;
            public int Key;   // the team's tie number for Cell (team 0 = Cell, team 1 = X-flipped) — distinct per cell
            public int Cell;
        }

        private readonly NavGrid _grid;
        private readonly int[] _g;
        private readonly int[] _parent;
        private readonly int[] _seenStamp;    // == _generation → _g/_parent valid for this search
        private readonly int[] _closedStamp;  // == _generation → closed
        private readonly HeapNode[] _heap;    // lazy-deletion binary min-heap (stale entries skipped on pop)
        private int _heapCount;
        private int _generation;

        /// <summary>Number of <see cref="FindPath"/> calls that ran a search (tests: "A* called 0 times", §11).</summary>
        public int SearchCount { get; private set; }

        public NavGrid Grid => _grid;

        public GridPathfinder(NavGrid grid)
        {
            _grid = grid ?? throw new ArgumentNullException(nameof(grid));
            int n = grid.CellCount;
            _g = new int[n];
            _parent = new int[n];
            _seenStamp = new int[n];
            _closedStamp = new int[n];
            // Every push is a strict g improvement of one cell from one closed neighbour: ≤ 8 per cell, + the start.
            _heap = new HeapNode[n * NavGrid.NeighborCount + 1];
        }

        /// <summary>
        /// Sim entry (PathFollower): searches from the cell of <paramref name="start"/> to the cell of
        /// <paramref name="goal"/>; a blocked one is replaced by <see cref="NavGrid.NearestFree(SimVec2, int)"/> of the
        /// POINT (closest free centre to the point, §3.3). On success writes the path cells (start first, goal last;
        /// after the replacement) into <paramref name="pathOut"/> (length ≥ CellCount) and returns true with
        /// <paramref name="length"/> ≥ 1. Allocation-free.
        /// </summary>
        public bool FindPath(SimVec2 start, SimVec2 goal, int team, int[] pathOut, out int length)
        {
            SearchCount++;
            return Search(_grid.NearestFree(start, team), _grid.NearestFree(goal, team), team, pathOut, out length);
        }

        /// <summary>
        /// Cell-index entry (tools / tests): as <see cref="FindPath(SimVec2, SimVec2, int, int[], out int)"/>, with a
        /// blocked cell replaced by <see cref="NavGrid.NearestFree(int, int)"/> (reference point = its own centre).
        /// </summary>
        public bool FindPath(int startCell, int goalCell, int team, int[] pathOut, out int length)
        {
            SearchCount++;
            return Search(_grid.NearestFree(startCell, team), _grid.NearestFree(goalCell, team), team, pathOut, out length);
        }

        private bool Search(int start, int goal, int team, int[] pathOut, out int length)
        {
            length = 0;
            NavGrid grid = _grid;
            if (grid.IsBlocked(start) || grid.IsBlocked(goal)) return false; // no free cell at all

            int gen = NextGeneration();
            int width = grid.Width, height = grid.Height;
            int gi = goal % width, gj = goal / width;
            bool mirrored = team == 1;
            int[] ndi = NavGrid.NeighborDiOf(team);

            _heapCount = 0;
            _g[start] = 0;
            _parent[start] = -1;
            _seenStamp[start] = gen;
            int si = start % width, sj = start / width;
            int h0 = Heuristic(si, sj, gi, gj);
            Push(h0, h0, TieKey(si, sj, width, mirrored), start);

            bool found = false;
            while (_heapCount > 0)
            {
                HeapNode node = Pop();
                int cur = node.Cell;
                if (_closedStamp[cur] == gen) continue;           // stale duplicate
                if (node.F - node.H != _g[cur]) continue;          // stale (a better g was pushed later)
                _closedStamp[cur] = gen;
                if (cur == goal)
                {
                    found = true;
                    break;
                }

                int ci = cur % width, cj = cur / width;
                int gCur = _g[cur];
                for (int d = 0; d < NavGrid.NeighborCount; d++)
                {
                    int di = ndi[d], dj = NavGrid.NeighborDj[d];
                    int ni = ci + di, nj = cj + dj;
                    if (ni < 0 || nj < 0 || ni >= width || nj >= height) continue;
                    int n = nj * width + ni;
                    if (grid.IsBlocked(n) || _closedStamp[n] == gen) continue;

                    bool diagonal = di != 0 && dj != 0;
                    if (diagonal && (grid.IsBlocked(ci + di, cj) || grid.IsBlocked(ci, cj + dj))) continue; // no corner cutting

                    int gNew = gCur + (diagonal ? CostDiagonal : CostStraight);
                    if (_seenStamp[n] == gen && gNew >= _g[n]) continue; // strict improvement only

                    _seenStamp[n] = gen;
                    _g[n] = gNew;
                    _parent[n] = cur;
                    int h = Heuristic(ni, nj, gi, gj);
                    Push(gNew + h, h, TieKey(ni, nj, width, mirrored), n);
                }
            }

            if (!found) return false;

            // Reconstruct goal → start, then reverse in place.
            int count = 0;
            for (int c = goal; c != -1; c = _parent[c]) pathOut[count++] = c;
            Array.Reverse(pathOut, 0, count);
            length = count;
            return true;
        }

        /// <summary>§3.4 (✅S2) — the team's cell number for the third tie level: team 0 = j·W + i, team 1 = j·W + (W − 1 − i).</summary>
        public static int TieKey(int i, int j, int width, bool mirrored) => j * width + (mirrored ? width - 1 - i : i);

        /// <summary>Octile distance in cost units: 14·min(dx, dy) + 10·(max − min). Consistent for the 10/14 costs.</summary>
        public static int Heuristic(int i, int j, int gi, int gj)
        {
            int dx = Math.Abs(i - gi), dy = Math.Abs(j - gj);
            int mn = dx < dy ? dx : dy;
            int mx = dx < dy ? dy : dx;
            return CostDiagonal * mn + CostStraight * (mx - mn);
        }

        private int NextGeneration()
        {
            if (_generation == int.MaxValue)
            {
                Array.Clear(_seenStamp, 0, _seenStamp.Length);
                Array.Clear(_closedStamp, 0, _closedStamp.Length);
                _generation = 0;
            }
            return ++_generation;
        }

        // ── Binary min-heap keyed by (F, H, Key) — Key is a bijection of Cell within one search, so this is a total
        //    order over distinct cells and the pop sequence is independent of the heap's internal layout.

        private static bool Less(in HeapNode a, in HeapNode b)
        {
            if (a.F != b.F) return a.F < b.F;
            if (a.H != b.H) return a.H < b.H;
            return a.Key < b.Key;
        }

        private void Push(int f, int h, int key, int cell)
        {
            int k = _heapCount++;
            _heap[k] = new HeapNode { F = f, H = h, Key = key, Cell = cell };
            while (k > 0)
            {
                int parent = (k - 1) >> 1;
                if (!Less(in _heap[k], in _heap[parent])) break;
                HeapNode tmp = _heap[k];
                _heap[k] = _heap[parent];
                _heap[parent] = tmp;
                k = parent;
            }
        }

        private HeapNode Pop()
        {
            HeapNode top = _heap[0];
            _heapCount--;
            if (_heapCount > 0)
            {
                _heap[0] = _heap[_heapCount];
                int k = 0;
                while (true)
                {
                    int l = 2 * k + 1;
                    if (l >= _heapCount) break;
                    int r = l + 1;
                    int m = (r < _heapCount && Less(in _heap[r], in _heap[l])) ? r : l;
                    if (!Less(in _heap[m], in _heap[k])) break;
                    HeapNode tmp = _heap[k];
                    _heap[k] = _heap[m];
                    _heap[m] = tmp;
                    k = m;
                }
            }
            return top;
        }
    }
}
