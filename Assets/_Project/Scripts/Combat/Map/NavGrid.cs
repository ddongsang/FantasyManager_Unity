using System;
using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Navigation grid over the arena (map-terrain §3.3). Range = −HalfX..+HalfX × −HalfY..+HalfY, size
    /// <c>ceil(2·Half / CellSize)</c> per axis, cell (i, j) centre = (−HalfX + (i + 0.5)·Cell, −HalfY + (j + 0.5)·Cell),
    /// cell index = j·Width + i. A cell is BLOCKED when its centre is inside any inflated obstacle (computed once at
    /// construction — immutable afterwards).
    ///
    /// Team-mirrored tie order (§3.3, ✅S2): every fixed-order tie (NearestFree BFS, A* expansion) uses the hero's
    /// team's neighbour order — team 0 (left side) E, W, N, S, NE, NW, SE, SW; team 1 (right side) the X-flipped
    /// W, E, N, S, NW, NE, SW, SE (E = +i = +X, N = +j = +Y). On an X-symmetric map the two teams then make mirrored
    /// choices. Team-less callers (map validator, tools) pass team 0. Any team other than 1 is treated as team 0.
    ///
    /// Scratch buffers (NearestFree BFS) are allocated once here and reused — no allocation per call. NOT thread-safe:
    /// one sim (or one tool) at a time per grid, like every other sim object.
    /// </summary>
    public sealed class NavGrid
    {
        // Team 0 neighbour order (§3.3): E, W, N, S, NE, NW, SE, SW.
        private static readonly int[] NeighborDi0 = { 1, -1, 0, 0, 1, -1, 1, -1 };
        // Team 1 = the X mirror of team 0 (di negated): W, E, N, S, NW, NE, SW, SE.
        private static readonly int[] NeighborDi1 = { -1, 1, 0, 0, -1, 1, -1, 1 };
        // dj is the same for both teams (the mirror is about X only).
        internal static readonly int[] NeighborDj = { 0, 0, 1, -1, 1, 1, -1, -1 };
        public const int NeighborCount = 8;

        /// <summary>The neighbour di order of <paramref name="team"/> (team 1 = X-mirrored; anything else = team 0).</summary>
        internal static int[] NeighborDiOf(int team) => team == 1 ? NeighborDi1 : NeighborDi0;

        private readonly bool[] _blocked;

        // NearestFree BFS scratch — generation-stamped visited marks (no clearing per call).
        private readonly int[] _bfsQueue;
        private readonly int[] _bfsMark;
        private int _bfsGeneration;

        public float HalfX { get; }
        public float HalfY { get; }
        public float CellSize { get; }
        public int Width { get; }
        public int Height { get; }
        public int CellCount => _blocked.Length;

        /// <summary>
        /// Builds the grid and marks every cell whose centre is inside an inflated shape. Arguments are expected
        /// already validated (MapFactory applies the tuning defaults): half extents &gt; 0, cell size &gt; 0, radius ≥ 0.
        /// </summary>
        public NavGrid(float halfX, float halfY, float cellSize, IReadOnlyList<MapShape> shapes, float heroRadius)
        {
            if (!(halfX > 0f) || !(halfY > 0f)) throw new ArgumentOutOfRangeException(nameof(halfX), "arena half extents must be > 0");
            if (!(cellSize > 0f)) throw new ArgumentOutOfRangeException(nameof(cellSize), cellSize, "cell size must be > 0");

            HalfX = halfX;
            HalfY = halfY;
            CellSize = cellSize;
            Width = AxisCellCount(halfX, cellSize);
            Height = AxisCellCount(halfY, cellSize);

            int count = Width * Height;
            _blocked = new bool[count];
            _bfsQueue = new int[count];
            _bfsMark = new int[count];

            if (shapes == null) return;
            for (int j = 0; j < Height; j++)
            {
                for (int i = 0; i < Width; i++)
                {
                    SimVec2 c = CellCenter(i, j);
                    for (int s = 0; s < shapes.Count; s++)
                    {
                        if (shapes[s].ContainsInflated(c.X, c.Y, heroRadius))
                        {
                            _blocked[j * Width + i] = true;
                            break;
                        }
                    }
                }
            }
        }

        /// <summary>§3.3 — cells along one axis: <c>ceil(2·half / cellSize)</c>, at least 1 (the grid's own arithmetic).</summary>
        public static int AxisCellCount(float half, float cellSize) =>
            Math.Max(1, (int)Math.Ceiling((double)(float)(2f * half / cellSize)));

        /// <summary>
        /// §2.2 / §8.1 (re-review MED-3) — true when the axis is EXACTLY covered by whole cells in the runtime float
        /// arithmetic: <c>AxisCellCount(half, cell) × cell == 2·half</c>, no tolerance. Only then is the grid X-mirror
        /// symmetric (cell centres mirror exactly). The DataValidator uses this very function.
        /// </summary>
        public static bool IsWholeCellMultiple(float half, float cellSize) =>
            (float)(AxisCellCount(half, cellSize) * cellSize) == (float)(2f * half);

        public int Index(int i, int j) => j * Width + i;
        public int CellI(int cell) => cell % Width;
        public int CellJ(int cell) => cell / Width;

        public bool IsBlocked(int cell) => _blocked[cell];
        public bool IsBlocked(int i, int j) => _blocked[j * Width + i];

        public int BlockedCount
        {
            get
            {
                int n = 0;
                for (int k = 0; k < _blocked.Length; k++) if (_blocked[k]) n++;
                return n;
            }
        }

        public SimVec2 CellCenter(int i, int j) =>
            new SimVec2((float)(-HalfX + (float)((i + 0.5f) * CellSize)), (float)(-HalfY + (float)((j + 0.5f) * CellSize)));

        public SimVec2 CellCenter(int cell) => CellCenter(cell % Width, cell / Width);

        /// <summary>
        /// §3.3 — team 0's cell of <paramref name="p"/> (= <see cref="CellOf(SimVec2, int)"/> with team 0): floor
        /// division, then clamped into the grid (a point on a cell boundary belongs to the right/upper cell; a point
        /// outside the arena maps to the nearest edge cell). Team-less callers (tools, validator) use this.
        /// </summary>
        public int CellOf(SimVec2 p)
        {
            CellCoords(p.X, p.Y, out int i, out int j);
            return j * Width + i;
        }

        /// <summary>
        /// §3.3 (✅S2 supplement) — the cell of <paramref name="p"/> for <paramref name="team"/>. Team 0 = the plain
        /// floor (boundary → right/upper cell). Team 1 = the X-MIRRORED floor: computed as team 0's cell of (−x, y),
        /// then i → W − 1 − i, so a point exactly on a vertical cell boundary goes to the LEFT cell (Y unchanged: upper
        /// cell for both teams). Mirror-exact: team 1 at (−x, y) gets the mirror of team 0's cell at (x, y), including
        /// boundary points such as the x = 0 centre line (requires 2·HalfX = W·CellSize — DataValidator, §2.2).
        /// Any team other than 1 is team 0.
        /// </summary>
        public int CellOf(SimVec2 p, int team)
        {
            if (team != 1) return CellOf(p);
            CellCoords(-p.X, p.Y, out int i, out int j);
            return j * Width + (Width - 1 - i);
        }

        public void CellCoords(float x, float y, out int i, out int j)
        {
            i = ClampAxis(Math.Floor((double)(float)((float)(x + HalfX) / CellSize)), Width);
            j = ClampAxis(Math.Floor((double)(float)((float)(y + HalfY) / CellSize)), Height);
        }

        private static int ClampAxis(double floored, int size)
        {
            if (!(floored >= 0.0)) return 0;           // also NaN → 0
            if (floored >= size - 1) return size - 1;
            return (int)floored;
        }

        /// <summary>
        /// §3.3 (✅S2) — the team's cell of <paramref name="p"/> (<see cref="CellOf(SimVec2, int)"/>) when free; else a BFS from it (8-neighbour, passing through
        /// blocked cells) collects the free cells at the SHALLOWEST depth that has any, and picks the one whose centre
        /// is closest to <paramref name="p"/> (squared distance); an exact distance tie → the one visited first in
        /// <paramref name="team"/>'s mirrored neighbour order. No free cell at all → the cell of p (the map validator
        /// forbids such maps, §8). Allocation-free.
        /// </summary>
        public int NearestFree(SimVec2 p, int team)
        {
            int cell = CellOf(p, team);
            if (!_blocked[cell]) return cell;
            return NearestFreeFrom(cell, p, team);
        }

        /// <summary>
        /// Cell overload of <see cref="NearestFree(SimVec2, int)"/>: the reference point is the cell's own centre
        /// (cell-index callers such as <see cref="GridPathfinder.FindPath(int, int, int, int[], out int)"/>).
        /// </summary>
        public int NearestFree(int cell, int team)
        {
            if (!_blocked[cell]) return cell;
            return NearestFreeFrom(cell, CellCenter(cell), team);
        }

        private int NearestFreeFrom(int cell, SimVec2 p, int team)
        {
            int[] ndi = NeighborDiOf(team);
            int gen = NextBfsGeneration();
            int head = 0, tail = 0;
            _bfsQueue[tail++] = cell;
            _bfsMark[cell] = gen;

            // Level by level: [head, levelEnd) is the current depth; free cells discovered while expanding it are the
            // next depth's candidates. Free cells are never enqueued — the search stops at the first depth that has one.
            while (head < tail)
            {
                int levelEnd = tail;
                int best = -1;
                float bestSqr = 0f;
                while (head < levelEnd)
                {
                    int cur = _bfsQueue[head++];
                    int ci = cur % Width, cj = cur / Width;
                    for (int d = 0; d < NeighborCount; d++)
                    {
                        int ni = ci + ndi[d], nj = cj + NeighborDj[d];
                        if (ni < 0 || nj < 0 || ni >= Width || nj >= Height) continue;
                        int n = nj * Width + ni;
                        if (_bfsMark[n] == gen) continue;
                        _bfsMark[n] = gen;
                        if (_blocked[n])
                        {
                            _bfsQueue[tail++] = n;
                            continue;
                        }
                        // Strictly smaller only → on an exact tie the first visited (team order) wins.
                        float sqr = SimVec2.SqrDistance(CellCenter(n), p);
                        if (best < 0 || sqr < bestSqr)
                        {
                            best = n;
                            bestSqr = sqr;
                        }
                    }
                }
                if (best >= 0) return best;
            }
            return cell;
        }

        /// <summary>
        /// §6.4 ✅N8 rule 2 — <see cref="NearestFree(SimVec2, int)"/> restricted to a rectangle (the team's placement
        /// zone). The team's cell of <paramref name="p"/> when free (unchanged, like NearestFree); else the same BFS
        /// (8-neighbour, <paramref name="team"/>'s mirrored order, shallowest depth first, closest centre to
        /// <paramref name="p"/> by squared distance, exact tie → first visited) where a CANDIDATE is a free cell whose
        /// centre lies inside [xMin, xMax] × [yMin, yMax] (edges inclusive; the bounds may be given in either order).
        /// Non-candidate cells — blocked ones and free ones outside the rectangle — are walked through, so the search
        /// can reach the zone around a rock that straddles its edge. With the whole arena as the rectangle the result
        /// equals NearestFree. No candidate at all → the cell of p (still blocked; the map validator forbids zones
        /// without free cells, §8.1). Allocation-free (the NearestFree scratch buffers).
        /// </summary>
        public int NearestFreeInRect(SimVec2 p, int team, float xMin, float xMax, float yMin, float yMax)
        {
            int cell = CellOf(p, team);
            if (!_blocked[cell]) return cell;

            float loX = Math.Min(xMin, xMax), hiX = Math.Max(xMin, xMax);
            float loY = Math.Min(yMin, yMax), hiY = Math.Max(yMin, yMax);

            int[] ndi = NeighborDiOf(team);
            int gen = NextBfsGeneration();
            int head = 0, tail = 0;
            _bfsQueue[tail++] = cell;
            _bfsMark[cell] = gen;

            // Same level-by-level walk as NearestFreeFrom; only the candidate test differs. Candidates are never
            // enqueued (the search stops at the first depth that has one); every other newly seen cell is.
            while (head < tail)
            {
                int levelEnd = tail;
                int best = -1;
                float bestSqr = 0f;
                while (head < levelEnd)
                {
                    int cur = _bfsQueue[head++];
                    int ci = cur % Width, cj = cur / Width;
                    for (int d = 0; d < NeighborCount; d++)
                    {
                        int ni = ci + ndi[d], nj = cj + NeighborDj[d];
                        if (ni < 0 || nj < 0 || ni >= Width || nj >= Height) continue;
                        int n = nj * Width + ni;
                        if (_bfsMark[n] == gen) continue;
                        _bfsMark[n] = gen;

                        SimVec2 c = CellCenter(ni, nj);
                        bool candidate = !_blocked[n] && c.X >= loX && c.X <= hiX && c.Y >= loY && c.Y <= hiY;
                        if (!candidate)
                        {
                            _bfsQueue[tail++] = n;
                            continue;
                        }
                        // Strictly smaller only → on an exact tie the first visited (team order) wins.
                        float sqr = SimVec2.SqrDistance(c, p);
                        if (best < 0 || sqr < bestSqr)
                        {
                            best = n;
                            bestSqr = sqr;
                        }
                    }
                }
                if (best >= 0) return best;
            }
            return cell;
        }

        /// <summary>
        /// §3.8 FlankMove / HoldLine (and §4.3 waypoints, M4): the point itself when its cell is free, else the centre
        /// of <see cref="NearestFree(SimVec2, int)"/> (team-mirrored tie order, §3.3). Team-less callers pass 0.
        /// </summary>
        public SimVec2 SnapToFree(SimVec2 p, int team)
        {
            int cell = CellOf(p, team);
            if (!_blocked[cell]) return p;
            return CellCenter(NearestFreeFrom(cell, p, team));
        }

        private int NextBfsGeneration()
        {
            if (_bfsGeneration == int.MaxValue)
            {
                Array.Clear(_bfsMark, 0, _bfsMark.Length);
                _bfsGeneration = 0;
            }
            return ++_bfsGeneration;
        }

        /// <summary>
        /// §3.5 grid segment test (cell supercover): true when no BLOCKED cell is touched by the segment a → b, except
        /// the two cells that contain the endpoints themselves. Endpoints outside the arena are clamped into it for the
        /// walk. When the segment passes exactly through a grid vertex both side cells are tested.
        /// <paramref name="team"/> (team-less callers pass 0): team 1 runs the identical walk in X-mirrored space
        /// (x → −x, cell i ↔ W − 1 − i), so its endpoint cells follow <see cref="CellOf(SimVec2, int)"/> and the mirrored
        /// segment gives bit-for-bit the mirrored answer (§3.3 ✅S2 supplement).
        /// Only + − × ÷ and comparisons (§3.6); allocation-free.
        /// </summary>
        public bool IsSegmentClear(SimVec2 a, SimVec2 b, int team)
        {
            // §3.5 (✅S1): the START cell and the END cell are deliberately NOT tested — a hero pushed onto an inflated
            // boundary (§3.7) usually stands in a blocked cell (its centre is inside the inflated shape), and so does a
            // target hugging a wall; counting them would block even a move AWAY from the rock and force a useless A*.
            // Guarantee (relies on CellSize ≤ HeroRadius × 4/3, §2.2, DataValidator Error) = a segment with at most
            // ONE endpoint hugging a thin wall: the wall (inflated thickness 2R ≥ 1.5 cells) still has a blocked cell
            // centre one cell beyond that excluded endpoint cell, so the crossing is caught.
            // Documented known limit (spec §2.2): when BOTH endpoints hug the same thin wall from opposite sides, the
            // two excluded cells can be adjacent and the wall is not seen — those points are only 2R + thickness apart,
            // inside every attack range (worst case: a melee Advance hero jitters against the wall).
            // Same cell (start == end) → clear.
            bool mirrored = team == 1;
            float ax = mirrored ? -a.X : a.X;
            float bx = mirrored ? -b.X : b.X;

            // Grid-unit coordinates (walk space — mirrored in X for team 1), clamped into [0, size] so the walk stays
            // on the grid.
            float x0 = ToGrid(ax, HalfX, Width), y0 = ToGrid(a.Y, HalfY, Height);
            float x1 = ToGrid(bx, HalfX, Width), y1 = ToGrid(b.Y, HalfY, Height);

            CellCoords(ax, a.Y, out int i, out int j);
            CellCoords(bx, b.Y, out int iEnd, out int jEnd);
            int startCell = j * Width + i;   // walk-space indices (compared in walk space only)
            int endCell = jEnd * Width + iEnd;

            if (startCell == endCell) return true;

            float dx = (float)(x1 - x0), dy = (float)(y1 - y0);
            int stepI = iEnd > i ? 1 : (iEnd < i ? -1 : 0);
            int stepJ = jEnd > j ? 1 : (jEnd < j ? -1 : 0);

            // Parametric distance (t in [0,1]) to the next vertical / horizontal grid line and per-cell increments.
            float tMaxX, tDeltaX, tMaxY, tDeltaY;
            if (stepI != 0 && dx != 0f)
            {
                float next = stepI > 0 ? i + 1 : i;
                tMaxX = (float)((float)(next - x0) / dx);
                tDeltaX = (float)(stepI / dx);
            }
            else
            {
                tMaxX = float.PositiveInfinity;
                tDeltaX = float.PositiveInfinity;
            }
            if (stepJ != 0 && dy != 0f)
            {
                float next = stepJ > 0 ? j + 1 : j;
                tMaxY = (float)((float)(next - y0) / dy);
                tDeltaY = (float)(stepJ / dy);
            }
            else
            {
                tMaxY = float.PositiveInfinity;
                tDeltaY = float.PositiveInfinity;
            }

            // Exactly |Δi| + |Δj| axis steps reach the end cell; an axis already at its end stops stepping, so float
            // drift can never walk past the end or loop.
            int remainingI = Math.Abs(iEnd - i);
            int remainingJ = Math.Abs(jEnd - j);
            while (remainingI > 0 || remainingJ > 0)
            {
                bool moveI, moveJ;
                if (remainingI == 0) { moveI = false; moveJ = true; }
                else if (remainingJ == 0) { moveI = true; moveJ = false; }
                else if (tMaxX < tMaxY) { moveI = true; moveJ = false; }
                else if (tMaxY < tMaxX) { moveI = false; moveJ = true; }
                else { moveI = true; moveJ = true; } // exact vertex crossing → supercover: both side cells

                if (moveI && moveJ)
                {
                    if (IsBlockedExcept(i + stepI, j, startCell, endCell, mirrored)) return false;
                    if (IsBlockedExcept(i, j + stepJ, startCell, endCell, mirrored)) return false;
                    i += stepI;
                    j += stepJ;
                    tMaxX += tDeltaX;
                    tMaxY += tDeltaY;
                    remainingI--;
                    remainingJ--;
                }
                else if (moveI)
                {
                    i += stepI;
                    tMaxX += tDeltaX;
                    remainingI--;
                }
                else
                {
                    j += stepJ;
                    tMaxY += tDeltaY;
                    remainingJ--;
                }

                if (IsBlockedExcept(i, j, startCell, endCell, mirrored)) return false;
            }
            return true;
        }

        // Walk-space cell (i, j) is blocked and neither endpoint cell (§3.5 ✅S1 exclusion). Mirrored walk → the real
        // cell is (W − 1 − i, j). Off-grid → not blocked.
        private bool IsBlockedExcept(int i, int j, int startCell, int endCell, bool mirrored)
        {
            if (i < 0 || j < 0 || i >= Width || j >= Height) return false;
            int walkCell = j * Width + i;
            if (walkCell == startCell || walkCell == endCell) return false;
            return _blocked[j * Width + (mirrored ? Width - 1 - i : i)];
        }

        // World → grid units, clamped into [0, size] (the arena box).
        private float ToGrid(float v, float half, int size)
        {
            float g = (float)((float)(v + half) / CellSize);
            if (!(g >= 0f)) return 0f;
            if (g > size) return size;
            return g;
        }
    }
}
