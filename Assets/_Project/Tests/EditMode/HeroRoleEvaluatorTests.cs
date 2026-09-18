using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.CombatAiTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-ai spec §14 D (default target) + §14 E (Reaction override,
    /// countdown recency I4, target lock §8.3).
    /// </summary>
    public class HeroRoleEvaluatorTests
    {
        // ── §14 D — GetDefaultTarget ─────────────────────────────────────
        [Test]
        public void Default_Nearest_LowestHp_HighestHp()
        {
            HeroCombatant near = Combatant("near", 1, new SimVec2(100, 0), Stats(maxHp: 100f), currentHp: 90f);
            HeroCombatant far = Combatant("far", 1, new SimVec2(400, 0), Stats(maxHp: 100f), currentHp: 10f);

            HeroCombatant nearestHero = Self(TargetPriority.Nearest, near, far, out FakeCombatContext c1);
            Assert.AreEqual(near, HeroRoleEvaluator.GetDefaultTarget(nearestHero, c1));

            HeroCombatant lowestHero = Self(TargetPriority.LowestHP, near, far, out FakeCombatContext c2);
            Assert.AreEqual(far, HeroRoleEvaluator.GetDefaultTarget(lowestHero, c2));

            HeroCombatant highestHero = Self(TargetPriority.HighestHP, near, far, out FakeCombatContext c3);
            Assert.AreEqual(near, HeroRoleEvaluator.GetDefaultTarget(highestHero, c3));
        }

        [Test]
        public void HighestThreat_HealerFirst_ThenMage_ThenNearest()
        {
            HeroCombatant warriorEnemy = Combatant("w", 1, new SimVec2(100, 0), Stats(), classId: "Warrior");
            HeroCombatant mageEnemy = Combatant("m", 1, new SimVec2(300, 0), Stats(), classId: "Mage");
            HeroCombatant healerEnemy = Combatant("h", 1, new SimVec2(500, 0), Stats(), classId: "Healer");

            HeroCombatant self1 = Self(TargetPriority.HighestThreat, warriorEnemy, mageEnemy, healerEnemy, out var ctxAll);
            Assert.AreEqual(healerEnemy, HeroRoleEvaluator.GetDefaultTarget(self1, ctxAll)); // Healer wins

            HeroCombatant self2 = Self(TargetPriority.HighestThreat, warriorEnemy, mageEnemy, out var ctxNoHealer);
            Assert.AreEqual(mageEnemy, HeroRoleEvaluator.GetDefaultTarget(self2, ctxNoHealer)); // Mage next

            HeroCombatant self3 = Self(TargetPriority.HighestThreat, warriorEnemy, out var ctxNeither);
            Assert.AreEqual(warriorEnemy, HeroRoleEvaluator.GetDefaultTarget(self3, ctxNeither)); // nearest fallback
        }

        // ── §14 E — GetReactionTarget ────────────────────────────────────
        [Test]
        public void Independent_NoReaction()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(reaction: ReactionPattern.Independent));
            HeroCombatant enemy = Combatant("enemy", 1, new SimVec2(100, 0), Stats());
            var ctx = new FakeCombatContext(self, enemy);

            Assert.IsNull(HeroRoleEvaluator.GetReactionTarget(self, ctx));
        }

        [Test]
        public void Protector_WithinTimeout_TargetsAttacker_Expired_ReturnsNull()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(reaction: ReactionPattern.Protector));
            HeroCombatant ally = Combatant("ally", 0, new SimVec2(50, 0), Stats());
            HeroCombatant attacker = Combatant("attacker", 1, new SimVec2(200, 0), Stats());
            ally.LastAttackedBy = attacker;
            ally.AttackedRecency = 5f;
            var ctx = new FakeCombatContext(self, ally, attacker);

            Assert.AreEqual(attacker, HeroRoleEvaluator.GetReactionTarget(self, ctx));

            // Recency counted down to 0 (>5s elapsed) -> no longer "recent".
            self.ReactionLockedTarget = null;
            self.ReactionLockRemaining = 0f;
            ally.AttackedRecency = 0f;
            Assert.IsNull(HeroRoleEvaluator.GetReactionTarget(self, ctx));
        }

        [Test]
        public void Protector_TriggersOnEvadedAttack()
        {
            // Decision E2: LastAttackedBy is set even when the hit was evaded, so
            // a dodging ally is still protected. Here we model that state directly.
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(reaction: ReactionPattern.Protector));
            HeroCombatant ally = Combatant("ally", 0, new SimVec2(50, 0), Stats(evadeChance: 100f));
            HeroCombatant attacker = Combatant("attacker", 1, new SimVec2(200, 0), Stats());
            ally.LastAttackedBy = attacker;    // set on evade too
            ally.AttackedRecency = 5f;
            var ctx = new FakeCombatContext(self, ally, attacker);

            Assert.AreEqual(attacker, HeroRoleEvaluator.GetReactionTarget(self, ctx));
        }

        [Test]
        public void Assistant_FollowsNearestAllyCurrentTarget()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(reaction: ReactionPattern.Assistant));
            HeroCombatant ally = Combatant("ally", 0, new SimVec2(50, 0), Stats());
            HeroCombatant allyTarget = Combatant("foe", 1, new SimVec2(300, 0), Stats());
            ally.CurrentTarget = allyTarget;
            var ctx = new FakeCombatContext(self, ally, allyTarget);

            Assert.AreEqual(allyTarget, HeroRoleEvaluator.GetReactionTarget(self, ctx));
        }

        [Test]
        public void Avenger_TargetsKillerOfDeadTeammate()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(reaction: ReactionPattern.Avenger));
            HeroCombatant deadAlly = Combatant("dead", 0, new SimVec2(50, 0), Stats(), currentHp: 0f);
            HeroCombatant killer = Combatant("killer", 1, new SimVec2(200, 0), Stats());
            deadAlly.LastKilledBy = killer;
            deadAlly.KilledRecency = 5f;
            var ctx = new FakeCombatContext(self, deadAlly, killer);

            Assert.AreEqual(killer, HeroRoleEvaluator.GetReactionTarget(self, ctx));
        }

        [Test]
        public void Opportunist_TargetsLowHpEnemyBelow30Percent()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(reaction: ReactionPattern.Opportunist));
            HeroCombatant healthy = Combatant("healthy", 1, new SimVec2(100, 0), Stats(maxHp: 100f), currentHp: 90f);
            HeroCombatant weak = Combatant("weak", 1, new SimVec2(400, 0), Stats(maxHp: 100f), currentHp: 20f);
            var ctx = new FakeCombatContext(self, healthy, weak);

            Assert.AreEqual(weak, HeroRoleEvaluator.GetReactionTarget(self, ctx));

            // No enemy below 30% -> null.
            weak.CurrentHp = 50f;
            self.ReactionLockedTarget = null;
            self.ReactionLockRemaining = 0f;
            Assert.IsNull(HeroRoleEvaluator.GetReactionTarget(self, ctx));
        }

        [Test]
        public void ReactionLock_HoldsUntilExpiry()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(reaction: ReactionPattern.Opportunist));
            HeroCombatant weak = Combatant("weak", 1, new SimVec2(100, 0), Stats(maxHp: 100f), currentHp: 10f);
            var ctx = new FakeCombatContext(self, weak);

            HeroCombatant first = HeroRoleEvaluator.GetReactionTarget(self, ctx);
            Assert.AreEqual(weak, first);
            Assert.Greater(self.ReactionLockRemaining, 0f); // lock set

            // While locked, re-evaluation returns the SAME locked target even if
            // the enemy's HP rose above the opportunist threshold.
            weak.CurrentHp = 90f;
            Assert.AreEqual(weak, HeroRoleEvaluator.GetReactionTarget(self, ctx));

            // Lock expired -> re-evaluate; no qualifying enemy now -> null.
            self.ReactionLockRemaining = 0f;
            Assert.IsNull(HeroRoleEvaluator.GetReactionTarget(self, ctx));
        }

        // Builds a team0 self at origin with the given role target, plus the
        // provided enemies, returning both self and the fake context.
        private static HeroCombatant Self(TargetPriority target, HeroCombatant enemyA, out FakeCombatContext ctx)
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(target: target));
            ctx = new FakeCombatContext(self, enemyA);
            return self;
        }

        private static HeroCombatant Self(TargetPriority target, HeroCombatant enemyA, HeroCombatant enemyB, out FakeCombatContext ctx)
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(target: target));
            ctx = new FakeCombatContext(self, enemyA, enemyB);
            return self;
        }

        private static HeroCombatant Self(TargetPriority target, HeroCombatant enemyA, HeroCombatant enemyB,
            HeroCombatant enemyC, out FakeCombatContext ctx)
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(target: target));
            ctx = new FakeCombatContext(new List<HeroCombatant> { self, enemyA, enemyB, enemyC });
            return self;
        }
    }
}
