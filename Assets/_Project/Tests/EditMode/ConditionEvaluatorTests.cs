using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.CombatAiTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-ai spec §14 B — tactic-slot condition evaluation (HP + Distance,
    /// squared-distance comparison, improvement I2).
    /// </summary>
    public class ConditionEvaluatorTests
    {
        private static TacticSlot HpSlot(Comparator cmp, TacticTarget target, int param) => new TacticSlot
        {
            SlotIndex = 0, ConditionId = 1, ConditionCategory = ConditionCategory.HP,
            ConditionComparator = cmp, ConditionTarget = target, ConditionParam = param,
            ActionId = 1, ActionCategory = ActionCategory.Attack, ActionSelector = TargetSelector.Nearest,
            Enabled = true, UtilityScore = 1f,
        };

        private static TacticSlot DistanceSlot(Comparator cmp, TacticTarget target, int meters) => new TacticSlot
        {
            SlotIndex = 0, ConditionId = 5, ConditionCategory = ConditionCategory.Distance,
            ConditionComparator = cmp, ConditionTarget = target, ConditionParam = meters,
            ActionId = 1, ActionCategory = ActionCategory.Attack, ActionSelector = TargetSelector.Nearest,
            Enabled = true, UtilityScore = 1f,
        };

        [Test]
        public void Hp_SelfLessThan_True()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(maxHp: 100f), currentHp: 50f);
            var ctx = new FakeCombatContext(self);

            TacticSlot slot = HpSlot(Comparator.LessThan, TacticTarget.Self, 60);
            Assert.IsTrue(ConditionEvaluator.Eval(in slot, self, ctx)); // 50% < 60%
        }

        [Test]
        public void Hp_EnemyLessThan_UsesNearestEnemy()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats());
            HeroCombatant enemy = Combatant("enemy", 1, new SimVec2(100, 0), Stats(maxHp: 100f), currentHp: 20f);
            var ctx = new FakeCombatContext(self, enemy);

            TacticSlot slot = HpSlot(Comparator.LessThan, TacticTarget.Enemy, 30);
            Assert.IsTrue(ConditionEvaluator.Eval(in slot, self, ctx)); // enemy 20% < 30%
        }

        [Test]
        public void Distance_MeterConversion_SquaredCompare_True()
        {
            // self(0,0), enemy 300 sim units (=3m) away; param 5m -> 500 sim.
            // 300^2 < 500^2 -> true, verified without a sqrt (improvement I2).
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats());
            HeroCombatant enemy = Combatant("enemy", 1, new SimVec2(300, 0), Stats());
            var ctx = new FakeCombatContext(self, enemy);

            TacticSlot near = DistanceSlot(Comparator.LessThan, TacticTarget.Enemy, 5);
            Assert.IsTrue(ConditionEvaluator.Eval(in near, self, ctx));

            TacticSlot far = DistanceSlot(Comparator.LessThan, TacticTarget.Enemy, 2); // 200 sim; 300 !< 200
            Assert.IsFalse(ConditionEvaluator.Eval(in far, self, ctx));
        }

        [Test]
        public void ConditionId0_AlwaysTrue()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats());
            var ctx = new FakeCombatContext(self);

            TacticSlot slot = AttackSlot(0); // ConditionId 0
            Assert.IsTrue(ConditionEvaluator.Eval(in slot, self, ctx));
        }

        [Test]
        public void DeadSelf_False()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats(), currentHp: 0f);
            var ctx = new FakeCombatContext(self);

            TacticSlot slot = AttackSlot(0);
            Assert.IsFalse(ConditionEvaluator.Eval(in slot, self, ctx));
        }
    }
}
