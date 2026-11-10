using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-baseline spec §12.5 — hit stun (§12.1): a landed basic-attack / skill-Damage hit stops the target's
    /// movement for 0.25 s (melee attacker) / 0.1 s (ranged attacker); evade, full shield absorption, DoT and a
    /// killing hit give none; a longer stun restarts (Serial +1), a shorter one is ignored; attacking/targeting
    /// are unaffected; round reset clears the remaining time only. Fixtures are SkillTestSupport units (static,
    /// role-less unless a role is given → no WeightedPick draw).
    /// </summary>
    public class HitStunTests
    {
        private static float Melee => CombatTuning.Default.HitStunMeleeSeconds;
        private static float Ranged => CombatTuning.Default.HitStunRangedSeconds;

        private static HeroRoleAssignment Advance() =>
            new HeroRoleAssignment(PositionBehavior.Advance, TargetPriority.None, ReactionPattern.None);

        // Movement steps the target stays put, INCLUDING the tick the stun is set when that set happens before the
        // target's own movement step (projectile arrival ①, or an attacker earlier in the processing order): the
        // movement step is skipped while > 0, then HeroCombatant.TickHitStun decrements (after movement, review
        // 2026-11-10). Same float arithmetic as TickHitStun, so the test is independent of float dust
        // (0.25 s at 30 Hz = 8 ticks, 0.1 s = 3).
        private static int StunTicks(float seconds)
        {
            float remaining = seconds;
            int ticks = 0;
            while (remaining > 0f)
            {
                ticks++;
                remaining = Math.Max(0f, remaining - Dt);
            }
            return ticks;
        }

        private static SkillDef InstantDamage() => Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)));

        // Steps until the first resolved basic attack; returns the target X right BEFORE that tick.
        private static float StepUntilResolved(CombatSimulation sim, SkillRecorder rec, HeroCombatant t)
        {
            float before = t.Position.X;
            int guard = 0;
            while (rec.Resolved.Count == 0 && guard++ < 300)
            {
                before = t.Position.X;
                Step(sim, rec);
            }
            Assert.AreEqual(1, rec.Resolved.Count, "the attack resolved");
            return before;
        }

        [Test]
        public void HitStun_TickCounts_AreAsExpected()
        {
            Assert.AreEqual(8, StunTicks(Melee), "0.25 s at 30 Hz → round-up(7.5)");
            Assert.AreEqual(3, StunTicks(Ranged), "0.1 s at 30 Hz");
        }

        [Test]
        public void HitStun_MeleeHit_StopsMovementFor025()
        {
            // Equal MoveSpeed → "a" is processed before "t" (HeroId tie-break): the stun is set before t's turn.
            // a is role-less and inside its hold distance → never moves; t (Advance) would charge every tick.
            HeroCombatant a = Unit("a", 0, 0f, moveSpeed: 100f, range: 200f);
            HeroCombatant t = Unit("t", 1, 150f, moveSpeed: 100f, range: 0f, role: Advance());
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);

            float before = StepUntilResolved(sim, rec, t);
            Assert.AreEqual(1, rec.Resolved[0].tick, "melee hit on tick 1");
            Assert.AreEqual(1, t.HitStunSerial);
            Assert.AreEqual(Melee, t.HitStunDuration);
            Assert.AreEqual(before, t.Position.X, "hit tick: no movement");

            int locked = StunTicks(Melee);
            for (int i = 2; i <= locked; i++)
            {
                Step(sim, rec);
                Assert.AreEqual(before, t.Position.X, $"tick {i}: stunned");
            }

            Step(sim, rec);
            Assert.Less(t.Position.X, before, "stun over → charges again");
            Assert.AreEqual(0f, t.HitStunRemaining);
        }

        [Test]
        public void HitStun_RangedHit_StopsMovementFor01()
        {
            // a shoots once (cooldown 1000); t charges during the flight and is stopped from the arrival tick.
            HeroCombatant a = Unit("a", 0, 0f, range: 1000f, projectileSpeed: 1000f);
            HeroCombatant t = Unit("t", 1, 500f, moveSpeed: 100f, range: 0f, role: Advance());
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);

            float before = StepUntilResolved(sim, rec, t);
            Assert.Greater(rec.Resolved[0].tick, 1, "projectile flight");
            Assert.AreEqual(1, t.HitStunSerial);
            Assert.AreEqual(Ranged, t.HitStunDuration);
            Assert.AreEqual(before, t.Position.X, "arrival tick (step ①, before heroes): no movement");

            int locked = StunTicks(Ranged);
            for (int i = 2; i <= locked; i++)
            {
                Step(sim, rec);
                Assert.AreEqual(before, t.Position.X, $"stunned tick {i}");
            }

            Step(sim, rec);
            Assert.Less(t.Position.X, before, "stun over → charges again");
        }

        [Test]
        public void HitStun_SkillDamage_UsesCasterKind([Values] bool rangedCaster)
        {
            HeroCombatant c = Unit("c", 0, 0f, projectileSpeed: rangedCaster ? 1000f : 0f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            Equip(c, InstantDamage());
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { c, t }, rec);

            Step(sim, rec);

            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreEqual(1, rec.Hits.Count);
            Assert.AreEqual(0, rec.Started.Count, "the skill used the action — the stun came from the skill hit");
            Assert.AreEqual(1, t.HitStunSerial);
            Assert.AreEqual(rangedCaster ? Ranged : Melee, t.HitStunDuration);
            Assert.Greater(t.HitStunRemaining, 0f);
        }

        [Test]
        public void HitStun_Evade_NoStun([Values] bool skill)
        {
            HeroCombatant a = Unit("a", 0, 0f, range: 200f);
            HeroCombatant t = Unit("t", 1, 150f, range: 0f, evade: 100f); // always evades
            if (skill) Equip(a, InstantDamage());
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);

            Run(sim, rec, 10);

            if (skill) Assert.IsTrue(rec.Hits[0].result.Evaded);
            else Assert.IsTrue(rec.Resolved[0].result.Evaded);
            Assert.AreEqual(0, t.HitStunSerial);
            Assert.AreEqual(0f, t.HitStunRemaining);
        }

        [Test]
        public void HitStun_FullyAbsorbed_NoStun([Values] bool skill)
        {
            HeroCombatant a = Unit("a", 0, 0f, range: 200f);
            HeroCombatant t = Unit("t", 1, 150f, range: 0f);
            if (skill) Equip(a, InstantDamage());
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);
            t.ShieldHp = 1000000f; // after the ctor (round start clears shields)
            t.ShieldTicks = 10000;

            Step(sim, rec);

            Assert.AreEqual(1, rec.DamageTaken.Count);
            Assert.AreEqual(0f, rec.DamageTaken[0].hpLost, "the shield took it all");
            Assert.Greater(rec.DamageTaken[0].absorbed, 0f);
            Assert.AreEqual(0, t.HitStunSerial);
            Assert.AreEqual(0f, t.HitStunRemaining);
        }

        [Test]
        public void HitStun_PartiallyAbsorbed_Stuns()
        {
            HeroCombatant a = Unit("a", 0, 0f, range: 200f);
            HeroCombatant t = Unit("t", 1, 150f, range: 0f);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);
            t.ShieldHp = 10f; // less than the 100 damage
            t.ShieldTicks = 10000;

            Step(sim, rec);

            Assert.Greater(rec.DamageTaken[0].hpLost, 0f);
            Assert.Greater(rec.DamageTaken[0].absorbed, 0f);
            Assert.AreEqual(1, t.HitStunSerial);
        }

        [Test]
        public void HitStun_Dot_NoStun()
        {
            HeroCombatant c = Unit("c", 0, 0f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            Equip(c, Skill(6, Fxs(Fx(SkillEffectType.DoT, power: 0.3f, duration: 4f))));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { c, t }, rec);

            Run(sim, rec, 90);

            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreEqual(0, rec.Started.Count, "no basic attack (the cast used the action, cooldown 1000)");
            Assert.Greater(rec.Dots.Count, 0, "DoT ticks happened");
            Assert.AreEqual(0, t.HitStunSerial);
            Assert.AreEqual(0f, t.HitStunRemaining);
        }

        [Test]
        public void HitStun_KillingHit_NoSerial()
        {
            HeroCombatant a = Unit("a", 0, 0f, range: 200f);
            HeroCombatant t = Unit("t", 1, 150f, maxHp: 1f, range: 0f);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);

            Step(sim, rec);

            Assert.IsFalse(t.IsAlive);
            Assert.AreEqual(0, t.HitStunSerial, "a corpse gets no stun / no Hit motion request");
        }

        [Test]
        public void HitStun_LongerRestarts_ShorterIgnored()
        {
            // Shorter ignored: melee hit on tick 1 (0.25), a 1-tick arrow lands on tick 2 (0.1 < remaining).
            {
                HeroCombatant m = Unit("m", 0, 0f, range: 200f);
                HeroCombatant r = Unit("r", 0, -100f, range: 1000f, projectileSpeed: 100000f);
                HeroCombatant t = Unit("t", 1, 100f, range: 0f);
                var rec = new SkillRecorder();
                CombatSimulation sim = Sim(new List<HeroCombatant> { m, r, t }, rec);

                Step(sim, rec);
                Assert.AreEqual(1, t.HitStunSerial, "melee stun");
                float remaining = t.HitStunRemaining;

                Step(sim, rec);
                Assert.AreEqual(2, rec.Resolved.Count, "arrow landed on tick 2");
                Assert.AreEqual(1, t.HitStunSerial, "shorter stun ignored — no restart");
                Assert.AreEqual(Melee, t.HitStunDuration);
                Assert.Less(t.HitStunRemaining, remaining, "not refreshed, just counting down");
            }

            // Longer restarts: the arrow lands first (tick 2, 0.1), the melee hit follows in the same tick (0.25).
            {
                HeroCombatant m = Unit("m", 0, 0f, range: 200f);
                HeroCombatant r = Unit("r", 0, -100f, range: 1000f, projectileSpeed: 100000f);
                HeroCombatant t = Unit("t", 1, 100f, range: 0f);
                var rec = new SkillRecorder();
                CombatSimulation sim = Sim(new List<HeroCombatant> { m, r, t }, rec);
                m.AttackCooldownRemaining = Dt * 1.5f; // after the ctor reset: m can first act on tick 2

                Step(sim, rec);
                Assert.AreEqual(0, t.HitStunSerial, "tick 1: only the arrow was launched");

                Step(sim, rec);
                Assert.AreEqual(2, rec.Resolved.Count, "arrow (step ①) then melee (hero loop) on tick 2");
                Assert.AreEqual(2, t.HitStunSerial, "ranged stun, then restarted by the longer melee stun");
                Assert.AreEqual(Melee, t.HitStunDuration);
                Assert.Greater(t.HitStunRemaining, Ranged);
            }
        }

        [Test]
        public void HitStun_DoesNotBlockAttackOrTargeting()
        {
            // a hits t on tick 1 (a first by HeroId); t, stunned, still decides its target and attacks — twice
            // inside the stun window (cooldown 0.1 s < 0.25 s).
            HeroCombatant a = Unit("a", 0, 0f, range: 200f);
            HeroCombatant t = Unit("t", 1, 150f, range: 200f, cooldown: 0.1f);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);

            int byTWhileStunned = 0;
            int guard = 0;
            do
            {
                int before = rec.Started.Count;
                Step(sim, rec);
                for (int i = before; i < rec.Started.Count; i++)
                {
                    if (ReferenceEquals(rec.Started[i].attacker, t) && t.HitStunRemaining > 0f) byTWhileStunned++;
                }
            } while (t.HitStunRemaining > 0f && guard++ < 30);

            Assert.GreaterOrEqual(byTWhileStunned, 2, "attacked while stunned");
            Assert.AreSame(a, t.CurrentTarget, "targeting ran while stunned");
        }

        [Test]
        public void HitStun_ResetAtRoundStart()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            t.HitStunRemaining = 0.2f;
            t.HitStunSerial = 5;
            t.HitStunDuration = 0.25f;

            _ = Sim(new List<HeroCombatant> { a, t });

            Assert.AreEqual(0f, t.HitStunRemaining);
            Assert.AreEqual(5, t.HitStunSerial, "view comparison value — kept");
            Assert.AreEqual(0.25f, t.HitStunDuration, "view comparison value — kept");
        }
    }
}
