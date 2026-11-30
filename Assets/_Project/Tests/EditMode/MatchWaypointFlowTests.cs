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
    /// map-terrain §4.2–§4.4 / §11 MatchController_WaypointFlow (open map, M4a): assembly hands the draft's waypoints to
    /// the heroes, the controller's own draft copy keeps them until TacticEdit entry clears them, ApplyPlayerTactics
    /// hands a living hero its normalized points and a dead hero none, and the caller's draft is never mutated.
    /// </summary>
    public class MatchWaypointFlowTests
    {
        private static MatchConfig Cfg() => new MatchConfig
        {
            MaxRounds = 3, RoundLengthSeconds = 3f, TickRateHz = 30f, TacticEditSeconds = 30f,
        };

        private static FakeGameData Data()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(new EnemyPresetData
            {
                Id = 1, EnemyMoveTactic = "ForcedMarch", EnemyOpTactic = "FocusFire",
                Slot0_CharId = MetaUiTestSupport.WarriorCharId, Slot0_PosX = 500f, Slot0_PosY = 0f,
                Slot0_Position = "HoldLine", Slot0_Target = "Nearest", Slot0_Reaction = "Independent",
                Slot1_CharId = MetaUiTestSupport.ArcherCharId, Slot1_PosX = 700f, Slot1_PosY = 200f,
                Slot1_Position = "HoldLine", Slot1_Target = "Nearest", Slot1_Reaction = "Independent",
            });
            data.Add(
                new TeamInstructionData { Id = 1, Category = "Move", Value = "ForcedMarch", DisplayName = "강행군" },
                new TeamInstructionData { Id = 4, Category = "Op", Value = "FocusFire", DisplayName = "일점사" });
            return data;
        }

        private static HeroCollection Heroes() => MetaUiTestSupport.Collection(
            ("war", MetaUiTestSupport.WarriorCharId), ("arc", MetaUiTestSupport.ArcherCharId));

        // war: 2 points, arc: 1 point (all inside the arena → open-map Normalize leaves them unchanged).
        private static DeckPresetData DraftWithWaypoints(FakeGameData data, HeroCollection heroes)
        {
            var draft = new DeckPresetData { InUse = true, Heroes = LineupDefaults.AutoFill(data, heroes) };
            foreach (LineupEntryData e in draft.Heroes)
            {
                e.Waypoints = e.HeroId == "war"
                    ? new List<WaypointData> { new WaypointData(-600f, 300f), new WaypointData(-300f, 300f) }
                    : new List<WaypointData> { new WaypointData(-700f, -200f) };
            }
            return draft;
        }

        private static MatchSetup BuildSetup(FakeGameData data, HeroCollection heroes, DeckPresetData draft) =>
            MatchAssembler.Build(data, heroes, draft.Heroes, 7, Cfg(), draft.MoveTactic, draft.OpTactic);

        private static HeroCombatant Find(List<HeroCombatant> team, string id) => team.Find(h => h.HeroId == id);

        private static void AssertWaypoints(IReadOnlyList<WaypointData> expected, IReadOnlyList<WaypointData> actual, string what)
        {
            Assert.AreEqual(expected.Count, actual.Count, $"{what}: count");
            for (int k = 0; k < expected.Count; k++)
            {
                Assert.AreEqual(expected[k].X, actual[k].X, $"{what}: #{k}.X");
                Assert.AreEqual(expected[k].Y, actual[k].Y, $"{what}: #{k}.Y");
            }
        }

        private static void AssertRoute(HeroCombatant hero, IReadOnlyList<WaypointData> expected, string what)
        {
            Assert.AreEqual(expected.Count, hero.PendingWaypoints.Count, $"{what}: count");
            for (int k = 0; k < expected.Count; k++)
                Assert.AreEqual(new SimVec2(expected[k].X, expected[k].Y), hero.PendingWaypoints[k], $"{what}: #{k}");
        }

        private static void RunUntil(MatchController c, MatchState target, float dt = 0.5f, int maxSteps = 5000)
        {
            for (int i = 0; i < maxSteps && c.State != target; i++)
            {
                if (c.State == MatchState.MatchEnd) break;
                c.Step(dt);
            }
            Assert.AreEqual(target, c.State, $"expected {target} (round {c.CurrentRound})");
        }

        private static void WithController(Action<MatchController> body)
        {
            var go = new GameObject("MatchController");
            try
            {
                body(go.AddComponent<MatchController>());
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void MatchController_WaypointFlow_Assembly_PlayersGetDraftWaypoints_EnemiesNone()
        {
            FakeGameData data = Data();
            HeroCollection heroes = Heroes();
            DeckPresetData draft = DraftWithWaypoints(data, heroes);

            MatchSetup setup = BuildSetup(data, heroes, draft);

            Assert.IsNull(setup.Map, "M4 = open map");
            AssertRoute(Find(setup.Team0, "war"), draft.Heroes.Find(e => e.HeroId == "war").Waypoints, "war");
            AssertRoute(Find(setup.Team0, "arc"), draft.Heroes.Find(e => e.HeroId == "arc").Waypoints, "arc");
            foreach (HeroCombatant enemy in setup.Team1)
                Assert.AreEqual(0, enemy.PendingWaypoints.Count, $"enemy {enemy.HeroId}");
        }

        [Test]
        public void MatchController_WaypointFlow_DraftKeptThenClearedOnTacticEdit_SourceNeverMutated()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                HeroCollection heroes = Heroes();
                DeckPresetData source = DraftWithWaypoints(data, heroes);
                DeckPresetData pristine = source.DeepCopy();

                c.Begin(BuildSetup(data, heroes, source), null, data, source);

                // (a) Begin keeps the waypoints in the controller's draft copy.
                DeckPresetData held = c.PlayerDraftCopy();
                foreach (LineupEntryData e in held.Heroes)
                    AssertWaypoints(pristine.Heroes.Find(p => p.HeroId == e.HeroId).Waypoints, e.Waypoints, "after Begin " + e.HeroId);

                // (b) TacticEdit entry clears them (round start already moved Pending into the route).
                RunUntil(c, MatchState.TacticEdit);
                foreach (LineupEntryData e in c.PlayerDraftCopy().Heroes)
                    Assert.AreEqual(0, e.Waypoints.Count, "cleared at TacticEdit entry: " + e.HeroId);

                // The source object handed to Begin was a deep copy at Begin — never touched.
                foreach (LineupEntryData e in source.Heroes)
                    AssertWaypoints(pristine.Heroes.Find(p => p.HeroId == e.HeroId).Waypoints, e.Waypoints, "source " + e.HeroId);

                // Applying + ending the window leaves the caller's draft untouched as well.
                DeckPresetData edited = c.PlayerDraftCopy();
                edited.Heroes.Find(e => e.HeroId == "war").Waypoints.Add(new WaypointData(100f, 100f));
                DeckPresetData editedBefore = edited.DeepCopy();
                Assert.IsTrue(c.ApplyPlayerTactics(edited));
                Assert.IsTrue(c.EndTacticEdit());
                foreach (LineupEntryData e in edited.Heroes)
                    AssertWaypoints(editedBefore.Heroes.Find(p => p.HeroId == e.HeroId).Waypoints, e.Waypoints, "edited " + e.HeroId);
                foreach (LineupEntryData e in source.Heroes)
                    AssertWaypoints(pristine.Heroes.Find(p => p.HeroId == e.HeroId).Waypoints, e.Waypoints, "source end " + e.HeroId);
            });
        }

        [Test]
        public void MatchController_WaypointFlow_Apply_LivingHeroGetsPoints_DeadHeroNone()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                HeroCollection heroes = Heroes();
                DeckPresetData source = DraftWithWaypoints(data, heroes);
                MatchSetup setup = BuildSetup(data, heroes, source);
                c.Begin(setup, null, data, source);
                RunUntil(c, MatchState.TacticEdit);

                HeroCombatant war = Find(setup.Team0, "war");
                HeroCombatant arc = Find(setup.Team0, "arc");
                Assert.AreEqual(0, war.PendingWaypoints.Count, "precondition: the round consumed Pending");
                Assert.IsTrue(war.IsAlive, "precondition: the leader lives");

                // Dead hero with a stale pending point: the apply must clear it, never give it a route.
                arc.CurrentHp = 0f;
                arc.PendingWaypoints = WaypointRules.Normalize(
                    new List<WaypointData> { new WaypointData(1f, 1f) }, null, 0, setup.Tuning);
                Assert.AreEqual(1, arc.PendingWaypoints.Count);

                DeckPresetData edited = c.PlayerDraftCopy();
                var warPoints = new List<WaypointData>
                {
                    new WaypointData(-500f, 100f), new WaypointData(-200f, -100f), new WaypointData(0f, 0f), // 3rd dropped
                };
                edited.Heroes.Find(e => e.HeroId == "war").Waypoints = warPoints;
                edited.Heroes.Find(e => e.HeroId == "arc").Waypoints = new List<WaypointData> { new WaypointData(-400f, 400f) };

                LogAssertExpectOnlyTwo();
                Assert.IsTrue(c.ApplyPlayerTactics(edited));

                AssertRoute(war, warPoints.GetRange(0, 2), "living hero (normalized, first 2)");
                Assert.AreEqual(0, arc.PendingWaypoints.Count, "dead hero gets none");
            });
        }

        // The 3-point list logs one "only the first 2" warning (WaypointRules step 1).
        private static void LogAssertExpectOnlyTwo() =>
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("only the first 2"));
    }
}
