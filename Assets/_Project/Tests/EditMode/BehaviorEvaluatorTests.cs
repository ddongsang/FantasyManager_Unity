using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.CombatAiTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-ai spec §14 F — three-tier candidate sum + WeightedPick, stance
    /// multiplier resolution, slot-weight clamp, and the "no candidate = no
    /// draw" stream-preservation rule.
    /// </summary>
    public class BehaviorEvaluatorTests
    {
        [Test]
        public void Candidates_SlotPlusRole_WeightedPickDeterministic()
        {
            HeroCombatant BuildSelf() =>
                Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(target: TargetPriority.HighestHP),
                    slots: new[] { AttackSlot(0, TargetSelector.Nearest) });

            HeroCombatant nearLowHp = Combatant("e1", 1, new SimVec2(100, 0), Stats(maxHp: 100f), currentHp: 30f);
            HeroCombatant farHighHp = Combatant("e2", 1, new SimVec2(500, 0), Stats(maxHp: 100f), currentHp: 100f);

            HeroCombatant self1 = BuildSelf();
            var ctx1 = new FakeCombatContext(self1, nearLowHp, farHighHp);
            var rng1 = CombatRng.ForRound(42, 1);
            HeroCombatant pick1 = BehaviorEvaluator.EvaluateTarget(self1, ctx1, ref rng1);

            HeroCombatant self2 = BuildSelf();
            var ctx2 = new FakeCombatContext(self2, nearLowHp, farHighHp);
            var rng2 = CombatRng.ForRound(42, 1);
            HeroCombatant pick2 = BehaviorEvaluator.EvaluateTarget(self2, ctx2, ref rng2);

            Assert.IsNotNull(pick1);
            Assert.AreEqual(pick1.HeroId, pick2.HeroId); // same seed -> same pick
        }

        [Test]
        public void NoCandidates_ReturnsNull_WithoutConsumingRng()
        {
            // Role-less, slot-less combatant -> n == 0 -> WeightedPick is never
            // called, so the stream is untouched (preserves phase-4 determinism).
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role());
            HeroCombatant enemy = Combatant("enemy", 1, new SimVec2(100, 0), Stats());
            var ctx = new FakeCombatContext(self, enemy);

            var rng = CombatRng.ForRound(7, 1);
            var untouched = CombatRng.ForRound(7, 1);

            Assert.IsNull(BehaviorEvaluator.EvaluateTarget(self, ctx, ref rng));
            Assert.AreEqual(untouched.NextUInt(), rng.NextUInt()); // no draw was consumed
        }

        [Test]
        public void Stance_HoldMul_ResolvedFromTable()
        {
            var provider = new StanceOnlyProvider(
                new Data.TeamInstructionData { Id = 1, Category = "CombatStance", Value = "Balanced", HoldMul = 0.85f },
                new Data.TeamInstructionData { Id = 2, Category = "CombatStance", Value = "Aggressive", HoldMul = 0.5f },
                new Data.TeamInstructionData { Id = 3, Category = "CombatStance", Value = "Defensive", HoldMul = 1.0f });

            Assert.AreEqual(0.85f, TeamStanceEvaluator.ResolveHoldMul(provider, CombatStance.Balanced));
            Assert.AreEqual(0.5f, TeamStanceEvaluator.ResolveHoldMul(provider, CombatStance.Aggressive));
            Assert.AreEqual(1.0f, TeamStanceEvaluator.ResolveHoldMul(provider, CombatStance.Defensive));

            var empty = new StanceOnlyProvider();
            Assert.AreEqual(1.0f, TeamStanceEvaluator.ResolveHoldMul(empty, CombatStance.Aggressive)); // missing -> Balanced
        }

        [Test]
        public void Stance_DoesNotAffectWeightedPick()
        {
            // Stance is a movement lever, not a target-utility multiplier: the
            // same candidates + seed must yield the same pick and consume the
            // same single draw regardless of HoldMul (design correction).
            HeroCombatant BuildSelf() =>
                Combatant("self", 0, new SimVec2(0, 0), Stats(), role: Role(target: TargetPriority.HighestHP),
                    slots: new[] { AttackSlot(0, TargetSelector.Nearest) });
            HeroCombatant near = Combatant("e1", 1, new SimVec2(100, 0), Stats(maxHp: 100f), currentHp: 30f);
            HeroCombatant far = Combatant("e2", 1, new SimVec2(500, 0), Stats(maxHp: 100f), currentHp: 100f);

            HeroCombatant s1 = BuildSelf();
            var ctxAggr = new FakeCombatContext(s1, near, far) { Team0HoldMul = 0.5f };
            var rngA = CombatRng.ForRound(99, 1);
            HeroCombatant pickAggr = BehaviorEvaluator.EvaluateTarget(s1, ctxAggr, ref rngA);

            HeroCombatant s2 = BuildSelf();
            var ctxDef = new FakeCombatContext(s2, near, far) { Team0HoldMul = 1.0f };
            var rngD = CombatRng.ForRound(99, 1);
            HeroCombatant pickDef = BehaviorEvaluator.EvaluateTarget(s2, ctxDef, ref rngD);

            Assert.AreEqual(pickAggr.HeroId, pickDef.HeroId);  // stance-independent pick
            Assert.AreEqual(rngA.NextUInt(), rngD.NextUInt());  // same stream position (1 draw each)
        }

        [Test]
        public void SlotWeight_LinearClamp()
        {
            CombatTuning t = CombatTuning.Default;
            Assert.AreEqual(1.5f, BehaviorEvaluator.SlotWeight(0, in t), 1e-4f);
            Assert.AreEqual(0.8f, BehaviorEvaluator.SlotWeight(7, in t), 1e-4f);
            Assert.AreEqual(0.1f, BehaviorEvaluator.SlotWeight(100, in t), 1e-4f); // clamped to min
        }
    }
}
