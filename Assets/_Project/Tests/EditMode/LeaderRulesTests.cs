using System.Collections.Generic;
using System.Text.RegularExpressions;
using FantasyManager.Combat;
using FantasyManager.Data;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// deck-leader spec §11.1 LeaderRulesTests — the pure leader rules: per-effect terms and conditions (melee/ranged,
    /// OpeningRush 299·300·301-tick boundary on the real float clock, aura radius boundary inclusive, execute HP
    /// threshold just below / at), leader death = 0 at once, AutoLeader, GuardOath tick count, trait parsing /
    /// catalog (incl. the SkillKillRefund P1 clamp), the multiplier with the tactic terms (given add, taken multiply —
    /// team-tactics §4 2026-11-25), and the status-icon helpers (§8.3.1: given sum / taken product with the
    /// non-target-dependent leader terms, ExecuteDamageUp / FocusFire bonus excluded).
    /// </summary>
    public class LeaderRulesTests
    {
        private const float Eps = 1e-5f;
        private static readonly TeamTacticTuning T = TeamTacticTuning.Default;

        private static LeaderTraitDef Def(LeaderEffectType type, float p1 = 0f, float p2 = 0f, float p3 = 0f, int id = 1) =>
            new LeaderTraitDef(id, type, p1, p2, p3);

        private static LeaderSide Side(HeroCombatant leader, LeaderTraitDef def)
        {
            leader.LeaderTrait = def;
            return new LeaderSide(leader, def);
        }

        private static TacticSide Tactic(MoveTactic move = MoveTactic.None, OpTactic op = OpTactic.None,
            HeroCombatant leader = null) => new TacticSide(move, op, leader);

        // ── §7.2 given terms ─────────────────────────────────────────────

        [Test]
        public void MeleeDamageUp_MeleeOnly_LeaderIncluded()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant ranged = Unit("R", 0, 0f, projectileSpeed: 1000f);
            HeroCombatant target = Unit("T", 1, 100f);
            LeaderSide side = Side(leader, Def(LeaderEffectType.MeleeDamageUp, 0.08f));

            Assert.AreEqual(0.08f, LeaderRules.GivenTerm(leader, target, in side, 0f), "the leader itself is a melee ally");
            Assert.AreEqual(0f, LeaderRules.GivenTerm(ranged, target, in side, 0f), "ranged attacker: no term");
            Assert.AreEqual(0f, LeaderRules.GivenTerm(null, target, in side, 0f), "no attacker: no given term");
        }

        [Test]
        public void OpeningRush_Boundary_Ticks299_300_On_301_Off_OnTheRealFloatClock()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            LeaderSide side = Side(leader, Def(LeaderEffectType.OpeningRush, 10f, 0.2f, 0.1f));

            // The sim's clock: Elapsed += dt in float, tick k starts at the sum of k−1 steps (spec §7.3).
            const float dt = 1f / 30f;
            var start = new float[302];
            float e = 0f;
            for (int k = 1; k <= 301; k++)
            {
                start[k] = e;
                e += dt;
            }

            Assert.AreEqual(0.1f, LeaderRules.GivenTeamTerm(leader, in side, start[1]), "tick 1");
            Assert.AreEqual(0.1f, LeaderRules.GivenTeamTerm(leader, in side, start[299]), "tick 299");
            Assert.AreEqual(0.1f, LeaderRules.GivenTeamTerm(leader, in side, start[300]), "tick 300 (start ≈ 9.967)");
            Assert.AreEqual(0f, LeaderRules.GivenTeamTerm(leader, in side, start[301]), "tick 301 (start ≥ 10)");

            Assert.AreEqual(1.2f, LeaderRules.RushMoveMul(in side, start[300]), Eps);
            Assert.AreEqual(1f, LeaderRules.RushMoveMul(in side, start[301]));
            Assert.AreEqual(0.1f, LeaderRules.GivenTerm(Unit("R", 0, 0f, projectileSpeed: 1000f), null, in side, 0f),
                "OpeningRush applies to ranged allies too");
        }

        [Test]
        public void ExecuteDamageUp_StrictlyBelowThreshold_TargetDependentOnly()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant target = Unit("T", 1, 100f, maxHp: 1000f);
            LeaderSide side = Side(leader, Def(LeaderEffectType.ExecuteDamageUp, 0.5f, 0.1f));

            target.CurrentHp = 499.99f;
            Assert.AreEqual(0.1f, LeaderRules.GivenTerm(leader, target, in side, 0f), "just below 50%");
            target.CurrentHp = 500f;
            Assert.AreEqual(0f, LeaderRules.GivenTerm(leader, target, in side, 0f), "exactly 50% — strict <");
            target.CurrentHp = 100f;
            Assert.AreEqual(0f, LeaderRules.GivenTeamTerm(leader, in side, 0f), "never in the target-independent part");
        }

        // ── §7.2 taken terms ─────────────────────────────────────────────

        [Test]
        public void LeaderAura_RadiusInclusive_LeaderItselfCounts()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            LeaderSide side = Side(leader, Def(LeaderEffectType.LeaderAuraTakenDown, 400f, 0.1f));

            Assert.AreEqual(-0.1f, LeaderRules.TakenTerm(leader, in side), "the leader is at distance 0");
            Assert.AreEqual(-0.1f, LeaderRules.TakenTerm(Unit("in", 0, 400f), in side), "exactly the radius — inclusive");
            Assert.AreEqual(-0.1f, LeaderRules.TakenTerm(Unit("diag", 0, 240f, 320f), in side), "3-4-5: 400 exactly");
            Assert.AreEqual(0f, LeaderRules.TakenTerm(Unit("out", 0, 400.1f), in side), "just outside");
        }

        [Test]
        public void GuardOath_TakenWhileTicksRemain()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant ally = Unit("A", 0, 0f);
            LeaderSide side = Side(leader, Def(LeaderEffectType.GuardOath, 0.3f, 3f, 0.4f));

            Assert.AreEqual(0f, LeaderRules.TakenTerm(ally, in side));
            ally.GuardOathTicks = 1;
            Assert.AreEqual(-0.4f, LeaderRules.TakenTerm(ally, in side));
            Assert.AreEqual(90, LeaderRules.GuardOathTicks(3f, 1f / 30f), "3 s at 30 Hz");
            Assert.AreEqual(0, LeaderRules.GuardOathTicks(0f, 1f / 30f));
            Assert.AreEqual(0, LeaderRules.GuardOathTicks(3f, 0f));
        }

        [Test]
        public void GuardOath_TriggerCondition()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant ally = Unit("A", 0, 0f, maxHp: 1000f, currentHp: 299f);
            LeaderSide side = Side(leader, Def(LeaderEffectType.GuardOath, 0.3f, 3f, 0.4f));

            Assert.IsTrue(LeaderRules.ShouldTriggerGuardOath(ally, in side));
            // Exactly the pinned float threshold (float)(1000 × 0.3f) — the same expression the rule pins (the unrounded
            // product 300.0000119 rounds to the float 300) — strict <, so not below.
            ally.CurrentHp = (float)(ally.Stats.MaxHp * 0.3f);
            Assert.IsFalse(LeaderRules.ShouldTriggerGuardOath(ally, in side), "exactly at the threshold — strict <");
            ally.CurrentHp = 100f;
            ally.GuardOathUsed = true;
            Assert.IsFalse(LeaderRules.ShouldTriggerGuardOath(ally, in side), "once per round");
            ally.GuardOathUsed = false;
            leader.CurrentHp = 0f;
            Assert.IsFalse(LeaderRules.ShouldTriggerGuardOath(ally, in side), "leader dead");
        }

        [Test]
        public void LeaderDead_EveryTermZeroAtOnce()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant target = Unit("T", 1, 0f, maxHp: 1000f, currentHp: 10f);
            HeroCombatant ally = Unit("A", 0, 0f);
            ally.GuardOathTicks = 50;

            LeaderSide melee = Side(leader, Def(LeaderEffectType.MeleeDamageUp, 0.08f));
            LeaderSide rush = new LeaderSide(leader, Def(LeaderEffectType.OpeningRush, 10f, 0.2f, 0.1f));
            LeaderSide exec = new LeaderSide(leader, Def(LeaderEffectType.ExecuteDamageUp, 0.5f, 0.1f));
            LeaderSide aura = new LeaderSide(leader, Def(LeaderEffectType.LeaderAuraTakenDown, 400f, 0.1f));
            LeaderSide oath = new LeaderSide(leader, Def(LeaderEffectType.GuardOath, 0.3f, 3f, 0.4f));
            LeaderSide bless = new LeaderSide(leader, Def(LeaderEffectType.HealReceivedUp, 0.2f));
            Assert.AreEqual(1.2f, LeaderRules.HealReceivedMul(in bless), Eps);

            leader.CurrentHp = 0f;
            Assert.AreEqual(0f, LeaderRules.GivenTerm(ally, target, in melee, 0f));
            Assert.AreEqual(0f, LeaderRules.GivenTerm(ally, target, in rush, 0f));
            Assert.AreEqual(0f, LeaderRules.GivenTerm(ally, target, in exec, 0f));
            Assert.AreEqual(0f, LeaderRules.TakenTerm(ally, in aura));
            Assert.AreEqual(0f, LeaderRules.TakenTerm(ally, in oath));
            Assert.AreEqual(1f, LeaderRules.RushMoveMul(in rush, 0f));
            Assert.AreEqual(1f, LeaderRules.HealReceivedMul(in bless));
            Assert.IsFalse(rush.IsActive);
            Assert.AreEqual(LeaderEffectType.OpeningRush, rush.Effect, "the side keeps its effect kind");
        }

        [Test]
        public void EmptySide_NullTrait_NoEffect()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            var noTrait = new LeaderSide(leader, null);
            LeaderSide empty = default;
            Assert.AreEqual(LeaderEffectType.None, noTrait.Effect);
            Assert.AreEqual(LeaderEffectType.None, empty.Effect);
            Assert.IsFalse(noTrait.AffectsDamage);
            Assert.AreEqual(0f, LeaderRules.GivenTerm(leader, leader, in noTrait, 0f));
            Assert.AreEqual(0f, LeaderRules.TakenTerm(leader, in empty));
        }

        [Test]
        public void AffectsDamage_OnlyTheDamageEffects()
        {
            HeroCombatant l = Unit("L", 0, 0f);
            Assert.IsTrue(new LeaderSide(l, Def(LeaderEffectType.MeleeDamageUp)).AffectsDamage);
            Assert.IsTrue(new LeaderSide(l, Def(LeaderEffectType.OpeningRush)).AffectsDamage);
            Assert.IsTrue(new LeaderSide(l, Def(LeaderEffectType.LeaderAuraTakenDown)).AffectsDamage);
            Assert.IsTrue(new LeaderSide(l, Def(LeaderEffectType.ExecuteDamageUp)).AffectsDamage);
            Assert.IsTrue(new LeaderSide(l, Def(LeaderEffectType.GuardOath)).AffectsDamage);
            Assert.IsFalse(new LeaderSide(l, Def(LeaderEffectType.KillHeal)).AffectsDamage);
            Assert.IsFalse(new LeaderSide(l, Def(LeaderEffectType.SkillKillRefund)).AffectsDamage);
            Assert.IsFalse(new LeaderSide(l, Def(LeaderEffectType.SkillCastRefund)).AffectsDamage);
            Assert.IsFalse(new LeaderSide(l, Def(LeaderEffectType.HealReceivedUp)).AffectsDamage);
        }

        // ── §6.2 / §6.3 ──────────────────────────────────────────────────

        [Test]
        public void ResolveSide_AliveLeaderWithTrait_DeadOrMissing_Empty()
        {
            HeroCombatant a = Unit("a", 0, 0f), b = Unit("b", 0, 0f), e = Unit("a", 1, 0f); // same id on the other team
            LeaderTraitDef def = Def(LeaderEffectType.KillHeal, 0.1f);
            b.LeaderTrait = def;
            var all = new List<HeroCombatant> { e, a, b };

            LeaderSide side = LeaderRules.ResolveSide(all, 0, "b");
            Assert.AreSame(b, side.Leader);
            Assert.AreSame(def, side.Trait);
            Assert.AreSame(a, LeaderRules.ResolveSide(all, 0, "a").Leader, "team-scoped lookup");
            Assert.IsNull(LeaderRules.ResolveSide(all, 0, "zzz").Leader);
            Assert.IsNull(LeaderRules.ResolveSide(all, 0, null).Leader);
            b.CurrentHp = 0f;
            Assert.IsNull(LeaderRules.ResolveSide(all, 0, "b").Leader, "dead at round start → no leader this round");
        }

        [Test]
        public void AutoLeader_FirstLivingInTeamOrder_AllDeadNull()
        {
            HeroCombatant a = Unit("a", 0, 0f, currentHp: 0f), b = Unit("b", 0, 0f), c = Unit("c", 0, 0f);
            Assert.AreEqual("b", LeaderRules.AutoLeader(new List<HeroCombatant> { a, b, c }));
            b.CurrentHp = 0f;
            Assert.AreEqual("c", LeaderRules.AutoLeader(new List<HeroCombatant> { a, b, c }));
            c.CurrentHp = 0f;
            Assert.IsNull(LeaderRules.AutoLeader(new List<HeroCombatant> { a, b, c }));
            Assert.IsNull(LeaderRules.AutoLeader(null));
        }

        // ── §7.1 move factor ─────────────────────────────────────────────

        [Test]
        public void EffectiveMoveSpeed_MultipliesLeaderMoveMulAfterTacticFactors_RoundResetNeutral()
        {
            HeroCombatant c = Unit("c", 0, 0f, moveSpeed: 100f);
            c.TacticMoveMul = 1.25f;
            c.LeaderMoveMul = 1.2f;
            Assert.AreEqual(150f, c.EffectiveMoveSpeed, 1e-3f);

            c.GuardOathUsed = true;
            c.GuardOathTicks = 5;
            c.ResetRoundAiState();
            Assert.AreEqual(1f, c.LeaderMoveMul);
            Assert.IsFalse(c.GuardOathUsed);
            Assert.AreEqual(0, c.GuardOathTicks);

            c.GuardOathTicks = 7;
            c.ClearStatusesOnDeath();
            Assert.AreEqual(0, c.GuardOathTicks, "death ends the oath");
        }

        // ── §7.2 given add, taken multiply (team-tactics §4, 2026-11-25) ──

        [Test]
        public void DamageMul_GivenTermsAdd_TakenTermsMultiply()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant attacker = Unit("A", 0, 0f);
            HeroCombatant target = Unit("T", 1, 100f);
            HeroCombatant tLeader = Unit("TL", 1, 100f);
            var all = new List<HeroCombatant> { leader, attacker, target, tLeader };
            LeaderSide melee = Side(leader, Def(LeaderEffectType.MeleeDamageUp, 0.08f));
            LeaderSide aura = Side(tLeader, Def(LeaderEffectType.LeaderAuraTakenDown, 400f, 0.1f));
            LeaderSide none = default;
            TacticSide allIn = Tactic(op: OpTactic.AllIn), neutral = Tactic();

            float mul = TeamTacticRules.DamageMul(attacker, target, TacticDamageKind.BasicAttack, in allIn, in neutral,
                in melee, in aura, 0f, all, in T, out DamageTerms terms);
            Assert.AreEqual((1f + 0.15f + 0.08f) * (1f - 0.1f), mul, Eps, "(1 + AllIn + leader given) × (1 + leader taken)");
            Assert.AreEqual(0.08f, terms.LeaderGiven, Eps);
            Assert.AreEqual(-0.1f, terms.LeaderTaken, Eps);
            Assert.AreEqual(0f, terms.LeaderExecute);
            Assert.AreEqual(0f, terms.FocusBonus);
            Assert.AreEqual(1.23f, terms.GivenFactor, Eps);
            Assert.AreEqual(0.9f, terms.TakenProduct, Eps);
            Assert.AreEqual(1f, terms.TakenProductExceptLeader);

            // Several taken terms: tactic LastStand cost then the leader aura, each its own factor.
            TacticSide ls = Tactic(op: OpTactic.LastStand);
            float multi = TeamTacticRules.DamageMul(attacker, target, TacticDamageKind.Skill, in neutral, in ls,
                in none, in aura, 0f, all, in T, out DamageTerms mt);
            Assert.AreEqual((1f + 0.08f) * (1f - 0.1f), multi, Eps, "1.08 × 0.9 = 0.972, not the additive 0.98");
            Assert.AreEqual(1.08f, mt.TakenProductExceptLeader, Eps);
            Assert.AreEqual(0.972f, mt.TakenProduct, Eps);

            // Stacked reductions don't add up to "immune" (the point of the product): Phalanx −0.08 (2 allies) and an
            // aura −0.6 → 0.92 × 0.4, where the old sum would give 1 − 0.68.
            LeaderSide bigAura = Side(tLeader, Def(LeaderEffectType.LeaderAuraTakenDown, 400f, 0.6f));
            TacticSide phalanxTwo = Tactic(move: MoveTactic.Phalanx);
            var crowd = new List<HeroCombatant> { leader, attacker, target, tLeader, Unit("x", 1, 100f) };
            float stacked = TeamTacticRules.DamageMul(attacker, target, TacticDamageKind.BasicAttack, in neutral,
                in phalanxTwo, in none, in bigAura, 0f, crowd, in T, out _);
            Assert.AreEqual((1f - T.PhalanxReduceTwo) * (1f - 0.6f), stacked, Eps);
            Assert.Greater(stacked, 0f);

            // A leader-only team (no damage tactic) still consults the sum.
            Assert.AreEqual(1.08f, TeamTacticRules.DamageMul(attacker, target, TacticDamageKind.DoT, in neutral, in neutral,
                in melee, in none, 0f, all, in T, out _), Eps);

            // Without leader sides the overload equals the tactic-only DamageMul bit for bit.
            float a = TeamTacticRules.DamageMul(attacker, target, TacticDamageKind.Skill, in allIn, in neutral, all, in T);
            float b = TeamTacticRules.DamageMul(attacker, target, TacticDamageKind.Skill, in allIn, in neutral, in none,
                in none, 0f, all, in T, out _);
            Assert.IsTrue(a == b);
        }

        [Test]
        public void DamageMul_ClampedAtZero_ExecuteReported()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant target = Unit("T", 1, 0f, maxHp: 1000f, currentHp: 100f);
            HeroCombatant tLeader = Unit("TL", 1, 0f);
            var all = new List<HeroCombatant> { leader, target, tLeader };
            LeaderSide exec = Side(leader, Def(LeaderEffectType.ExecuteDamageUp, 0.5f, 0.1f));
            LeaderSide aura = Side(tLeader, Def(LeaderEffectType.LeaderAuraTakenDown, 400f, 2f));
            TacticSide neutral = Tactic();

            float mul = TeamTacticRules.DamageMul(leader, target, TacticDamageKind.BasicAttack, in neutral, in neutral,
                in exec, in aura, 0f, all, in T, out DamageTerms terms);
            Assert.AreEqual(0f, mul, "1.1 × max(0, 1 − 2)");
            Assert.AreEqual(0.1f, terms.LeaderExecute, Eps);
            Assert.AreEqual(0.1f, terms.LeaderGiven, Eps);
        }

        // ── §8.3.1 status-icon sums ──────────────────────────────────────

        [Test]
        public void IconSums_IncludeNonTargetLeaderTerms_ExcludeExecuteAndFocus()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant ally = Unit("A", 0, 100f);
            var all = new List<HeroCombatant> { leader, ally };
            TacticSide allIn = Tactic(op: OpTactic.AllIn), focus = Tactic(op: OpTactic.FocusFire, leader: leader);

            LeaderSide melee = Side(leader, Def(LeaderEffectType.MeleeDamageUp, 0.08f));
            Assert.AreEqual(0.23f, TeamTacticRules.GivenTeamSum(ally, in allIn, in melee, 0f, all, in T), Eps);
            Assert.AreEqual(0.08f, TeamTacticRules.GivenTeamSum(ally, in focus, in melee, 0f, all, in T), Eps,
                "FocusFire bonus is target-dependent — never in the icon sum");

            LeaderSide rush = Side(leader, Def(LeaderEffectType.OpeningRush, 10f, 0.2f, 0.1f));
            Assert.AreEqual(0.1f, TeamTacticRules.GivenTeamSum(ally, in focus, in rush, 9.9f, all, in T), Eps);
            Assert.AreEqual(0f, TeamTacticRules.GivenTeamSum(ally, in focus, in rush, 10f, all, in T));

            LeaderSide exec = Side(leader, Def(LeaderEffectType.ExecuteDamageUp, 0.5f, 0.1f));
            Assert.AreEqual(0f, TeamTacticRules.GivenTeamSum(ally, in focus, in exec, 0f, all, in T), "execute excluded");

            LeaderSide aura = Side(leader, Def(LeaderEffectType.LeaderAuraTakenDown, 400f, 0.1f));
            TacticSide ls = Tactic(op: OpTactic.LastStand);
            Assert.AreEqual((1f + 0.08f) * (1f - 0.1f), TeamTacticRules.TakenProduct(ally, in ls, in aura, all, in T), Eps,
                "LastStand cost × aura");
            Assert.AreEqual(1.08f, TeamTacticRules.TakenProduct(Unit("far", 0, 1000f), in ls, in aura, all, in T), Eps,
                "outside the aura");

            LeaderSide oath = Side(leader, Def(LeaderEffectType.GuardOath, 0.3f, 3f, 0.4f));
            ally.GuardOathTicks = 10;
            Assert.AreEqual(0.6f, TeamTacticRules.TakenProduct(ally, Tactic(), in oath, all, in T), Eps);
        }

        // ── trait parsing / catalog (§3.1) ───────────────────────────────

        [Test]
        public void TraitDef_Resolve_KnownName_UnknownWarnsNull()
        {
            LeaderTraitDef d = LeaderTraitDef.Resolve(new LeaderTraitData
            {
                Id = 2, EffectType = "OpeningRush", Param1 = 10f, Param2 = 0.2f, Param3 = 0.1f,
            });
            Assert.AreEqual(2, d.Id);
            Assert.AreEqual(LeaderEffectType.OpeningRush, d.EffectType);
            Assert.AreEqual(10f, d.P1);
            Assert.AreEqual(0.2f, d.P2);
            Assert.AreEqual(0.1f, d.P3);

            LogAssert.Expect(LogType.Warning, new Regex("Bogus"));
            Assert.IsNull(LeaderTraitDef.Resolve(new LeaderTraitData { Id = 9, EffectType = "Bogus" }));
            LogAssert.Expect(LogType.Warning, new Regex("Id=10"));
            Assert.IsNull(LeaderTraitDef.Resolve(new LeaderTraitData { Id = 10, EffectType = "None" }));
            LogAssert.Expect(LogType.Warning, new Regex("Id=11"));
            Assert.IsNull(LeaderTraitDef.Resolve(new LeaderTraitData { Id = 11, EffectType = "3" }));
        }

        // §7.4 (2026-11-25) — SkillKillRefund P1 is a fraction: clamped to 0~1 with a Warn; in range untouched.
        [Test]
        public void TraitDef_SkillKillRefundP1_ClampedToZeroOne()
        {
            Assert.AreEqual(0.5f, LeaderTraitDef.Resolve(new LeaderTraitData
                { Id = 3, EffectType = "SkillKillRefund", Param1 = 0.5f }).P1);
            Assert.AreEqual(1f, LeaderTraitDef.Resolve(new LeaderTraitData
                { Id = 3, EffectType = "SkillKillRefund", Param1 = 1f }).P1, "1 is in range");

            LogAssert.Expect(LogType.Warning, new Regex("outside 0~1"));
            Assert.AreEqual(1f, LeaderTraitDef.Resolve(new LeaderTraitData
                { Id = 3, EffectType = "SkillKillRefund", Param1 = 1.5f }).P1);
            LogAssert.Expect(LogType.Warning, new Regex("outside 0~1"));
            Assert.AreEqual(0f, LeaderTraitDef.Resolve(new LeaderTraitData
                { Id = 3, EffectType = "SkillKillRefund", Param1 = -0.2f }).P1);

            Assert.AreEqual(1.5f, LeaderTraitDef.Resolve(new LeaderTraitData
                { Id = 4, EffectType = "KillHeal", Param1 = 1.5f }).P1, "other effects are not clamped");
        }

        // §7.4.1 (2026-11-25) — SkillCastRefund P1 (chance) and P2 (reduction) are fractions: each clamped to 0~1 with a
        // Warn; in range untouched; P3 never clamped.
        [Test]
        public void TraitDef_SkillCastRefundP1P2_ClampedToZeroOne()
        {
            LeaderTraitDef ok = LeaderTraitDef.Resolve(new LeaderTraitData
                { Id = 3, EffectType = "SkillCastRefund", Param1 = 0.3f, Param2 = 0.5f, Param3 = 7f });
            Assert.AreEqual(LeaderEffectType.SkillCastRefund, ok.EffectType);
            Assert.AreEqual(0.3f, ok.P1);
            Assert.AreEqual(0.5f, ok.P2);
            Assert.AreEqual(7f, ok.P3, "P3 unused, not clamped");

            LeaderTraitDef edges = LeaderTraitDef.Resolve(new LeaderTraitData
                { Id = 3, EffectType = "SkillCastRefund", Param1 = 0f, Param2 = 1f });
            Assert.AreEqual(0f, edges.P1, "0 is in range");
            Assert.AreEqual(1f, edges.P2, "1 is in range");

            LogAssert.Expect(LogType.Warning, new Regex("SkillCastRefund Param1 .* outside 0~1"));
            LogAssert.Expect(LogType.Warning, new Regex("SkillCastRefund Param2 .* outside 0~1"));
            LeaderTraitDef high = LeaderTraitDef.Resolve(new LeaderTraitData
                { Id = 3, EffectType = "SkillCastRefund", Param1 = 1.5f, Param2 = 2f });
            Assert.AreEqual(1f, high.P1);
            Assert.AreEqual(1f, high.P2);

            LogAssert.Expect(LogType.Warning, new Regex("SkillCastRefund Param1 .* outside 0~1"));
            LogAssert.Expect(LogType.Warning, new Regex("SkillCastRefund Param2 .* outside 0~1"));
            LeaderTraitDef low = LeaderTraitDef.Resolve(new LeaderTraitData
                { Id = 3, EffectType = "SkillCastRefund", Param1 = -0.2f, Param2 = float.NaN });
            Assert.AreEqual(0f, low.P1);
            Assert.AreEqual(0f, low.P2, "NaN → 0");
        }

        // ── hero-roster §10.2 / §10.3 (R3a) ──────────────────────────────

        private static LeaderTraitDef Resolved(string effect, float p1, float p2 = 0f) =>
            LeaderTraitDef.Resolve(new LeaderTraitData { Id = 9, EffectType = effect, Param1 = p1, Param2 = p2 });

        [TestCase("OpTacticAmplify", 1, 0.5f, 1f)]
        [TestCase("OpTacticAmplify", 1, float.NaN, 1f)]
        [TestCase("OpTacticAmplify", 2, 1.5f, 1f)]
        [TestCase("OpTacticAmplify", 2, -0.1f, 0f)]
        [TestCase("MarkHighestHp", 1, -0.1f, 0f)]
        [TestCase("ProjectileDamageUp", 1, -0.1f, 0f)]
        [TestCase("SkillDamageUp", 1, -0.1f, 0f)]
        [TestCase("LeaderTakenDown", 1, 1.5f, 1f)]
        [TestCase("RangedTakenDown", 1, -0.1f, 0f)]
        [TestCase("BloodScent", 1, 1f, 0.95f)]
        [TestCase("BloodScent", 2, 1.5f, 1f)]
        [TestCase("SamePersonalityHaste", 1, 0.99f, 0.95f)]
        [TestCase("SharedSkillCooldownDown", 1, -0.1f, 0f)]
        [TestCase("SlowEnemyRanged", 1, 1.5f, 1f)]
        [TestCase("HealShare", 1, -0.1f, 0f)]
        [TestCase("SacrificeHeal", 1, 1.5f, 1f)]
        [TestCase("SacrificeHeal", 2, 0f, 1f)]
        [TestCase("SacrificeHeal", 2, 0.5f, 1f)]
        [TestCase("SacrificeHeal", 2, 2.5f, 2f)]
        public void TraitDef_R3_OutOfRange_ClampedWithWarn(string effect, int param, float value, float expected)
        {
            // The other param stays in range: 1 is valid everywhere except BloodScent P1 (max 0.95).
            float p1 = param == 1 ? value : effect == "BloodScent" ? 0.5f : 1f;
            float p2 = param == 2 ? value : 1f;

            LogAssert.Expect(LogType.Warning, new Regex($"{effect} Param{param} .* outside"));
            LeaderTraitDef def = Resolved(effect, p1, p2);

            Assert.AreEqual(expected, param == 1 ? def.P1 : def.P2);
        }

        [Test]
        public void TraitDef_R3_InRangeValues_KeptAsIs()
        {
            Assert.AreEqual(1f, Resolved("OpTacticAmplify", 1f, 0f).P1, "1 is allowed");
            Assert.AreEqual(2f, Resolved("MarkHighestHp", 2f).P1, "no upper bound");
            Assert.AreEqual(0.95f, Resolved("BloodScent", 0.95f, 1f).P1);
            Assert.AreEqual(3f, Resolved("SacrificeHeal", 0.05f, 3f).P2);
            Assert.AreEqual(400f, Resolved("LeaderAuraTakenDown", 400f, 0.1f).P1, "effects 1·2·4~8 stay unchecked");
        }

        [Test]
        public void ShippedLeaderTable_Row18_DescriptionHasTheTagPlaceholder()
        {
            string path = System.IO.Path.Combine(Application.dataPath, "_Project", "Data", "LeaderTraitTable.csv");
            List<string[]> table = FantasyManager.Editor.CsvParser.Parse(System.IO.File.ReadAllText(path));
            int desc = System.Array.IndexOf(table[0], "Description");
            Assert.GreaterOrEqual(desc, 0);
            Assert.AreEqual("리더의 유전 스킬과 스킬 태그 {0}를 하나 이상 공유하는 아군의 유전 스킬 쿨 −15%", table[18][desc]);
            for (int r = 1; r < table.Count; r++)
            {
                if (r == 18) continue;
                Assert.IsFalse(table[r][desc].Contains("{0}"), $"row {r}: only 18 uses the placeholder");
            }
        }

        [Test]
        public void ShippedLeaderTable_TwentyRows_AllResolveToTheSpecValues()
        {
            string path = System.IO.Path.Combine(Application.dataPath, "_Project", "Data", "LeaderTraitTable.csv");
            List<string[]> table = FantasyManager.Editor.CsvParser.Parse(System.IO.File.ReadAllText(path));
            Assert.AreEqual(21, table.Count, "header + 20 rows");

            var expected = new (LeaderEffectType type, float p1, float p2, string dominance)[]
            {
                (LeaderEffectType.OpTacticAmplify, 1.5f, 0.5f, "Recessive"),
                (LeaderEffectType.LeaderTakenDown, 0.15f, 0f, "Dominant"),
                (LeaderEffectType.MarkHighestHp, 0.1f, 0f, "Recessive"),
                (LeaderEffectType.BloodScent, 0.08f, 0.5f, "Recessive"),
                (LeaderEffectType.SlowEnemyRanged, 0.1f, 0f, "Recessive"),
                (LeaderEffectType.ProjectileDamageUp, 0.08f, 0f, "Dominant"),
                (LeaderEffectType.RangedTakenDown, 0.1f, 0f, "Dominant"),
                (LeaderEffectType.SamePersonalityHaste, 0.1f, 0f, "Recessive"),
                (LeaderEffectType.SkillDamageUp, 0.1f, 0f, "Dominant"),
                (LeaderEffectType.SharedSkillCooldownDown, 0.15f, 0f, "Recessive"),
                (LeaderEffectType.HealShare, 0.2f, 0f, "Recessive"),
                (LeaderEffectType.SacrificeHeal, 0.05f, 3f, "Recessive"),
            };

            var col = new Dictionary<string, int>();
            for (int i = 0; i < table[0].Length; i++) col[table[0][i]] = i;
            var culture = System.Globalization.CultureInfo.InvariantCulture;

            for (int r = 9; r <= 20; r++)
            {
                string[] row = table[r];
                var e = expected[r - 9];
                Assert.AreEqual(r.ToString(), row[col["---"]]);
                Assert.AreEqual(e.dominance, row[col["Dominance"]], $"Id={r}");

                LeaderTraitDef def = LeaderTraitDef.Resolve(new LeaderTraitData
                {
                    Id = r,
                    EffectType = row[col["EffectType"]],
                    Param1 = float.Parse(row[col["Param1"]], culture),
                    Param2 = float.Parse(row[col["Param2"]], culture),
                    Param3 = float.Parse(row[col["Param3"]], culture),
                });

                Assert.IsNotNull(def, $"Id={r}");
                Assert.AreEqual(e.type, def.EffectType, $"Id={r}");
                Assert.AreEqual(e.p1, def.P1, $"Id={r} P1");
                Assert.AreEqual(e.p2, def.P2, $"Id={r} P2");
                Assert.AreEqual(0f, def.P3, $"Id={r} P3");
            }
        }

        [Test]
        public void Catalog_SharedDefs_ZeroSilent_UnknownRowNull()
        {
            var data = new FakeGameData().Add(
                new LeaderTraitData { Id = 1, EffectType = "MeleeDamageUp", Param1 = 0.08f },
                new LeaderTraitData { Id = 4, EffectType = "KillHeal", Param1 = 0.1f });
            LeaderTraitCatalog cat = LeaderTraitCatalog.Build(data);

            Assert.AreEqual(2, cat.Count);
            Assert.AreSame(cat.Find(4), cat.Find(4), "one def instance per trait");
            Assert.AreEqual(LeaderEffectType.KillHeal, cat.Find(4).EffectType);
            Assert.IsNull(cat.Find(0));

            LogAssert.Expect(LogType.Warning, new Regex("Id=7"));
            Assert.IsNull(cat.Find(7), "absent from a non-empty table → Warn + null");
            Assert.IsNull(LeaderTraitCatalog.Build(new FakeGameData()).Find(1), "no table at all → silent null");
        }
    }
}
