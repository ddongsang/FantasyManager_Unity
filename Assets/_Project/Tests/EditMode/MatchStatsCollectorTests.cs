using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// rewards-season spec §6 / §15 — MatchStatsCollector (evades excluded, raw damage, team sums,
    /// MVP tie/zero rules), rounds played via MatchController, and the observer-never-affects-the-sim
    /// determinism regression (Composite(view?, stats) vs null observer).
    /// </summary>
    public class MatchStatsCollectorTests
    {
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;

        private static HeroCombatant Hero(string id, int team, SimVec2 pos, float maxHp = 300f, float attack = 60f,
            float range = 200f, float evade = 0f)
        {
            var stats = new CombatStats(maxHp, attack, 10f, 120f, range, evade, 20f, 1.5f, 1f);
            return new HeroCombatant
            {
                HeroId = id, TeamId = team, ClassId = "Test", DisplayName = id,
                Stats = stats, CurrentHp = stats.MaxHp, Position = pos,
            };
        }

        private static AttackResult Hit(float damage) => new AttackResult { Evaded = false, Damage = damage };
        private static AttackResult Miss() => new AttackResult { Evaded = true, Damage = 0f };

        // ── collector rules ──────────────────────────────────────────────

        [Test]
        public void Evades_AreNotCounted()
        {
            HeroCombatant a = Hero("a", 0, default), e = Hero("e", 1, default);
            var stats = new MatchStatsCollector(new[] { a });

            AttackResult miss = Miss();
            stats.OnAttackResolved(a, e, in miss);
            stats.OnAttackResolved(e, a, in miss);

            MatchStatsSnapshot s = stats.Snapshot(1f, 1, 3);
            Assert.AreEqual(0f, s.Team0DamageDealt);
            Assert.AreEqual(0f, s.Team0DamageTaken);
            Assert.IsNull(s.MvpHeroId);
        }

        [Test]
        public void TeamSums_AreSplitByTeam_RawDamage()
        {
            HeroCombatant a = Hero("a", 0, default), b = Hero("b", 0, default);
            HeroCombatant e1 = Hero("e1", 1, default), e2 = Hero("e2", 1, default);
            var stats = new MatchStatsCollector(new[] { a, b });

            AttackResult h30 = Hit(30f), h20 = Hit(20f), h45 = Hit(45f), h7 = Hit(7f);
            stats.OnAttackResolved(a, e1, in h30);   // Team0 dealt 30 (overkill irrelevant: raw value)
            stats.OnAttackResolved(b, e2, in h20);   // Team0 dealt 20
            stats.OnAttackResolved(e1, a, in h45);   // Team0 taken 45
            stats.OnAttackResolved(e2, b, in h7);    // Team0 taken 7
            stats.OnAttackResolved(e1, e2, in h30);  // Team1 vs Team1: nobody's stat

            MatchStatsSnapshot s = stats.Snapshot(12.5f, 2, 3);
            Assert.AreEqual(50f, s.Team0DamageDealt, 1e-4f);
            Assert.AreEqual(52f, s.Team0DamageTaken, 1e-4f);
            Assert.AreEqual(12.5f, s.BattleSeconds);
            Assert.AreEqual(2, s.RoundsPlayed);
            Assert.AreEqual(3, s.MaxRounds);
            Assert.AreEqual("a", s.MvpHeroId);
            Assert.AreEqual(30f, s.MvpDamage, 1e-4f);
        }

        [Test]
        public void Mvp_Tie_FirstInTeam0AssemblyOrder()
        {
            HeroCombatant a = Hero("a", 0, default), b = Hero("b", 0, default), e = Hero("e", 1, default);
            var stats = new MatchStatsCollector(new[] { a, b });

            AttackResult h = Hit(25f);
            stats.OnAttackResolved(b, e, in h); // b hits first, but a is earlier in assembly order
            stats.OnAttackResolved(a, e, in h);

            Assert.AreEqual("a", stats.Snapshot(1f, 1, 1).MvpHeroId);
        }

        [Test]
        public void Mvp_AllZero_IsNull()
        {
            HeroCombatant a = Hero("a", 0, default);
            var stats = new MatchStatsCollector(new[] { a });
            MatchStatsSnapshot s = stats.Snapshot(0f, 0, 3);
            Assert.IsNull(s.MvpHeroId);
            Assert.AreEqual(0f, s.MvpDamage);
        }

        [Test]
        public void EnemyDamage_NeverMakesATeam0Mvp()
        {
            HeroCombatant a = Hero("a", 0, default), e = Hero("e", 1, default);
            var stats = new MatchStatsCollector(new[] { a });

            AttackResult enemyHit = Hit(500f);
            stats.OnAttackResolved(e, a, in enemyHit);
            Assert.IsNull(stats.Snapshot(1f, 1, 1).MvpHeroId, "an enemy's damage never makes a Team0 MVP");
        }

        // ── rounds played / battle seconds via the controller ────────────

        private static FakeGameData Data()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(new EnemyPresetData
            {
                Id = 1, EnemyMoveTactic = "ForcedMarch", EnemyOpTactic = "FocusFire",
                Slot0_CharId = MetaUiTestSupport.WarriorCharId, Slot0_PosX = 500f, Slot0_PosY = 0f,
                Slot0_Position = "HoldLine", Slot0_Target = "Nearest", Slot0_Reaction = "Independent",
            });
            data.Add(new TeamInstructionData { Id = 1, Category = "Move", Value = "ForcedMarch", DisplayName = "강행군" });
            return data;
        }

        private static MatchSetup Setup(FakeGameData data, int maxRounds)
        {
            HeroCollection heroes = MetaUiTestSupport.Collection(("war", MetaUiTestSupport.WarriorCharId));
            var draft = new DeckPresetData { InUse = true, Heroes = LineupDefaults.AutoFill(data, heroes) };
            var cfg = new MatchConfig { MaxRounds = maxRounds, RoundLengthSeconds = 2f, TickRateHz = 30f, TacticEditSeconds = 30f };
            return MatchAssembler.Build(data, heroes, draft.Heroes, 77, cfg, draft.MoveTactic, draft.OpTactic);
        }

        private static void WithController(Action<MatchController> body)
        {
            var go = new GameObject("MatchController");
            try { body(go.AddComponent<MatchController>()); }
            finally { Object.DestroyImmediate(go); }
        }

        private static void RunToEnd(MatchController c)
        {
            for (int guard = 0; guard < 5000 && c.State != MatchState.MatchEnd; guard++)
            {
                if (c.State == MatchState.TacticEdit) c.EndTacticEdit();
                else c.Step(0.5f);
            }
            Assert.AreEqual(MatchState.MatchEnd, c.State);
        }

        [Test]
        public void RoundsPlayed_FullMatch_IsMaxRounds_AndBattleSecondsSumsRounds()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Setup(data, maxRounds: 2);
                var stats = new MatchStatsCollector(setup.Team0);
                Assert.IsTrue(c.Begin(setup, new CompositeSimObserver(null, stats), data, null, null, true, stats));

                Assert.IsNull(c.Stats, "built only at MatchEnd");
                RunToEnd(c);

                MatchStatsSnapshot s = c.Stats;
                Assert.IsNotNull(s);
                Assert.AreEqual(2, s.RoundsPlayed);
                Assert.AreEqual(2, s.MaxRounds);
                Assert.AreEqual(4f, s.BattleSeconds, 0.2f, "two 2 s rounds");
            });
        }

        [Test]
        public void RoundsPlayed_EarlyWipe_CountsOnlyPlayedRounds()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Setup(data, maxRounds: 3);
                foreach (HeroCombatant enemy in setup.Team1) enemy.CurrentHp = 0f; // wiped on the first tick
                var stats = new MatchStatsCollector(setup.Team0);
                Assert.IsTrue(c.Begin(setup, stats, data, null, null, true, stats));

                RunToEnd(c);

                Assert.AreEqual(1, c.Stats.RoundsPlayed);
                Assert.AreEqual(3, c.Stats.MaxRounds);
                Assert.Less(c.Stats.BattleSeconds, 1f);
            });
        }

        [Test]
        public void NoCollector_StatsStayNull()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                Assert.IsTrue(c.Begin(Setup(data, 1), null, data, null, null, true));
                RunToEnd(c);
                Assert.IsNull(c.Stats);
            });
        }

        // ── determinism regression: the observer is a pure side channel ──

        private static RoundResult RunScenario(Func<List<HeroCombatant>, ISimObserver> makeObserver)
        {
            var combatants = new List<HeroCombatant>
            {
                Hero("h-a1", 0, new SimVec2(0f, 0f), evade: 15f),
                Hero("h-a2", 0, new SimVec2(0f, 50f), evade: 15f),
                Hero("h-b1", 1, new SimVec2(300f, 0f), attack: 55f, evade: 10f),
                Hero("h-b2", 1, new SimVec2(300f, 50f), attack: 55f, evade: 10f),
            };
            ISimObserver observer = makeObserver?.Invoke(combatants);
            var sim = new CombatSimulation(combatants, CombatRng.ForRound(77, 1), TickInterval, RoundLength, observer);
            return sim.RunToEnd();
        }

        [Test]
        public void CompositeWithStats_DoesNotChangeRoundResult()
        {
            RoundResult baseline = RunScenario(null);
            RoundResult composite = RunScenario(list =>
                new CompositeSimObserver(null, new MatchStatsCollector(list.GetRange(0, 2))));

            Assert.AreEqual(baseline.Reason, composite.Reason);
            Assert.AreEqual(baseline.TickCount, composite.TickCount);
            Assert.AreEqual(baseline.ElapsedSeconds, composite.ElapsedSeconds);
            Assert.AreEqual(baseline.Team0SurvivingHp, composite.Team0SurvivingHp);
            Assert.AreEqual(baseline.Team1SurvivingHp, composite.Team1SurvivingHp);
            Assert.AreEqual(baseline.WinningTeam, composite.WinningTeam);
        }

        [Test]
        public void Composite_ForwardsToBoth_AndSkipsNull()
        {
            var first = new CountingObserver();
            var second = new CountingObserver();
            HeroCombatant a = Hero("a", 0, default), e = Hero("e", 1, default);
            AttackResult h = Hit(1f);

            var both = new CompositeSimObserver(first, second);
            both.OnAttackResolved(a, e, in h);
            both.OnHeroDied(e);
            Assert.AreEqual(1, first.Attacks);
            Assert.AreEqual(1, second.Attacks);
            Assert.AreEqual(1, first.Deaths);
            Assert.AreEqual(1, second.Deaths);

            var oneNull = new CompositeSimObserver(null, second);
            oneNull.OnAttackResolved(a, e, in h);
            oneNull.OnHeroDied(e);
            Assert.AreEqual(2, second.Attacks);
            Assert.AreEqual(2, second.Deaths);
        }

        [Test]
        public void Composite_ForwardsAttackStarted_AndSkipsNull()
        {
            var first = new CountingObserver();
            var second = new CountingObserver();
            HeroCombatant a = Hero("a", 0, default), e = Hero("e", 1, default);

            new CompositeSimObserver(first, second).OnAttackStarted(a, e, 0.4f);
            Assert.AreEqual(1, first.Started);
            Assert.AreEqual(1, second.Started);
            Assert.AreEqual(0.4f, second.LastFlightSeconds);

            new CompositeSimObserver(null, second).OnAttackStarted(a, e, 0f);
            Assert.AreEqual(2, second.Started);
        }

        // combat-projectile §4/§9 — a projectile that fizzles (target killed in flight) adds NO damage:
        // the collector counts only Resolved, and a fizzle never fires Resolved.
        [Test]
        public void Fizzle_IsNotCounted()
        {
            // a-archer (Team0, ranged, slow) launches at t on tick 1; m-melee (Team0) then kills t the
            // same tick (processing order: MoveSpeed tie → HeroId). The arrow lands on a corpse.
            var archerStats = new CombatStats(1000f, 50f, 0f, 0f, 1000f, 0f, 0f, 1f, 1000f, projectileSpeed: 40f);
            var meleeStats = new CombatStats(1000f, 1000f, 0f, 0f, 50f, 0f, 0f, 1f, 1000f);
            var dummyStats = new CombatStats(10f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1000f);
            var farStats = new CombatStats(1000f, 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1000f);
            var archer = new HeroCombatant { HeroId = "a-archer", TeamId = 0, ClassId = "Test", DisplayName = "a", Stats = archerStats, CurrentHp = 1000f, Position = new SimVec2(0f, 0f) };
            var melee = new HeroCombatant { HeroId = "m-melee", TeamId = 0, ClassId = "Test", DisplayName = "m", Stats = meleeStats, CurrentHp = 1000f, Position = new SimVec2(301f, 5f) };
            var target = new HeroCombatant { HeroId = "t", TeamId = 1, ClassId = "Test", DisplayName = "t", Stats = dummyStats, CurrentHp = 10f, Position = new SimVec2(301f, 0f) };
            var far = new HeroCombatant { HeroId = "x", TeamId = 1, ClassId = "Test", DisplayName = "x", Stats = farStats, CurrentHp = 1000f, Position = new SimVec2(5000f, 0f) };
            var combatants = new List<HeroCombatant> { archer, melee, target, far };

            var collector = new MatchStatsCollector(new[] { archer, melee });
            var counter = new CountingObserver();
            var sim = new CombatSimulation(combatants, CombatRng.ForRound(3, 1), TickInterval, RoundLength,
                new CompositeSimObserver(counter, collector));
            sim.RunToEnd();

            Assert.IsFalse(target.IsAlive);
            Assert.AreSame(melee, target.LastKilledBy);
            Assert.AreEqual(2, counter.Started, "archer launch + melee swing");
            Assert.AreEqual(1, counter.Attacks, "only the melee hit resolved — the arrow fizzled");
            Assert.AreEqual(0, sim.InFlightCount, "the arrow was consumed at impact (fizzle), not discarded at round end");
            MatchStatsSnapshot s = collector.Snapshot(1f, 1, 1);
            Assert.AreEqual(counter.LastResolvedDamage, s.Team0DamageDealt, 1e-4f);
            Assert.AreEqual("m-melee", s.MvpHeroId, "the archer dealt nothing");
        }

        private sealed class CountingObserver : ISimObserver
        {
            public int Attacks, Deaths, Started;
            public float LastFlightSeconds, LastResolvedDamage;

            public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds)
            {
                Started++;
                LastFlightSeconds = flightSeconds;
            }

            public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result)
            {
                Attacks++;
                LastResolvedDamage = result.Damage;
            }

            public void OnHeroDied(HeroCombatant hero) => Deaths++;
        }
    }
}
