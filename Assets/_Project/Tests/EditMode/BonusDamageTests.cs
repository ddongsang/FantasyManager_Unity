using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.SkillTestSupport;
using static FantasyManager.Tests.EditMode.LeaderTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// deck-leader spec §11.1 BonusDamageTests (sim side, §8.3.2) — AttackResult.BonusDamage = rolled × (FocusFire
    /// bonus + ExecuteDamageUp term) × taken product: each alone, both, a constant buff alone (0), the taken product
    /// scaling the bonus (never above the final damage), the [0, final] safety clamp, the skill Damage part, DoT (no
    /// split — the execute term still applies to the DoT damage), no leader (0). Display rounding is FloatingTextRules' (L3).
    /// </summary>
    public class BonusDamageTests
    {
        private const float Rel = 1e-5f;

        private static void AssertBonus(float termSum, float mulSum, in AttackResult r, string msg)
        {
            // Damage = rolled × (1 + mulSum) → rolled = Damage / (1 + mulSum).
            float rolled = r.Damage / (1f + mulSum);
            Assert.AreEqual(rolled * termSum, r.BonusDamage, rolled * Rel, msg);
        }

        // L (listed first → acts first on equal speed) and A attack T; T can't hit back (range 1).
        private static (HeroCombatant l, HeroCombatant a, HeroCombatant t, LeaderRecorder rec) Scene(OpTactic op,
            LeaderTraitDef leaderTrait, float targetHp = 100000f)
        {
            HeroCombatant l = Unit("L", 0, 0f);
            HeroCombatant a = Unit("A", 0, 0f);
            HeroCombatant t = Unit("T", 1, 300f, maxHp: 100000f, currentHp: targetHp, range: 1f);
            l.LeaderTrait = leaderTrait;
            var rec = new LeaderRecorder();
            LeaderSim(Units(l, a, t), new TeamTactics(MoveTactic.None, op, "L"), TeamTactics.None, rec).Tick();
            return (l, a, t, rec);
        }

        [Test]
        public void FocusFireOnly_BonusIsTheFocusTerm_LeaderOwnHitNone()
        {
            var s = Scene(OpTactic.FocusFire, null);
            AttackResult a = s.rec.HitsBy(s.a)[0];
            AssertBonus(0.1f, 0.1f, in a, "A hits the leader's target: +0.1 split out");
            Assert.AreEqual(0f, s.rec.HitsBy(s.l)[0].BonusDamage, "the leader's own hit has no FocusFire bonus");
        }

        [Test]
        public void ExecuteOnly_BonusIsTheExecuteTerm()
        {
            var s = Scene(OpTactic.None, Def(LeaderEffectType.ExecuteDamageUp, 0.5f, 0.1f), targetHp: 40000f);
            AssertBonus(0.1f, 0.1f, s.rec.HitsBy(s.l)[0], "leader's own hit");
            AssertBonus(0.1f, 0.1f, s.rec.HitsBy(s.a)[0], "ally's hit");
        }

        [Test]
        public void FocusFireAndExecute_BothSplitOut()
        {
            var s = Scene(OpTactic.FocusFire, Def(LeaderEffectType.ExecuteDamageUp, 0.5f, 0.1f), targetHp: 40000f);
            AssertBonus(0.2f, 0.2f, s.rec.HitsBy(s.a)[0], "+0.1 focus + 0.1 execute");
            AssertBonus(0.1f, 0.1f, s.rec.HitsBy(s.l)[0], "leader: execute only");
        }

        [Test]
        public void ConstantBuffOnly_NoBonus()
        {
            var s = Scene(OpTactic.AllIn, Def(LeaderEffectType.MeleeDamageUp, 0.08f));
            Assert.AreEqual(0f, s.rec.HitsBy(s.a)[0].BonusDamage);
            Assert.AreEqual(0f, s.rec.HitsBy(s.l)[0].BonusDamage);
        }

        [Test]
        public void NoLeader_NoTactic_BonusZero()
        {
            var s = Scene(OpTactic.None, null, targetHp: 40000f);
            Assert.AreEqual(0f, s.rec.HitsBy(s.a)[0].BonusDamage);
        }

        // §8.3.2 (2026-11-25): the bonus share gets the same taken product T as the final damage, so it scales with
        // the target's reductions and never exceeds the final damage.
        [Test]
        public void TakenProduct_ScalesTheBonus_NeverAboveFinalDamage()
        {
            // Team0: FocusFire leader L with ExecuteDamageUp; Team1: T leads with an aura of −P2 on itself.
            foreach (float auraCut in new[] { 0.5f, 2f })
            {
                HeroCombatant l = Unit("L", 0, 0f);
                HeroCombatant a = Unit("A", 0, 0f);
                HeroCombatant t = Unit("T", 1, 300f, maxHp: 100000f, currentHp: 40000f, range: 1f);
                l.LeaderTrait = Def(LeaderEffectType.ExecuteDamageUp, 0.5f, 0.1f);
                t.LeaderTrait = Def(LeaderEffectType.LeaderAuraTakenDown, 400f, auraCut);
                var rec = new LeaderRecorder();
                LeaderSim(Units(l, a, t), new TeamTactics(MoveTactic.None, OpTactic.FocusFire, "L"), LeaderOnly("T"), rec).Tick();

                AttackResult r = rec.HitsBy(a)[0];
                Assert.LessOrEqual(r.BonusDamage, r.Damage, $"aura {auraCut}");
                if (auraCut >= 2f)
                {
                    Assert.AreEqual(0f, r.Damage, "1.2 × max(0, 1 − 2) = 0");
                    Assert.AreEqual(0f, r.BonusDamage);
                }
                else
                {
                    // Damage = r × 1.2 × 0.5, Bonus = r × 0.2 × 0.5 → Bonus = Damage × 0.2 / 1.2.
                    Assert.Greater(r.Damage, 0f);
                    Assert.AreEqual(r.Damage * (0.2f / 1.2f), r.BonusDamage, r.Damage * Rel, "the taken product scales the bonus too");
                }
            }
        }

        [Test]
        public void NegativeBonusFromData_ClampedToZero()
        {
            var s = Scene(OpTactic.None, Def(LeaderEffectType.ExecuteDamageUp, 0.5f, -0.05f), targetHp: 40000f);
            AttackResult r = s.rec.HitsBy(s.a)[0];
            Assert.Greater(r.Damage, 0f);
            Assert.AreEqual(0f, r.BonusDamage, "a negative bonus share is clamped to 0 (safety net)");
        }

        [Test]
        public void SkillDamagePart_CarriesTheBonus()
        {
            HeroCombatant l = Unit("L", 0, 0f);
            HeroCombatant t = Unit("T", 1, 300f, maxHp: 100000f, currentHp: 40000f, range: 1f);
            Equip(l, Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)), cooldown: 100f));
            l.LeaderTrait = Def(LeaderEffectType.ExecuteDamageUp, 0.5f, 0.1f);
            var rec = new LeaderRecorder();
            LeaderSim(Units(l, t), LeaderOnly("L"), TeamTactics.None, rec).Tick();

            Assert.AreEqual(1, rec.SkillHits.Count);
            AssertBonus(0.1f, 0.1f, rec.SkillHits[0].result, "skill Damage part");
        }

        [Test]
        public void Dot_NoSplit_ExecuteStillScalesTheTick()
        {
            HeroCombatant l = Unit("L", 0, 0f, range: 1f);
            HeroCombatant v = Unit("V", 1, 3000f, maxHp: 100000f, currentHp: 40000f, range: 1f);
            l.LeaderTrait = Def(LeaderEffectType.ExecuteDamageUp, 0.5f, 0.1f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(l, v), LeaderOnly("L"), TeamTactics.None, rec);
            v.ApplyDot(99, 50f, 30, 1, l);
            sim.Tick();

            Assert.AreEqual(1, rec.Dots.Count);
            Assert.AreEqual(55f, rec.Dots[0].damage, 1e-3f, "50 × (1 + 0.1) — OnDotTick carries no bonus split (v1)");
            Assert.AreEqual(0, rec.Resolved.Count + rec.SkillHits.Count, "no AttackResult for a DoT tick");
        }
    }
}
