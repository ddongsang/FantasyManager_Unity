using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// skills spec §14.2 "발동" — SkillTargeting in isolation over a FakeCombatContext: the five auto rules
    /// (met / not met), the heal full-HP filter, the tactic-slot path (first satisfied slot, fall-through,
    /// other slot kinds ignored), the §8.3 selector table per side, and RNG non-consumption (adding a skill
    /// slot never changes BehaviorEvaluator's attack draw).
    /// </summary>
    public class SkillTargetingTests
    {
        private static SkillDef EnemySkill(float range = 500f, SkillAutoRule rule = SkillAutoRule.TargetInRange) =>
            Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)), range: range, rule: rule);

        private static SkillDef HealSkill(SkillAutoRule rule = SkillAutoRule.AllyHpBelow, float param = 70f) =>
            Skill(3, Fxs(Fx(SkillEffectType.Heal, power: 1f)), side: SkillTargetSide.Ally, range: 300f, rule: rule, autoParam: param);

        private static SkillDef ShieldSkill() =>
            Skill(4, Fxs(Fx(SkillEffectType.Shield, power: 1f, duration: 5f)), side: SkillTargetSide.Ally, range: 600f,
                rule: SkillAutoRule.AllyRecentlyAttacked);

        private static SkillDef TauntSkill(float param = 1f) =>
            Skill(7, Fxs(Fx(SkillEffectType.Taunt, duration: 3f)), side: SkillTargetSide.Self, radius: 300f,
                center: RadiusCenter.Caster, rule: SkillAutoRule.EnemiesInRadius, autoParam: param);

        private static SkillDef HasteSkill() =>
            Skill(5, Fxs(Fx(SkillEffectType.StatMod, EffectScope.Caster, duration: 4f, stat: StatKind.MoveSpeed, mul: 1.4f)),
                side: SkillTargetSide.Self, rule: SkillAutoRule.HasTarget);

        // ── §8.2 auto rules ──────────────────────────────────────────────

        [Test]
        public void Auto_TargetInRange()
        {
            HeroCombatant c = Unit("c", 0, 0f);
            HeroCombatant e = Unit("e", 1, 400f);
            var ctx = new FakeCombatContext(c, e);

            c.CurrentTarget = e;
            Assert.AreSame(e, SkillTargeting.AutoTarget(c, EnemySkill(), ctx));

            e.Position = new SimVec2(600f, 0f);
            Assert.IsNull(SkillTargeting.AutoTarget(c, EnemySkill(), ctx), "out of skill range → no intent");

            e.Position = new SimVec2(400f, 0f);
            e.CurrentHp = 0f;
            Assert.IsNull(SkillTargeting.AutoTarget(c, EnemySkill(), ctx), "dead target");

            c.CurrentTarget = null;
            Assert.IsNull(SkillTargeting.AutoTarget(c, EnemySkill(), ctx));
        }

        [Test]
        public void Auto_TargetInRange_RangeZeroUsesAttackRange()
        {
            HeroCombatant c = Unit("c", 0, 0f, range: 450f);
            HeroCombatant e = Unit("e", 1, 450f);
            var ctx = new FakeCombatContext(c, e);
            c.CurrentTarget = e;

            Assert.AreSame(e, SkillTargeting.AutoTarget(c, EnemySkill(range: 0f), ctx), "boundary inclusive");
            e.Position = new SimVec2(451f, 0f);
            Assert.IsNull(SkillTargeting.AutoTarget(c, EnemySkill(range: 0f), ctx));
        }

        [Test]
        public void Auto_AllyHpBelow_LowestRatio_SelfIncluded()
        {
            HeroCombatant c = Unit("c", 0, 0f, maxHp: 1000f);
            HeroCombatant b = Unit("b", 0, 100f, maxHp: 1000f, currentHp: 800f);
            HeroCombatant e = Unit("e", 1, 5000f, maxHp: 1000f, currentHp: 10f); // enemies never count
            var ctx = new FakeCombatContext(c, b, e);

            Assert.IsNull(SkillTargeting.AutoTarget(c, HealSkill(), ctx), "80% is not below 70");

            b.CurrentHp = 600f;
            Assert.AreSame(b, SkillTargeting.AutoTarget(c, HealSkill(), ctx));

            c.CurrentHp = 500f;
            Assert.AreSame(c, SkillTargeting.AutoTarget(c, HealSkill(), ctx), "self included, lowest ratio wins");
        }

        [Test]
        public void Auto_AllyRecentlyAttacked_LowestRatioAmongRecent()
        {
            HeroCombatant c = Unit("c", 0, 0f, maxHp: 1000f);
            HeroCombatant b = Unit("b", 0, 100f, maxHp: 1000f, currentHp: 900f);
            HeroCombatant d = Unit("d", 0, 200f, maxHp: 1000f, currentHp: 700f);
            HeroCombatant x = Unit("x", 0, 300f, maxHp: 1000f, currentHp: 100f); // lowest, but not recently attacked
            var ctx = new FakeCombatContext(c, b, d, x);

            Assert.IsNull(SkillTargeting.AutoTarget(c, ShieldSkill(), ctx), "nobody recently attacked");

            b.AttackedRecency = 2f;
            d.AttackedRecency = 1f;
            Assert.AreSame(d, SkillTargeting.AutoTarget(c, ShieldSkill(), ctx));

            // Heal filter: a heal skill skips a full-HP recently-attacked ally.
            HeroCombatant full = Unit("f", 0, 0f, maxHp: 1000f);
            full.AttackedRecency = 1f;
            var ctx2 = new FakeCombatContext(full);
            Assert.AreSame(full, SkillTargeting.AutoTarget(full, ShieldSkill(), ctx2), "shield: no full-HP filter");
            Assert.IsNull(SkillTargeting.AutoTarget(full, HealSkill(SkillAutoRule.AllyRecentlyAttacked), ctx2), "heal: full HP filtered");
        }

        [Test]
        public void Auto_HasTarget()
        {
            HeroCombatant c = Unit("c", 0, 0f);
            HeroCombatant e = Unit("e", 1, 5000f);
            var ctx = new FakeCombatContext(c, e);

            Assert.IsNull(SkillTargeting.AutoTarget(c, HasteSkill(), ctx));
            c.CurrentTarget = e;
            Assert.AreSame(c, SkillTargeting.AutoTarget(c, HasteSkill(), ctx), "Self skill → the caster, range irrelevant");
            e.CurrentHp = 0f;
            Assert.IsNull(SkillTargeting.AutoTarget(c, HasteSkill(), ctx));
        }

        [Test]
        public void Auto_EnemiesInRadius()
        {
            HeroCombatant c = Unit("c", 0, 0f);
            HeroCombatant e1 = Unit("e1", 1, 300f);
            HeroCombatant e2 = Unit("e2", 1, 301f);
            var ctx = new FakeCombatContext(c, e1, e2);

            Assert.IsNull(SkillTargeting.AutoTarget(c, TauntSkill(2f), ctx), "one enemy within 300 (e2 at 301 is out)");
            e2.Position = new SimVec2(0f, 300f);
            Assert.AreSame(c, SkillTargeting.AutoTarget(c, TauntSkill(2f), ctx));
            Assert.AreSame(c, SkillTargeting.AutoTarget(c, TauntSkill(1f), ctx));
        }

        [Test]
        public void Auto_None_NeverCasts()
        {
            HeroCombatant c = Unit("c", 0, 0f);
            HeroCombatant e = Unit("e", 1, 100f);
            c.CurrentTarget = e;
            Assert.IsNull(SkillTargeting.AutoTarget(c, EnemySkill(rule: SkillAutoRule.None), new FakeCombatContext(c, e)));
        }

        // ── §8.3 tactic-slot path ────────────────────────────────────────

        [Test]
        public void Slot_FirstSatisfiedSlotWins_NullFallsThrough_OtherKindIgnored()
        {
            HeroCombatant c = Unit("c", 0, 0f, maxHp: 1000f);
            HeroCombatant e1 = Unit("e1", 1, 400f, maxHp: 1000f, currentHp: 900f);
            HeroCombatant e2 = Unit("e2", 1, 450f, maxHp: 1000f, currentHp: 100f);
            HeroCombatant far = Unit("e3", 1, 900f, maxHp: 1000f);
            var ctx = new FakeCombatContext(c, e1, e2, far);
            c.CurrentTarget = far; // engaged out of the 500 skill range

            c.TacticSlots = new[]
            {
                // slot 0: HP Self < 10 → false
                SkillSlot(0, ActionCategory.GeneticSkill, TargetSelector.Nearest, conditionId: 1,
                    condCategory: ConditionCategory.HP, comparator: Comparator.LessThan, condTarget: TacticTarget.Self, param: 10),
                // slot 1: always, Default → engaged out of range → null → falls through
                SkillSlot(1, ActionCategory.GeneticSkill, TargetSelector.Default),
                // slot 2: a ClassSkill slot — never consulted for the genetic slot
                SkillSlot(2, ActionCategory.ClassSkill, TargetSelector.Nearest),
                // slot 3: always, LowestHP → e2
                SkillSlot(3, ActionCategory.GeneticSkill, TargetSelector.LowestHP),
            };
            Equip(c, EnemySkill(), null);

            Assert.IsFalse(c.Skills[0].AutoEnabled);
            Assert.AreSame(e2, SkillTargeting.Decide(c, c.Skills[0], ctx));

            // Only a ClassSkill slot → the genetic slot is auto and its slot path finds nothing.
            c.TacticSlots = new[] { SkillSlot(0, ActionCategory.ClassSkill, TargetSelector.Nearest) };
            c.RecomputeSkillAuto();
            Assert.IsTrue(c.Skills[0].AutoEnabled);
            Assert.IsNull(SkillTargeting.SlotTarget(c, c.Skills[0], ctx));
        }

        [Test]
        public void Slot_DisabledSlotIsSkipped()
        {
            HeroCombatant c = Unit("c", 0, 0f);
            HeroCombatant e = Unit("e", 1, 100f);
            c.TacticSlots = new[] { SkillSlot(0, ActionCategory.GeneticSkill, TargetSelector.Nearest, enabled: false) };
            Equip(c, EnemySkill());

            Assert.IsFalse(c.Skills[0].AutoEnabled, "manager-controlled even when disabled");
            Assert.IsNull(SkillTargeting.Decide(c, c.Skills[0], new FakeCombatContext(c, e)));
        }

        [Test]
        public void Selector_EnemySide()
        {
            HeroCombatant c = Unit("c", 0, 0f);
            HeroCombatant near = Unit("n", 1, 200f, maxHp: 1000f, currentHp: 900f);
            HeroCombatant weak = Unit("w", 1, 400f, maxHp: 5000f, currentHp: 300f); // lowest ABSOLUTE HP
            var ctx = new FakeCombatContext(c, near, weak);
            SkillDef s = EnemySkill(range: 500f);
            c.CurrentTarget = weak;

            Assert.AreSame(weak, SkillTargeting.ResolveSelector(c, s, TargetSelector.Default, ctx), "Default = engaged");
            Assert.AreSame(weak, SkillTargeting.ResolveSelector(c, s, TargetSelector.LowestHP, ctx));
            Assert.AreSame(near, SkillTargeting.ResolveSelector(c, s, TargetSelector.Nearest, ctx));
            Assert.IsNull(SkillTargeting.ResolveSelector(c, s, TargetSelector.HighestHP, ctx), "outside the skill selector table");

            weak.Position = new SimVec2(700f, 0f);
            Assert.IsNull(SkillTargeting.ResolveSelector(c, s, TargetSelector.LowestHP, ctx), "enemy skills never approach");
            Assert.IsNull(SkillTargeting.ResolveSelector(c, s, TargetSelector.Default, ctx));
        }

        [Test]
        public void Selector_AllySide()
        {
            HeroCombatant c = Unit("c", 0, 0f, maxHp: 1000f, currentHp: 900f);
            HeroCombatant near = Unit("n", 0, 100f, maxHp: 1000f, currentHp: 950f);
            HeroCombatant hurt = Unit("h", 0, 2000f, maxHp: 1000f, currentHp: 400f);
            var ctx = new FakeCombatContext(c, near, hurt);
            SkillDef heal = HealSkill();

            Assert.AreSame(hurt, SkillTargeting.ResolveSelector(c, heal, TargetSelector.Default, ctx),
                "Default = AllyHpBelow's pick, no threshold; out of range is fine (approach)");
            Assert.AreSame(hurt, SkillTargeting.ResolveSelector(c, heal, TargetSelector.LowestHP, ctx));
            Assert.AreSame(near, SkillTargeting.ResolveSelector(c, heal, TargetSelector.Nearest, ctx), "nearest excluding self");

            // Default for an AllyRecentlyAttacked skill only considers recently attacked allies.
            near.AttackedRecency = 1f;
            Assert.AreSame(near, SkillTargeting.ResolveSelector(c, ShieldSkill(), TargetSelector.Default, ctx));

            // Alone → Nearest falls back to self.
            HeroCombatant solo = Unit("s", 0, 0f, maxHp: 1000f, currentHp: 500f);
            Assert.AreSame(solo, SkillTargeting.ResolveSelector(solo, heal, TargetSelector.Nearest, new FakeCombatContext(solo)));
        }

        [Test]
        public void Selector_SelfSide_TauntNeedsAnEnemyInRadius()
        {
            HeroCombatant c = Unit("c", 0, 0f);
            HeroCombatant e = Unit("e", 1, 1000f);
            var ctx = new FakeCombatContext(c, e);

            Assert.AreSame(c, SkillTargeting.ResolveSelector(c, HasteSkill(), TargetSelector.LowestHP, ctx));
            Assert.AreSame(c, SkillTargeting.ResolveSelector(c, HasteSkill(), TargetSelector.Nearest, ctx));
            Assert.IsNull(SkillTargeting.ResolveSelector(c, TauntSkill(), TargetSelector.Default, ctx), "no enemy within 300 → no empty cast");

            e.Position = new SimVec2(250f, 0f);
            Assert.AreSame(c, SkillTargeting.ResolveSelector(c, TauntSkill(), TargetSelector.Default, ctx));
        }

        // ── S2: skill slots never touch the WeightedPick stream ──────────

        [Test]
        public void SkillSlot_DoesNotChangeBehaviorDraw()
        {
            for (uint seed = 1; seed <= 32; seed++)
            {
                HeroCombatant withSkill = Unit("c", 0, 0f,
                    role: new HeroRoleAssignment(PositionBehavior.None, TargetPriority.Nearest, ReactionPattern.None),
                    slots: new[]
                    {
                        CombatAiTestSupport.AttackSlot(0, TargetSelector.LowestHP),
                        SkillSlot(1, ActionCategory.GeneticSkill, TargetSelector.Nearest),
                        SkillSlot(2, ActionCategory.ClassSkill, TargetSelector.Default),
                    });
                HeroCombatant without = Unit("c", 0, 0f,
                    role: new HeroRoleAssignment(PositionBehavior.None, TargetPriority.Nearest, ReactionPattern.None),
                    slots: new[] { CombatAiTestSupport.AttackSlot(0, TargetSelector.LowestHP) });
                HeroCombatant near = Unit("n", 1, 100f, maxHp: 1000f);
                HeroCombatant weak = Unit("w", 1, 500f, maxHp: 1000f, currentHp: 100f);

                var rngA = new CombatRng(seed);
                CombatRng rngB = rngA;
                HeroCombatant tA = BehaviorEvaluator.EvaluateTarget(withSkill, new FakeCombatContext(withSkill, near, weak), ref rngA);
                HeroCombatant tB = BehaviorEvaluator.EvaluateTarget(without, new FakeCombatContext(without, near, weak), ref rngB);

                Assert.AreSame(tB, tA, $"seed {seed}");
                Assert.AreEqual(rngB.NextUInt(), rngA.NextUInt(), $"seed {seed}: identical draw count");
            }
        }
    }
}
