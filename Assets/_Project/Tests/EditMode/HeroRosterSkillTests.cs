using System.Collections.Generic;
using System.Linq;
using FantasyManager.Combat;
using FantasyManager.Data;
using NUnit.Framework;
using UnityEngine;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// hero-roster spec §3.6 (R2) — the nine new genetic skills (9·11·12·14~19), S4 (HasHeal = Heal on Target only),
    /// S5 (LifeSteal) and the data rules (validator + enhanced numeric rule). Static, role-less fixtures
    /// (SkillTestSupport); skills come from the shipped-row fixture, so the numbers are the shipped ones.
    /// </summary>
    public class HeroRosterSkillTests
    {
        private static SkillDef Def(int id) => ShippedCatalog().Find(id);

        private static int Applied(SkillRecorder rec, HeroCombatant t, StatusKind kind) =>
            rec.StatusApplied.Count(x => ReferenceEquals(x.target, t) && x.kind == kind);

        // ── Per-skill coverage ───────────────────────────────────────────

        [Test]
        public void Skill9_BattleCry_BuffsEveryAllyInRadius_IncludingCaster_NotOutside()
        {
            HeroCombatant a = Unit("a", 0, 0f, range: 0f);
            HeroCombatant near = Unit("b", 0, 200f, range: 0f);
            HeroCombatant far = Unit("c", 0, 400f, range: 0f);   // outside 300
            HeroCombatant e = Unit("e", 1, 900f, range: 0f);
            Equip(a, Def(9));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, near, far, e }, rec);

            Step(sim, rec);

            Assert.AreEqual(1, rec.Casts.Count);
            foreach (HeroCombatant h in new[] { a, near })
            {
                Assert.AreEqual(1, Applied(rec, h, StatusKind.Haste), h.HeroId + " attack-speed up");
                Assert.AreEqual(1, Applied(rec, h, StatusKind.DefenseUp), h.HeroId + " defense up");
            }
            Assert.AreEqual(0, rec.StatusApplied.Count(x => ReferenceEquals(x.target, far)));
            Assert.AreEqual(0, rec.StatusApplied.Count(x => ReferenceEquals(x.target, e)));
        }

        [Test]
        public void Skill11_SmokeScreen_SlowsEnemiesInRadius_AndHastesSelf()
        {
            HeroCombatant a = Unit("a", 0, 0f, range: 0f);
            HeroCombatant e1 = Unit("e1", 1, 100f, range: 0f);
            HeroCombatant e2 = Unit("e2", 1, 400f, range: 0f);   // outside 250
            Equip(a, Def(11));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, e1, e2 }, rec);

            Step(sim, rec);

            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreEqual(1, Applied(rec, e1, StatusKind.Slow));
            Assert.AreEqual(0, rec.StatusApplied.Count(x => ReferenceEquals(x.target, e2)));
            Assert.AreEqual(1, Applied(rec, a, StatusKind.Haste), "MoveSpeed x1.3 on the caster");
            Assert.AreEqual(0, Applied(rec, a, StatusKind.Slow), "the slow part does not hit the caster");
        }

        [Test]
        public void Skill12_Snipe_RangeIs1100_AndBonusPowerBelowHalfHp()
        {
            SkillDef snipe = Def(12);
            HeroCombatant a = Unit("a", 0, 0f, range: 500f);
            HeroCombatant at1000 = Unit("t", 1, 1000f);
            HeroCombatant at1200 = Unit("u", 1, 1200f);

            Assert.IsTrue(SkillTargeting.InSkillRange(a, snipe, at1000), "1000 > attack range 500 but <= 1100");
            Assert.IsFalse(SkillTargeting.InSkillRange(a, snipe, at1200));

            HeroCombatant half = Unit("h", 1, 0f, maxHp: 1000f, currentHp: 500f);
            HeroCombatant low = Unit("l", 1, 0f, maxHp: 1000f, currentHp: 499f);
            Assert.AreEqual(2.0f, snipe.Effects[0].PowerAgainst(half), 1e-5f, "50% is not below 50");
            Assert.AreEqual(2.6f, snipe.Effects[0].PowerAgainst(low), 1e-5f);
            Assert.AreEqual(3.38f, Def(112).Effects[0].PowerAgainst(low), 1e-5f);
        }

        [Test]
        public void Skill14_PoisonArrowRain_PoisonsEnemiesAroundTheImpact()
        {
            var (rec, enemies) = ProjectileAoe(Def(14), 0f, 100f, 500f);

            Assert.IsTrue(enemies[0].Statuses.Exists(s => s.Type == SkillEffectType.DoT), "primary");
            Assert.IsTrue(enemies[1].Statuses.Exists(s => s.Type == SkillEffectType.DoT), "within 200");
            Assert.IsFalse(enemies[2].Statuses.Exists(s => s.Type == SkillEffectType.DoT), "outside 200");
            Assert.AreEqual(1, rec.Detonations.Count);
        }

        [Test]
        public void Skill15_FlameStorm_DamagesEveryoneWithin250OfTheImpact()
        {
            var (rec, enemies) = ProjectileAoe(Def(15), 0f, 200f, 400f);

            var hit = rec.Hits.Select(h => h.target).ToList();
            Assert.IsTrue(hit.Contains(enemies[0]));
            Assert.IsTrue(hit.Contains(enemies[1]));
            Assert.IsFalse(hit.Contains(enemies[2]));
        }

        [Test]
        public void Skill16_ManaWeaken_DamagesAndLowersDefenseWithin150()
        {
            var (rec, enemies) = ProjectileAoe(Def(16), 0f, 100f, 300f);

            var hit = rec.Hits.Select(h => h.target).ToList();
            Assert.IsTrue(hit.Contains(enemies[0]));
            Assert.IsTrue(hit.Contains(enemies[1]));
            Assert.IsFalse(hit.Contains(enemies[2]));
            Assert.AreEqual(1, Applied(rec, enemies[0], StatusKind.DefenseDown));
            Assert.AreEqual(1, Applied(rec, enemies[1], StatusKind.DefenseDown));
            Assert.AreEqual(0, Applied(rec, enemies[2], StatusKind.DefenseDown));
        }

        // Caster a at 0; enemies at (310, ys[i]); the first one (y = ys[0]) is the nearest = the primary.
        private static (SkillRecorder rec, List<HeroCombatant> enemies) ProjectileAoe(SkillDef def, params float[] ys)
        {
            HeroCombatant a = Unit("a", 0, 0f, maxHp: 10000f);
            var enemies = new List<HeroCombatant>();
            var all = new List<HeroCombatant> { a };
            for (int i = 0; i < ys.Length; i++)
            {
                HeroCombatant e = Unit("e" + i, 1, 310f, ys[i], maxHp: 10000f, range: 0f);
                enemies.Add(e);
                all.Add(e);
            }
            Equip(a, def);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(all, rec);
            Run(sim, rec, 15);
            Assert.AreEqual(1, rec.Casts.Count, "cast once");
            return (rec, enemies);
        }

        [Test]
        public void Skill18_BlessedPrayer_TargetsTheRecentlyAttackedAlly()
        {
            HeroCombatant a = Unit("a", 0, 0f, range: 0f);
            HeroCombatant hurt = Unit("b", 0, 100f, range: 0f);
            HeroCombatant other = Unit("c", 0, 150f, range: 0f);
            HeroCombatant e = Unit("e", 1, 5000f, range: 0f);
            Equip(a, Def(18));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, hurt, other, e }, rec);
            hurt.AttackedRecency = 5f; // after the ctor reset

            Step(sim, rec);

            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreSame(hurt, rec.Casts[0].primary);
            Assert.AreEqual(1, Applied(rec, hurt, StatusKind.Haste), "AttackCooldown x0.75");
            Assert.AreEqual(1, Applied(rec, hurt, StatusKind.DefenseUp));
            Assert.AreEqual(0, rec.StatusApplied.Count(x => ReferenceEquals(x.target, other)));
        }

        [Test]
        public void Skill19_Sanctuary_Range250_ApproachesThenHealsAlliesInRadius()
        {
            SkillDef def = Def(19);
            Assert.AreEqual(250f, def.Range);

            HeroCombatant a = Unit("a", 0, 0f, moveSpeed: 200f, range: 0f);
            HeroCombatant hurt = Unit("b", 0, 600f, maxHp: 10000f, currentHp: 4000f, range: 0f); // lowest ratio → the primary
            HeroCombatant farHurt = Unit("c", 0, -1500f, maxHp: 10000f, currentHp: 5000f, range: 0f); // outside radius
            HeroCombatant e = Unit("e", 1, 5000f, 3000f, range: 0f);
            Equip(a, def);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, hurt, farHurt, e }, rec);

            int guard = 0;
            while (rec.Casts.Count == 0 && guard++ < 300) Step(sim, rec);

            Assert.AreEqual(1, rec.Casts.Count, "cast after approaching");
            Assert.AreSame(hurt, rec.Casts[0].primary);
            var casterPos = rec.Casts[0].casterPos;
            Assert.LessOrEqual(SimVec2.Distance(casterPos, hurt.Position), 250f + 1e-3f, "cast from within range 250");
            Assert.IsTrue(rec.Heals.Any(h => ReferenceEquals(h.target, hurt)), "primary healed");
            Assert.IsFalse(rec.Heals.Any(h => ReferenceEquals(h.target, farHurt)), "outside the caster-centred radius");
            Assert.AreEqual(1, Applied(rec, hurt, StatusKind.DefenseUp));
        }

        // ── S4 — HasHeal ─────────────────────────────────────────────────

        [Test]
        public void S4_HasHeal_OnlyForHealOnTarget()
        {
            Assert.IsTrue(Def(3).HasHeal);
            Assert.IsTrue(Def(103).HasHeal);
            Assert.IsTrue(Def(205).HasHeal);
            Assert.IsTrue(Def(19).HasHeal, "Heal on Target");
            Assert.IsFalse(Def(17).HasHeal, "LifeSteal is not Heal");

            SkillDef selfHealAttack = Skill(900, Fxs(Fx(SkillEffectType.Damage, power: 1f),
                Fx(SkillEffectType.Heal, EffectScope.Caster, power: 1f)));
            Assert.IsFalse(selfHealAttack.HasHeal);
        }

        [Test]
        public void S4_EnemyAttackWithSelfHeal_StillPicksAFullHpEnemy()
        {
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            Equip(a, Skill(900, Fxs(Fx(SkillEffectType.Damage, power: 1f), Fx(SkillEffectType.Heal, EffectScope.Caster, power: 1f))));
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, rec);

            Step(sim, rec);

            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreSame(t, rec.Casts[0].primary);
        }

        // Tactic-slot Ally selectors (LowestHP / Nearest) have no HP threshold of their own, so with everyone at full
        // HP only the HasHeal filter can stop a heal skill.
        [TestCase(TargetSelector.LowestHP)]
        [TestCase(TargetSelector.Nearest)]
        public void S4_Heal3_ViaTacticSlot_DoesNotPickFullHpAllies(TargetSelector selector)
        {
            HeroCombatant a = Unit("a", 0, 0f, range: 0f,
                slots: new[] { SkillSlot(0, ActionCategory.GeneticSkill, selector) });
            HeroCombatant b = Unit("b", 0, 100f, range: 0f);
            HeroCombatant e = Unit("e", 1, 5000f, range: 0f);
            Equip(a, Def(3));
            Assert.IsFalse(a.Skills[0].AutoEnabled, "driven by the tactic slot");
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, b, e }, rec);

            Run(sim, rec, 5);

            Assert.AreEqual(0, rec.Casts.Count);
        }

        [TestCase(TargetSelector.LowestHP)]
        [TestCase(TargetSelector.Nearest)]
        public void S4_SelfScopeHealSkill_ViaTacticSlot_IgnoresTheFullHpFilter(TargetSelector selector)
        {
            HeroCombatant a = Unit("a", 0, 0f, range: 0f,
                slots: new[] { SkillSlot(0, ActionCategory.GeneticSkill, selector) });
            HeroCombatant b = Unit("b", 0, 100f, range: 0f);
            HeroCombatant e = Unit("e", 1, 5000f, range: 0f);
            Equip(a, Skill(901, Fxs(Fx(SkillEffectType.Heal, EffectScope.Caster, power: 1f)),
                side: SkillTargetSide.Ally, range: 600f, rule: SkillAutoRule.AllyHpBelow, autoParam: 80f));
            Assert.IsFalse(a.Skills[0].Def.HasHeal);
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, b, e }, rec);

            Step(sim, rec);

            Assert.AreEqual(1, rec.Casts.Count, "no filter: a full-HP ally is a valid pick");
        }

        // ── S5 — LifeSteal ───────────────────────────────────────────────

        private static (CombatSimulation sim, SkillRecorder rec, HeroCombatant a, HeroCombatant t) LifeStealRig(
            float targetHp = -1f, float targetEvade = 0f, float casterHp = 5000f, bool farEnemy = false)
        {
            HeroCombatant a = Unit("a", 0, 0f, maxHp: 10000f, currentHp: casterHp, attack: 100f);
            HeroCombatant ally = Unit("b", 0, -5000f, range: 0f);
            HeroCombatant t = Unit("t", 1, 310f, maxHp: 10000f, currentHp: targetHp, evade: targetEvade, range: 0f);
            var all = new List<HeroCombatant> { a, ally, t };
            if (farEnemy) all.Add(Unit("z", 1, 5000f, range: 0f)); // keeps the round alive when t dies
            Equip(a, Def(17));
            var rec = new SkillRecorder();
            var sim = Sim(all, rec);
            return (sim, rec, a, t);
        }

        // hero-roster S10: the LifeSteal heal goes through the received-heal path (deck-leader §7.5).
        private static (HeroCombatant a, HeroCombatant t, LeaderRecorder rec) LifeStealWithLeader(float casterHp, bool leader)
        {
            HeroCombatant a = Unit("a", 0, 0f, maxHp: 10000f, currentHp: casterHp, attack: 100f);
            HeroCombatant ally = Unit("b", 0, -5000f, range: 0f);
            HeroCombatant t = Unit("t", 1, 310f, maxHp: 10000f, range: 0f);
            HeroCombatant z = Unit("z", 1, 5000f, range: 0f);
            Equip(a, Def(17));
            if (leader) a.LeaderTrait = LeaderTestSupport.Def(LeaderEffectType.HealReceivedUp, 0.2f);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderTestSupport.LeaderSim(new List<HeroCombatant> { a, ally, t, z },
                LeaderTestSupport.LeaderOnly("a"), TeamTactics.None, rec);
            for (int i = 0; i < 15; i++) sim.Tick();
            return (a, t, rec);
        }

        [Test]
        public void LifeSteal_WithHealReceivedUpLeader_BoostsTheHeal()
        {
            var plain = LifeStealWithLeader(5000f, leader: false);
            var boosted = LifeStealWithLeader(5000f, leader: true);

            float plainHeal = plain.a.CurrentHp - 5000f;
            Assert.Greater(plainHeal, 0f);
            float lost = plain.t.Stats.MaxHp - plain.t.CurrentHp;
            Assert.AreEqual(lost * 0.7f, plainHeal, 0.05f, "no leader = plain lost x 0.7");
            Assert.AreEqual(plainHeal * 1.2f, boosted.a.CurrentHp - 5000f, 0.1f, "x (1 + P1)");
            Assert.AreEqual(1, boosted.rec.Heals.Count);
            Assert.AreEqual(boosted.a.CurrentHp - 5000f, boosted.rec.Heals[0].amount, 1e-3f, "OnHealed reports the boosted heal");
        }

        [Test]
        public void LifeSteal_WithHealReceivedUpLeader_CappedAtMaxHp()
        {
            var boosted = LifeStealWithLeader(9990f, leader: true);

            Assert.AreEqual(10000f, boosted.a.CurrentHp);
            Assert.AreEqual(10f, boosted.rec.Heals[0].amount, 1e-3f);
        }

        [Test]
        public void LifeSteal_NoLeader_IsBitIdenticalToTheLegacySim()
        {
            var viaLeaderSim = LifeStealWithLeader(5000f, leader: false);
            var (sim, rec, a, _) = LifeStealRig(farEnemy: true);
            Run(sim, rec, 15);

            Assert.AreEqual(a.CurrentHp, viaLeaderSim.a.CurrentHp, "same seed/fixture — exact equality");
        }

        [Test]
        public void LifeSteal_Hit_HealsHpActuallyLostTimesPower_AndFiresOnHealed()
        {
            var (sim, rec, a, _) = LifeStealRig();

            Run(sim, rec, 15);

            Assert.AreEqual(1, rec.Hits.Count);
            float lost = rec.DamageTaken[0].hpLost;
            Assert.Greater(lost, 0f);
            Assert.AreEqual(1, rec.Heals.Count);
            Assert.AreSame(a, rec.Heals[0].caster);
            Assert.AreSame(a, rec.Heals[0].target);
            Assert.AreEqual(lost * 0.7f, rec.Heals[0].amount, 0.05f);
            Assert.AreEqual(5000f + rec.Heals[0].amount, a.CurrentHp, 0.05f);
        }

        [Test]
        public void LifeSteal_Evaded_NoHeal_NoOnHealed()
        {
            var (sim, rec, a, _) = LifeStealRig(targetEvade: 100f);

            Run(sim, rec, 15);

            Assert.AreEqual(1, rec.Hits.Count);
            Assert.IsTrue(rec.Hits[0].result.Evaded);
            Assert.AreEqual(0, rec.Heals.Count);
            Assert.AreEqual(5000f, a.CurrentHp);
        }

        [Test]
        public void LifeSteal_ShieldAbsorbsEverything_NoHeal()
        {
            var (sim, rec, a, t) = LifeStealRig();
            t.ApplyShield(1e9f, 1000); // after the ctor reset

            Run(sim, rec, 15);

            Assert.AreEqual(1, rec.Hits.Count);
            Assert.AreEqual(0, rec.Heals.Count);
            Assert.AreEqual(5000f, a.CurrentHp);
        }

        [Test]
        public void LifeSteal_Kill_CountsOnlyTheRemainingHp()
        {
            var (sim, rec, a, t) = LifeStealRig(targetHp: 10f);

            Run(sim, rec, 15);

            Assert.IsFalse(t.IsAlive);
            Assert.AreEqual(1, rec.Heals.Count);
            Assert.AreEqual(10f * 0.7f, rec.Heals[0].amount, 1e-3f, "overkill excluded");
            Assert.AreEqual(5007f, a.CurrentHp, 1e-2f);
        }

        [Test]
        public void LifeSteal_PrimaryDiesBeforeImpact_NoHeal()
        {
            var (sim, rec, a, t) = LifeStealRig(farEnemy: true); // a far second enemy keeps the round running

            Step(sim, rec);
            Assert.AreEqual(1, rec.Casts.Count, "launched at t");
            t.ApplyDamage(1e9f);
            Run(sim, rec, 14);

            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreEqual(1, rec.Detonations.Count, "the projectile still arrives");
            Assert.AreEqual(0, rec.Hits.Count);
            Assert.AreEqual(0, rec.Heals.Count);
            Assert.AreEqual(5000f, a.CurrentHp);
        }

        [Test]
        public void LifeSteal_CasterDeadAfterLaunch_HitLands_NoHeal()
        {
            var (sim, rec, a, t) = LifeStealRig();

            Step(sim, rec);
            a.ApplyDamage(1e9f);
            Run(sim, rec, 14);

            Assert.AreEqual(1, rec.Hits.Count, "the hit still lands");
            Assert.Less(t.CurrentHp, 10000f);
            Assert.AreEqual(0, rec.Heals.Count);
        }

        [Test]
        public void LifeSteal_FullHpEnemyAndFullHpCaster_StillCasts()
        {
            var (sim, rec, _, t) = LifeStealRig(casterHp: 10000f);

            Step(sim, rec);

            Assert.AreEqual(1, rec.Casts.Count);
            Assert.AreSame(t, rec.Casts[0].primary);
        }

        // ── Data ─────────────────────────────────────────────────────────

        private static SkillData Copy(SkillData r) => JsonUtility.FromJson<SkillData>(JsonUtility.ToJson(r));

        private static List<DataIssue> Validate(List<SkillData> rows) => SkillDataValidator.Validate(rows, null, null);

        [Test]
        public void Validator_ShippedRowsWithLifeSteal_HaveNoErrors()
        {
            List<DataIssue> issues = Validate(ShippedRows().ToList());
            Assert.AreEqual(0, issues.Count(i => i.IsError), string.Join("\n", issues.Select(i => i.Message)));
        }

        [Test]
        public void Validator_LifeStealRules()
        {
            List<SkillData> rows = ShippedRows().ToList();
            SkillData scope = Copy(rows.First(r => r.Id == 17));
            scope.Id = 150; scope.BaseSkillId = 50;       // keep Id out of the real ones; BaseSkillId error is separate
            scope.E2_Scope = "Target";
            SkillData power = Copy(rows.First(r => r.Id == 17));
            power.Id = 151; power.BaseSkillId = 51;
            power.E2_Power = 0f;
            SkillData noDamage = Copy(rows.First(r => r.Id == 17));
            noDamage.Id = 152; noDamage.BaseSkillId = 52;
            noDamage.E1_Type = "None";
            rows.Add(scope); rows.Add(power); rows.Add(noDamage);

            List<DataIssue> issues = Validate(rows);

            Assert.IsTrue(issues.Any(i => i.IsError && i.Message.Contains("Id=150") && i.Message.Contains("Scope=Caster")));
            Assert.IsTrue(issues.Any(i => i.IsError && i.Message.Contains("Id=151") && i.Message.Contains("Power=0")));
            Assert.IsTrue(issues.Any(i => !i.IsError && i.Message.Contains("Id=152") && i.Message.Contains("no Damage part")));
            Assert.IsFalse(issues.Any(i => i.Message.Contains("Id=17 ") && i.Message.Contains("LifeSteal")), "the shipped row is clean");
        }

        [Test]
        public void EnhancedRows_FollowTheNumericRule()
        {
            SkillData[] rows = ShippedRows();
            foreach (int id in new[] { 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19 }) // R2b: + 8 / 10 / 13
            {
                SkillData b = rows.First(r => r.Id == id);
                SkillData e = rows.First(r => r.Id == id + 100);
                string at = "skill " + id;

                Assert.AreEqual(id, e.BaseSkillId, at);
                Assert.AreEqual(b.DisplayName + "+", e.DisplayName, at);
                foreach (string f in new[] { "Range", "Radius", "Cooldown", "AutoParam", "ProjectileSpeed" })
                {
                    Assert.AreEqual(Field(b, f), Field(e, f), at + " " + f + " unchanged");
                }
                Assert.AreEqual(b.TargetSide, e.TargetSide, at);
                Assert.AreEqual(b.AutoRule, e.AutoRule, at);
                Assert.AreEqual(b.MoveKind ?? "", e.MoveKind ?? "", at + " MoveKind unchanged (§4.6)");
                Assert.AreEqual(b.MoveDistance, e.MoveDistance, at + " MoveDistance unchanged");
                Assert.AreEqual(b.MoveSeconds, e.MoveSeconds, at + " MoveSeconds unchanged");

                AssertPart(at + " E1", b.E1_Type, b.E1_Scope, b.E1_Power, b.E1_Duration, b.E1_Mul, b.E1_Stat,
                    e.E1_Type, e.E1_Scope, e.E1_Power, e.E1_Duration, e.E1_Mul, e.E1_Stat);
                AssertPart(at + " E2", b.E2_Type, b.E2_Scope, b.E2_Power, b.E2_Duration, b.E2_Mul, b.E2_Stat,
                    e.E2_Type, e.E2_Scope, e.E2_Power, e.E2_Duration, e.E2_Mul, e.E2_Stat);
                Assert.AreEqual(b.E1_BonusHpBelow, e.E1_BonusHpBelow, at + " threshold unchanged");
                Assert.AreEqual(b.E1_BonusPower * 1.3f, e.E1_BonusPower, 0.011f, at + " BonusPower x1.3");
            }
            Assert.AreEqual(0.91f, rows.First(r => r.Id == 117).E2_Power, 1e-5f, "117 LifeSteal Power");
        }

        private static float Field(SkillData r, string name) => name switch
        {
            "Range" => r.Range, "Radius" => r.Radius, "Cooldown" => r.Cooldown, "AutoParam" => r.AutoParam,
            _ => r.ProjectileSpeed,
        };

        // Rounded to 2 decimals in the table, so a 0.011 tolerance (half a hundredth + float noise).
        private static void AssertPart(string at, string bType, string bScope, float bPower, float bDur, float bMul, string bStat,
            string eType, string eScope, float ePower, float eDur, float eMul, string eStat)
        {
            Assert.AreEqual(bType, eType, at + " type");
            Assert.AreEqual(bScope, eScope, at + " scope");
            Assert.AreEqual(bStat ?? "", eStat ?? "", at + " stat");
            Assert.AreEqual(bPower * 1.3f, ePower, 0.011f, at + " power x1.3");
            Assert.AreEqual(bDur > 0f ? bDur + 1f : 0f, eDur, 1e-5f, at + " duration +1s");
            Assert.AreEqual(1f + (bMul - 1f) * 1.3f, eMul, 0.011f, at + " Mul away from 1 by 30%");
        }
    }
}
