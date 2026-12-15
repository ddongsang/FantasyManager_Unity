using System;
using System.Collections.Generic;
using System.Text;
using FantasyManager.Combat;
using FantasyManager.Data;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.SkillTestSupport;
using static FantasyManager.Tests.EditMode.LeaderTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// hero-roster spec §10.12 "sim" / "결정성" / "회귀" / "관찰자" — the 12 R3 leader effects inside the real
    /// CombatSimulation (R3b). Units: SkillTestSupport static role-less units (no WeightedPick; evade / crit 0 → the only
    /// draws are damage variances). Damage effects are checked as a ratio against a paired run without the trait — no R3
    /// branch draws RNG, so the rolls of the two runs are identical.
    /// </summary>
    public class LeaderR3SimTests
    {
        private const float Rel = 1e-5f;

        private static LeaderTraitDef R3(LeaderEffectType type, float p1 = 0f, float p2 = 0f) =>
            new LeaderTraitDef(9, type, p1, p2, 0f);

        // Spec §10.2 shipped values.
        private static LeaderTraitDef Shipped(LeaderEffectType type)
        {
            switch (type)
            {
                case LeaderEffectType.OpTacticAmplify: return R3(type, 1.5f, 0.5f);
                case LeaderEffectType.LeaderTakenDown: return R3(type, 0.15f);
                case LeaderEffectType.MarkHighestHp: return R3(type, 0.1f);
                case LeaderEffectType.BloodScent: return R3(type, 0.08f, 0.5f);
                case LeaderEffectType.SlowEnemyRanged: return R3(type, 0.1f);
                case LeaderEffectType.ProjectileDamageUp: return R3(type, 0.08f);
                case LeaderEffectType.RangedTakenDown: return R3(type, 0.1f);
                case LeaderEffectType.SamePersonalityHaste: return R3(type, 0.1f);
                case LeaderEffectType.SkillDamageUp: return R3(type, 0.1f);
                case LeaderEffectType.SharedSkillCooldownDown: return R3(type, 0.15f);
                case LeaderEffectType.HealShare: return R3(type, 0.2f);
                case LeaderEffectType.SacrificeHeal: return R3(type, 0.05f, 3f);
                default: throw new ArgumentOutOfRangeException(nameof(type));
            }
        }

        private static SkillDef Tagged(int id, SkillTag tag1, SkillTag tag2 = SkillTag.None, float cooldown = 10f) =>
            new SkillDef(id, id, "S" + id, SkillTargetSide.Enemy, SkillDelivery.Instant, 0f, 0f, 0f, RadiusCenter.Target,
                cooldown, SkillAutoRule.TargetInRange, 0f, Fxs(Fx(SkillEffectType.Damage, power: 1f)),
                tag1: tag1, tag2: tag2);

        private static void AssertRatio(float expected, float actual, float baseline, string msg) =>
            Assert.AreEqual(expected, actual / baseline, Rel, msg);

        private static void RunTicks(CombatSimulation sim, int n)
        {
            for (int i = 0; i < n; i++) sim.Tick();
        }

        private static float VarianceAfter(int seed, int skip)
        {
            CombatRng rng = CombatRng.ForRound(seed, 1);
            for (int i = 0; i < skip; i++) rng.NextFloat01();
            return rng.Range(0.9f, 1.1f);
        }

        // ── 회귀 / 결정성 ─────────────────────────────────────────────────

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

        public static readonly LeaderEffectType[] R3Effects =
        {
            LeaderEffectType.OpTacticAmplify, LeaderEffectType.LeaderTakenDown, LeaderEffectType.MarkHighestHp,
            LeaderEffectType.BloodScent, LeaderEffectType.SlowEnemyRanged, LeaderEffectType.ProjectileDamageUp,
            LeaderEffectType.RangedTakenDown, LeaderEffectType.SamePersonalityHaste, LeaderEffectType.SkillDamageUp,
            LeaderEffectType.SharedSkillCooldownDown, LeaderEffectType.HealShare, LeaderEffectType.SacrificeHeal,
        };

        [Test]
        public void R3TraitsOnNonLeaders_AreBitIdentical_ToTheLegacyCtor([ValueSource(nameof(R3Effects))] LeaderEffectType type)
        {
            const int seed = 77;
            List<HeroCombatant> legacy = SkillGoldenTests.Build();
            RoundResult rl = new CombatSimulation(legacy, CombatRng.ForRound(seed, 1), Dt, RoundLength, null, 0.8f, 0.9f,
                Tuning(initialRatio: 0.5f)).RunToEnd();

            // Every NON-leader carries the R3 trait (it would act if it led); the leaders carry none.
            List<HeroCombatant> traits = SkillGoldenTests.Build();
            foreach (HeroCombatant h in traits)
            {
                h.PersonalityId = 1;
                if (h.HeroId != "a-war" && h.HeroId != "f-war") h.LeaderTrait = Shipped(type);
            }
            RoundResult rt = new CombatSimulation(traits, CombatRng.ForRound(seed, 1), Dt, RoundLength, null, 0.8f, 0.9f,
                Tuning(initialRatio: 0.5f), LeaderOnly("a-war"), LeaderOnly("f-war"), TeamTacticTuning.Default).RunToEnd();

            Assert.AreEqual(Fingerprint(legacy, rl), Fingerprint(traits, rt));
        }

        // The SkillGolden 5v5 with both leaders (a-war, f-war) carrying the effect. Returns the fingerprint (+ every leader
        // event, bit-exact) and whether the effect demonstrably ACTED: a factor ≠ 1 seen at the ctor or after any tick
        // (BloodScent / SamePersonalityHaste / SlowEnemyRanged), else at least one OnLeaderEffect of that type with amount
        // > 0. A silently dead effect returns fired = false.
        private static (string fingerprint, bool fired) LeaderRun(LeaderEffectType type, int seed)
        {
            List<HeroCombatant> units = SkillGoldenTests.Build();
            foreach (HeroCombatant h in units)
            {
                h.PersonalityId = h.HeroId == "c-mag" ? 2 : 1; // SamePersonalityHaste: most match, one does not
                if (h.HeroId == "a-war" || h.HeroId == "f-war") h.LeaderTrait = Shipped(type);
            }

            if (type == LeaderEffectType.SharedSkillCooldownDown)
            {
                // Explicitly tagged genetic skills (independent of the golden catalog's tag data): each leader shares a
                // tag with itself and one ally.
                foreach (HeroCombatant h in units)
                {
                    SkillDef cls = h.Skills[HeroCombatant.ClassSkillIndex].Def;
                    if (h.HeroId == "a-war") Equip(h, Tagged(1, SkillTag.Strike, cooldown: 6f), cls);
                    else if (h.HeroId == "d-rog") Equip(h, Tagged(6, SkillTag.Strike, SkillTag.Poison, cooldown: 8f), cls);
                    else if (h.HeroId == "f-war") Equip(h, Tagged(7, SkillTag.Protect, cooldown: 12f), cls);
                    else if (h.HeroId == "g-arc") Equip(h, Tagged(4, SkillTag.Protect, cooldown: 10f), cls);
                }
            }
            if (type == LeaderEffectType.SacrificeHeal)
            {
                // A non-leader on each side starts at 1 HP so an ally death happens early while the leaders live, and the
                // archers start at half HP so that heal restores something (amount > 0).
                foreach (HeroCombatant h in units)
                {
                    if (h.HeroId == "d-rog" || h.HeroId == "i-rog") h.CurrentHp = 1f;
                    if (h.HeroId == "b-arc" || h.HeroId == "g-arc") h.CurrentHp = h.Stats.MaxHp * 0.5f;
                }
            }

            // OpTacticAmplify needs a 운영 slot to act on: Preserve (threshold) for team 0, AllIn (damage) for team 1.
            TeamTactics t0 = type == LeaderEffectType.OpTacticAmplify
                ? new TeamTactics(MoveTactic.None, OpTactic.Preserve, "a-war") : LeaderOnly("a-war");
            TeamTactics t1 = type == LeaderEffectType.OpTacticAmplify
                ? new TeamTactics(MoveTactic.None, OpTactic.AllIn, "f-war") : LeaderOnly("f-war");
            var rec = new LeaderRecorder();
            var sim = new CombatSimulation(units, CombatRng.ForRound(seed, 1), Dt, RoundLength, rec, 0.8f, 0.9f,
                Tuning(initialRatio: 0.5f), t0, t1, TeamTacticTuning.Default);

            bool factorSeen = FactorActive(type, units);
            while (!sim.Tick()) factorSeen |= FactorActive(type, units);
            RoundResult r = sim.Result;

            bool eventSeen = false;
            var sb = new StringBuilder(Fingerprint(units, r));
            foreach (var e in rec.Leader)
            {
                sb.Append('|').Append(e.subject.HeroId).Append(':').Append(e.type).Append(':').Append(Bits(e.amount));
                if (e.type == type && e.amount > 0f) eventSeen = true;
            }
            foreach (var p in rec.Procs) sb.Append('|').Append(p.subject.HeroId).Append(":proc:").Append(p.type);
            return (sb.ToString(), factorSeen || eventSeen);
        }

        private static bool FactorActive(LeaderEffectType type, List<HeroCombatant> units)
        {
            foreach (HeroCombatant h in units)
            {
                switch (type)
                {
                    case LeaderEffectType.BloodScent:
                    case LeaderEffectType.SamePersonalityHaste:
                        if (h.LeaderAttackCdMul != 1f) return true;
                        break;
                    case LeaderEffectType.SlowEnemyRanged:
                        if (h.LeaderEnemyMoveMul != 1f) return true;
                        break;
                }
            }
            return false;
        }

        [Test]
        public void EachR3Effect_SameSeedTwice_SameResult_AndTheEffectFired([ValueSource(nameof(R3Effects))] LeaderEffectType type)
        {
            var a = LeaderRun(type, 1234);
            var b = LeaderRun(type, 1234);
            Assert.IsTrue(a.fired, $"{type} never acted in the 5v5 — a silently dead effect");
            Assert.AreEqual(a.fingerprint, b.fingerprint);
        }

        // ── 결정성: team-swapped mirror (team-indexed state: _lead0/1, _mark0/1, _sacrificeCount0/1) ──

        private struct MirrorUnit
        {
            public string Id;
            public int Team;
            public float X;
            public float MaxHp;
            public float Hp;
            public float Range;
            public float Cooldown;
            public LeaderTraitDef Trait;
            public SkillDef Skill;
        }

        private static MirrorUnit MU(string id, int team, float x, float maxHp = 1000f, float hp = -1f, float range = 1f,
            float cooldown = 1000f, LeaderTraitDef trait = null, SkillDef skill = null) =>
            new MirrorUnit { Id = id, Team = team, X = x, MaxHp = maxHp, Hp = hp < 0f ? maxHp : hp, Range = range,
                Cooldown = cooldown, Trait = trait, Skill = skill };

        // Runs the scenario as written (swapped = false) or with every team id swapped and x mirrored, tieFirstTeam
        // swapped with it (the processing order and every tie are the mirror image). leaderId leads the "effect" team
        // (team 0 as written). dotIds = heroes poisoned (DoT 200/tick from the first enemy) right after the ctor. probe is
        // called after the ctor and every tick with (sim, swapped). Returns per-hero "id:HP bits" + the leader events.
        private static string MirrorRun(MirrorUnit[] spec, bool swapped, string leaderId, string[] dotIds, int ticks,
            Func<CombatSimulation, bool, List<HeroCombatant>, string> probe)
        {
            var units = new List<HeroCombatant>();
            foreach (MirrorUnit m in spec)
            {
                int team = swapped ? 1 - m.Team : m.Team;
                HeroCombatant h = Unit(m.Id, team, swapped ? -m.X : m.X, maxHp: m.MaxHp, currentHp: m.Hp, range: m.Range,
                    cooldown: m.Cooldown);
                h.LeaderTrait = m.Trait;
                if (m.Skill != null) Equip(h, m.Skill);
                units.Add(h);
            }

            int effectTeam = swapped ? 1 : 0;
            TeamTactics lead = LeaderOnly(leaderId);
            var rec = new LeaderRecorder();
            var sim = new CombatSimulation(units, CombatRng.ForRound(5, 1), Dt, RoundLength, rec, 1f, 1f, Tuning(),
                effectTeam == 0 ? lead : TeamTactics.None, effectTeam == 1 ? lead : TeamTactics.None,
                TeamTacticTuning.Default, tieFirstTeam: swapped ? 1 : 0);

            HeroCombatant source = units.Find(u => u.TeamId != effectTeam);
            foreach (string id in dotIds) units.Find(u => u.HeroId == id).ApplyDot(99, 200f, 30, 1, source);

            var sb = new StringBuilder();
            sb.Append(probe(sim, swapped, units)).Append('#');
            for (int i = 0; i < ticks && !sim.Tick(); i++) sb.Append(probe(sim, swapped, units)).Append('#');
            foreach (HeroCombatant h in units) sb.Append(h.HeroId).Append(':').Append(Bits(h.CurrentHp)).Append(';');
            foreach (var e in rec.Leader)
                sb.Append('|').Append(e.subject.HeroId).Append(':').Append(e.type).Append(':').Append(Bits(e.amount));
            return sb.ToString();
        }

        private static string NoProbe(CombatSimulation sim, bool swapped, List<HeroCombatant> units) => string.Empty;

        [Test]
        public void Mirror_BloodScent_TeamSwapped_SameResult()
        {
            MirrorUnit[] spec =
            {
                MU("L", 0, -100f, trait: Shipped(LeaderEffectType.BloodScent)),
                MU("A", 0, -50f, range: 1000f, cooldown: 1f),
                MU("E1", 1, 100f, maxHp: 1000f, hp: 600f, range: 1000f, cooldown: 1f),
                MU("E2", 1, 150f, maxHp: 5000f),
            };
            string Probe(CombatSimulation sim, bool swapped, List<HeroCombatant> units)
            {
                var sb = new StringBuilder();
                foreach (HeroCombatant h in units) sb.Append(Bits(h.LeaderAttackCdMul)).Append(',');
                return sb.ToString();
            }

            string written = MirrorRun(spec, false, "L", Array.Empty<string>(), 120, Probe);
            string mirrored = MirrorRun(spec, true, "L", Array.Empty<string>(), 120, Probe);
            Assert.AreEqual(written, mirrored);
            StringAssert.Contains(Bits((float)(1f - 0.08f)), written, "fixture: BloodScent switched on at some tick");
        }

        [Test]
        public void Mirror_MarkHighestHp_TeamSwapped_SameMarksAndResult()
        {
            MirrorUnit[] spec =
            {
                MU("K", 0, 100f, range: 1000f, cooldown: 1f, trait: Shipped(LeaderEffectType.MarkHighestHp),
                    skill: Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)), radius: 1000f, cooldown: 2f)),
                MU("X", 1, 0f, maxHp: 2000f, hp: 150f),
                MU("Y", 1, 50f, maxHp: 1500f),
                MU("Z", 1, 60f, maxHp: 1500f),
            };
            string Probe(CombatSimulation sim, bool swapped, List<HeroCombatant> units)
            {
                HeroCombatant mark = sim.LeaderMarkOf(swapped ? 1 : 0);
                return mark != null ? mark.HeroId : "-";
            }

            string written = MirrorRun(spec, false, "K", Array.Empty<string>(), 200, Probe);
            string mirrored = MirrorRun(spec, true, "K", Array.Empty<string>(), 200, Probe);
            Assert.AreEqual(written, mirrored);
            StringAssert.StartsWith("X#", written, "fixture: X marked first");
            StringAssert.Contains("#Y#", written, "fixture: re-marked after X fell (Y: lower slot than Z)");
        }

        [Test]
        public void Mirror_SacrificeHeal_TeamSwapped_SameHealsAndCap()
        {
            MirrorUnit[] spec =
            {
                MU("L", 0, 0f, hp: 500f, trait: Shipped(LeaderEffectType.SacrificeHeal)),
                MU("S", 0, 0f, hp: 500f),
                MU("V0", 0, 0f, hp: 10f),
                MU("V1", 0, 0f, hp: 10f),
                MU("V2", 0, 0f, hp: 10f),
                MU("V3", 0, 0f, hp: 10f),
                MU("E", 1, 3000f),
            };
            string[] dots = { "V0", "V1", "V2", "V3" };

            string written = MirrorRun(spec, false, "L", dots, 3, NoProbe);
            string mirrored = MirrorRun(spec, true, "L", dots, 3, NoProbe);
            Assert.AreEqual(written, mirrored);
            StringAssert.Contains("S:" + Bits(650f) + ";", written, "fixture: 3 triggers (cap) on the effect team");
        }

        [Test]
        public void NoExtraDraw_SkillDamageUpAndSharedCooldown_KeepTheVarianceDraw()
        {
            // Tick 1: C's skill is the only draw consumer — its variance must be the FIRST draw of the stream.
            foreach (LeaderEffectType type in new[] { LeaderEffectType.SkillDamageUp, LeaderEffectType.SharedSkillCooldownDown })
            {
                HeroCombatant l = Unit("L", 0, -200f, range: 1f);
                HeroCombatant c = Unit("C", 0, 0f);
                HeroCombatant t = Unit("T", 1, 100f, range: 1f);
                Equip(l, Tagged(16, SkillTag.Dark));
                Equip(c, Tagged(17, SkillTag.Dark));
                l.LeaderTrait = Shipped(type);
                var rec = new LeaderRecorder();
                LeaderSim(Units(l, c, t), LeaderOnly("L"), TeamTactics.None, rec).Tick();

                float factor = type == LeaderEffectType.SkillDamageUp ? 1.1f : 1f;
                Assert.AreEqual(100f * VarianceAfter(1, 0) * factor, rec.SkillHitOn(t).Damage, 1e-3f, type.ToString());
            }
        }

        // ── H1 / A2 ──────────────────────────────────────────────────────

        // E (team 1, x 300) hits its nearest enemy once on tick 1; returns that hit's damage. victim null = the leader
        // itself is the only (and nearest) team-0 hero.
        private static (float damage, LeaderRecorder rec) EnemyHit(HeroCombatant leader, HeroCombatant victim,
            LeaderTraitDef def)
        {
            HeroCombatant e = Unit("E", 1, 300f);
            leader.LeaderTrait = def;
            var rec = new LeaderRecorder();
            List<HeroCombatant> units = victim == null ? Units(leader, e) : Units(leader, victim, e);
            LeaderSim(units, LeaderOnly(leader.HeroId), TeamTactics.None, rec).Tick();
            return (rec.HitsBy(e)[0].Damage, rec);
        }

        [Test]
        public void LeaderTakenDown_LeaderHitReduced_AllyNot()
        {
            var w = EnemyHit(Unit("L", 0, 0f, range: 1f), null, Shipped(LeaderEffectType.LeaderTakenDown));
            var b = EnemyHit(Unit("L", 0, 0f, range: 1f), null, null);
            AssertRatio(0.85f, w.damage, b.damage, "the leader takes −15%");
            List<float> prevented = w.rec.LeaderAmounts(LeaderEffectType.LeaderTakenDown);
            Assert.AreEqual(1, prevented.Count);
            Assert.AreEqual(b.damage * 0.15f, prevented[0], b.damage * Rel, "prevented = rolled × 1 × 1 × 0.15");

            HeroCombatant l1 = Unit("L", 0, -2000f, range: 1f), a1 = Unit("A", 0, 0f, range: 1f);
            HeroCombatant l2 = Unit("L", 0, -2000f, range: 1f), a2 = Unit("A", 0, 0f, range: 1f);
            float ally = EnemyHit(l1, a1, Shipped(LeaderEffectType.LeaderTakenDown)).damage;
            float allyBase = EnemyHit(l2, a2, null).damage;
            Assert.IsTrue(ally == allyBase, "an ally is not reduced");
        }

        [Test]
        public void RangedTakenDown_RangedAllyReduced_MeleeNot()
        {
            float Hit(bool withTrait, bool ranged)
            {
                HeroCombatant l = Unit("L", 0, -2000f, range: 1f);
                HeroCombatant v = Unit("V", 0, 0f, range: 1f, projectileSpeed: ranged ? 1000f : 0f);
                return EnemyHit(l, v, withTrait ? Shipped(LeaderEffectType.RangedTakenDown) : null).damage;
            }

            AssertRatio(0.9f, Hit(true, true), Hit(false, true), "ranged ally −10%");
            Assert.IsTrue(Hit(true, false) == Hit(false, false), "melee ally unchanged");
        }

        // ── L4 / L2 ──────────────────────────────────────────────────────

        // A (team 0, the leader) attacks T once; projectileSpeed 100000 = a 1-tick flight (impact on tick 2).
        private static float BasicHit(LeaderTraitDef def, float projectileSpeed)
        {
            HeroCombatant a = Unit("A", 0, 0f, projectileSpeed: projectileSpeed);
            HeroCombatant t = Unit("T", 1, 300f, range: 1f);
            a.LeaderTrait = def;
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(a, t), LeaderOnly("A"), TeamTactics.None, rec);
            RunTicks(sim, 2);
            return rec.HitsBy(a)[0].Damage;
        }

        // C casts at T on tick 1 (the leader L stands apart); returns the first skill hit on T and the recorder.
        private static (float damage, LeaderRecorder rec) SkillHit(LeaderTraitDef def, SkillDelivery delivery)
        {
            HeroCombatant l = Unit("L", 0, -200f, range: 1f);
            HeroCombatant c = Unit("C", 0, 0f);
            HeroCombatant t = Unit("T", 1, 600f, range: 1f);
            Equip(c, Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)), delivery: delivery, projectileSpeed: 300f,
                cooldown: 1000f));
            l.LeaderTrait = def;
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(l, c, t), LeaderOnly("L"), TeamTactics.None, rec);
            for (int i = 0; i < 200 && rec.SkillHits.Count == 0; i++) sim.Tick();
            return (rec.SkillHitOn(t).Damage, rec);
        }

        private static (float w, float b) DotHit(LeaderTraitDef def)
        {
            float Run(bool withTrait)
            {
                HeroCombatant l = Unit("L", 0, -200f, range: 1f);
                HeroCombatant t = Unit("T", 1, 3000f, range: 1f);
                if (withTrait) l.LeaderTrait = def;
                var rec = new LeaderRecorder();
                CombatSimulation sim = LeaderSim(Units(l, t), LeaderOnly("L"), TeamTactics.None, rec);
                t.ApplyDot(99, 50f, 30, 1, l); // after the ctor; first hit on tick 1 ①b
                sim.Tick();
                return rec.Dots[0].damage;
            }
            return (Run(true), Run(false));
        }

        [Test]
        public void ProjectileDamageUp_RangedImpactAndSkillDetonation_NotMeleeInstantOrDot()
        {
            LeaderTraitDef l4 = Shipped(LeaderEffectType.ProjectileDamageUp);
            AssertRatio(1.08f, BasicHit(l4, 100000f), BasicHit(null, 100000f), "ranged basic-attack impact");
            Assert.IsTrue(BasicHit(l4, 0f) == BasicHit(null, 0f), "melee");

            var proj = SkillHit(l4, SkillDelivery.Projectile);
            AssertRatio(1.08f, proj.damage, SkillHit(null, SkillDelivery.Projectile).damage, "skill projectile detonation");
            Assert.AreEqual(1, proj.rec.LeaderAmounts(LeaderEffectType.ProjectileDamageUp).Count);

            Assert.IsTrue(SkillHit(l4, SkillDelivery.Instant).damage == SkillHit(null, SkillDelivery.Instant).damage, "Instant");
            var dot = DotHit(l4);
            Assert.IsTrue(dot.w == dot.b, "DoT");
        }

        [Test]
        public void SkillDamageUp_SkillDamagePartOnly()
        {
            LeaderTraitDef l2 = Shipped(LeaderEffectType.SkillDamageUp);
            var inst = SkillHit(l2, SkillDelivery.Instant);
            float instBase = SkillHit(null, SkillDelivery.Instant).damage;
            AssertRatio(1.1f, inst.damage, instBase, "Instant");
            AssertRatio(1.1f, SkillHit(l2, SkillDelivery.Projectile).damage, SkillHit(null, SkillDelivery.Projectile).damage,
                "projectile");
            List<float> added = inst.rec.LeaderAmounts(LeaderEffectType.SkillDamageUp);
            Assert.AreEqual(1, added.Count);
            Assert.AreEqual(instBase * 0.1f, added[0], instBase * Rel, "r × 0.1 × 1");

            Assert.IsTrue(BasicHit(l2, 0f) == BasicHit(null, 0f), "basic attack");
            var dot = DotHit(l2);
            Assert.IsTrue(dot.w == dot.b, "DoT");
        }

        // ── F1 ───────────────────────────────────────────────────────────

        private static float FirstHit(TeamTactics team0, LeaderTraitDef def)
        {
            HeroCombatant a = Unit("A", 0, 0f);
            HeroCombatant t = Unit("T", 1, 300f, range: 1f);
            a.LeaderTrait = def;
            var rec = new LeaderRecorder();
            LeaderSim(Units(a, t), team0, TeamTactics.None, rec).Tick();
            return rec.HitsBy(a)[0].Damage;
        }

        [Test]
        public void OpTacticAmplify_AllInShare_InTheSameSum()
        {
            var allIn = new TeamTactics(MoveTactic.None, OpTactic.AllIn, "A");
            AssertRatio(1.225f / 1.15f, FirstHit(allIn, Shipped(LeaderEffectType.OpTacticAmplify)), FirstHit(allIn, null),
                "0.15 → 0.225");
            Assert.IsTrue(FirstHit(LeaderOnly("A"), Shipped(LeaderEffectType.OpTacticAmplify)) == FirstHit(LeaderOnly("A"), null),
                "운영 None → no effect");
        }

        // FocusFire / LastStand: leader L (slot 0, acts first → its CurrentTarget = T) and attacker A both hit T on tick 1.
        // fallen = dead team-0 heroes at round start (LastStand stacks). Returns A's hit.
        private static AttackResult AllyHit(OpTactic op, LeaderTraitDef def, int fallen)
        {
            HeroCombatant l = Unit("L", 0, 0f);
            HeroCombatant a = Unit("A", 0, 0f);
            HeroCombatant t = Unit("T", 1, 300f, range: 1f);
            l.LeaderTrait = def;
            List<HeroCombatant> units = Units(l, a);
            for (int i = 0; i < fallen; i++) units.Add(Unit("D" + i, 0, -500f, currentHp: 0f));
            units.Add(t);
            var rec = new LeaderRecorder();
            LeaderSim(units, new TeamTactics(MoveTactic.None, op, "L"), TeamTactics.None, rec).Tick();
            Assert.AreSame(t, l.CurrentTarget, "fixture: the leader engaged T before A acted");
            return rec.HitsBy(a)[0];
        }

        [Test]
        public void OpTacticAmplify_FocusFire_015_ShareInTheOrangeBonus()
        {
            LeaderTraitDef f1 = Shipped(LeaderEffectType.OpTacticAmplify);
            AttackResult w = AllyHit(OpTactic.FocusFire, f1, 0);
            AttackResult b = AllyHit(OpTactic.FocusFire, null, 0);
            AssertRatio(1.15f / 1.1f, w.Damage, b.Damage, "FocusFire 0.1 → 0.15");

            float rolled = b.Damage / 1.1f;
            Assert.AreEqual(rolled * 0.1f, b.BonusDamage, rolled * 1e-4f, "fixture: plain FocusFire orange +N");
            Assert.AreEqual(rolled * 0.15f, w.BonusDamage, rolled * 1e-4f,
                "orange +N = FocusFire bonus + the F1 share (LeaderFocus)");
        }

        [Test]
        public void OpTacticAmplify_LastStand_StacksTimes0105()
        {
            LeaderTraitDef f1 = Shipped(LeaderEffectType.OpTacticAmplify);
            for (int fallen = 1; fallen <= 2; fallen++)
            {
                AttackResult w = AllyHit(OpTactic.LastStand, f1, fallen);
                AttackResult b = AllyHit(OpTactic.LastStand, null, fallen);
                float plain = 1f + 0.07f * fallen;
                float amplified = 1f + 0.105f * fallen;
                AssertRatio(amplified / plain, w.Damage, b.Damage, $"{fallen} fallen: 0.07 × n → 0.105 × n");
                Assert.AreEqual(0f, w.BonusDamage, "LastStand is not target-dependent → no orange +N");
            }
        }

        [Test]
        public void OpTacticAmplify_OpeningBurst_BurstOnly_LeaderDeathNextTick()
        {
            HeroCombatant l = Unit("L", 0, 0f, range: 1f);
            HeroCombatant a = Unit("A", 0, 0f, range: 1f);
            HeroCombatant e = Unit("E", 1, 3000f, range: 1f);
            l.LeaderTrait = Shipped(LeaderEffectType.OpTacticAmplify);
            var burst = new TeamTactics(MoveTactic.None, OpTactic.OpeningBurst, "L");
            CombatSimulation sim = LeaderSim(Units(l, a, e), burst, TeamTactics.None);

            Assert.AreEqual(0.7f, a.TacticPhaseAttackCdMul, 1e-6f, "ctor step 9: 0.8 → 0.7");
            Assert.AreEqual(1.3f, a.TacticPhaseMoveMul, 1e-6f, "1.2 → 1.3");
            sim.Tick();
            Assert.AreEqual(0.7f, a.TacticPhaseAttackCdMul, 1e-6f);
            l.CurrentHp = 0f;
            Assert.AreEqual(0.7f, a.TacticPhaseAttackCdMul, 1e-6f, "unchanged until the next tick start");
            sim.Tick();
            Assert.AreEqual(Tun.BurstAttackCooldownMul, a.TacticPhaseAttackCdMul, "leader dead → the plain burst factor");
            Assert.AreEqual(Tun.BurstMoveSpeedMul, a.TacticPhaseMoveMul);

            // Tired phase is never amplified.
            HeroCombatant l2 = Unit("L", 0, 0f, range: 1f);
            HeroCombatant a2 = Unit("A", 0, 0f, range: 1f);
            l2.LeaderTrait = Shipped(LeaderEffectType.OpTacticAmplify);
            CombatSimulation tired = LeaderSim(Units(l2, a2, Unit("E", 1, 3000f, range: 1f)), burst, TeamTactics.None);
            RunTicks(tired, 470); // tick 470 starts ≈ 15.63 s
            Assert.AreEqual(Tun.TiredAttackCooldownMul, a2.TacticPhaseAttackCdMul);
            Assert.AreEqual(Tun.TiredMoveSpeedMul, a2.TacticPhaseMoveMul);
        }

        private static readonly TeamTacticTuning Tun = TeamTacticTuning.Default;

        private static (HeroCombatant l, HeroCombatant h, LeaderRecorder rec, CombatSimulation sim) PreserveScenario(
            float hp, bool withTrait = true)
        {
            HeroCombatant l = Unit("L", 0, 0f, range: 1f);
            HeroCombatant h = Unit("H", 0, 0f, maxHp: 1000f, currentHp: hp, range: 1f);
            HeroCombatant b = Unit("B", 0, 0f, range: 1f);
            HeroCombatant e = Unit("E", 1, 3000f, range: 1f);
            if (withTrait) l.LeaderTrait = Shipped(LeaderEffectType.OpTacticAmplify);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(l, h, b, e), new TeamTactics(MoveTactic.None, OpTactic.Preserve, "L"),
                TeamTactics.None, rec);
            return (l, h, rec, sim);
        }

        [Test]
        public void OpTacticAmplify_Preserve_FiftyPercentInclusive_SixSeconds_LeaderDeadFallsBack()
        {
            var w = PreserveScenario(500f);
            w.sim.Tick();
            Assert.IsTrue(w.h.RetreatUsed, "exactly 50% → retreat");
            Assert.AreEqual(Tun.PreserveSeconds - Dt, w.h.RetreatRemaining, 1e-4f, "6 s, one retreat tick spent");
            var events = w.rec.ProcSubjects(LeaderEffectType.OpTacticAmplify);
            Assert.AreEqual(1, events.Count);
            Assert.AreSame(w.h, events[0]);
            Assert.AreEqual(0, w.rec.LeaderEvents(LeaderEffectType.OpTacticAmplify).Count, "a count, never mixed into amounts");

            var plain = PreserveScenario(500f, withTrait: false);
            plain.sim.Tick();
            Assert.IsFalse(plain.h.RetreatUsed, "the tactic threshold 40% would not");

            var above = PreserveScenario(500.5f);
            above.sim.Tick();
            Assert.IsFalse(above.h.RetreatUsed, "above 50%");

            var dead = PreserveScenario(450f);
            dead.l.CurrentHp = 0f;
            dead.sim.Tick();
            Assert.IsFalse(dead.h.RetreatUsed, "leader dead → 40%: 45% stays");

            var deadLow = PreserveScenario(400f);
            deadLow.l.CurrentHp = 0f;
            deadLow.sim.Tick();
            Assert.IsTrue(deadLow.h.RetreatUsed, "≤ 40% still retreats");
            Assert.AreEqual(0, deadLow.rec.ProcSubjects(LeaderEffectType.OpTacticAmplify).Count, "not an F1 trigger");

            var low = PreserveScenario(300f);
            low.sim.Tick();
            Assert.IsTrue(low.h.RetreatUsed);
            Assert.AreEqual(0, low.rec.ProcSubjects(LeaderEffectType.OpTacticAmplify).Count,
                "the tactic threshold alone would have started it → no F1 count");
        }

        // ── G3 ───────────────────────────────────────────────────────────

        // Team 0: X (MaxHp 2000, 1 HP left), Y (MaxHp 1000). Team 1: K casts an area skill over both on tick 1 (X first
        // in processing order). markLeader = the team-1 hero carrying the mark trait (K itself or a separate Lk).
        private static (HeroCombatant x, HeroCombatant y, HeroCombatant lk, LeaderRecorder rec, CombatSimulation sim)
            MarkScenario(bool withTrait, bool separateLeader = false, bool leaderDeadAtStart = false)
        {
            HeroCombatant x = Unit("X", 0, 0f, maxHp: 2000f, currentHp: 1f, range: 1f);
            HeroCombatant y = Unit("Y", 0, 50f, maxHp: 1000f, range: 1f);
            HeroCombatant k = Unit("K", 1, 100f);
            Equip(k, DamageArea());
            HeroCombatant lk = separateLeader ? Unit("Lk", 1, 5000f, range: 1f, currentHp: leaderDeadAtStart ? 0f : -1f) : k;
            if (withTrait) lk.LeaderTrait = Shipped(LeaderEffectType.MarkHighestHp);
            var rec = new LeaderRecorder();
            List<HeroCombatant> units = separateLeader ? Units(x, y, k, lk) : Units(x, y, k);
            CombatSimulation sim = LeaderSim(units, TeamTactics.None, LeaderOnly(lk.HeroId), rec);
            return (x, y, lk, rec, sim);
        }

        private static SkillDef DamageArea() =>
            Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)), radius: 1000f, cooldown: 1000f);

        [Test]
        public void MarkHighestHp_FirstPick_RepickOnDeath_SameAreaSkillNextTarget()
        {
            var w = MarkScenario(true);
            var b = MarkScenario(false);
            Assert.AreSame(w.x, w.sim.LeaderMarkOf(1), "ctor step 8: highest MaxHp (current HP 1 does not matter)");
            Assert.IsNull(w.sim.LeaderMarkOf(0), "team 0 has no mark effect");

            w.sim.Tick();
            b.sim.Tick();
            Assert.IsFalse(w.x.IsAlive);
            Assert.AreSame(w.y, w.sim.LeaderMarkOf(1), "re-picked at X's death");
            AssertRatio(1.1f, w.rec.SkillHitOn(w.y).Damage, b.rec.SkillHitOn(b.y).Damage,
                "the next target of the SAME area skill already takes +10%");

            var events = w.rec.LeaderEvents(LeaderEffectType.MarkHighestHp);
            Assert.AreEqual(2, events.Count, "X's hit and Y's hit");
            Assert.AreSame(w.y, events[1].subject);
            float rolledY = b.rec.SkillHitOn(b.y).Damage;
            Assert.AreEqual(rolledY * 0.1f, events[1].amount, rolledY * Rel, "r × 1 × 1 × 0.1");
        }

        [Test]
        public void MarkHighestHp_LeaderDead_NoRepick_NoTerm_DeadAtStartNoMark()
        {
            var w = MarkScenario(true, separateLeader: true);
            var b = MarkScenario(false, separateLeader: true);
            Assert.AreSame(w.x, w.sim.LeaderMarkOf(1));
            w.lk.CurrentHp = 0f;
            b.lk.CurrentHp = 0f;
            w.sim.Tick();
            b.sim.Tick();
            Assert.AreSame(w.x, w.sim.LeaderMarkOf(1), "no re-pick after the marking leader fell");
            Assert.IsTrue(w.rec.SkillHitOn(w.y).Damage == b.rec.SkillHitOn(b.y).Damage, "no term");

            var start = MarkScenario(true, separateLeader: true, leaderDeadAtStart: true);
            Assert.IsNull(start.sim.LeaderMarkOf(1), "leader dead at round start → no mark this round");
        }

        [Test]
        public void MarkHighestHp_BothTeams_EachOwnMark()
        {
            HeroCombatant p = Unit("P", 0, 0f, maxHp: 1500f, range: 1f);
            HeroCombatant q = Unit("Q", 1, 3000f, maxHp: 3000f, range: 1f);
            HeroCombatant r = Unit("R", 1, 3000f, maxHp: 1000f, range: 1f);
            HeroCombatant s = Unit("S", 0, 0f, maxHp: 2500f, range: 1f);
            p.LeaderTrait = Shipped(LeaderEffectType.MarkHighestHp);
            r.LeaderTrait = Shipped(LeaderEffectType.MarkHighestHp);
            CombatSimulation sim = LeaderSim(Units(p, q, r, s), LeaderOnly("P"), LeaderOnly("R"));
            Assert.AreSame(q, sim.LeaderMarkOf(0));
            Assert.AreSame(s, sim.LeaderMarkOf(1));
        }

        // ── B4 ───────────────────────────────────────────────────────────

        [Test]
        public void BloodScent_TickStartJudgement_LivingOnly_LeaderDeathNextTick()
        {
            HeroCombatant l = Unit("L", 0, 0f, range: 1f);
            HeroCombatant a = Unit("A", 0, 0f, range: 1f, cooldown: 1f);
            HeroCombatant e1 = Unit("E1", 1, 3000f, maxHp: 1000f, currentHp: 600f, range: 1f);
            HeroCombatant e2 = Unit("E2", 1, 3000f, maxHp: 1000f, range: 1f);
            l.LeaderTrait = Shipped(LeaderEffectType.BloodScent);
            CombatSimulation sim = LeaderSim(Units(l, a, e1, e2), LeaderOnly("L"), TeamTactics.None);
            float on = (float)(1f - 0.08f);

            Assert.AreEqual(1f, a.LeaderAttackCdMul, "60% enemy → off at round start");
            e1.CurrentHp = 500f; // drops "mid-tick"
            Assert.AreEqual(1f, a.LeaderAttackCdMul, "judged only at a tick start");
            sim.Tick();
            Assert.AreEqual(on, a.LeaderAttackCdMul, "exactly 50% → on from this tick");
            Assert.AreEqual(on, l.LeaderAttackCdMul, "the leader too");
            Assert.AreEqual(1f, e1.LeaderAttackCdMul, "the other team untouched");
            Assert.AreEqual(1f * on, a.EffectiveAttackCooldown, 1e-6f, "attack interval only");

            e1.CurrentHp = 0f;
            sim.Tick();
            Assert.AreEqual(1f, a.LeaderAttackCdMul, "the low enemy fell → off next tick");

            e2.CurrentHp = 400f;
            e2.RetreatRemaining = 3f;
            sim.Tick();
            Assert.AreEqual(on, a.LeaderAttackCdMul, "a retreating enemy counts");
            l.CurrentHp = 0f;
            sim.Tick();
            Assert.AreEqual(1f, a.LeaderAttackCdMul, "leader dead → off next tick");

            // Low enemy already at round start (HP carries over) → on from the first tick.
            HeroCombatant l2 = Unit("L", 0, 0f, range: 1f), a2 = Unit("A", 0, 0f, range: 1f);
            l2.LeaderTrait = Shipped(LeaderEffectType.BloodScent);
            LeaderSim(Units(l2, a2, Unit("E", 1, 3000f, maxHp: 1000f, currentHp: 300f, range: 1f)), LeaderOnly("L"),
                TeamTactics.None);
            Assert.AreEqual(on, a2.LeaderAttackCdMul, "ctor step 10");
        }

        // ── M1 ───────────────────────────────────────────────────────────

        [Test]
        public void SamePersonalityHaste_MatchingHeroesOnly_LeaderIncluded_LeaderDeathNextTick()
        {
            HeroCombatant n = Unit("N", 0, 0f, range: 1f);
            HeroCombatant d = Unit("D", 0, 0f, range: 1f);
            HeroCombatant r = Unit("R", 0, 0f, range: 1f);
            HeroCombatant z = Unit("Z", 0, 0f, range: 1f);
            HeroCombatant e = Unit("E", 1, 3000f, range: 1f);
            n.PersonalityId = 7;
            d.PersonalityId = 7;
            r.PersonalityId = 2;
            e.PersonalityId = 7;
            n.LeaderTrait = Shipped(LeaderEffectType.SamePersonalityHaste);
            CombatSimulation sim = LeaderSim(Units(n, d, r, z, e), LeaderOnly("N"), TeamTactics.None);
            float on = (float)(1f - 0.1f);

            Assert.AreEqual(on, n.LeaderAttackCdMul, "the leader itself");
            Assert.AreEqual(on, d.LeaderAttackCdMul);
            Assert.AreEqual(1f, r.LeaderAttackCdMul, "other personality");
            Assert.AreEqual(1f, z.LeaderAttackCdMul, "unknown (0)");
            Assert.AreEqual(1f, e.LeaderAttackCdMul, "the enemy team compares with its own leader only");

            sim.Tick();
            Assert.AreEqual(on, d.LeaderAttackCdMul);
            n.CurrentHp = 0f;
            sim.Tick();
            Assert.AreEqual(1f, d.LeaderAttackCdMul, "leader dead → 1 next tick");
        }

        [Test]
        public void PersonalityId_FromHeroInfo_AndMirrorCharacter()
        {
            var data = new FakeGameData()
                .Add(new CharacterData { Id = 7, DisplayName = "c", BaseHP = 900, BaseAttack = 70, BaseSpeed = 100,
                    ClassId = "Archer", Grade = "N", InitialPersonalityId = 4 })
                .Add(new HeroClassData { Id = 3, ClassId = "Archer", DisplayName = "궁수", BaseAttackRange = 700f,
                    BaseClassId = "Archer", TierLevel = 1 })
                .SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);

            var hero = new HeroInfo { HeroId = "h1" };
            hero.Genetic.CharacterId = 7;
            hero.Genetic.ExpressedPersonality = 9;
            Assert.AreEqual(9, CombatantFactory.Create(data, hero, 0, new SimVec2(0f, 0f)).PersonalityId,
                "player / enemy-deck snapshot = the expressed personality");
            Assert.AreEqual(4, CombatantFactory.CreateFromCharacter(data, 7, "m1", 1, new SimVec2(0f, 0f)).PersonalityId,
                "mirror = the character's initial personality");
        }

        // ── G4 ───────────────────────────────────────────────────────────

        [Test]
        public void SlowEnemyRanged_EnemyRangedOnly_LeaderDeathNextTick()
        {
            HeroCombatant g = Unit("G", 1, 3000f, range: 1f);
            HeroCombatant gAlly = Unit("GA", 1, 3000f, range: 1f, projectileSpeed: 1000f);
            HeroCombatant rr = Unit("R", 0, 0f, range: 1f, projectileSpeed: 1000f, moveSpeed: 100f);
            HeroCombatant m = Unit("M", 0, 0f, range: 1f);
            g.LeaderTrait = Shipped(LeaderEffectType.SlowEnemyRanged);
            CombatSimulation sim = LeaderSim(Units(rr, m, g, gAlly), TeamTactics.None, LeaderOnly("G"));
            float slow = (float)(1f - 0.1f);

            Assert.AreEqual(slow, rr.LeaderEnemyMoveMul, "enemy ranged (ctor step 10)");
            Assert.AreEqual(1f, m.LeaderEnemyMoveMul, "enemy melee");
            Assert.AreEqual(1f, gAlly.LeaderEnemyMoveMul, "the leader's own ranged ally");
            Assert.AreEqual(100f * slow, rr.EffectiveMoveSpeed, 1e-4f);

            sim.Tick();
            Assert.AreEqual(slow, rr.LeaderEnemyMoveMul);
            g.CurrentHp = 0f;
            sim.Tick();
            Assert.AreEqual(1f, rr.LeaderEnemyMoveMul, "leader dead → 1 next tick");
        }

        // ── M2 ───────────────────────────────────────────────────────────

        [Test]
        public void SharedSkillCooldownDown_RoundStartInitialCooldown_GeneticSlotOnly()
        {
            HeroCombatant l = Unit("L", 0, 0f, range: 1f);
            HeroCombatant a = Unit("A", 0, 0f, range: 1f);
            HeroCombatant b = Unit("B", 0, 0f, range: 1f);
            HeroCombatant e = Unit("E", 1, 5000f, range: 1f);
            Equip(l, Tagged(16, SkillTag.Dark, SkillTag.Debuff));
            Equip(a, Tagged(17, SkillTag.Dark, SkillTag.Heal));
            Equip(b, Tagged(1, SkillTag.Strike), cls: Tagged(201, SkillTag.Dark));
            Equip(e, Tagged(18, SkillTag.Dark));
            l.LeaderTrait = Shipped(LeaderEffectType.SharedSkillCooldownDown);
            var rec = new LeaderRecorder();
            LeaderSim(Units(l, a, b, e), LeaderOnly("L"), TeamTactics.None, rec, initialRatio: 0.5f);

            float cut = (float)(5f * (float)(1f - 0.15f)); // (10 × 0.5) × 0.85
            Assert.AreEqual(cut, l.Skills[0].CooldownRemaining, "the leader itself");
            Assert.AreEqual(cut, a.Skills[0].CooldownRemaining, "Dark shared");
            Assert.AreEqual(5f, b.Skills[0].CooldownRemaining, "Strike — no match");
            Assert.AreEqual(5f, b.Skills[1].CooldownRemaining, "the class slot is never cut");
            Assert.AreEqual(5f, e.Skills[0].CooldownRemaining, "the other team");

            var events = rec.LeaderEvents(LeaderEffectType.SharedSkillCooldownDown);
            Assert.AreEqual(2, events.Count);
            Assert.AreEqual(5f - cut, events[0].amount, 1e-6f, "seconds removed");

            // A tagless leader skill matches nobody.
            HeroCombatant l2 = Unit("L", 0, 0f, range: 1f), a2 = Unit("A", 0, 0f, range: 1f);
            Equip(l2, Tagged(99, SkillTag.None));
            Equip(a2, Tagged(17, SkillTag.Dark));
            l2.LeaderTrait = Shipped(LeaderEffectType.SharedSkillCooldownDown);
            LeaderSim(Units(l2, a2, Unit("E", 1, 5000f, range: 1f)), LeaderOnly("L"), TeamTactics.None, initialRatio: 0.5f);
            Assert.AreEqual(5f, a2.Skills[0].CooldownRemaining);
            Assert.AreEqual(5f, l2.Skills[0].CooldownRemaining);
        }

        private static (HeroCombatant l, HeroCombatant c, LeaderRecorder rec, CombatSimulation sim) CastScenario(
            SkillTag casterTag, TeamTactics? team0 = null, float leaderSpeed = 0f, float casterSpeed = 0f)
        {
            HeroCombatant l = Unit("L", 0, -200f, range: 1f, moveSpeed: leaderSpeed);
            HeroCombatant c = Unit("C", 0, 0f, moveSpeed: casterSpeed);
            HeroCombatant t = Unit("T", 1, 100f, range: 1f);
            Equip(l, Tagged(16, SkillTag.Dark, SkillTag.Debuff));
            Equip(c, Tagged(17, casterTag));
            l.LeaderTrait = Shipped(LeaderEffectType.SharedSkillCooldownDown);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(l, c, t), team0 ?? LeaderOnly("L"), TeamTactics.None, rec);
            return (l, c, rec, sim);
        }

        [Test]
        public void SharedSkillCooldownDown_Cast_CutBeforeOnSkillCast_ForcedMarch_LeaderDead()
        {
            var w = CastScenario(SkillTag.Dark);
            w.sim.Tick();
            float cut = (float)(10f * (float)(1f - 0.15f));
            Assert.AreEqual(cut, w.c.Skills[0].CooldownRemaining, "10 × 0.85");
            Assert.AreEqual(cut, w.rec.Casts[0].cooldownAtCast, "already cut when OnSkillCast fires");
            var events = w.rec.LeaderEvents(LeaderEffectType.SharedSkillCooldownDown);
            Assert.AreEqual(3, events.Count, "round start L + C (ratio 0 → 0 s each), then C's cast");
            Assert.AreEqual(0f, events[0].amount);
            Assert.AreSame(w.c, events[2].subject);
            Assert.AreEqual(10f - cut, events[2].amount, 1e-5f, "seconds removed at the cast");

            var miss = CastScenario(SkillTag.Strike);
            miss.sim.Tick();
            Assert.AreEqual(10f, miss.c.Skills[0].CooldownRemaining, "no shared tag");

            var dead = CastScenario(SkillTag.Dark);
            dead.l.CurrentHp = 0f;
            dead.sim.Tick();
            Assert.AreEqual(10f, dead.c.Skills[0].CooldownRemaining, "leader dead → full cooldown");

            var march = CastScenario(SkillTag.Dark, new TeamTactics(MoveTactic.ForcedMarch, OpTactic.None, "L"),
                leaderSpeed: 125f, casterSpeed: 100f);
            Assert.Greater(march.c.TacticSkillCdMul, 1f, "fixture: ForcedMarch scales C's skill cooldown");
            float scaled = 10f * march.c.TacticSkillCdMul;
            march.sim.Tick();
            Assert.AreEqual(scaled * 0.85f, march.c.Skills[0].CooldownRemaining, 1e-4f, "(10 × ratio) × 0.85");
        }

        // ── J2 ───────────────────────────────────────────────────────────

        [Test]
        public void HealShare_HealPart_ToTheOtherLowestAlly_BeforeOnHealed()
        {
            HeroCombatant h = Unit("H", 0, 0f, maxHp: 1000f, currentHp: 800f);
            HeroCombatant a = Unit("A", 0, 100f, maxHp: 1000f, currentHp: 500f, range: 1f);
            HeroCombatant e = Unit("E", 1, 900f, range: 1f);
            Equip(h, Skill(50, Fxs(Fx(SkillEffectType.Heal, power: 1f)), side: SkillTargetSide.Ally, range: 600f,
                rule: SkillAutoRule.AllyHpBelow, autoParam: 99f));
            h.LeaderTrait = Shipped(LeaderEffectType.HealShare);
            var rec = new LeaderRecorder();
            LeaderSim(Units(h, a, e), LeaderOnly("H"), TeamTactics.None, rec).Tick();

            Assert.AreEqual(1, rec.Heals.Count);
            HeroCombatant healed = rec.Heals[0].target;
            HeroCombatant other = ReferenceEquals(healed, h) ? a : h;
            float before = ReferenceEquals(other, h) ? 800f : 500f;
            var events = rec.LeaderEvents(LeaderEffectType.HealShare);
            Assert.AreEqual(1, events.Count, "one share, never re-shared");
            Assert.AreSame(other, events[0].subject, "the other living ally");
            Assert.AreEqual((float)(rec.Heals[0].amount * 0.2f), events[0].amount, 1e-4f);
            Assert.AreEqual(before + events[0].amount, other.CurrentHp, 1e-3f);
            Assert.Less(rec.Sequence.IndexOf("leader:HealShare"), rec.Sequence.IndexOf("healed"),
                "the share event goes out before the original OnHealed");

            // Recipient at full HP: the event is still sent with 0.
            HeroCombatant h2 = Unit("H", 0, 0f, maxHp: 1000f);
            HeroCombatant a2 = Unit("A", 0, 100f, maxHp: 1000f, currentHp: 500f, range: 1f);
            Equip(h2, Skill(50, Fxs(Fx(SkillEffectType.Heal, power: 1f)), side: SkillTargetSide.Ally, range: 600f,
                rule: SkillAutoRule.AllyHpBelow, autoParam: 99f));
            h2.LeaderTrait = Shipped(LeaderEffectType.HealShare);
            var rec2 = new LeaderRecorder();
            LeaderSim(Units(h2, a2, Unit("E", 1, 900f, range: 1f)), LeaderOnly("H"), TeamTactics.None, rec2).Tick();
            var full = rec2.LeaderEvents(LeaderEffectType.HealShare);
            Assert.AreEqual(1, full.Count);
            Assert.AreSame(h2, full[0].subject);
            Assert.AreEqual(0f, full[0].amount);
        }

        private static (HeroCombatant l, HeroCombatant c, LeaderRecorder rec) LifeStealRun(float casterHp)
        {
            HeroCombatant l = Unit("L", 0, -300f, maxHp: 1000f, currentHp: 200f, range: 1f);
            HeroCombatant c = Unit("C", 0, 0f, maxHp: 1000f, currentHp: casterHp);
            HeroCombatant t = Unit("T", 1, 100f, range: 1f);
            Equip(c, Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f), Fx(SkillEffectType.LifeSteal, EffectScope.Caster,
                power: 0.5f)), cooldown: 1000f));
            l.LeaderTrait = Shipped(LeaderEffectType.HealShare);
            var rec = new LeaderRecorder();
            LeaderSim(Units(l, c, t), LeaderOnly("L"), TeamTactics.None, rec).Tick();
            return (l, c, rec);
        }

        [Test]
        public void HealShare_LifeSteal_Shared_ZeroHealNotShared()
        {
            var w = LifeStealRun(500f);
            Assert.AreEqual(1, w.rec.Heals.Count);
            float healed = w.rec.Heals[0].amount;
            Assert.Greater(healed, 0f);
            var events = w.rec.LeaderEvents(LeaderEffectType.HealShare);
            Assert.AreEqual(1, events.Count);
            Assert.AreSame(w.l, events[0].subject, "the only other ally");
            Assert.AreEqual(200f + (float)(healed * 0.2f), w.l.CurrentHp, 1e-3f);

            var full = LifeStealRun(1000f);
            Assert.AreEqual(0f, full.rec.Heals[0].amount, "the caster is full");
            Assert.AreEqual(0, full.rec.LeaderEvents(LeaderEffectType.HealShare).Count, "nothing restored → no share");
            Assert.AreEqual(200f, full.l.CurrentHp);
        }

        // ── H2 ───────────────────────────────────────────────────────────

        // Team 0: leader L (500/1000), S (500/1000), victims (10/1000 HP each, DoT 200 from tick 1 ①b in processing order —
        // 200 > 10 + 3 × 50, so a victim healed by earlier deaths of the same tick still dies).
        private const float VictimDot = 200f;

        private static (HeroCombatant l, HeroCombatant s, LeaderRecorder rec, CombatSimulation sim, List<HeroCombatant> units)
            SacrificeScenario(int victims, bool leaderAlsoPoisonedFirst = false)
        {
            HeroCombatant l = Unit("L", 0, 0f, maxHp: 1000f, currentHp: leaderAlsoPoisonedFirst ? 10f : 500f, range: 1f);
            HeroCombatant s = Unit("S", 0, 0f, maxHp: 1000f, currentHp: 500f, range: 1f);
            HeroCombatant e = Unit("E", 1, 3000f, range: 1f);
            l.LeaderTrait = Shipped(LeaderEffectType.SacrificeHeal);
            var units = Units(l, s);
            var vs = new List<HeroCombatant>();
            for (int i = 0; i < victims; i++)
            {
                HeroCombatant v = Unit("V" + i, 0, 0f, maxHp: 1000f, currentHp: 10f, range: 1f);
                units.Add(v);
                vs.Add(v);
            }
            units.Add(e);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(units, LeaderOnly("L"), TeamTactics.None, rec);
            if (leaderAlsoPoisonedFirst) l.ApplyDot(99, VictimDot, 30, 1, e);
            foreach (HeroCombatant v in vs) v.ApplyDot(99, VictimDot, 30, 1, e);
            return (l, s, rec, sim, units);
        }

        [Test]
        public void SacrificeHeal_EachAllyDeath_HealsTheLiving_TwoDeathsOneTick()
        {
            var w = SacrificeScenario(2);
            w.s.RetreatRemaining = 3f; // a retreating ally is still healed
            w.sim.Tick();
            Assert.AreEqual(600f, w.l.CurrentHp, 1e-3f, "two DoT deaths in one tick → 2 × 5% (the leader too)");
            Assert.AreEqual(600f, w.s.CurrentHp, 1e-3f);
            var events = w.rec.LeaderEvents(LeaderEffectType.SacrificeHeal);
            Assert.AreEqual(5, events.Count, "V0's death heals L, S and the still-living V1; V1's death heals L and S");
            foreach (var ev in events) Assert.AreEqual(50f, ev.amount, 1e-3f);
            Assert.IsFalse(w.units[3].IsAlive, "V1 healed by V0's death still dies to its own DoT later in the tick");
            Assert.AreEqual(0, w.rec.Procs.Count, "no proc (⏸Q17)");
        }

        [Test]
        public void SacrificeHeal_ThreePerRound_ResetNextRound()
        {
            var w = SacrificeScenario(4);
            HeroCombatant spare = Unit("X", 0, 0f, maxHp: 1000f, range: 1f);
            w.sim.Tick();
            Assert.AreEqual(650f, w.s.CurrentHp, 1e-3f, "4 deaths, cap 3");

            // Next round: the count is back to 0.
            w.units.Add(spare);
            CombatSimulation next = LeaderSim(w.units, LeaderOnly("L"), TeamTactics.None);
            spare.CurrentHp = 10f;
            spare.ApplyDot(99, VictimDot, 30, 1, w.units[w.units.Count - 2]);
            next.Tick();
            Assert.IsFalse(spare.IsAlive);
            Assert.AreEqual(700f, w.s.CurrentHp, 1e-3f, "a new round triggers again");
        }

        [Test]
        public void SacrificeHeal_LeaderOwnDeath_AndDeathsAfterIt_DoNothing()
        {
            var w = SacrificeScenario(1, leaderAlsoPoisonedFirst: true); // L (slot 0) dies first, then V0
            w.sim.Tick();
            Assert.IsFalse(w.l.IsAlive);
            Assert.IsFalse(w.units[2].IsAlive);
            Assert.AreEqual(500f, w.s.CurrentHp, "no heal");
            Assert.AreEqual(0, w.rec.LeaderEvents(LeaderEffectType.SacrificeHeal).Count);
        }

        // Team 0: L (the H2 leader, slot 0), V (1 HP, slot 1), S (500/1000, slot 2); team 1: K casts one area skill over all
        // three on tick 1 (processing order L → V → S).
        private static (HeroCombatant l, HeroCombatant v, HeroCombatant s, LeaderRecorder rec) SacrificeAoe(float leaderHp)
        {
            HeroCombatant l = Unit("L", 0, 0f, maxHp: 1000f, currentHp: leaderHp, range: 1f);
            HeroCombatant v = Unit("V", 0, 10f, maxHp: 1000f, currentHp: 1f, range: 1f);
            HeroCombatant s = Unit("S", 0, 20f, maxHp: 1000f, currentHp: 500f, range: 1f);
            HeroCombatant k = Unit("K", 1, 100f);
            Equip(k, Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)), radius: 1000f, cooldown: 1000f));
            l.LeaderTrait = Shipped(LeaderEffectType.SacrificeHeal);
            var rec = new LeaderRecorder();
            LeaderSim(Units(l, v, s, k), LeaderOnly("L"), TeamTactics.None, rec).Tick();
            Assert.IsFalse(v.IsAlive, "fixture: V falls to the area skill");
            return (l, v, s, rec);
        }

        [Test]
        public void SacrificeHeal_LeaderFallsFirstInsideAnArea_LaterAllyDeathDoesNotTrigger()
        {
            var first = SacrificeAoe(1f);
            Assert.IsFalse(first.l.IsAlive, "fixture: the leader is hit (and falls) before V");
            Assert.AreEqual(0, first.rec.LeaderEvents(LeaderEffectType.SacrificeHeal).Count);

            var alive = SacrificeAoe(1000f);
            Assert.IsTrue(alive.l.IsAlive);
            Assert.Greater(alive.rec.LeaderEvents(LeaderEffectType.SacrificeHeal).Count, 0,
                "control: with the leader standing, V's death in the same area does trigger");
        }

        [Test]
        public void SacrificeHeal_AirborneAllyHealed()
        {
            var w = SacrificeScenario(1);
            w.s.StartAirborne(w.s.Position, 5, null, null);
            w.sim.Tick();
            Assert.IsTrue(w.s.IsAirborne, "fixture: still in flight");
            Assert.AreEqual(550f, w.s.CurrentHp, 1e-3f, "an airborne ally is healed");
        }

        // ── G4 products / skill flight ───────────────────────────────────

        [Test]
        public void SlowEnemyRanged_MultipliesWithOpeningRushAndForcedMarch()
        {
            HeroCombatant o = Unit("O", 0, 0f, range: 1f, moveSpeed: 125f);
            HeroCombatant r = Unit("R", 0, 0f, range: 1f, moveSpeed: 100f, projectileSpeed: 1000f);
            HeroCombatant g = Unit("G", 1, 3000f, range: 1f);
            o.LeaderTrait = R3(LeaderEffectType.OpeningRush, 10f, 0.2f);
            g.LeaderTrait = Shipped(LeaderEffectType.SlowEnemyRanged);
            LeaderSim(Units(o, r, g), new TeamTactics(MoveTactic.ForcedMarch, OpTactic.None, "O"), LeaderOnly("G"));

            Assert.AreEqual(1.25f, r.TacticMoveMul, 1e-6f, "fixture: ForcedMarch");
            Assert.AreEqual(1.2f, r.LeaderMoveMul, 1e-6f, "fixture: own OpeningRush");
            Assert.AreEqual((float)(1f - 0.1f), r.LeaderEnemyMoveMul);
            Assert.AreEqual(100f * 1.25f * 1.2f * 0.9f, r.EffectiveMoveSpeed, 1e-3f, "1.25 × 1.2 × 0.9");
        }

        // R (ranged) leaps at T (500 away) on tick 1; returns R's position after every flight tick.
        private static List<SimVec2> LeapFlight(bool slowed, out HeroCombatant r)
        {
            r = Unit("R", 0, 0f, range: 1f, moveSpeed: 100f, projectileSpeed: 1000f);
            HeroCombatant t = Unit("T", 1, 500f, range: 1f);
            Equip(r, Skill(8, Fxs(Fx(SkillEffectType.Damage, power: 1f)), range: 700f, radius: 200f,
                center: RadiusCenter.Caster, cooldown: 14f, rule: SkillAutoRule.TargetBeyond, autoParam: 300f,
                move: SkillMoveKind.Leap, moveSeconds: 0.6f));
            if (slowed) t.LeaderTrait = Shipped(LeaderEffectType.SlowEnemyRanged);
            CombatSimulation sim = LeaderSim(Units(r, t), TeamTactics.None, LeaderOnly("T"));
            var path = new List<SimVec2>();
            sim.Tick();
            Assert.IsTrue(r.IsAirborne, "fixture: the leap started on tick 1");
            path.Add(r.Position);
            for (int i = 0; i < 60 && r.IsAirborne; i++)
            {
                sim.Tick();
                path.Add(r.Position);
            }
            return path;
        }

        [Test]
        public void SlowEnemyRanged_SkillFlightUnaffected()
        {
            List<SimVec2> slowed = LeapFlight(true, out HeroCombatant rs);
            List<SimVec2> plain = LeapFlight(false, out HeroCombatant rp);
            Assert.AreEqual((float)(1f - 0.1f), rs.LeaderEnemyMoveMul, "fixture: the slow is on");
            Assert.AreEqual(1f, rp.LeaderEnemyMoveMul);
            Assert.AreEqual(plain.Count, slowed.Count, "same flight length");
            for (int i = 0; i < plain.Count; i++)
            {
                Assert.IsTrue(plain[i].X == slowed[i].X && plain[i].Y == slowed[i].Y, $"flight tick {i}: same position");
            }
        }

        // ── M1 products ──────────────────────────────────────────────────

        [Test]
        public void SamePersonalityHaste_MultipliesWithStatModSkirmishAndBurst_OnTheNextAttack()
        {
            HeroCombatant n = Unit("N", 0, -100f, range: 1f);
            HeroCombatant r = Unit("R", 0, 0f, range: 1000f, cooldown: 1f, projectileSpeed: 1000f);
            HeroCombatant e = Unit("E", 1, 500f, range: 1f);
            n.PersonalityId = 7;
            r.PersonalityId = 7;
            n.LeaderTrait = Shipped(LeaderEffectType.SamePersonalityHaste);
            CombatSimulation sim = LeaderSim(Units(n, r, e), new TeamTactics(MoveTactic.Skirmish, OpTactic.OpeningBurst, "N"),
                TeamTactics.None);
            r.ApplyStatMod(9, StatKind.AttackCooldown, 0.85f, 30); // after the ctor (it clears statuses)

            Assert.AreEqual(Tun.SkirmishAttackCooldownMul, r.TacticAttackCdMul, "fixture: Skirmish (ranged)");
            Assert.AreEqual(Tun.BurstAttackCooldownMul, r.TacticPhaseAttackCdMul, "fixture: burst phase");
            Assert.AreEqual((float)(1f - 0.1f), r.LeaderAttackCdMul);

            sim.Tick(); // R attacks E: its cooldown = the product at the attack
            float expected = 1f * 0.85f;
            expected *= Tun.SkirmishAttackCooldownMul;
            expected *= Tun.BurstAttackCooldownMul;
            expected *= (float)(1f - 0.1f);
            Assert.AreEqual(expected, r.AttackCooldownRemaining, 1e-5f, "StatMod × Skirmish × burst × M1");
        }

        // ── B4: not retroactive, skill cooldowns untouched ───────────────

        [Test]
        public void BloodScent_RunningCooldownNotRescaled_NextAttackShorter()
        {
            HeroCombatant l = Unit("L", 0, -2000f, range: 1f);
            HeroCombatant b = Unit("B", 0, 0f, cooldown: 1f);
            HeroCombatant e = Unit("E", 1, 300f, maxHp: 10000f, currentHp: 6000f, range: 1f);
            l.LeaderTrait = Shipped(LeaderEffectType.BloodScent);
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(l, b, e), LeaderOnly("L"), TeamTactics.None, rec);

            sim.Tick();
            Assert.AreEqual(1f, b.AttackCooldownRemaining, "B4 off: the full interval");
            e.CurrentHp = 4000f;
            sim.Tick();
            Assert.AreEqual((float)(1f - 0.08f), b.LeaderAttackCdMul, "fixture: on from this tick");
            Assert.AreEqual(1f - Dt, b.AttackCooldownRemaining, 1e-5f, "the running cooldown is not rescaled");

            for (int i = 0; i < 60 && rec.HitsBy(b).Count < 2; i++) sim.Tick();
            Assert.AreEqual(2, rec.HitsBy(b).Count);
            Assert.AreEqual((float)(1f - 0.08f), b.AttackCooldownRemaining, 1e-6f, "the next attack uses 0.92");
        }

        [Test]
        public void BloodScent_SkillCooldownUnchanged()
        {
            HeroCombatant l = Unit("L", 0, -2000f, range: 1f);
            HeroCombatant c = Unit("C", 0, 0f, cooldown: 1f);
            HeroCombatant e = Unit("E", 1, 300f, maxHp: 10000f, currentHp: 4000f, range: 1f);
            Equip(c, Tagged(1, SkillTag.Strike, cooldown: 10f));
            l.LeaderTrait = Shipped(LeaderEffectType.BloodScent);
            var rec = new LeaderRecorder();
            LeaderSim(Units(l, c, e), LeaderOnly("L"), TeamTactics.None, rec).Tick();

            Assert.AreEqual(1, rec.Casts.Count, "fixture: C cast on tick 1");
            Assert.AreEqual((float)(1f - 0.08f), c.LeaderAttackCdMul, "fixture: B4 on from the round start");
            Assert.AreEqual(10f, c.Skills[0].CooldownRemaining, "the skill cooldown is not shortened");
            Assert.AreEqual((float)(1f - 0.08f), c.AttackCooldownRemaining, 1e-6f, "only the action beat is");
        }
    }
}
