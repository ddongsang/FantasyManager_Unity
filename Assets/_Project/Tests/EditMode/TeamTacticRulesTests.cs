using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// team-tactics spec §11.1 TeamTacticRulesTests — the pure rules: the §4 damage table term by term (given terms
    /// add, taken terms multiply — 2026-11-25 ADR "피해 공식"; DoT without the FocusFire bonus, Phalanx n = 0/1/2/3, LastStand cap, dead / self leader, the leader's target
    /// read at the moment of the call = projectile arrival), plus the §3 round-start helpers.
    /// </summary>
    public class TeamTacticRulesTests
    {
        private static readonly TeamTacticTuning T = TeamTacticTuning.Default;
        private const float Eps = 1e-5f;

        private static TacticSide Side(MoveTactic move = MoveTactic.None, OpTactic op = OpTactic.None,
            HeroCombatant leader = null) => new TacticSide(move, op, leader);

        private static float Mul(HeroCombatant attacker, HeroCombatant target, TacticDamageKind kind,
            TacticSide atk, TacticSide tgt, List<HeroCombatant> all) =>
            TeamTacticRules.DamageMul(attacker, target, kind, in atk, in tgt, all, in T);

        private static readonly TacticDamageKind[] AllKinds =
            { TacticDamageKind.BasicAttack, TacticDamageKind.Skill, TacticDamageKind.DoT };

        // ── §4 table ─────────────────────────────────────────────────────

        [Test]
        public void NoTactics_ExactlyOne()
        {
            HeroCombatant a = Unit("a", 0, 0f), t = Unit("t", 1, 100f);
            var all = new List<HeroCombatant> { a, t };
            foreach (TacticDamageKind k in AllKinds)
            {
                Assert.AreEqual(1f, Mul(a, t, k, Side(), Side(), all));
                Assert.AreEqual(1f, Mul(a, t, k, Side(MoveTactic.ForcedMarch, OpTactic.OpeningBurst),
                    Side(MoveTactic.Skirmish, OpTactic.Preserve), all), "non-damage tactics add nothing");
            }
            Assert.IsFalse(Side(MoveTactic.Skirmish, OpTactic.OpeningBurst).AffectsDamage);
            Assert.IsTrue(Side(MoveTactic.Skirmish, OpTactic.Preserve).AffectsDamage, "Preserve return cost (2026-11-17)");
            Assert.IsFalse(Side(MoveTactic.ForcedMarch, OpTactic.FocusFire).AffectsDamage, "FocusFire without a leader");
        }

        /// <summary>
        /// Guard (2026-11-17): AffectsDamage is the sim's gate for calling DamageMul at all. Every tactic that can add a
        /// term must be in it — the Preserve return cost was once added to DamageMul but not to the gate, so it silently
        /// did nothing unless the other side also had a damage tactic. Every move × op, as attacker AND as target side,
        /// in a state where every conditional term is live (fallen ally, leader on the target, target isolated,
        /// target returned from a retreat): DamageMul ≠ 1 ⇒ that side's AffectsDamage.
        /// </summary>
        [Test]
        public void EveryDamageTerm_IsCoveredByAffectsDamage()
        {
            HeroCombatant a = Unit("a", 0, 0f), leader = Unit("L", 0, -10f), t = Unit("t", 1, 100f);
            leader.CurrentTarget = t;
            t.RetreatReturned = true;
            var all = new List<HeroCombatant>
            {
                a, leader, t, Unit("dead0", 0, -500f, currentHp: 0f), Unit("dead1", 1, 900f, currentHp: 0f),
            };

            foreach (MoveTactic move in System.Enum.GetValues(typeof(MoveTactic)))
            {
                foreach (OpTactic op in System.Enum.GetValues(typeof(OpTactic)))
                {
                    TacticSide asAttacker = Side(move, op, leader); // FocusFire: a hits the leader's target
                    TacticSide asTarget = Side(move, op, t);        // FocusFire: t IS that side's leader
                    foreach (TacticDamageKind k in AllKinds)
                    {
                        if (Mul(a, t, k, asAttacker, Side(), all) != 1f)
                            Assert.IsTrue(asAttacker.AffectsDamage, $"{move}/{op} gives a {k} term but AffectsDamage is false");
                        if (Mul(a, t, k, Side(), asTarget, all) != 1f)
                            Assert.IsTrue(asTarget.AffectsDamage, $"{move}/{op} adds a taken {k} term but AffectsDamage is false");
                    }
                }
            }
        }

        [Test]
        public void AllIn_Given_AllKinds()
        {
            HeroCombatant a = Unit("a", 0, 0f), t = Unit("t", 1, 100f);
            var all = new List<HeroCombatant> { a, t };
            foreach (TacticDamageKind k in AllKinds)
            {
                Assert.AreEqual(1.15f, Mul(a, t, k, Side(op: OpTactic.AllIn), Side(), all), Eps, k.ToString());
                Assert.AreEqual(1f, Mul(a, t, k, Side(), Side(op: OpTactic.AllIn), all), "AllIn on the TARGET side gives nothing");
            }
        }

        [Test]
        public void LastStand_GivenPerDeath_CappedAtFour_TakenAlways()
        {
            HeroCombatant a = Unit("a", 0, 0f), t = Unit("t", 1, 100f);
            var all = new List<HeroCombatant> { a, t };
            Assert.AreEqual(1f, Mul(a, t, TacticDamageKind.BasicAttack, Side(op: OpTactic.LastStand), Side(), all),
                "no fallen ally → no bonus");

            for (int i = 0; i < 6; i++) all.Add(Unit("d" + i, 0, -500f, currentHp: 0f)); // 6 fallen allies of a
            all.Add(Unit("enemyDead", 1, 500f, currentHp: 0f));                         // the other team's dead don't count
            Assert.AreEqual(6, TeamTacticRules.CountDead(all, 0));

            foreach (TacticDamageKind k in AllKinds)
            {
                Assert.AreEqual(1f + 0.07f * 4, Mul(a, t, k, Side(op: OpTactic.LastStand), Side(), all), Eps, "cap 4: " + k);
            }

            all.RemoveRange(2, 4); // 2 fallen left (+ the enemy one)
            Assert.AreEqual(1.14f, Mul(a, t, TacticDamageKind.Skill, Side(op: OpTactic.LastStand), Side(), all), Eps);

            foreach (TacticDamageKind k in AllKinds)
            {
                Assert.AreEqual(1.08f, Mul(a, t, k, Side(), Side(op: OpTactic.LastStand), all), Eps, "taken +8%: " + k);
            }
        }

        [Test]
        public void FocusFire_Given_OnlyNonLeaderOnLeadersTarget_NotDoT()
        {
            HeroCombatant leader = Unit("L", 0, 0f), a = Unit("a", 0, 0f);
            HeroCombatant t1 = Unit("t1", 1, 100f), t2 = Unit("t2", 1, 200f);
            var all = new List<HeroCombatant> { leader, a, t1, t2 };
            leader.CurrentTarget = t1;
            TacticSide ff = Side(op: OpTactic.FocusFire, leader: leader);

            Assert.AreEqual(1.1f, Mul(a, t1, TacticDamageKind.BasicAttack, ff, Side(), all), Eps);
            Assert.AreEqual(1.1f, Mul(a, t1, TacticDamageKind.Skill, ff, Side(), all), Eps);
            Assert.AreEqual(1f, Mul(a, t1, TacticDamageKind.DoT, ff, Side(), all), "no FocusFire bonus on DoT");
            Assert.AreEqual(1f, Mul(a, t2, TacticDamageKind.BasicAttack, ff, Side(), all), "not the leader's target");
            Assert.AreEqual(1f, Mul(leader, t1, TacticDamageKind.BasicAttack, ff, Side(), all), "the leader's own hit");

            leader.CurrentHp = 0f; // leader fell → effect over
            Assert.AreEqual(1f, Mul(a, t1, TacticDamageKind.BasicAttack, ff, Side(), all));
            Assert.AreEqual(1f, Mul(a, t1, TacticDamageKind.BasicAttack, Side(op: OpTactic.FocusFire), Side(), all),
                "no resolved leader (dead at round start) → no effect");
        }

        [Test]
        public void FocusFire_JudgedByTheLeadersTargetAtTheMoment_ProjectileArrival()
        {
            HeroCombatant leader = Unit("L", 0, 0f), archer = Unit("a", 0, 0f, projectileSpeed: 500f);
            HeroCombatant t1 = Unit("t1", 1, 100f), t2 = Unit("t2", 1, 200f);
            var all = new List<HeroCombatant> { leader, archer, t1, t2 };
            TacticSide ff = Side(op: OpTactic.FocusFire, leader: leader);

            leader.CurrentTarget = t1; // at launch the arrow's target t1 is the leader's
            leader.CurrentTarget = t2; // ...but the leader switched before the arrival
            Assert.AreEqual(1f, Mul(archer, t1, TacticDamageKind.BasicAttack, ff, Side(), all));
            Assert.IsFalse(TeamTacticRules.IsFocusFireHit(archer, t1, leader));

            leader.CurrentTarget = t1; // switched back before the arrival → bonus
            Assert.IsTrue(TeamTacticRules.IsFocusFireHit(archer, t1, leader));
            Assert.AreEqual(1.1f, Mul(archer, t1, TacticDamageKind.BasicAttack, ff, Side(), all), Eps);
        }

        [Test]
        public void FocusFire_Taken_OnlyTheLeader_AllKinds()
        {
            HeroCombatant attacker = Unit("x", 1, 100f);
            HeroCombatant leader = Unit("L", 0, 0f), other = Unit("o", 0, 1000f);
            var all = new List<HeroCombatant> { attacker, leader, other };
            TacticSide ff = Side(op: OpTactic.FocusFire, leader: leader);

            foreach (TacticDamageKind k in AllKinds)
            {
                Assert.AreEqual(1.2f, Mul(attacker, leader, k, Side(), ff, all), Eps, "leader takes +20%: " + k);
                Assert.AreEqual(1f, Mul(attacker, other, k, Side(), ff, all), "other heroes take nothing extra");
            }
            Assert.AreEqual(1f, Mul(attacker, leader, TacticDamageKind.BasicAttack, Side(), Side(op: OpTactic.FocusFire), all),
                "no resolved leader → no cost");
        }

        [Test]
        public void Phalanx_ByAlliesInRadius_0_1_2_3()
        {
            HeroCombatant attacker = Unit("x", 1, 2000f);
            HeroCombatant target = Unit("t", 0, 0f);
            var all = new List<HeroCombatant> { attacker, target };
            TacticSide ph = Side(move: MoveTactic.Phalanx);

            all.Add(Unit("far", 0, 301f)); // just outside
            all.Add(Unit("dead", 0, 10f, currentHp: 0f));
            Assert.AreEqual(1.07f, Mul(attacker, target, TacticDamageKind.BasicAttack, Side(), ph, all), Eps, "alone +7%");

            HeroCombatant edge = Unit("edge", 0, 300f); // boundary inclusive
            all.Add(edge);
            Assert.AreEqual(1, TeamTacticRules.CountAlliesInRadius(target, all, 300f));
            Assert.AreEqual(0.98f, Mul(attacker, target, TacticDamageKind.Skill, Side(), ph, all), Eps, "1 ally −2%");

            HeroCombatant retreating = Unit("r", 0, 0f, 150f);
            retreating.RetreatRemaining = 3f; // retreating allies still count (§3.3)
            all.Add(retreating);
            Assert.AreEqual(0.92f, Mul(attacker, target, TacticDamageKind.DoT, Side(), ph, all), Eps, "2 allies −8%");

            all.Add(Unit("n3", 0, -100f));
            Assert.AreEqual(0.92f, Mul(attacker, target, TacticDamageKind.BasicAttack, Side(), ph, all), Eps, "3 allies −8%");

            Assert.AreEqual(1f, Mul(target, attacker, TacticDamageKind.BasicAttack, ph, Side(), all),
                "Phalanx is a TAKEN term only");
        }

        // §4 (2026-11-25): max(0, 1 + Σ given) × Π max(0, 1 + taken_i) — expected values computed from the formula.
        [Test]
        public void GivenTermsAdd_TakenTermsMultiply()
        {
            HeroCombatant leader = Unit("L", 0, 0f), a = Unit("a", 0, 0f);
            HeroCombatant target = Unit("t", 1, 100f); // alone → Phalanx +7%
            leader.CurrentTarget = target;
            var all = new List<HeroCombatant> { leader, a, target, Unit("deadAlly", 0, -500f, currentHp: 0f) };

            // AllIn +0.15 given; target side LastStand +0.08 then Phalanx isolated +0.07 — each its own factor.
            float expected = (1f + 0.15f) * (1f + 0.08f) * (1f + 0.07f); // 1.3289…, not the additive 1.30
            Assert.AreEqual(expected, Mul(a, target, TacticDamageKind.BasicAttack, Side(op: OpTactic.AllIn),
                Side(MoveTactic.Phalanx, OpTactic.LastStand), all), Eps);

            // FocusFire +0.1 given with the target as the (other side's) FocusFire leader +0.2 taken.
            TacticSide targetFf = Side(op: OpTactic.FocusFire, leader: target);
            Assert.AreEqual((1f + 0.1f) * (1f + 0.2f), Mul(a, target, TacticDamageKind.Skill,
                Side(op: OpTactic.FocusFire, leader: leader), targetFf, all), Eps, "1.32, not 1.30");
            // DoT: only the taken +0.2 (no FocusFire given bonus) → a single term keeps its old value.
            Assert.AreEqual(1.2f, Mul(a, target, TacticDamageKind.DoT, Side(op: OpTactic.FocusFire, leader: leader),
                targetFf, all), Eps);
        }

        // A single given term = exactly 1 + g, a single taken term = exactly 1 + t (bit-identical to the old formula).
        [Test]
        public void SingleTerm_ExactlyTheOldValue()
        {
            HeroCombatant a = Unit("a", 0, 0f), t = Unit("t", 1, 100f);
            var all = new List<HeroCombatant> { a, t };
            // Expected = the pre-change shape `float mul = 1f + sum` (sum = the one term), pinned to single precision
            // like the rule — an unpinned `1f + x` may be evaluated wider by Mono and never equal a float.
            float oldGiven = (float)(1f + T.AllInDamageBonus);
            float oldTaken = (float)(1f + T.LastStandTaken);
            float given = Mul(a, t, TacticDamageKind.BasicAttack, Side(op: OpTactic.AllIn), Side(), all);
            float taken = Mul(a, t, TacticDamageKind.BasicAttack, Side(), Side(op: OpTactic.LastStand), all);
            Assert.IsTrue(oldGiven == given, $"given: {oldGiven:R} vs {given:R}");
            Assert.IsTrue(oldTaken == taken, $"taken: {oldTaken:R} vs {taken:R}");
        }

        [Test]
        public void Mul_ClampedAtZero()
        {
            var t = new TeamTacticTuning(0.4f, 0.9f, 1.1f, 300f, 0.04f, 2f, 0.07f, 0.85f, 0.2f, 0.2f, 15f, 0.8f, 1.2f,
                15f, 1.15f, 0.9f, 0.4f, 6f, 0.1f, 0.15f, 0.1f, 0.07f, 4, 0.08f); // Reduce_Two = 2 (absurd)
            HeroCombatant attacker = Unit("x", 1, 2000f), target = Unit("t", 0, 0f);
            var all = new List<HeroCombatant> { attacker, target, Unit("b", 0, 10f), Unit("c", 0, 20f) };
            TacticSide none = default, ph = new TacticSide(MoveTactic.Phalanx, OpTactic.None, null);
            Assert.AreEqual(0f, TeamTacticRules.DamageMul(attacker, target, TacticDamageKind.BasicAttack, in none, in ph, all, in t));
        }

        [Test]
        public void NullAttacker_OnlyTakenTerms()
        {
            HeroCombatant target = Unit("t", 0, 0f);
            var all = new List<HeroCombatant> { target };
            TacticSide atk = Side(op: OpTactic.AllIn), tgt = Side(op: OpTactic.LastStand);
            Assert.AreEqual(1.08f, TeamTacticRules.DamageMul(null, target, TacticDamageKind.DoT, in atk, in tgt, all, in T), Eps);
        }

        [Test]
        public void Preserve_ReturnTaken_OnlyAfterReturn_AllKinds_TakenOnly()
        {
            HeroCombatant a = Unit("a", 1, 100f), t = Unit("t", 0, 0f);
            var all = new List<HeroCombatant> { a, t };
            TacticSide pr = Side(op: OpTactic.Preserve);
            foreach (TacticDamageKind k in AllKinds)
            {
                Assert.AreEqual(1f, Mul(a, t, k, Side(), pr, all), "not returned yet → exactly 1: " + k);
            }

            t.RetreatReturned = true;
            foreach (TacticDamageKind k in AllKinds)
            {
                Assert.AreEqual(1.1f, Mul(a, t, k, Side(), pr, all), Eps, "returned → +10%: " + k);
                Assert.AreEqual(1f, Mul(t, a, k, pr, Side(), all), "the cost is a TAKEN term only: " + k);
            }
            Assert.AreEqual(1f, Mul(a, t, TacticDamageKind.BasicAttack, Side(), Side(op: OpTactic.AllIn), all),
                "the flag means nothing unless the target's team plays Preserve");

            // With Phalanx (alone +0.07): two taken factors, table order Phalanx → Preserve → 1.07 × 1.1.
            Assert.AreEqual((1f + 0.07f) * (1f + 0.1f),
                Mul(a, t, TacticDamageKind.Skill, Side(), Side(MoveTactic.Phalanx, OpTactic.Preserve), all), Eps);

            t.ResetRoundAiState();
            Assert.IsFalse(t.RetreatReturned, "the cost never carries into the next round");
        }

        [Test]
        public void GivenTeamSum_TakenProduct_MatchDamageMul()
        {
            HeroCombatant a = Unit("a", 0, 0f), t = Unit("t", 1, 100f);
            var all = new List<HeroCombatant> { a, t, Unit("deadAlly", 0, -500f, currentHp: 0f) };
            TacticSide ls = Side(MoveTactic.Phalanx, OpTactic.LastStand), allIn = Side(op: OpTactic.AllIn);

            Assert.AreEqual(0.07f, TeamTacticRules.GivenTeamSum(a, in ls, all, in T), Eps, "LastStand 1 fallen");
            Assert.AreEqual(0.15f, TeamTacticRules.GivenTeamSum(a, in allIn, all, in T), Eps);
            Assert.AreEqual((1f + 0.08f) * (1f + 0.07f), TeamTacticRules.TakenProduct(t, in ls, all, in T), Eps,
                "LastStand ×1.08 then Phalanx alone ×1.07");
            Assert.AreEqual(1f, TeamTacticRules.TakenProduct(t, in allIn, all, in T), "no taken term → 1");

            Assert.AreEqual((1f + TeamTacticRules.GivenTeamSum(a, in allIn, all, in T)) * TeamTacticRules.TakenProduct(t, in ls, all, in T),
                Mul(a, t, TacticDamageKind.BasicAttack, allIn, ls, all), Eps, "DamageMul = (1 + given) × taken product");

            // FocusFire's given bonus depends on the target → never part of GivenTeamSum.
            HeroCombatant leader = Unit("L", 0, 0f);
            leader.CurrentTarget = t;
            TacticSide ff = Side(op: OpTactic.FocusFire, leader: leader);
            Assert.AreEqual(0f, TeamTacticRules.GivenTeamSum(a, in ff, all, in T));
        }

        // ── §3 round-start helpers ───────────────────────────────────────

        [Test]
        public void ForcedMarch_RatioAndLivingTeamMax()
        {
            var all = new List<HeroCombatant>
            {
                Unit("a", 0, 0f, moveSpeed: 100f), Unit("b", 0, 0f, moveSpeed: 250f),
                Unit("dead", 0, 0f, moveSpeed: 400f, currentHp: 0f), Unit("enemy", 1, 0f, moveSpeed: 900f),
            };
            Assert.AreEqual(250f, TeamTacticRules.TeamMaxMoveSpeed(all, 0), "living teammates only");
            Assert.AreEqual(1.25f, TeamTacticRules.ForcedMarchRatio(250f, 100f, 1.25f), Eps, "2.5 capped at 1.25");
            Assert.AreEqual(160f / 140f, TeamTacticRules.ForcedMarchRatio(160f, 140f, 1.25f), Eps, "below the cap: unchanged");
            Assert.AreEqual(1.25f, TeamTacticRules.ForcedMarchRatio(125f, 100f, 1.25f), Eps, "exactly at the cap");
            Assert.AreEqual(1f, TeamTacticRules.ForcedMarchRatio(250f, 250f, 1.25f), "fastest hero unchanged");
            Assert.AreEqual(1f, TeamTacticRules.ForcedMarchRatio(250f, 0f, 1.25f), "speed 0 → 1");
            Assert.AreEqual(1f, TeamTacticRules.ForcedMarchRatio(250f, 100f, 1f), "cap ≤ 1 → no effect");

            HeroCombatant a = all[0];
            TeamTacticRules.ApplyMoveSlot(a, MoveTactic.ForcedMarch, 250f, in T);
            Assert.AreEqual(1.25f, a.TacticMoveMul, Eps, "the cap from the tuning (default 1.25)");
            Assert.AreEqual(1.25f, a.TacticSkillCdMul, Eps, "cooldown cost = the capped factor");
            Assert.AreEqual(125f, a.EffectiveMoveSpeed, 1e-3f);
            Assert.AreEqual(1f, a.TacticAttackCdMul);
        }

        [Test]
        public void Skirmish_RangedOnly_PhalanxEveryone()
        {
            HeroCombatant ranged = Unit("r", 0, 0f, cooldown: 1f, moveSpeed: 100f, projectileSpeed: 800f);
            HeroCombatant melee = Unit("m", 0, 0f, cooldown: 1f, moveSpeed: 100f);
            Assert.IsTrue(TeamTacticRules.IsRanged(ranged));
            Assert.IsFalse(TeamTacticRules.IsRanged(melee));

            TeamTacticRules.ApplyMoveSlot(ranged, MoveTactic.Skirmish, 0f, in T);
            TeamTacticRules.ApplyMoveSlot(melee, MoveTactic.Skirmish, 0f, in T);
            Assert.AreEqual(0.4f, ranged.ResolveMoveLockSeconds(0.6f), Eps);
            Assert.AreEqual(0.9f, ranged.ResolveBackpedalMul(0.6f), Eps);
            Assert.AreEqual(1.1f, ranged.EffectiveAttackCooldown, Eps);
            Assert.AreEqual(0.6f, melee.ResolveMoveLockSeconds(0.6f), "melee: tuning value");
            Assert.AreEqual(0.6f, melee.ResolveBackpedalMul(0.6f));
            Assert.AreEqual(1f, melee.EffectiveAttackCooldown);

            HeroCombatant p = Unit("p", 0, 0f, moveSpeed: 200f);
            TeamTacticRules.ApplyMoveSlot(p, MoveTactic.Phalanx, 0f, in T);
            Assert.AreEqual(170f, p.EffectiveMoveSpeed, 1e-3f);

            p.ResetTacticRoundState();
            Assert.AreEqual(200f, p.EffectiveMoveSpeed, "reset → neutral");
            Assert.AreEqual(-1f, p.TacticMoveLockSeconds);
        }

        [Test]
        public void OpeningBurst_PhaseBoundaries()
        {
            void Check(float elapsed, float move, float cd)
            {
                TeamTacticRules.BurstPhase(elapsed, in T, out float m, out float c);
                Assert.AreEqual(move, m, Eps, $"move @ {elapsed}");
                Assert.AreEqual(cd, c, Eps, $"cd @ {elapsed}");
            }

            Check(0f, 1.2f, 0.8f);
            Check(14.9f, 1.2f, 0.8f);
            Check(15f, 0.9f, 1.15f);
            Check(29.9f, 0.9f, 1.15f);
            Check(30f, 1f, 1f);
            Check(59f, 1f, 1f);
        }

        [Test]
        public void AllIn_Payment_FloorOne_NeverHeals()
        {
            Assert.AreEqual(900f, TeamTacticRules.AllInPaidHp(1000f, 1000f, 0.1f), Eps);
            Assert.AreEqual(1f, TeamTacticRules.AllInPaidHp(50f, 1000f, 0.1f), "can't kill: floor 1");
            Assert.AreEqual(0.5f, TeamTacticRules.AllInPaidHp(0.5f, 1000f, 0.1f), "already under 1: unchanged, not raised");
        }

        [Test]
        public void ResolveLeader_FocusFireOnly_AliveOnly()
        {
            HeroCombatant l0 = Unit("L", 0, 0f), dup = Unit("L", 1, 0f); // same id on the other team
            var all = new List<HeroCombatant> { dup, l0 };
            Assert.AreSame(l0, TeamTacticRules.ResolveLeader(all, 0, new TeamTactics(MoveTactic.None, OpTactic.FocusFire, "L")));
            Assert.IsNull(TeamTacticRules.ResolveLeader(all, 0, new TeamTactics(MoveTactic.None, OpTactic.AllIn, "L")));
            Assert.IsNull(TeamTacticRules.ResolveLeader(all, 0, new TeamTactics(MoveTactic.None, OpTactic.FocusFire, null)));
            Assert.IsNull(TeamTacticRules.ResolveLeader(all, 0, new TeamTactics(MoveTactic.None, OpTactic.FocusFire, "nobody")));
            l0.CurrentHp = 0f;
            Assert.IsNull(TeamTacticRules.ResolveLeader(all, 0, new TeamTactics(MoveTactic.None, OpTactic.FocusFire, "L")),
                "dead at round start → no leader this round");
        }
    }
}
