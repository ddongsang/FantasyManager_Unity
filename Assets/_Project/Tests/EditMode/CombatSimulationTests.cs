using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Group B (combat-sim-core spec §9) — CombatSimulation fixed-dt tick
    /// loop determinism/behavior tests. "Reproduce the archive's determinism"
    /// is the headline goal of this step.
    /// </summary>
    public class CombatSimulationTests
    {
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;

        private static CombatStats MakeStats(float maxHp = 100f, float attack = 50f, float defense = 10f,
            float moveSpeed = 100f, float attackRange = 400f, float evadeChance = 0f, float critChance = 0f,
            float critMultiplier = 1.5f, float attackCooldown = 1f)
        {
            return new CombatStats(maxHp, attack, defense, moveSpeed, attackRange, evadeChance, critChance,
                critMultiplier, attackCooldown);
        }

        private static HeroCombatant MakeCombatant(string heroId, int teamId, CombatStats stats, SimVec2 position)
        {
            return new HeroCombatant
            {
                HeroId = heroId,
                TeamId = teamId,
                ClassId = "Test",
                DisplayName = heroId,
                Stats = stats,
                CurrentHp = stats.MaxHp,
                Position = position,
                AttackCooldownRemaining = 0f,
            };
        }

        private static RoundResult Run2v2Scenario(int seed)
        {
            CombatStats stats0 = MakeStats(maxHp: 300f, attack: 60f, defense: 10f, moveSpeed: 120f,
                attackRange: 200f, evadeChance: 15f, critChance: 20f, critMultiplier: 1.5f);
            CombatStats stats1 = MakeStats(maxHp: 300f, attack: 55f, defense: 15f, moveSpeed: 100f,
                attackRange: 250f, evadeChance: 10f, critChance: 25f, critMultiplier: 1.5f);

            var combatants = new List<HeroCombatant>
            {
                MakeCombatant("h-a1", 0, stats0, new SimVec2(0f, 0f)),
                MakeCombatant("h-a2", 0, stats0, new SimVec2(0f, 50f)),
                MakeCombatant("h-b1", 1, stats1, new SimVec2(300f, 0f)),
                MakeCombatant("h-b2", 1, stats1, new SimVec2(300f, 50f)),
            };

            var rng = CombatRng.ForRound(seed, 1);
            var sim = new CombatSimulation(combatants, rng, TickInterval, RoundLength);
            return sim.RunToEnd();
        }

        [Test]
        public void Simulation_SameSeed_IdenticalOutcome()
        {
            RoundResult first = Run2v2Scenario(seed: 77);
            RoundResult second = Run2v2Scenario(seed: 77);

            Assert.AreEqual(first.Reason, second.Reason);
            Assert.AreEqual(first.TickCount, second.TickCount);
            Assert.AreEqual(first.Team0SurvivingHp, second.Team0SurvivingHp);
            Assert.AreEqual(first.Team1SurvivingHp, second.Team1SurvivingHp);
        }

        [Test]
        public void Simulation_TeamWipe_EndsImmediately()
        {
            CombatStats strongStats = MakeStats(maxHp: 1000f, attack: 500f, defense: 0f, moveSpeed: 0f,
                attackRange: 500f, evadeChance: 0f, critChance: 0f, critMultiplier: 1f);
            CombatStats weakStats = MakeStats(maxHp: 10f, attack: 1f, defense: 0f, moveSpeed: 0f,
                attackRange: 500f, evadeChance: 0f, critChance: 0f, critMultiplier: 1f);

            var combatants = new List<HeroCombatant>
            {
                MakeCombatant("strong", 0, strongStats, new SimVec2(0f, 0f)),
                MakeCombatant("weak", 1, weakStats, new SimVec2(100f, 0f)), // within range at tick 1
            };

            var rng = CombatRng.ForRound(3, 1);
            var sim = new CombatSimulation(combatants, rng, TickInterval, RoundLength);
            RoundResult result = sim.RunToEnd();

            Assert.AreEqual(RoundEndReason.TeamWiped, result.Reason);
            Assert.Less(result.ElapsedSeconds, RoundLength);
        }

        [Test]
        public void Simulation_ForceEnd_EndsWithCurrentHp_Once()
        {
            // first-playable §8 (DebugMatch): mid-round force end → Forced + HP at that moment.
            CombatStats stats = MakeStats(maxHp: 200f, attack: 50f, defense: 10f, moveSpeed: 0f,
                attackRange: 100f, evadeChance: 0f, critChance: 0f, critMultiplier: 1f);
            var combatants = new List<HeroCombatant>
            {
                MakeCombatant("a", 0, stats, new SimVec2(0f, 0f)),
                MakeCombatant("b", 1, stats, new SimVec2(10000f, 0f)),
            };
            combatants[1].CurrentHp = 120f;
            var sim = new CombatSimulation(combatants, CombatRng.ForRound(4, 1), TickInterval, RoundLength);
            for (int i = 0; i < 10; i++) Assert.IsFalse(sim.Tick());

            Assert.IsTrue(sim.ForceEnd());

            Assert.AreEqual(RoundEndReason.Forced, sim.Result.Reason);
            Assert.AreEqual(10, sim.Result.TickCount);
            Assert.AreEqual(200f, sim.Result.Team0SurvivingHp, 1e-3f);
            Assert.AreEqual(120f, sim.Result.Team1SurvivingHp, 1e-3f);
            Assert.IsFalse(sim.ForceEnd(), "a second force end is ignored");
        }

        [Test]
        public void Simulation_ForceEnd_AfterNaturalEnd_Ignored()
        {
            CombatStats stats = MakeStats(maxHp: 200f, moveSpeed: 0f, attackRange: 100f);
            var combatants = new List<HeroCombatant>
            {
                MakeCombatant("a", 0, stats, new SimVec2(0f, 0f)),
                MakeCombatant("b", 1, stats, new SimVec2(10000f, 0f)),
            };
            var sim = new CombatSimulation(combatants, CombatRng.ForRound(4, 1), TickInterval, RoundLength);
            sim.RunToEnd();

            Assert.IsFalse(sim.ForceEnd());
            Assert.AreEqual(RoundEndReason.TimeExpired, sim.Result.Reason);
        }

        [Test]
        public void Simulation_TimeExpires_NoWipe()
        {
            // MoveSpeed 0 + starting distance far beyond AttackRange -> neither
            // moves into range nor attacks; round must run out the clock.
            CombatStats stats = MakeStats(maxHp: 200f, attack: 50f, defense: 10f, moveSpeed: 0f,
                attackRange: 100f, evadeChance: 0f, critChance: 0f, critMultiplier: 1f);

            var combatants = new List<HeroCombatant>
            {
                MakeCombatant("a", 0, stats, new SimVec2(0f, 0f)),
                MakeCombatant("b", 1, stats, new SimVec2(10000f, 0f)),
            };

            var rng = CombatRng.ForRound(4, 1);
            var sim = new CombatSimulation(combatants, rng, TickInterval, RoundLength);
            RoundResult result = sim.RunToEnd();

            Assert.AreEqual(RoundEndReason.TimeExpired, result.Reason);
            // Fixed-dt loop terminates on the FIRST tick where Elapsed >= RoundLength,
            // so the final Elapsed overshoots by up to one tick (+ float-accumulation
            // drift): it lands in [RoundLength, RoundLength + TickInterval).
            Assert.That(result.ElapsedSeconds, Is.GreaterThanOrEqualTo(RoundLength));
            Assert.That(result.ElapsedSeconds, Is.LessThan(RoundLength + TickInterval + 1e-3f));
            Assert.AreEqual(stats.MaxHp, result.Team0SurvivingHp, 1e-3f);
            Assert.AreEqual(stats.MaxHp, result.Team1SurvivingHp, 1e-3f);
        }

        [Test]
        public void Simulation_OutOfRange_ClosesDistance()
        {
            CombatStats stats = MakeStats(maxHp: 500f, attack: 40f, defense: 10f, moveSpeed: 300f,
                attackRange: 150f, evadeChance: 0f, critChance: 0f, critMultiplier: 1f);

            var combatants = new List<HeroCombatant>
            {
                MakeCombatant("a", 0, stats, new SimVec2(0f, 0f)),
                MakeCombatant("b", 1, stats, new SimVec2(1000f, 0f)),
            };

            var rng = CombatRng.ForRound(21, 1);
            var sim = new CombatSimulation(combatants, rng, TickInterval, RoundLength);

            float initialSqrDist = SimVec2.SqrDistance(combatants[0].Position, combatants[1].Position);

            for (int i = 0; i < 30; i++) // 1 second worth of ticks
            {
                sim.Tick();
            }

            float afterOneSecondSqrDist = SimVec2.SqrDistance(combatants[0].Position, combatants[1].Position);
            Assert.Less(afterOneSecondSqrDist, initialSqrDist);

            RoundResult result = sim.RunToEnd();

            // Distance closes well inside the 60s round -> engagement must occur,
            // so at least one side takes damage before the round ends.
            Assert.IsTrue(result.Team0SurvivingHp < stats.MaxHp || result.Team1SurvivingHp < stats.MaxHp);
        }
    }
}
