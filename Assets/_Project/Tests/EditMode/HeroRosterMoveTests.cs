using System.Collections.Generic;
using System.Linq;
using FantasyManager.Combat;
using FantasyManager.Data;
using NUnit.Framework;
using UnityEngine;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// hero-roster spec §4.12 (R2b) — skill movement: the pure destination function (§4.4), flight / landing in the sim
    /// (§4.7), the boundary + interaction table (§4.8), the two auto rules (§4.5), the validator rules (§4.3) and
    /// determinism / mirror symmetry. Static, role-less fixtures (SkillTestSupport — default Role draws no RNG);
    /// tuning offsets = the CombatTuning defaults (Leap 100, Blink 100), arena 1100 × 700, dt = 1/30.
    /// </summary>
    public class HeroRosterMoveTests
    {
        private const float Off = 100f; // CombatTuning.DefaultLeapLandOffset / DefaultBlinkBehindOffset
        private const float HalfX = CombatTuning.DefaultArenaHalfX;
        private const float HalfY = CombatTuning.DefaultArenaHalfY;

        private static SkillDef Def(int id) => ShippedCatalog().Find(id);

        private static SimVec2 V(float x, float y) => new SimVec2(x, y);

        private static SimVec2 Dest(SkillMoveKind kind, SimVec2 caster, SimVec2 target, int team = 0, SimMap map = null,
            float moveDistance = 400f) =>
            SkillMove.Destination(kind, caster, target, team, moveDistance, Off, Off, HalfX, HalfY, map);

        private static void AssertVec(SimVec2 expected, SimVec2 actual, string msg = null, float tol = 1e-3f)
        {
            Assert.AreEqual(expected.X, actual.X, tol, (msg ?? "") + " X");
            Assert.AreEqual(expected.Y, actual.Y, tol, (msg ?? "") + " Y");
        }

        private static SimMap RockMap() =>
            new SimMap("Rock", HalfX, HalfY, CombatTuning.DefaultNavCellSize, CombatTuning.DefaultHeroRadius,
                new[] { MapGridTests.Circle(0f, 0f, 100f) });

        private static int Applied(SkillRecorder rec, HeroCombatant t, StatusKind kind) =>
            rec.StatusApplied.Count(x => ReferenceEquals(x.target, t) && x.kind == kind);

        // ── §4.4 destination (pure) ──────────────────────────────────────

        [Test]
        public void Destination_OpenMap_ThreeKinds()
        {
            AssertVec(V(400f, 0f), Dest(SkillMoveKind.Leap, V(0f, 0f), V(500f, 0f)), "Leap: target − u × 100");
            AssertVec(V(600f, 0f), Dest(SkillMoveKind.Blink, V(0f, 0f), V(500f, 0f)), "Blink: target + u × 100");
            AssertVec(V(-400f, 0f), Dest(SkillMoveKind.Vault, V(0f, 0f), V(100f, 0f)), "Vault: caster − u × 400");
            AssertVec(V(240f, 320f), Dest(SkillMoveKind.Leap, V(0f, 0f), V(300f, 400f)), "diagonal Leap");
            AssertVec(V(-60f, -80f), Dest(SkillMoveKind.Vault, V(0f, 0f), V(3f, 4f), moveDistance: 100f), "diagonal Vault");
        }

        [Test]
        public void Destination_Leap_WithinLandOffset_StaysInPlace()
        {
            Assert.AreEqual(V(0f, 0f), Dest(SkillMoveKind.Leap, V(0f, 0f), V(100f, 0f)), "exactly the offset = not farther");
            Assert.AreEqual(V(0f, 0f), Dest(SkillMoveKind.Leap, V(0f, 0f), V(60f, 80f)), "distance 100 exactly");
            Assert.AreEqual(V(10f, 20f), Dest(SkillMoveKind.Leap, V(10f, 20f), V(50f, 20f)), "closer than the offset");
            AssertVec(V(0.5f, 0f), Dest(SkillMoveKind.Leap, V(0f, 0f), V(100.5f, 0f)), "just beyond");
        }

        [Test]
        public void Destination_NoDirection_UsesTheEnemySideOfTheCastersTeam()
        {
            SimVec2 p = V(50f, 30f);
            Assert.AreEqual(p, Dest(SkillMoveKind.Leap, p, p, team: 0), "Leap in place");
            AssertVec(V(150f, 30f), Dest(SkillMoveKind.Blink, p, p, team: 0), "team 0 → +X (enemy side)");
            AssertVec(V(-50f, 30f), Dest(SkillMoveKind.Blink, p, p, team: 1), "team 1 → −X");
            AssertVec(V(-350f, 30f), Dest(SkillMoveKind.Vault, p, p, team: 0), "Vault → own side (−X for team 0)");
            AssertVec(V(450f, 30f), Dest(SkillMoveKind.Vault, p, p, team: 1), "Vault → own side (+X for team 1)");
        }

        [Test]
        public void Destination_OutsideTheArena_IsClampedIn()
        {
            AssertVec(V(HalfX, 0f), Dest(SkillMoveKind.Blink, V(900f, 0f), V(1050f, 0f)), "Blink beyond +X");
            AssertVec(V(-HalfX, 300f), Dest(SkillMoveKind.Vault, V(-1000f, 300f), V(-900f, 300f)), "Vault beyond −X");
            AssertVec(V(0f, HalfY), Dest(SkillMoveKind.Blink, V(0f, 500f), V(0f, 650f)), "Blink beyond +Y");
        }

        [Test]
        public void Destination_BlockedCell_SnapsToTheNearestFreeCell_FreePointKept()
        {
            SimMap map = RockMap();
            SimVec2 desired = V(100f, 0f); // Leap (−600,0) → (200,0): 200 − 100 = inside the inflated rock
            Assert.IsTrue(map.Grid.IsBlocked(map.Grid.CellOf(desired, 0)), "precondition: blocked");

            SimVec2 got = Dest(SkillMoveKind.Leap, V(-600f, 0f), V(200f, 0f), map: map);

            Assert.AreEqual(map.Grid.SnapToFree(desired, 0), got);
            Assert.AreNotEqual(desired, got);
            Assert.IsFalse(map.Grid.IsBlocked(map.Grid.CellOf(got, 0)), "landed on a free cell");

            AssertVec(V(-200f, 300f), Dest(SkillMoveKind.Blink, V(-600f, 300f), V(-300f, 300f), map: map), "free point unchanged");
            AssertVec(V(-HalfX, 0f), Dest(SkillMoveKind.Vault, V(-1000f, 0f), V(-900f, 0f), map: map), "clamp first, then free");
        }

        [Test]
        public void Destination_TeamMirror_IsTheXMirror()
        {
            SimMap rock = RockMap();
            var cases = new (SkillMoveKind kind, SimVec2 c, SimVec2 t, SimMap map)[]
            {
                (SkillMoveKind.Leap, V(-600f, 0f), V(200f, 0f), rock),       // snapped
                (SkillMoveKind.Leap, V(-600f, 37f), V(-150f, 211f), rock),
                (SkillMoveKind.Blink, V(-300f, -50f), V(-80f, 10f), rock),
                (SkillMoveKind.Vault, V(-1000f, 0f), V(-900f, 0f), null),     // clamped
                (SkillMoveKind.Vault, V(13f, -7f), V(13f, -7f), null),        // no direction
                (SkillMoveKind.Blink, V(13f, -7f), V(13f, -7f), rock),        // no direction
                (SkillMoveKind.Leap, V(1f, 2f), V(1f, 2f), null),
            };
            foreach (var k in cases)
            {
                SimVec2 r0 = Dest(k.kind, k.c, k.t, team: 0, map: k.map);
                SimVec2 r1 = Dest(k.kind, V(-k.c.X, k.c.Y), V(-k.t.X, k.t.Y), team: 1, map: k.map);
                Assert.AreEqual(-r0.X, r1.X, 0f, $"{k.kind} {k.c.X},{k.c.Y} mirror X");
                Assert.AreEqual(r0.Y, r1.Y, 0f, $"{k.kind} {k.c.X},{k.c.Y} mirror Y");
            }
        }

        // ── §4.7 flight + landing ────────────────────────────────────────

        [Test]
        public void Leap_FliesMoveTicks_Linear_ExactLanding_UntargetableInFlight_ActsTheTickAfter()
        {
            HeroCombatant a = Unit("a", 0, 0f, cooldown: 0.1f);
            HeroCombatant b = Unit("b", 0, -1000f, 500f, range: 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(a, Def(8));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, b, e }, rec);
            int total = Def(8).MoveTicks(Dt);
            Assert.AreEqual(18, total);

            Step(sim, rec); // tick 1 — cast
            Assert.AreEqual(1, rec.Moves.Count);
            var m = rec.Moves[0];
            Assert.AreEqual(SkillMoveKind.Leap, m.kind);
            Assert.AreEqual(V(0f, 0f), m.from);
            AssertVec(V(400f, 0f), m.to);
            Assert.AreEqual(0.6f, m.seconds, 1e-6f);
            Assert.IsTrue(a.IsAirborne);
            Assert.IsFalse(a.IsTargetable);
            Assert.AreSame(b, sim.NearestEnemy(e), "an airborne hero is not an enemy pick");
            Assert.AreEqual(0, rec.Hits.Count, "Leap effects wait for the landing");

            for (int k = 1; k < total; k++)
            {
                Step(sim, rec);
                Assert.IsTrue(a.IsAirborne, "tick " + k);
                AssertVec(V(400f * (k / (float)total), 0f), a.Position, "flight tick " + k);
                Assert.AreEqual(k / (float)total, a.AirborneProgress, 1e-5f);
            }
            Assert.AreEqual(0, rec.Detonations.Count);

            Step(sim, rec); // tick 19 — landing
            Assert.IsFalse(a.IsAirborne);
            Assert.AreEqual(m.to, a.Position, "exactly the destination");
            Assert.AreEqual(0f, a.AirborneProgress);
            Assert.AreEqual(1, rec.Detonations.Count);
            Assert.AreEqual(1 + total, rec.Detonations[0].tick);
            Assert.AreEqual(m.to, rec.Detonations[0].center);
            Assert.AreEqual(1, rec.Hits.Count);
            Assert.AreSame(e, rec.Hits[0].target);
            Assert.AreEqual(0, rec.Started.Count(s => ReferenceEquals(s.attacker, a)), "no other action on the landing tick");
            Assert.AreSame(a, sim.NearestEnemy(e), "targetable again");

            Step(sim, rec); // tick 20
            Assert.AreEqual(1, rec.Started.Count(s => ReferenceEquals(s.attacker, a)), "normal action from the next tick");
            Assert.AreEqual(2 + total, rec.Started.First(s => ReferenceEquals(s.attacker, a)).tick);
        }

        [Test]
        public void Leap_Landing_HitsOnlyEnemiesInRadius_InProcessingOrder_EvadeRuleKept()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant e1 = Unit("e1", 1, 500f, range: 0f);                 // primary (nearest)
            HeroCombatant e2 = Unit("e2", 1, 480f, 150f, range: 0f, evade: 100f); // 170 from the landing point
            HeroCombatant e3 = Unit("e3", 1, 650f, range: 0f);                 // 250 → outside 200
            Equip(a, Def(8));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e1, e2, e3 }, rec);

            Run(sim, rec, 19);

            Assert.AreSame(e1, rec.Casts[0].primary);
            CollectionAssert.AreEqual(new[] { e1, e2 }, rec.Hits.Select(h => h.target).ToArray(), "radius + processing order");
            Assert.IsFalse(rec.Hits[0].result.Evaded);
            Assert.IsTrue(rec.Hits[1].result.Evaded);
            Assert.AreEqual(1, Applied(rec, e1, StatusKind.Slow));
            Assert.AreEqual(0, Applied(rec, e2, StatusKind.Slow), "evaded → remaining parts skipped");
            Assert.AreEqual(0, rec.StatusApplied.Count(x => ReferenceEquals(x.target, e3)));
        }

        // Ranged killer s (faster → processed first) shoots a on tick 1 before a leaps; the shot lands mid-flight.
        private static (CombatSimulation sim, SkillRecorder rec, HeroCombatant a) ShotInFlight(float casterHp, float shotAttack)
        {
            HeroCombatant s = Unit("s", 1, -600f, moveSpeed: 10f, range: 1000f, attack: shotAttack, projectileSpeed: 2000f);
            HeroCombatant a = Unit("a", 0, 0f, maxHp: casterHp);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(a, Def(8));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { s, a, e }, rec);
            return (sim, rec, a);
        }

        [Test]
        public void ProjectileInFlight_StillHits_S3_HitStunDoesNotStopTheFlight()
        {
            var (sim, rec, a) = ShotInFlight(casterHp: 1e9f, shotAttack: 10f);

            Run(sim, rec, 10);
            Assert.AreEqual(1, rec.Resolved.Count(r => ReferenceEquals(r.target, a)), "the basic-attack projectile hit the airborne hero");
            Assert.IsTrue(a.IsAirborne);
            Assert.Greater(a.HitStunRemaining, 0f);

            Run(sim, rec, 9); // through tick 19
            Assert.IsFalse(a.IsAirborne);
            Assert.AreEqual(rec.Moves[0].to, a.Position);
            Assert.AreEqual(1, rec.Detonations.Count);
        }

        [Test]
        public void DeathInFlight_FallsWhereItIs_NoLandingEffect_NoDetonation()
        {
            var (sim, rec, a) = ShotInFlight(casterHp: 100f, shotAttack: 1e6f);

            Run(sim, rec, 30);

            Assert.IsFalse(a.IsAlive);
            Assert.AreEqual(10, rec.Died.Single(d => ReferenceEquals(d.hero, a)).tick, "impact tick");
            Assert.IsFalse(a.IsAirborne, "ClearStatusesOnDeath clears the flight");
            Assert.AreEqual(0f, a.AirborneProgress);
            AssertVec(V(400f * (8f / 18f), 0f), a.Position, "8 flight ticks done (2..9)");
            Assert.AreEqual(0, rec.Detonations.Count);
            Assert.AreEqual(0, rec.Hits.Count);
        }

        [Test]
        public void RoundEndInFlight_NextRoundResetsTheFlight()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(a, Def(8));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e }, rec, roundLength: 0.2f);

            Run(sim, rec, 30);
            Assert.IsTrue(a.IsAirborne, "round ended mid-flight");
            Assert.AreEqual(0, rec.Detonations.Count);
            SimVec2 to = a.AirborneTo;
            Assert.AreNotEqual(to, a.Position, "precondition: still on the way");
            int hits = rec.Hits.Count;

            Sim(new List<HeroCombatant> { a, e }, rec); // next round's ctor
            Assert.AreEqual(to, a.Position, "the move is finished at the destination (§4.8, 2026-12-11)");
            Assert.AreEqual(0, rec.Detonations.Count, "no landing event");
            Assert.AreEqual(hits, rec.Hits.Count, "no landing effect");
            Assert.IsFalse(a.IsAirborne);
            Assert.AreEqual(0, a.AirborneTicksTotal);
            Assert.IsNull(a.AirborneLandSkill);
            Assert.IsNull(a.AirbornePrimary);
            Assert.IsTrue(a.IsTargetable);
        }

        [Test]
        public void Blink_TeleportsBehindTheTarget_ThenStrikesTheSameTick()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(a, Def(10));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e }, rec);

            Step(sim, rec);

            Assert.AreEqual(1, rec.Moves.Count);
            Assert.AreEqual(SkillMoveKind.Blink, rec.Moves[0].kind);
            Assert.AreEqual(0f, rec.Moves[0].seconds);
            AssertVec(V(600f, 0f), rec.Moves[0].to);
            AssertVec(V(600f, 0f), a.Position);
            Assert.IsFalse(a.IsAirborne);
            Assert.AreEqual(1, rec.Hits.Count);
            Assert.AreEqual(1, rec.Hits[0].tick);
            Assert.AreSame(e, rec.Hits[0].target);
        }

        [Test]
        public void Vault_SlowsFirst_ThenFliesAway_NoLandingEffect()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant e = Unit("e", 1, 150f, range: 0f);
            Equip(a, Def(13));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e }, rec);
            int total = Def(13).MoveTicks(Dt);
            Assert.AreEqual(12, total);

            Step(sim, rec);
            Assert.AreEqual(1, Applied(rec, e, StatusKind.Slow), "effect at cast");
            Assert.AreEqual(SkillMoveKind.Vault, rec.Moves[0].kind);
            AssertVec(V(-400f, 0f), rec.Moves[0].to);
            Assert.AreEqual(0.4f, rec.Moves[0].seconds, 1e-6f);
            Assert.IsTrue(a.IsAirborne);

            Run(sim, rec, total);
            Assert.IsFalse(a.IsAirborne);
            Assert.AreEqual(rec.Moves[0].to, a.Position);
            Assert.AreEqual(0, rec.Detonations.Count, "Vault has no landing effect");
            Assert.AreEqual(1, Applied(rec, e, StatusKind.Slow));
        }

        // ── §4.8 interactions ────────────────────────────────────────────

        [Test]
        public void PreserveThresholdCrossedInFlight_RetreatStartsTheTickAfterLanding()
        {
            HeroCombatant a = Unit("a", 0, 0f, maxHp: 1000f);
            HeroCombatant b = Unit("b", 0, -800f, range: 0f); // keeps the retreat cap open
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(a, Def(8));
            var rec = new SkillRecorder();
            CombatSimulation sim = TacticSim(new List<HeroCombatant> { a, b, e },
                new TeamTactics(MoveTactic.None, OpTactic.Preserve), TeamTactics.None, rec);

            Step(sim, rec); // cast
            Assert.IsTrue(a.IsAirborne);
            a.CurrentHp = 100f; // below the Preserve threshold mid-flight

            for (int k = 0; k < 18; k++) // flight ticks 2..19 (19 = landing)
            {
                Step(sim, rec);
                Assert.AreEqual(0f, a.RetreatRemaining, "no Preserve check in flight / on the landing tick, tick " + (k + 2));
            }
            Assert.IsFalse(a.IsAirborne);

            Step(sim, rec); // tick 20
            Assert.Greater(a.RetreatRemaining, 0f, "judged on the tick after landing");
        }

        [Test]
        public void TauntedHero_LeapsAtTheTaunter()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant near = Unit("n", 1, 500f, range: 0f);
            HeroCombatant taunter = Unit("t", 1, 600f, 200f, range: 0f);
            Equip(a, Def(8));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, near, taunter }, rec);
            a.ApplyTaunt(taunter, 100); // after the ctor reset

            Step(sim, rec);

            Assert.AreSame(taunter, rec.Casts[0].primary);
            AssertVec(Dest(SkillMoveKind.Leap, V(0f, 0f), taunter.Position), rec.Moves[0].to);
        }

        [Test]
        public void TauntByAnAirborneHero_PausesDuringTheFlight_ResumesAfter()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(a, Def(8));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e }, rec);
            Step(sim, rec);
            e.ApplyTaunt(a, 1000);

            Assert.IsFalse(e.IsTaunted, "the taunter is airborne");
            Run(sim, rec, 18);
            Assert.IsTrue(e.IsTaunted, "valid again after landing");
        }

        [Test]
        public void WaypointRoute_ResumesAtTheSameWaypointAfterLanding()
        {
            HeroCombatant a = Unit("a", 0, 0f, moveSpeed: 300f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(a, Def(8));
            a.PendingWaypoints = WaypointRules.Normalize(new List<WaypointData> { new WaypointData(400f, 500f) }, null, 0,
                CombatTuning.Default, "a");
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e }, rec);

            Step(sim, rec);
            Assert.AreEqual(1, rec.Casts.Count, "the skill step runs before the route step");
            Assert.IsTrue(a.RouteActive);

            Run(sim, rec, 18); // landing at (400, 0)
            Assert.AreEqual(V(400f, 0f), a.Position);
            Assert.IsTrue(a.RouteActive);
            Assert.AreEqual(0, a.RouteIndex);

            Run(sim, rec, 6);
            Assert.Greater(a.Position.Y, 0f, "walking on toward waypoint ①");
            Assert.AreEqual(400f, a.Position.X, 1e-3f);
            Assert.AreEqual(0, a.RouteIndex);
        }

        // Skill tuning with a configurable post-cast move lock (other values = SkillTestSupport.Tuning).
        private static CombatTuning LockTuning(float moveLock, float leapOffset = Off, float blinkOffset = Off) =>
            new CombatTuning(5f, 1.5f, -0.1f, 0.1f, 1f, 200f, 300f, 0.9f, 0f, 0.5f, 1000f,
                actionMoveLockSeconds: moveLock, leapLandOffset: leapOffset, blinkBehindOffset: blinkOffset);

        private static CombatSimulation TunedSim(List<HeroCombatant> units, CombatTuning tuning, SkillRecorder rec) =>
            new CombatSimulation(units, CombatRng.ForRound(1, 1), Dt, RoundLength, rec, 1f, 1f, tuning);

        [Test]
        public void CastTick_LeapSkipsTheMovementStep_EvenWithoutAMoveLock()
        {
            HeroCombatant a = Unit("a", 0, 0f, moveSpeed: 300f, range: 150f);       // would walk toward e
            HeroCombatant b = Unit("b", 0, 0f, 300f, moveSpeed: 300f, range: 150f); // control: no skill
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(a, Def(8));
            var rec = new SkillRecorder();
            CombatSimulation sim = TunedSim(new List<HeroCombatant> { a, b, e }, LockTuning(0f), rec);

            Step(sim, rec);

            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreEqual(0f, a.MoveLockRemaining, "precondition: no move lock");
            Assert.IsTrue(a.IsAirborne);
            Assert.AreEqual(a.AirborneFrom, a.Position, "no step on the cast tick (§4.7, 2026-12-11)");
            Assert.AreEqual(V(0f, 0f), a.Position);
            Assert.AreNotEqual(V(0f, 300f), b.Position, "control: without a flight the hero walks with lock 0");
        }

        [Test]
        public void MoveLock_LongerThanTheFlight_StillHoldsAfterLanding()
        {
            HeroCombatant a = Unit("a", 0, 0f, moveSpeed: 300f, range: 50f); // landing 100 from e → wants to close in
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(a, Def(8));
            var rec = new SkillRecorder();
            CombatSimulation sim = TunedSim(new List<HeroCombatant> { a, e }, LockTuning(1.0f), rec); // 30-tick lock

            Run(sim, rec, 19); // cast + 18 flight ticks (landing on 19)
            SimVec2 landing = rec.Moves[0].to;
            Assert.AreEqual(landing, a.Position);
            Assert.Greater(a.MoveLockRemaining, 0f, "the cast lock outlives the 0.6 s flight");

            Run(sim, rec, 6); // tick 25
            Assert.AreEqual(landing, a.Position, "movement step still skipped by the leftover lock");

            Run(sim, rec, 10); // tick 35 — lock over
            Assert.AreEqual(0f, a.MoveLockRemaining);
            Assert.Greater(a.Position.X, landing.X, "moves again once the lock runs out");
        }

        [Test]
        public void ReactionLockOnAnAirborneHero_YieldsNoReaction_LockKept_ValidAfterLanding()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            HeroCombatant x = Unit("x", 1, 600f, range: 0f,
                role: new HeroRoleAssignment(PositionBehavior.None, TargetPriority.None, ReactionPattern.Opportunist));
            Equip(a, Def(8));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e, x }, rec);

            Step(sim, rec);
            Assert.IsTrue(a.IsAirborne);
            x.ReactionLockedTarget = a;

            Run(sim, rec, 5);
            Assert.IsNull(HeroRoleEvaluator.GetReactionTarget(x, sim), "no reaction while the locked target flies");
            Assert.AreSame(a, x.ReactionLockedTarget, "the lock is not released");

            Run(sim, rec, 13); // landing on tick 19
            Assert.IsFalse(a.IsAirborne);
            Assert.AreSame(a, HeroRoleEvaluator.GetReactionTarget(x, sim), "valid again after landing");
        }

        [Test]
        public void NoAllySkillApproachDuringTheFlight()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant hurt = Unit("b", 0, -1500f, maxHp: 10000f, currentHp: 1000f, range: 0f); // out of heal range 600
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(a, Def(8), Def(3)); // Leap (genetic slot, cast first) + heal (class slot)
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, hurt, e }, rec);

            Step(sim, rec);
            Assert.IsTrue(a.IsAirborne);
            for (int k = 0; k < 18; k++) // flight + landing tick
            {
                Step(sim, rec);
                Assert.IsNull(a.SkillApproachTarget, "no approach in flight / on the landing tick, tick " + (k + 2));
            }

            Step(sim, rec); // tick 20
            Assert.AreSame(hurt, a.SkillApproachTarget, "control: the approach resumes after landing");
        }

        [Test]
        public void AirborneAlly_IsStillAValidAllySkillTarget()
        {
            HeroCombatant a = Unit("a", 0, 0f, maxHp: 10000f, currentHp: 1000f);
            HeroCombatant h = Unit("h", 0, -100f, range: 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(a, Def(8));
            Equip(h, Def(3));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, h, e }, rec); // a acts first (slot order)

            Step(sim, rec);

            Assert.IsTrue(a.IsAirborne, "a leapt before h's turn");
            Assert.IsTrue(rec.Heals.Any(x => ReferenceEquals(x.target, a) && x.tick == 1), "ally picks keep IsAlive (§4.8)");
        }

        [Test]
        public void NonPositiveOffsets_FallBackToTheDefaults()
        {
            foreach (float bad in new[] { 0f, -5f, float.NaN })
            {
                HeroCombatant a = Unit("a", 0, 0f);
                HeroCombatant e = Unit("e", 1, 500f, range: 0f);
                Equip(a, Def(8));
                var rec = new SkillRecorder();
                Step(TunedSim(new List<HeroCombatant> { a, e }, LockTuning(0.6f, leapOffset: bad, blinkOffset: bad), rec), rec);
                AssertVec(V(400f, 0f), rec.Moves[0].to, $"Leap offset {bad} → default 100");

                HeroCombatant b = Unit("b", 0, 0f);
                HeroCombatant f = Unit("f", 1, 500f, range: 0f);
                Equip(b, Def(10));
                var rec2 = new SkillRecorder();
                Step(TunedSim(new List<HeroCombatant> { b, f }, LockTuning(0.6f, leapOffset: bad, blinkOffset: bad), rec2), rec2);
                AssertVec(V(600f, 0f), rec2.Moves[0].to, $"Blink offset {bad} → default 100");
            }
        }

        // ── §4.5 auto-rule boundaries ────────────────────────────────────

        [Test]
        public void TargetBeyond_StrictlyBeyondAutoParam_AndWithinRange()
        {
            SkillDef leap = Def(8); // Range 700, AutoParam 300
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant e = Unit("e", 1, 300f, range: 0f);
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e });

            a.CurrentTarget = e;
            Assert.IsNull(SkillTargeting.AutoTarget(a, leap, sim), "exactly 300 = no");
            e.Position = V(301f, 0f);
            Assert.AreSame(e, SkillTargeting.AutoTarget(a, leap, sim));
            e.Position = V(700f, 0f);
            Assert.AreSame(e, SkillTargeting.AutoTarget(a, leap, sim), "range boundary inclusive");
            e.Position = V(701f, 0f);
            Assert.IsNull(SkillTargeting.AutoTarget(a, leap, sim), "out of range");

            e.Position = V(500f, 0f);
            e.StartAirborne(V(600f, 0f), 5, null, a);
            Assert.IsNull(SkillTargeting.AutoTarget(a, leap, sim), "airborne target is not targetable");
        }

        [Test]
        public void EnemyWithin_StrictlyCloserThanAutoParam_NearestEnemy()
        {
            SkillDef vault = Def(13); // Range 200, AutoParam 200
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant e = Unit("e", 1, 200f, range: 0f);
            HeroCombatant f = Unit("f", 1, -150f, range: 0f);
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e });
            Assert.IsNull(SkillTargeting.AutoTarget(a, vault, sim), "exactly 200 = no");
            e.Position = V(199f, 0f);
            Assert.AreSame(e, SkillTargeting.AutoTarget(a, vault, sim));

            CombatSimulation sim2 = Sim(new List<HeroCombatant> { a, e, f });
            Assert.AreSame(f, SkillTargeting.AutoTarget(a, vault, sim2), "the nearest enemy");
        }

        // ── Determinism / mirror ─────────────────────────────────────────

        // a Leap, b Blink (team 0) vs c Vault (ranged), d plain (team 1). mirror = teams swapped, X negated, tieFirstTeam 1.
        private static List<float> RunTrace(bool mirror, int seed, SkillRecorder rec = null)
        {
            float sx = mirror ? -1f : 1f;
            int t0 = mirror ? 1 : 0, t1 = 1 - t0;
            HeroCombatant a = Unit("a", t0, -400f * sx, -100f, maxHp: 3000f, attack: 60f, moveSpeed: 100f, range: 150f, cooldown: 1f, evade: 10f, crit: 10f);
            HeroCombatant b = Unit("b", t0, -450f * sx, 150f, maxHp: 2500f, attack: 70f, moveSpeed: 120f, range: 150f, cooldown: 1.2f, evade: 10f, crit: 10f);
            HeroCombatant c = Unit("c", t1, 500f * sx, 50f, maxHp: 2000f, attack: 80f, moveSpeed: 110f, range: 400f, cooldown: 1.5f, evade: 10f, crit: 10f, projectileSpeed: 800f);
            HeroCombatant d = Unit("d", t1, 450f * sx, -200f, maxHp: 3500f, attack: 50f, moveSpeed: 90f, range: 150f, cooldown: 1f, evade: 10f, crit: 10f);
            Equip(a, Def(8));
            Equip(b, Def(10));
            Equip(c, Def(13));
            var units = new List<HeroCombatant> { a, b, c, d };
            var sim = new CombatSimulation(units, CombatRng.ForRound(seed, 1), Dt, RoundLength, rec, 1f, 1f, Tuning(0f),
                TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, mirror ? 1 : 0);

            var trace = new List<float>();
            for (int tick = 0; tick < 900; tick++)
            {
                bool ended = sim.Tick();
                foreach (HeroCombatant h in units)
                {
                    trace.Add(h.Position.X * sx);
                    trace.Add(h.Position.Y);
                    trace.Add(h.CurrentHp);
                    trace.Add(h.AirborneTicksLeft);
                }
                if (ended) break;
            }
            return trace;
        }

        [Test]
        public void MoveSkillMatch_SameSeed_Identical_AndMirrorMatch_IsTheMirror()
        {
            var rec = new SkillRecorder(); // observer only — never changes the sim
            List<float> first = RunTrace(mirror: false, seed: 7, rec);
            List<float> again = RunTrace(mirror: false, seed: 7);
            List<float> mirrored = RunTrace(mirror: true, seed: 7);

            Assert.IsTrue(first.Where((v, i) => i % 4 == 3).Any(v => v > 0f), "precondition: someone actually flew");
            Assert.Greater(rec.Moves.Count(m => m.kind == SkillMoveKind.Leap), 0, "precondition: Leap fired");
            Assert.Greater(rec.Moves.Count(m => m.kind == SkillMoveKind.Blink), 0, "precondition: Blink fired");
            Assert.Greater(rec.Moves.Count(m => m.kind == SkillMoveKind.Vault), 0, "precondition: Vault fired");
            CollectionAssert.AreEqual(first, again, "same seed → identical every tick");
            Assert.AreEqual(first.Count, mirrored.Count, "same length");
            for (int i = 0; i < first.Count; i++)
            {
                Assert.AreEqual(first[i], mirrored[i], 0f, $"mirror mismatch at entry {i}");
            }
        }

        [Test]
        public void SkillWithoutMovement_NeverFlies()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant e = Unit("e", 1, 300f, range: 0f);
            Equip(a, Def(1));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e }, rec);

            Run(sim, rec, 5);

            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreEqual(0, rec.Moves.Count);
            Assert.IsFalse(a.IsAirborne);
        }

        // ── §4.3 validator ───────────────────────────────────────────────

        private static SkillData Copy(SkillData r) => JsonUtility.FromJson<SkillData>(JsonUtility.ToJson(r));

        private static List<DataIssue> Validate(List<SkillData> rows) => SkillDataValidator.Validate(rows, null, null);

        private static string Dump(List<DataIssue> issues) =>
            string.Join("\n", issues.Select(i => (i.IsError ? "E " : "W ") + i.Message));

        // A copy of shipped row <paramref name="from"/> under a free Id (its BaseSkillId Error is unrelated to the checks).
        private static SkillData Variant(List<SkillData> rows, int from, int id)
        {
            SkillData r = Copy(rows.First(x => x.Id == from));
            r.Id = id;
            r.BaseSkillId = id;
            return r;
        }

        private static bool Has(List<DataIssue> issues, bool error, int id, params string[] parts) =>
            issues.Any(i => i.IsError == error && i.Message.Contains($"Id={id} ") && parts.All(p => i.Message.Contains(p)));

        [Test]
        public void Validator_ShippedMoveRows_AreClean()
        {
            List<DataIssue> issues = Validate(ShippedRows().ToList());
            foreach (int id in new[] { 8, 10, 13, 108, 110, 113 })
            {
                Assert.IsFalse(issues.Any(i => i.Message.Contains($"Id={id} ")), $"shipped move row {id} has an issue\n" + Dump(issues));
            }
            Assert.AreEqual(0, issues.Count(i => i.IsError), Dump(issues));
        }

        [Test]
        public void Validator_TargetBeyond_RequiresExplicitRange()
        {
            List<SkillData> rows = ShippedRows().ToList();
            SkillData zero = Variant(rows, 10, 71); zero.Range = 0f;
            SkillData negative = Variant(rows, 10, 72); negative.Range = -1f; negative.AutoParam = -5f;
            rows.Add(zero); rows.Add(negative);

            List<DataIssue> issues = Validate(rows);
            string dump = Dump(issues);

            Assert.IsTrue(Has(issues, true, 71, "TargetBeyond requires explicit Range > 0"), dump);
            Assert.IsTrue(Has(issues, true, 72, "TargetBeyond requires explicit Range > 0"), dump);
            Assert.IsFalse(Has(issues, true, 71, "never fires"), "the AutoParam rule applies only when Range > 0\n" + dump);
            Assert.IsFalse(Has(issues, true, 72, "never fires"), dump);
        }

        [Test]
        public void Validator_Leap_RequiresACasterCentredRadius()
        {
            List<SkillData> rows = ShippedRows().ToList();
            SkillData noRadius = Variant(rows, 8, 73); noRadius.Radius = 0f;
            SkillData targetCentred = Variant(rows, 8, 74); targetCentred.RadiusCenter = "Target";
            SkillData blinkNoRadius = Variant(rows, 10, 75); // Blink: Radius 0 / Target centre is fine
            rows.Add(noRadius); rows.Add(targetCentred); rows.Add(blinkNoRadius);

            List<DataIssue> issues = Validate(rows);
            string dump = Dump(issues);

            Assert.IsTrue(Has(issues, true, 73, "MoveKind=Leap requires Radius > 0 and RadiusCenter=Caster"), dump);
            Assert.IsTrue(Has(issues, true, 74, "MoveKind=Leap requires Radius > 0 and RadiusCenter=Caster"), dump);
            Assert.IsFalse(issues.Any(i => i.Message.Contains("Id=75 ") && i.Message.Contains("RadiusCenter")), dump);
        }

        [Test]
        public void Validator_MoveRules()
        {
            List<SkillData> rows = ShippedRows().ToList();

            SkillData unknown = Variant(rows, 8, 60); unknown.MoveKind = "Jump";
            SkillData projectile = Variant(rows, 8, 61); projectile.Delivery = "Projectile";
            SkillData ally = Variant(rows, 10, 62); ally.TargetSide = "Ally";
            SkillData leapNoTime = Variant(rows, 8, 63); leapNoTime.MoveSeconds = 0f;
            SkillData vaultNoTime = Variant(rows, 13, 64); vaultNoTime.MoveSeconds = -1f;
            SkillData blinkTime = Variant(rows, 10, 65); blinkTime.MoveSeconds = 0.5f;
            SkillData vaultNoDist = Variant(rows, 13, 66); vaultNoDist.MoveDistance = 0f;
            SkillData leapDist = Variant(rows, 8, 67); leapDist.MoveDistance = 50f;
            SkillData beyond = Variant(rows, 10, 68); beyond.AutoParam = 600f; // = Range
            SkillData within = Variant(rows, 13, 69); within.AutoParam = 0f;
            rows.AddRange(new[] { unknown, projectile, ally, leapNoTime, vaultNoTime, blinkTime, vaultNoDist, leapDist, beyond, within });
            rows.First(r => r.Id == 110).MoveKind = "Leap"; // enhanced ≠ original (Blink)

            List<DataIssue> issues = Validate(rows);
            string dump = Dump(issues);

            Assert.IsTrue(Has(issues, true, 60, "unknown MoveKind 'Jump'"), dump);
            Assert.IsTrue(Has(issues, true, 61, "requires Delivery=Instant"), dump);
            Assert.IsTrue(Has(issues, true, 62, "requires TargetSide=Enemy"), dump);
            Assert.IsTrue(Has(issues, true, 63, "MoveKind=Leap", "MoveSeconds", "must be > 0"), dump);
            Assert.IsTrue(Has(issues, true, 64, "MoveKind=Vault", "MoveSeconds", "must be > 0"), dump);
            Assert.IsTrue(Has(issues, false, 65, "MoveKind=Blink", "MoveSeconds", "ignored"), dump);
            Assert.IsTrue(Has(issues, true, 66, "MoveKind=Vault", "MoveDistance", "must be > 0"), dump);
            Assert.IsTrue(Has(issues, false, 67, "MoveKind=Leap", "MoveDistance", "ignored"), dump);
            Assert.IsTrue(Has(issues, true, 68, "TargetBeyond", "never fires"), dump);
            Assert.IsTrue(Has(issues, true, 69, "EnemyWithin", "must be > 0"), dump);
            Assert.IsTrue(Has(issues, true, 110, "differs from its original Id=10"), dump);

            Assert.IsFalse(issues.Any(i => i.Message.Contains("Id=8 ") || i.Message.Contains("Id=13 ")
                || i.Message.Contains("Id=108 ") || i.Message.Contains("Id=113 ")), "untouched shipped rows stay clean\n" + dump);
        }

        [Test]
        public void Validator_EmptyMoveKind_IsNone_AndEmptyDeliveryCountsAsInstant()
        {
            List<SkillData> rows = ShippedRows().ToList();
            SkillData blink = Variant(rows, 10, 70);
            blink.Delivery = "";
            blink.MoveKind = "blink"; // case-insensitive
            rows.Add(blink);

            List<DataIssue> issues = Validate(rows);

            Assert.IsFalse(issues.Any(i => i.Message.Contains("Id=70 ") && (i.Message.Contains("Move") || i.Message.Contains("Delivery"))),
                Dump(issues));
            Assert.IsFalse(issues.Any(i => i.Message.Contains("Id=1 ") && i.Message.Contains("Move")), "empty MoveKind = None");
        }
    }
}
