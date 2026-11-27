using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// map-terrain §11 (M1, pure sim pieces): NavGrid blocked cells / NearestFree order, A* (goes around,
    /// deterministic, unreachable), straight-first smoothing, push-out, MapFactory DTO → SimMap.
    /// </summary>
    public class MapGridTests
    {
        // ── helpers ───────────────────────────────────────────────────────

        internal static MapShape Circle(float x, float y, float r)
        {
            Assert.IsTrue(MapShape.TryCreateCircle(x, y, r, out MapShape s, out string e), e);
            return s;
        }

        internal static MapShape Poly(params float[] xy)
        {
            Assert.IsTrue(MapShape.TryCreatePolygon(xy, out MapShape s, out string e), e);
            return s;
        }

        internal static SimMap Map(float halfX, float halfY, float cell, float radius, params MapShape[] shapes) =>
            new SimMap("Test", halfX, halfY, cell, radius, shapes);

        private static bool BlockedAt(SimMap map, float x, float y) => map.Grid.IsBlocked(map.Grid.CellOf(new SimVec2(x, y)));

        private static HeroCombatant Walker(SimVec2 pos) =>
            CombatAiTestSupport.Combatant("w", 0, pos, CombatAiTestSupport.Stats());

        // ── MapShape validation ───────────────────────────────────────────

        [Test]
        public void Polygon_RejectsClockwiseNonConvexAndBadCounts()
        {
            Assert.IsTrue(MapShape.TryCreatePolygon(new[] { 0f, 0f, 10f, 0f, 10f, 10f, 0f, 10f }, out _, out _), "CCW square");
            Assert.IsFalse(MapShape.TryCreatePolygon(new[] { 0f, 0f, 0f, 10f, 10f, 10f, 10f, 0f }, out _, out _), "CW square");
            Assert.IsFalse(MapShape.TryCreatePolygon(new[] { 0f, 0f, 10f, 0f, 2f, 2f, 0f, 10f }, out _, out _), "concave");
            Assert.IsFalse(MapShape.TryCreatePolygon(new[] { 0f, 0f, 10f, 0f }, out _, out _), "2 points");
            Assert.IsFalse(MapShape.TryCreatePolygon(new[] { 0f, 0f, 10f, 0f, 10f }, out _, out _), "odd count");

            // A pentagram (all left turns, winds twice) is not convex.
            float[] star = { 0f, 100f, -59f, -81f, 95f, 31f, -95f, 31f, 59f, -81f };
            Assert.IsFalse(MapShape.TryCreatePolygon(star, out _, out _), "pentagram");

            var nine = new float[18];
            Assert.IsFalse(MapShape.TryCreatePolygon(nine, out _, out _), "9 points");

            // 8 points (regular-ish octagon, CCW) is the maximum that passes.
            float[] octagon = { 100f, 0f, 70f, 70f, 0f, 100f, -70f, 70f, -100f, 0f, -70f, -70f, 0f, -100f, 70f, -70f };
            Assert.IsTrue(MapShape.TryCreatePolygon(octagon, out _, out _), "8 points");
            Assert.IsFalse(MapShape.TryCreatePolygon(null, out _, out _), "null");
            Assert.IsFalse(MapShape.TryCreatePolygon(new[] { 0f, 0f, float.NaN, 0f, 10f, 10f }, out _, out _), "NaN");
            Assert.IsFalse(MapShape.TryCreatePolygon(new[] { 0f, 0f, float.PositiveInfinity, 0f, 10f, 10f }, out _, out _), "infinite");
        }

        [Test]
        public void Circle_RejectsNonPositiveRadiusAndNonFinite()
        {
            // §3.1 ✅S5 — the same check the M2 MapValidator will call.
            Assert.IsTrue(MapShape.TryCreateCircle(0f, 0f, 0.01f, out _, out _), "tiny radius");
            Assert.IsFalse(MapShape.TryCreateCircle(0f, 0f, 0f, out _, out _), "radius 0");
            Assert.IsFalse(MapShape.TryCreateCircle(0f, 0f, -5f, out _, out _), "negative radius");
            Assert.IsFalse(MapShape.TryCreateCircle(float.NaN, 0f, 5f, out _, out _), "NaN centre");
            Assert.IsFalse(MapShape.TryCreateCircle(0f, float.NegativeInfinity, 5f, out _, out _), "infinite centre");
            Assert.IsFalse(MapShape.TryCreateCircle(0f, 0f, float.NaN, out _, out _), "NaN radius");
            Assert.IsFalse(MapShape.TryCreateCircle(0f, 0f, float.PositiveInfinity, out _, out _), "infinite radius");
        }

        // ── NavGrid_BlockedCells (§3.2/§3.3, boundary = blocked) ──────────

        [Test]
        public void NavGrid_BlockedCells_Circle_BoundaryInclusive()
        {
            // 4×4 grid, centres at −75, −25, 25, 75. Circle (25,−25) r 10, R 40 → inflated radius 50.
            SimMap map = Map(100f, 100f, 50f, 40f, Circle(25f, -25f, 10f));
            Assert.AreEqual(4, map.Grid.Width);
            Assert.AreEqual(4, map.Grid.Height);

            Assert.IsTrue(BlockedAt(map, 25f, -25f), "centre");
            Assert.IsTrue(BlockedAt(map, 25f, 25f), "exactly r + R (50) away → blocked (<=)");
            Assert.IsTrue(BlockedAt(map, 75f, -25f), "exactly 50 away");
            Assert.IsTrue(BlockedAt(map, -25f, -25f), "exactly 50 away");
            Assert.IsFalse(BlockedAt(map, 75f, 25f), "√5000 away");
            Assert.IsFalse(BlockedAt(map, -75f, -25f), "100 away");

            SimMap smaller = Map(100f, 100f, 50f, 39.99f, Circle(25f, -25f, 10f));
            Assert.IsFalse(BlockedAt(smaller, 25f, 25f), "just outside a slightly smaller inflation");
        }

        [Test]
        public void NavGrid_BlockedCells_Polygon_InflatedWithRoundCorners()
        {
            // CCW rectangle x −30..30, y −5..55. Cell centres at −75, −25, 25, 75.
            MapShape rect = Poly(-30f, -5f, 30f, -5f, 30f, 55f, -30f, 55f);
            SimMap map = Map(100f, 100f, 50f, 45f, rect);

            Assert.IsTrue(BlockedAt(map, 25f, 25f), "inside");
            Assert.IsTrue(BlockedAt(map, 75f, 25f), "exactly R from the right edge → blocked");
            Assert.IsTrue(BlockedAt(map, -75f, 25f), "exactly R from the left edge");
            Assert.IsTrue(BlockedAt(map, 25f, 75f), "20 above the top edge");
            Assert.IsTrue(BlockedAt(map, 25f, -25f), "20 below the bottom edge");
            Assert.IsFalse(BlockedAt(map, 75f, 75f), "beyond the rounded corner (√2425 > 45)");
            Assert.IsFalse(BlockedAt(map, 75f, -25f), "beyond the rounded corner");

            SimMap tighter = Map(100f, 100f, 50f, 44f, rect);
            Assert.IsFalse(BlockedAt(tighter, 75f, 25f), "R 44 < 45 → free");
            Assert.IsTrue(BlockedAt(tighter, 25f, 25f), "inside stays blocked");
        }

        [Test]
        public void NavGrid_CellOf_FloorsAndClamps()
        {
            SimMap map = Map(100f, 100f, 50f, 0f);
            NavGrid g = map.Grid;
            Assert.AreEqual(g.Index(2, 2), g.CellOf(new SimVec2(0f, 0f)), "boundary point → right/upper cell");
            Assert.AreEqual(g.Index(1, 1), g.CellOf(new SimVec2(-0.01f, -0.01f)));
            Assert.AreEqual(g.Index(3, 3), g.CellOf(new SimVec2(100f, 100f)), "arena edge clamps into the grid");
            Assert.AreEqual(g.Index(0, 3), g.CellOf(new SimVec2(-500f, 500f)), "outside clamps");
            Assert.AreEqual(g.CellOf(new SimVec2(0f, 0f)), g.CellOf(new SimVec2(0f, 0f), 0), "team 0 = the plain floor");
        }

        [Test]
        public void NavGrid_CellOf_Team1MirroredBoundary()
        {
            // §3.3 ✅S2 supplement — 4×4 grid, boundaries at x/y −50, 0, 50.
            SimMap map = Map(100f, 100f, 50f, 0f);
            NavGrid g = map.Grid;

            // On a vertical boundary: team 0 → right cell, team 1 → LEFT cell. Y boundary: upper cell for both.
            Assert.AreEqual(g.Index(2, 2), g.CellOf(new SimVec2(0f, 0f), 0));
            Assert.AreEqual(g.Index(1, 2), g.CellOf(new SimVec2(0f, 0f), 1), "x = 0 → left cell for team 1, y = 0 → upper");
            Assert.AreEqual(g.Index(3, 1), g.CellOf(new SimVec2(50f, -10f), 0));
            Assert.AreEqual(g.Index(2, 1), g.CellOf(new SimVec2(50f, -10f), 1));
            Assert.AreEqual(g.Index(0, 3), g.CellOf(new SimVec2(-50f, 50f), 1), "x −50 → left (0), y 50 → upper (3)");

            // Off a boundary both teams agree; outside the arena both clamp to the same edge cell.
            Assert.AreEqual(g.CellOf(new SimVec2(-10f, 30f), 0), g.CellOf(new SimVec2(-10f, 30f), 1));
            Assert.AreEqual(g.Index(3, 0), g.CellOf(new SimVec2(500f, -500f), 1));
            Assert.AreEqual(g.Index(0, 0), g.CellOf(new SimVec2(-500f, -500f), 1));

            // Mirror-exact for every sample, boundaries included: team 1's cell of (−x, y) = mirror of team 0's (x, y).
            float[] xs = { -100f, -75f, -50f, -25f, -10f, 0f, 10f, 25f, 50f, 99f, 100f };
            float[] ys = { -100f, -50f, 0f, 12f, 50f, 100f };
            foreach (float x in xs)
            {
                foreach (float y in ys)
                {
                    int c0 = g.CellOf(new SimVec2(x, y), 0);
                    int c1 = g.CellOf(new SimVec2(-x, y), 1);
                    Assert.AreEqual(g.Width - 1 - g.CellI(c0), g.CellI(c1), $"({x},{y}) i mirrored");
                    Assert.AreEqual(g.CellJ(c0), g.CellJ(c1), $"({x},{y}) j same");
                }
            }
        }

        // ── NavGrid_NearestFree_FixedOrder (§3.3) ─────────────────────────

        // Team 0 ring order E, W, N, S, NE, NW, SE, SW around a cell; team 1 = di negated (W, E, N, S, NW, NE, SW, SE).
        private static readonly int[] RingDi = { 1, -1, 0, 0, 1, -1, 1, -1 };
        private static readonly int[] RingDj = { 0, 0, 1, -1, 1, 1, -1, -1 };

        // 5×5 grid (centres −100, −50, 0, 50, 100); the centre cell + the whole ring around it blocked (R 0 dots).
        private static SimMap Block3x3Map()
        {
            var block = new List<MapShape> { Circle(0f, 0f, 1f) };
            for (int k = 0; k < 8; k++) block.Add(Circle(RingDi[k] * 50f, RingDj[k] * 50f, 1f));
            return Map(125f, 125f, 50f, 0f, block.ToArray());
        }

        [Test]
        public void NavGrid_NearestFree_FixedOrder()
        {
            // 5×5 grid, centres −100, −50, 0, 50, 100. Tiny circles (R 0) block exactly the listed centres.
            // Reference point = the centre cell's own centre: orthogonal neighbours (50 away) beat diagonals (70.7);
            // among equals the team's order decides → with the first k ring cells blocked the answer is ring[k].
            for (int blockedRing = 0; blockedRing < 8; blockedRing++)
            {
                var shapes = new List<MapShape> { Circle(0f, 0f, 1f) };
                for (int k = 0; k < blockedRing; k++) shapes.Add(Circle(RingDi[k] * 50f, RingDj[k] * 50f, 1f));
                SimMap map = Map(125f, 125f, 50f, 0f, shapes.ToArray());
                NavGrid g = map.Grid;

                int expected = g.Index(2 + RingDi[blockedRing], 2 + RingDj[blockedRing]);
                Assert.AreEqual(expected, g.NearestFree(g.Index(2, 2), 0), $"first {blockedRing} ring cells blocked");
                Assert.AreEqual(expected, g.NearestFree(new SimVec2(0f, 0f), 0), $"point overload, {blockedRing} blocked");
            }

            // Closest-to-the-point beats the order (✅S2): only the centre blocked, p = (0, 20) → N (0, 50) is 30 away,
            // E (50, 0) √2900 — N wins although E comes first.
            SimMap one = Map(125f, 125f, 50f, 0f, Circle(0f, 0f, 1f));
            Assert.AreEqual(one.Grid.Index(2, 3), one.Grid.NearestFree(new SimVec2(0f, 20f), 0));
            Assert.AreEqual(one.Grid.Index(2, 3), one.Grid.NearestFree(new SimVec2(0f, 20f), 1));
            Assert.AreEqual(new SimVec2(0f, 50f), one.Grid.SnapToFree(new SimVec2(0f, 20f), 0), "snap → that centre");
            // Exact tie at the cell centre → team order: team 0 E first, team 1 W first.
            Assert.AreEqual(one.Grid.Index(3, 2), one.Grid.NearestFree(new SimVec2(0f, 0f), 0));
            Assert.AreEqual(one.Grid.Index(1, 2), one.Grid.NearestFree(new SimVec2(0f, 0f), 1));

            // Whole 3×3 block: the shallowest free depth is 2; (4,2) (0,2) (2,4) (2,0) are all 100 from the centre →
            // team 0 visits (4,2) first (via E), team 1 visits (0,2) first (via W).
            SimMap full3 = Block3x3Map();
            Assert.AreEqual(full3.Grid.Index(4, 2), full3.Grid.NearestFree(full3.Grid.Index(2, 2), 0));
            Assert.AreEqual(full3.Grid.Index(0, 2), full3.Grid.NearestFree(full3.Grid.Index(2, 2), 1));
            // Depth beats distance: ring blocked except NE (3,3); p = (−24, −24) in the centre cell. The only depth-1
            // free cell (3,3) at (50,50) is ~104.7 away, the depth-2 cell (2,0) at (0,−100) only ~79.7 — depth 1 wins.
            var allButNe = new List<MapShape> { Circle(0f, 0f, 1f) };
            for (int k = 0; k < 8; k++)
            {
                if (k == 4) continue; // NE
                allButNe.Add(Circle(RingDi[k] * 50f, RingDj[k] * 50f, 1f));
            }
            SimMap ne = Map(125f, 125f, 50f, 0f, allButNe.ToArray());
            Assert.AreEqual(ne.Grid.Index(3, 3), ne.Grid.NearestFree(new SimVec2(-24f, -24f), 0));
            Assert.AreEqual(ne.Grid.Index(3, 3), ne.Grid.NearestFree(new SimVec2(-24f, -24f), 1));

            // A free cell / a point in a free cell is its own answer (SnapToFree returns the point itself);
            // no free cell at all → the cell itself.
            Assert.AreEqual(full3.Grid.Index(0, 0), full3.Grid.NearestFree(full3.Grid.Index(0, 0), 0));
            Assert.AreEqual(new SimVec2(-110f, -110f), full3.Grid.SnapToFree(new SimVec2(-110f, -110f), 1));
            SimMap allBlocked = Map(125f, 125f, 50f, 0f, Circle(0f, 0f, 500f));
            Assert.AreEqual(allBlocked.Grid.Index(2, 2), allBlocked.Grid.NearestFree(allBlocked.Grid.Index(2, 2), 0));
        }

        // ── NavGrid_NearestFree_Mirrored (§3.3 ✅S2) ──────────────────────

        [Test]
        public void NavGrid_NearestFree_Mirrored()
        {
            // X-symmetric map (the 3×3 block at the centre). Team 0's point p and team 1's mirrored point −p.x
            // → mirrored cells (i ↔ W − 1 − i), including the exact-distance ties decided by the order.
            SimMap map = Block3x3Map();
            NavGrid g = map.Grid;
            var points = new[]
            {
                new SimVec2(0f, 0f), new SimVec2(10f, 5f), new SimVec2(-10f, 5f), new SimVec2(0f, -10f),
                new SimVec2(40f, 40f), new SimVec2(-60f, 30f), new SimVec2(5f, -45f),
            };
            foreach (SimVec2 p in points)
            {
                int c0 = g.NearestFree(p, 0);
                int c1 = g.NearestFree(new SimVec2(-p.X, p.Y), 1);
                Assert.IsFalse(g.IsBlocked(c0), $"({p.X},{p.Y}) team 0 free");
                Assert.AreEqual(g.Width - 1 - g.CellI(c0), g.CellI(c1), $"({p.X},{p.Y}) mirrored i");
                Assert.AreEqual(g.CellJ(c0), g.CellJ(c1), $"({p.X},{p.Y}) same j");

                SimVec2 s0 = g.SnapToFree(p, 0);
                SimVec2 s1 = g.SnapToFree(new SimVec2(-p.X, p.Y), 1);
                Assert.AreEqual(-s0.X, s1.X, $"({p.X},{p.Y}) snapped X mirrored");
                Assert.AreEqual(s0.Y, s1.Y, $"({p.X},{p.Y}) snapped Y");
            }
        }

        // ── Mirror on the x = 0 centre line (§3.3 ✅S2 supplement) ────────

        // 8×8 grid (even width → x = 0 is a cell boundary; centres ±25, ±75, …). Central rock r 30 + R 20 = 50 →
        // the four cells (3..4, 3..4) at (±25, ±25) are blocked (35 away), their neighbours (79 away) are free.
        private static SimMap CentralRockMap() => Map(200f, 200f, 50f, 20f, Circle(0f, 0f, 30f));

        [Test]
        public void NavGrid_NearestFree_MirroredOnCentreLine()
        {
            SimMap map = CentralRockMap();
            NavGrid g = map.Grid;
            Assert.AreEqual(8, g.Width);
            Assert.IsTrue(g.IsBlocked(3, 4) && g.IsBlocked(4, 4) && g.IsBlocked(3, 3) && g.IsBlocked(4, 3));
            Assert.IsFalse(g.IsBlocked(4, 5) || g.IsBlocked(3, 5) || g.IsBlocked(5, 4));

            // Target exactly on x = 0 inside the rock. Team 0 starts from (4,4), team 1 from (3,4) (mirrored floor).
            // Team 0: N (4,5) and NW (3,5) tie at 4850 → N first → (4,5). Team 1 must give the mirror (3,5) — with the
            // plain floor it would also start at (4,4) and pick (4,5) (its N), breaking the mirror.
            var p = new SimVec2(0f, 10f);
            Assert.AreEqual(g.Index(4, 4), g.CellOf(p, 0));
            Assert.AreEqual(g.Index(3, 4), g.CellOf(p, 1));
            Assert.AreEqual(g.Index(4, 5), g.NearestFree(p, 0));
            Assert.AreEqual(g.Index(3, 5), g.NearestFree(new SimVec2(-p.X, p.Y), 1));
            SimVec2 s0 = g.SnapToFree(p, 0), s1 = g.SnapToFree(new SimVec2(-p.X, p.Y), 1);
            Assert.AreEqual(new SimVec2(25f, 75f), s0);
            Assert.AreEqual(-s0.X, s1.X);
            Assert.AreEqual(s0.Y, s1.Y);
        }

        [Test]
        public void Pathfinder_MirroredOnCentreLine()
        {
            SimMap map = CentralRockMap();
            NavGrid g = map.Grid;

            // Both teams path to the same target exactly on x = 0 (inside the rock) from mirrored starts.
            var goal = new SimVec2(0f, 10f);
            var p0 = new int[g.CellCount];
            var p1 = new int[g.CellCount];
            Assert.IsTrue(map.Pathfinder.FindPath(new SimVec2(-150f, 10f), goal, 0, p0, out int len0));
            Assert.IsTrue(map.Pathfinder.FindPath(new SimVec2(150f, 10f), new SimVec2(-goal.X, goal.Y), 1, p1, out int len1));
            Assert.AreEqual(len0, len1);
            for (int k = 0; k < len0; k++)
            {
                Assert.AreEqual(g.Width - 1 - g.CellI(p0[k]), g.CellI(p1[k]), $"cell {k} mirrored i");
                Assert.AreEqual(g.CellJ(p0[k]), g.CellJ(p1[k]), $"cell {k} j");
            }

            // Followers + push-out (the sim's move → push order): two mirrored heroes walking at the x = 0 target
            // stay mirrored tick for tick.
            HeroCombatant h0 = CombatAiTestSupport.Combatant("h0", 0, new SimVec2(-150f, 10f), CombatAiTestSupport.Stats());
            HeroCombatant h1 = CombatAiTestSupport.Combatant("h1", 1, new SimVec2(150f, 10f), CombatAiTestSupport.Stats());
            var f0 = new PathFollower(map);
            var f1 = new PathFollower(map);
            for (int t = 0; t < 60; t++)
            {
                f0.Step(h0, goal, 5f);
                f1.Step(h1, new SimVec2(-goal.X, goal.Y), 5f);
                SimVec2 q0 = h0.Position, q1 = h1.Position;
                ObstaclePush.PushOut(map, ref q0, 0);
                ObstaclePush.PushOut(map, ref q1, 1);
                h0.Position = q0;
                h1.Position = q1;
                Assert.AreEqual(-h0.Position.X, h1.Position.X, $"tick {t} X mirrored (exact)");
                Assert.AreEqual(h0.Position.Y, h1.Position.Y, $"tick {t} Y (exact)");
            }
        }

        // ── A* (§3.4) ─────────────────────────────────────────────────────

        // 12×12 grid (centres −275..275). Wall x −10..10, y −150..300, R 20 → columns i 5,6 blocked for j 3..11.
        private static SimMap WallMap() =>
            Map(300f, 300f, 50f, 20f, Poly(-10f, -150f, 10f, -150f, 10f, 300f, -10f, 300f));

        [Test]
        public void Pathfinder_GoesAround()
        {
            SimMap map = WallMap();
            NavGrid g = map.Grid;
            Assert.IsTrue(g.IsBlocked(5, 3) && g.IsBlocked(6, 11), "wall cells");
            Assert.IsFalse(g.IsBlocked(5, 2) || g.IsBlocked(6, 2), "gap below the wall");

            int start = g.Index(1, 9), goal = g.Index(10, 9);
            var path = new int[g.CellCount];
            Assert.IsTrue(map.Pathfinder.FindPath(start, goal, 0, path, out int len));
            Assert.AreEqual(start, path[0]);
            Assert.AreEqual(goal, path[len - 1]);

            int minJ = int.MaxValue;
            for (int k = 0; k < len; k++)
            {
                int i = g.CellI(path[k]), j = g.CellJ(path[k]);
                Assert.IsFalse(g.IsBlocked(path[k]), $"path cell ({i},{j}) blocked");
                minJ = Math.Min(minJ, j);
                if (k == 0) continue;

                int pi = g.CellI(path[k - 1]), pj = g.CellJ(path[k - 1]);
                int sx = i - pi, sy = j - pj;
                Assert.IsTrue(Math.Abs(sx) <= 1 && Math.Abs(sy) <= 1 && (sx != 0 || sy != 0), "8-neighbour steps");
                if (sx != 0 && sy != 0)
                {
                    Assert.IsFalse(g.IsBlocked(pi + sx, pj) || g.IsBlocked(pi, pj + sy),
                        $"corner cut at ({pi},{pj})→({i},{j})");
                }
            }
            Assert.LessOrEqual(minJ, 2, "went around the bottom of the wall");
        }

        [Test]
        public void Pathfinder_Deterministic()
        {
            SimMap map = WallMap();
            NavGrid g = map.Grid;
            int start = g.Index(0, 11), goal = g.Index(11, 0);
            var first = new int[g.CellCount];
            Assert.IsTrue(map.Pathfinder.FindPath(start, goal, 0, first, out int firstLen));

            var again = new int[g.CellCount];
            for (int run = 0; run < 100; run++)
            {
                Assert.IsTrue(map.Pathfinder.FindPath(start, goal, 0, again, out int len));
                Assert.AreEqual(firstLen, len, $"run {run} length");
                for (int k = 0; k < len; k++) Assert.AreEqual(first[k], again[k], $"run {run} cell {k}");
            }

            // A fresh map / pathfinder instance from the same data gives the same path.
            SimMap other = WallMap();
            Assert.IsTrue(other.Pathfinder.FindPath(start, goal, 0, again, out int otherLen));
            Assert.AreEqual(firstLen, otherLen);
            for (int k = 0; k < otherLen; k++) Assert.AreEqual(first[k], again[k], $"fresh instance cell {k}");

            Assert.AreEqual(101, map.Pathfinder.SearchCount);
        }

        // ── Pathfinder_MirroredTie (§3.4 ✅S2) ────────────────────────────

        // 7×7 grid (centres −150..150). Wall x −10..10, y −60..60, R 20 → cells (3,2) (3,3) (3,4) blocked: symmetric in
        // X and Y, so going over or under the wall costs exactly the same — only the tie rules choose.
        private static SimMap MirrorWallMap() =>
            Map(175f, 175f, 50f, 20f, Poly(-10f, -60f, 10f, -60f, 10f, 60f, -10f, 60f));

        [Test]
        public void Pathfinder_MirroredTie()
        {
            SimMap map = MirrorWallMap();
            NavGrid g = map.Grid;
            Assert.AreEqual(7, g.Width);
            Assert.IsTrue(g.IsBlocked(3, 2) && g.IsBlocked(3, 3) && g.IsBlocked(3, 4), "wall cells");
            Assert.IsFalse(g.IsBlocked(3, 1) || g.IsBlocked(3, 5), "open above / below");

            // Team 0 left → right; team 1 = the mirror input (right → left).
            int a = g.Index(1, 3), b = g.Index(5, 3);
            var p0 = new int[g.CellCount];
            var p1 = new int[g.CellCount];
            Assert.IsTrue(map.Pathfinder.FindPath(a, b, 0, p0, out int len0));
            Assert.IsTrue(map.Pathfinder.FindPath(b, a, 1, p1, out int len1));
            Assert.AreEqual(len0, len1, "same length");
            for (int k = 0; k < len0; k++)
            {
                Assert.AreEqual(g.Width - 1 - g.CellI(p0[k]), g.CellI(p1[k]), $"cell {k} mirrored i");
                Assert.AreEqual(g.CellJ(p0[k]), g.CellJ(p1[k]), $"cell {k} same j (same side of the wall)");
            }

            // Point entry (the sim's): the same mirror property, and also from blocked start points (NearestFree by point).
            Assert.IsTrue(map.Pathfinder.FindPath(new SimVec2(-110f, 10f), new SimVec2(90f, -20f), 0, p0, out len0));
            Assert.IsTrue(map.Pathfinder.FindPath(new SimVec2(110f, 10f), new SimVec2(-90f, -20f), 1, p1, out len1));
            Assert.AreEqual(len0, len1);
            for (int k = 0; k < len0; k++)
            {
                Assert.AreEqual(g.Width - 1 - g.CellI(p0[k]), g.CellI(p1[k]), $"point entry cell {k} mirrored i");
                Assert.AreEqual(g.CellJ(p0[k]), g.CellJ(p1[k]), $"point entry cell {k} j");
            }

            Assert.IsTrue(map.Pathfinder.FindPath(new SimVec2(-5f, 5f), new SimVec2(130f, 0f), 0, p0, out len0), "start inside the wall");
            Assert.IsTrue(map.Pathfinder.FindPath(new SimVec2(5f, 5f), new SimVec2(-130f, 0f), 1, p1, out len1));
            Assert.AreEqual(len0, len1);
            for (int k = 0; k < len0; k++)
            {
                Assert.AreEqual(g.Width - 1 - g.CellI(p0[k]), g.CellI(p1[k]), $"blocked start cell {k} mirrored i");
                Assert.AreEqual(g.CellJ(p0[k]), g.CellJ(p1[k]), $"blocked start cell {k} j");
            }

            // The team key is the X-flipped cell number for team 1.
            Assert.AreEqual(g.Index(2, 4), GridPathfinder.TieKey(2, 4, g.Width, false));
            Assert.AreEqual(g.Index(4, 4), GridPathfinder.TieKey(2, 4, g.Width, true));
        }

        [Test]
        public void Pathfinder_MirroredTie_SameRowNeedsMirroredKey()
        {
            // Mutation check for the team-1 key (§3.4 ✅S2). HORIZONTAL wall x −60..60, y −10..10, R 20 on the 7×7 grid
            // → (2,3) (3,3) (4,3) blocked. Start (3,1) and goal (3,5) are both on the centre column i = 3, which is its
            // own mirror — so team 0 and team 1 search the SAME input and must return mirrored paths (left vs right).
            // The first decisive tie is (2,2) vs (4,2): same f (48), same h (34), SAME row j = 2 → only the third key
            // separates them. Team 0 key j·W+i: 16 < 18 → left. Team 1 key j·W+(W−1−i): (4,2) → 16 < (2,2) → 18 → right.
            // With the team-1 mirroring removed, team 1 would also pop (2,2) first and go left → this test fails.
            SimMap map = Map(175f, 175f, 50f, 20f, Poly(-60f, -10f, 60f, -10f, 60f, 10f, -60f, 10f));
            NavGrid g = map.Grid;
            Assert.IsTrue(g.IsBlocked(2, 3) && g.IsBlocked(3, 3) && g.IsBlocked(4, 3), "wall cells");
            Assert.IsFalse(g.IsBlocked(1, 3) || g.IsBlocked(5, 3) || g.IsBlocked(3, 2) || g.IsBlocked(3, 4), "gaps / open column");

            int start = g.Index(3, 1), goal = g.Index(3, 5);
            var p0 = new int[g.CellCount];
            var p1 = new int[g.CellCount];
            Assert.IsTrue(map.Pathfinder.FindPath(start, goal, 0, p0, out int len0));
            Assert.IsTrue(map.Pathfinder.FindPath(start, goal, 1, p1, out int len1));
            Assert.AreEqual(len0, len1);

            bool left0 = false, right1 = false, differs = false;
            for (int k = 0; k < len0; k++)
            {
                Assert.AreEqual(g.Width - 1 - g.CellI(p0[k]), g.CellI(p1[k]), $"cell {k} mirrored i");
                Assert.AreEqual(g.CellJ(p0[k]), g.CellJ(p1[k]), $"cell {k} j");
                if (g.CellJ(p0[k]) == 3 && g.CellI(p0[k]) < 3) left0 = true;
                if (g.CellJ(p1[k]) == 3 && g.CellI(p1[k]) > 3) right1 = true;
                if (p0[k] != p1[k]) differs = true;
            }
            Assert.IsTrue(left0, "team 0 passes the wall on the left");
            Assert.IsTrue(right1, "team 1 passes it on the right (the mirror)");
            Assert.IsTrue(differs, "the two paths are not the same cells — the key actually decided");
        }

        // Closed box: walls x/y 50..250, 10 thick, R 20 → inner cells (8..9, 8..9) free, ring (7/10) blocked.
        private static SimMap BoxMap() =>
            Map(300f, 300f, 50f, 20f,
                Poly(50f, 50f, 250f, 50f, 250f, 60f, 50f, 60f),      // bottom
                Poly(50f, 240f, 250f, 240f, 250f, 250f, 50f, 250f),  // top
                Poly(50f, 50f, 60f, 50f, 60f, 250f, 50f, 250f),      // left
                Poly(240f, 50f, 250f, 50f, 250f, 250f, 240f, 250f)); // right

        [Test]
        public void Pathfinder_Unreachable_FallsBack()
        {
            SimMap map = BoxMap();
            NavGrid g = map.Grid;
            var goal = new SimVec2(150f, 150f);
            Assert.IsFalse(g.IsBlocked(g.CellOf(goal)), "goal cell free (inside the box)");

            var path = new int[g.CellCount];
            Assert.IsFalse(map.Pathfinder.FindPath(g.CellOf(new SimVec2(-200f, 150f)), g.CellOf(goal), 0, path, out _),
                "enclosed goal → no path");

            // Follower: failure → straight MoveTowards; the push-out keeps it outside the wall; no re-search while
            // the goal cell stays the same.
            var start = new SimVec2(-200f, 150f);
            HeroCombatant c = Walker(start);
            var follower = new PathFollower(map);
            int searchesBefore = map.Pathfinder.SearchCount;

            follower.Step(c, goal, 5f);
            Assert.AreEqual(SimVec2.MoveTowards(start, goal, 5f), c.Position, "straight fallback");
            Assert.AreEqual(searchesBefore + 1, map.Pathfinder.SearchCount);

            for (int t = 0; t < 200; t++)
            {
                follower.Step(c, goal, 5f);
                SimVec2 p = c.Position;
                ObstaclePush.PushOut(map, ref p, 0);
                c.Position = p;
                Assert.LessOrEqual(c.Position.X, 30f + 1e-3f, $"tick {t}: never past the inflated left wall (x = 30)");
            }
            Assert.AreEqual(searchesBefore + 1, map.Pathfinder.SearchCount, "failure cached for the same goal cell");
        }

        // ── Smoother_StraightWhenClear (§3.5) ─────────────────────────────

        [Test]
        public void Smoother_StraightWhenClear()
        {
            // Default arena; a rock well off the y = 0 line.
            SimMap map = Map(1100f, 700f, 50f, 40f, Circle(0f, 300f, 50f));
            var goal = new SimVec2(400f, 0f);
            HeroCombatant c = Walker(new SimVec2(-400f, 0f));
            c.Path = new PathFollower(map);
            SimVec2 expected = c.Position;

            for (int t = 0; t < 100; t++)
            {
                c.Path.Step(c, goal, 5f);
                expected = SimVec2.MoveTowards(expected, goal, 5f);
                Assert.AreEqual(expected.X, c.Position.X, $"tick {t} X");
                Assert.AreEqual(expected.Y, c.Position.Y, $"tick {t} Y");
            }
            Assert.AreEqual(0, map.Pathfinder.SearchCount, "clear line → A* never called");

            // Sanity: a goal behind the rock does search.
            HeroCombatant d = Walker(new SimVec2(0f, 0f));
            d.Path = new PathFollower(map);
            d.Path.Step(d, new SimVec2(0f, 600f), 5f);
            Assert.AreEqual(1, map.Pathfinder.SearchCount);
            Assert.IsTrue(d.Path.HasPath);
            SimVec2 last = d.Path.Corner(d.Path.CornerCount - 1);
            Assert.AreEqual(0f, last.X, "last corner = the real goal, not a cell centre");
            Assert.AreEqual(600f, last.Y);
        }

        // ── IsSegmentClear (§3.5) ─────────────────────────────────────────

        // Team 0 answer for a → b on g; also asserts team 1 on the X-mirrored grid gm with the mirrored segment agrees.
        private static bool Seg(NavGrid g, NavGrid gm, SimVec2 a, SimVec2 b, string label)
        {
            bool r0 = g.IsSegmentClear(a, b, 0);
            bool r1 = gm.IsSegmentClear(new SimVec2(-a.X, a.Y), new SimVec2(-b.X, b.Y), 1);
            Assert.AreEqual(r0, r1, $"{label}: team 1 mirrored answer");
            return r0;
        }

        [Test]
        public void IsSegmentClear_UnitCases()
        {
            // 4×4 grid (centres −75, −25, 25, 75); a dot (R 0) blocks only cell (1,1) at (−25, −25). gm = its X mirror.
            SimMap map = Map(100f, 100f, 50f, 0f, Circle(-25f, -25f, 1f));
            NavGrid g = map.Grid;
            NavGrid gm = Map(100f, 100f, 50f, 0f, Circle(25f, -25f, 1f)).Grid;
            Assert.IsTrue(g.IsBlocked(1, 1));
            Assert.AreEqual(1, g.BlockedCount);

            Assert.IsTrue(Seg(g, gm, new SimVec2(-30f, -30f), new SimVec2(-20f, -20f), "same (blocked) cell → clear"));
            Assert.IsTrue(Seg(g, gm, new SimVec2(-75f, 75f), new SimVec2(75f, 75f), "top row, nothing blocked"));
            Assert.IsFalse(Seg(g, gm, new SimVec2(-75f, -25f), new SimVec2(75f, -25f), "through (1,1)"));
            Assert.IsFalse(Seg(g, gm, new SimVec2(75f, -25f), new SimVec2(-75f, -25f), "reverse direction too"));
            Assert.IsTrue(Seg(g, gm, new SimVec2(-75f, -25f), new SimVec2(-25f, -25f), "ends IN the blocked cell → excluded"));
            Assert.IsTrue(Seg(g, gm, new SimVec2(-25f, -25f), new SimVec2(75f, -25f), "starts in the blocked cell → excluded"));

            // Diagonal through the grid vertices (−50,50) (0,0) (50,−50): supercover tests both side cells of each
            // vertex, and (1,1) is a side cell of (0,0) → blocked.
            Assert.IsFalse(Seg(g, gm, new SimVec2(-75f, 75f), new SimVec2(75f, -75f), "vertex crossing, side cell blocked"));
            // The other diagonal runs straight through (1,1), which is not an endpoint cell → blocked.
            Assert.IsFalse(Seg(g, gm, new SimVec2(-75f, -75f), new SimVec2(75f, 75f), "passes through (1,1)"));
            // Endpoints outside the arena are clamped for the walk.
            Assert.IsTrue(Seg(g, gm, new SimVec2(-500f, 75f), new SimVec2(500f, 75f), "clamped, top row"));

            // Endpoint exactly on the x = 0 cell boundary (§3.3 ✅S2 supplement): team 0's end cell is the RIGHT cell
            // (2,1) — not blocked, so the walk from the left reaches through (1,1) → blocked. On the mirrored grid team 1
            // treats (0, −25) as the LEFT cell — the mirror of team 0's — and gives the same answer.
            Assert.IsFalse(Seg(g, gm, new SimVec2(-75f, -25f), new SimVec2(0f, -25f), "to the x = 0 boundary"));
            // The boundary point AS the start: team 0's start cell (2,1) is excluded, (1,1) is walked → blocked.
            Assert.IsFalse(Seg(g, gm, new SimVec2(0f, -25f), new SimVec2(-75f, -25f), "from the x = 0 boundary"));
        }

        // ── Segment_ExcludesEndpointCells (§3.5 ✅S1) ─────────────────────

        [Test]
        public void Segment_ExcludesEndpointCells()
        {
            // Rock r 50 + R 40 = 90 at the origin (default arena / cell 50). A hero pushed onto the inflated boundary
            // at (90, 0) stands in cell (23, 14), centre (75, 25) — ~79 from the rock → its OWN cell is blocked.
            SimMap rock = Map(1100f, 700f, 50f, 40f, Circle(0f, 0f, 50f));
            NavGrid g = rock.Grid;
            var hugging = new SimVec2(90f, 0f);
            Assert.IsTrue(g.IsBlocked(g.CellOf(hugging)), "precondition: the hero's cell is blocked");

            var away = new SimVec2(400f, 0f);
            Assert.IsTrue(g.IsSegmentClear(hugging, away, 0), "moving away from the rock = clear");
            Assert.IsTrue(g.IsSegmentClear(new SimVec2(-90f, 0f), new SimVec2(-400f, 0f), 1), "team 1 mirror of it");
            HeroCombatant c = Walker(hugging);
            var f = new PathFollower(rock);
            f.Step(c, away, 5f);
            Assert.AreEqual(SimVec2.MoveTowards(hugging, away, 5f), c.Position, "straight move");
            Assert.AreEqual(0, rock.Pathfinder.SearchCount, "no A*");

            // Thin wall x −5..5 (R 40 → inflated −45..45): blocked centres x −25 and 25. Crossing it is blocked, also
            // from a hero standing on its inflated boundary (−45, 0) whose own cell (centre −25) is excluded — the
            // next cell (centre 25) is still blocked (cell 50 ≤ R × 4/3).
            SimMap wall = Map(1100f, 700f, 50f, 40f, Poly(-5f, -300f, 5f, -300f, 5f, 300f, -5f, 300f));
            NavGrid w = wall.Grid;
            Assert.IsFalse(w.IsSegmentClear(new SimVec2(-200f, 0f), new SimVec2(200f, 0f), 0), "across the wall");
            var onBoundary = new SimVec2(-45f, 0f);
            Assert.IsTrue(w.IsBlocked(w.CellOf(onBoundary)), "precondition: boundary hero's cell blocked");
            Assert.IsFalse(w.IsSegmentClear(onBoundary, new SimVec2(200f, 0f), 0), "boundary hero crossing the wall");
            Assert.IsTrue(w.IsSegmentClear(onBoundary, new SimVec2(-400f, 0f), 0), "boundary hero moving away");
            Assert.IsFalse(w.IsSegmentClear(new SimVec2(45f, 0f), new SimVec2(-200f, 0f), 1), "team 1 mirror: crossing");
            Assert.IsTrue(w.IsSegmentClear(new SimVec2(45f, 0f), new SimVec2(400f, 0f), 1), "team 1 mirror: moving away");
        }

        // ── Push_OutOfObstacle (§3.7) ─────────────────────────────────────

        [Test]
        public void Push_OutOfObstacle_CircleAndPolygon()
        {
            SimMap circle = Map(1100f, 700f, 50f, 40f, Circle(0f, 0f, 50f));
            var p = new SimVec2(30f, 40f); // 50 from the centre, inflated radius 90
            Assert.IsTrue(ObstaclePush.PushOut(circle, ref p, 0));
            Assert.AreEqual(54f, p.X, 1e-3f, "radial push to 90");
            Assert.AreEqual(72f, p.Y, 1e-3f);

            var outside = new SimVec2(200f, 0f);
            Assert.IsFalse(ObstaclePush.PushOut(circle, ref outside, 0));
            Assert.AreEqual(200f, outside.X);

            SimMap square = Map(1100f, 700f, 50f, 40f, Poly(-100f, -100f, 100f, -100f, 100f, 100f, -100f, 100f));
            var inside = new SimVec2(80f, 10f); // nearest edge = x 100
            Assert.IsTrue(ObstaclePush.PushOut(square, ref inside, 0));
            Assert.AreEqual(140f, inside.X, 1e-3f, "edge normal, R beyond the edge");
            Assert.AreEqual(10f, inside.Y, 1e-3f);

            var corner = new SimVec2(120f, 120f); // outside the square, √800 from the corner (100,100) < R
            Assert.IsTrue(ObstaclePush.PushOut(square, ref corner, 0));
            float k = 40f / (float)Math.Sqrt(2.0);
            Assert.AreEqual(100f + k, corner.X, 1e-3f, "rounded corner: radial from the vertex");
            Assert.AreEqual(100f + k, corner.Y, 1e-3f);
        }

        [Test]
        public void Push_OutOfObstacle_OverlappingShapes()
        {
            // Two overlapping circles (R 0): pass 1 A → B, pass 2 A → done; ends outside both.
            SimMap map = Map(1100f, 700f, 50f, 0f, Circle(0f, 0f, 50f), Circle(60f, 0f, 50f));
            var p = new SimVec2(30f, 5f);
            Assert.IsTrue(ObstaclePush.PushOut(map, ref p, 0));

            float dA = SimVec2.Distance(p, new SimVec2(0f, 0f));
            float dB = SimVec2.Distance(p, new SimVec2(60f, 0f));
            Assert.GreaterOrEqual(dA, 50f - 1e-3f, $"outside A ({p.X},{p.Y})");
            Assert.GreaterOrEqual(dB, 50f - 1e-3f, $"outside B ({p.X},{p.Y})");
        }

        // ── Push_TieMirrored (§3.7 ✅S3 · ✅S6) ────────────────────────────

        [Test]
        public void Push_TieMirrored()
        {
            // ① Square −100..100 (edges listed bottom, right, top, left), R 40. A team 0 hero at (50, 50) is 50 from
            //    the right AND the top edge; the team 1 hero at the mirror point (−50, 50) is 50 from the left and the
            //    top. Top / bottom faces first → both go +Y to y = 140, X mirrored. (The old lower-edge-index rule sent
            //    team 0 right and team 1 up.)
            SimMap square = Map(1100f, 700f, 50f, 40f, Poly(-100f, -100f, 100f, -100f, 100f, 100f, -100f, 100f));
            var a = new SimVec2(50f, 50f);
            var b = new SimVec2(-50f, 50f);
            Assert.IsTrue(ObstaclePush.PushOut(square, ref a, 0));
            Assert.IsTrue(ObstaclePush.PushOut(square, ref b, 1));
            Assert.AreEqual(50f, a.X, "team 0 pushed straight up");
            Assert.AreEqual(140f, a.Y);
            Assert.AreEqual(-a.X, b.X, "mirrored X");
            Assert.AreEqual(a.Y, b.Y, "same Y");

            // Same team, mirrored points → still the top face (rule ① ignores the team).
            var a1 = new SimVec2(50f, 50f);
            Assert.IsTrue(ObstaclePush.PushOut(square, ref a1, 1));
            Assert.AreEqual(a.X, a1.X);
            Assert.AreEqual(a.Y, a1.Y);

            // ② Diamond (0,−100) (100,0) (0,100) (−100,0): at (0, 50) the upper-right and upper-left faces tie with
            //    the same |normal Y| → the face toward the hero's OWN side: team 0 (left, −X) up-left, team 1 up-right.
            SimMap diamond = Map(1100f, 700f, 50f, 40f, Poly(0f, -100f, 100f, 0f, 0f, 100f, -100f, 0f));
            var d0 = new SimVec2(0f, 50f);
            var d1 = new SimVec2(0f, 50f);
            Assert.IsTrue(ObstaclePush.PushOut(diamond, ref d0, 0));
            Assert.IsTrue(ObstaclePush.PushOut(diamond, ref d1, 1));
            Assert.Less(d0.X, 0f, "team 0 → its own (−X) side");
            Assert.Greater(d0.Y, 50f);
            // Exact (MED-1): edge maths is midpoint-anchored, so the mirrored edge gives bit-identical values.
            Assert.AreEqual(-d0.X, d1.X, "team 1 = the X mirror");
            Assert.AreEqual(d0.Y, d1.Y);

            // ③ Hero exactly at the square's centre: all four faces 100 away; ① keeps top + bottom, ② can't split them
            //    (both nx = 0) → ③ the +Y normal → (0, 140) for both teams.
            var m0 = new SimVec2(0f, 0f);
            var m1 = new SimVec2(0f, 0f);
            Assert.IsTrue(ObstaclePush.PushOut(square, ref m0, 0));
            Assert.IsTrue(ObstaclePush.PushOut(square, ref m1, 1));
            Assert.AreEqual(0f, m0.X);
            Assert.AreEqual(140f, m0.Y, "rule ③ → +Y");
            Assert.AreEqual(0f, m1.X);
            Assert.AreEqual(140f, m1.Y);

            // A non-self-symmetric polygon and its exact mirror (vertex order reversed, different start vertex):
            // mirrored heroes → bit-exact mirrored pushes (MED-1).
            SimMap pair = Map(1100f, 700f, 50f, 40f,
                Poly(-300f, -40f, -170f, -70f, -130f, 60f, -260f, 90f),
                Poly(130f, 60f, 170f, -70f, 300f, -40f, 260f, 90f));
            Assert.AreEqual(1, pair.MirrorPartnerOf(0), "precondition: the two polygons are mirror partners");
            var probes = new[] { new SimVec2(-210f, 0f), new SimVec2(-160f, 40f), new SimVec2(-280f, 95f), new SimVec2(-120f, -60f) };
            foreach (SimVec2 probe in probes)
            {
                SimVec2 l = probe, r = new SimVec2(-probe.X, probe.Y);
                bool movedL = ObstaclePush.PushOut(pair, ref l, 0);
                bool movedR = ObstaclePush.PushOut(pair, ref r, 1);
                Assert.AreEqual(movedL, movedR, $"({probe.X},{probe.Y}) moved");
                Assert.AreEqual(-l.X, r.X, $"({probe.X},{probe.Y}) X mirrored exactly");
                Assert.AreEqual(l.Y, r.Y, $"({probe.X},{probe.Y}) Y exactly");
            }

            // ✅S6 — exactly at a circle's centre: +Y for both teams (r 50 + R 40 = 90).
            SimMap circle = Map(1100f, 700f, 50f, 40f, Circle(0f, 0f, 50f));
            var c0 = new SimVec2(0f, 0f);
            var c1 = new SimVec2(0f, 0f);
            Assert.IsTrue(ObstaclePush.PushOut(circle, ref c0, 0));
            Assert.IsTrue(ObstaclePush.PushOut(circle, ref c1, 1));
            Assert.AreEqual(new SimVec2(0f, 90f), c0);
            Assert.AreEqual(new SimVec2(0f, 90f), c1);
        }

        // ── Push order for overlapping shapes (§3.7, re-review MED-2) ─────

        [Test]
        public void Push_OverlapOrder_MirroredForTeam1()
        {
            // List [L1, C, R1]: L1 circle (−60,0) r 40, C circle (0,0) r 50 (self-mirror), R1 = L1's mirror; R 10 →
            // inflated 50 / 60 / 50. Partners: L1 ↔ R1, C ↔ C → team 1 order R1, C, L1.
            SimMap map = Map(1100f, 700f, 50f, 10f, Circle(-60f, 0f, 40f), Circle(0f, 0f, 50f), Circle(60f, 0f, 40f));
            Assert.AreEqual(2, map.MirrorPartnerOf(0));
            Assert.AreEqual(1, map.MirrorPartnerOf(1), "C straddles X = 0 → its own partner");
            Assert.AreEqual(0, map.MirrorPartnerOf(2));

            // Team 0 hero in L1 ∩ C, team 1 hero at the mirror point in R1 ∩ C → exactly mirrored results.
            var a = new SimVec2(-30f, 5f);
            var b = new SimVec2(30f, 5f);
            Assert.IsTrue(ObstaclePush.PushOut(map, ref a, 0));
            Assert.IsTrue(ObstaclePush.PushOut(map, ref b, 1));
            Assert.AreEqual(-a.X, b.X, "X mirrored exactly");
            Assert.AreEqual(a.Y, b.Y, "Y exactly");

            // Order matters here: the mirror point pushed in team 0's list order (C before R1) ends elsewhere — the
            // permutation is what keeps the mirror.
            var wrongOrder = new SimVec2(30f, 5f);
            ObstaclePush.PushOut(map, ref wrongOrder, 0);
            Assert.IsFalse(wrongOrder.X == b.X && wrongOrder.Y == b.Y, "team 0 order on the mirror point differs");
        }

        [Test]
        public void MirrorPairing_Rules()
        {
            float tol = MapShape.MirrorTolerance;
            // Polygon: vertex order and start vertex are ignored; per-coordinate tolerance 1.
            MapShape left = Poly(-300f, -40f, -170f, -70f, -130f, 60f, -260f, 90f);
            MapShape right = Poly(130f, 60f, 170f, -70f, 300f, -40f, 260f, 90f);
            MapShape rightRotated = Poly(300f, -40f, 260f, 90f, 130f, 60f, 170f, -70f);
            MapShape rightOff = Poly(130.9f, 60f, 170f, -70.9f, 300f, -40f, 260f, 90f);
            MapShape rightTooFar = Poly(131.5f, 60f, 170f, -70f, 300f, -40f, 260f, 90f);
            Assert.IsTrue(MapShape.IsMirrorPair(left, right, tol));
            Assert.IsTrue(MapShape.IsMirrorPair(right, left, tol), "symmetric relation");
            Assert.IsTrue(MapShape.IsMirrorPair(left, rightRotated, tol), "other start vertex");
            Assert.IsTrue(MapShape.IsMirrorPair(left, rightOff, tol), "within 1 unit");
            Assert.IsFalse(MapShape.IsMirrorPair(left, rightTooFar, tol), "1.5 off");
            Assert.IsFalse(MapShape.IsMirrorPair(left, left, tol), "not self-symmetric");

            // Self-symmetric shapes across X = 0; kind / count mismatch never pairs.
            MapShape square = Poly(-50f, -50f, 50f, -50f, 50f, 50f, -50f, 50f);
            Assert.IsTrue(MapShape.IsMirrorPair(square, square, tol));
            Assert.IsTrue(MapShape.IsMirrorPair(Circle(0f, 10f, 20f), Circle(0f, 10f, 20f), tol));
            Assert.IsFalse(MapShape.IsMirrorPair(Circle(-50f, 0f, 20f), square, tol));
            Assert.IsFalse(MapShape.IsMirrorPair(Circle(-50f, 0f, 20f), Circle(50f, 0f, 21.5f), tol), "radius 1.5 off");

            // Partner involution: [left, square, right, lonely] → 2, 1, 0, 3 (unpaired = itself).
            int[] partners = MapShape.FindMirrorPartners(new[] { left, square, right, Circle(400f, 300f, 10f) }, tol);
            CollectionAssert.AreEqual(new[] { 2, 1, 0, 3 }, partners);
        }

        // ── MapFactory (DTO → SimMap) ─────────────────────────────────────

        [Test]
        public void MapFactory_CreatesSimMapFromDto()
        {
            var data = new MapData
            {
                MapId = "Forest",
                DisplayName = "숲속 공터",
                PrefabAddress = "Maps/Forest",
                Obstacles = new List<MapObstacleData>
                {
                    new MapObstacleData
                    {
                        Shape = MapObstacleData.ShapePolygon,
                        Points = new List<float> { -100f, -100f, 100f, -100f, 100f, 100f, -100f, 100f },
                    },
                    new MapObstacleData
                    {
                        Shape = MapObstacleData.ShapeCircle, Points = new List<float>(), CX = 600f, CY = 300f, Radius = 30f,
                    },
                },
            };

            SimMap map = MapFactory.Create(data, CombatTuning.Default);
            Assert.IsNotNull(map);
            Assert.AreEqual("Forest", map.MapId);
            Assert.IsTrue(map.HasObstacles);
            Assert.AreEqual(2, map.Shapes.Count);
            Assert.AreEqual(MapShapeKind.Polygon, map.Shapes[0].Kind);
            Assert.AreEqual(MapShapeKind.Circle, map.Shapes[1].Kind);
            Assert.AreEqual(44, map.Grid.Width, "2200 / 50");
            Assert.AreEqual(28, map.Grid.Height, "1400 / 50");
            Assert.AreEqual(40f, map.HeroRadius);
            Assert.IsTrue(BlockedAt(map, 25f, 25f), "polygon centre");
            Assert.IsTrue(BlockedAt(map, 125f, 25f), "within R of the polygon edge");
            Assert.IsTrue(BlockedAt(map, 625f, 325f), "circle");
            Assert.IsFalse(BlockedAt(map, -600f, -400f), "open ground");

            Assert.IsNull(MapFactory.Create(null, CombatTuning.Default), "no map → open (null)");
            SimMap empty = MapFactory.Create(new MapData { MapId = "Empty" }, CombatTuning.Default);
            Assert.IsNotNull(empty);
            Assert.IsFalse(empty.HasObstacles, "no obstacles → open map");
            Assert.AreEqual(0, empty.Grid.BlockedCount);
        }

        [Test]
        public void MapFactory_DegenerateTuning_FallsBackToDefaults()
        {
            var degenerate = new CombatTuning(5f, 1.5f, -0.1f, 0.1f, 1f, 200f, 300f, 0.9f,
                arenaHalfX: 0f, arenaHalfY: -5f, navCellSize: 0f, heroRadius: -1f);
            SimMap map = MapFactory.Create(new MapData { MapId = "D" }, degenerate);
            Assert.AreEqual(CombatTuning.DefaultArenaHalfX, map.HalfX);
            Assert.AreEqual(CombatTuning.DefaultArenaHalfY, map.HalfY);
            Assert.AreEqual(CombatTuning.DefaultNavCellSize, map.CellSize);
            Assert.AreEqual(CombatTuning.DefaultHeroRadius, map.HeroRadius);

            var coarse = new CombatTuning(5f, 1.5f, -0.1f, 0.1f, 1f, 200f, 300f, 0.9f, navCellSize: 100f, heroRadius: 0f);
            SimMap c = MapFactory.Create(new MapData { MapId = "C" }, coarse);
            Assert.AreEqual(22, c.Grid.Width);
            Assert.AreEqual(14, c.Grid.Height);
            Assert.AreEqual(0f, c.HeroRadius, "radius 0 is valid (>= 0)");
        }

        [Test]
        public void MapFactory_InvalidObstacle_LenientSkipsStrictFails()
        {
            // §3.1 ✅S5 — one good rock + a zero-radius circle + a concave polygon + an unknown shape.
            var data = new MapData
            {
                MapId = "Bad",
                Obstacles = new List<MapObstacleData>
                {
                    new MapObstacleData { Shape = MapObstacleData.ShapeCircle, Points = new List<float>(), CX = 0f, CY = 0f, Radius = 30f },
                    new MapObstacleData { Shape = MapObstacleData.ShapeCircle, Points = new List<float>(), CX = 200f, CY = 0f, Radius = 0f },
                    new MapObstacleData
                    {
                        Shape = MapObstacleData.ShapePolygon,
                        Points = new List<float> { 0f, 0f, 100f, 0f, 20f, 20f, 0f, 100f },
                    },
                    new MapObstacleData { Shape = "Hexagon", Points = new List<float>() },
                },
            };

            // M1 lenient path: the 3 bad shapes are dropped (Log.Warn each), the good one stays.
            SimMap lenient = MapFactory.Create(data, CombatTuning.Default);
            Assert.IsNotNull(lenient);
            Assert.AreEqual(1, lenient.Shapes.Count);

            // Strict path (M5 map-load failure): false, no map, one error per bad obstacle naming its index.
            Assert.IsFalse(MapFactory.TryCreate(data, CombatTuning.Default, out SimMap strict, out IReadOnlyList<string> errors));
            Assert.IsNull(strict);
            Assert.AreEqual(3, errors.Count);
            StringAssert.Contains("obstacle #1", errors[0]);
            StringAssert.Contains("obstacle #2", errors[1]);
            StringAssert.Contains("obstacle #3", errors[2]);

            // All valid → true + map, empty error list; null data → true + null map (open map).
            data.Obstacles.RemoveRange(1, 3);
            Assert.IsTrue(MapFactory.TryCreate(data, CombatTuning.Default, out SimMap ok, out errors));
            Assert.IsNotNull(ok);
            Assert.AreEqual(1, ok.Shapes.Count);
            Assert.AreEqual(0, errors.Count);
            Assert.IsTrue(MapFactory.TryCreate(null, CombatTuning.Default, out SimMap none, out errors));
            Assert.IsNull(none);
            Assert.AreEqual(0, errors.Count);
        }
    }
}
