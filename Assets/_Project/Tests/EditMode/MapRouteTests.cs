using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FantasyManager.Combat;
using FantasyManager.Data;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// map-terrain §11 (M4a) — waypoint routes: data deep copy, WaypointRules.Normalize (§4.3) and the sim route rules
    /// (§4.1/§4.2/§14): arrival → normal AI from the next tick, not cancelled by hits, attacks while moving, paused by
    /// the move lock, cleared next round, cancelled by a Preserve retreat, obstacle detour, mirror symmetry.
    /// </summary>
    public class MapRouteTests
    {
        private const float Dt = 1f / 30f;
        private const float RoundLength = 60f;

        private static CombatSimulation Sim(List<HeroCombatant> heroes, SimMap map = null, TeamTactics? team0 = null,
            int seed = 1) =>
            new CombatSimulation(heroes, CombatRng.ForRound(seed, 1), Dt, RoundLength, null, 1f, 1f, CombatTuning.Default,
                team0 ?? TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, 0, map);

        private static List<WaypointData> Wp(params float[] xy)
        {
            var list = new List<WaypointData>();
            for (int k = 0; k + 1 < xy.Length; k += 2) list.Add(new WaypointData(xy[k], xy[k + 1]));
            return list;
        }

        private static void SetRoute(HeroCombatant c, SimMap map, params float[] xy) =>
            c.PendingWaypoints = WaypointRules.Normalize(Wp(xy), map, c.TeamId, CombatTuning.Default, c.HeroId);

        // Route walker: huge HP, attack range 10 (never attacks unless told otherwise).
        private static HeroCombatant Walker(string id, int team, SimVec2 pos, float moveSpeed = 150f, float range = 10f,
            PositionBehavior role = PositionBehavior.Advance) =>
            CombatAiTestSupport.Combatant(id, team, pos,
                CombatAiTestSupport.Stats(maxHp: 100000f, attack: 10f, defense: 0f, moveSpeed: moveSpeed, attackRange: range),
                role: CombatAiTestSupport.Role(role), slots: Array.Empty<TacticSlot>());

        // Stationary enemy (speed 0). range 10 = never attacks a walker that keeps its distance.
        private static HeroCombatant Dummy(string id, int team, SimVec2 pos, float range = 10f, float attack = 10f) =>
            CombatAiTestSupport.Combatant(id, team, pos,
                CombatAiTestSupport.Stats(maxHp: 100000f, attack: attack, defense: 0f, moveSpeed: 0f, attackRange: range),
                role: CombatAiTestSupport.Role(PositionBehavior.Roam), slots: Array.Empty<TacticSlot>());

        private static readonly float ArriveSqr = CombatTuning.DefaultRouteArriveRadius * CombatTuning.DefaultRouteArriveRadius;

        // ── Data (§2.3) ───────────────────────────────────────────────────

        [Test]
        public void LineupEntry_DeepCopy_CopiesWaypoints()
        {
            var entry = new LineupEntryData { HeroId = "h", Waypoints = Wp(10f, 20f, 30f, 40f) };
            LineupEntryData copy = entry.DeepCopy();

            Assert.AreNotSame(entry.Waypoints, copy.Waypoints);
            Assert.AreEqual(2, copy.Waypoints.Count);
            for (int k = 0; k < 2; k++)
            {
                Assert.AreNotSame(entry.Waypoints[k], copy.Waypoints[k]);
                Assert.AreEqual(entry.Waypoints[k].X, copy.Waypoints[k].X);
                Assert.AreEqual(entry.Waypoints[k].Y, copy.Waypoints[k].Y);
            }

            copy.Waypoints[0].X = 999f;
            copy.Waypoints.Clear();
            Assert.AreEqual(2, entry.Waypoints.Count, "original list untouched");
            Assert.AreEqual(10f, entry.Waypoints[0].X, "original point untouched");

            // Old save: null → an empty (non-null) list. Deck-level copy goes through the entry copy.
            var old = new LineupEntryData { HeroId = "o", Waypoints = null };
            Assert.IsNotNull(old.DeepCopy().Waypoints);
            Assert.AreEqual(0, old.DeepCopy().Waypoints.Count);

            var deck = new DeckPresetData { InUse = true, Heroes = new List<LineupEntryData> { entry } };
            DeckPresetData deckCopy = deck.DeepCopy();
            Assert.AreNotSame(entry.Waypoints, deckCopy.Heroes[0].Waypoints);
            Assert.AreEqual(2, deckCopy.Heroes[0].Waypoints.Count);
        }

        // ── Waypoint_Normalize (§4.3) ─────────────────────────────────────

        private static SimMap RockMap() =>
            new SimMap("Rock", CombatTuning.DefaultArenaHalfX, CombatTuning.DefaultArenaHalfY,
                CombatTuning.DefaultNavCellSize, CombatTuning.DefaultHeroRadius,
                new[] { MapGridTests.Circle(0f, 0f, 100f) });

        [Test]
        public void Waypoint_Normalize()
        {
            CombatTuning t = CombatTuning.Default;

            Assert.AreEqual(0, WaypointRules.Normalize(null, null, 0, t).Count, "null = no route (old save)");
            Assert.AreEqual(0, WaypointRules.Normalize(Wp(), null, 0, t).Count, "empty = no route");

            // NaN / infinite dropped (Warn), the rest kept in order.
            LogAssert.Expect(LogType.Warning, new Regex("NaN"));
            LogAssert.Expect(LogType.Warning, new Regex("NaN"));
            RoutePoints r = WaypointRules.Normalize(Wp(float.NaN, 0f, 100f, 100f, 0f, float.PositiveInfinity), null, 0, t);
            Assert.AreEqual(1, r.Count);
            Assert.AreEqual(new SimVec2(100f, 100f), r[0]);

            // 3 points → the first 2 (Warn).
            LogAssert.Expect(LogType.Warning, new Regex("only the first 2"));
            r = WaypointRules.Normalize(Wp(1f, 2f, 3f, 4f, 5f, 6f), null, 0, t);
            Assert.AreEqual(2, r.Count);
            Assert.AreEqual(new SimVec2(1f, 2f), r[0]);
            Assert.AreEqual(new SimVec2(3f, 4f), r[1]);

            // NaN dropped FIRST, then the first 2 of the rest (no count warning: 2 valid).
            LogAssert.Expect(LogType.Warning, new Regex("NaN"));
            r = WaypointRules.Normalize(Wp(float.NaN, 1f, 3f, 4f, 5f, 6f), null, 0, t);
            Assert.AreEqual(2, r.Count);
            Assert.AreEqual(new SimVec2(3f, 4f), r[0]);
            Assert.AreEqual(new SimVec2(5f, 6f), r[1]);

            // Out of the arena → clamped (open map: steps 1–2 only).
            r = WaypointRules.Normalize(Wp(5000f, -5000f, -1100f, 700f), null, 0, t);
            Assert.AreEqual(new SimVec2(CombatTuning.DefaultArenaHalfX, -CombatTuning.DefaultArenaHalfY), r[0]);
            Assert.AreEqual(new SimVec2(-1100f, 700f), r[1], "exactly on the boundary = unchanged");

            // Open map (0 obstacles) = no snap even where a rock would be.
            var open = new SimMap("Open", CombatTuning.DefaultArenaHalfX, CombatTuning.DefaultArenaHalfY,
                CombatTuning.DefaultNavCellSize, CombatTuning.DefaultHeroRadius, null);
            Assert.AreEqual(new SimVec2(10f, 5f), WaypointRules.Normalize(Wp(10f, 5f), open, 0, t)[0]);

            // Blocked cell → the NearestFree cell centre (team order); a free point is kept as is.
            SimMap map = RockMap();
            var raw = new SimVec2(10f, 5f);
            Assert.IsTrue(map.Grid.IsBlocked(map.Grid.CellOf(raw, 0)), "precondition: inside the rock");
            SimVec2 snapped0 = WaypointRules.Normalize(Wp(raw.X, raw.Y), map, 0, t)[0];
            Assert.AreNotEqual(raw, snapped0);
            Assert.AreEqual(map.Grid.SnapToFree(raw, 0), snapped0);
            Assert.IsFalse(map.Grid.IsBlocked(map.Grid.CellOf(snapped0, 0)), "snapped onto a free cell");
            Assert.AreEqual(new SimVec2(-500f, 300f), WaypointRules.Normalize(Wp(-500f, 300f), map, 0, t)[0]);

            // Mirror: team 1 with the mirrored raw point → the mirrored cell centre.
            SimVec2 snapped1 = WaypointRules.Normalize(Wp(-raw.X, raw.Y), map, 1, t)[0];
            Assert.AreEqual(-snapped0.X, snapped1.X, "team 1 mirror X");
            Assert.AreEqual(snapped0.Y, snapped1.Y, "team 1 mirror Y");

            // Out of the arena AND clamped onto an obstacle map: clamp first, then the (free) boundary point stays.
            Assert.AreEqual(new SimVec2(-CombatTuning.DefaultArenaHalfX, 0f),
                WaypointRules.Normalize(Wp(-3000f, 0f), map, 0, t)[0]);

            // Draft write-back helper.
            var dest = Wp(9f, 9f, 9f, 9f, 9f, 9f);
            WaypointRules.WriteTo(WaypointRules.Normalize(Wp(1f, 2f), null, 0, t), dest);
            Assert.AreEqual(1, dest.Count);
            Assert.AreEqual(1f, dest[0].X);
            Assert.AreEqual(2f, dest[0].Y);
        }

        // ── Waypoint_InflatedRimSnapsToCellCentre (§4.3 step 3, J1) ───────

        // A point inside the inflated rock whose own cell is FREE (the cell centre is outside every inflated shape, but
        // the rim of the cell reaches inside). Found by scanning, with the precondition asserted by the caller.
        private static SimVec2 FindFreeCellRimPoint(SimMap map)
        {
            NavGrid grid = map.Grid;
            for (float y = -300f; y <= 300f; y += 3f)
            {
                for (float x = -300f; x <= 300f; x += 3f)
                {
                    var c = new SimVec2(x, y);
                    SimVec2 probe = c;
                    if (!ObstaclePush.PushOut(map, ref probe, 0)) continue;   // not inside the inflated shape
                    int cell = grid.CellOf(c, 0);
                    if (grid.IsBlocked(cell)) continue;                       // want a FREE cell
                    if (grid.CellCenter(cell).Equals(c)) continue;            // snapping must visibly move the point
                    return c;
                }
            }
            Assert.Fail("no free-cell point inside the inflated rock found (scan window too small?)");
            return default;
        }

        [Test]
        public void Waypoint_InflatedRimSnapsToCellCentre()
        {
            CombatTuning t = CombatTuning.Default;
            SimMap map = RockMap();
            NavGrid grid = map.Grid;

            // (a) free cell, inside the inflated rock → its own cell centre (NOT NearestFree, NOT unchanged).
            SimVec2 p = FindFreeCellRimPoint(map);
            SimVec2 probe = p;
            Assert.IsTrue(ObstaclePush.PushOut(map, ref probe, 0), "precondition: inside the inflated rock");
            int cell = grid.CellOf(p, 0);
            Assert.IsFalse(grid.IsBlocked(cell), "precondition: own cell is free");

            SimVec2 snapped = WaypointRules.Normalize(Wp(p.X, p.Y), map, 0, t)[0];
            Assert.AreEqual(grid.CellCenter(cell), snapped, "own cell centre");
            Assert.AreNotEqual(p, snapped);
            SimVec2 again = snapped;
            Assert.IsFalse(ObstaclePush.PushOut(map, ref again, 0), "a free cell centre is outside every inflated shape");

            // (b) outside every inflated shape → unchanged (a point that is not on a cell centre).
            var outside = new SimVec2(-503f, 307f);
            SimVec2 outProbe = outside;
            Assert.IsFalse(ObstaclePush.PushOut(map, ref outProbe, 0), "precondition: outside the inflated rock");
            Assert.AreEqual(outside, WaypointRules.Normalize(Wp(outside.X, outside.Y), map, 0, t)[0]);

            // (c) mirror (the rock is X-symmetric): team 1 with the X-mirrored raw point → the X-mirrored result.
            SimVec2 snapped1 = WaypointRules.Normalize(Wp(-p.X, p.Y), map, 1, t)[0];
            Assert.AreEqual(-snapped.X, snapped1.X, "team 1 mirror X");
            Assert.AreEqual(snapped.Y, snapped1.Y, "team 1 mirror Y");

            // (d) a hero routed to the rim point arrives (the snapped point is reachable) within the round.
            HeroCombatant runner = Walker("runner", 0, new SimVec2(-600f, 0f));
            HeroCombatant enemy = Dummy("enemy", 1, new SimVec2(1000f, 600f));
            SetRoute(runner, map, p.X, p.Y);
            Assert.AreEqual(snapped, runner.PendingWaypoints[0]);
            CombatSimulation sim = Sim(new List<HeroCombatant> { runner, enemy }, map);
            Assert.IsTrue(runner.RouteActive);

            int guard = 0;
            int maxTicks = (int)(RoundLength / Dt);
            while (runner.RouteActive && guard < maxTicks)
            {
                Assert.IsFalse(sim.Tick());
                guard++;
            }
            Assert.IsFalse(runner.RouteActive, "route finished (arrived) within the round");
            Assert.LessOrEqual(SimVec2.SqrDistance(runner.Position, snapped), ArriveSqr);
        }

        // ── Route_ArrivesThenNormalAi ─────────────────────────────────────

        [Test]
        public void Route_ArrivesThenNormalAi()
        {
            HeroCombatant runner = Walker("runner", 0, new SimVec2(-600f, 0f));
            HeroCombatant enemy = Dummy("enemy", 1, new SimVec2(600f, 0f));
            var w1 = new SimVec2(-600f, 300f);
            var w2 = new SimVec2(-300f, 300f);
            SetRoute(runner, null, w1.X, w1.Y, w2.X, w2.Y);
            Assert.AreEqual(2, runner.PendingWaypoints.Count);

            CombatSimulation sim = Sim(new List<HeroCombatant> { runner, enemy });
            Assert.IsTrue(runner.RouteActive, "ctor: Pending → route");
            Assert.AreEqual(0, runner.RouteIndex);
            Assert.AreEqual(2, runner.RouteCount);
            Assert.AreEqual(0, runner.PendingWaypoints.Count, "ctor clears Pending");

            float step = runner.EffectiveMoveSpeed * Dt;
            SimVec2 start = runner.Position;
            Assert.IsFalse(sim.Tick());
            Assert.AreEqual(SimVec2.MoveTowards(start, w1, step), runner.Position, "heads for ①, not the enemy");

            bool sawIndex1 = false;
            int guard = 0;
            while (runner.RouteActive)
            {
                SimVec2 before = runner.Position;
                int indexBefore = runner.RouteIndex;
                SimVec2 goal = runner.RoutePoint(indexBefore);
                Assert.IsFalse(sim.Tick());
                Assert.Less(++guard, 1000, "route never finished");

                Assert.AreEqual(SimVec2.MoveTowards(before, goal, step), runner.Position, "route move toward the current point");
                bool arrived = SimVec2.SqrDistance(runner.Position, goal) <= ArriveSqr;
                Assert.AreEqual(arrived ? indexBefore + 1 : indexBefore, runner.RouteIndex, "index advances only on arrival");
                if (runner.RouteIndex == 1) sawIndex1 = true;
            }

            Assert.IsTrue(sawIndex1, "① reached before ②");
            Assert.AreEqual(2, runner.RouteIndex);
            Assert.LessOrEqual(SimVec2.SqrDistance(runner.Position, w2), ArriveSqr, "finished within the arrive radius of ②");

            // The arrival tick's leftover step was discarded; the NEXT tick is the role movement (Advance → the enemy).
            SimVec2 atFinish = runner.Position;
            Assert.IsFalse(sim.Tick());
            Assert.AreEqual(SimVec2.MoveTowards(atFinish, enemy.Position, step), runner.Position, "normal AI from the next tick");
            Assert.IsFalse(runner.RouteActive);
        }

        // ── Route_NotCancelledByHit ───────────────────────────────────────

        [Test]
        public void Route_NotCancelledByHit()
        {
            HeroCombatant runner = Walker("runner", 0, new SimVec2(-600f, 0f));
            HeroCombatant shooter = Dummy("shooter", 1, new SimVec2(-450f, 100f), range: 250f); // in range at once
            var w1 = new SimVec2(-600f, 650f);
            SetRoute(runner, null, w1.X, w1.Y);
            CombatSimulation sim = Sim(new List<HeroCombatant> { runner, shooter });

            bool sawHitWhileRouted = false;
            for (int t = 0; t < 1000 && runner.RouteActive; t++)
            {
                Assert.IsFalse(sim.Tick());
                if (runner.LastAttackedBy == shooter && runner.HitStunRemaining > 0f)
                {
                    Assert.IsTrue(runner.RouteActive || SimVec2.SqrDistance(runner.Position, w1) <= ArriveSqr,
                        "a hit never cancels the route");
                    if (runner.RouteActive) sawHitWhileRouted = true;
                }
            }

            Assert.IsTrue(sawHitWhileRouted, "precondition: hit (stunned) while on the route");
            Assert.Less(runner.CurrentHp, runner.Stats.MaxHp);
            Assert.IsFalse(runner.RouteActive);
            Assert.AreEqual(1, runner.RouteIndex, "finished by arriving, not cancelled");
            Assert.LessOrEqual(SimVec2.SqrDistance(runner.Position, w1), ArriveSqr);
        }

        // ── Route_AttacksWhileMoving / Route_MoveLockPauses ───────────────

        [Test]
        public void Route_AttacksWhileMoving()
        {
            HeroCombatant runner = Walker("runner", 0, new SimVec2(-600f, 0f), range: 200f);
            HeroCombatant target = Dummy("target", 1, new SimVec2(-450f, 0f));            // range 10 — never hits back
            SetRoute(runner, null, -600f, 650f);
            CombatSimulation sim = Sim(new List<HeroCombatant> { runner, target });

            bool hitWhileRouted = false;
            for (int t = 0; t < 300 && runner.RouteActive && !hitWhileRouted; t++)
            {
                Assert.IsFalse(sim.Tick());
                if (target.CurrentHp < target.Stats.MaxHp && runner.RouteActive) hitWhileRouted = true;
            }
            Assert.IsTrue(hitWhileRouted, "attacked an in-range enemy while the route was active");
        }

        [Test]
        public void Route_MoveLockPauses()
        {
            HeroCombatant runner = Walker("runner", 0, new SimVec2(-600f, 0f), range: 200f);
            HeroCombatant target = Dummy("target", 1, new SimVec2(-450f, 0f));
            SetRoute(runner, null, -600f, 650f);
            CombatSimulation sim = Sim(new List<HeroCombatant> { runner, target });

            SimVec2 start = runner.Position;
            Assert.IsFalse(sim.Tick());
            Assert.Greater(runner.MoveLockRemaining, 0f, "precondition: attacked on tick 1 → move lock");
            Assert.AreEqual(start, runner.Position, "the attack tick's lock already skips the route move");

            int locked = 0, moved = 0;
            for (int t = 0; t < 120 && runner.RouteActive; t++)
            {
                SimVec2 before = runner.Position;
                Assert.IsFalse(sim.Tick());
                // MoveLockRemaining after the tick = the value stage 6 saw (TickTimers runs first, an attack sets it
                // before stage 6). The target never attacks, so there is no hit stun.
                Assert.AreEqual(0f, runner.HitStunRemaining);
                if (runner.MoveLockRemaining > 0f)
                {
                    Assert.AreEqual(before, runner.Position, $"tick {t}: locked → route paused");
                    locked++;
                }
                else if (!before.Equals(runner.Position))
                {
                    moved++;
                }
            }
            Assert.Greater(locked, 0, "saw locked ticks");
            Assert.Greater(moved, 0, "the route resumes once the lock runs out");
            Assert.IsTrue(runner.RouteActive || runner.RouteIndex == 1);
        }

        // ── Route_ClearedNextRound ────────────────────────────────────────

        [Test]
        public void Route_ClearedNextRound()
        {
            HeroCombatant runner = Walker("runner", 0, new SimVec2(-600f, 0f));
            HeroCombatant enemy = Dummy("enemy", 1, new SimVec2(600f, 0f));
            var heroes = new List<HeroCombatant> { runner, enemy };
            SetRoute(runner, null, -600f, 650f, -300f, 650f);

            CombatSimulation r1 = Sim(heroes);
            for (int t = 0; t < 10; t++) Assert.IsFalse(r1.Tick());
            Assert.IsTrue(runner.RouteActive, "round 1 still on the route");

            // Round 2: Pending NOT refilled → no route (the old route does not carry over).
            CombatSimulation r2 = Sim(heroes, seed: 2);
            Assert.IsFalse(runner.RouteActive);
            Assert.AreEqual(0, runner.RouteCount);
            SimVec2 before = runner.Position;
            Assert.IsFalse(r2.Tick());
            Assert.AreEqual(SimVec2.MoveTowards(before, enemy.Position, runner.EffectiveMoveSpeed * Dt), runner.Position,
                "round 2 = normal AI");

            // Round 3: refilled → a route again.
            SetRoute(runner, null, -600f, -600f);
            Sim(heroes, seed: 3);
            Assert.IsTrue(runner.RouteActive);
            Assert.AreEqual(1, runner.RouteCount);
            Assert.AreEqual(0, runner.PendingWaypoints.Count);
        }

        // ── Route_CancelledByRetreat ──────────────────────────────────────

        [Test]
        public void Route_CancelledByRetreat()
        {
            HeroCombatant runner = Walker("runner", 0, new SimVec2(-600f, 0f));
            HeroCombatant enemy = Dummy("enemy", 1, new SimVec2(600f, 0f));
            var heroes = new List<HeroCombatant> { runner };
            // Enough healthy teammates for the simultaneous-retreat cap (§5.1) — far away, no waypoints.
            int fillers = Math.Max(1, TeamTacticTuning.Default.PreserveMinEngaged);
            for (int k = 0; k < fillers; k++)
                heroes.Add(Walker("filler" + k, 0, new SimVec2(-1000f, -600f + 100f * k), moveSpeed: 0f));
            heroes.Add(enemy);

            SetRoute(runner, null, -600f, 650f, -300f, 650f);
            CombatSimulation sim = Sim(heroes, team0: new TeamTactics(MoveTactic.None, OpTactic.Preserve));
            for (int t = 0; t < 10; t++) Assert.IsFalse(sim.Tick());
            Assert.IsTrue(runner.RouteActive, "precondition: on the route");

            // Drop below the Preserve threshold between ticks → the retreat starts at the runner's next turn.
            runner.CurrentHp = runner.Stats.MaxHp * TeamTacticTuning.Default.PreserveHpFrac * 0.5f;
            Assert.IsFalse(sim.Tick());
            Assert.Greater(runner.RetreatRemaining, 0f, "retreat started this tick");
            Assert.IsFalse(runner.RouteActive, "cancelled at the retreat start tick");
            Assert.AreEqual(0, runner.RouteCount, "remaining points dropped");

            int guard = 0;
            while (runner.RetreatRemaining > 0f)
            {
                Assert.IsFalse(sim.Tick());
                Assert.IsFalse(runner.RouteActive, "never resumes during the retreat");
                Assert.Less(++guard, 1000);
            }

            // Retreat over → normal AI from the next tick (Advance toward the enemy), not the old route.
            SimVec2 before = runner.Position;
            Assert.IsFalse(sim.Tick());
            Assert.IsFalse(runner.RouteActive);
            Assert.AreEqual(SimVec2.MoveTowards(before, enemy.Position, runner.EffectiveMoveSpeed * Dt), runner.Position,
                "normal AI after the retreat");
        }

        // ── Obstacle map: the route goes around (Pending normalized with the map) ──

        private const float WallHalfW = 20f;
        private const float WallHalfH = 300f;

        private static SimMap WallMap() =>
            new SimMap("Wall", CombatTuning.DefaultArenaHalfX, CombatTuning.DefaultArenaHalfY,
                CombatTuning.DefaultNavCellSize, CombatTuning.DefaultHeroRadius,
                new[] { MapGridTests.Poly(-WallHalfW, -WallHalfH, WallHalfW, -WallHalfH, WallHalfW, WallHalfH, -WallHalfW, WallHalfH) });

        private static float DistanceToWall(SimVec2 p)
        {
            float ax = Math.Abs(p.X) - WallHalfW, ay = Math.Abs(p.Y) - WallHalfH;
            if (ax <= 0f && ay <= 0f) return Math.Max(ax, ay);
            float ox = Math.Max(ax, 0f), oy = Math.Max(ay, 0f);
            return (float)Math.Sqrt(ox * ox + oy * oy);
        }

        [Test]
        public void Route_ObstacleMap_GoesAround()
        {
            SimMap map = WallMap();
            HeroCombatant runner = Walker("runner", 0, new SimVec2(-400f, 0f));
            HeroCombatant enemy = Dummy("enemy", 1, new SimVec2(1000f, 600f));
            var goal = new SimVec2(400f, 0f); // straight line crosses the wall
            SetRoute(runner, map, goal.X, goal.Y);
            Assert.AreEqual(goal, runner.PendingWaypoints[0], "free point → unchanged by Normalize");

            CombatSimulation sim = Sim(new List<HeroCombatant> { runner, enemy }, map);
            Assert.IsTrue(runner.RouteActive);

            int guard = 0;
            while (runner.RouteActive)
            {
                Assert.IsFalse(sim.Tick());
                Assert.Less(++guard, 1000, "route never finished");
                Assert.GreaterOrEqual(DistanceToWall(runner.Position), map.HeroRadius - 0.01f,
                    $"tick {guard}: inside the inflated wall at ({runner.Position.X},{runner.Position.Y})");
            }
            Assert.LessOrEqual(SimVec2.SqrDistance(runner.Position, goal), ArriveSqr, "arrived behind the wall");
            Assert.Greater(runner.Path.SearchCount, 0, "the blocked line made it search (route uses the path follower)");

            // A waypoint inside the wall is snapped off it at Normalize time (Pending already holds the free point).
            HeroCombatant other = Walker("other", 0, new SimVec2(-400f, 0f));
            SetRoute(other, map, 0f, 0f);
            Assert.IsFalse(map.Grid.IsBlocked(map.Grid.CellOf(other.PendingWaypoints[0], 0)));
        }

        // ── Route_Symmetric ───────────────────────────────────────────────

        private static SimMap SymmetricMap() =>
            new SimMap("Sym", CombatTuning.DefaultArenaHalfX, CombatTuning.DefaultArenaHalfY,
                CombatTuning.DefaultNavCellSize, CombatTuning.DefaultHeroRadius,
                new[]
                {
                    MapGridTests.Circle(-250f, 200f, 60f),
                    MapGridTests.Circle(250f, 200f, 60f),
                    MapGridTests.Circle(0f, -200f, 80f),
                });

        // Mirrored placement + mirrored raw waypoints on an X-symmetric map → the two heroes' route phases are exact
        // mirrors (bit-for-bit), tick by tick, and end on the same tick. One pair per sim: the heroes never interact on
        // the route (range 10, ≥ 200 apart), so each move depends on its own position + route only; after the routes
        // the processing order (team 0 first) legitimately breaks the mirror, so only the route phase is compared.
        [TestCase(-600f, 200f, -100f, 200f, -300f, -500f, false, TestName = "Route_Symmetric(detour around side rocks)")]
        [TestCase(-600f, -400f, -30f, -190f, -500f, 500f, true, TestName = "Route_Symmetric(① snapped off centre rock)")]
        public void Route_Symmetric(float sx, float sy, float w1x, float w1y, float w2x, float w2y, bool expectSnap)
        {
            SimMap map = SymmetricMap();
            HeroCombatant a = Walker("A", 0, new SimVec2(sx, sy));
            HeroCombatant b = Walker("B", 1, new SimVec2(-sx, sy));
            SetRoute(a, map, w1x, w1y, w2x, w2y);
            SetRoute(b, map, -w1x, w1y, -w2x, w2y);

            Assert.AreEqual(expectSnap, !a.PendingWaypoints[0].Equals(new SimVec2(w1x, w1y)), "precondition: ① snap");
            AssertMirror(a.PendingWaypoints[0], b.PendingWaypoints[0], "normalized ①");
            AssertMirror(a.PendingWaypoints[1], b.PendingWaypoints[1], "normalized ②");

            CombatSimulation sim = Sim(new List<HeroCombatant> { a, b }, map);

            int guard = 0;
            while (a.RouteActive || b.RouteActive)
            {
                Assert.IsFalse(sim.Tick());
                Assert.Less(++guard, 2000, "routes never finished");
                AssertMirror(a.Position, b.Position, $"tick {guard}");
                Assert.AreEqual(a.RouteActive, b.RouteActive, $"tick {guard} active");
                Assert.AreEqual(a.RouteIndex, b.RouteIndex, $"tick {guard} index");
            }
            Assert.AreEqual(a.Path.SearchCount, b.Path.SearchCount, "same number of searches");
            if (!expectSnap) Assert.Greater(a.Path.SearchCount, 0, "precondition: the side rock forced a detour");
        }

        private static void AssertMirror(SimVec2 left, SimVec2 right, string what)
        {
            Assert.AreEqual(BitConverter.SingleToInt32Bits(-left.X), BitConverter.SingleToInt32Bits(right.X), $"{what}: X mirror");
            Assert.AreEqual(BitConverter.SingleToInt32Bits(left.Y), BitConverter.SingleToInt32Bits(right.Y), $"{what}: Y equal");
        }
    }
}
