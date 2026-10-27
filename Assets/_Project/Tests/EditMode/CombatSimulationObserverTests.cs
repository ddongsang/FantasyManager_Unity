using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Group A (match-flow spec §13) — ISimObserver wiring + CombatSimulation.Result.
    /// Verifies the observer fires on every attack (hit/evade alike) and once
    /// per lethal transition, and that its presence never changes the sim's
    /// deterministic outcome (side-channel only, spec §6.2).
    /// </summary>
    public class CombatSimulationObserverTests
    {
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;

        private static CombatStats MakeStats(float maxHp, float attack, float defense, float moveSpeed,
            float attackRange, float evadeChance, float critChance, float critMultiplier, float attackCooldown)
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

        private sealed class RecordingObserver : ISimObserver
        {
            public readonly List<AttackResult> Attacks = new();
            public readonly List<HeroCombatant> DiedHeroes = new();
            public readonly List<float> StartedFlightSeconds = new();   // combat-projectile §4
            public readonly List<string> Events = new();                // "S:a>b" / "R:a>b" in call order

            public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds)
            {
                StartedFlightSeconds.Add(flightSeconds);
                Events.Add($"S:{attacker.HeroId}>{target.HeroId}");
            }

            public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result)
            {
                Attacks.Add(result);
                Events.Add($"R:{attacker.HeroId}>{target.HeroId}");
            }

            public void OnHeroDied(HeroCombatant hero) => DiedHeroes.Add(hero);
        }

        // Attacker range 500 (always in range), huge cooldown so exactly one
        // attack can fire in a single Tick(); target's own AttackRange=0 so it
        // never attacks back this tick — isolates a single OnAttackResolved call.
        private static RecordingObserver RunSingleAttack(float targetEvadeChance)
        {
            CombatStats attackerStats = MakeStats(1000f, 50f, 0f, 0f, 500f, 0f, 0f, 1f, 1000f);
            CombatStats targetStats = MakeStats(1000f, 0f, 0f, 0f, 0f, targetEvadeChance, 0f, 1f, 1000f);

            var combatants = new List<HeroCombatant>
            {
                MakeCombatant("a", 0, attackerStats, new SimVec2(0f, 0f)),
                MakeCombatant("b", 1, targetStats, new SimVec2(10f, 0f)),
            };

            var observer = new RecordingObserver();
            var sim = new CombatSimulation(combatants, CombatRng.ForRound(5, 1), TickInterval, RoundLength, observer);
            sim.Tick();
            return observer;
        }

        [Test]
        public void Observer_ReceivesAttackResolved_PerAttack()
        {
            RecordingObserver hitObserver = RunSingleAttack(targetEvadeChance: 0f);
            Assert.AreEqual(1, hitObserver.Attacks.Count);
            Assert.IsFalse(hitObserver.Attacks[0].Evaded);
            Assert.Greater(hitObserver.Attacks[0].Damage, 0f);

            RecordingObserver evadeObserver = RunSingleAttack(targetEvadeChance: 100f);
            Assert.AreEqual(1, evadeObserver.Attacks.Count);
            Assert.IsTrue(evadeObserver.Attacks[0].Evaded);
            Assert.AreEqual(0f, evadeObserver.Attacks[0].Damage);
        }

        [Test]
        public void Observer_OnHeroDied_FiresOnceOnLethal()
        {
            CombatStats strongStats = MakeStats(1000f, 500f, 0f, 0f, 500f, 0f, 0f, 1f, 0.01f);
            CombatStats weakStats = MakeStats(10f, 0f, 0f, 0f, 500f, 0f, 0f, 1f, 1f);

            var combatants = new List<HeroCombatant>
            {
                MakeCombatant("strong", 0, strongStats, new SimVec2(0f, 0f)),
                MakeCombatant("weak", 1, weakStats, new SimVec2(10f, 0f)),
            };

            var observer = new RecordingObserver();
            var sim = new CombatSimulation(combatants, CombatRng.ForRound(2, 1), TickInterval, RoundLength, observer);

            sim.RunToEnd();

            Assert.AreEqual(1, observer.DiedHeroes.Count);
            Assert.AreEqual("weak", observer.DiedHeroes[0].HeroId);
        }

        private static RoundResult Run2v2Scenario(ISimObserver observer)
        {
            CombatStats stats0 = MakeStats(300f, 60f, 10f, 120f, 200f, 15f, 20f, 1.5f, 1f);
            CombatStats stats1 = MakeStats(300f, 55f, 15f, 100f, 250f, 10f, 25f, 1.5f, 1f);

            var combatants = new List<HeroCombatant>
            {
                MakeCombatant("h-a1", 0, stats0, new SimVec2(0f, 0f)),
                MakeCombatant("h-a2", 0, stats0, new SimVec2(0f, 50f)),
                MakeCombatant("h-b1", 1, stats1, new SimVec2(300f, 0f)),
                MakeCombatant("h-b2", 1, stats1, new SimVec2(300f, 50f)),
            };

            var sim = new CombatSimulation(combatants, CombatRng.ForRound(77, 1), TickInterval, RoundLength, observer);
            return sim.RunToEnd();
        }

        [Test]
        public void Observer_DoesNotAffectDeterminism()
        {
            RoundResult withoutObserver = Run2v2Scenario(observer: null);
            RoundResult withObserver = Run2v2Scenario(observer: new RecordingObserver());

            Assert.AreEqual(withoutObserver.Reason, withObserver.Reason);
            Assert.AreEqual(withoutObserver.TickCount, withObserver.TickCount);
            Assert.AreEqual(withoutObserver.ElapsedSeconds, withObserver.ElapsedSeconds);
            Assert.AreEqual(withoutObserver.Team0SurvivingHp, withObserver.Team0SurvivingHp);
            Assert.AreEqual(withoutObserver.Team1SurvivingHp, withObserver.Team1SurvivingHp);
        }

        // combat-projectile §4/§7 — melee: every attack fires Started(flightSeconds 0) immediately
        // followed by its Resolved (same attacker/target, same tick), and nothing is ever in flight.
        [Test]
        public void Observer_Melee_StartedThenResolved_SameCall_ZeroFlight()
        {
            CombatStats stats0 = MakeStats(300f, 60f, 10f, 120f, 200f, 15f, 20f, 1.5f, 1f);
            CombatStats stats1 = MakeStats(300f, 55f, 15f, 100f, 250f, 10f, 25f, 1.5f, 1f);
            var combatants = new List<HeroCombatant>
            {
                MakeCombatant("h-a1", 0, stats0, new SimVec2(0f, 0f)),
                MakeCombatant("h-a2", 0, stats0, new SimVec2(0f, 50f)),
                MakeCombatant("h-b1", 1, stats1, new SimVec2(300f, 0f)),
                MakeCombatant("h-b2", 1, stats1, new SimVec2(300f, 50f)),
            };
            var observer = new RecordingObserver();
            var sim = new CombatSimulation(combatants, CombatRng.ForRound(77, 1), TickInterval, RoundLength, observer);

            while (!sim.Tick())
            {
                Assert.AreEqual(0, sim.InFlightCount, "melee never enqueues a projectile");
            }

            Assert.Greater(observer.StartedFlightSeconds.Count, 0);
            Assert.AreEqual(observer.StartedFlightSeconds.Count, observer.Attacks.Count, "every melee Started resolves");
            foreach (float flight in observer.StartedFlightSeconds) Assert.AreEqual(0f, flight);
            Assert.AreEqual(observer.Events.Count, observer.StartedFlightSeconds.Count * 2);
            for (int i = 0; i < observer.Events.Count; i += 2)
            {
                Assert.IsTrue(observer.Events[i].StartsWith("S:"), observer.Events[i]);
                Assert.AreEqual("R:" + observer.Events[i].Substring(2), observer.Events[i + 1],
                    "Resolved directly follows its own Started");
            }
        }

        private static (List<HeroCombatant> combatants, CombatRng rng) MakeTimeExpireScenario()
        {
            CombatStats stats = MakeStats(200f, 50f, 10f, 0f, 100f, 0f, 0f, 1f, 1f);
            var combatants = new List<HeroCombatant>
            {
                MakeCombatant("a", 0, stats, new SimVec2(0f, 0f)),
                MakeCombatant("b", 1, stats, new SimVec2(10000f, 0f)), // never in range -> time expires
            };
            return (combatants, CombatRng.ForRound(9, 1));
        }

        [Test]
        public void Result_PopulatedAfterEnd()
        {
            (List<HeroCombatant> incrementalCombatants, CombatRng incrementalRng) = MakeTimeExpireScenario();
            var incrementalSim = new CombatSimulation(incrementalCombatants, incrementalRng, TickInterval, RoundLength);
            while (!incrementalSim.Tick())
            {
            }
            RoundResult incremental = incrementalSim.Result;

            (List<HeroCombatant> fullCombatants, CombatRng fullRng) = MakeTimeExpireScenario();
            var fullSim = new CombatSimulation(fullCombatants, fullRng, TickInterval, RoundLength);
            RoundResult full = fullSim.RunToEnd();

            Assert.AreEqual(full.Reason, incremental.Reason);
            Assert.AreEqual(full.TickCount, incremental.TickCount);
            Assert.AreEqual(full.ElapsedSeconds, incremental.ElapsedSeconds);
            Assert.AreEqual(full.Team0SurvivingHp, incremental.Team0SurvivingHp);
            Assert.AreEqual(full.Team1SurvivingHp, incremental.Team1SurvivingHp);
        }
    }
}
