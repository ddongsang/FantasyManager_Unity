using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.CombatAiTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-ai spec §14 C — target selectors (Nearest/LowestHP/HighestHP)
    /// through ActionExecutor + ICombatContext.SelectEnemy, tie-breaks, empties.
    /// </summary>
    public class SelectEnemyActionTests
    {
        [Test]
        public void Attack_Nearest_LowestHp_HighestHp()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats());
            HeroCombatant near = Combatant("near", 1, new SimVec2(100, 0), Stats(maxHp: 100f), currentHp: 80f);
            HeroCombatant far = Combatant("far", 1, new SimVec2(500, 0), Stats(maxHp: 100f), currentHp: 20f);
            var ctx = new FakeCombatContext(self, near, far);

            TacticSlot nearest = Slot(TargetSelector.Nearest);
            TacticSlot lowest = Slot(TargetSelector.LowestHP);
            TacticSlot highest = Slot(TargetSelector.HighestHP);
            Assert.AreEqual(near, ActionExecutor.ResolveTarget(in nearest, self, ctx));
            Assert.AreEqual(far, ActionExecutor.ResolveTarget(in lowest, self, ctx));
            Assert.AreEqual(near, ActionExecutor.ResolveTarget(in highest, self, ctx));
        }

        [Test]
        public void NoAliveEnemies_ReturnsNull()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats());
            HeroCombatant deadEnemy = Combatant("enemy", 1, new SimVec2(100, 0), Stats(), currentHp: 0f);
            var ctx = new FakeCombatContext(self, deadEnemy);

            Assert.IsNull(ctx.SelectEnemy(self, TargetSelector.Nearest));
            Assert.IsNull(ctx.SelectEnemy(self, TargetSelector.LowestHP));
        }

        [Test]
        public void NearestTie_BreaksByHeroIdAscending()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats());
            // Equidistant enemies -> HeroId "b" wins over "c".
            HeroCombatant c = Combatant("c", 1, new SimVec2(100, 0), Stats());
            HeroCombatant b = Combatant("b", 1, new SimVec2(-100, 0), Stats());
            var ctx = new FakeCombatContext(self, c, b);

            Assert.AreEqual(b, ctx.NearestEnemy(self));
        }

        [Test]
        public void NonAttackAction_ResolvesNull()
        {
            HeroCombatant self = Combatant("self", 0, new SimVec2(0, 0), Stats());
            HeroCombatant enemy = Combatant("enemy", 1, new SimVec2(100, 0), Stats());
            var ctx = new FakeCombatContext(self, enemy);

            TacticSlot nonAttack = Slot(TargetSelector.Nearest);
            nonAttack.ActionCategory = ActionCategory.None; // v1: only Attack resolves
            Assert.IsNull(ActionExecutor.ResolveTarget(in nonAttack, self, ctx));
        }

        private static TacticSlot Slot(TargetSelector selector) => AttackSlot(0, selector);
    }
}
