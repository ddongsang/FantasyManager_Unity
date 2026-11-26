using System;
using System.Collections.Generic;
using System.Text;
using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.SkillTestSupport;
using static FantasyManager.Tests.EditMode.LeaderTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// deck-leader spec §11.1 LeaderSimTests — the leader effects inside the real CombatSimulation: no leader effect =
    /// bit-identical to the legacy ctor (SkillGoldenTests scenario), tactic + leader given terms in one sum and taken
    /// terms as separate factors (team-tactics §4, 2026-11-25), leader death mid-round stopping the aura / GuardOath
    /// reductions at once, KillHeal (dead killer → none), SkillKillRefund (skill kill incl. a projectile detonation,
    /// area multi-kill once, dead caster / DoT / basic kill none), SkillCastRefund (§7.4.1: P1 1 / 0, reduction before
    /// OnSkillCast on the ForcedMarch-scaled cooldown, zero reduction → no proc, dead leader / other team → no draw,
    /// same seed → same procs), GuardOath
    /// (triggering hit unchanged, next hits reduced, 90 ticks from the next tick — projectile trigger included —,
    /// once per round, already-below at round start, round reset), HealReceivedUp (factor + MaxHp cap) and the
    /// OpeningRush move factor tick boundary + leader-death switch-off. Units: SkillTestSupport static role-less units.
    /// Effect amounts are compared against a paired run without the leader trait (no leader branch except
    /// SkillCastRefund draws RNG, so the rolls are identical).
    /// </summary>
    public class LeaderSimTests
    {
        private const float Rel = 1e-5f;

        private static SkillDef DamageSkill(int id = 1, float cooldown = 10f, float radius = 0f) =>
            Skill(id, Fxs(Fx(SkillEffectType.Damage, power: 1f)), cooldown: cooldown, radius: radius);

        private static void AssertRatio(float expected, float actual, float baseline, string msg) =>
            Assert.AreEqual(expected, actual / baseline, Rel, msg);

        private static void RunTicks(CombatSimulation sim, int n)
        {
            for (int i = 0; i < n; i++) sim.Tick();
        }

        // ── §7.0 bit-identical without a leader effect ────────────────────

        private static string Bits(float f) => BitConverter.SingleToInt32Bits(f).ToString();

        private static string Fingerprint(List<HeroCombatant> units, RoundResult r)
        {
            var ordered = new List<HeroCombatant>(units);
            ordered.Sort((a, b) => string.CompareOrdinal(a.HeroId, b.HeroId));
            var sb = new StringBuilder();
            sb.Append(r.Reason).Append(';').Append(r.TickCount).Append(';');
            foreach (HeroCombatant c in ordered)
            {
                sb.Append(c.HeroId).Append(':').Append(Bits(c.CurrentHp)).Append(',')
                    .Append(Bits(c.Position.X)).Append(',').Append(Bits(c.Position.Y)).Append(';');
            }
            return sb.Append(Bits(r.Team0SurvivingHp)).Append(';').Append(Bits(r.Team1SurvivingHp)).ToString();
        }

        [TestCase(77)]
        [TestCase(1234)]
        public void NoLeaderEffect_IsBitIdentical_ToTheLegacyCtor(int seed)
        {
            // The SkillGoldenTests 5v5 (all skills) through the legacy tuning ctor = the golden baseline.
            List<HeroCombatant> legacy = SkillGoldenTests.Build();
            RoundResult rl = new CombatSimulation(legacy, CombatRng.ForRound(seed, 1), Dt, RoundLength, null, 0.8f, 0.9f,
                Tuning(initialRatio: 0.5f)).RunToEnd();

            // 1) Leader ids set, but the leaders carry NO trait; every other hero carries a trait that would act if it led.
            List<HeroCombatant> idOnly = SkillGoldenTests.Build();
            foreach (HeroCombatant h in idOnly)
            {
                if (h.HeroId != "a-war" && h.HeroId != "f-war") h.LeaderTrait = Def(LeaderEffectType.MeleeDamageUp, 0.5f);
            }
            RoundResult ri = new CombatSimulation(idOnly, CombatRng.ForRound(seed, 1), Dt, RoundLength, null, 0.8f, 0.9f,
                Tuning(initialRatio: 0.5f), LeaderOnly("a-war"), LeaderOnly("f-war"), TeamTacticTuning.Default).RunToEnd();

            // 2) TeamTactics.None (no leader id) while EVERY hero carries a trait.
            List<HeroCombatant> none = SkillGoldenTests.Build();
            foreach (HeroCombatant h in none) h.LeaderTrait = Def(LeaderEffectType.GuardOath, 0.9f, 3f, 0.9f);
            RoundResult rn = new CombatSimulation(none, CombatRng.ForRound(seed, 1), Dt, RoundLength, null, 0.8f, 0.9f,
                Tuning(initialRatio: 0.5f), TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default).RunToEnd();

            string expected = Fingerprint(legacy, rl);
            Assert.AreEqual(expected, Fingerprint(idOnly, ri), "leader id without a trait");
            Assert.AreEqual(expected, Fingerprint(none, rn), "traits without a leader id");
        }

        [Test]
        public void LeaderDeadAtRoundStart_NoEffectThisRound()
        {
            HeroCombatant leader = Unit("L", 0, 0f, currentHp: 0f);
            HeroCombatant a = Unit("A", 0, 0f);
            HeroCombatant t = Unit("T", 1, 300f, range: 1f);
            leader.LeaderTrait = Def(LeaderEffectType.MeleeDamageUp, 0.08f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(leader, a, t), LeaderOnly("L"), TeamTactics.None, rec);

            Assert.IsNull(sim.LeaderSideOf(0).Leader);
            sim.Tick();
            Assert.AreEqual(1, rec.HitsBy(a).Count);
            Assert.AreEqual(0, rec.Leader.Count, "no leader this round → no effect event");
        }

        // ── §7.2 one sum ─────────────────────────────────────────────────

        private static float FirstHit(bool withLeader, TeamTactics team0, LeaderTraitDef def, out AttackResult result)
        {
            HeroCombatant a = Unit("A", 0, 0f);
            HeroCombatant t = Unit("T", 1, 300f, range: 1f);
            if (withLeader) a.LeaderTrait = def;
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(a, t), team0, TeamTactics.None, rec);
            sim.Tick();
            result = rec.HitsBy(a)[0];
            return result.Damage;
        }

        [Test]
        public void TacticAndLeaderGivenTerms_AddInOneSum()
        {
            var allIn = new TeamTactics(MoveTactic.None, OpTactic.AllIn, "A");
            LeaderTraitDef melee = Def(LeaderEffectType.MeleeDamageUp, 0.08f);

            float with = FirstHit(true, allIn, melee, out AttackResult r);
            float without = FirstHit(false, allIn, melee, out _);
            AssertRatio((1f + 0.15f + 0.08f) / (1f + 0.15f), with, without, "1 + 0.15 + 0.08 — added, not multiplied");
            Assert.AreEqual(0f, r.BonusDamage, "a constant buff is not split out (§8.3.2)");

            // Leader-only team: the sum is consulted although no tactic adds a term.
            float leaderOnly = FirstHit(true, LeaderOnly("A"), melee, out _);
            float plain = FirstHit(false, LeaderOnly("A"), melee, out _);
            AssertRatio(1.08f, leaderOnly, plain, "leader term alone");
        }

        // team-tactics §4 (2026-11-25) through the full sim path: given terms add, every taken term is its own factor.
        private static float HitOn(TeamTactics team0, TeamTactics team1, bool targetAura)
        {
            HeroCombatant a = Unit("A", 0, 0f);
            HeroCombatant t = Unit("T", 1, 300f, range: 1f);
            if (targetAura) t.LeaderTrait = Def(LeaderEffectType.LeaderAuraTakenDown, 400f, 0.1f); // T leads, distance 0
            var rec = new LeaderRecorder();
            LeaderSim(Units(a, t), team0, team1, rec).Tick();
            return rec.HitsBy(a)[0].Damage;
        }

        [Test]
        public void FullSim_MixedGivenAndTaken_AndMultiTaken_UseTheProduct()
        {
            float rolled = HitOn(TeamTactics.None, TeamTactics.None, false);
            var allIn = new TeamTactics(MoveTactic.None, OpTactic.AllIn, "A");
            var lastStand = new TeamTactics(MoveTactic.None, OpTactic.LastStand, "T");

            // Multi-taken only: LastStand cost +0.08, then the leader aura −0.1 → 1.08 × 0.9 (the old sum: 0.98).
            AssertRatio((1f + 0.08f) * (1f - 0.1f), HitOn(TeamTactics.None, lastStand, true), rolled, "two taken factors");

            // Mixed: AllIn +0.15 given × LastStand ×1.08 × aura ×0.9 (the old sum: 1.13).
            AssertRatio((1f + 0.15f) * (1f + 0.08f) * (1f - 0.1f), HitOn(allIn, lastStand, true), rolled,
                "given sum × taken product");

            // A single taken term keeps exactly 1 + t.
            AssertRatio(1f + 0.08f, HitOn(TeamTactics.None, lastStand, false), rolled, "one taken term");
        }

        // ── §7.2 leader death mid-round: the taken reductions stop at once ──

        [Test]
        public void LeaderDiesMidRound_AuraAndGuardOathReductionsStopAtOnce()
        {
            // Aura: E hits X (nearest) at tick 1 under the aura, then the leader falls; E's next hit is full damage.
            (List<AttackResult> hits, HeroCombatant x) AuraRun(bool withLeader)
            {
                HeroCombatant l = Unit("L", 0, 0f, range: 1f);
                HeroCombatant xx = Unit("X", 0, 100f, range: 1f);
                HeroCombatant e = Unit("E", 1, 600f, cooldown: 2f);
                if (withLeader) l.LeaderTrait = Def(LeaderEffectType.LeaderAuraTakenDown, 400f, 0.1f);
                var rec = new LeaderRecorder();
                CombatSimulation sim = LeaderSim(Units(l, xx, e), LeaderOnly("L"), TeamTactics.None, rec);
                sim.Tick();
                l.CurrentHp = 0f;
                RunTicks(sim, 80);
                return (rec.HitsBy(e), xx);
            }

            var aw = AuraRun(true);
            var ab = AuraRun(false);
            Assert.AreEqual(2, aw.hits.Count);
            AssertRatio(0.9f, aw.hits[0].Damage, ab.hits[0].Damage, "leader alive: −10%");
            Assert.IsTrue(aw.hits[1].Damage == ab.hits[1].Damage, "leader dead: no aura");

            // GuardOath: G triggers on the first hit, the leader falls, the second hit (still inside the 90 ticks) is full.
            (List<AttackResult> hits, HeroCombatant g) OathRun(bool withLeader)
            {
                HeroCombatant l = Unit("L", 0, 0f, range: 1f);
                HeroCombatant gg = Unit("G", 0, 100f, maxHp: 1000f, currentHp: 350f, range: 1f);
                HeroCombatant e = Unit("E", 1, 600f, cooldown: 2f);
                if (withLeader) l.LeaderTrait = Def(LeaderEffectType.GuardOath, 0.3f, 3f, 0.4f);
                var rec = new LeaderRecorder();
                CombatSimulation sim = LeaderSim(Units(l, gg, e), LeaderOnly("L"), TeamTactics.None, rec);
                sim.Tick();
                l.CurrentHp = 0f;
                RunTicks(sim, 80);
                return (rec.HitsBy(e), gg);
            }

            var gw = OathRun(true);
            var gb = OathRun(false);
            Assert.IsTrue(gw.g.GuardOathUsed, "triggered while the leader lived");
            Assert.Greater(gw.g.GuardOathTicks, 0, "the countdown keeps running (tick 81 < 91)");
            Assert.AreEqual(2, gw.hits.Count);
            Assert.IsTrue(gw.hits[1].Damage == gb.hits[1].Damage, "leader dead: no reduction despite ticks left");
        }

        // ── §7.4 KillHeal ────────────────────────────────────────────────

        [Test]
        public void KillHeal_KillerHealsMaxHpFraction_AnyDamageKind()
        {
            HeroCombatant k = Unit("K", 0, 0f, maxHp: 1000f, currentHp: 500f);
            HeroCombatant t = Unit("T", 1, 100f, maxHp: 1f, range: 1f);
            k.LeaderTrait = Def(LeaderEffectType.KillHeal, 0.1f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(k, t), LeaderOnly("K"), TeamTactics.None, rec);

            sim.Tick(); // K kills T with a basic attack
            Assert.IsFalse(t.IsAlive);
            Assert.AreEqual(600f, k.CurrentHp, 1e-3f, "500 + 1000 × 0.1");
            List<float> healed = rec.LeaderAmounts(LeaderEffectType.KillHeal);
            Assert.AreEqual(1, healed.Count);
            Assert.AreEqual(100f, healed[0], 1e-3f);
            Assert.AreSame(k, rec.Leader[0].subject, "subject = the killer");
            CollectionAssert.AreEqual(new[] { k }, rec.ProcSubjects(LeaderEffectType.KillHeal), "proc: + floating heal");

            // DoT kill by a living source that is not the leader: still a KillHeal (all damage kinds).
            HeroCombatant leader = Unit("L", 0, 0f, range: 1f);
            HeroCombatant src = Unit("S", 0, 0f, maxHp: 1000f, currentHp: 500f, range: 1f);
            HeroCombatant victim = Unit("V", 1, 3000f, maxHp: 10f, range: 1f);
            leader.LeaderTrait = Def(LeaderEffectType.KillHeal, 0.1f);
            CombatSimulation dotSim = LeaderSim(Units(leader, src, victim), LeaderOnly("L"), TeamTactics.None);
            victim.ApplyDot(99, 50f, 30, 1, src); // after the ctor (it clears statuses); first hit on tick 1 ①b
            dotSim.Tick();
            Assert.IsFalse(victim.IsAlive);
            Assert.AreEqual(600f, src.CurrentHp, 1e-3f);
        }

        [Test]
        public void KillHeal_DeadKiller_NoHeal()
        {
            HeroCombatant leader = Unit("L", 0, 0f, range: 1f);
            HeroCombatant src = Unit("S", 0, 0f, maxHp: 1000f, range: 1f);
            HeroCombatant victim = Unit("V", 1, 3000f, maxHp: 10f, range: 1f);
            leader.LeaderTrait = Def(LeaderEffectType.KillHeal, 0.1f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(leader, src, victim), LeaderOnly("L"), TeamTactics.None, rec);
            victim.ApplyDot(99, 50f, 30, 1, src);
            src.CurrentHp = 0f; // the DoT source is already dead when its poison kills

            sim.Tick();
            Assert.IsFalse(victim.IsAlive);
            Assert.AreEqual(0f, src.CurrentHp, "a dead killer is not healed");
            Assert.AreEqual(0, rec.LeaderAmounts(LeaderEffectType.KillHeal).Count);
            Assert.AreEqual(0, rec.Procs.Count);
        }

        [Test]
        public void KillHeal_FullHpKiller_CountsZero_NoProc()
        {
            // §8.6 (user 2026-11-25): nothing restored → the 0 still goes to the tally, but no floating-text proc.
            HeroCombatant k = Unit("K", 0, 0f, maxHp: 1000f, currentHp: 1000f);
            HeroCombatant t = Unit("T", 1, 100f, maxHp: 1f, range: 1f);
            k.LeaderTrait = Def(LeaderEffectType.KillHeal, 0.1f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(k, t), LeaderOnly("K"), TeamTactics.None, rec);

            sim.Tick();
            Assert.IsFalse(t.IsAlive);
            Assert.AreEqual(1000f, k.CurrentHp);
            List<float> healed = rec.LeaderAmounts(LeaderEffectType.KillHeal);
            Assert.AreEqual(1, healed.Count, "the tally event is still sent");
            Assert.AreEqual(0f, healed[0]);
            Assert.AreEqual(0, rec.ProcSubjects(LeaderEffectType.KillHeal).Count, "no proc for a zero heal");
        }

        // ── §7.4 SkillKillRefund ─────────────────────────────────────────

        [Test]
        public void SkillKillRefund_SkillKill_HalvesThatSlotsCooldown()
        {
            HeroCombatant c = Unit("C", 0, 0f);
            HeroCombatant t = Unit("T", 1, 100f, maxHp: 1f, range: 1f);
            Equip(c, DamageSkill(cooldown: 10f));
            c.LeaderTrait = Def(LeaderEffectType.SkillKillRefund, 0.5f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(c, t), LeaderOnly("C"), TeamTactics.None, rec);

            sim.Tick();
            Assert.IsFalse(t.IsAlive);
            Assert.AreEqual(5f, c.Skills[0].CooldownRemaining, 1e-5f, "10 × (1 − 0.5)");
            List<float> refund = rec.LeaderAmounts(LeaderEffectType.SkillKillRefund);
            Assert.AreEqual(1, refund.Count);
            Assert.AreEqual(5f, refund[0], 1e-5f, "seconds removed");
            CollectionAssert.AreEqual(new[] { c }, rec.ProcSubjects(LeaderEffectType.SkillKillRefund), "proc subject = the caster");
        }

        [Test]
        public void SkillKillRefund_AreaMultiKill_OnlyOnce()
        {
            HeroCombatant c = Unit("C", 0, 0f);
            HeroCombatant t1 = Unit("T1", 1, 100f, maxHp: 1f, range: 1f);
            HeroCombatant t2 = Unit("T2", 1, 120f, maxHp: 1f, range: 1f);
            Equip(c, DamageSkill(cooldown: 10f, radius: 500f));
            c.LeaderTrait = Def(LeaderEffectType.SkillKillRefund, 0.5f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(c, t1, t2), LeaderOnly("C"), TeamTactics.None, rec);

            sim.Tick();
            Assert.IsFalse(t1.IsAlive);
            Assert.IsFalse(t2.IsAlive);
            Assert.AreEqual(5f, c.Skills[0].CooldownRemaining, 1e-5f, "two kills in one ApplyAt → one refund");
            Assert.AreEqual(1, rec.LeaderAmounts(LeaderEffectType.SkillKillRefund).Count);
        }

        // Skill PROJECTILE: the kill happens at the detonation (step ① of a later tick) — refunded then; a caster that
        // died while the projectile flew is not (killer alive required, §7.4). Leader L is a separate living hero.
        private static (HeroCombatant c, HeroCombatant t, LeaderRecorder rec) ProjectileKill(bool casterDiesInFlight,
            bool withLeader = true)
        {
            HeroCombatant l = Unit("L", 0, -200f, range: 1f);
            HeroCombatant c = Unit("C", 0, 0f);
            HeroCombatant t = Unit("T", 1, 600f, maxHp: 1f, range: 1f);
            Equip(c, Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)), delivery: SkillDelivery.Projectile,
                projectileSpeed: 300f, cooldown: 10f)); // 600 / (300 / 30) = 60 ticks of flight
            if (withLeader) l.LeaderTrait = Def(LeaderEffectType.SkillKillRefund, 0.5f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(l, c, t), LeaderOnly("L"), TeamTactics.None, rec);
            sim.Tick(); // cast + launch
            Assert.IsTrue(t.IsAlive, "still in flight");
            if (casterDiesInFlight) c.CurrentHp = 0f;
            for (int i = 0; i < 200 && t.IsAlive; i++) sim.Tick();
            Assert.IsFalse(t.IsAlive, "the detonation kills (target parts land even for a dead caster)");
            return (c, t, rec);
        }

        [Test]
        public void SkillKillRefund_ProjectileDetonationKill_Refunded_DeadCasterNot()
        {
            var w = ProjectileKill(false);
            var b = ProjectileKill(false, withLeader: false);
            List<float> refund = w.rec.LeaderAmounts(LeaderEffectType.SkillKillRefund);
            Assert.AreEqual(1, refund.Count);
            // At the detonation the remaining cooldown `before` is halved (amount = before × 0.5 = after); the caster's
            // own TickTimers of that tick then subtracts dt — the leader-less run subtracts dt from `before`.
            Assert.AreEqual(refund[0] - Dt, w.c.Skills[0].CooldownRemaining, 1e-4f);
            Assert.AreEqual(2f * refund[0] - Dt, b.c.Skills[0].CooldownRemaining, 1e-4f);
            CollectionAssert.AreEqual(new[] { w.c }, w.rec.ProcSubjects(LeaderEffectType.SkillKillRefund));

            var dead = ProjectileKill(true);
            Assert.AreEqual(0, dead.rec.LeaderAmounts(LeaderEffectType.SkillKillRefund).Count, "dead caster → no refund");
            Assert.AreEqual(0, dead.rec.Procs.Count);
        }

        [Test]
        public void SkillKillRefund_BasicOrDotKill_NoRefund()
        {
            // Basic-attack kill (the skill is on its round-start cooldown).
            HeroCombatant c = Unit("C", 0, 0f);
            HeroCombatant t = Unit("T", 1, 100f, maxHp: 1f, range: 1f);
            Equip(c, DamageSkill(cooldown: 10f));
            c.LeaderTrait = Def(LeaderEffectType.SkillKillRefund, 0.5f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(c, t), LeaderOnly("C"), TeamTactics.None, rec, initialRatio: 1f);
            sim.Tick();
            Assert.IsFalse(t.IsAlive);
            Assert.AreEqual(10f - Dt, c.Skills[0].CooldownRemaining, 1e-4f, "only the tick countdown");

            // DoT kill (Q-L4: excluded in v1).
            HeroCombatant c2 = Unit("C2", 0, 0f, range: 1f);
            HeroCombatant v = Unit("V", 1, 3000f, maxHp: 10f, range: 1f);
            Equip(c2, DamageSkill(cooldown: 10f));
            c2.LeaderTrait = Def(LeaderEffectType.SkillKillRefund, 0.5f);
            CombatSimulation dotSim = LeaderSim(Units(c2, v), LeaderOnly("C2"), TeamTactics.None, rec, initialRatio: 1f);
            v.ApplyDot(99, 50f, 30, 1, c2);
            dotSim.Tick();
            Assert.IsFalse(v.IsAlive);
            Assert.AreEqual(10f - Dt, c2.Skills[0].CooldownRemaining, 1e-4f);
            Assert.AreEqual(0, rec.LeaderAmounts(LeaderEffectType.SkillKillRefund).Count);
        }

        // ── §7.4.1 SkillCastRefund (마력 순환) ─────────────────────────────
        // Scenario: leader L (no skill, can't reach anyone), caster C (Damage skill, ready on tick 1, Attack 100, no
        // defense / evade / crit), target T (range 1, can't hit back). Role-less units → no WeightedPick; evade/crit 0 →
        // RollPercent draws nothing, so on tick 1 the ONLY draws are SkillCastRefund's roll (when it applies) and the
        // skill's variance. Skill damage = 100 × variance.

        private static (HeroCombatant l, HeroCombatant c, HeroCombatant t, LeaderRecorder rec, CombatSimulation sim)
            CastScenario(LeaderTraitDef leaderDef, LeaderTraitDef enemyDef = null, int seed = 1,
                float skillCooldown = 10f, float casterAttackCd = 1000f)
        {
            HeroCombatant l = Unit("L", 0, -200f, range: 1f);
            HeroCombatant c = Unit("C", 0, 0f, cooldown: casterAttackCd);
            HeroCombatant t = Unit("T", 1, 100f, range: 1f);
            Equip(c, DamageSkill(cooldown: skillCooldown));
            l.LeaderTrait = leaderDef;
            t.LeaderTrait = enemyDef;
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(l, c, t), LeaderOnly("L"), LeaderOnly("T"), rec, seed);
            return (l, c, t, rec, sim);
        }

        // The skill variance when `skip` draws were consumed before it on a fresh ForRound(seed, 1) stream.
        private static float VarianceAfter(int seed, int skip)
        {
            CombatRng rng = CombatRng.ForRound(seed, 1);
            for (int i = 0; i < skip; i++) rng.NextFloat01();
            return rng.Range(0.9f, 1.1f);
        }

        [Test]
        public void SkillCastRefund_P1One_ReducesTheJustSetCooldown_BeforeOnSkillCast()
        {
            var w = CastScenario(Def(LeaderEffectType.SkillCastRefund, 1f, 0.5f));
            w.sim.Tick();

            Assert.AreEqual(1, w.rec.Casts.Count);
            Assert.AreEqual(5f, w.c.Skills[0].CooldownRemaining, 1e-5f, "10 × (1 − 0.5)");
            Assert.AreEqual(5f, w.rec.Casts[0].cooldownAtCast, 1e-5f, "already reduced when OnSkillCast fires");
            List<float> amounts = w.rec.LeaderAmounts(LeaderEffectType.SkillCastRefund);
            Assert.AreEqual(1, amounts.Count);
            Assert.AreEqual(5f, amounts[0], 1e-5f, "seconds removed");
            Assert.AreSame(w.l, w.rec.Leader[0].leader);
            CollectionAssert.AreEqual(new[] { w.c }, w.rec.ProcSubjects(LeaderEffectType.SkillCastRefund),
                "an ally's cast — subject = the caster");

            // The roll sits before the skill's variance: one draw consumed first.
            Assert.AreEqual(100f * VarianceAfter(1, 1), w.rec.SkillHits[0].result.Damage, 1e-3f);
        }

        [Test]
        public void SkillCastRefund_LeaderCasting_AlsoRefunds()
        {
            HeroCombatant c = Unit("C", 0, 0f);
            HeroCombatant t = Unit("T", 1, 100f, range: 1f);
            Equip(c, DamageSkill(cooldown: 10f));
            c.LeaderTrait = Def(LeaderEffectType.SkillCastRefund, 1f, 0.5f);
            var rec = new LeaderRecorder();
            LeaderSim(Units(c, t), LeaderOnly("C"), TeamTactics.None, rec).Tick();
            Assert.AreEqual(5f, c.Skills[0].CooldownRemaining, 1e-5f, "the leader itself is an ally (§7.0)");
            CollectionAssert.AreEqual(new[] { c }, rec.ProcSubjects(LeaderEffectType.SkillCastRefund));
        }

        [Test]
        public void SkillCastRefund_P1Zero_NeverReduces_ButStillDrawsOnce()
        {
            var w = CastScenario(Def(LeaderEffectType.SkillCastRefund, 0f, 0.5f));
            var plain = CastScenario(null);
            w.sim.Tick();
            plain.sim.Tick();

            Assert.AreEqual(10f, w.c.Skills[0].CooldownRemaining, "a draw is never < 0");
            Assert.AreEqual(0, w.rec.Leader.Count, "a failed roll sends no event");
            Assert.AreEqual(0, w.rec.Procs.Count);
            // The effect's team draws (§7.4.1: "이 효과가 있는 팀은 … 한 칸씩 밀린다"); the plain run does not.
            Assert.AreEqual(100f * VarianceAfter(1, 1), w.rec.SkillHits[0].result.Damage, 1e-3f, "roll consumed");
            Assert.AreEqual(100f * VarianceAfter(1, 0), plain.rec.SkillHits[0].result.Damage, 1e-3f, "no roll");
            Assert.AreNotEqual(VarianceAfter(1, 0), VarianceAfter(1, 1), "fixture sanity: the two variances differ");
        }

        [Test]
        public void SkillCastRefund_ForcedMarchScaledCooldown_IsTheOneReduced()
        {
            HeroCombatant l = Unit("L", 0, -500f, moveSpeed: 125f, range: 1f); // the team's fastest → C gets the ratio
            HeroCombatant c = Unit("C", 0, 0f, moveSpeed: 100f);
            HeroCombatant t = Unit("T", 1, 100f, range: 1f);
            Equip(c, DamageSkill(cooldown: 10f));
            l.LeaderTrait = Def(LeaderEffectType.SkillCastRefund, 1f, 0.5f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(l, c, t), new TeamTactics(MoveTactic.ForcedMarch, OpTactic.None, "L"),
                TeamTactics.None, rec);
            Assert.Greater(c.TacticSkillCdMul, 1f, "fixture: ForcedMarch scales C's skill cooldown");
            float scaled = 10f * c.TacticSkillCdMul;

            sim.Tick();
            Assert.AreEqual(scaled * 0.5f, c.Skills[0].CooldownRemaining, 1e-4f, "(10 × ratio) × (1 − 0.5)");
            Assert.AreEqual(scaled * 0.5f, rec.LeaderAmounts(LeaderEffectType.SkillCastRefund)[0], 1e-4f);
        }

        [Test]
        public void SkillCastRefund_ZeroReduction_TallySent_NoProc()
        {
            // §8.6 — nothing removed (P2 = 0) → the 0 still goes to the tally, no floating-text proc.
            var w = CastScenario(Def(LeaderEffectType.SkillCastRefund, 1f, 0f));
            w.sim.Tick();
            Assert.AreEqual(10f, w.c.Skills[0].CooldownRemaining);
            List<float> amounts = w.rec.LeaderAmounts(LeaderEffectType.SkillCastRefund);
            Assert.AreEqual(1, amounts.Count);
            Assert.AreEqual(0f, amounts[0]);
            Assert.AreEqual(0, w.rec.ProcSubjects(LeaderEffectType.SkillCastRefund).Count);
        }

        [Test]
        public void SkillCastRefund_DeadLeader_NothingAndNoDraw()
        {
            var w = CastScenario(Def(LeaderEffectType.SkillCastRefund, 1f, 0.5f));
            w.l.CurrentHp = 0f; // the leader falls after the round start (LeaderSide kept, IsActive false)
            w.sim.Tick();
            Assert.AreEqual(10f, w.c.Skills[0].CooldownRemaining);
            Assert.AreEqual(0, w.rec.Leader.Count);
            Assert.AreEqual(0, w.rec.Procs.Count);
            Assert.AreEqual(100f * VarianceAfter(1, 0), w.rec.SkillHits[0].result.Damage, 1e-3f, "no roll consumed");
        }

        [Test]
        public void SkillCastRefund_OtherTeamsEffect_CasterTeamDrawsNothing()
        {
            // Only the ENEMY leader has the effect (and never casts): C's cast is bit-identical to the plain run.
            var w = CastScenario(null, enemyDef: Def(LeaderEffectType.SkillCastRefund, 1f, 0.5f));
            var plain = CastScenario(null);
            w.sim.Tick();
            plain.sim.Tick();
            Assert.AreEqual(10f, w.c.Skills[0].CooldownRemaining);
            Assert.AreEqual(0, w.rec.Leader.Count);
            Assert.IsTrue(w.rec.SkillHits[0].result.Damage == plain.rec.SkillHits[0].result.Damage, "same bits");
        }

        [TestCase(77)]
        [TestCase(1234)]
        public void SkillCastRefund_OnNonLeaders_IsBitIdentical_ToTheLegacyCtor(int seed)
        {
            // The SkillGoldenTests 5v5 (every hero casts): every NON-leader carries SkillCastRefund (P1 = 1) — it would
            // act if it led — while the leaders carry none → no team draws → identical to the legacy run.
            List<HeroCombatant> legacy = SkillGoldenTests.Build();
            RoundResult rl = new CombatSimulation(legacy, CombatRng.ForRound(seed, 1), Dt, RoundLength, null, 0.8f, 0.9f,
                Tuning(initialRatio: 0.5f)).RunToEnd();

            List<HeroCombatant> traits = SkillGoldenTests.Build();
            foreach (HeroCombatant h in traits)
            {
                if (h.HeroId != "a-war" && h.HeroId != "f-war") h.LeaderTrait = Def(LeaderEffectType.SkillCastRefund, 1f, 0.5f);
            }
            RoundResult rt = new CombatSimulation(traits, CombatRng.ForRound(seed, 1), Dt, RoundLength, null, 0.8f, 0.9f,
                Tuning(initialRatio: 0.5f), LeaderOnly("a-war"), LeaderOnly("f-war"), TeamTacticTuning.Default).RunToEnd();

            Assert.AreEqual(Fingerprint(legacy, rl), Fingerprint(traits, rt));
        }

        // A 20 s run with a 0.9 s skill (always ready again before the next beat) and a 1 s action beat (~20 casts),
        // chance 0.5.
        private const float ChanceSkillCd = 0.9f;

        private static (List<float> castCds, List<float> amounts) ChanceRun(int seed)
        {
            var w = CastScenario(Def(LeaderEffectType.SkillCastRefund, 0.5f, 0.5f), seed: seed, skillCooldown: ChanceSkillCd,
                casterAttackCd: 1f);
            RunTicks(w.sim, 600);
            var cds = new List<float>();
            foreach (var cast in w.rec.Casts) cds.Add(cast.cooldownAtCast);
            return (cds, w.rec.LeaderAmounts(LeaderEffectType.SkillCastRefund));
        }

        [TestCase(7)]
        [TestCase(2024)]
        public void SkillCastRefund_Chance_SameSeedSameProcs(int seed)
        {
            var a = ChanceRun(seed);
            var b = ChanceRun(seed);
            CollectionAssert.AreEqual(a.castCds, b.castCds, "same seed → same cast-time cooldowns");
            CollectionAssert.AreEqual(a.amounts, b.amounts, "same seed → same procs");

            Assert.Greater(a.castCds.Count, 10, "fixture: many casts");
            int reduced = 0;
            float halved = ChanceSkillCd * 0.5f;
            foreach (float cd in a.castCds)
            {
                if (Math.Abs(cd - halved) < 1e-6f) reduced++;
                else Assert.AreEqual(ChanceSkillCd, cd, 1e-6f, "either untouched or halved");
            }
            Assert.AreEqual(reduced, a.amounts.Count, "one tally event per successful roll");
            Assert.Greater(reduced, 0, "chance 0.5 over many casts: some succeed");
            Assert.Less(reduced, a.castCds.Count, "… and some fail");
        }

        // ── §7.6 GuardOath ───────────────────────────────────────────────

        private static (HeroCombatant g,HeroCombatant e, LeaderRecorder rec, CombatSimulation sim) OathScenario(
            bool withLeader, float startHp, float projectileSpeed = 0f)
        {
            HeroCombatant g = Unit("G", 0, 0f, maxHp: 1000f, currentHp: startHp, range: 1f);
            HeroCombatant e = Unit("E", 1, 500f, cooldown: 2f, projectileSpeed: projectileSpeed);
            if (withLeader) g.LeaderTrait = Def(LeaderEffectType.GuardOath, 0.3f, 3f, 0.4f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(g, e), LeaderOnly("G"), TeamTactics.None, rec);
            return (g, e, rec, sim);
        }

        [Test]
        public void GuardOath_TriggerHitUnchanged_NextReduced_90Ticks_OncePerRound()
        {
            var w = OathScenario(true, 350f);
            var b = OathScenario(false, 350f);

            w.sim.Tick();
            b.sim.Tick();
            Assert.IsTrue(w.g.GuardOathUsed, "350 − ~100 < 300 → triggered by the first hit");
            Assert.AreEqual(90, w.g.GuardOathTicks, "set this tick; the ①b countdown starts next tick");
            Assert.IsTrue(w.rec.HitsBy(w.e)[0].Damage == b.rec.HitsBy(b.e)[0].Damage, "the triggering hit is not reduced");
            CollectionAssert.AreEqual(new[] { w.g }, w.rec.ProcSubjects(LeaderEffectType.GuardOath), "trigger proc, subject = the ally");
            Assert.AreEqual(0, w.rec.LeaderAmounts(LeaderEffectType.GuardOath).Count, "nothing prevented yet");

            w.sim.Tick();
            b.sim.Tick();
            Assert.AreEqual(89, w.g.GuardOathTicks);
            for (int i = 3; i <= 90; i++)
            {
                w.sim.Tick();
                b.sim.Tick();
            }
            Assert.AreEqual(2, w.rec.HitsBy(w.e).Count, "second hit (≈ tick 61) inside the oath");
            float rolled = b.rec.HitsBy(b.e)[1].Damage;
            AssertRatio(0.6f, w.rec.HitsBy(w.e)[1].Damage, rolled, "−0.4 while the oath runs");
            List<float> amounts = w.rec.LeaderAmounts(LeaderEffectType.GuardOath);
            Assert.AreEqual(1, amounts.Count);
            Assert.AreEqual(rolled * 0.4f, amounts[0], rolled * Rel, "prevented = rolled × 1 × 1 × (1 − 0.6)");
            Assert.AreEqual(1, w.rec.Procs.Count, "one trigger proc per round");
            Assert.AreEqual(1, w.g.GuardOathTicks, "after tick 90");

            w.sim.Tick();
            b.sim.Tick();
            Assert.AreEqual(0, w.g.GuardOathTicks, "90 decrements: ticks 2..91");

            for (int i = 92; i <= 130; i++)
            {
                w.sim.Tick();
                b.sim.Tick();
            }
            Assert.AreEqual(3, w.rec.HitsBy(w.e).Count, "third hit (≈ tick 121)");
            Assert.IsTrue(w.rec.HitsBy(w.e)[2].Damage == b.rec.HitsBy(b.e)[2].Damage, "expired → full damage");
            Assert.AreEqual(0, w.g.GuardOathTicks, "once per round — no re-trigger below 30%");
            Assert.IsTrue(w.g.IsAlive);

            // Next round: reset.
            LeaderSim(Units(w.g, w.e), LeaderOnly("G"), TeamTactics.None);
            Assert.IsFalse(w.g.GuardOathUsed);
            Assert.AreEqual(0, w.g.GuardOathTicks);
        }

        [Test]
        public void GuardOath_AlreadyBelowAtRoundStart_TriggersOnFirstDamage()
        {
            var w = OathScenario(true, 200f);
            var b = OathScenario(false, 200f);
            Assert.IsFalse(w.g.GuardOathUsed, "no trigger without damage");
            w.sim.Tick();
            b.sim.Tick();
            Assert.IsTrue(w.g.GuardOathUsed);
            Assert.AreEqual(90, w.g.GuardOathTicks);
            Assert.IsTrue(w.rec.HitsBy(w.e)[0].Damage == b.rec.HitsBy(b.e)[0].Damage);
        }

        [Test]
        public void GuardOath_ProjectileTrigger_CountdownStartsNextTick()
        {
            var w = OathScenario(true, 350f, projectileSpeed: 100000f); // 1-tick flight: launch tick 1, impact tick 2 ①
            w.sim.Tick();
            Assert.AreEqual(0, w.g.GuardOathTicks, "still in flight");
            w.sim.Tick();
            Assert.IsTrue(w.g.GuardOathUsed);
            Assert.AreEqual(90, w.g.GuardOathTicks, "triggered in step ① — the same tick's ①b does not count it");
            w.sim.Tick();
            Assert.AreEqual(89, w.g.GuardOathTicks);
        }

        // ── §7.5 HealReceivedUp ──────────────────────────────────────────

        private static (HeroCombatant ally, LeaderRecorder rec) HealOnce(bool withLeader, float allyHp)
        {
            HeroCombatant h = Unit("H", 0, 0f);
            HeroCombatant a = Unit("A", 0, 100f, maxHp: 1000f, currentHp: allyHp, range: 1f);
            HeroCombatant e = Unit("E", 1, 900f, range: 1f);
            Equip(h, Skill(50, Fxs(Fx(SkillEffectType.Heal, power: 1f)), side: SkillTargetSide.Ally, range: 600f,
                rule: SkillAutoRule.AllyHpBelow, autoParam: 99f));
            if (withLeader) h.LeaderTrait = Def(LeaderEffectType.HealReceivedUp, 0.2f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(h, a, e), LeaderOnly("H"), TeamTactics.None, rec);
            sim.Tick();
            return (a, rec);
        }

        [Test]
        public void HealReceivedUp_BoostsTheHeal_CapAtMaxHp()
        {
            var w = HealOnce(true, 500f);
            var b = HealOnce(false, 500f);
            Assert.AreEqual(600f, b.ally.CurrentHp, 1e-3f, "Attack 100 × Power 1");
            Assert.AreEqual(620f, w.ally.CurrentHp, 1e-3f, "× (1 + 0.2)");
            Assert.AreEqual(120f, w.rec.Heals[0].amount, 1e-3f, "OnHealed reports the boosted heal");
            List<float> extra = w.rec.LeaderAmounts(LeaderEffectType.HealReceivedUp);
            Assert.AreEqual(1, extra.Count);
            Assert.AreEqual(20f, extra[0], 1e-3f, "boosted 120 − plain 100");

            var capped = HealOnce(true, 950f);
            Assert.AreEqual(1000f, capped.ally.CurrentHp, "MaxHp cap kept");
            Assert.AreEqual(0f, capped.rec.LeaderAmounts(LeaderEffectType.HealReceivedUp)[0], 1e-4f,
                "50 healed either way → nothing extra");
        }

        // ── §7.3 OpeningRush move factor ─────────────────────────────────

        [Test]
        public void OpeningRush_MoveFactor_Ticks1To300_OffFrom301_LeaderDeathOffNextTick()
        {
            HeroCombatant l = Unit("L", 0, 0f, range: 1f);
            HeroCombatant m = Unit("M", 0, 0f, range: 1f);
            HeroCombatant e = Unit("E", 1, 900f, range: 1f);
            l.LeaderTrait = Def(LeaderEffectType.OpeningRush, 10f, 0.2f, 0.1f);
            CombatSimulation sim = LeaderSim(Units(l, m, e), LeaderOnly("L"), TeamTactics.None, roundLength: 20f);

            Assert.AreEqual(1.2f, m.LeaderMoveMul, 1e-6f, "round start (§7.7 step 7)");
            Assert.AreEqual(1f, e.LeaderMoveMul, "the other team");
            RunTicks(sim, 300);
            Assert.AreEqual(1.2f, m.LeaderMoveMul, 1e-6f, "tick 300 (start ≈ 9.967 s) still on");
            sim.Tick();
            Assert.AreEqual(1f, m.LeaderMoveMul, "tick 301 (start ≥ 10 s) off");

            // Leader falls mid-round: the speed switches off from the next tick start.
            CombatSimulation next = LeaderSim(Units(l, m, e), LeaderOnly("L"), TeamTactics.None, roundLength: 20f);
            next.Tick();
            Assert.AreEqual(1.2f, m.LeaderMoveMul, 1e-6f);
            l.CurrentHp = 0f;
            Assert.AreEqual(1.2f, m.LeaderMoveMul, 1e-6f, "unchanged until the next tick start");
            next.Tick();
            Assert.AreEqual(1f, m.LeaderMoveMul);
        }
    }
}
