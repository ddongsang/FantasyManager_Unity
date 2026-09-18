using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.CombatAiTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-ai spec §14 F5 (behavior commit) + §14 H (whole-sim determinism
    /// with AI, Reaction reproducibility, round-boundary reset / countdown,
    /// dead-combatant timer decay I6).
    /// </summary>
    public class CombatSimulationAiTests
    {
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;

        private static CombatStats FightStats() =>
            Stats(maxHp: 200f, attack: 40f, defense: 10f, moveSpeed: 150f, attackRange: 150f,
                evadeChance: 0f, critChance: 0f, critMultiplier: 1.5f, attackCooldown: 1f);

        // Fresh 5v5 every call (the sim mutates combatants in place). Mixed roles
        // + one Attack(Nearest) slot each so WeightedPick actually draws.
        private static List<HeroCombatant> Make5v5()
        {
            TacticSlot[] Slots() => new[] { AttackSlot(0, TargetSelector.Nearest) };

            return new List<HeroCombatant>
            {
                Combatant("0-warrior", 0, new SimVec2(-300, -200), FightStats(), "Warrior",
                    Role(PositionBehavior.HoldLine, TargetPriority.Nearest, ReactionPattern.Protector), Slots()),
                Combatant("0-archer", 0, new SimVec2(-300, -100), FightStats(), "Archer",
                    Role(PositionBehavior.Retreat, TargetPriority.HighestThreat, ReactionPattern.Independent), Slots()),
                Combatant("0-mage", 0, new SimVec2(-300, 0), FightStats(), "Mage",
                    Role(PositionBehavior.Retreat, TargetPriority.HighestThreat, ReactionPattern.Avenger), Slots()),
                Combatant("0-rogue", 0, new SimVec2(-300, 100), FightStats(), "Rogue",
                    Role(PositionBehavior.Flank, TargetPriority.LowestHP, ReactionPattern.Opportunist), Slots()),
                Combatant("0-healer", 0, new SimVec2(-300, 200), FightStats(), "Healer",
                    Role(PositionBehavior.Retreat, TargetPriority.LowestHP, ReactionPattern.Assistant), Slots()),

                Combatant("1-warrior", 1, new SimVec2(300, -200), FightStats(), "Warrior",
                    Role(PositionBehavior.HoldLine, TargetPriority.Nearest, ReactionPattern.Protector), Slots()),
                Combatant("1-archer", 1, new SimVec2(300, -100), FightStats(), "Archer",
                    Role(PositionBehavior.Retreat, TargetPriority.HighestThreat, ReactionPattern.Independent), Slots()),
                Combatant("1-mage", 1, new SimVec2(300, 0), FightStats(), "Mage",
                    Role(PositionBehavior.Retreat, TargetPriority.HighestThreat, ReactionPattern.Avenger), Slots()),
                Combatant("1-rogue", 1, new SimVec2(300, 100), FightStats(), "Rogue",
                    Role(PositionBehavior.Flank, TargetPriority.LowestHP, ReactionPattern.Opportunist), Slots()),
                Combatant("1-healer", 1, new SimVec2(300, 200), FightStats(), "Healer",
                    Role(PositionBehavior.Retreat, TargetPriority.LowestHP, ReactionPattern.Assistant), Slots()),
            };
        }

        private static RoundResult Run5v5(int seed) =>
            // Balanced player (0.85) vs Aggressive enemy (0.5) hold multipliers —
            // both <= 1.0 so every hero engages inside attack range.
            new CombatSimulation(Make5v5(), CombatRng.ForRound(seed, 1), TickInterval, RoundLength,
                null, 0.85f, 0.5f, CombatTuning.Default).RunToEnd();

        [Test]
        public void Simulation_SameSeed_IdenticalOutcome_WithAI()
        {
            RoundResult a = Run5v5(seed: 42);
            RoundResult b = Run5v5(seed: 42);

            Assert.AreEqual(a.Reason, b.Reason);
            Assert.AreEqual(a.TickCount, b.TickCount);
            Assert.AreEqual(a.Team0SurvivingHp, b.Team0SurvivingHp);
            Assert.AreEqual(a.Team1SurvivingHp, b.Team1SurvivingHp);
        }

        [Test]
        public void Simulation_ReactionTriggers_Deterministic()
        {
            // A weak warrior dies to a strong enemy; a teammate Mage (Avenger)
            // reacts. Two identical runs must match exactly.
            List<HeroCombatant> Scenario()
            {
                CombatStats weak = Stats(maxHp: 30f, attack: 5f, defense: 0f, moveSpeed: 0f, attackRange: 100f);
                CombatStats mage = Stats(maxHp: 200f, attack: 40f, defense: 0f, moveSpeed: 120f, attackRange: 300f);
                CombatStats strong = Stats(maxHp: 300f, attack: 60f, defense: 0f, moveSpeed: 120f, attackRange: 150f);
                return new List<HeroCombatant>
                {
                    Combatant("0-warrior", 0, new SimVec2(0, 0), weak, "Warrior",
                        Role(PositionBehavior.HoldLine, TargetPriority.Nearest, ReactionPattern.Protector),
                        new[] { AttackSlot(0) }),
                    Combatant("0-mage", 0, new SimVec2(-200, 50), mage, "Mage",
                        Role(PositionBehavior.Retreat, TargetPriority.HighestThreat, ReactionPattern.Avenger),
                        new[] { AttackSlot(0) }),
                    Combatant("1-killer", 1, new SimVec2(120, 0), strong, "Warrior",
                        Role(PositionBehavior.Advance, TargetPriority.Nearest, ReactionPattern.Independent),
                        new[] { AttackSlot(0) }),
                };
            }

            RoundResult a = new CombatSimulation(Scenario(), CombatRng.ForRound(7, 1), TickInterval, RoundLength).RunToEnd();
            RoundResult b = new CombatSimulation(Scenario(), CombatRng.ForRound(7, 1), TickInterval, RoundLength).RunToEnd();

            Assert.AreEqual(a.Reason, b.Reason);
            Assert.AreEqual(a.TickCount, b.TickCount);
            Assert.AreEqual(a.Team0SurvivingHp, b.Team0SurvivingHp);
            Assert.AreEqual(a.Team1SurvivingHp, b.Team1SurvivingHp);
        }

        [Test]
        public void Simulation_RoundBoundary_NoStaleReaction()
        {
            var combatants = Make5v5();

            // Simulate an end-of-round-1 attack lingering on a combatant.
            HeroCombatant victim = combatants[0];
            victim.LastAttackedBy = combatants[5];
            victim.AttackedRecency = 5f;

            // Round 2: a NEW sim over the SAME list. The ctor resets AI runtime
            // state (decision D) -> no stale recency at round start.
            _ = new CombatSimulation(combatants, CombatRng.ForRound(1, 2), TickInterval, RoundLength);

            Assert.IsNull(victim.LastAttackedBy);
            Assert.AreEqual(0f, victim.AttackedRecency);
            Assert.IsNull(victim.CurrentTarget);
            Assert.IsTrue(victim.RedecideBehavior);
        }

        [Test]
        public void RoundBoundary_ResetOmitted_CountdownStillExpires()
        {
            // Improvement I4: even WITHOUT ResetRoundAiState, recency is a
            // countdown, so the worst case is a few seconds stale -> never the
            // catastrophic negative-delta of the old absolute-clock design.
            HeroCombatant c = Combatant("c", 0, new SimVec2(0, 0), Stats());
            c.LastAttackedBy = Combatant("enemy", 1, new SimVec2(100, 0), Stats());
            c.AttackedRecency = 5f;

            for (int i = 0; i < 200; i++) // ~6.6s at 30Hz
            {
                c.TickTimers(TickInterval);
                Assert.GreaterOrEqual(c.AttackedRecency, 0f); // never negative
            }

            Assert.AreEqual(0f, c.AttackedRecency); // fully expired
            Assert.IsFalse(HeroRoleEvaluator.IsRecentlyAttacked(c));
        }

        [Test]
        public void TickTimers_DeadCombatant_KilledRecencyDecays()
        {
            // Improvement I6: TickTimers runs before the IsAlive gate, so a dead
            // teammate's KilledRecency decays -> an Avenger eventually expires
            // (no permanent trigger off a corpse).
            HeroCombatant dead = Combatant("dead", 0, new SimVec2(0, 0), Stats(), currentHp: 0f);
            dead.LastKilledBy = Combatant("killer", 1, new SimVec2(100, 0), Stats());
            dead.KilledRecency = 5f;
            Assert.IsFalse(dead.IsAlive);
            Assert.IsTrue(HeroRoleEvaluator.IsRecentlyKilled(dead));

            for (int i = 0; i < 200; i++) // ~6.6s at 30Hz
            {
                dead.TickTimers(TickInterval);
                Assert.GreaterOrEqual(dead.KilledRecency, 0f);
            }

            Assert.AreEqual(0f, dead.KilledRecency);
            Assert.IsFalse(HeroRoleEvaluator.IsRecentlyKilled(dead));
        }

        [Test]
        public void Commit_HoldsTargetDespiteNearerEnemyAppearing()
        {
            // MoveSpeed 0 + tiny range -> never attacks, canAct stays true, so the
            // committed target must persist across ticks (improvement I1, no jitter).
            CombatStats still = Stats(moveSpeed: 0f, attackRange: 50f);
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), still, "Warrior",
                Role(target: TargetPriority.Nearest), new[] { AttackSlot(0) });
            HeroCombatant e1 = Combatant("e1", 1, new SimVec2(100, 0), still);
            HeroCombatant e2 = Combatant("e2", 1, new SimVec2(300, 0), still);
            var combatants = new List<HeroCombatant> { self, e1, e2 };

            var sim = new CombatSimulation(combatants, CombatRng.ForRound(3, 1), TickInterval, RoundLength);
            sim.Tick();
            Assert.AreEqual(e1, self.CurrentTarget); // committed to nearest

            // e2 is now nearer, but the commit must not switch until a re-draw.
            e2.Position = new SimVec2(10, 0);
            sim.Tick();
            Assert.AreEqual(e1, self.CurrentTarget);
        }

        [Test]
        public void Commit_RepicksWhenTargetDies()
        {
            CombatStats still = Stats(moveSpeed: 0f, attackRange: 50f);
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), still, "Warrior",
                Role(target: TargetPriority.Nearest), new[] { AttackSlot(0) });
            HeroCombatant e1 = Combatant("e1", 1, new SimVec2(100, 0), still);
            HeroCombatant e2 = Combatant("e2", 1, new SimVec2(300, 0), still);
            var combatants = new List<HeroCombatant> { self, e1, e2 };

            var sim = new CombatSimulation(combatants, CombatRng.ForRound(3, 1), TickInterval, RoundLength);
            sim.Tick();
            Assert.AreEqual(e1, self.CurrentTarget);

            e1.ApplyDamage(1000f); // committed target dies -> re-pick next tick
            sim.Tick();
            Assert.AreEqual(e2, self.CurrentTarget);
        }
    }
}
