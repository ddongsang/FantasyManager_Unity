using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// map-terrain §11 (M1, sim integration): no map / an obstacle-free map / a far-away obstacle replay the melee
    /// golden bit-for-bit (§3.1 — open maps skip all path code; a clear straight line is exactly MoveTowards), and a
    /// hero walks around a wall to reach its target without ever ending a tick inside the inflated wall.
    /// </summary>
    public class MapSimTests
    {
        private static string RunGolden(int seed, SimMap map, out CombatSimulation sim)
        {
            List<HeroCombatant> combatants = MeleeGoldenTests.Build();
            // = the back-compat ctor MeleeGoldenTests uses (it chains to exactly these defaults), plus the map.
            sim = new CombatSimulation(combatants, CombatRng.ForRound(seed, 1), MeleeGoldenTests.TickInterval,
                MeleeGoldenTests.RoundLength, null, MeleeGoldenTests.Team0HoldMul, MeleeGoldenTests.Team1HoldMul,
                CombatTuning.Default, TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, 0, map);
            RoundResult result = sim.RunToEnd();
            return MeleeGoldenTests.FingerprintOf(combatants, result);
        }

        [TestCase(77, MeleeGoldenTests.Expected77)]
        [TestCase(1234, MeleeGoldenTests.Expected1234)]
        public void OpenMap_BitIdentical(int seed, string expected)
        {
            Assert.AreEqual(expected, RunGolden(seed, null, out _), "map == null");

            var open = new SimMap("Open", CombatTuning.DefaultArenaHalfX, CombatTuning.DefaultArenaHalfY,
                CombatTuning.DefaultNavCellSize, CombatTuning.DefaultHeroRadius, null);
            Assert.IsFalse(open.HasObstacles);
            Assert.AreEqual(expected, RunGolden(seed, open, out _), "map with 0 obstacles");
            Assert.AreEqual(0, open.Pathfinder.SearchCount);
        }

        [TestCase(77, MeleeGoldenTests.Expected77)]
        [TestCase(1234, MeleeGoldenTests.Expected1234)]
        public void FarObstacle_StraightMovesBitIdentical(int seed, string expected)
        {
            // A pebble in the far top-left corner — the fight never comes near it, so every move is a clear straight
            // line (= MoveTowards) and no hero is ever pushed: same bits as the open sim, and A* never runs.
            var far = new SimMap("Far", CombatTuning.DefaultArenaHalfX, CombatTuning.DefaultArenaHalfY,
                CombatTuning.DefaultNavCellSize, CombatTuning.DefaultHeroRadius,
                new[] { MapGridTests.Circle(-1080f, 680f, 5f) });
            Assert.IsTrue(far.HasObstacles);
            Assert.Greater(far.Grid.BlockedCount, 0);

            Assert.AreEqual(expected, RunGolden(seed, far, out _));
            Assert.AreEqual(0, far.Pathfinder.SearchCount);
        }

        // ── End-to-end: around a wall ─────────────────────────────────────

        private const float WallHalfW = 20f;
        private const float WallHalfH = 300f;

        private static SimMap WallMap() =>
            new SimMap("Wall", CombatTuning.DefaultArenaHalfX, CombatTuning.DefaultArenaHalfY,
                CombatTuning.DefaultNavCellSize, CombatTuning.DefaultHeroRadius,
                new[] { MapGridTests.Poly(-WallHalfW, -WallHalfH, WallHalfW, -WallHalfH, WallHalfW, WallHalfH, -WallHalfW, WallHalfH) });

        // Signed distance from p to the (un-inflated) wall rectangle; negative inside.
        private static float DistanceToWall(SimVec2 p)
        {
            float ax = Math.Abs(p.X) - WallHalfW, ay = Math.Abs(p.Y) - WallHalfH;
            if (ax <= 0f && ay <= 0f) return Math.Max(ax, ay);
            float ox = Math.Max(ax, 0f), oy = Math.Max(ay, 0f);
            return (float)Math.Sqrt(ox * ox + oy * oy);
        }

        private static List<HeroCombatant> WallScenario(out HeroCombatant runner, out HeroCombatant target)
        {
            // Advance melee runner (range 150) vs a stationary target (speed 0) behind the wall — the straight line
            // is blocked, and over the wall the distance (≥ 460) is never inside the attack range.
            runner = CombatAiTestSupport.Combatant("runner", 0, new SimVec2(-400f, 0f),
                CombatAiTestSupport.Stats(maxHp: 100000f, attack: 1f, defense: 0f, moveSpeed: 150f, attackRange: 150f),
                role: CombatAiTestSupport.Role(PositionBehavior.Advance), slots: Array.Empty<TacticSlot>());
            target = CombatAiTestSupport.Combatant("target", 1, new SimVec2(400f, 0f),
                CombatAiTestSupport.Stats(maxHp: 100000f, attack: 1f, defense: 0f, moveSpeed: 0f, attackRange: 150f),
                role: CombatAiTestSupport.Role(PositionBehavior.Roam), slots: Array.Empty<TacticSlot>());
            return new List<HeroCombatant> { runner, target };
        }

        [Test]
        public void Sim_WalksAroundWall_NeverInsideObstacle()
        {
            SimMap map = WallMap();
            List<HeroCombatant> heroes = WallScenario(out HeroCombatant runner, out HeroCombatant target);
            var sim = new CombatSimulation(heroes, CombatRng.ForRound(5, 1), 1f / 30f, 60f, null, 1f, 1f,
                CombatTuning.Default, TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, 0, map);

            float rangeSqr = runner.Stats.AttackRange * runner.Stats.AttackRange;
            int reachedTick = -1;
            for (int t = 0; t < 900 && !sim.Tick(); t++)
            {
                float d = DistanceToWall(runner.Position);
                Assert.GreaterOrEqual(d, map.HeroRadius - 0.01f,
                    $"tick {t}: runner inside the inflated wall at ({runner.Position.X},{runner.Position.Y})");

                if (SimVec2.SqrDistance(runner.Position, target.Position) <= rangeSqr)
                {
                    reachedTick = t;
                    break;
                }
            }

            Assert.GreaterOrEqual(reachedTick, 0, "runner never reached the target around the wall");
            Assert.Greater(map.Pathfinder.SearchCount, 0, "the blocked line made it search");
        }

        [Test]
        public void Sim_WithWall_Deterministic()
        {
            string Run()
            {
                SimMap map = WallMap();
                List<HeroCombatant> heroes = WallScenario(out HeroCombatant runner, out _);
                var sim = new CombatSimulation(heroes, CombatRng.ForRound(9, 1), 1f / 30f, 60f, null, 1f, 1f,
                    CombatTuning.Default, TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, 0, map);
                var trace = new System.Text.StringBuilder();
                for (int t = 0; t < 300 && !sim.Tick(); t++)
                {
                    if (t % 10 == 0)
                    {
                        trace.Append(BitConverter.SingleToInt32Bits(runner.Position.X)).Append(',')
                            .Append(BitConverter.SingleToInt32Bits(runner.Position.Y)).Append(';');
                    }
                }
                return trace.ToString();
            }

            Assert.AreEqual(Run(), Run());
        }

        // ── §3.1 — map extents must equal the sim arena ───────────────────

        [Test]
        public void Sim_MapExtentsMismatch_Throws()
        {
            var smaller = new SimMap("Small", 1000f, CombatTuning.DefaultArenaHalfY, CombatTuning.DefaultNavCellSize,
                CombatTuning.DefaultHeroRadius, null);
            List<HeroCombatant> heroes = WallScenario(out _, out _);
            Assert.Throws<ArgumentException>(() => new CombatSimulation(heroes, CombatRng.ForRound(1, 1), 1f / 30f, 60f,
                null, 1f, 1f, CombatTuning.Default, TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, 0, smaller));

            var taller = new SimMap("Tall", CombatTuning.DefaultArenaHalfX, 800f, CombatTuning.DefaultNavCellSize,
                CombatTuning.DefaultHeroRadius, new[] { MapGridTests.Circle(0f, 0f, 10f) });
            Assert.Throws<ArgumentException>(() => new CombatSimulation(heroes, CombatRng.ForRound(1, 1), 1f / 30f, 60f,
                null, 1f, 1f, CombatTuning.Default, TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, 0, taller));
        }

        // ── SimMap_SharedAcrossRounds (§3.1) ──────────────────────────────

        // Runner (Advance) from (−400, startY) toward a stationary target behind the wall; position bits every 10 ticks
        // + final HP. Fresh heroes per call, the given map.
        private static string RunWallTrace(SimMap map, float startY, int seed)
        {
            List<HeroCombatant> heroes = WallScenario(out HeroCombatant runner, out HeroCombatant target);
            runner.Position = new SimVec2(-400f, startY);
            var sim = new CombatSimulation(heroes, CombatRng.ForRound(seed, 1), 1f / 30f, 60f, null, 1f, 1f,
                CombatTuning.Default, TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, 0, map);
            var trace = new System.Text.StringBuilder();
            for (int t = 0; t < 400 && !sim.Tick(); t++)
            {
                if (t % 10 == 0)
                {
                    trace.Append(BitConverter.SingleToInt32Bits(runner.Position.X)).Append(',')
                        .Append(BitConverter.SingleToInt32Bits(runner.Position.Y)).Append(';');
                }
            }
            trace.Append("hp=").Append(BitConverter.SingleToInt32Bits(runner.CurrentHp)).Append(',')
                .Append(BitConverter.SingleToInt32Bits(target.CurrentHp));
            return trace.ToString();
        }

        [Test]
        public void SimMap_SharedAcrossRounds()
        {
            string alone1 = RunWallTrace(WallMap(), 0f, 5);
            string alone2 = RunWallTrace(WallMap(), 250f, 9);
            Assert.AreNotEqual(alone1, alone2, "precondition: the two runs differ");

            SimMap shared = WallMap();
            Assert.AreEqual(alone1, RunWallTrace(shared, 0f, 5), "first sim on the shared map");
            Assert.AreEqual(alone2, RunWallTrace(shared, 250f, 9), "second sim on the same map instance");
            Assert.AreEqual(alone1, RunWallTrace(shared, 0f, 5), "and again");
        }

        // Real match flow: the SAME HeroCombatant objects run round 1 then round 2 (new CombatSimulation each round,
        // ctor → ResetRoundAiState → PathFollower.ResetRound). sharedMap = true → both rounds on one SimMap (followers
        // reused + reset); false → a fresh SimMap per round (fresh followers via EnsurePath). Round 1 stops mid-path
        // so the follower carries stale corners into round 2.
        private static string RunTwoRounds(bool sharedMap)
        {
            List<HeroCombatant> heroes = WallScenario(out HeroCombatant runner, out HeroCombatant target);
            SimMap m1 = WallMap();
            SimMap m2 = sharedMap ? m1 : WallMap();
            var trace = new System.Text.StringBuilder();

            var r1 = new CombatSimulation(heroes, CombatRng.ForRound(7, 1), 1f / 30f, 60f, null, 1f, 1f,
                CombatTuning.Default, TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, 0, m1);
            for (int t = 0; t < 60 && !r1.Tick(); t++) // ~300 units: still on the first leg, wall still in the way
            {
                trace.Append(BitConverter.SingleToInt32Bits(runner.Position.X)).Append(',')
                    .Append(BitConverter.SingleToInt32Bits(runner.Position.Y)).Append(';');
            }
            Assert.IsTrue(runner.Path.HasPath, "precondition: round 1 ends with a stored path");
            trace.Append('|');

            var r2 = new CombatSimulation(heroes, CombatRng.ForRound(7, 2), 1f / 30f, 60f, null, 1f, 1f,
                CombatTuning.Default, TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, 0, m2);
            for (int t = 0; t < 250 && !r2.Tick(); t++)
            {
                trace.Append(BitConverter.SingleToInt32Bits(runner.Position.X)).Append(',')
                    .Append(BitConverter.SingleToInt32Bits(runner.Position.Y)).Append(';');
            }
            trace.Append("hp=").Append(BitConverter.SingleToInt32Bits(runner.CurrentHp)).Append(',')
                .Append(BitConverter.SingleToInt32Bits(target.CurrentHp));
            return trace.ToString();
        }

        [Test]
        public void SimMap_SharedAcrossRounds_SameHeroes()
        {
            Assert.AreEqual(RunTwoRounds(sharedMap: false), RunTwoRounds(sharedMap: true),
                "a reused + ResetRound follower on the shared map = a fresh follower on a fresh map");
        }

        // ── Dirty from non-path moves (§3.5 ③ / §3.8) ─────────────────────

        // Far pebble → a map WITH obstacles whose terrain never touches the test; x = 0 is a cell boundary (cell 50).
        private static SimMap PebbleMap() =>
            new SimMap("Pebble", CombatTuning.DefaultArenaHalfX, CombatTuning.DefaultArenaHalfY,
                CombatTuning.DefaultNavCellSize, CombatTuning.DefaultHeroRadius,
                new[] { MapGridTests.Circle(-1080f, 680f, 5f) });

        private static HeroCombatant Kiter(SimVec2 pos) =>
            CombatAiTestSupport.Combatant("kiter", 0, pos,
                CombatAiTestSupport.Stats(maxHp: 1000f, moveSpeed: 100f, attackRange: 200f),
                role: CombatAiTestSupport.Role(PositionBehavior.Retreat), slots: Array.Empty<TacticSlot>());

        private static HeroCombatant Pest(SimVec2 pos) =>
            CombatAiTestSupport.Combatant("pest", 1, pos,
                CombatAiTestSupport.Stats(maxHp: 1000f, attack: 1f, moveSpeed: 0f, attackRange: 10f),
                role: CombatAiTestSupport.Role(PositionBehavior.Roam), slots: Array.Empty<TacticSlot>());

        [Test]
        public void PathFollower_DirtyFromBackpedal()
        {
            // Retreat role, enemy 50 away (< holdDist 200 × hysteresis 0.9) → HoldAtDistance backs off with
            // MoveAwayFrom (step 100/30 × 0.6 = 2). Called through the public movement facade (no attack in between).
            SimMap map = PebbleMap();

            HeroCombatant crossing = Kiter(new SimVec2(0.5f, 0f));   // cell 22 → x −1.5 = cell 21
            HeroCombatant enemy = Pest(new SimVec2(50.5f, 0f));
            var sim = new CombatSimulation(new List<HeroCombatant> { crossing, enemy }, CombatRng.ForRound(1, 1),
                1f / 30f, 60f, null, 1f, 1f, CombatTuning.Default, TeamTactics.None, TeamTactics.None,
                TeamTacticTuning.Default, 0, map);
            Assert.IsFalse(crossing.Path.Dirty);
            HeroAi.ApplyMovement(crossing, enemy, sim, 1f / 30f, map);
            Assert.IsTrue(crossing.IsBackpedaling, "precondition: backed off");
            Assert.Less(crossing.Position.X, 0f, "crossed x = 0");
            Assert.IsTrue(crossing.Path.Dirty, "backpedal changed the cell → Dirty");

            HeroCombatant inside = Kiter(new SimVec2(25f, 0f));      // stays in cell 22
            HeroCombatant enemy2 = Pest(new SimVec2(75f, 0f));
            var sim2 = new CombatSimulation(new List<HeroCombatant> { inside, enemy2 }, CombatRng.ForRound(1, 1),
                1f / 30f, 60f, null, 1f, 1f, CombatTuning.Default, TeamTactics.None, TeamTactics.None,
                TeamTacticTuning.Default, 0, map);
            HeroAi.ApplyMovement(inside, enemy2, sim2, 1f / 30f, map);
            Assert.IsTrue(inside.IsBackpedaling);
            Assert.IsFalse(inside.Path.Dirty, "same cell → not Dirty");
        }

        [Test]
        public void PathFollower_DirtyFromRetreatTurn()
        {
            // Preserve team, the hero already retreating at its turn → RetreatTurn moves it straight away from the
            // nearest enemy (100/30 ≈ 3.3) across x = 0 → Dirty after the tick (no path move follows in that tick).
            SimMap map = PebbleMap();
            HeroCombatant hero = Kiter(new SimVec2(0.5f, 0f));
            HeroCombatant enemy = Pest(new SimVec2(50.5f, 0f));
            var preserve = new TeamTactics(MoveTactic.ForcedMarch, OpTactic.Preserve);
            var sim = new CombatSimulation(new List<HeroCombatant> { hero, enemy }, CombatRng.ForRound(1, 1),
                1f / 30f, 60f, null, 1f, 1f, CombatTuning.Default, preserve, TeamTactics.None,
                TeamTacticTuning.Default, 0, map);
            hero.RetreatRemaining = 1f; // after the ctor (its round reset clears the retreat state)

            Assert.IsFalse(hero.Path.Dirty);
            Assert.IsFalse(sim.Tick());
            Assert.Less(hero.Position.X, 0f, "retreated across x = 0");
            Assert.IsTrue(hero.Path.Dirty, "retreat changed the cell → Dirty");
        }

        // ── Path_GoalClampedOnObstacleMap (§3.5 ✅S4) ─────────────────────

        [Test]
        public void Path_GoalClampedOnObstacleMap()
        {
            var start = new SimVec2(-600f, 600f);
            var outside = new SimVec2(-300f, 900f);                        // beyond HalfY 700 (a flank point, say)
            var clamped = new SimVec2(-300f, CombatTuning.DefaultArenaHalfY);

            // Obstacle map: tested and walked toward the clamped point.
            SimMap map = WallMap();
            Assert.AreEqual(clamped, map.ClampToArena(outside));
            HeroCombatant c = CombatAiTestSupport.Combatant("w", 0, start, CombatAiTestSupport.Stats());
            var f = new PathFollower(map);
            f.Step(c, outside, 10f);
            Assert.AreEqual(SimVec2.MoveTowards(start, clamped, 10f), c.Position, "first step aims at the clamped goal");
            for (int t = 0; t < 100; t++) f.Step(c, outside, 10f);
            Assert.AreEqual(clamped, c.Position, "arrives exactly at the clamped goal (no boundary slide)");
            Assert.AreEqual(0, f.SearchCount, "clear line → no A*");

            // Open map (no obstacles): the clamp step is skipped — v1 MoveTowards toward the raw point.
            var open = new SimMap("Open", CombatTuning.DefaultArenaHalfX, CombatTuning.DefaultArenaHalfY,
                CombatTuning.DefaultNavCellSize, CombatTuning.DefaultHeroRadius, null);
            HeroCombatant o = CombatAiTestSupport.Combatant("o", 0, start, CombatAiTestSupport.Stats());
            new PathFollower(open).Step(o, outside, 10f);
            Assert.AreEqual(SimVec2.MoveTowards(start, outside, 10f), o.Position, "open map: raw goal");
        }

        // ── PathFollower_RepathTriggers (§3.5) ────────────────────────────

        [Test]
        public void PathFollower_RepathTriggers()
        {
            SimMap map = WallMap();                                // inflated wall x −60..60, y −340..340
            HeroCombatant c = CombatAiTestSupport.Combatant("w", 0, new SimVec2(-400f, 0f), CombatAiTestSupport.Stats());
            var f = new PathFollower(map);
            var goal = new SimVec2(400f, 0f);                      // behind the wall → the line is blocked

            f.Step(c, goal, 5f);
            Assert.AreEqual(1, f.SearchCount, "② the round's first move searches");
            Assert.IsTrue(f.HasPath);
            f.Step(c, goal, 5f);
            Assert.AreEqual(1, f.SearchCount, "no trigger → cached path");

            f.Step(c, new SimVec2(410f, 0f), 5f);                   // same cell (i 30)
            Assert.AreEqual(1, f.SearchCount, "goal moved inside its cell → no search");
            var goal2 = new SimVec2(460f, 0f);                     // cell i 31
            f.Step(c, goal2, 5f);
            Assert.AreEqual(2, f.SearchCount, "① goal cell changed");

            f.Dirty = true;                                        // what a push-out / backpedal / retreat cell change sets
            f.Step(c, goal2, 5f);
            Assert.AreEqual(3, f.SearchCount, "③ Dirty");
            Assert.IsFalse(f.Dirty, "consumed by the search");
            f.Step(c, goal2, 5f);
            Assert.AreEqual(3, f.SearchCount);

            f.ResetRound();
            f.Step(c, goal2, 5f);
            Assert.AreEqual(4, f.SearchCount, "② next round's first move");

            // Several corners in one tick: a huge step runs every corner and stops exactly on the goal.
            HeroCombatant d = CombatAiTestSupport.Combatant("d", 0, new SimVec2(-400f, 0f), CombatAiTestSupport.Stats());
            var g = new PathFollower(map);
            g.Step(d, goal, 1f);
            Assert.GreaterOrEqual(g.CornerCount, 2, "around the wall = at least two corners");
            g.Step(d, goal, 5000f);
            Assert.AreEqual(goal, d.Position, "all corners in one Step");
            Assert.AreEqual(g.CornerCount - 1, g.CornerIndex, "on the last corner");
            Assert.AreEqual(1, g.SearchCount, "one search for the whole walk");

            // ④ A straight tick drops the stored corners: blocked goal → search; a visible goal → straight (no search,
            // HasPath false); the SAME blocked goal again (same cached goal cell, not Dirty) → searches afresh.
            HeroCombatant e = CombatAiTestSupport.Combatant("e", 0, new SimVec2(-400f, 0f), CombatAiTestSupport.Stats());
            var h = new PathFollower(map);
            h.Step(e, goal, 5f);
            Assert.AreEqual(1, h.SearchCount);
            Assert.IsTrue(h.HasPath);
            h.Step(e, new SimVec2(-600f, 0f), 5f);                 // behind the hero, clear line
            Assert.AreEqual(1, h.SearchCount, "straight move: no search");
            Assert.IsFalse(h.HasPath, "④ corners dropped");
            Assert.IsFalse(h.Dirty);
            h.Step(e, goal, 5f);
            Assert.AreEqual(2, h.SearchCount, "④ next blocked tick searches although the goal cell is unchanged");
        }

        [Test]
        public void PathFollower_DirtyFromSimPushOut_Researches()
        {
            // The runner starts within R of the wall's left face (x −30, inflated face x −60): tick 1 searches (first
            // move), walks 5 units, then the sim's push-out moves it to x ≈ −60 — a different cell → Dirty. Tick 2 has
            // the same goal cell and a cached path, so only Dirty can make it search again.
            SimMap map = WallMap();
            List<HeroCombatant> heroes = WallScenario(out HeroCombatant runner, out _);
            runner.Position = new SimVec2(-30f, 0f);
            var sim = new CombatSimulation(heroes, CombatRng.ForRound(3, 1), 1f / 30f, 60f, null, 1f, 1f,
                CombatTuning.Default, TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, 0, map);

            Assert.IsFalse(sim.Tick());
            Assert.AreEqual(1, runner.Path.SearchCount, "tick 1: first move");
            Assert.LessOrEqual(DistanceToWall(runner.Position), map.HeroRadius + 0.01f, "pushed onto the inflated face");
            Assert.GreaterOrEqual(DistanceToWall(runner.Position), map.HeroRadius - 0.01f);
            Assert.IsTrue(runner.Path.Dirty, "push-out changed the cell → Dirty");

            Assert.IsFalse(sim.Tick());
            Assert.AreEqual(2, runner.Path.SearchCount, "tick 2: re-searched because of Dirty");
            Assert.IsFalse(runner.Path.Dirty);
        }
    }
}
