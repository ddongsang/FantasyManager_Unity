using System.Collections.Generic;
using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// skills spec §14.2 — sim behavior: cast rules (one action, canAct wait, round-start cooldown, reset),
    /// two slots (priority, independent cooldowns), conditional power, every effect primitive, status rules
    /// (integer ticks, refresh, compaction), taunt, area targeting, ally approach, projectile skills and the
    /// observer event inventory. Fixtures are static, role-less units (see SkillTestSupport) so every RNG
    /// draw is accounted for. Processing order with equal MoveSpeed = HeroId ascending.
    /// </summary>
    public class SkillSimTests
    {
        private static SkillDef DamageSkill(int id = 1, float power = 1f, float cooldown = 1000f) =>
            Skill(id, Fxs(Fx(SkillEffectType.Damage, power: power)), cooldown: cooldown);

        // ── Cast rules (§7.1) ────────────────────────────────────────────

        [Test]
        public void Cast_UsesTheAction_NoBasicAttack_CooldownsSet()
        {
            HeroCombatant a = Unit("a", 0, 0f, cooldown: 1f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            Equip(a, DamageSkill(cooldown: 5f));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);

            Step(sim, rec);

            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreEqual(SkillSlotKind.Genetic, rec.Casts[0].kind);
            Assert.AreSame(t, rec.Casts[0].primary);
            Assert.AreEqual(0f, rec.Casts[0].flight, "instant");
            Assert.AreEqual(0, rec.Started.Count, "the skill used this action — no basic attack");
            Assert.AreEqual(0, rec.Detonations.Count, "instant skills never detonate");
            Assert.AreEqual(1f, a.AttackCooldownRemaining, "AttackCooldownRemaining = EffectiveAttackCooldown");
            Assert.AreEqual(5f, a.Skills[0].CooldownRemaining);
            Assert.AreEqual(1, rec.Hits.Count);

            // Next action is a basic attack (skill still on cooldown).
            int guard = 0;
            while (rec.Started.Count == 0 && guard++ < 60) Step(sim, rec);
            Assert.AreEqual(1, rec.Started.Count);
            Assert.AreEqual(1, rec.Casts.Count, "no recast before the 5 s cooldown");
        }

        [Test]
        public void Cast_WaitsForCanAct_AndDoesNotApproachMeanwhile()
        {
            HeroCombatant a = Unit("a", 0, 0f, cooldown: 1f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            Equip(a, DamageSkill());
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);
            a.AttackCooldownRemaining = 0.5f; // after the ctor reset

            Step(sim, rec);
            Assert.AreEqual(0, rec.Casts.Count, "ready + in range but cannot act → wait");
            Assert.IsNull(a.SkillApproachTarget);

            int guard = 0;
            while (rec.Casts.Count == 0 && guard++ < 60) Step(sim, rec);
            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreEqual(0, rec.Started.Count, "the skill took the first available beat");
        }

        [Test]
        public void RoundStart_CooldownIsCooldownTimesRatio_StatusesCleared()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant e = Unit("e", 1, 300f);
            Equip(a, DamageSkill(cooldown: 5f), DamageSkill(id: 201, cooldown: 7f));
            a.ApplyStatMod(5, StatKind.MoveSpeed, 1.4f, 100);
            a.ApplyDot(6, 10f, 100, 15, e);
            a.ApplyShield(50f, 10);
            a.ApplyTaunt(e, 10);
            a.SkillApproachTarget = e;

            Sim(new List<HeroCombatant> { a, e }, initialRatio: 0.5f);

            Assert.AreEqual(2.5f, a.Skills[0].CooldownRemaining);
            Assert.AreEqual(3.5f, a.Skills[1].CooldownRemaining);
            Assert.AreEqual(0, a.Statuses.Count);
            Assert.AreEqual(0f, a.ShieldHp);
            Assert.AreEqual(0, a.ShieldTicks);
            Assert.IsNull(a.TauntedBy);
            Assert.AreEqual(0, a.TauntTicks);
            Assert.IsNull(a.SkillApproachTarget);
            Assert.AreEqual(0f, e.Skills[0].CooldownRemaining, "empty slot → 0");
        }

        // ── Two slots (§4.1/§7.1, S6) ────────────────────────────────────

        [Test]
        public void TwoSlots_GeneticFirst_ThenClassNextBeat_IndependentCooldowns()
        {
            HeroCombatant a = Unit("a", 0, 0f, cooldown: 1f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            Equip(a, DamageSkill(id: 1, cooldown: 5f), DamageSkill(id: 201, cooldown: 7f));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);

            Step(sim, rec);
            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreEqual(SkillSlotKind.Genetic, rec.Casts[0].kind, "both ready + in range → genetic this beat");
            Assert.AreEqual(0f, a.Skills[1].CooldownRemaining, "genetic cast leaves the class cooldown alone");

            int guard = 0;
            while (rec.Casts.Count < 2 && guard++ < 60) Step(sim, rec);
            Assert.AreEqual(2, rec.Casts.Count);
            Assert.AreEqual(SkillSlotKind.Class, rec.Casts[1].kind, "genetic on cooldown → class next beat");
            Assert.AreEqual(0, rec.Started.Count, "no basic attack between — each beat used a skill");
            Assert.AreEqual(7f, a.Skills[1].CooldownRemaining);
            Assert.Greater(a.Skills[0].CooldownRemaining, 0f);
            Assert.Less(a.Skills[0].CooldownRemaining, 5f, "class cast did not reset the genetic cooldown");
        }

        [Test]
        public void AutoEnabled_IsPerSlot()
        {
            HeroCombatant geneticSlot = Unit("g", 0, 0f, slots: new[] { SkillSlot(0, ActionCategory.GeneticSkill, TargetSelector.Default, enabled: false) });
            Equip(geneticSlot, DamageSkill(1), DamageSkill(201));
            Assert.IsFalse(geneticSlot.Skills[0].AutoEnabled, "a GeneticSkill slot (even disabled) turns genetic auto off");
            Assert.IsTrue(geneticSlot.Skills[1].AutoEnabled, "class stays auto");

            HeroCombatant classSlot = Unit("c", 0, 0f, slots: new[] { SkillSlot(0, ActionCategory.ClassSkill, TargetSelector.Default) });
            Equip(classSlot, DamageSkill(1), DamageSkill(201));
            Assert.IsTrue(classSlot.Skills[0].AutoEnabled);
            Assert.IsFalse(classSlot.Skills[1].AutoEnabled);

            HeroCombatant empty = Unit("x", 0, 0f);
            Equip(empty, null, DamageSkill(201));
            Assert.IsFalse(empty.Skills[0].AutoEnabled, "no skill → never auto");
            Assert.IsTrue(empty.Skills[1].AutoEnabled);
        }

        // ── Conditional power (§3.2/§6.1, 급소 찌르기) ──────────────────────

        [Test]
        public void ConditionalPower_StrictlyBelowThreshold_NoRngConsumed()
        {
            SkillEffectDef stab = Fx(SkillEffectType.Damage, power: 1.5f, bonusHpBelow: 50f, bonusPower: 2.5f);
            HeroCombatant at50 = Unit("t", 1, 0f, maxHp: 1000f, currentHp: 500f);
            HeroCombatant at499 = Unit("u", 1, 0f, maxHp: 1000f, currentHp: 499f);

            Assert.AreEqual(1.5f, stab.PowerAgainst(at50), "50.0% is not below 50");
            Assert.AreEqual(2.5f, stab.PowerAgainst(at499), "49.9% < 50 → bonus");

            var attacker = new CombatStats(1000f, 100f, 0f, 0f, 100f, 0f, 30f, 1.5f, 1f);
            var target = new CombatStats(1000f, 10f, 0f, 0f, 100f, 0f, 0f, 1.5f, 1f);
            var rngA = new CombatRng(42u);
            CombatRng rngB = rngA;

            AttackResult r50 = CombatMath.ComputeSkillDamage(attacker, target, stab.PowerAgainst(at50), ref rngA);
            AttackResult r499 = CombatMath.ComputeSkillDamage(attacker, target, stab.PowerAgainst(at499), ref rngB);

            Assert.AreEqual(rngA.NextUInt(), rngB.NextUInt(), "the judgement draws nothing — identical streams");
            Assert.AreEqual(r50.Critical, r499.Critical);
            Assert.AreEqual(250f / 150f, r499.Damage / r50.Damage, 1e-4f, "same variance, bonus base");
        }

        [Test]
        public void ConditionalPower_InSim_UsesBonusBelowThreshold()
        {
            HeroCombatant rogue = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 100f, maxHp: 1000f, currentHp: 499f, range: 0f);
            Equip(rogue, Skill(204, Fxs(Fx(SkillEffectType.Damage, power: 1.5f, bonusHpBelow: 50f, bonusPower: 2.5f))));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { rogue, t }, rec, seed: 9);

            Step(sim, rec);

            CombatRng replay = CombatRng.ForRound(9, 1); // the skill roll is the round's first draw
            AttackResult expected = CombatMath.ComputeSkillDamage(rogue.Stats, t.Stats, 2.5f, ref replay);
            Assert.AreEqual(expected.Damage, rec.Hits[0].result.Damage);
        }

        // ── Damage (§6.1/§6.3) ───────────────────────────────────────────

        [Test]
        public void ComputeSkillDamage_PowerOne_MatchesComputeAttackResultBitForBit()
        {
            var attacker = new CombatStats(1000f, 87f, 20f, 0f, 100f, 10f, 30f, 1.75f, 1f);
            var target = new CombatStats(1000f, 50f, 33f, 0f, 100f, 25f, 10f, 1.5f, 1f);

            for (uint seed = 0; seed < 64; seed++)
            {
                var rngA = new CombatRng(seed);
                CombatRng rngB = rngA;
                AttackResult basic = CombatMath.ComputeAttackResult(attacker, target, ref rngA);
                AttackResult skill = CombatMath.ComputeSkillDamage(attacker, target, 1f, ref rngB);

                Assert.AreEqual(basic.Evaded, skill.Evaded, $"seed {seed}");
                Assert.AreEqual(basic.Critical, skill.Critical, $"seed {seed}");
                Assert.AreEqual(basic.Damage, skill.Damage, $"seed {seed}");
                Assert.AreEqual(rngA.NextUInt(), rngB.NextUInt(), $"seed {seed}: same number of draws");
            }
        }

        [Test]
        public void ComputeSkillDamage_Evade_ConsumesOnlyTheEvadeDraw()
        {
            var attacker = new CombatStats(1000f, 100f, 0f, 0f, 100f, 0f, 50f, 1.5f, 1f);
            var target = new CombatStats(1000f, 10f, 0f, 0f, 100f, 50f, 0f, 1.5f, 1f);
            int evades = 0;

            for (uint seed = 0; seed < 64; seed++)
            {
                var rng = new CombatRng(seed);
                CombatRng oneDraw = rng;
                oneDraw.NextUInt();

                AttackResult r = CombatMath.ComputeSkillDamage(attacker, target, 2f, ref rng);
                if (!r.Evaded) continue;

                evades++;
                Assert.AreEqual(0f, r.Damage);
                Assert.IsFalse(r.Critical);
                Assert.AreEqual(oneDraw.NextUInt(), rng.NextUInt(), $"seed {seed}: no crit/variance draw after an evade");
            }
            Assert.Greater(evades, 0, "fixture must hit the evade branch");
        }

        [Test]
        public void Damage_Evaded_SkipsRemainingParts_StillMarksAttacked()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 300f, evade: 100f, range: 0f);
            Equip(a, Skill(6, Fxs(Fx(SkillEffectType.Damage, power: 1f), Fx(SkillEffectType.DoT, power: 0.3f, duration: 4f))));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);

            Step(sim, rec);

            Assert.AreEqual(1, rec.Hits.Count);
            Assert.IsTrue(rec.Hits[0].result.Evaded);
            Assert.AreEqual(0, t.Statuses.Count, "evaded → the DoT part is not applied");
            Assert.AreEqual(0, rec.StatusApplied.Count);
            Assert.AreEqual(100000f, t.CurrentHp);
            Assert.AreSame(a, t.LastAttackedBy, "evade-inclusive (E2)");
            Assert.Greater(t.AttackedRecency, 0f);
        }

        [Test]
        public void Damage_Kill_SharedDeathHandling()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 300f, maxHp: 50f, range: 0f);
            HeroCombatant z = Unit("z", 1, 5000f, range: 0f); // keeps team1 alive
            Equip(a, Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 10f), Fx(SkillEffectType.DoT, power: 1f, duration: 4f))));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t, z }, rec);

            Step(sim, rec);

            Assert.IsFalse(t.IsAlive);
            Assert.AreSame(a, t.LastKilledBy);
            Assert.Greater(t.KilledRecency, 0f);
            Assert.AreEqual(1, rec.Died.Count);
            Assert.AreEqual(0, t.Statuses.Count, "no part applied to a dead target");
            Assert.AreEqual(0, rec.StatusApplied.Count);
        }

        // ── Heal (§4.2/§6.3) ─────────────────────────────────────────────

        [Test]
        public void Heal_CapsAtMaxHp_ReturnsActualAmount()
        {
            HeroCombatant c = Unit("c", 0, 0f, maxHp: 1000f, currentHp: 900f);
            Assert.AreEqual(100f, c.Heal(300f));
            Assert.AreEqual(1000f, c.CurrentHp);
            Assert.AreEqual(0f, c.Heal(50f));
        }

        [Test]
        public void Heal_InSim_AutoAllyHpBelow()
        {
            HeroCombatant h = Unit("h", 0, 0f, attack: 100f);
            HeroCombatant b = Unit("b", 0, 100f, maxHp: 1000f, currentHp: 500f, range: 0f);
            HeroCombatant e = Unit("e", 1, 5000f, range: 0f);
            Equip(h, Skill(3, Fxs(Fx(SkillEffectType.Heal, power: 2.5f)), side: SkillTargetSide.Ally, range: 600f,
                rule: SkillAutoRule.AllyHpBelow, autoParam: 70f));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { h, b, e }, rec);

            Step(sim, rec);

            Assert.AreEqual(1, rec.Heals.Count);
            Assert.AreSame(b, rec.Heals[0].target);
            Assert.AreEqual(250f, rec.Heals[0].amount);
            Assert.AreEqual(750f, b.CurrentHp);
            Assert.AreEqual(0, rec.Hits.Count, "heals never roll");
        }

        // ── Shield (§4.2/§5) ─────────────────────────────────────────────

        [Test]
        public void Shield_AbsorbsFirst_ReturnsHpLoss_ReapplyIsMax()
        {
            HeroCombatant c = Unit("c", 0, 0f, maxHp: 1000f);
            c.ApplyShield(100f, 10);

            Assert.AreEqual(0f, c.ApplyDamage(30f), "fully absorbed");
            Assert.AreEqual(70f, c.ShieldHp);
            Assert.AreEqual(1000f, c.CurrentHp);

            Assert.AreEqual(30f, c.ApplyDamage(100f), "70 absorbed, 30 to HP");
            Assert.AreEqual(0f, c.ShieldHp);
            Assert.AreEqual(970f, c.CurrentHp);

            c.ApplyShield(80f, 10);
            c.ApplyShield(50f, 5);
            Assert.AreEqual(80f, c.ShieldHp, "max absorption");
            Assert.AreEqual(10, c.ShieldTicks, "max ticks");
            c.ApplyShield(200f, 20);
            Assert.AreEqual(200f, c.ShieldHp);
            Assert.AreEqual(20, c.ShieldTicks);
        }

        [Test]
        public void Shield_NoShield_ApplyDamageMatchesPreSkillArithmetic()
        {
            HeroCombatant c = Unit("c", 0, 0f, maxHp: 333.3f);
            float hp = c.CurrentHp;
            float dmg = 17.77f;
            float expected = System.Math.Max(0f, hp - dmg); // the pre-skill expression, evaluated at runtime
            Assert.AreEqual(17.77f, c.ApplyDamage(dmg), 1e-4f);
            Assert.AreEqual(expected, c.CurrentHp, "bit-identical no-shield path");
            c.ApplyDamage(1000f);
            Assert.AreEqual(0f, c.CurrentHp);
        }

        [Test]
        public void Shield_ExpiresByTicks_LeftoverGone_EndedOnce()
        {
            HeroCombatant c = Unit("c", 0, 0f, range: 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { c, e }, rec);
            c.ApplyShield(100f, 3); // after the ctor reset

            Step(sim, rec);
            Step(sim, rec);
            Assert.AreEqual(100f, c.ShieldHp);
            Assert.AreEqual(1, c.ShieldTicks);

            Step(sim, rec);
            Assert.AreEqual(0f, c.ShieldHp, "expired → leftover absorption gone");
            Assert.AreEqual(0, c.ShieldTicks);
            Assert.AreEqual(1, rec.StatusEnded.Count);
            Assert.AreEqual(StatusKind.Shield, rec.StatusEnded[0].kind);
            Assert.AreEqual(3, rec.StatusEnded[0].tick);

            Run(sim, rec, 5);
            Assert.AreEqual(1, rec.StatusEnded.Count, "ended only once");
        }

        // ── StatMod (§4.3/§5) ────────────────────────────────────────────

        [Test]
        public void StatMod_Haste_MovesFasterInTheTick()
        {
            HeroCombatant c = Unit("c", 0, 0f, moveSpeed: 100f, range: 50f);
            HeroCombatant e = Unit("e", 1, 1000f, range: 0f);
            CombatSimulation sim = Sim(new List<HeroCombatant> { c, e });
            c.ApplyStatMod(5, StatKind.MoveSpeed, 1.4f, 120);

            float hasted = c.Stats.MoveSpeed; // runtime float math, same as the sim (no constant folding)
            hasted *= 1.4f;
            Assert.AreEqual(hasted, c.EffectiveMoveSpeed);
            sim.Tick();

            SimVec2 expected = SimVec2.MoveTowards(new SimVec2(0f, 0f), new SimVec2(1000f, 0f), hasted * Dt);
            Assert.AreEqual(expected.X, c.Position.X);
            Assert.AreEqual(expected.Y, c.Position.Y);
        }

        [Test]
        public void StatMod_AttackCooldown_AppliedAtSetTimeOnly()
        {
            HeroCombatant c = Unit("c", 0, 0f, cooldown: 1f);
            HeroCombatant e = Unit("e", 1, 300f, range: 0f);
            CombatSimulation sim = Sim(new List<HeroCombatant> { c, e });
            c.ApplyStatMod(5, StatKind.AttackCooldown, 0.7f, 1000);

            sim.Tick(); // basic attack on tick 1 (after TickTimers)
            float expectedCooldown = c.Stats.AttackCooldown;
            expectedCooldown *= 0.7f;
            Assert.AreEqual(expectedCooldown, c.AttackCooldownRemaining, "cooldown set from EffectiveAttackCooldown");

            float running = c.AttackCooldownRemaining;
            c.ApplyStatMod(99, StatKind.AttackCooldown, 0.5f, 1000);
            Assert.AreEqual(running, c.AttackCooldownRemaining, "never retroactive on a running cooldown");
        }

        [Test]
        public void StatMod_Defense_FeedsRollStats_TargetSideOnly()
        {
            HeroCombatant c = Unit("c", 0, 0f, defense: 40f);
            CombatStats plain = c.RollStats;
            Assert.AreEqual(c.Stats.Defense, plain.Defense, "no StatMod → Stats as-is");
            Assert.AreEqual(c.Stats.EvadeChance, plain.EvadeChance);

            c.ApplyStatMod(7, StatKind.Defense, 1.5f, 90);
            CombatStats rolled = c.RollStats;
            float expectedDefense = c.Stats.Defense;
            expectedDefense *= 1.5f;
            Assert.AreEqual(expectedDefense, rolled.Defense);
            Assert.AreEqual(c.Stats.MaxHp, rolled.MaxHp);
            Assert.AreEqual(c.Stats.Attack, rolled.Attack);
            Assert.AreEqual(40f, c.Stats.Defense, "base stats untouched");
        }

        [Test]
        public void StatMod_Defense_ReducesSkillDamageInSim()
        {
            HeroCombatant a = Unit("a", 0, 0f, attack: 100f);
            HeroCombatant t = Unit("t", 1, 300f, defense: 40f, range: 0f);
            Equip(a, DamageSkill(power: 2f));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec, seed: 5);
            t.ApplyStatMod(7, StatKind.Defense, 1.5f, 1000);

            Step(sim, rec);

            CombatRng replay = CombatRng.ForRound(5, 1);
            AttackResult expected = CombatMath.ComputeSkillDamage(a.Stats, t.RollStats, 2f, ref replay);
            Assert.AreEqual(expected.Damage, rec.Hits[0].result.Damage);
        }

        [Test]
        public void StatMod_SameFamilyRefresh_FartherFromOne_DifferentFamiliesMultiply()
        {
            HeroCombatant c = Unit("c", 0, 0f, moveSpeed: 100f);

            c.ApplyStatMod(5, StatKind.MoveSpeed, 1.4f, 30);
            c.ApplyStatMod(5, StatKind.MoveSpeed, 1.3f, 60);
            Assert.AreEqual(1, c.Statuses.Count);
            Assert.AreEqual(1.4f, c.Statuses[0].Value, "1.4 is farther from 1 than 1.3");
            Assert.AreEqual(60, c.Statuses[0].TicksRemaining, "ticks = max");

            c.ApplyStatMod(202, StatKind.Defense, 0.7f, 10);
            c.ApplyStatMod(202, StatKind.Defense, 0.8f, 5);
            Assert.AreEqual(2, c.Statuses.Count);
            Assert.AreEqual(0.7f, c.Statuses[1].Value, "0.7 is farther from 1 than 0.8");
            Assert.AreEqual(10, c.Statuses[1].TicksRemaining);

            c.ApplyStatMod(203, StatKind.MoveSpeed, 0.6f, 10);
            Assert.AreEqual(3, c.Statuses.Count, "different family coexists (appended)");
            float expected = 100f;
            expected *= 1.4f;
            expected *= 0.6f;
            Assert.AreEqual(expected, c.EffectiveMoveSpeed, "multiplied in application order");
        }

        [Test]
        public void StatMod_ExpiryCompactsInOrder()
        {
            HeroCombatant c = Unit("c", 0, 0f, range: 0f, moveSpeed: 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { c, e }, rec);
            c.ApplyStatMod(1, StatKind.MoveSpeed, 1.2f, 5);
            c.ApplyStatMod(2, StatKind.Defense, 1.5f, 2);
            c.ApplyStatMod(3, StatKind.AttackCooldown, 0.8f, 5);

            Run(sim, rec, 2);

            Assert.AreEqual(2, c.Statuses.Count);
            Assert.AreEqual(1, c.Statuses[0].FamilyId, "order preserved");
            Assert.AreEqual(3, c.Statuses[1].FamilyId);
            Assert.AreEqual(3, c.Statuses[0].TicksRemaining);
            Assert.AreEqual(1, rec.StatusEnded.Count);
            Assert.AreEqual(StatusKind.DefenseUp, rec.StatusEnded[0].kind);
        }

        // ── DoT (§5, S1) ─────────────────────────────────────────────────

        private static (CombatSimulation sim, HeroCombatant a, HeroCombatant t, SkillRecorder rec) DotFixture(float targetHp)
        {
            HeroCombatant a = Unit("a", 0, 0f, attack: 100f);
            HeroCombatant t = Unit("t", 1, 300f, maxHp: targetHp, defense: 1000f, range: 0f);
            Equip(a, Skill(6, Fxs(Fx(SkillEffectType.DoT, power: 0.3f, duration: 4f))));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);
            return (sim, a, t, rec);
        }

        [Test]
        public void Dot_FourSecondsHalfSecond_ExactlyEightHits_DefenseIgnored_RecencyUntouched()
        {
            var (sim, a, t, rec) = DotFixture(100000f);

            Run(sim, rec, 200);

            float perHit = a.Stats.Attack * 0.3f; // runtime, same expression as the executor
            Assert.AreEqual(8, rec.Dots.Count, "4 s / 0.5 s at 30 Hz");
            Assert.AreEqual(16, rec.Dots[0].tick, "first hit IntervalTicks (15) after the tick-1 application");
            Assert.AreEqual(121, rec.Dots[7].tick, "last hit on the expiry tick");
            float hp = 100000f;
            foreach (var d in rec.Dots)
            {
                Assert.AreEqual(perHit, d.damage, "Attack × Power, defense ignored, fixed at application");
                Assert.AreSame(a, d.source);
                hp = System.Math.Max(0f, hp - d.damage);
            }
            Assert.AreEqual(hp, t.CurrentHp);
            Assert.AreEqual(1, rec.StatusEnded.Count);
            Assert.AreEqual(StatusKind.Poison, rec.StatusEnded[0].kind);
            Assert.AreEqual(121, rec.StatusEnded[0].tick);
            Assert.AreEqual(0, t.Statuses.Count);
            Assert.IsNull(t.LastAttackedBy, "DoT never touches LastAttackedBy");
            Assert.AreEqual(0f, t.AttackedRecency);
        }

        [Test]
        public void Dot_Kill_CreditsSource_NoStatusEndedEvent()
        {
            var (sim, a, t, rec) = DotFixture(50f); // 30 per hit → dies on the 2nd hit

            Run(sim, rec, 100);

            Assert.IsFalse(t.IsAlive);
            Assert.AreEqual(2, rec.Dots.Count);
            Assert.AreSame(a, t.LastKilledBy);
            Assert.AreEqual(1, rec.Died.Count);
            Assert.AreEqual(31, rec.Died[0].tick);
            Assert.AreEqual(0, t.Statuses.Count, "cleared on death");
            Assert.AreEqual(0, rec.StatusEnded.Count, "death clears silently (no OnStatusEnded)");
        }

        [Test]
        public void Dot_Refresh_KeepsPhase_TakesMax()
        {
            HeroCombatant c = Unit("c", 1, 0f);
            HeroCombatant s1 = Unit("s1", 0, 0f);
            HeroCombatant s2 = Unit("s2", 0, 0f);
            c.ApplyDot(6, 30f, 120, 15, s1);
            StatusEffect before = c.Statuses[0];
            before.IntervalRemaining = 4;
            c.Statuses[0] = before;

            c.ApplyDot(6, 39f, 60, 15, s2);

            Assert.AreEqual(1, c.Statuses.Count);
            Assert.AreEqual(39f, c.Statuses[0].Value, "damage = max");
            Assert.AreEqual(120, c.Statuses[0].TicksRemaining, "ticks = max");
            Assert.AreEqual(4, c.Statuses[0].IntervalRemaining, "beat not pushed back");
            Assert.AreSame(s1, c.Statuses[0].Source, "source kept");
        }

        [Test]
        public void StatusTicks_SecondsToTicks()
        {
            Assert.AreEqual(120, StatusTicks.FromSeconds(4f, Dt));
            Assert.AreEqual(15, StatusTicks.FromSeconds(0.5f, Dt));
            Assert.AreEqual(90, StatusTicks.FromSeconds(3f, Dt));
            Assert.AreEqual(1, StatusTicks.FromSeconds(0f, Dt), "min 1");
            Assert.AreEqual(1, StatusTicks.FromSeconds(1f, 0f), "degenerate dt");
            Assert.AreEqual(3, StatusTicks.FromSeconds(1.25f, 0.5f), "2.5 rounds away from zero");
        }

        // ── Taunt (§5/§7.1) ──────────────────────────────────────────────

        private static (CombatSimulation sim, HeroCombatant a, HeroCombatant b, HeroCombatant e, SkillRecorder rec) TauntFixture()
        {
            HeroCombatant a = Unit("a", 0, 0f, attack: 1f);                       // taunter
            HeroCombatant b = Unit("b", 0, 250f, attack: 10f);                    // nearer decoy
            HeroCombatant e = Unit("e", 1, 300f, attack: 10f, cooldown: 1f,
                role: new HeroRoleAssignment(PositionBehavior.None, TargetPriority.Nearest, ReactionPattern.None));
            Equip(a, Skill(7, Fxs(Fx(SkillEffectType.Taunt, duration: 3f)), side: SkillTargetSide.Self, radius: 300f,
                center: RadiusCenter.Caster, rule: SkillAutoRule.EnemiesInRadius, autoParam: 1f));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, b, e }, rec, seed: 3);
            return (sim, a, b, e, rec);
        }

        [Test]
        public void Taunt_ForcesTarget_SkipsBehaviorDraw()
        {
            var (sim, a, b, e, rec) = TauntFixture();

            Step(sim, rec);

            Assert.AreSame(a, e.TauntedBy);
            Assert.AreEqual(90, e.TauntTicks);
            Assert.AreSame(a, e.CurrentTarget, "taunted → the taunter (nearest would be b)");

            // RNG accounting: b's basic attack (variance draw) then e's attack on a — no WeightedPick for e.
            CombatRng replay = CombatRng.ForRound(3, 1);
            CombatMath.ComputeAttackResult(b.Stats, e.Stats, ref replay);
            AttackResult expected = CombatMath.ComputeAttackResult(e.Stats, a.Stats, ref replay);
            var eOnA = rec.Resolved.Find(r => ReferenceEquals(r.attacker, e));
            Assert.AreSame(a, eOnA.target);
            Assert.AreEqual(expected.Damage, eOnA.result.Damage, "the taunted decision consumed no RNG");
        }

        [Test]
        public void Taunt_TaunterDeath_ReleasesImmediately()
        {
            var (sim, a, b, e, rec) = TauntFixture();
            Step(sim, rec);
            Assert.AreSame(a, e.CurrentTarget);

            a.ApplyDamage(1e9f);
            e.AttackCooldownRemaining = 0f;
            Step(sim, rec);

            Assert.IsFalse(e.IsTaunted);
            Assert.AreSame(b, e.CurrentTarget, "taunter dead → normal decision again");
        }

        [Test]
        public void Taunt_LastCasterWins_SameCasterKeepsMax()
        {
            HeroCombatant t = Unit("t", 1, 0f);
            HeroCombatant x = Unit("x", 0, 0f);
            HeroCombatant y = Unit("y", 0, 0f);

            t.ApplyTaunt(x, 90);
            t.ApplyTaunt(x, 30);
            Assert.AreSame(x, t.TauntedBy);
            Assert.AreEqual(90, t.TauntTicks, "same caster → max");

            t.ApplyTaunt(y, 30);
            Assert.AreSame(y, t.TauntedBy, "last caster wins");
            Assert.AreEqual(30, t.TauntTicks);
        }

        // ── Area (§6.2) ──────────────────────────────────────────────────

        [Test]
        public void Area_BoundaryInclusive_ProcessOrder()
        {
            HeroCombatant c = Unit("c", 0, 0f, moveSpeed: 100f, range: 1000f);
            HeroCombatant p = Unit("p", 1, 500f, moveSpeed: 20f, range: 0f);          // primary (nearest)
            HeroCombatant q = Unit("q", 1, 650f, moveSpeed: 50f, range: 0f);          // exactly 150 from p
            HeroCombatant r = Unit("r", 1, 500f, 150.5f, moveSpeed: 30f, range: 0f);  // 150.5 from p
            Equip(c, Skill(2, Fxs(Fx(SkillEffectType.Damage, power: 1f)), radius: 150f));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { c, p, q, r }, rec);

            Step(sim, rec);

            Assert.AreSame(p, rec.Casts[0].primary);
            Assert.AreEqual(2, rec.Hits.Count, "q (= radius) in, r (> radius) out");
            Assert.AreSame(q, rec.Hits[0].target, "processing order: q (speed 50) before p (speed 20)");
            Assert.AreSame(p, rec.Hits[1].target);
        }

        [Test]
        public void Area_AllyHealAroundCaster_IncludesSelf_SelfTauntHitsEnemies()
        {
            HeroCombatant h = Unit("h", 0, 0f, maxHp: 1000f, currentHp: 900f, attack: 100f);
            HeroCombatant n = Unit("n", 0, 200f, maxHp: 1000f, currentHp: 500f, range: 0f);
            HeroCombatant far = Unit("o", 0, 400f, maxHp: 1000f, currentHp: 500f, range: 0f);
            HeroCombatant e = Unit("x", 1, 5000f, range: 0f);
            Equip(h, Skill(205, Fxs(Fx(SkillEffectType.Heal, power: 1.2f)), side: SkillTargetSide.Ally, range: 300f,
                radius: 300f, center: RadiusCenter.Caster, rule: SkillAutoRule.AllyHpBelow, autoParam: 80f));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { h, n, far, e }, rec);

            Step(sim, rec);

            // AllyHpBelow picks n or o (50%; HeroId tie-break → "n"), in range → cast; heals allies within 300 of h.
            Assert.AreSame(n, rec.Casts[0].primary);
            Assert.AreEqual(2, rec.Heals.Count);
            Assert.AreSame(h, rec.Heals[0].target, "caster included (Ally side)");
            Assert.AreSame(n, rec.Heals[1].target);
            Assert.AreEqual(500f, far.CurrentHp, "outside the radius");
        }

        // ── Ally approach (§8.4) ─────────────────────────────────────────

        private static (CombatSimulation sim, HeroCombatant h, HeroCombatant b, HeroCombatant e, SkillRecorder rec) ApproachFixture(
            float healerRange = 100f)
        {
            HeroCombatant h = Unit("h", 0, 0f, moveSpeed: 300f, range: healerRange, attack: 100f);
            HeroCombatant b = Unit("b", 0, 700f, maxHp: 1000f, currentHp: 600f, range: 0f);
            HeroCombatant e = Unit("e", 1, -2000f, range: 0f);
            Equip(h, Skill(3, Fxs(Fx(SkillEffectType.Heal, power: 1f)), side: SkillTargetSide.Ally, range: 300f,
                rule: SkillAutoRule.AllyHpBelow, autoParam: 70f));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { h, b, e }, rec);
            return (sim, h, b, e, rec);
        }

        [Test]
        public void Approach_MovesTowardOutOfRangeAlly_CastsOnEnteringRange()
        {
            var (sim, h, b, _, rec) = ApproachFixture();

            Step(sim, rec);
            Assert.AreSame(b, h.SkillApproachTarget);
            SimVec2 expected = SimVec2.MoveTowards(new SimVec2(0f, 0f), b.Position, h.Stats.MoveSpeed * Dt);
            Assert.AreEqual(expected.X, h.Position.X, "approach replaces the role movement (enemy is the other way)");

            int guard = 0;
            while (rec.Heals.Count == 0 && guard++ < 100) Step(sim, rec);
            Assert.AreEqual(1, rec.Heals.Count);
            float castDist = SimVec2.Distance(rec.Casts[0].casterPos, b.Position);
            Assert.LessOrEqual(castDist, 300f, "cast only once in range");
            Assert.Greater(castDist, 300f - 300f * Dt - 1e-3f, "cast on the first tick in range");
        }

        [Test]
        public void Approach_StopsWhenTargetNoLongerNeedsIt()
        {
            var (sim, h, b, _, rec) = ApproachFixture();
            Step(sim, rec);
            Assert.AreSame(b, h.SkillApproachTarget);

            b.CurrentHp = b.Stats.MaxHp; // healed by someone else
            Step(sim, rec);

            Assert.IsNull(h.SkillApproachTarget);
        }

        [Test]
        public void Approach_NotWhileTaunted()
        {
            var (sim, h, _, e, rec) = ApproachFixture();
            h.ApplyTaunt(e, 1000);

            Step(sim, rec);

            Assert.IsNull(h.SkillApproachTarget);
            Assert.Less(h.Position.X, 0f, "moves toward the taunter instead");
        }

        [Test]
        public void Approach_BasicAttackContinues()
        {
            var (sim, h, b, _, rec) = ApproachFixture(healerRange: 5000f);

            Step(sim, rec);

            Assert.AreSame(b, h.SkillApproachTarget);
            Assert.AreEqual(1, rec.Started.Count, "engaged enemy in basic range + canAct → attacks while approaching");
        }

        [Test]
        public void Approach_TwoAllySkillsOutOfRange_GeneticTargetWins_InRangeSlotBlocksApproach()
        {
            HeroCombatant h = Unit("h", 0, 0f, moveSpeed: 300f, range: 100f, attack: 100f);
            HeroCombatant x = Unit("x", 0, 700f, maxHp: 1000f, currentHp: 600f, range: 0f);
            HeroCombatant y = Unit("y", 0, -700f, maxHp: 1000f, currentHp: 750f, range: 0f);
            HeroCombatant e = Unit("z", 1, 0f, -3000f, range: 0f);
            Equip(h,
                Skill(3, Fxs(Fx(SkillEffectType.Heal, power: 1f)), side: SkillTargetSide.Ally, range: 300f,
                    rule: SkillAutoRule.AllyHpBelow, autoParam: 70f),
                Skill(4, Fxs(Fx(SkillEffectType.Shield, power: 1f, duration: 5f)), side: SkillTargetSide.Ally, range: 300f,
                    rule: SkillAutoRule.AllyRecentlyAttacked));
            var units = new List<HeroCombatant> { h, x, y, e };
            CombatSimulation sim = Sim(units);
            y.LastAttackedBy = e;
            y.AttackedRecency = 100f;

            sim.Tick();
            Assert.AreSame(x, h.SkillApproachTarget, "both out of range → the genetic slot's target");

            // Class target now in range but the hero can't act: castable exists → wait, no approach.
            y.Position = new SimVec2(h.Position.X - 200f, 0f);
            h.AttackCooldownRemaining = 5f;
            sim.Tick();
            Assert.IsNull(h.SkillApproachTarget);
        }

        // ── Projectile skills (§6.4) ─────────────────────────────────────

        private static SkillDef ProjectileSkill(float radius = 0f, params SkillEffectDef[] effects) =>
            Skill(2, effects.Length > 0 ? effects : Fxs(Fx(SkillEffectType.Damage, power: 1f)),
                delivery: SkillDelivery.Projectile, range: 1000f, projectileSpeed: 1000f, radius: radius);

        [Test]
        public void Projectile_AppliesAtImpactTick_RolledAtImpact()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 310f, range: 0f);
            Equip(a, ProjectileSkill());
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec, seed: 21);
            int flightTicks = CombatSimulation.ComputeFlightTicks(310f, 1000f, Dt);
            Assert.AreEqual(10, flightTicks);

            Step(sim, rec);
            Assert.AreEqual(flightTicks * Dt, rec.Casts[0].flight);
            Assert.AreEqual(1, sim.InFlightCount);
            Assert.AreEqual(0, rec.Hits.Count);

            Run(sim, rec, flightTicks - 1);
            Assert.AreEqual(0, rec.Hits.Count, "nothing before the impact tick");
            Assert.AreEqual(100000f, t.CurrentHp);

            Step(sim, rec); // impact
            Assert.AreEqual(1 + flightTicks, rec.Detonations[0].tick);
            Assert.AreEqual(1, rec.Hits.Count);
            Assert.AreEqual(1 + flightTicks, rec.Hits[0].tick);
            Assert.AreEqual(0, sim.InFlightCount);

            CombatRng replay = CombatRng.ForRound(21, 1);
            AttackResult expected = CombatMath.ComputeSkillDamage(a.Stats, t.Stats, 1f, ref replay);
            Assert.AreEqual(expected.Damage, rec.Hits[0].result.Damage);
        }

        [Test]
        public void Projectile_PrimaryDiesInFlight_AreaDetonatesAtDeathSpot()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 310f, range: 0f);
            HeroCombatant n = Unit("n", 1, 310f, 100f, range: 0f);
            Equip(a, ProjectileSkill(radius: 150f));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t, n }, rec);

            Step(sim, rec);
            t.ApplyDamage(1e9f); // dies while the fireball flies
            Run(sim, rec, 12);

            Assert.AreEqual(1, rec.Detonations.Count, "always detonates on arrival");
            Assert.AreEqual(310f, rec.Detonations[0].center.X);
            Assert.AreEqual(0f, rec.Detonations[0].center.Y);
            Assert.AreEqual(1, rec.Hits.Count, "only the living neighbour");
            Assert.AreSame(n, rec.Hits[0].target);
        }

        [Test]
        public void Projectile_SingleTargetPrimaryDead_DetonatesWithoutEffect()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 310f, range: 0f);
            HeroCombatant z = Unit("z", 1, 5000f, range: 0f);
            Equip(a, ProjectileSkill());
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t, z }, rec);

            Step(sim, rec);
            t.ApplyDamage(1e9f);
            Run(sim, rec, 12);

            Assert.AreEqual(1, rec.Detonations.Count);
            Assert.AreEqual(0, rec.Hits.Count);
            Assert.AreEqual(100000f, z.CurrentHp);
        }

        [Test]
        public void Projectile_CasterDeadAtImpact_TargetPartsApply_CasterPartsSkipped()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant ally = Unit("b", 0, -5000f, range: 0f);
            HeroCombatant t = Unit("t", 1, 310f, range: 0f);
            Equip(a, ProjectileSkill(0f, Fx(SkillEffectType.Damage, power: 1f),
                Fx(SkillEffectType.StatMod, EffectScope.Caster, duration: 5f, stat: StatKind.MoveSpeed, mul: 1.5f)));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, ally, t }, rec);

            Step(sim, rec);
            a.ApplyDamage(1e9f);
            Run(sim, rec, 12);

            Assert.AreEqual(1, rec.Hits.Count, "the hit still lands from a dead caster");
            Assert.Less(t.CurrentHp, 100000f);
            Assert.AreEqual(0, a.Statuses.Count, "caster part skipped");
        }

        // ── OnDamageTaken — actual HP lost / absorbed (MED-1) ───────────

        private static (CombatSimulation sim, HeroCombatant a, HeroCombatant t, SkillRecorder rec) ShieldedTarget(
            float shield, bool withSkill = true)
        {
            HeroCombatant a = Unit("a", 0, 0f, attack: 100f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            if (withSkill) Equip(a, DamageSkill());
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);
            t.ApplyShield(shield, 1000); // after the ctor reset
            return (sim, a, t, rec);
        }

        [Test]
        public void DamageTaken_SkillHit_PartialShield_HpLostPlusAbsorbedIsRaw_FiresBeforeHit()
        {
            var (sim, _, t, rec) = ShieldedTarget(10f);

            Step(sim, rec);

            float raw = rec.Hits[0].result.Damage;
            Assert.AreEqual(1, rec.DamageTaken.Count);
            Assert.AreSame(t, rec.DamageTaken[0].target);
            Assert.AreEqual(10f, rec.DamageTaken[0].absorbed);
            // hpLost = HP before − HP after; at the fixture's large MaxHp the float spacing is ~0.008,
            // so the sum can differ from raw by a few thousandths — tolerance 1e-2, not 1e-3.
            Assert.AreEqual(raw, rec.DamageTaken[0].hpLost + rec.DamageTaken[0].absorbed, 1e-2f);
            Assert.AreEqual(t.Stats.MaxHp - t.CurrentHp, rec.DamageTaken[0].hpLost, 1e-3f);
            Assert.AreEqual(raw, rec.Hits[0].result.Damage, "OnSkillHit keeps the raw damage");
            CollectionAssert.AreEqual(new[] { "Taken", "Hit" }, rec.Sequence);
        }

        [Test]
        public void DamageTaken_FullAbsorb_HpLostZero()
        {
            var (sim, _, t, rec) = ShieldedTarget(1000f);

            Step(sim, rec);

            Assert.AreEqual(0f, rec.DamageTaken[0].hpLost);
            Assert.AreEqual(rec.Hits[0].result.Damage, rec.DamageTaken[0].absorbed, 1e-3f);
            Assert.AreEqual(t.Stats.MaxHp, t.CurrentHp);
        }

        [Test]
        public void DamageTaken_BasicAttack_FiresBeforeResolved()
        {
            var (sim, _, _, rec) = ShieldedTarget(5f, withSkill: false);

            Step(sim, rec);

            Assert.AreEqual(1, rec.DamageTaken.Count);
            Assert.AreEqual(5f, rec.DamageTaken[0].absorbed);
            Assert.AreEqual(rec.Resolved[0].result.Damage, rec.DamageTaken[0].hpLost + rec.DamageTaken[0].absorbed, 1e-2f); // float spacing at large HP
            CollectionAssert.AreEqual(new[] { "Taken", "Resolved" }, rec.Sequence);
        }

        [Test]
        public void DamageTaken_DotTicks_EachBeforeItsDot()
        {
            var (sim, _, _, rec) = DotFixture(100000f);

            Run(sim, rec, 200);

            Assert.AreEqual(8, rec.DamageTaken.Count);
            Assert.AreEqual(16, rec.Sequence.Count);
            for (int i = 0; i < rec.Sequence.Count; i += 2)
            {
                Assert.AreEqual("Taken", rec.Sequence[i]);
                Assert.AreEqual("Dot", rec.Sequence[i + 1]);
            }
        }

        [Test]
        public void DamageTaken_Kill_BeforeHitAndDeath_EvadeHasNone()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 300f, maxHp: 50f, range: 0f);
            HeroCombatant z = Unit("z", 1, 5000f, range: 0f);
            Equip(a, DamageSkill(power: 10f));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t, z }, rec);

            Step(sim, rec);
            CollectionAssert.AreEqual(new[] { "Taken", "Hit", "Died" }, rec.Sequence);
            Assert.AreEqual(50f, rec.DamageTaken[0].hpLost, "HP floors at 0 — overkill not counted as HP lost");

            HeroCombatant b = Unit("b", 0, 0f);
            HeroCombatant dodger = Unit("d", 1, 300f, evade: 100f, range: 0f);
            Equip(b, DamageSkill());
            var rec2 = new SkillRecorder();
            CombatSimulation sim2 = Sim(new List<HeroCombatant> { b, dodger }, rec2);
            Step(sim2, rec2);
            Assert.AreEqual(1, rec2.Hits.Count);
            Assert.AreEqual(0, rec2.DamageTaken.Count, "evade = nothing applied");
        }

        // ── Early status endings (MED-2 / MED-4 / LOW-4) ────────────────

        [Test]
        public void Taunt_TaunterDeath_EndsInStatusStep_WithEventAndRedecide()
        {
            var (sim, a, _, e, rec) = TauntFixture();
            Step(sim, rec);
            Assert.AreSame(a, e.TauntedBy);

            e.RedecideBehavior = false;
            e.AttackCooldownRemaining = 100f; // e doesn't act on tick 2 → only ①b can set the flag
            a.ApplyDamage(1e9f);
            Step(sim, rec);

            Assert.AreEqual(0, e.TauntTicks);
            Assert.IsNull(e.TauntedBy);
            Assert.IsTrue(e.RedecideBehavior, "re-draw the behavior target next beat");
            Assert.AreEqual(1, rec.StatusEnded.Count);
            Assert.AreSame(e, rec.StatusEnded[0].target);
            Assert.AreEqual(StatusKind.Taunt, rec.StatusEnded[0].kind);
            Assert.AreEqual(2, rec.StatusEnded[0].tick);
        }

        [Test]
        public void Taunt_Expiry_SetsRedecide()
        {
            HeroCombatant x = Unit("x", 0, 0f, range: 0f);
            HeroCombatant c = Unit("c", 1, 500f, range: 0f);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { x, c }, rec);
            c.ApplyTaunt(x, 2);
            c.RedecideBehavior = false;
            c.AttackCooldownRemaining = 100f;

            Run(sim, rec, 2);

            Assert.AreEqual(0, c.TauntTicks);
            Assert.IsNull(c.TauntedBy);
            Assert.IsTrue(c.RedecideBehavior);
            Assert.AreEqual(1, rec.StatusEnded.Count);
            Assert.AreEqual(2, rec.StatusEnded[0].tick);
        }

        [Test]
        public void Shield_DrainedByDamage_EndsNextStatusStep()
        {
            HeroCombatant c = Unit("c", 0, 0f, range: 0f);
            HeroCombatant d = Unit("d", 0, 100f, range: 0f);
            HeroCombatant e = Unit("e", 1, 500f, range: 0f);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { c, d, e }, rec);
            c.ApplyShield(50f, 100);
            d.ApplyShield(50f, 100);
            c.ApplyDamage(60f); // drained
            d.ApplyDamage(20f); // 30 left

            Step(sim, rec);

            Assert.AreEqual(0, c.ShieldTicks, "drained shield ends");
            Assert.AreEqual(0f, c.ShieldHp);
            Assert.AreEqual(1, rec.StatusEnded.Count);
            Assert.AreSame(c, rec.StatusEnded[0].target);
            Assert.AreEqual(StatusKind.Shield, rec.StatusEnded[0].kind);
            Assert.AreEqual(99, d.ShieldTicks, "a partly used shield keeps running");
            Assert.AreEqual(30f, d.ShieldHp);
        }

        // ── Observer inventory (§9.2) ────────────────────────────────────

        [Test]
        public void Observer_StatusAppliedFiresOnRefresh()
        {
            HeroCombatant a = Unit("a", 0, 0f, cooldown: 1f);
            HeroCombatant e = Unit("e", 1, 300f, range: 0f);
            Equip(a, Skill(5, Fxs(Fx(SkillEffectType.StatMod, EffectScope.Caster, duration: 10f, stat: StatKind.MoveSpeed, mul: 1.4f)),
                side: SkillTargetSide.Self, cooldown: 1f, rule: SkillAutoRule.HasTarget));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e }, rec);

            Run(sim, rec, 100);

            Assert.GreaterOrEqual(rec.StatusApplied.Count, 2);
            Assert.AreEqual(rec.Casts.Count, rec.StatusApplied.Count, "one application event per cast, refreshes included");
            Assert.AreEqual(StatusKind.Haste, rec.StatusApplied[0].kind);
            Assert.AreEqual(1, a.Statuses.Count, "refreshed, not stacked");
            Assert.AreEqual(0, rec.StatusEnded.Count, "kept alive by refreshes");
        }

        [Test]
        public void StatusKindOf_MapsByMeaning()
        {
            Assert.AreEqual(StatusKind.Haste, SkillExecutorKind(StatKind.MoveSpeed, 1.4f));
            Assert.AreEqual(StatusKind.Slow, SkillExecutorKind(StatKind.MoveSpeed, 0.6f));
            Assert.AreEqual(StatusKind.Haste, SkillExecutorKind(StatKind.AttackCooldown, 0.7f), "faster attacks");
            Assert.AreEqual(StatusKind.DefenseUp, SkillExecutorKind(StatKind.Defense, 1.5f));
            Assert.AreEqual(StatusKind.DefenseDown, SkillExecutorKind(StatKind.Defense, 0.7f));
        }

        // SkillExecutor is internal to the Combat assembly — observe the mapping through a real application.
        private static StatusKind SkillExecutorKind(StatKind stat, float mul)
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            Equip(a, Skill(9, Fxs(Fx(SkillEffectType.StatMod, duration: 1f, stat: stat, mul: mul))));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);
            Step(sim, rec);
            return rec.StatusApplied[0].kind;
        }
    }
}
