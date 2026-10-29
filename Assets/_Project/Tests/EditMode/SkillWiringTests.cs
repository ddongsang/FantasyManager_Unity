using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using FantasyManager.Meta;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// skills spec §3.4 / §8.3 / §9 / §13.6 wiring: CompositeSimObserver forwards ISkillObserver to the children
    /// that implement it, MatchStatsCollector counts skill hits + DoT ticks (raw, evades excluded, DoT credited
    /// to the source — ✅Q3), the sim casts its observer once (an ISimObserver-only observer still works), and
    /// MatchAssembler attaches skills to both teams and recomputes the per-slot auto flag on Build and TacticEdit.
    /// </summary>
    public class SkillWiringTests
    {
        private sealed class SimOnlyObserver : ISimObserver
        {
            public int Resolved;
            public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds) { }
            public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result) => Resolved++;
            public void OnHeroDied(HeroCombatant hero) { }
        }

        [Test]
        public void Composite_ForwardsSkillEvents_ToSkillAwareChildrenOnly()
        {
            var skillChild = new SkillRecorder();
            var simOnly = new SimOnlyObserver();
            var composite = new CompositeSimObserver(simOnly, skillChild);
            HeroCombatant a = Unit("a", 0, 0f);
            HeroCombatant t = Unit("t", 1, 0f);
            SkillDef s = Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)));
            var hit = new AttackResult { Damage = 12f };

            composite.OnSkillCast(a, SkillSlotKind.Class, s, t, 0.5f);
            composite.OnSkillDetonated(a, s, new SimVec2(1f, 2f));
            composite.OnSkillHit(a, t, s, in hit);
            composite.OnHealed(a, a, s, 3f);
            composite.OnStatusApplied(t, StatusKind.Slow, s, 90);
            composite.OnStatusEnded(t, StatusKind.Slow);
            composite.OnDotTick(a, t, 4f);
            composite.OnDamageTaken(t, 3f, 1f);

            Assert.AreEqual(1, skillChild.Casts.Count);
            Assert.AreEqual(SkillSlotKind.Class, skillChild.Casts[0].kind);
            Assert.AreEqual(1, skillChild.Detonations.Count);
            Assert.AreEqual(1, skillChild.Hits.Count);
            Assert.AreEqual(1, skillChild.Heals.Count);
            Assert.AreEqual(1, skillChild.StatusApplied.Count);
            Assert.AreEqual(1, skillChild.StatusEnded.Count);
            Assert.AreEqual(1, skillChild.Dots.Count);
            Assert.AreEqual(1, skillChild.DamageTaken.Count);
            Assert.AreEqual(3f, skillChild.DamageTaken[0].hpLost);
            Assert.AreEqual(1f, skillChild.DamageTaken[0].absorbed);
            Assert.DoesNotThrow(() => new CompositeSimObserver(null, null).OnSkillHit(a, t, s, in hit));
        }

        [Test]
        public void Sim_ObserverWithoutSkillInterface_StillRuns()
        {
            HeroCombatant a = Unit("a", 0, 0f, cooldown: 1f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            Equip(a, Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)), cooldown: 5f));
            var obs = new SimOnlyObserver();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, obs);

            Assert.DoesNotThrow(() => Run(sim, null, 120));
            Assert.Greater(obs.Resolved, 0);
            Assert.Less(t.CurrentHp, t.Stats.MaxHp);
        }

        [Test]
        public void Stats_CountSkillHitsAndDot_RawEvadesExcluded_DotToSource()
        {
            HeroCombatant mine = Unit("m", 0, 0f);
            HeroCombatant other = Unit("o", 0, 0f);
            HeroCombatant enemy = Unit("e", 1, 0f);
            var stats = new MatchStatsCollector(new List<HeroCombatant> { mine, other });
            SkillDef s = Skill(1, Fxs(Fx(SkillEffectType.Damage, power: 1f)));

            var hit = new AttackResult { Damage = 100f };
            var evaded = new AttackResult { Evaded = true };
            stats.OnSkillHit(mine, enemy, s, in hit);
            stats.OnSkillHit(mine, enemy, s, in evaded);
            stats.OnDotTick(other, enemy, 30f);
            stats.OnDotTick(enemy, mine, 7f);
            stats.OnHealed(mine, other, s, 500f); // not counted
            stats.OnDamageTaken(enemy, 99f, 1f);  // not counted (stats use raw damage from Hit/Dot/Resolved)
            var basic = new AttackResult { Damage = 10f };
            stats.OnAttackResolved(other, enemy, in basic);

            MatchStatsSnapshot snap = stats.Snapshot(10f, 1, 3);
            Assert.AreEqual(140f, snap.Team0DamageDealt);
            Assert.AreEqual(7f, snap.Team0DamageTaken);
            Assert.AreEqual("m", snap.MvpHeroId);
            Assert.AreEqual(100f, snap.MvpDamage);
        }

        [Test]
        public void Stats_ThroughComposite_InARealSim()
        {
            HeroCombatant a = Unit("a", 0, 0f, attack: 100f);
            HeroCombatant t = Unit("t", 1, 300f, range: 0f);
            Equip(a, Skill(6, Fxs(Fx(SkillEffectType.Damage, power: 1f), Fx(SkillEffectType.DoT, power: 0.3f, duration: 4f))));
            var stats = new MatchStatsCollector(new List<HeroCombatant> { a });
            var rec = new SkillRecorder();
            CombatSimulation sim = Sim(new List<HeroCombatant> { a, t }, new CompositeSimObserver(rec, stats));

            Run(sim, null, 200);

            float expected = 0f;
            foreach (var h in rec.Hits) if (!h.result.Evaded) expected += h.result.Damage;
            foreach (var d in rec.Dots) expected += d.damage;
            Assert.AreEqual(8, rec.Dots.Count);
            Assert.AreEqual(expected, stats.Snapshot(1f, 1, 1).Team0DamageDealt, 1e-3f);
        }

        // ── MatchAssembler (§3.4 / §8.3 TacticEdit recompute) ────────────

        private static FakeGameData Data()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(new HeroClassData { Id = 1, ClassId = "Warrior", BaseAttackRange = 200f, BaseCritMultiplier = 1.5f, ClassSkillId = 201 });
            data.Add(new HeroClassData { Id = 3, ClassId = "Archer", BaseAttackRange = 700f, BaseCritMultiplier = 1.5f, ProjectileSpeed = 1400f, ClassSkillId = 202 });
            data.Add(new TacticActionData { Id = 4, Category = "GeneticSkill", TargetSelector = "Default", DisplayName = "유전 스킬 사용" });
            data.Add(ShippedRows());
            return data;
        }

        private static MatchConfig Cfg() => new MatchConfig
        {
            MaxRounds = 3, RoundLengthSeconds = 3f, TickRateHz = 30f, TacticEditSeconds = 30f,
        };

        [Test]
        public void Assembler_AttachesSkillsToBothTeams_AndRecomputesAutoOnTacticEdit()
        {
            FakeGameData data = Data();
            HeroCollection heroes = MetaUiTestSupport.Collection(("war", MetaUiTestSupport.WarriorCharId), ("arc", MetaUiTestSupport.ArcherCharId));
            var draft = new DeckPresetData { InUse = true, Heroes = LineupDefaults.AutoFill(data, heroes) };

            MatchSetup setup = MatchAssembler.Build(data, heroes, draft.Heroes, 7, Cfg());

            HeroCombatant war = setup.Team0.Find(c => c.HeroId == "war");
            Assert.AreEqual(3, war.Skills[0].Def.Id, "MakeHero expresses skill 3");
            Assert.AreEqual(201, war.Skills[1].Def.Id);
            Assert.IsTrue(war.Skills[0].AutoEnabled);
            Assert.IsTrue(war.Skills[1].AutoEnabled);
            Assert.AreSame(war.Skills[0].Def, setup.Team0.Find(c => c.HeroId == "arc").Skills[0].Def, "one catalog per match");
            Assert.IsNotEmpty(setup.Team1);
            Assert.IsTrue(setup.Team1.TrueForAll(c => c.Skills[1].Def != null && c.Skills[1].Def.Id >= 201),
                "enemies (mirror fallback) carry their class skill too");

            // TacticEdit: add a GeneticSkill action slot to the warrior → genetic auto off, class auto stays.
            DeckPresetData edited = draft.DeepCopy();
            LineupEntryData entry = edited.Heroes.Find(h => h.HeroId == "war");
            entry.TacticSlots.Add(new TacticSlotData
            {
                SlotIndex = 2, ConditionId = 0, ConditionTarget = "Self", ActionId = 4, Enabled = true, UtilityScore = 1f,
            });
            Assert.IsTrue(MatchAssembler.ApplyTactics(data, setup, edited));

            Assert.IsFalse(war.Skills[0].AutoEnabled, "recomputed on the TacticEdit path");
            Assert.IsTrue(war.Skills[1].AutoEnabled);

            // Build with the same draft resolves identically (shared ApplyEntryAi).
            MatchSetup built = MatchAssembler.Build(data, heroes, edited.Heroes, 7, Cfg());
            Assert.IsFalse(built.Team0.Find(c => c.HeroId == "war").Skills[0].AutoEnabled);
        }

        [Test]
        public void Assembler_NoSkillTable_NoSkills()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            HeroCollection heroes = MetaUiTestSupport.Collection(("war", MetaUiTestSupport.WarriorCharId));

            MatchSetup setup = MatchAssembler.Build(data, heroes, 7, Cfg());

            foreach (HeroCombatant c in setup.Team0) Assert.IsFalse(c.HasAnySkill);
            foreach (HeroCombatant c in setup.Team1) Assert.IsFalse(c.HasAnySkill);
        }
    }
}
