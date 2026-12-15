using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// hero-roster spec §10.12 "순수 규칙" — the R3 leader rules (R3b) without a sim: H1 leader only, A2 ranged / melee,
    /// L4 projectile flag × damage kind, L2 skill only (basic 0, DoT 0), F1 운영 5종 + None (FocusFire / AllIn / LastStand
    /// shares, burst amplification + floor, Preserve threshold 50% inclusive / leader dead → tactic threshold), G3 pick
    /// (max HP, TeamSlot tie, living only) and the mark as the LAST taken factor, B4 judgement (exactly 50% on, above off,
    /// dead excluded, retreating / airborne included), M1 match, G4 factor, M2 tag match, J2 recipient, and "leader dead → 0"
    /// for every term.
    /// </summary>
    public class LeaderR3RulesTests
    {
        private const float Eps = 1e-5f;
        private static readonly TeamTacticTuning Tun = TeamTacticTuning.Default;

        private static LeaderTraitDef Def(LeaderEffectType type, float p1 = 0f, float p2 = 0f, float p3 = 0f) =>
            new LeaderTraitDef(9, type, p1, p2, p3);

        private static LeaderSide Side(HeroCombatant leader, LeaderTraitDef def)
        {
            leader.LeaderTrait = def;
            return new LeaderSide(leader, def);
        }

        private static TacticSide Tactic(MoveTactic move = MoveTactic.None, OpTactic op = OpTactic.None,
            HeroCombatant leader = null) => new TacticSide(move, op, leader);

        private static SkillDef Tagged(int id, SkillTag tag1, SkillTag tag2 = SkillTag.None) =>
            new SkillDef(id, id, "S" + id, SkillTargetSide.Enemy, SkillDelivery.Instant, 0f, 0f, 0f, RadiusCenter.Target,
                10f, SkillAutoRule.TargetInRange, 0f, Fxs(Fx(SkillEffectType.Damage, power: 1f)),
                tag1: tag1, tag2: tag2);

        // Full R3 DamageMul with no mark.
        private static float Mul(HeroCombatant attacker, HeroCombatant target, TacticDamageKind kind, bool projectile,
            in TacticSide atk, in TacticSide tgt, in LeaderSide atkLead, in LeaderSide tgtLead, List<HeroCombatant> all,
            out DamageTerms terms)
        {
            LeaderSide none = default;
            return TeamTacticRules.DamageMul(attacker, target, kind, projectile, in atk, in tgt, in atkLead, in tgtLead,
                in none, null, 0f, all, in Tun, out terms);
        }

        // ── H1 / A2 taken terms ──────────────────────────────────────────

        [Test]
        public void LeaderTakenDown_LeaderOnly()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant ally = Unit("A", 0, 0f);
            LeaderSide side = Side(leader, Def(LeaderEffectType.LeaderTakenDown, 0.15f));

            Assert.AreEqual(-0.15f, LeaderRules.TakenTerm(leader, in side));
            Assert.AreEqual(0f, LeaderRules.TakenTerm(ally, in side), "an ally is not the leader");

            // With the FocusFire leader cost (+0.2): 1.2 × 0.85 (§10.5.2).
            HeroCombatant e = Unit("E", 1, 100f);
            var all = new List<HeroCombatant> { leader, ally, e };
            TacticSide focus = Tactic(op: OpTactic.FocusFire, leader: leader), neutral = Tactic();
            LeaderSide none = default;
            Assert.AreEqual(1.2f * 0.85f, Mul(e, leader, TacticDamageKind.BasicAttack, false, in neutral, in focus, in none,
                in side, all, out _), Eps);

            leader.CurrentHp = 0f;
            Assert.AreEqual(0f, LeaderRules.TakenTerm(leader, in side), "leader dead → 0");
        }

        [Test]
        public void RangedTakenDown_RangedAlliesOnly()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant ranged = Unit("R", 0, 0f, projectileSpeed: 1000f);
            LeaderSide side = Side(leader, Def(LeaderEffectType.RangedTakenDown, 0.1f));

            Assert.AreEqual(-0.1f, LeaderRules.TakenTerm(ranged, in side));
            Assert.AreEqual(0f, LeaderRules.TakenTerm(leader, in side), "melee (the leader too)");
            leader.CurrentHp = 0f;
            Assert.AreEqual(0f, LeaderRules.TakenTerm(ranged, in side), "leader dead → 0");
        }

        // ── L4 / L2 given terms ──────────────────────────────────────────

        [Test]
        public void ProjectileDamageUp_OnlyWithTheProjectileFlag_AnyKind()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant target = Unit("T", 1, 100f);
            LeaderSide side = Side(leader, Def(LeaderEffectType.ProjectileDamageUp, 0.08f));

            Assert.AreEqual(0.08f, LeaderRules.GivenTerm(leader, target, in side, 0f, TacticDamageKind.BasicAttack, true, 0f));
            Assert.AreEqual(0.08f, LeaderRules.GivenTerm(leader, target, in side, 0f, TacticDamageKind.Skill, true, 0f));
            Assert.AreEqual(0f, LeaderRules.GivenTerm(leader, target, in side, 0f, TacticDamageKind.BasicAttack, false, 0f));
            Assert.AreEqual(0f, LeaderRules.GivenTerm(leader, target, in side, 0f, TacticDamageKind.DoT, false, 0f));
            Assert.AreEqual(0f, LeaderRules.GivenTerm(leader, target, in side, 0f), "the legacy overload = not a projectile");

            var all = new List<HeroCombatant> { leader, target };
            TacticSide neutral = Tactic();
            LeaderSide none = default;
            Assert.AreEqual(1.08f, Mul(leader, target, TacticDamageKind.BasicAttack, true, in neutral, in neutral, in side,
                in none, all, out DamageTerms terms), Eps);
            Assert.AreEqual(0.08f, terms.LeaderGiven, Eps);
            Assert.AreEqual(1f, Mul(leader, target, TacticDamageKind.BasicAttack, false, in neutral, in neutral, in side,
                in none, all, out _), "melee → exactly 1");

            leader.CurrentHp = 0f;
            Assert.AreEqual(0f, LeaderRules.GivenTerm(leader, target, in side, 0f, TacticDamageKind.BasicAttack, true, 0f));
        }

        [Test]
        public void SkillDamageUp_SkillOnly_BasicAndDotZero()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant target = Unit("T", 1, 100f);
            LeaderSide side = Side(leader, Def(LeaderEffectType.SkillDamageUp, 0.1f));

            Assert.AreEqual(0.1f, LeaderRules.GivenTerm(leader, target, in side, 0f, TacticDamageKind.Skill, false, 0f));
            Assert.AreEqual(0.1f, LeaderRules.GivenTerm(leader, target, in side, 0f, TacticDamageKind.Skill, true, 0f));
            Assert.AreEqual(0f, LeaderRules.GivenTerm(leader, target, in side, 0f, TacticDamageKind.BasicAttack, false, 0f));
            Assert.AreEqual(0f, LeaderRules.GivenTerm(leader, target, in side, 0f, TacticDamageKind.DoT, false, 0f));
            leader.CurrentHp = 0f;
            Assert.AreEqual(0f, LeaderRules.GivenTerm(leader, target, in side, 0f, TacticDamageKind.Skill, false, 0f));
        }

        // ── F1 OpTacticAmplify ───────────────────────────────────────────

        [Test]
        public void OpTacticAmplify_DamageShares_PerOpTactic()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant attacker = Unit("A", 0, 0f);
            HeroCombatant fallen = Unit("D", 0, 0f, currentHp: 0f);
            HeroCombatant target = Unit("T", 1, 100f);
            var all = new List<HeroCombatant> { leader, attacker, fallen, target };
            LeaderSide amp = Side(leader, Def(LeaderEffectType.OpTacticAmplify, 1.5f, 0.5f));
            TacticSide neutral = Tactic();
            LeaderSide none = default;

            // FocusFire: 0.1 + 0.1 × 0.5 = 0.15 — the share is reported as LeaderFocus (orange "+N").
            leader.CurrentTarget = target;
            TacticSide focus = Tactic(op: OpTactic.FocusFire, leader: leader);
            Assert.AreEqual(1.15f, Mul(attacker, target, TacticDamageKind.BasicAttack, false, in focus, in neutral, in amp,
                in none, all, out DamageTerms ft), Eps);
            Assert.AreEqual(0.1f, ft.FocusBonus, Eps);
            Assert.AreEqual(0.05f, ft.LeaderFocus, Eps);
            Assert.AreEqual(0.05f, ft.LeaderGiven, Eps);
            Assert.AreEqual(0f, ft.LeaderExecute);
            Assert.AreEqual(1f, Mul(attacker, target, TacticDamageKind.DoT, false, in focus, in neutral, in amp, in none,
                all, out _), "DoT never gets the FocusFire bonus — nor its share");

            // AllIn: 0.15 + 0.075 = 0.225.
            TacticSide allIn = Tactic(op: OpTactic.AllIn);
            Assert.AreEqual(1.225f, Mul(attacker, target, TacticDamageKind.DoT, false, in allIn, in neutral, in amp, in none,
                all, out DamageTerms at), Eps);
            Assert.AreEqual(0f, at.LeaderFocus, "not target-dependent");

            // LastStand with 1 fallen ally: 0.07 + 0.035.
            TacticSide lastStand = Tactic(op: OpTactic.LastStand);
            Assert.AreEqual(1f + 0.07f + 0.035f, Mul(attacker, target, TacticDamageKind.Skill, false, in lastStand,
                in neutral, in amp, in none, all, out _), Eps);

            // None / Preserve / OpeningBurst: no damage share.
            Assert.AreEqual(1f, Mul(attacker, target, TacticDamageKind.BasicAttack, false, in neutral, in neutral, in amp,
                in none, all, out _));
            TacticSide preserve = Tactic(op: OpTactic.Preserve), burst = Tactic(op: OpTactic.OpeningBurst);
            Assert.AreEqual(1f, Mul(attacker, target, TacticDamageKind.BasicAttack, false, in preserve, in neutral, in amp,
                in none, all, out _));
            Assert.AreEqual(1f, Mul(attacker, target, TacticDamageKind.BasicAttack, false, in burst, in neutral, in amp,
                in none, all, out _));

            // Icon sum (§10.6): AllIn share included, FocusFire share not.
            Assert.AreEqual(0.225f, TeamTacticRules.GivenTeamSum(attacker, in allIn, in amp, 0f, all, in Tun), Eps);
            Assert.AreEqual(0f, TeamTacticRules.GivenTeamSum(attacker, in focus, in amp, 0f, all, in Tun));

            // Leader dead → the share is 0 at once; the tactic term stays.
            leader.CurrentHp = 0f;
            Assert.AreEqual(1.15f, Mul(attacker, target, TacticDamageKind.DoT, false, in allIn, in neutral, in amp, in none,
                all, out _), Eps);
        }

        [Test]
        public void OpTacticAmplify_BurstFactor_AndFloor()
        {
            Assert.AreEqual(0.7f, LeaderRules.AmplifiedPhaseMul(0.8f, 1.5f), Eps, "attack interval 0.8 → 0.7");
            Assert.AreEqual(1.3f, LeaderRules.AmplifiedPhaseMul(1.2f, 1.5f), Eps, "move 1.2 → 1.3");
            Assert.AreEqual(1f, LeaderRules.AmplifiedPhaseMul(1f, 1.5f));
            Assert.AreEqual(LeaderRules.AmplifiedPhaseMulFloor, LeaderRules.AmplifiedPhaseMul(0.2f, 3f), "1 − 2.4 → floor 0.1");
        }

        [Test]
        public void OpTacticAmplify_PreserveThreshold_InclusiveFifty_LeaderDeadKeepsTactic()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant h = Unit("H", 0, 0f, maxHp: 1000f, currentHp: 500f);
            LeaderSide amp = Side(leader, Def(LeaderEffectType.OpTacticAmplify, 1.5f, 0.5f));

            Assert.IsTrue(LeaderRules.TryAmplifiedPreserveFrac(in amp, out float frac));
            Assert.AreEqual(0.5f, frac);
            Assert.IsTrue(TeamTacticRules.ShouldStartRetreat(h, frac), "exactly 50% → retreat (inclusive)");
            Assert.IsFalse(TeamTacticRules.ShouldStartRetreat(h, in Tun), "the tactic threshold 40% would not");
            h.CurrentHp = 500.1f;
            Assert.IsFalse(TeamTacticRules.ShouldStartRetreat(h, frac), "above 50% → no retreat");
            h.CurrentHp = 450f;
            h.RetreatUsed = true;
            Assert.IsFalse(TeamTacticRules.ShouldStartRetreat(h, frac), "once per round");

            leader.CurrentHp = 0f;
            Assert.IsFalse(LeaderRules.TryAmplifiedPreserveFrac(in amp, out _), "leader dead → the tactic threshold");
            LeaderSide other = Side(Unit("O", 0, 0f), Def(LeaderEffectType.LeaderTakenDown, 0.1f));
            Assert.IsFalse(LeaderRules.TryAmplifiedPreserveFrac(in other, out _));
        }

        // ── G3 MarkHighestHp ─────────────────────────────────────────────

        [Test]
        public void PickMark_HighestMaxHp_TieLowerSlot_LivingOnly()
        {
            HeroCombatant a = Unit("a", 1, 0f, maxHp: 3000f);
            HeroCombatant b = Unit("b", 1, 0f, maxHp: 5000f);
            HeroCombatant c = Unit("c", 1, 0f, maxHp: 5000f);
            HeroCombatant own = Unit("o", 0, 0f, maxHp: 9000f);
            a.TeamSlot = 0;
            b.TeamSlot = 2;
            c.TeamSlot = 1;
            var all = new List<HeroCombatant> { own, a, b, c };

            Assert.AreSame(c, LeaderRules.PickMark(all, 1), "5000 tie → lower TeamSlot; the own team is never picked");
            c.CurrentHp = 0f;
            Assert.AreSame(b, LeaderRules.PickMark(all, 1), "dead excluded");
            b.CurrentHp = 0f;
            a.CurrentHp = 1f;
            Assert.AreSame(a, LeaderRules.PickMark(all, 1), "max HP, not current HP");
            a.CurrentHp = 0f;
            Assert.IsNull(LeaderRules.PickMark(all, 1));
        }

        [Test]
        public void MarkTerm_LastTakenFactor_LeaderDeadZero()
        {
            HeroCombatant marker = Unit("K", 1, 0f);
            HeroCombatant x = Unit("X", 0, 100f);
            HeroCombatant y = Unit("Y", 0, 100f);
            var all = new List<HeroCombatant> { marker, x, y };
            LeaderSide mark = Side(marker, Def(LeaderEffectType.MarkHighestHp, 0.1f));
            LeaderSide h1 = Side(x, Def(LeaderEffectType.LeaderTakenDown, 0.15f)); // X leads team 0
            LeaderSide none = default;
            TacticSide neutral = Tactic();

            Assert.AreEqual(0.1f, LeaderRules.MarkTerm(x, in mark, x));
            Assert.AreEqual(0f, LeaderRules.MarkTerm(y, in mark, x));
            Assert.AreEqual(0f, LeaderRules.MarkTerm(x, in mark, null));

            float m = TeamTacticRules.DamageMul(marker, x, TacticDamageKind.BasicAttack, false, in neutral, in neutral,
                in none, in h1, in mark, x, 0f, all, in Tun, out DamageTerms terms);
            Assert.AreEqual(0.85f * 1.1f, m, Eps, "own leader −0.15 then the mark +0.1");
            Assert.AreEqual(0.1f, terms.LeaderMark, Eps);
            Assert.AreEqual(-0.15f, terms.LeaderTaken, Eps);
            Assert.AreEqual(0.85f * 1.1f, terms.TakenProduct, Eps);
            Assert.AreEqual(1.1f, terms.TakenProductExceptLeader, Eps, "only the own leader factor removed");
            Assert.AreEqual(0.85f, terms.TakenProductExceptMark, Eps);
            Assert.AreEqual(0.85f * 1.1f, TeamTacticRules.TakenProduct(x, in neutral, in h1, in mark, x, all, in Tun), Eps,
                "icon product = the DamageMul product");

            Assert.AreEqual(1f, TeamTacticRules.DamageMul(marker, y, TacticDamageKind.DoT, false, in neutral, in neutral,
                in none, in none, in mark, x, 0f, all, in Tun, out _), "not the mark → exactly 1");

            marker.CurrentHp = 0f;
            Assert.AreEqual(0f, LeaderRules.MarkTerm(x, in mark, x), "marking leader dead → 0");
        }

        // ── B4 BloodScent ────────────────────────────────────────────────

        [Test]
        public void BloodScent_InclusiveThreshold_LivingOnly_RetreatingAndAirborneCount()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant e = Unit("E", 1, 0f, maxHp: 1000f, currentHp: 500f);
            HeroCombatant dead = Unit("D", 1, 0f, maxHp: 1000f, currentHp: 0f);
            var all = new List<HeroCombatant> { leader, e, dead };
            LeaderSide side = Side(leader, Def(LeaderEffectType.BloodScent, 0.08f, 0.5f));

            Assert.IsTrue(LeaderRules.IsBloodScentOn(all, 1, in side), "exactly 50% → on");
            Assert.AreEqual((float)(1f - 0.08f), LeaderRules.BloodScentCdMul(all, 1, in side));
            e.CurrentHp = 500.1f;
            Assert.IsFalse(LeaderRules.IsBloodScentOn(all, 1, in side), "above 50% → off; the fallen enemy is not counted");
            Assert.AreEqual(1f, LeaderRules.BloodScentCdMul(all, 1, in side));

            e.CurrentHp = 300f;
            e.RetreatRemaining = 3f;
            Assert.IsTrue(LeaderRules.IsBloodScentOn(all, 1, in side), "retreating enemy counts");
            e.RetreatRemaining = 0f;
            e.AirborneTicksLeft = 5;
            Assert.IsTrue(LeaderRules.IsBloodScentOn(all, 1, in side), "airborne enemy counts");
            Assert.IsFalse(LeaderRules.IsBloodScentOn(all, 0, in side), "only the given enemy team");

            leader.CurrentHp = 0f;
            Assert.IsFalse(LeaderRules.IsBloodScentOn(all, 1, in side), "leader dead → off");
        }

        // ── M1 / G4 / M2 ─────────────────────────────────────────────────

        [Test]
        public void SamePersonality_MatchRules()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant same = Unit("S", 0, 0f);
            HeroCombatant other = Unit("O", 0, 0f);
            HeroCombatant unknown = Unit("U", 0, 0f);
            leader.PersonalityId = 3;
            same.PersonalityId = 3;
            other.PersonalityId = 5;
            LeaderSide side = Side(leader, Def(LeaderEffectType.SamePersonalityHaste, 0.1f));

            Assert.AreEqual((float)(1f - 0.1f), LeaderRules.SamePersonalityCdMul(leader, in side), "the leader itself");
            Assert.AreEqual((float)(1f - 0.1f), LeaderRules.SamePersonalityCdMul(same, in side));
            Assert.AreEqual(1f, LeaderRules.SamePersonalityCdMul(other, in side));
            Assert.AreEqual(1f, LeaderRules.SamePersonalityCdMul(unknown, in side), "0 never matches");

            leader.PersonalityId = 0;
            Assert.IsFalse(LeaderRules.SharesPersonality(unknown, leader), "a 0 leader matches nobody (0 == 0 too)");
            Assert.AreEqual(1f, LeaderRules.SamePersonalityCdMul(leader, in side));

            leader.PersonalityId = 3;
            leader.CurrentHp = 0f;
            Assert.AreEqual(1f, LeaderRules.SamePersonalityCdMul(same, in side), "leader dead → 1");
        }

        [Test]
        public void SlowEnemyRanged_RangedOnly()
        {
            HeroCombatant enemyLeader = Unit("G", 1, 0f);
            HeroCombatant ranged = Unit("R", 0, 0f, projectileSpeed: 1000f);
            HeroCombatant melee = Unit("M", 0, 0f);
            LeaderSide side = Side(enemyLeader, Def(LeaderEffectType.SlowEnemyRanged, 0.1f));

            Assert.AreEqual((float)(1f - 0.1f), LeaderRules.SlowEnemyMoveMul(ranged, in side));
            Assert.AreEqual(1f, LeaderRules.SlowEnemyMoveMul(melee, in side));
            enemyLeader.CurrentHp = 0f;
            Assert.AreEqual(1f, LeaderRules.SlowEnemyMoveMul(ranged, in side), "leader dead → 1");
        }

        [Test]
        public void SharedSkillTag_Match()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant dark = Unit("A", 0, 0f);
            HeroCombatant strike = Unit("B", 0, 0f);
            HeroCombatant none = Unit("C", 0, 0f);
            Equip(leader, Tagged(16, SkillTag.Dark, SkillTag.Debuff));
            Equip(dark, Tagged(17, SkillTag.Dark, SkillTag.Heal));
            Equip(strike, Tagged(1, SkillTag.Strike), cls: Tagged(201, SkillTag.Dark));

            Assert.IsTrue(LeaderRules.SharesGeneticSkillTag(dark, leader), "Dark shared");
            Assert.IsTrue(LeaderRules.SharesGeneticSkillTag(leader, leader), "the leader itself");
            Assert.IsFalse(LeaderRules.SharesGeneticSkillTag(strike, leader), "only the GENETIC slot is compared");
            Assert.IsFalse(LeaderRules.SharesGeneticSkillTag(none, leader), "no genetic skill");

            Equip(leader, Tagged(99, SkillTag.None));
            Assert.IsFalse(LeaderRules.SharesGeneticSkillTag(leader, leader), "a tagless leader skill matches nobody");
            Assert.IsFalse(LeaderRules.SharesGeneticSkillTag(dark, leader));
        }

        // ── J2 HealShare ─────────────────────────────────────────────────

        [Test]
        public void HealShareRecipient_LowestRatioOtherLivingAlly_TieLowerSlot()
        {
            HeroCombatant target = Unit("T", 0, 0f, maxHp: 1000f, currentHp: 100f);
            HeroCombatant a = Unit("A", 0, 0f, maxHp: 1000f, currentHp: 400f);
            HeroCombatant b = Unit("B", 0, 0f, maxHp: 2000f, currentHp: 800f);
            HeroCombatant c = Unit("C", 0, 0f, maxHp: 1000f, currentHp: 300f);
            HeroCombatant enemy = Unit("E", 1, 0f, maxHp: 1000f, currentHp: 1f);
            a.TeamSlot = 2;
            b.TeamSlot = 1;
            c.TeamSlot = 3;
            var all = new List<HeroCombatant> { target, a, b, c, enemy };

            Assert.AreSame(c, LeaderRules.PickHealShareRecipient(all, target), "30% — the target (10%) and the enemy excluded");
            c.CurrentHp = 0f;
            Assert.AreSame(b, LeaderRules.PickHealShareRecipient(all, target), "40% tie → lower TeamSlot; dead excluded");
            c.CurrentHp = 300f;
            c.RetreatRemaining = 2f;
            Assert.AreSame(c, LeaderRules.PickHealShareRecipient(all, target), "a retreating ally still receives");

            var alone = new List<HeroCombatant> { target, enemy };
            Assert.IsNull(LeaderRules.PickHealShareRecipient(alone, target), "no other living ally");
        }

        // ── AffectsDamage ────────────────────────────────────────────────

        [Test]
        public void AffectsDamage_R3DamageEffectsOnly()
        {
            HeroCombatant l = Unit("L", 0, 0f);
            Assert.IsTrue(new LeaderSide(l, Def(LeaderEffectType.OpTacticAmplify)).AffectsDamage);
            Assert.IsTrue(new LeaderSide(l, Def(LeaderEffectType.LeaderTakenDown)).AffectsDamage);
            Assert.IsTrue(new LeaderSide(l, Def(LeaderEffectType.MarkHighestHp)).AffectsDamage);
            Assert.IsTrue(new LeaderSide(l, Def(LeaderEffectType.ProjectileDamageUp)).AffectsDamage);
            Assert.IsTrue(new LeaderSide(l, Def(LeaderEffectType.RangedTakenDown)).AffectsDamage);
            Assert.IsTrue(new LeaderSide(l, Def(LeaderEffectType.SkillDamageUp)).AffectsDamage);
            Assert.IsFalse(new LeaderSide(l, Def(LeaderEffectType.BloodScent)).AffectsDamage);
            Assert.IsFalse(new LeaderSide(l, Def(LeaderEffectType.SlowEnemyRanged)).AffectsDamage);
            Assert.IsFalse(new LeaderSide(l, Def(LeaderEffectType.SamePersonalityHaste)).AffectsDamage);
            Assert.IsFalse(new LeaderSide(l, Def(LeaderEffectType.SharedSkillCooldownDown)).AffectsDamage);
            Assert.IsFalse(new LeaderSide(l, Def(LeaderEffectType.HealShare)).AffectsDamage);
            Assert.IsFalse(new LeaderSide(l, Def(LeaderEffectType.SacrificeHeal)).AffectsDamage);
        }

        // ── HeroCombatant factors ────────────────────────────────────────

        [Test]
        public void EffectiveFactors_MultiplyAfterExisting_RoundResetNeutral()
        {
            HeroCombatant c = Unit("c", 0, 0f, moveSpeed: 100f, cooldown: 1f);
            c.TacticMoveMul = 1.25f;
            c.LeaderEnemyMoveMul = 0.9f;
            Assert.AreEqual(100f * 1.25f * 0.9f, c.EffectiveMoveSpeed, 1e-3f, "ForcedMarch 1.25 × SlowEnemyRanged 0.9 = 1.125");

            c.TacticAttackCdMul = 1.1f;
            c.TacticPhaseAttackCdMul = 0.8f;
            c.LeaderAttackCdMul = 0.9f;
            c.ApplyStatMod(9, StatKind.AttackCooldown, 0.85f, 30);
            Assert.AreEqual(1f * 0.85f * 1.1f * 0.8f * 0.9f, c.EffectiveAttackCooldown, 1e-5f,
                "StatMod → Skirmish → burst → leader factor");

            c.ResetRoundAiState();
            Assert.AreEqual(1f, c.LeaderAttackCdMul);
            Assert.AreEqual(1f, c.LeaderEnemyMoveMul);
        }
    }
}
