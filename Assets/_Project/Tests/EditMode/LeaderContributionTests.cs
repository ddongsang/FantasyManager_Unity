using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEngine;
using static FantasyManager.Tests.EditMode.SkillTestSupport;
using static FantasyManager.Tests.EditMode.LeaderTestSupport;
using Object = UnityEngine.Object;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// deck-leader spec §11.1 LeaderContributionTests — the §8.6 observer amounts from the sim (given = r × term × T,
    /// taken = damage without the leader factor − actual, KillHeal = actual heal) and subjects, and MatchStatsCollector:
    /// Team0 leaders only, one row per
    /// leader (original + interim), zero rows still shown, the composite forwards ILeaderObserver, and the full
    /// MatchController path registers the round leaders.
    /// </summary>
    public class LeaderContributionTests
    {
        private const float Rel = 1e-5f;

        // ── sim amounts (§8.6 table) ─────────────────────────────────────

        private static (float damage, LeaderRecorder rec) OneHit(LeaderTraitDef attackerTrait, LeaderTraitDef targetTrait,
            float targetHp = 100000f)
        {
            HeroCombatant a = Unit("A", 0, 0f);
            HeroCombatant t = Unit("T", 1, 300f, maxHp: 100000f, currentHp: targetHp, range: 1f);
            a.LeaderTrait = attackerTrait;
            t.LeaderTrait = targetTrait;
            var rec = new LeaderRecorder();
            CombatSimulation sim = LeaderSim(Units(a, t), LeaderOnly("A"), LeaderOnly("T"), rec);
            sim.Tick();
            return (rec.HitsBy(a)[0].Damage, rec);
        }

        [Test]
        public void GivenAmount_IsRolledTimesTheLeaderTerm()
        {
            float rolled = OneHit(null, null).damage;

            var melee = OneHit(Def(LeaderEffectType.MeleeDamageUp, 0.08f), null);
            List<float> m = melee.rec.LeaderAmounts(LeaderEffectType.MeleeDamageUp);
            Assert.AreEqual(1, m.Count);
            Assert.AreEqual(rolled * 0.08f, m[0], rolled * Rel);
            Assert.AreEqual("A", melee.rec.Leader[0].leader.HeroId, "the attacker's team leader");
            Assert.AreEqual("A", melee.rec.Leader[0].subject.HeroId, "subject = the attacker");
            Assert.AreEqual(0, melee.rec.Procs.Count, "damage-multiplier effects have no proc");

            var exec = OneHit(Def(LeaderEffectType.ExecuteDamageUp, 0.5f, 0.1f), null, targetHp: 40000f);
            Assert.AreEqual(rolled * 0.1f, exec.rec.LeaderAmounts(LeaderEffectType.ExecuteDamageUp)[0], rolled * Rel);
        }

        [Test]
        public void TakenAmount_IsRolledTimesTheAbsoluteTerm()
        {
            float rolled = OneHit(null, null).damage;

            var aura = OneHit(null, Def(LeaderEffectType.LeaderAuraTakenDown, 400f, 0.1f)); // T is its own leader (distance 0)
            AssertNear(rolled * 0.9f, aura.damage, "−0.1 taken");
            List<float> amounts = aura.rec.LeaderAmounts(LeaderEffectType.LeaderAuraTakenDown);
            Assert.AreEqual(1, amounts.Count);
            Assert.AreEqual(rolled * 0.1f, amounts[0], rolled * Rel, "prevented = rolled × 1 × 1 × (1 − 0.9)");
            Assert.AreEqual("T", aura.rec.Leader[0].leader.HeroId, "the target's team leader");
            Assert.AreEqual("T", aura.rec.Leader[0].subject.HeroId, "subject = the hit ally");
        }

        // §8.6 with both sides on one hit: given amount = r × g × T; taken amount = r × (1 + G) × T_except × (1 − f).
        [Test]
        public void Amounts_GivenAndTakenOnOneHit_UseTheProductFormula()
        {
            float rolled = OneHit(null, null).damage;
            var both = OneHit(Def(LeaderEffectType.MeleeDamageUp, 0.08f), Def(LeaderEffectType.LeaderAuraTakenDown, 400f, 0.1f));

            AssertNear(rolled * (1f + 0.08f) * (1f - 0.1f), both.damage, "final = r × 1.08 × 0.9");
            float given = both.rec.LeaderAmounts(LeaderEffectType.MeleeDamageUp)[0];
            float prevented = both.rec.LeaderAmounts(LeaderEffectType.LeaderAuraTakenDown)[0];
            AssertNear(rolled * 0.08f * 0.9f, given, "added = r × 0.08 × T(0.9)");
            AssertNear(rolled * 1.08f * 0.1f, prevented, "prevented = damage without the aura − actual");
            AssertNear(rolled * 1.08f - both.damage, prevented, "…the same as the difference");
        }

        private static void AssertNear(float expected, float actual, string msg) =>
            Assert.AreEqual(expected, actual, Math.Abs(expected) * Rel, msg);

        [Test]
        public void KillHealAmount_IsTheActualHeal_Capped()
        {
            HeroCombatant k = Unit("K", 0, 0f, maxHp: 1000f, currentHp: 950f);
            HeroCombatant t = Unit("T", 1, 100f, maxHp: 1f, range: 1f);
            k.LeaderTrait = Def(LeaderEffectType.KillHeal, 0.1f);
            var rec = new LeaderRecorder();
            LeaderSim(Units(k, t), LeaderOnly("K"), TeamTactics.None, rec).Tick();
            Assert.AreEqual(1000f, k.CurrentHp);
            Assert.AreEqual(50f, rec.LeaderAmounts(LeaderEffectType.KillHeal)[0], 1e-3f, "100 offered, 50 restored");
        }

        [Test]
        public void BothTeamsFire_ConsumersFilter()
        {
            HeroCombatant a = Unit("A", 0, 0f);
            HeroCombatant b = Unit("B", 1, 300f);
            a.LeaderTrait = Def(LeaderEffectType.MeleeDamageUp, 0.08f);
            b.LeaderTrait = Def(LeaderEffectType.MeleeDamageUp, 0.08f);
            var rec = new LeaderRecorder();
            var stats = new MatchStatsCollector(new[] { a });
            LeaderSim(Units(a, b), LeaderOnly("A"), LeaderOnly("B"), new CompositeSimObserver(rec, stats)).Tick();

            Assert.AreEqual(2, rec.LeaderAmounts(LeaderEffectType.MeleeDamageUp).Count, "the sim fires for both teams");
            MatchStatsSnapshot s = stats.Snapshot(1f, 1, 3);
            Assert.AreEqual(1, s.LeaderContributions.Count, "the collector keeps Team0 only (D8)");
            Assert.AreEqual("A", s.LeaderContributions[0].HeroId);
            float team0Amount = ReferenceEquals(rec.Leader[0].leader, a) ? rec.Leader[0].amount : rec.Leader[1].amount;
            Assert.AreEqual(team0Amount, s.LeaderContributions[0].Amount, 1e-4f);
        }

        // ── MatchStatsCollector ──────────────────────────────────────────

        private static HeroCombatant Hero(string id, int team, LeaderEffectType type)
        {
            HeroCombatant h = Unit(id, team, 0f);
            h.LeaderTrait = Def(type, id: (int)type);
            return h;
        }

        [Test]
        public void Collector_RowPerLeader_ZeroShown_InterimFlag_Team0Only()
        {
            HeroCombatant orig = Hero("orig", 0, LeaderEffectType.OpeningRush);
            HeroCombatant interim = Hero("interim", 0, LeaderEffectType.HealReceivedUp);
            HeroCombatant other = Hero("other", 0, LeaderEffectType.KillHeal);
            HeroCombatant enemy = Hero("enemy", 1, LeaderEffectType.KillHeal);
            var stats = new MatchStatsCollector(new[] { orig, interim, other });

            stats.NoteRoundLeader(orig, false);
            stats.NoteRoundLeader(orig, false);          // round 2, same leader → still one row
            stats.NoteRoundLeader(interim, true);
            stats.NoteRoundLeader(enemy, false);         // not Team0 → ignored
            stats.NoteRoundLeader(null, false);
            stats.OnLeaderEffect(orig, other, LeaderEffectType.OpeningRush, 12.5f);
            stats.OnLeaderEffect(orig, orig, LeaderEffectType.OpeningRush, 7.5f);
            stats.OnLeaderEffect(enemy, enemy, LeaderEffectType.KillHeal, 999f);
            stats.OnLeaderProc(orig, orig, LeaderEffectType.OpeningRush); // procs never count

            List<LeaderContributionStat> rows = stats.Snapshot(1f, 2, 3).LeaderContributions;
            Assert.AreEqual(2, rows.Count, "original + interim; 'other' never led");
            Assert.AreEqual("orig", rows[0].HeroId);
            Assert.AreEqual(LeaderEffectType.OpeningRush, rows[0].Effect);
            Assert.AreEqual((int)LeaderEffectType.OpeningRush, rows[0].LeaderTraitId);
            Assert.IsFalse(rows[0].IsInterim);
            Assert.AreEqual(20f, rows[0].Amount, 1e-5f, "accumulated");
            Assert.AreEqual("interim", rows[1].HeroId);
            Assert.IsTrue(rows[1].IsInterim);
            Assert.AreEqual(0f, rows[1].Amount, "a zero contribution still has its row");
        }

        [Test]
        public void Collector_NoLeader_EmptyListNeverNull()
        {
            var stats = new MatchStatsCollector(new[] { Unit("a", 0, 0f) });
            stats.NoteRoundLeader(Unit("a", 0, 0f), false); // not a ctor hero (different instance)
            Assert.IsNotNull(stats.Snapshot(0f, 0, 3).LeaderContributions);
            Assert.AreEqual(0, stats.Snapshot(0f, 0, 3).LeaderContributions.Count);
        }

        [Test]
        public void Composite_ForwardsLeaderEffects_ToBoth()
        {
            var first = new LeaderRecorder();
            var second = new LeaderRecorder();
            HeroCombatant l = Unit("L", 0, 0f);
            HeroCombatant s = Unit("S", 0, 0f);
            new CompositeSimObserver(first, second).OnLeaderEffect(l, s, LeaderEffectType.GuardOath, 3f);
            new CompositeSimObserver(null, second).OnLeaderEffect(l, s, LeaderEffectType.GuardOath, 4f);
            Assert.AreEqual(1, first.Leader.Count);
            Assert.AreEqual(2, second.Leader.Count);
            Assert.AreSame(s, second.Leader[1].subject);

            new CompositeSimObserver(first, second).OnLeaderProc(l, s, LeaderEffectType.KillHeal);
            Assert.AreEqual(1, first.Procs.Count);
            Assert.AreEqual(1, second.Procs.Count);
            Assert.AreSame(s, first.Procs[0].subject);
        }

        // ── MatchController path: original leader falls → interim leader → two rows ──

        [Test]
        public void Controller_RegistersRoundLeaders_OriginalAndInterim()
        {
            var go = new GameObject("MatchController");
            try
            {
                MatchController c = go.AddComponent<MatchController>();
                FakeGameData data = MetaUiTestSupport.StandardProvider();
                data.Add(new LeaderTraitData { Id = 1, DisplayName = "선봉 맹세", EffectType = "MeleeDamageUp", Param1 = 0.08f });
                data.Add(new EnemyPresetData
                {
                    Id = 1, EnemyMoveTactic = "ForcedMarch", EnemyOpTactic = "FocusFire",
                    Slot0_CharId = MetaUiTestSupport.WarriorCharId, Slot0_PosX = 500f, Slot0_PosY = 0f,
                    Slot1_CharId = MetaUiTestSupport.ArcherCharId, Slot1_PosX = 700f, Slot1_PosY = 200f,
                });
                HeroCollection heroes = MetaUiTestSupport.Collection(
                    ("war", MetaUiTestSupport.WarriorCharId), ("arc", MetaUiTestSupport.ArcherCharId));
                var lineup = new List<LineupEntryData>
                {
                    new LineupEntryData { HeroId = "war", PosX = -300f, PosY = 0f },
                    new LineupEntryData { HeroId = "arc", PosX = -500f, PosY = 200f },
                };
                var cfg = new MatchConfig { MaxRounds = 2, RoundLengthSeconds = 2f, TickRateHz = 30f, TacticEditSeconds = 30f };
                MatchSetup setup = MatchAssembler.Build(data, heroes, lineup, 5, cfg, null, null, "war");
                Assert.IsNotNull(setup.Team0[0].LeaderTrait, "every hero's trait resolved at assembly (MakeHero trait 1)");
                Assert.IsNotNull(setup.Team0[1].LeaderTrait);

                var stats = new MatchStatsCollector(setup.Team0);
                Assert.IsTrue(c.Begin(setup, stats, data, null, null, true, stats));
                c.Step(0.5f);                    // round 1 under way with "war" as leader
                setup.Team0[0].CurrentHp = 0f;   // …then the leader falls

                for (int guard = 0; guard < 5000 && c.State != MatchState.MatchEnd; guard++)
                {
                    if (c.State == MatchState.TacticEdit) c.EndTacticEdit(); // no pick → auto interim "arc"
                    else c.Step(0.5f);
                }
                Assert.AreEqual(MatchState.MatchEnd, c.State);

                List<LeaderContributionStat> rows = c.Stats.LeaderContributions;
                Assert.AreEqual(2, rows.Count);
                Assert.AreEqual("war", rows[0].HeroId);
                Assert.IsFalse(rows[0].IsInterim);
                Assert.AreEqual(LeaderEffectType.MeleeDamageUp, rows[0].Effect);
                Assert.AreEqual(1, rows[0].LeaderTraitId);
                Assert.AreEqual("arc", rows[1].HeroId);
                Assert.IsTrue(rows[1].IsInterim);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
