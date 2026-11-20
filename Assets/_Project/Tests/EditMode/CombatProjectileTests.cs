using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-projectile §9 — sim projectiles: flight-tick math, damage at the impact tick, fizzle,
    /// dead attacker, round-end discard (time / wipe / ForceEnd), same-tick Seq order, the RNG
    /// draw-at-launch contract, determinism and target AI-state timing.
    ///
    /// Fixtures are static (MoveSpeed 0) and role-less: default Role → no BehaviorEvaluator
    /// candidate → no WeightedPick draw, so CombatMath.ComputeAttackResult is the ONLY RNG consumer
    /// (the RNG-contract test replays it). Processing order with equal MoveSpeed = HeroId ascending.
    /// Expected flight ticks come from CombatSimulation.ComputeFlightTicks (shared arithmetic) and
    /// are additionally pinned to hand values chosen well away from integer boundaries.
    /// </summary>
    public class CombatProjectileTests
    {
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;

        private static HeroCombatant Unit(string id, int team, SimVec2 pos, float maxHp = 1000f, float attack = 50f,
            float range = 1000f, float cooldown = 1000f, float projectileSpeed = 0f, float evade = 0f, float crit = 0f,
            float moveSpeed = 0f)
        {
            var stats = new CombatStats(maxHp, attack, 0f, moveSpeed, range, evade, crit, 1.5f, cooldown, projectileSpeed);
            return new HeroCombatant
            {
                HeroId = id, TeamId = team, ClassId = "Test", DisplayName = id,
                Stats = stats, CurrentHp = maxHp, Position = pos,
            };
        }

        private sealed class Recorder : ISimObserver
        {
            public readonly List<(HeroCombatant attacker, HeroCombatant target, float flight)> Started = new();
            public readonly List<(HeroCombatant attacker, HeroCombatant target, AttackResult result)> Resolved = new();
            public readonly List<HeroCombatant> Died = new();

            public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds) =>
                Started.Add((attacker, target, flightSeconds));

            public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result) =>
                Resolved.Add((attacker, target, result));

            public void OnHeroDied(HeroCombatant hero) => Died.Add(hero);

            public int ResolvedBy(HeroCombatant attacker)
            {
                int n = 0;
                foreach (var r in Resolved) if (ReferenceEquals(r.attacker, attacker)) n++;
                return n;
            }
        }

        // ── flight-tick math (§3.3) ─────────────────────────────────────

        [Test]
        public void ComputeFlightTicks_CeilsAndFloorsAtOne()
        {
            // tickInterval 0.5 × speed 100 = exactly 50 units/tick (exact floats).
            Assert.AreEqual(3, CombatSimulation.ComputeFlightTicks(120f, 100f, 0.5f), "2.4 → ceil 3");
            Assert.AreEqual(2, CombatSimulation.ComputeFlightTicks(100f, 100f, 0.5f), "exactly 2.0 stays 2");
            Assert.AreEqual(1, CombatSimulation.ComputeFlightTicks(10f, 100f, 0.5f), "0.2 → ceil 1");
            Assert.AreEqual(1, CombatSimulation.ComputeFlightTicks(0f, 100f, 0.5f), "0 distance → min 1");

            // 30 Hz, shipped-like speeds.
            Assert.AreEqual(10, CombatSimulation.ComputeFlightTicks(310f, 1000f, TickInterval), "9.3 → 10");
            Assert.AreEqual(12, CombatSimulation.ComputeFlightTicks(560f, 1400f, TickInterval), "spec §8 example 1");
            Assert.AreEqual(15, CombatSimulation.ComputeFlightTicks(700f, 1400f, TickInterval), "Archer max range (§2)");
            Assert.AreEqual(24, CombatSimulation.ComputeFlightTicks(800f, 1000f, TickInterval), "Mage max range (§2)");
        }

        // Archer (0,0) speed 1000 → target (310,0): 10 flight ticks. One shot (cooldown 1000).
        private static (CombatSimulation sim, HeroCombatant archer, HeroCombatant target, Recorder obs) SingleShot(
            float roundLength = RoundLength)
        {
            HeroCombatant archer = Unit("a", 0, new SimVec2(0f, 0f), projectileSpeed: 1000f);
            HeroCombatant target = Unit("t", 1, new SimVec2(310f, 0f), range: 0f); // never attacks back
            var obs = new Recorder();
            var sim = new CombatSimulation(new List<HeroCombatant> { archer, target }, CombatRng.ForRound(11, 1),
                TickInterval, roundLength, obs);
            return (sim, archer, target, obs);
        }

        [Test]
        public void Ranged_Started_FlightSecondsIsFlightTicksTimesDt()
        {
            var (sim, archer, target, obs) = SingleShot();
            int flightTicks = CombatSimulation.ComputeFlightTicks(310f, 1000f, TickInterval);
            Assert.AreEqual(10, flightTicks);

            sim.Tick();

            Assert.AreEqual(1, obs.Started.Count);
            Assert.AreSame(archer, obs.Started[0].attacker);
            Assert.AreSame(target, obs.Started[0].target);
            Assert.AreEqual(flightTicks * TickInterval, obs.Started[0].flight);
            Assert.AreEqual(0, obs.Resolved.Count, "nothing lands on the launch tick");
            Assert.AreEqual(1, sim.InFlightCount);
        }

        [Test]
        public void Ranged_HpUnchangedUntilImpactTick_ThenReduced()
        {
            var (sim, _, target, obs) = SingleShot();
            int impactTick = 1 + CombatSimulation.ComputeFlightTicks(310f, 1000f, TickInterval); // launched on tick 1

            for (int tick = 1; tick < impactTick; tick++)
            {
                sim.Tick();
                Assert.AreEqual(1000f, target.CurrentHp, $"tick {tick}: still in flight");
                Assert.AreEqual(0, obs.Resolved.Count);
            }

            sim.Tick(); // impact tick
            Assert.Less(target.CurrentHp, 1000f);
            Assert.AreEqual(1, obs.Resolved.Count);
            Assert.AreEqual(1000f - obs.Resolved[0].result.Damage, target.CurrentHp, 1e-4f);
            Assert.AreEqual(0, sim.InFlightCount);
        }

        // Q2 — target-side AI state is written at the impact tick, not at launch.
        [Test]
        public void Ranged_TargetAttackedRecency_SetAtImpactTick_NotLaunch()
        {
            var (sim, archer, target, _) = SingleShot();
            int impactTick = 1 + CombatSimulation.ComputeFlightTicks(310f, 1000f, TickInterval);

            for (int tick = 1; tick < impactTick; tick++)
            {
                sim.Tick();
                Assert.IsNull(target.LastAttackedBy, $"tick {tick}");
                Assert.AreEqual(0f, target.AttackedRecency, $"tick {tick}");
            }

            sim.Tick();
            Assert.AreSame(archer, target.LastAttackedBy);
            // Set to the timeout at the tick start (ResolveImpacts), then the target's own
            // TickTimers in the hero loop decays it once this tick.
            Assert.AreEqual(CombatTuning.Default.ReactionTimeoutSeconds - TickInterval, target.AttackedRecency, 1e-5f);
        }

        // Q2 + decision E2 — an EVADED ranged attack still marks the target as attacked, at impact (not launch).
        [Test]
        public void Ranged_Evaded_StillSetsAttackedState_AtImpactTick()
        {
            HeroCombatant archer = Unit("a", 0, new SimVec2(0f, 0f), projectileSpeed: 1000f);
            HeroCombatant target = Unit("t", 1, new SimVec2(310f, 0f), range: 0f, evade: 100f); // always evades
            var obs = new Recorder();
            var sim = new CombatSimulation(new List<HeroCombatant> { archer, target }, CombatRng.ForRound(11, 1),
                TickInterval, RoundLength, obs);
            int impactTick = 1 + CombatSimulation.ComputeFlightTicks(310f, 1000f, TickInterval);

            for (int tick = 1; tick < impactTick; tick++)
            {
                sim.Tick();
                Assert.IsNull(target.LastAttackedBy, $"tick {tick}: not at launch");
                Assert.AreEqual(0f, target.AttackedRecency, $"tick {tick}");
            }

            sim.Tick(); // impact
            Assert.AreEqual(1, obs.Resolved.Count);
            Assert.IsTrue(obs.Resolved[0].result.Evaded);
            Assert.AreEqual(1000f, target.CurrentHp, "evaded → no damage");
            Assert.AreSame(archer, target.LastAttackedBy, "evade-inclusive (E2)");
            Assert.AreEqual(CombatTuning.Default.ReactionTimeoutSeconds - TickInterval, target.AttackedRecency, 1e-5f);
        }

        // §3.2 — impacts (①) run before the end checks (③): a projectile landing ON the round's final
        // time-expiry tick is applied and counts toward the result.
        [Test]
        public void Ranged_ImpactOnFinalTimeExpiryTick_IsApplied()
        {
            // Launch tick 1 + 10-tick flight → impact tick 11. Round length 0.35 s: Elapsed is ~0.333 after
            // tick 10 and ~0.367 after tick 11, so tick 11 is the first (= final) tick with Elapsed >= length.
            var (sim, _, target, obs) = SingleShot(roundLength: 0.35f);
            int impactTick = 1 + CombatSimulation.ComputeFlightTicks(310f, 1000f, TickInterval);

            RoundResult result = sim.RunToEnd();

            Assert.AreEqual(RoundEndReason.TimeExpired, result.Reason);
            Assert.AreEqual(impactTick, result.TickCount, "the round's last tick is the impact tick");
            Assert.AreEqual(1, obs.Resolved.Count, "applied, not discarded");
            Assert.Less(target.CurrentHp, 1000f);
            Assert.AreEqual(target.CurrentHp, result.Team1SurvivingHp, "result sees the landed damage");
            Assert.AreEqual(0, sim.InFlightCount);
        }

        // §3.2/§3.4 — each side's last hero is killed by a projectile landing in the same ① step (the second
        // arrow's shooter is already dead — it still lands): both teams wiped → TeamWiped, draw.
        [Test]
        public void MutualWipe_SameImpactStep_TeamWipedDraw()
        {
            HeroCombatant a = Unit("a", 0, new SimVec2(0f, 0f), maxHp: 10f, attack: 100f, projectileSpeed: 1000f);
            HeroCombatant b = Unit("b", 1, new SimVec2(310f, 0f), maxHp: 10f, attack: 100f, projectileSpeed: 1000f);
            var obs = new Recorder();
            var sim = new CombatSimulation(new List<HeroCombatant> { a, b }, CombatRng.ForRound(13, 1),
                TickInterval, RoundLength, obs);
            int impactTick = 1 + CombatSimulation.ComputeFlightTicks(310f, 1000f, TickInterval);

            RoundResult result = sim.RunToEnd();

            Assert.AreEqual(RoundEndReason.TeamWiped, result.Reason);
            Assert.AreEqual(impactTick, result.TickCount);
            Assert.AreEqual(-1, result.WinningTeam, "0 HP vs 0 HP");
            Assert.AreEqual(0f, result.Team0SurvivingHp);
            Assert.AreEqual(0f, result.Team1SurvivingHp);
            CollectionAssert.AreEqual(new[] { b, a }, obs.Died, "Seq order: a's arrow (Seq 0) lands first");
            Assert.AreSame(b, a.LastKilledBy, "dead shooter's arrow still kills");
            Assert.AreEqual(0, sim.InFlightCount);
        }

        // ── fizzle / dead attacker (§3.4) ───────────────────────────────

        // a-archer launches at t on tick 1 (slow: 40 u/s over 301 → 226 ticks); m-melee kills t the
        // same tick. x keeps Team1 alive so the round continues past the impact tick.
        [Test]
        public void Fizzle_TargetDiedInFlight_NoHpNoAiChange_NoResolved()
        {
            HeroCombatant archer = Unit("a-archer", 0, new SimVec2(0f, 0f), projectileSpeed: 40f);
            HeroCombatant melee = Unit("m-melee", 0, new SimVec2(301f, 5f), attack: 1000f, range: 50f);
            HeroCombatant target = Unit("t", 1, new SimVec2(301f, 0f), maxHp: 10f, range: 0f);
            HeroCombatant far = Unit("x", 1, new SimVec2(5000f, 0f), range: 0f);
            var obs = new Recorder();
            var sim = new CombatSimulation(new List<HeroCombatant> { archer, melee, target, far },
                CombatRng.ForRound(5, 1), TickInterval, RoundLength, obs);

            int flightTicks = CombatSimulation.ComputeFlightTicks(301f, 40f, TickInterval);
            Assert.AreEqual(226, flightTicks);
            int impactTick = 1 + flightTicks;

            sim.Tick();
            Assert.AreSame(target, obs.Started[0].target, "the archer shot first (HeroId order)");
            Assert.IsFalse(target.IsAlive, "the melee killed it the same tick");
            Assert.AreSame(melee, target.LastKilledBy);

            for (int tick = 2; tick < impactTick; tick++) sim.Tick();
            Assert.AreEqual(1, sim.InFlightCount, "arrow still in flight");
            Assert.AreEqual(0f, target.AttackedRecency, "melee hit's recency has long expired");

            Assert.IsFalse(sim.Tick()); // impact tick — fizzles, round continues
            Assert.AreEqual(0, sim.InFlightCount, "consumed");
            Assert.AreEqual(0f, target.CurrentHp);
            Assert.AreSame(melee, target.LastAttackedBy, "fizzle leaves AI state untouched");
            Assert.AreSame(melee, target.LastKilledBy);
            Assert.AreEqual(0f, target.AttackedRecency, "a landed hit would have re-armed it");
            Assert.AreEqual(0, obs.ResolvedBy(archer), "no Resolved for a fizzle");
            Assert.AreEqual(1, obs.Died.Count, "no second death event");
        }

        // §1/§8-3 — the archer dies right after shooting; its arrow still lands and kills.
        // z keeps Team0 alive so the round outlives the archer.
        [Test]
        public void AttackerDeadBeforeImpact_HitStillApplies_SetsLastKilledBy()
        {
            HeroCombatant archer = Unit("a", 0, new SimVec2(0f, 0f), maxHp: 1f, attack: 100f, range: 500f, projectileSpeed: 4f);
            HeroCombatant killer = Unit("k", 1, new SimVec2(7f, 0f), maxHp: 10f, attack: 1000f, range: 50f);
            HeroCombatant bystander = Unit("z", 0, new SimVec2(10000f, 0f), range: 0f);
            var obs = new Recorder();
            var sim = new CombatSimulation(new List<HeroCombatant> { archer, killer, bystander },
                CombatRng.ForRound(8, 1), TickInterval, RoundLength, obs);

            int flightTicks = CombatSimulation.ComputeFlightTicks(7f, 4f, TickInterval);
            Assert.AreEqual(53, flightTicks); // 52.5 → 53

            sim.Tick();
            Assert.IsFalse(archer.IsAlive, "killed on the launch tick");
            Assert.AreEqual(1, sim.InFlightCount);

            RoundResult result = sim.RunToEnd();

            Assert.AreEqual(RoundEndReason.TeamWiped, result.Reason, "the dead archer's arrow wiped Team1");
            Assert.AreEqual(1 + flightTicks, result.TickCount);
            Assert.IsFalse(killer.IsAlive);
            Assert.AreSame(archer, killer.LastAttackedBy);
            Assert.AreSame(archer, killer.LastKilledBy, "LastKilledBy may point at a dead attacker");
            Assert.AreEqual(1, obs.ResolvedBy(archer));
            CollectionAssert.AreEqual(new[] { archer, killer }, obs.Died);
        }

        // ── round end discards in-flight projectiles (§3.5, Q3) ─────────

        [Test]
        public void RoundEnd_TimeExpired_InFlightDiscarded()
        {
            HeroCombatant archer = Unit("a", 0, new SimVec2(0f, 0f), projectileSpeed: 40f); // 226-tick flight
            HeroCombatant target = Unit("t", 1, new SimVec2(301f, 0f), range: 0f);
            var obs = new Recorder();
            var sim = new CombatSimulation(new List<HeroCombatant> { archer, target }, CombatRng.ForRound(6, 1),
                TickInterval, roundLength: 1f, observer: obs); // 30 ticks < flight

            RoundResult result = sim.RunToEnd();

            Assert.AreEqual(RoundEndReason.TimeExpired, result.Reason);
            Assert.AreEqual(1, obs.Started.Count);
            Assert.AreEqual(0, obs.Resolved.Count);
            Assert.AreEqual(1, sim.InFlightCount, "abandoned, not applied");
            Assert.AreEqual(1000f, target.CurrentHp);
            Assert.AreEqual(1000f, result.Team1SurvivingHp);
        }

        // §3.5 — the last Team0 survivor shoots and dies the same tick: wipe ends the round, its
        // arrow is never processed.
        [Test]
        public void RoundEnd_TeamWiped_InFlightDiscarded()
        {
            HeroCombatant archer = Unit("a", 0, new SimVec2(0f, 0f), maxHp: 1f, range: 500f, projectileSpeed: 4f);
            HeroCombatant killer = Unit("k", 1, new SimVec2(7f, 0f), attack: 1000f, range: 50f);
            var obs = new Recorder();
            var sim = new CombatSimulation(new List<HeroCombatant> { archer, killer }, CombatRng.ForRound(9, 1),
                TickInterval, RoundLength, obs);

            RoundResult result = sim.RunToEnd();

            Assert.AreEqual(RoundEndReason.TeamWiped, result.Reason);
            Assert.AreEqual(1, result.TickCount);
            Assert.AreEqual(1, sim.InFlightCount);
            Assert.AreEqual(0, obs.ResolvedBy(archer));
            Assert.AreEqual(1000f, killer.CurrentHp);
            Assert.AreEqual(1000f, result.Team1SurvivingHp);
        }

        [Test]
        public void RoundEnd_ForceEnd_InFlightDiscarded()
        {
            var (sim, _, target, obs) = SingleShot();
            sim.Tick(); // launch (10-tick flight)

            Assert.IsTrue(sim.ForceEnd());

            Assert.AreEqual(RoundEndReason.Forced, sim.Result.Reason);
            Assert.AreEqual(1000f, sim.Result.Team1SurvivingHp);
            Assert.AreEqual(1000f, target.CurrentHp);
            Assert.AreEqual(0, obs.Resolved.Count);
            Assert.AreEqual(1, sim.InFlightCount);
        }

        // ── same-tick ordering (§3.2, §8-7) ─────────────────────────────

        [Test]
        public void SameTickImpacts_ResolveInSeqOrder_SecondFizzles()
        {
            HeroCombatant a1 = Unit("a1", 0, new SimVec2(0f, 0f), attack: 100f, projectileSpeed: 1000f);
            HeroCombatant a2 = Unit("a2", 0, new SimVec2(0f, 0f), attack: 100f, projectileSpeed: 1000f);
            HeroCombatant target = Unit("t", 1, new SimVec2(310f, 0f), maxHp: 30f, range: 0f);
            var obs = new Recorder();
            var sim = new CombatSimulation(new List<HeroCombatant> { a2, a1, target }, CombatRng.ForRound(12, 1),
                TickInterval, RoundLength, obs);
            int impactTick = 1 + CombatSimulation.ComputeFlightTicks(310f, 1000f, TickInterval);

            sim.Tick();
            Assert.AreEqual(2, obs.Started.Count);
            // combat-sim-core §6.8: same-team equal speed → TeamSlot (input order), not HeroId — a2 is listed first.
            Assert.AreSame(a2, obs.Started[0].attacker, "a2 launches first (Seq 0, TeamSlot 0)");
            Assert.AreEqual(obs.Started[0].flight, obs.Started[1].flight, "same impact tick");

            bool ended = false;
            for (int tick = 2; tick <= impactTick; tick++) ended = sim.Tick();

            Assert.IsTrue(ended, "Team1 wiped on the impact tick");
            Assert.AreEqual(1, obs.Resolved.Count, "the second arrow fizzled");
            Assert.AreSame(a2, obs.Resolved[0].attacker);
            Assert.AreSame(a2, target.LastKilledBy);
            Assert.AreSame(a2, target.LastAttackedBy);
            CollectionAssert.AreEqual(new[] { target }, obs.Died);
            Assert.AreEqual(0, sim.InFlightCount);
        }

        // ── RNG contract (Q1, §5) ───────────────────────────────────────

        // Mirror 1v1 at equal distance/speed: both sides' arrows share flight time, so impact order
        // == launch order. High HP → no deaths → AI never diverges.
        private static Recorder RunMirrorDuel(float projectileSpeed, out CombatSimulation sim)
        {
            HeroCombatant a = Unit("a", 0, new SimVec2(0f, 0f), maxHp: 1e6f, range: 500f, cooldown: 1f,
                projectileSpeed: projectileSpeed, evade: 20f, crit: 30f);
            HeroCombatant b = Unit("b", 1, new SimVec2(310f, 0f), maxHp: 1e6f, attack: 45f, range: 500f, cooldown: 1f,
                projectileSpeed: projectileSpeed, evade: 25f, crit: 15f);
            var obs = new Recorder();
            sim = new CombatSimulation(new List<HeroCombatant> { a, b }, CombatRng.ForRound(42, 1), TickInterval,
                roundLength: 20f, observer: obs);
            sim.RunToEnd();
            return obs;
        }

        [Test]
        public void RngContract_RollsAtLaunch_InLaunchOrder()
        {
            Recorder ranged = RunMirrorDuel(projectileSpeed: 1000f, out CombatSimulation sim);

            Assert.Greater(ranged.Resolved.Count, 20);
            Assert.AreEqual(ranged.Started.Count - sim.InFlightCount, ranged.Resolved.Count,
                "every launch resolves except those discarded at round end");

            // Replaying ComputeAttackResult over a fresh stream in LAUNCH order reproduces every result.
            CombatRng replay = CombatRng.ForRound(42, 1);
            for (int i = 0; i < ranged.Resolved.Count; i++)
            {
                Assert.AreSame(ranged.Started[i].attacker, ranged.Resolved[i].attacker, $"#{i} impact order = launch order");
                AttackResult expected = CombatMath.ComputeAttackResult(
                    ranged.Started[i].attacker.Stats, ranged.Started[i].target.Stats, ref replay);
                AttackResult actual = ranged.Resolved[i].result;
                Assert.AreEqual(expected.Evaded, actual.Evaded, $"#{i} evaded");
                Assert.AreEqual(expected.Critical, actual.Critical, $"#{i} crit");
                Assert.AreEqual(expected.Damage, actual.Damage, $"#{i} damage");
            }

            // ...and it is the same roll sequence the melee-equivalent duel produces.
            Recorder melee = RunMirrorDuel(projectileSpeed: 0f, out CombatSimulation _);
            Assert.GreaterOrEqual(melee.Resolved.Count, ranged.Resolved.Count);
            for (int i = 0; i < ranged.Resolved.Count; i++)
            {
                Assert.AreEqual(melee.Resolved[i].attacker.HeroId, ranged.Resolved[i].attacker.HeroId, $"#{i}");
                Assert.AreEqual(melee.Resolved[i].result.Evaded, ranged.Resolved[i].result.Evaded, $"#{i}");
                Assert.AreEqual(melee.Resolved[i].result.Critical, ranged.Resolved[i].result.Critical, $"#{i}");
                Assert.AreEqual(melee.Resolved[i].result.Damage, ranged.Resolved[i].result.Damage, $"#{i}");
            }
        }

        // ── determinism (§5) ────────────────────────────────────────────

        // Mixed melee + ranged, moving, with evade/crit — deaths and fizzles can occur.
        private static (RoundResult result, Recorder obs) RunMixed(int seed, int ticksPerFrame)
        {
            var combatants = new List<HeroCombatant>
            {
                Unit("w0", 0, new SimVec2(0f, 0f), maxHp: 300f, attack: 60f, range: 200f, cooldown: 1f, evade: 5f, crit: 10f, moveSpeed: 120f),
                Unit("r0", 0, new SimVec2(-100f, 80f), maxHp: 250f, attack: 55f, range: 700f, cooldown: 1f, projectileSpeed: 1400f, evade: 5f, crit: 15f, moveSpeed: 100f),
                Unit("w1", 1, new SimVec2(900f, 0f), maxHp: 300f, attack: 58f, range: 150f, cooldown: 1f, evade: 10f, crit: 15f, moveSpeed: 130f),
                Unit("m1", 1, new SimVec2(1000f, -60f), maxHp: 220f, attack: 70f, range: 800f, cooldown: 1f, projectileSpeed: 1000f, crit: 10f, moveSpeed: 90f),
            };
            var obs = new Recorder();
            var sim = new CombatSimulation(combatants, CombatRng.ForRound(seed, 2), TickInterval, RoundLength, obs);

            // Frame pump like MatchController: N ticks per "frame" — dt is fixed, so N must not matter.
            bool ended = false;
            while (!ended)
            {
                for (int i = 0; i < ticksPerFrame && !ended; i++) ended = sim.Tick();
            }
            return (sim.Result, obs);
        }

        [Test]
        public void Determinism_SameSeedTwice_AndAnyTickPump_Identical()
        {
            var (first, firstObs) = RunMixed(seed: 1234, ticksPerFrame: 1);
            var (second, secondObs) = RunMixed(seed: 1234, ticksPerFrame: 1);
            var (fast, fastObs) = RunMixed(seed: 1234, ticksPerFrame: 4);

            Assert.Greater(firstObs.Started.Count, 0);
            foreach (var (other, otherObs) in new[] { (second, secondObs), (fast, fastObs) })
            {
                Assert.AreEqual(first.Reason, other.Reason);
                Assert.AreEqual(first.TickCount, other.TickCount);
                Assert.AreEqual(first.Team0SurvivingHp, other.Team0SurvivingHp);
                Assert.AreEqual(first.Team1SurvivingHp, other.Team1SurvivingHp);
                Assert.AreEqual(firstObs.Started.Count, otherObs.Started.Count);
                Assert.AreEqual(firstObs.Resolved.Count, otherObs.Resolved.Count);
                for (int i = 0; i < firstObs.Resolved.Count; i++)
                {
                    Assert.AreEqual(firstObs.Resolved[i].attacker.HeroId, otherObs.Resolved[i].attacker.HeroId, $"#{i}");
                    Assert.AreEqual(firstObs.Resolved[i].target.HeroId, otherObs.Resolved[i].target.HeroId, $"#{i}");
                    Assert.AreEqual(firstObs.Resolved[i].result.Damage, otherObs.Resolved[i].result.Damage, $"#{i}");
                }
            }
        }

        // ── melee path (§3.3) ───────────────────────────────────────────

        // ProjectileSpeed <= 0 (incl. a negative fixture value) is melee: zero flight, same-call resolve.
        [Test]
        public void NonPositiveProjectileSpeed_IsMelee_ResolvesSameTick()
        {
            HeroCombatant attacker = Unit("a", 0, new SimVec2(0f, 0f), range: 500f, projectileSpeed: -5f);
            HeroCombatant target = Unit("t", 1, new SimVec2(310f, 0f), range: 0f);
            var obs = new Recorder();
            var sim = new CombatSimulation(new List<HeroCombatant> { attacker, target }, CombatRng.ForRound(2, 1),
                TickInterval, RoundLength, obs);

            sim.Tick();

            Assert.AreEqual(1, obs.Started.Count);
            Assert.AreEqual(0f, obs.Started[0].flight);
            Assert.AreEqual(1, obs.Resolved.Count);
            Assert.Less(target.CurrentHp, 1000f);
            Assert.AreSame(attacker, target.LastAttackedBy);
            Assert.AreEqual(0, sim.InFlightCount);
        }
    }
}
