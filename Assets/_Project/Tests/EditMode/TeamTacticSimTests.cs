using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// team-tactics spec §11.1 TeamTacticSimTests — the tactics inside the real CombatSimulation: ForcedMarch
    /// (living fastest, cast + round-start skill cooldown, processing order kept), Skirmish (ranged only),
    /// OpeningBurst phase boundaries, AllIn payment, the damage multiplier at all three damage sites, FocusFire
    /// judged at projectile arrival, Preserve (start / skipped actions / return + return cost / no healed early return / enemy-pick
    /// exclusion / reaction lock / taunt / in-flight + area hits / ally heal / round reset), and determinism
    /// (same seed twice, TeamTactics.None == the legacy ctor bit for bit).
    /// Fixtures: SkillTestSupport static role-less units (no WeightedPick draw unless a role is given).
    /// </summary>
    public class TeamTacticSimTests
    {
        private static readonly TeamTactics NoTactics = TeamTactics.None;
        private static readonly TeamTactics Preserve = new TeamTactics(MoveTactic.None, OpTactic.Preserve);

        private static TeamTactics Tactics(MoveTactic move = MoveTactic.None, OpTactic op = OpTactic.None,
            string leader = null) => new TeamTactics(move, op, leader);

        private static List<HeroCombatant> Units(params HeroCombatant[] units) => new List<HeroCombatant>(units);

        private static SkillDef DamageSkill(int id = 1, float power = 1f, float cooldown = 1000f, float radius = 0f) =>
            Skill(id, Fxs(Fx(SkillEffectType.Damage, power: power)), cooldown: cooldown, radius: radius);

        private static HeroRoleAssignment RoleOf(PositionBehavior p, TargetPriority t, ReactionPattern r) =>
            new HeroRoleAssignment(p, t, r);

        private static int CountStartedBy(SkillRecorder rec, HeroCombatant attacker)
        {
            int n = 0;
            foreach (var s in rec.Started) if (ReferenceEquals(s.attacker, attacker)) n++;
            return n;
        }

        private static int CountCastsBy(SkillRecorder rec, HeroCombatant caster)
        {
            int n = 0;
            foreach (var c in rec.Casts) if (ReferenceEquals(c.caster, caster)) n++;
            return n;
        }

        // ── §3.1 ForcedMarch ─────────────────────────────────────────────

        [Test]
        public void ForcedMarch_LivingFastest_InitialSkillCooldown_ProcessOrderKept()
        {
            HeroCombatant slow = Unit("slow", 0, 0f, moveSpeed: 100f);
            HeroCombatant fast = Unit("fast", 0, 0f, 100f, moveSpeed: 200f);
            HeroCombatant deadFast = Unit("deadFast", 0, 0f, 200f, moveSpeed: 400f, currentHp: 0f);
            HeroCombatant e = Unit("e", 1, 1000f, moveSpeed: 150f, range: 0f);
            Equip(slow, DamageSkill(cooldown: 5f));

            CombatSimulation sim = TacticSim(Units(slow, fast, deadFast, e), Tactics(MoveTactic.ForcedMarch), NoTactics,
                initialRatio: 0.5f);

            Assert.AreEqual(1.25f, slow.TacticMoveMul, 1e-6f, "200 / 100 = 2, capped at 1.25 — the dead 400 hero is ignored");
            Assert.AreEqual(1.25f, slow.TacticSkillCdMul, 1e-6f);
            Assert.AreEqual(125f, slow.EffectiveMoveSpeed, 1e-4f);
            Assert.AreEqual(3.125f, slow.Skills[0].CooldownRemaining, 1e-5f, "round start: Cooldown × ratio × mul = 5 × 0.5 × 1.25");
            Assert.AreEqual(1f, fast.TacticMoveMul, "the fastest hero is unchanged");
            Assert.AreEqual(1f, e.TacticMoveMul, "the other team is untouched");

            // Processing order still by BASE Stats.MoveSpeed (desc) — not the tactic speed (§3.0).
            string[] order = { "deadFast", "fast", "e", "slow" };
            for (int i = 0; i < order.Length; i++) Assert.AreEqual(order[i], sim.Combatants[i].HeroId);
        }

        [Test]
        public void ForcedMarch_CastCooldownTimesRatio_NextRoundFollowsTheLiving()
        {
            HeroCombatant slow = Unit("slow", 0, 0f, moveSpeed: 100f);
            HeroCombatant fast = Unit("fast", 0, -100f, moveSpeed: 200f, range: 0f);
            HeroCombatant e = Unit("e", 1, 300f, range: 0f);
            Equip(slow, DamageSkill(cooldown: 5f));
            var rec = new SkillRecorder();
            CombatSimulation sim = TacticSim(Units(slow, fast, e), Tactics(MoveTactic.ForcedMarch), NoTactics, rec);

            Step(sim, rec);
            Assert.AreEqual(1, CountCastsBy(rec, slow));
            Assert.AreEqual(6.25f, slow.Skills[0].CooldownRemaining, 1e-5f, "cast: Cooldown × 1.25 (capped)");

            fast.CurrentHp = 0f; // the fast hero fell in round 1
            TacticSim(Units(slow, fast, e), Tactics(MoveTactic.ForcedMarch), NoTactics, round: 2);
            Assert.AreEqual(1f, slow.TacticMoveMul, "round 2: the fastest LIVING teammate is itself");
            Assert.AreEqual(1f, slow.TacticSkillCdMul);
        }

        // ── §3.2 Skirmish ────────────────────────────────────────────────

        [Test]
        public void Skirmish_RangedOnly_LockAndAttackInterval_FasterBackpedal()
        {
            HeroCombatant r = Unit("r", 0, 0f, cooldown: 1f, projectileSpeed: 1000f);
            HeroCombatant m = Unit("m", 0, 0f, 50f, cooldown: 1f);
            HeroCombatant e = Unit("e", 1, 300f, range: 0f);
            CombatSimulation sim = TacticSim(Units(r, m, e), Tactics(MoveTactic.Skirmish), NoTactics);

            sim.Tick(); // both attack on the first beat
            Assert.AreEqual(0.4f, r.MoveLockRemaining, 1e-6f, "ranged: Skirmish lock");
            Assert.AreEqual(1.1f, r.AttackCooldownRemaining, 1e-6f, "ranged: interval × 1.1");
            Assert.AreEqual(CombatTuning.DefaultActionMoveLockSeconds, m.MoveLockRemaining, 1e-6f, "melee: unchanged");
            Assert.AreEqual(1f, m.AttackCooldownRemaining, 1e-6f, "melee: unchanged");

            // Retreat-role back-off at step × 0.9 instead of the tuning's 0.6 (HeroAi backpedal path).
            HeroCombatant k = Unit("k", 0, 100f, moveSpeed: 100f, range: 200f, projectileSpeed: 1000f,
                role: RoleOf(PositionBehavior.Retreat, TargetPriority.None, ReactionPattern.None));
            HeroCombatant foe = Unit("foe", 1, 0f);
            TeamTacticRules.ApplyMoveSlot(k, MoveTactic.Skirmish, 0f, TeamTacticTuning.Default);
            HeroAi.ApplyMovement(k, foe, new FakeCombatContext(k, foe), 1f);
            Assert.AreEqual(190f, k.Position.X, 1e-3f, "100 + 100 × 0.9");
            Assert.IsTrue(k.IsBackpedaling);
        }

        // ── §3.5 OpeningBurst ────────────────────────────────────────────

        private static void AssertPhase(HeroCombatant c, float move, float cd, string msg)
        {
            Assert.AreEqual(move, c.TacticPhaseMoveMul, 1e-6f, "move: " + msg);
            Assert.AreEqual(cd, c.TacticPhaseAttackCdMul, 1e-6f, "cd: " + msg);
        }

        [Test]
        public void OpeningBurst_PhasesByTickStartTime_RestartNextRound()
        {
            const float dt = 0.5f; // exact binary steps → exact boundaries
            HeroCombatant b = Unit("b", 0, 0f, moveSpeed: 100f, range: 0f);
            HeroCombatant e = Unit("e", 1, 1000f, range: 0f);
            CombatSimulation sim = TacticSim(Units(b, e), Tactics(op: OpTactic.OpeningBurst), NoTactics, dt: dt);

            AssertPhase(b, 1.2f, 0.8f, "round start");
            Assert.AreEqual(120f, b.EffectiveMoveSpeed, 1e-3f);
            AssertPhase(e, 1f, 1f, "other team");

            for (int i = 0; i < 30; i++) sim.Tick(); // tick starts 0 .. 14.5
            Assert.AreEqual(15f, sim.Elapsed, 1e-4f);
            AssertPhase(b, 1.2f, 0.8f, "last tick started at 14.5 → burst");
            sim.Tick();                              // started at 15
            AssertPhase(b, 0.9f, 1.15f, "15 s → tired");
            for (int i = 0; i < 29; i++) sim.Tick(); // last started at 29.5
            AssertPhase(b, 0.9f, 1.15f, "29.5 s → tired");
            sim.Tick();                              // started at 30
            AssertPhase(b, 1f, 1f, "30 s → normal");
            Assert.AreEqual(100f, b.EffectiveMoveSpeed, 1e-4f);

            TacticSim(Units(b, e), Tactics(op: OpTactic.OpeningBurst), NoTactics, dt: dt, round: 2);
            AssertPhase(b, 1.2f, 0.8f, "next round starts at 0 again");
        }

        // ── §3.7 AllIn ───────────────────────────────────────────────────

        [Test]
        public void AllIn_PaysEveryRoundStart_FloorOne_SkipsDead_NoEvents()
        {
            HeroCombatant a = Unit("a", 0, 0f, maxHp: 1000f, range: 0f);
            HeroCombatant low = Unit("low", 0, 0f, 100f, maxHp: 1000f, currentHp: 50f, range: 0f);
            HeroCombatant dead = Unit("dead", 0, 0f, 200f, maxHp: 1000f, currentHp: 0f);
            HeroCombatant e = Unit("e", 1, 1000f, maxHp: 1000f, range: 0f);
            var rec = new SkillRecorder();

            TacticSim(Units(a, low, dead, e), Tactics(op: OpTactic.AllIn), NoTactics, rec);
            Assert.AreEqual(900f, a.CurrentHp, 1e-3f);
            Assert.AreEqual(1f, low.CurrentHp, "never below 1 — the payment can't kill");
            Assert.AreEqual(0f, dead.CurrentHp, "dead heroes don't pay (and don't revive)");
            Assert.AreEqual(1000f, e.CurrentHp, "the other team doesn't pay");
            Assert.AreEqual(0, rec.DamageTaken.Count, "not damage: no event");
            Assert.IsNull(a.LastAttackedBy, "no reaction record");
            Assert.AreEqual(0f, a.HitStunRemaining, "no stun");

            TacticSim(Units(a, low, dead, e), Tactics(op: OpTactic.AllIn), NoTactics, rec, round: 2);
            Assert.AreEqual(800f, a.CurrentHp, 1e-3f, "every round, round 1 included");
        }

        // ── §4 the three damage sites ────────────────────────────────────

        private static SkillRecorder DamageRun(TeamTactics team0, SkillDef skill, bool dot, int ticks)
        {
            HeroCombatant a = Unit("a", 0, 0f, cooldown: 1000f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            if (skill != null) Equip(a, skill);
            var rec = new SkillRecorder();
            CombatSimulation sim = TacticSim(Units(a, t), team0, NoTactics, rec);
            if (dot) t.ApplyDot(6, 30f, 1000, 15, a); // after the ctor (round start clears statuses)
            Run(sim, rec, ticks);
            return rec;
        }

        [Test]
        public void DamageMul_AllThreeSites_FinalValueObserved_NoExtraRng()
        {
            TeamTactics allIn = Tactics(op: OpTactic.AllIn);

            // 1) Basic attack (ApplyHit): the same roll × 1.15; observers and the HP loss see the final value.
            SkillRecorder plain = DamageRun(NoTactics, null, false, 1);
            SkillRecorder boosted = DamageRun(allIn, null, false, 1);
            Assert.AreEqual(1, plain.Resolved.Count);
            Assert.AreEqual(1, boosted.Resolved.Count);
            Assert.AreEqual(plain.Resolved[0].result.Damage * 1.15f, boosted.Resolved[0].result.Damage, 1e-3f);
            // hpLost = before − after on a large HP float → rounding at the HP's ULP, not the damage's.
            Assert.AreEqual(boosted.Resolved[0].result.Damage, boosted.DamageTaken[0].hpLost, 1e-2f);

            // 2) Skill Damage part (OnSkillHit sees the final value).
            plain = DamageRun(NoTactics, DamageSkill(), false, 1);
            boosted = DamageRun(allIn, DamageSkill(), false, 1);
            Assert.AreEqual(1, plain.Hits.Count);
            Assert.AreEqual(1, boosted.Hits.Count);
            Assert.AreEqual(plain.Hits[0].result.Damage * 1.15f, boosted.Hits[0].result.Damage, 1e-3f);
            Assert.AreEqual(boosted.Hits[0].result.Damage, boosted.DamageTaken[0].hpLost, 1e-2f);

            // 3) DoT hit (no roll): 30 → 34.5, OnDotTick sees the final value.
            plain = DamageRun(NoTactics, null, true, 20);
            boosted = DamageRun(allIn, null, true, 20);
            Assert.Greater(plain.Dots.Count, 0);
            Assert.AreEqual(30f, plain.Dots[0].damage, 1e-4f);
            Assert.AreEqual(30f * 1.15f, boosted.Dots[0].damage, 1e-4f);
        }

        [Test]
        public void FocusFire_SkillBoosted_DoTNot_LeadersOwnHitNot()
        {
            SkillRecorder Play(TeamTactics team0, out HeroCombatant leader, out HeroCombatant a)
            {
                leader = Unit("L", 0, 0f, cooldown: 1000f);    // "L" < "a" → acts first, targets t
                a = Unit("a", 0, 0f, 50f, cooldown: 1000f);
                HeroCombatant t = Unit("t", 1, 300f, range: 0f);
                Equip(a, DamageSkill());
                var rec = new SkillRecorder();
                CombatSimulation sim = TacticSim(Units(leader, a, t), team0, NoTactics, rec);
                t.ApplyDot(6, 30f, 1000, 15, a);
                Run(sim, rec, 20);
                return rec;
            }

            SkillRecorder plain = Play(NoTactics, out _, out _);
            SkillRecorder ff = Play(Tactics(op: OpTactic.FocusFire, leader: "L"), out HeroCombatant leaderFf, out _);

            Assert.AreEqual(plain.Hits[0].result.Damage * 1.1f, ff.Hits[0].result.Damage, 1e-3f, "a's skill on the leader's target");
            Assert.AreEqual(plain.Resolved[0].result.Damage, ff.Resolved[0].result.Damage, "the leader's own basic attack");
            Assert.AreSame(leaderFf, ff.Resolved[0].attacker);
            Assert.AreEqual(30f, ff.Dots[0].damage, 1e-4f, "no FocusFire bonus on DoT");
        }

        [Test]
        public void FocusFire_ProjectileJudgedOnArrival()
        {
            float ArcherHit(TeamTactics team0, bool switchMidFlight)
            {
                HeroCombatant leader = Unit("L", 0, 0f, cooldown: 1000f, range: 0f); // never attacks, never moves
                HeroCombatant archer = Unit("A", 0, 0f, cooldown: 1000f, projectileSpeed: 300f);
                HeroCombatant e1 = Unit("E1", 1, 300f, range: 0f);
                HeroCombatant e2 = Unit("E2", 1, 600f, range: 0f);
                var rec = new SkillRecorder();
                CombatSimulation sim = TacticSim(Units(leader, archer, e1, e2), team0, NoTactics, rec);
                leader.CurrentTarget = e1; // role-less: no behavior candidate → the committed target is kept

                Step(sim, rec); // the archer launches at its nearest enemy E1 (30-tick flight)
                Assert.AreEqual(1, sim.InFlightCount);
                if (switchMidFlight) leader.CurrentTarget = e2;
                for (int i = 0; i < 100 && sim.InFlightCount > 0; i++) Step(sim, rec);

                foreach (var r in rec.Resolved)
                {
                    if (ReferenceEquals(r.attacker, archer)) return r.result.Damage;
                }
                Assert.Fail("the archer's arrow never resolved");
                return 0f;
            }

            TeamTactics ff = Tactics(op: OpTactic.FocusFire, leader: "L");
            float plain = ArcherHit(NoTactics, false);
            Assert.AreEqual(plain * 1.1f, ArcherHit(ff, false), 1e-3f, "still the leader's target at arrival");
            Assert.AreEqual(plain, ArcherHit(ff, true), 1e-4f, "the leader switched mid-flight → no bonus");
        }

        // ── §5 Preserve ──────────────────────────────────────────────────

        [Test]
        public void Preserve_StartsAtForty_SkipsActions_ReturnsAfterSixSeconds_OncePerRound()
        {
            HeroCombatant p = Unit("p", 0, 0f, maxHp: 1000f, currentHp: 400f, moveSpeed: 100f, cooldown: 1f, range: 5000f);
            HeroCombatant q = Unit("q", 0, -50f, maxHp: 1000f, range: 0f);
            HeroCombatant e = Unit("e", 1, 500f, attack: 1f, cooldown: 1f, range: 5000f);
            Equip(p, DamageSkill());
            var rec = new SkillRecorder();
            CombatSimulation sim = TacticSim(Units(p, q, e), Preserve, NoTactics, rec);

            Step(sim, rec); // p acts first (fastest): HP 400 ≤ 40 % → retreat
            Assert.IsTrue(p.RetreatUsed);
            Assert.Greater(p.RetreatRemaining, 0f);
            Assert.IsFalse(p.IsTargetable);
            Assert.Less(p.Position.X, 0f, "moves straight away from the nearest enemy");
            Assert.AreSame(q, e.CurrentTarget, "the enemy picked the other hero");

            int retreatTurns = 1;
            while (p.RetreatRemaining > 0f && retreatTurns < 400)
            {
                Assert.IsFalse(p.RetreatReturned, "no return cost while still retreating");
                Step(sim, rec);
                retreatTurns++;
            }
            Assert.That(retreatTurns, Is.InRange(180, 181), "6 s at 30 Hz");
            Assert.AreEqual(0, CountStartedBy(rec, p), "no basic attack while retreating");
            Assert.AreEqual(0, CountCastsBy(rec, p), "no skill while retreating");
            Assert.IsTrue(p.IsTargetable);
            Assert.IsTrue(p.RetreatReturned, "targetable and the return cost start at the same moment (§5.1)");

            for (int i = 0; i < 30; i++) Step(sim, rec);
            Assert.Greater(CountCastsBy(rec, p) + CountStartedBy(rec, p), 0, "acts normally after returning");
            Assert.LessOrEqual(p.CurrentHp, 400f);
            Assert.AreEqual(0f, p.RetreatRemaining, "still ≤ 40 % but the round's one retreat is spent");
        }

        [Test]
        public void Preserve_AboveForty_DoesNotStart_OtherTacticsNever()
        {
            HeroCombatant p = Unit("p", 0, 0f, maxHp: 1000f, currentHp: 410f, moveSpeed: 100f, range: 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            CombatSimulation sim = TacticSim(Units(p, e), Preserve, NoTactics);
            sim.Tick();
            Assert.IsFalse(p.RetreatUsed, "41 % → no retreat");

            p.CurrentHp = 100f;
            CombatSimulation other = TacticSim(Units(p, e), Tactics(op: OpTactic.AllIn), NoTactics, round: 2);
            other.Tick();
            Assert.IsFalse(p.RetreatUsed, "only a Preserve team retreats");
        }

        [Test]
        public void Preserve_AllyHealReachesRetreater_NoEarlyReturn()
        {
            HeroCombatant p = Unit("p", 0, 0f, maxHp: 1000f, currentHp: 400f, moveSpeed: 100f, range: 0f);
            HeroCombatant h = Unit("h", 0, -100f, maxHp: 1000f, attack: 100f, range: 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            Equip(h, Skill(3, Fxs(Fx(SkillEffectType.Heal, power: 3.5f)), side: SkillTargetSide.Ally, range: 2000f,
                rule: SkillAutoRule.AllyHpBelow, autoParam: 70f));
            var rec = new SkillRecorder();
            CombatSimulation sim = TacticSim(Units(p, h, e), Preserve, NoTactics, rec);

            Step(sim, rec); // p retreats first, then the healer picks the retreating ally (ally-side pick unchanged)
            Assert.Greater(p.RetreatRemaining, 0f);
            Assert.AreEqual(1, rec.Heals.Count);
            Assert.AreSame(p, rec.Heals[0].target);
            Assert.AreEqual(750f, p.CurrentHp, 1e-3f);

            Step(sim, rec); // 75 % — the healed early return was removed (2026-11-17): the full 6 s still run
            Assert.Greater(p.RetreatRemaining, 0f);
            Assert.IsFalse(p.IsTargetable);
            Assert.IsFalse(p.RetreatReturned);
        }

        [Test]
        public void Preserve_CountdownLandingExactlyOnZero_StillReturnsWithCost()
        {
            // dt 0.5 → 6 s counts down in exact binary steps and lands on 0.0 (review M1, 2026-11-17): the return
            // boundary must match IsTargetable (<= 0), or the hero becomes targetable without the return cost.
            HeroCombatant p = Unit("p", 0, 0f, maxHp: 1000f, currentHp: 400f, moveSpeed: 100f, range: 0f);
            HeroCombatant q = Unit("q", 0, -50f, maxHp: 1000f, range: 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            CombatSimulation sim = TacticSim(Units(p, q, e), Preserve, NoTactics, dt: 0.5f);

            sim.Tick();
            Assert.Greater(p.RetreatRemaining, 0f);
            for (int i = 0; i < 30 && p.RetreatRemaining > 0f; i++)
            {
                Assert.IsFalse(p.RetreatReturned);
                sim.Tick();
            }
            Assert.AreEqual(0f, p.RetreatRemaining);
            Assert.IsTrue(p.IsTargetable);
            Assert.IsTrue(p.RetreatReturned, "landing on exactly 0 is a return");
        }

        [Test]
        public void Preserve_ReturnedHero_TakesTenPercentMore_DiedWhileRetreating_NoCost()
        {
            float EnemyHitOn(bool returned)
            {
                HeroCombatant p = Unit("p", 0, 0f, maxHp: 1000f, range: 0f);
                HeroCombatant e = Unit("e", 1, 100f, attack: 50f, cooldown: 1000f);
                var rec = new SkillRecorder();
                CombatSimulation sim = TacticSim(Units(p, e), Preserve, NoTactics, rec);
                p.RetreatReturned = returned; // after the ctor (it resets round state) — as RetreatTurn leaves it on return
                Run(sim, rec, 5);
                Assert.IsNotEmpty(rec.Resolved);
                return rec.Resolved[0].result.Damage;
            }

            Assert.AreEqual(EnemyHitOn(false) * 1.1f, EnemyHitOn(true), 1e-3f);

            // Dies during the retreat → never returns → no flag (the corpse carries no cost or icon).
            HeroCombatant d = Unit("d", 0, 0f, maxHp: 1000f, currentHp: 400f, moveSpeed: 100f, range: 0f);
            HeroCombatant q = Unit("q", 0, -50f, maxHp: 1000f, range: 0f);
            HeroCombatant x = Unit("x", 1, 500f, range: 0f);
            CombatSimulation sim2 = TacticSim(Units(d, q, x), Preserve, NoTactics);
            sim2.Tick();
            Assert.Greater(d.RetreatRemaining, 0f);
            d.CurrentHp = 0f;
            for (int i = 0; i < 200; i++) sim2.Tick();
            Assert.IsFalse(d.RetreatReturned);
        }

        [Test]
        public void Preserve_RetreaterExcludedFromEveryEnemyPick()
        {
            HeroCombatant p = Unit("p", 0, 100f, maxHp: 1000f, currentHp: 250f); // nearest, lowest HP, < 30 %
            HeroCombatant q = Unit("q", 0, -300f, maxHp: 1000f);
            HeroCombatant e = Unit("e", 1, 400f, range: 5000f);
            HeroCombatant f = Unit("f", 1, 450f, range: 0f); // e's ally (reaction sources)
            p.ClassId = "Healer";
            CombatSimulation sim = TacticSim(Units(p, q, e, f), Preserve, NoTactics);
            p.RetreatRemaining = 3f; // retreating (as if started on its turn)
            p.RetreatUsed = true;

            Assert.AreSame(q, sim.NearestEnemy(e));
            Assert.AreSame(q, sim.SelectEnemy(e, TargetSelector.LowestHP));
            Assert.AreSame(q, sim.SelectEnemy(e, TargetSelector.HighestHP));

            e.Role = RoleOf(PositionBehavior.None, TargetPriority.HighestThreat, ReactionPattern.Opportunist);
            Assert.AreSame(q, HeroRoleEvaluator.GetDefaultTarget(e, sim), "HighestThreat skips the retreating Healer");
            Assert.IsNull(HeroRoleEvaluator.GetReactionTarget(e, sim), "Opportunist: the only < 30 % enemy is retreating");

            f.LastAttackedBy = p;
            f.AttackedRecency = 5f;
            e.Role = RoleOf(PositionBehavior.None, TargetPriority.Nearest, ReactionPattern.Protector);
            Assert.IsNull(HeroRoleEvaluator.GetReactionTarget(e, sim), "Protector: the retreating attacker is skipped");

            f.CurrentTarget = p;
            e.Role = RoleOf(PositionBehavior.None, TargetPriority.Nearest, ReactionPattern.Assistant);
            Assert.IsNull(HeroRoleEvaluator.GetReactionTarget(e, sim), "Assistant: the ally's retreating target is skipped");

            f.CurrentHp = 0f;
            f.LastKilledBy = p;
            f.KilledRecency = 5f;
            e.Role = RoleOf(PositionBehavior.None, TargetPriority.Nearest, ReactionPattern.Avenger);
            Assert.IsNull(HeroRoleEvaluator.GetReactionTarget(e, sim), "Avenger: the retreating killer is skipped");
            Assert.IsNull(e.ReactionLockedTarget, "nothing locked");

            SkillDef sk = DamageSkill();
            e.CurrentTarget = p;
            Assert.IsNull(SkillTargeting.AutoTarget(e, sk, sim), "TargetInRange on a retreating committed target");
            Assert.IsNull(SkillTargeting.ResolveSelector(e, sk, TargetSelector.Default, sim));
            Assert.AreSame(q, SkillTargeting.ResolveSelector(e, sk, TargetSelector.Nearest, sim));
            Assert.AreSame(q, SkillTargeting.ResolveSelector(e, sk, TargetSelector.LowestHP, sim));

            // Tick decide/engaged: the retreating committed target is dropped for a targetable one.
            sim.Tick();
            Assert.AreSame(q, e.CurrentTarget);
        }

        [Test]
        public void Preserve_ReactionLock_SkippedNotReleased_ValidAfterReturn()
        {
            HeroCombatant p = Unit("p", 0, 100f, maxHp: 1000f);
            HeroCombatant q = Unit("q", 0, -300f);
            HeroCombatant e = Unit("e", 1, 400f,
                role: RoleOf(PositionBehavior.None, TargetPriority.Nearest, ReactionPattern.Protector));
            CombatSimulation sim = TacticSim(Units(p, q, e), Preserve, NoTactics);
            e.ReactionLockedTarget = p; // after the ctor (round start clears it)

            p.RetreatRemaining = 2f;
            Assert.IsNull(HeroRoleEvaluator.GetReactionTarget(e, sim), "skipped while retreating");
            Assert.AreSame(p, e.ReactionLockedTarget, "the lock is kept");

            p.RetreatRemaining = 0f;
            Assert.AreSame(p, HeroRoleEvaluator.GetReactionTarget(e, sim), "valid again after the return");
        }

        [Test]
        public void Preserve_TauntPausedWhileTaunterRetreats()
        {
            HeroCombatant p = Unit("p", 0, 100f);
            HeroCombatant e = Unit("e", 1, 400f);
            TacticSim(Units(p, e), Preserve, NoTactics);
            e.ApplyTaunt(p, 100);
            Assert.IsTrue(e.IsTaunted);

            p.RetreatRemaining = 2f;
            Assert.IsFalse(e.IsTaunted, "taunt effect paused");
            Assert.AreSame(p, e.TauntedBy, "not cleared");

            p.RetreatRemaining = 0f;
            Assert.IsTrue(e.IsTaunted);
        }

        [Test]
        public void Preserve_InFlightProjectileStillHits()
        {
            HeroCombatant p = Unit("p", 0, 0f, maxHp: 1000f, currentHp: 410f, moveSpeed: 10f, range: 0f);
            HeroCombatant q = Unit("q", 0, -1000f, maxHp: 1000f, range: 0f);
            HeroCombatant e = Unit("e", 1, 600f, attack: 10f, moveSpeed: 50f, cooldown: 1000f, projectileSpeed: 300f,
                range: 5000f);
            var rec = new SkillRecorder();
            CombatSimulation sim = TacticSim(Units(p, q, e), Preserve, NoTactics, rec);

            Step(sim, rec); // e (fastest) shoots its nearest enemy p; p at 41 % keeps fighting
            Assert.AreEqual(1, sim.InFlightCount);
            Assert.AreSame(p, rec.Started[0].target);

            p.CurrentHp = 400f; // down to 40 % (as if hit by someone else)
            Step(sim, rec);
            Assert.Greater(p.RetreatRemaining, 0f);

            for (int i = 0; i < 100 && sim.InFlightCount > 0; i++) Step(sim, rec);
            Assert.AreEqual(1, rec.Resolved.Count);
            Assert.AreSame(p, rec.Resolved[0].target);
            Assert.Less(p.CurrentHp, 400f, "the arrow fixed at launch hits the retreating hero");
            Assert.Greater(p.RetreatRemaining, 0f);
        }

        [Test]
        public void Preserve_AreaDamageStillHits()
        {
            HeroCombatant p = Unit("p", 0, 0f, maxHp: 1000f, currentHp: 400f, moveSpeed: 100f, range: 0f);
            HeroCombatant q = Unit("q", 0, -50f, maxHp: 1000f, range: 0f);
            HeroCombatant e = Unit("e", 1, 600f, range: 5000f);
            Equip(e, DamageSkill(radius: 500f));
            var rec = new SkillRecorder();
            CombatSimulation sim = TacticSim(Units(p, q, e), Preserve, NoTactics, rec);

            Step(sim, rec); // p retreats first; e then casts on q (p can't be the primary) — p is inside the radius
            Assert.Greater(p.RetreatRemaining, 0f);
            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreSame(q, rec.Casts[0].primary);
            bool hitP = false;
            foreach (var h in rec.Hits) if (ReferenceEquals(h.target, p)) hitP = true;
            Assert.IsTrue(hitP, "area damage hits the retreating hero");
        }

        [Test]
        public void Preserve_HitStunnedRetreaterDoesNotMove_RoundResetClearsState()
        {
            HeroCombatant p = Unit("p", 0, 0f, maxHp: 1000f, currentHp: 400f, moveSpeed: 100f, range: 0f);
            HeroCombatant q = Unit("q", 0, -1000f, maxHp: 1000f, range: 0f); // keeps the retreat cap (K = 1) open
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            CombatSimulation sim = TacticSim(Units(p, q, e), Preserve, NoTactics);
            sim.Tick();
            Assert.Greater(p.RetreatRemaining, 0f);

            SimVec2 before = p.Position;
            p.HitStunRemaining = 0.5f;
            sim.Tick();
            Assert.AreEqual(before.X, p.Position.X, "hit stun blocks the retreat move (baseline rule)");
            Assert.AreEqual(before.Y, p.Position.Y);

            before = p.Position;
            p.HitStunRemaining = 0f;
            p.MoveLockRemaining = 0.5f;
            sim.Tick();
            Assert.AreEqual(before.X, p.Position.X, "a leftover move lock blocks it too (same gate as step 6)");

            TacticSim(Units(p, q, e), Preserve, NoTactics, round: 2);
            Assert.AreEqual(0f, p.RetreatRemaining);
            Assert.IsFalse(p.RetreatUsed, "a new round allows a new retreat");
            Assert.IsTrue(p.IsTargetable);
        }

        // ── §5.1 simultaneous-retreat cap ───────────────────────────────

        private static TeamTacticTuning CapK(int k) =>
            TeamTacticTuning.Resolve(new FakeGameData().SetConstant("Tactic_Preserve_MinEngaged", k));

        [Test]
        public void Preserve_CapK1_LastTargetableHeroCannotRetreat_KeepsChance_StartsWhenSlotFrees()
        {
            HeroCombatant a = Unit("a", 0, 0f, maxHp: 1000f, currentHp: 400f, moveSpeed: 120f, range: 0f);
            HeroCombatant b = Unit("b", 0, 0f, 100f, maxHp: 1000f, currentHp: 400f, moveSpeed: 110f, range: 0f);
            HeroCombatant e = Unit("e", 1, 2000f, range: 0f);
            CombatSimulation sim = TacticSim(Units(a, b, e), Preserve, NoTactics, tacticTuning: CapK(1));

            sim.Tick(); // a (faster) takes the only slot: 2 alive − K 1 = 1
            Assert.Greater(a.RetreatRemaining, 0f);
            Assert.AreEqual(0f, b.RetreatRemaining, "cap reached — b stays targetable");
            Assert.IsFalse(b.RetreatUsed, "blocked, not spent");
            Assert.IsTrue(b.IsTargetable);

            a.RetreatRemaining = 0f; // a returns
            sim.Tick();
            Assert.Greater(b.RetreatRemaining, 0f, "slot freed → b starts on its next turn");
            Assert.IsTrue(b.RetreatUsed);
            Assert.AreEqual(0f, a.RetreatRemaining, "a's one retreat is spent");
        }

        [Test]
        public void Preserve_CapK2_AtMostAliveMinusTwo_LoneSurvivorsNeverRetreat()
        {
            HeroCombatant a = Unit("a", 0, 0f, maxHp: 1000f, currentHp: 300f, moveSpeed: 130f, range: 0f);
            HeroCombatant b = Unit("b", 0, 0f, 100f, maxHp: 1000f, currentHp: 300f, moveSpeed: 120f, range: 0f);
            HeroCombatant c = Unit("c", 0, 0f, 200f, maxHp: 1000f, currentHp: 300f, moveSpeed: 110f, range: 0f);
            HeroCombatant e = Unit("e", 1, 2000f, range: 0f);
            CombatSimulation sim = TacticSim(Units(a, b, c, e), Preserve, NoTactics, tacticTuning: CapK(2));
            sim.Tick(); // 3 alive − K 2 = 1 slot
            Assert.Greater(a.RetreatRemaining, 0f);
            Assert.AreEqual(0f, b.RetreatRemaining);
            Assert.AreEqual(0f, c.RetreatRemaining);

            HeroCombatant x = Unit("x", 0, 0f, maxHp: 1000f, currentHp: 300f, moveSpeed: 130f, range: 0f);
            HeroCombatant y = Unit("y", 0, 0f, 100f, maxHp: 1000f, currentHp: 300f, moveSpeed: 120f, range: 0f);
            CombatSimulation sim2 = TacticSim(Units(x, y, e), Preserve, NoTactics, tacticTuning: CapK(2));
            sim2.Tick(); // 2 alive − K 2 = 0 slots
            Assert.AreEqual(0f, x.RetreatRemaining, "alive ≤ K → the team never retreats");
            Assert.AreEqual(0f, y.RetreatRemaining);
            Assert.IsFalse(x.RetreatUsed);
        }

        [Test]
        public void RetreatCapAllows_CountsOnlyLivingTeammates()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant b = Unit("b", 0, 0f, currentHp: 0f); // dead — not counted
            HeroCombatant c = Unit("c", 0, 0f);
            HeroCombatant e = Unit("e", 1, 0f); // other team — not counted
            var all = Units(a, b, c, e);
            Assert.IsTrue(TeamTacticRules.RetreatCapAllows(a, all, 1), "2 alive, 0 retreating → 1 slot");
            c.RetreatRemaining = 1f;
            Assert.IsFalse(TeamTacticRules.RetreatCapAllows(a, all, 1), "slot taken");
            Assert.IsTrue(TeamTacticRules.RetreatCapAllows(a, all, 0), "K 0 = no cap beyond the team itself");
        }

        // ── Determinism (§11.1) ──────────────────────────────────────────

        private static List<HeroCombatant> Mixed3v3()
        {
            SkillCatalog cat = ShippedCatalog();
            var units = new List<HeroCombatant>
            {
                Unit("A0", 0, -600f, -150f, maxHp: 900f, attack: 60f, defense: 10f, moveSpeed: 120f, range: 150f, cooldown: 1f,
                    evade: 5f, crit: 10f, role: RoleOf(PositionBehavior.Advance, TargetPriority.Nearest, ReactionPattern.Protector)),
                Unit("A1", 0, -800f, 0f, maxHp: 500f, attack: 50f, defense: 5f, moveSpeed: 90f, range: 700f, cooldown: 1.2f,
                    evade: 10f, crit: 15f, projectileSpeed: 900f,
                    role: RoleOf(PositionBehavior.Retreat, TargetPriority.LowestHP, ReactionPattern.Assistant)),
                Unit("A2", 0, -800f, 200f, maxHp: 450f, attack: 40f, defense: 5f, moveSpeed: 80f, range: 600f, cooldown: 1.5f,
                    projectileSpeed: 800f, role: RoleOf(PositionBehavior.Retreat, TargetPriority.HighestThreat, ReactionPattern.Independent)),
                Unit("B0", 1, 600f, 150f, maxHp: 950f, attack: 55f, defense: 12f, moveSpeed: 110f, range: 150f, cooldown: 1f,
                    evade: 5f, crit: 10f, role: RoleOf(PositionBehavior.HoldLine, TargetPriority.Nearest, ReactionPattern.Protector)),
                Unit("B1", 1, 800f, 0f, maxHp: 520f, attack: 48f, defense: 5f, moveSpeed: 95f, range: 650f, cooldown: 1.1f,
                    evade: 10f, crit: 15f, projectileSpeed: 900f,
                    role: RoleOf(PositionBehavior.Flank, TargetPriority.LowestHP, ReactionPattern.Opportunist)),
                Unit("B2", 1, 800f, -200f, maxHp: 430f, attack: 42f, defense: 5f, moveSpeed: 85f, range: 600f, cooldown: 1.4f,
                    projectileSpeed: 800f, role: RoleOf(PositionBehavior.Retreat, TargetPriority.HighestHP, ReactionPattern.Avenger)),
            };
            Equip(units[0], cat.Find(1), cat.Find(201));
            Equip(units[1], cat.Find(6));
            Equip(units[2], cat.Find(3));
            Equip(units[3], cat.Find(7));
            Equip(units[4], cat.Find(2));
            Equip(units[5], cat.Find(205));
            return units;
        }

        // 3 rounds with carry-over (HP / position / death), the game construction (shared hold 0.85).
        private static float[] PlayMatch(int seed, TeamTactics team0, TeamTactics team1, bool legacyCtor)
        {
            List<HeroCombatant> units = Mixed3v3();
            CombatTuning tuning = Tuning(initialRatio: 0.5f);
            for (int round = 1; round <= 3; round++)
            {
                CombatSimulation sim = legacyCtor
                    ? new CombatSimulation(units, CombatRng.ForRound(seed, round), Dt, 30f, null, 0.85f, 0.85f, tuning)
                    : new CombatSimulation(units, CombatRng.ForRound(seed, round), Dt, 30f, null, 0.85f, 0.85f, tuning,
                        team0, team1, TeamTacticTuning.Default);
                if (sim.RunToEnd().Reason == RoundEndReason.TeamWiped) break;
            }

            var snap = new float[units.Count * 3];
            for (int i = 0; i < units.Count; i++)
            {
                snap[i * 3] = units[i].CurrentHp;
                snap[i * 3 + 1] = units[i].Position.X;
                snap[i * 3 + 2] = units[i].Position.Y;
            }
            return snap;
        }

        private static readonly TeamTactics[][] TacticPairs =
        {
            new[] { new TeamTactics(MoveTactic.Phalanx, OpTactic.FocusFire, "A0"), new TeamTactics(MoveTactic.Skirmish, OpTactic.Preserve, "B0") },
            new[] { new TeamTactics(MoveTactic.ForcedMarch, OpTactic.OpeningBurst, "A0"), new TeamTactics(MoveTactic.Phalanx, OpTactic.LastStand, "B0") },
            new[] { new TeamTactics(MoveTactic.Skirmish, OpTactic.AllIn, "A0"), new TeamTactics(MoveTactic.ForcedMarch, OpTactic.FocusFire, "B0") },
        };

        [TestCase(1, 0)]
        [TestCase(77, 1)]
        [TestCase(20261113, 2)]
        public void SameSeed_SameTactics_SameMatch(int seed, int pair)
        {
            float[] a = PlayMatch(seed, TacticPairs[pair][0], TacticPairs[pair][1], legacyCtor: false);
            float[] b = PlayMatch(seed, TacticPairs[pair][0], TacticPairs[pair][1], legacyCtor: false);
            CollectionAssert.AreEqual(a, b);
        }

        [TestCase(1)]
        [TestCase(77)]
        [TestCase(20261113)]
        public void NoneTactics_BitIdenticalToLegacyCtor(int seed)
        {
            float[] legacy = PlayMatch(seed, NoTactics, NoTactics, legacyCtor: true);
            float[] none = PlayMatch(seed, NoTactics, NoTactics, legacyCtor: false);
            Assert.AreEqual(legacy.Length, none.Length);
            for (int i = 0; i < legacy.Length; i++) Assert.AreEqual(legacy[i], none[i], 0f, $"value {i}"); // exact
        }

        [Test]
        public void Tactics_ActuallyChangeTheMatch()
        {
            float[] none = PlayMatch(77, NoTactics, NoTactics, legacyCtor: false);
            float[] allIn = PlayMatch(77, new TeamTactics(MoveTactic.Phalanx, OpTactic.AllIn, "A0"), NoTactics, legacyCtor: false);
            bool differs = false;
            for (int i = 0; i < none.Length; i++) differs |= none[i] != allIn[i];
            Assert.IsTrue(differs);
        }
    }
}
