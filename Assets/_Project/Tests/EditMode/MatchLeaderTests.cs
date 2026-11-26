using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// deck-leader spec §11.1 MatchLeaderTests (2026-11-26, formerly InterimLeaderTests) — the 30 s window at the
    /// MatchController boundary (§6.3): a fallen leader is replaced automatically on window entry (both teams) with
    /// LeaderAutoReplaced for Team0 only, a LIVING leader can be replaced via SetLeader (any number of times), the
    /// current leader again is a no-op true, dead / enemy / unknown / empty ids and calls outside the window are refused,
    /// a living enemy leader stays, FocusFire follows the leader (§6.4) and the deck's LeaderHeroId is untouched.
    /// The pure AutoLeader rule is in LeaderRulesTests.
    /// </summary>
    public class MatchLeaderTests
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
            return data;
        }

        private static HeroCollection Heroes() => MetaUiTestSupport.Collection(
            ("war", MetaUiTestSupport.WarriorCharId), ("arc", MetaUiTestSupport.ArcherCharId),
            ("war2", MetaUiTestSupport.WarriorCharId));

        private static List<LineupEntryData> Lineup() => new List<LineupEntryData>
        {
            new LineupEntryData { HeroId = "war", PosX = -300f, PosY = 0f },
            new LineupEntryData { HeroId = "arc", PosX = -500f, PosY = 200f },
            new LineupEntryData { HeroId = "war2", PosX = -300f, PosY = -200f },
        };

        private static MatchSetup Build(FakeGameData data, string leaderId = "war") =>
            MatchAssembler.Build(data, Heroes(), Lineup(), 11, Cfg(), "ForcedMarch", "FocusFire", leaderId);

        private static HeroCombatant Find(List<HeroCombatant> team, string id)
        {
            foreach (HeroCombatant c in team) if (c.HeroId == id) return c;
            return null;
        }

        private static void WithController(Action<MatchController> body)
        {
            var go = new GameObject("MatchController");
            try { body(go.AddComponent<MatchController>()); }
            finally { Object.DestroyImmediate(go); }
        }

        private static void RunUntil(MatchController c, MatchState target)
        {
            for (int i = 0; i < 5000 && c.State != target && c.State != MatchState.MatchEnd; i++) c.Step(0.5f);
            Assert.AreEqual(target, c.State, $"expected {target} (round {c.CurrentRound})");
        }

        [Test]
        public void PlayerLeaderDead_AutoReplacedOnWindowEntry_FlagSetThenResetNextWindow()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data);
                Find(setup.Team0, "war").CurrentHp = 0f; // the deck leader is down
                Assert.IsTrue(c.Begin(setup, null, data));
                Assert.IsFalse(c.LeaderAutoReplaced);
                Assert.AreEqual("war", c.LeaderIdOf(0), "unchanged during the round");

                RunUntil(c, MatchState.TacticEdit);
                Assert.AreEqual("arc", c.LeaderIdOf(0), "first living hero in team order, immediately");
                Assert.IsTrue(c.LeaderAutoReplaced);
                Assert.IsTrue(Find(setup.Team0, "arc").IsTacticLeader, "FocusFire view flag follows the leader");

                Assert.IsTrue(c.EndTacticEdit());
                Assert.AreEqual("arc", c.LeaderIdOf(0), "EndTacticEdit does nothing leader-related");

                RunUntil(c, MatchState.TacticEdit); // window 2: the leader (arc) is alive
                Assert.IsFalse(c.LeaderAutoReplaced, "reset at every window entry");
                Assert.AreEqual("arc", c.LeaderIdOf(0));
            });
        }

        [Test]
        public void EnemyLeaderDead_AutoReplacedOnWindowEntry_NoPlayerFlag()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data);
                Assert.AreEqual("E1_0", setup.Team1Tactics.LeaderHeroId, "LeaderSlot 0");
                Find(setup.Team1, "E1_0").CurrentHp = 0f;
                c.Begin(setup, null, data);
                Assert.AreEqual("E1_0", c.LeaderIdOf(1), "unchanged during the round");

                RunUntil(c, MatchState.TacticEdit);
                Assert.AreEqual("E1_1", c.LeaderIdOf(1), "replaced as the window opens");
                Assert.IsTrue(Find(setup.Team1, "E1_1").IsTacticLeader, "enemy FocusFire follows");
                Assert.IsFalse(c.LeaderAutoReplaced, "the flag is Team0 only");
                Assert.AreEqual("war", c.LeaderIdOf(0));
            });
        }

        [Test]
        public void EmptyLeaderId_TreatedAsDown_BothTeamsAutoReplacedOnWindowEntry()
        {
            // deck-leader §6.3: an empty leader id (debug path) is handled like a fallen leader.
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data);
                setup.Team0Tactics = setup.Team0Tactics.WithLeader("");
                setup.Team1Tactics = setup.Team1Tactics.WithLeader("");
                Assert.IsTrue(c.Begin(setup, null, data));

                RunUntil(c, MatchState.TacticEdit);
                Assert.IsNotEmpty(c.LeaderIdOf(0), "player leader filled on window entry");
                Assert.IsNotEmpty(c.LeaderIdOf(1), "enemy leader filled on window entry");
                Assert.IsTrue(c.LeaderAutoReplaced, "Team0 empty id counts as an auto replacement");
                Assert.IsTrue(Find(setup.Team0, c.LeaderIdOf(0)).IsAlive);
                Assert.IsTrue(Find(setup.Team1, c.LeaderIdOf(1)).IsAlive);
            });
        }

        [Test]
        public void LivingEnemyLeader_StaysAfterTheWindow()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data);
                c.Begin(setup, null, data);

                RunUntil(c, MatchState.TacticEdit);
                Assert.IsTrue(Find(setup.Team1, "E1_0").IsAlive);
                Assert.AreEqual("E1_0", c.LeaderIdOf(1));
                Assert.IsTrue(c.EndTacticEdit());
                Assert.AreEqual("E1_0", c.LeaderIdOf(1));
            });
        }

        [Test]
        public void LivingLeader_CanBeReplaced_SameLeaderIsNoOp_LastPickWins()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data);
                c.Begin(setup, null, data);
                RunUntil(c, MatchState.TacticEdit);
                Assert.IsTrue(Find(setup.Team0, "war").IsAlive);
                Assert.IsFalse(c.LeaderAutoReplaced);

                Assert.IsTrue(c.SetLeader("war"), "the current leader again");
                Assert.AreEqual("war", c.LeaderIdOf(0));

                Assert.IsTrue(c.SetLeader("war2"), "a living leader can be replaced");
                Assert.AreEqual("war2", c.LeaderIdOf(0));
                Assert.IsTrue(c.SetLeader("arc"), "any number of times");
                Assert.AreEqual("arc", c.LeaderIdOf(0), "the last pick wins");
                Assert.IsTrue(Find(setup.Team0, "arc").IsTacticLeader);
                Assert.IsFalse(Find(setup.Team0, "war").IsTacticLeader);
                Assert.IsFalse(Find(setup.Team0, "war2").IsTacticLeader);
                Assert.IsFalse(c.LeaderAutoReplaced, "a player pick is not an auto replacement");

                Assert.IsTrue(c.EndTacticEdit());
                Assert.AreEqual("arc", c.LeaderIdOf(0), "kept");
                // The new leader leads round 2 (alive at round start) and is the FocusFire leader (§6.4).
                Assert.AreEqual(MatchState.RoundInProgress, c.State);
                Assert.AreSame(Find(setup.Team0, "arc"), c.RoundLeaderSide(0).Leader);
                var all = new List<HeroCombatant>(setup.Team0);
                all.AddRange(setup.Team1);
                TeamTactics t0 = setup.Team0Tactics;
                Assert.AreSame(Find(setup.Team0, "arc"), TeamTacticRules.ResolveLeader(all, 0, in t0));
            });
        }

        [Test]
        public void SetLeader_RefusesDeadEnemyUnknownEmptyAndOutsideTheWindow()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data);
                Find(setup.Team0, "war2").CurrentHp = 0f;
                c.Begin(setup, null, data);

                Assert.IsFalse(c.SetLeader("arc"), "RoundInProgress — not the window");
                Assert.AreEqual("war", c.LeaderIdOf(0));

                RunUntil(c, MatchState.TacticEdit);
                Assert.IsFalse(c.SetLeader("war2"), "a dead hero");
                Assert.IsFalse(c.SetLeader("E1_0"), "an enemy hero");
                Assert.IsFalse(c.SetLeader("ghost"));
                Assert.IsFalse(c.SetLeader(""));
                Assert.IsFalse(c.SetLeader(null));
                Assert.AreEqual("war", c.LeaderIdOf(0), "nothing changed");

                Assert.IsTrue(c.EndTacticEdit());
                Assert.IsFalse(c.SetLeader("arc"), "the window is over (a list left open across the end)");
                Assert.AreEqual("war", c.LeaderIdOf(0));
            });
        }

        [Test]
        public void ApplyPlayerTactics_KeepsTheLeader_AndTheDeckLeaderIsUntouched()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data);
                var draft = new DeckPresetData { InUse = true, Heroes = Lineup(), MoveTactic = "Phalanx", OpTactic = "LastStand",
                    LeaderHeroId = "war2" };
                c.Begin(setup, null, data, draft);

                RunUntil(c, MatchState.TacticEdit);
                Assert.IsTrue(c.SetLeader("arc"));
                Assert.IsTrue(c.ApplyPlayerTactics(draft));
                Assert.AreEqual(OpTactic.LastStand, setup.Team0Tactics.Op);
                Assert.AreEqual("arc", c.LeaderIdOf(0), "WithSlots keeps the id — the draft's LeaderHeroId is not applied");
                Assert.AreEqual("war2", c.PlayerDraftCopy().LeaderHeroId, "the deck's LeaderHeroId stays (match-lifetime leader)");
            });
        }
    }
}
