using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-baseline spec §8.1 — sim-level rules: move lock after an attack / cast (§2), arena bounds (§4)
    /// and the Reaction lock held until the target dies (§5, round reset + taunt). The backpedal rules (§3) are
    /// covered at the movement level in HeroAiMovementTests, the evaluator-level lock in HeroRoleEvaluatorTests.
    /// Fixtures are SkillTestSupport units (static, role-less unless a role is given → no WeightedPick draw).
    /// </summary>
    public class CombatBaselineTests
    {
        private static HeroRoleAssignment Role(PositionBehavior p, ReactionPattern r = ReactionPattern.None) =>
            new HeroRoleAssignment(p, TargetPriority.None, r);

        // Ticks the move lock spans, INCLUDING the action tick, computed with the same float arithmetic as
        // HeroCombatant.TickTimers (set → locked this tick; each later tick decrements first, locked while > 0).
        // 0.6 s at 30 Hz is nominally 18 ticks (spec §13.2; was 0.4 s / 12 ticks in §8.1); the replay makes the test independent of float dust.
        private static int LockedTicks(float lockSeconds)
        {
            float remaining = lockSeconds;
            int ticks = 1;
            while (true)
            {
                remaining = Math.Max(0f, remaining - Dt);
                if (!(remaining > 0f)) return ticks;
                ticks++;
            }
        }

        private static SkillDef InstantDamage() => Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)));

        private static SkillDef ProjectileDamage() => Skill(2, Fxs(Fx(SkillEffectType.Damage, power: 1f)),
            delivery: SkillDelivery.Projectile, range: 1000f, projectileSpeed: 1000f);

        // ── §2 Move lock ─────────────────────────────────────────────────

        [Test]
        public void MoveLock_LockedTicks_IsAboutEighteen()
        {
            Assert.AreEqual(0.6f, CombatTuning.Default.ActionMoveLockSeconds, 1e-6f, "default (§13.2)");
            int n = LockedTicks(CombatTuning.Default.ActionMoveLockSeconds);
            Assert.That(n, Is.InRange(18, 19), "0.6 s at 30 Hz");
        }

        [Test]
        public void MoveLock_AfterAttack_NoMovementForLockDuration()
        {
            // Advance always charges (even in range), so without the lock it would move every tick.
            HeroCombatant a = Unit("a", 0, 0f, moveSpeed: 100f, range: 200f, role: Role(PositionBehavior.Advance));
            HeroCombatant t = Unit("t", 1, 150f, range: 0f);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);
            int locked = LockedTicks(CombatTuning.Default.ActionMoveLockSeconds);

            for (int i = 1; i <= locked; i++)
            {
                Step(sim, rec);
                Assert.AreEqual(1, rec.Started.Count, $"tick {i}: one attack, on tick 1");
                Assert.AreEqual(0f, a.Position.X, $"tick {i}: locked");
                Assert.AreEqual(0f, a.Position.Y, $"tick {i}: locked");
            }

            Step(sim, rec);
            Assert.Greater(a.Position.X, 0f, "lock over → movement resumes");
            Assert.AreEqual(0f, a.MoveLockRemaining);
        }

        [Test]
        public void MoveLock_AfterSkillCast_NoMovement([Values] bool projectile)
        {
            HeroCombatant a = Unit("a", 0, 0f, moveSpeed: 100f, role: Role(PositionBehavior.Advance));
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            Equip(a, projectile ? ProjectileDamage() : InstantDamage());
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);
            int locked = LockedTicks(CombatTuning.Default.ActionMoveLockSeconds);

            for (int i = 1; i <= locked; i++)
            {
                Step(sim, rec);
                Assert.AreEqual(0f, a.Position.X, $"tick {i}: locked by the cast");
            }

            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreEqual(0, rec.Started.Count, "the skill used the action — the lock came from the cast");

            Step(sim, rec);
            Assert.Greater(a.Position.X, 0f, "lock over → movement resumes");
        }

        [Test]
        public void MoveLock_DoesNotBlockAttackOrTargeting()
        {
            // Cooldown 0.1 s (< 0.4 s lock): a second attack lands while still locked, on a re-picked target.
            HeroCombatant a = Unit("a", 0, 0f, moveSpeed: 100f, range: 200f, cooldown: 0.1f, role: Role(PositionBehavior.Advance));
            HeroCombatant e1 = Unit("e1", 1, 100f, maxHp: 1f, range: 0f);
            HeroCombatant e2 = Unit("e2", 1, 150f, range: 0f);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e1, e2 }, rec);

            Step(sim, rec);
            Assert.IsFalse(e1.IsAlive, "tick 1 attack kills e1");
            Assert.Greater(a.MoveLockRemaining, 0f);

            while (rec.Started.Count < 2 && a.MoveLockRemaining > 0f) Step(sim, rec);

            Assert.AreEqual(2, rec.Started.Count, "attacked again inside the lock window");
            Assert.AreSame(e2, rec.Started[1].target, "targeting re-picked while locked");
            Assert.AreSame(e2, a.CurrentTarget);
            Assert.AreEqual(0f, a.Position.X, "still no movement");
        }

        [Test]
        public void MoveLock_ResetAtRoundStart()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            a.MoveLockRemaining = 0.3f;
            a.IsBackpedaling = true;

            _ = Sim(new List<HeroCombatant> { a, t });

            Assert.AreEqual(0f, a.MoveLockRemaining);
            Assert.IsFalse(a.IsBackpedaling);
        }

        [Test]
        public void MoveLock_IsBackpedalingFalseOnLockedTick()
        {
            // Retreat hero too close → would back off, but it attacked this tick → locked → flag stays false.
            HeroCombatant r = Unit("r", 0, 100f, moveSpeed: 100f, range: 200f, role: Role(PositionBehavior.Retreat));
            HeroCombatant e = Unit("e", 1, 0f, range: 0f);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { r, e }, rec);

            Step(sim, rec);
            Assert.AreEqual(1, rec.Started.Count);
            Assert.AreEqual(100f, r.Position.X, "locked");
            Assert.IsFalse(r.IsBackpedaling);

            int guard = 0;
            while (r.MoveLockRemaining > 0f && guard++ < 60) Step(sim, rec);
            Step(sim, rec);
            Assert.Greater(r.Position.X, 100f, "backs off once unlocked");
            Assert.IsTrue(r.IsBackpedaling);
        }

        // ── §4 Arena bounds ──────────────────────────────────────────────

        private static readonly (float x, float y, float ex, float ey)[] EdgeCases =
        {
            (1090f, 0f, 1000f, 0f),   // backs off toward +X
            (-1090f, 0f, -1000f, 0f), // −X
            (0f, 690f, 0f, 600f),     // +Y
            (0f, -690f, 0f, -600f),   // −Y
        };

        [Test]
        public void ArenaBounds_ClampsEveryTick()
        {
            float hx = CombatTuning.Default.ArenaHalfX, hy = CombatTuning.Default.ArenaHalfY;
            foreach (var (x, y, ex, ey) in EdgeCases)
            {
                HeroCombatant r = Unit("r", 0, x, y, moveSpeed: 100f, range: 200f, role: Role(PositionBehavior.Retreat));
                HeroCombatant e = Unit("e", 1, ex, ey, range: 0f);
                CombatSimulation sim = Sim(new List<HeroCombatant> { r, e });

                for (int i = 0; i < 90; i++)
                {
                    sim.Tick();
                    Assert.LessOrEqual(Math.Abs(r.Position.X), hx, $"({x},{y}) tick {i}");
                    Assert.LessOrEqual(Math.Abs(r.Position.Y), hy, $"({x},{y}) tick {i}");
                }

                // Pressed against the wall it was backing toward.
                if (x != 0f) Assert.AreEqual(Math.Sign(x) * hx, r.Position.X, $"({x},{y})");
                if (y != 0f) Assert.AreEqual(Math.Sign(y) * hy, r.Position.Y, $"({x},{y})");
            }

            // A hero outside the bounds is clamped on the first tick even without moving (MoveSpeed 0).
            HeroCombatant still = Unit("s", 0, 5000f, -3000f, range: 0f);
            HeroCombatant foe = Unit("f", 1, 0f, range: 0f);
            CombatSimulation sim2 = Sim(new List<HeroCombatant> { still, foe });
            sim2.Tick();
            Assert.AreEqual(hx, still.Position.X);
            Assert.AreEqual(-hy, still.Position.Y);
        }

        [Test]
        public void ArenaBounds_Symmetric()
        {
            // Mirror lineups (X and Y negated, teams swapped): the clamped results are exact mirror images.
            SimVec2 RunOne(int heroTeam, float sign)
            {
                HeroCombatant r = Unit("r", heroTeam, 1090f * sign, 30f * sign, moveSpeed: 100f, range: 200f,
                    role: Role(PositionBehavior.Retreat));
                HeroCombatant e = Unit("e", 1 - heroTeam, 1000f * sign, 30f * sign, range: 0f);
                CombatSimulation sim = Sim(new List<HeroCombatant> { r, e });
                for (int i = 0; i < 90; i++) sim.Tick();
                return r.Position;
            }

            SimVec2 left = RunOne(heroTeam: 0, sign: -1f);
            SimVec2 right = RunOne(heroTeam: 1, sign: 1f);

            Assert.AreEqual(-right.X, left.X);
            Assert.AreEqual(-right.Y, left.Y);
            Assert.AreEqual(CombatTuning.Default.ArenaHalfX, right.X);
        }

        // ── §5 Reaction lock ─────────────────────────────────────────────

        [Test]
        public void ReactionLock_ClearedAtRoundStart()
        {
            HeroCombatant h = Unit("h", 0, 0f, range: 10f, role: Role(PositionBehavior.None, ReactionPattern.Opportunist));
            HeroCombatant w = Unit("w", 1, 300f, maxHp: 100f, currentHp: 10f, range: 0f);
            var units = new List<HeroCombatant> { h, w };

            CombatSimulation sim = Sim(units);
            sim.Tick();
            Assert.AreSame(w, h.ReactionLockedTarget);

            _ = Sim(units); // round 2 over the same list
            Assert.IsNull(h.ReactionLockedTarget);
        }

        [Test]
        public void ReactionLock_TauntOverridesThenReturns()
        {
            // Static field, h never in range (range 10) → canAct every tick → Reaction checked every tick.
            HeroCombatant h = Unit("h", 0, 0f, range: 10f, role: Role(PositionBehavior.None, ReactionPattern.Opportunist));
            HeroCombatant w = Unit("w", 1, 300f, maxHp: 100f, currentHp: 10f, range: 0f);
            HeroCombatant t = Unit("t", 1, 500f, range: 0f);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { h, w, t }, rec);

            Step(sim, rec);
            Assert.AreSame(w, h.CurrentTarget, "Opportunist locks the < 30% enemy");
            Assert.AreSame(w, h.ReactionLockedTarget);

            // Taunt + w no longer qualifies (90%) — only the lock can bring h back to w afterwards.
            h.ApplyTaunt(t, 5);
            w.CurrentHp = 90f;

            Step(sim, rec);
            Assert.AreSame(t, h.CurrentTarget, "taunt outranks the Reaction lock");
            Assert.AreSame(w, h.ReactionLockedTarget, "lock kept during the taunt");

            int guard = 0;
            while (h.IsTaunted && guard++ < 30) Step(sim, rec);
            Assert.IsFalse(h.IsTaunted);
            Step(sim, rec);

            Assert.AreSame(w, h.CurrentTarget, "taunt over → back to the locked target");
        }
    }
}
