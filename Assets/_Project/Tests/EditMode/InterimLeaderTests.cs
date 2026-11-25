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
    /// deck-leader spec §11.1 InterimLeaderTests — the 30 s window at the MatchController boundary (§6.3): the enemy's
    /// automatic interim leader on window entry, the player's pick → re-pick → window end, no pick → automatic, a living
    /// leader can't be replaced, a dead / enemy hero can't be picked, the pick is TacticEdit-only, the window reopens if
    /// the interim leader falls too, and FocusFire follows the interim leader (§6.4). The pure AutoInterim rule is in
    /// LeaderRulesTests.
    /// </summary>
    public class InterimLeaderTests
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
        public void PlayerLeaderDead_Pick_RePick_WindowEndKeepsThePick_FocusFireFollows()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data);
                Find(setup.Team0, "war").CurrentHp = 0f; // the deck leader is down
                Assert.IsTrue(c.Begin(setup, null, data));

                Assert.IsFalse(c.SetInterimLeader("arc"), "RoundInProgress — not the window");
                Assert.IsFalse(c.InterimPickOpen);

                RunUntil(c, MatchState.TacticEdit);
                Assert.IsTrue(c.InterimPickOpen);
                Assert.IsFalse(c.InterimPicked);
                Assert.AreEqual("arc", c.InterimCandidateId, "first living hero in team order");
                Assert.AreEqual("war", c.LeaderIdOf(0), "nothing changes until a pick / the window end");

                Assert.IsFalse(c.SetInterimLeader("war"), "a dead hero");
                Assert.IsFalse(c.SetInterimLeader("E1_0"), "an enemy hero");
                Assert.IsFalse(c.SetInterimLeader("ghost"));
                Assert.IsFalse(c.SetInterimLeader(null));

                Assert.IsTrue(c.SetInterimLeader("war2"));
                Assert.AreEqual("war2", c.LeaderIdOf(0));
                Assert.IsTrue(c.IsLeaderInterim(0));
                Assert.IsTrue(c.InterimPickOpen, "the window stays open — re-pick allowed");
                Assert.IsTrue(c.InterimPicked);

                Assert.IsTrue(c.SetInterimLeader("arc"), "re-pick");
                Assert.AreEqual("arc", c.LeaderIdOf(0));
                Assert.IsTrue(Find(setup.Team0, "arc").IsTacticLeader, "FocusFire view flag follows the leader");
                Assert.IsFalse(Find(setup.Team0, "war").IsTacticLeader);
                Assert.IsFalse(Find(setup.Team0, "war2").IsTacticLeader);

                Assert.IsTrue(c.EndTacticEdit());
                Assert.AreEqual("arc", c.LeaderIdOf(0), "a pick is kept — no auto override");
                Assert.IsTrue(c.IsLeaderInterim(0));
                Assert.IsFalse(c.InterimPickOpen);
                Assert.IsNull(c.InterimCandidateId);

                // Round 2: the interim leader leads (alive at round start) and is the FocusFire leader (§6.4).
                Assert.AreEqual(MatchState.RoundInProgress, c.State);
                Assert.AreSame(Find(setup.Team0, "arc"), c.RoundLeaderSide(0).Leader);
                var all = new List<HeroCombatant>(setup.Team0);
                all.AddRange(setup.Team1);
                TeamTactics t0 = setup.Team0Tactics;
                Assert.AreSame(Find(setup.Team0, "arc"), TeamTacticRules.ResolveLeader(all, 0, in t0));
            });
        }

        [Test]
        public void NoPick_WindowEnd_AutoInterim()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data);
                Find(setup.Team0, "war").CurrentHp = 0f;
                c.Begin(setup, null, data);

                RunUntil(c, MatchState.TacticEdit);
                Assert.IsTrue(c.InterimPickOpen);
                c.Step(31f); // expiry → EndTacticEdit (same path as 준비 완료)
                Assert.AreEqual(MatchState.RoundInProgress, c.State);
                Assert.AreEqual("arc", c.LeaderIdOf(0), "automatic: first living hero");
                Assert.IsTrue(c.IsLeaderInterim(0));
                Assert.IsFalse(c.InterimPickOpen);
            });
        }

        [Test]
        public void LeaderAlive_NoPick_ReplacementRefused()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data, leaderId: "arc");
                c.Begin(setup, null, data);

                RunUntil(c, MatchState.TacticEdit);
                Assert.IsTrue(Find(setup.Team0, "arc").IsAlive);
                Assert.IsFalse(c.InterimPickOpen);
                Assert.IsNull(c.InterimCandidateId);
                Assert.IsFalse(c.SetInterimLeader("war"), "a living leader can't be replaced (D5)");
                Assert.AreEqual("arc", c.LeaderIdOf(0));
                Assert.IsFalse(c.IsLeaderInterim(0));

                Assert.IsTrue(c.EndTacticEdit());
                Assert.AreEqual("arc", c.LeaderIdOf(0));
                Assert.IsFalse(c.IsLeaderInterim(0));
            });
        }

        [Test]
        public void EnemyLeaderDead_AutoInterimOnWindowEntry()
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
                Assert.IsTrue(c.IsLeaderInterim(1));
                Assert.IsTrue(Find(setup.Team1, "E1_1").IsTacticLeader, "enemy FocusFire follows");
                Assert.IsFalse(c.InterimPickOpen, "the player's leader is alive");
            });
        }

        [Test]
        public void InterimLeaderFalls_WindowReopens()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data);
                Find(setup.Team0, "war").CurrentHp = 0f;
                c.Begin(setup, null, data);

                RunUntil(c, MatchState.TacticEdit);
                Assert.IsTrue(c.SetInterimLeader("arc"));
                Assert.IsTrue(c.EndTacticEdit());

                Find(setup.Team0, "arc").CurrentHp = 0f; // the interim leader falls in round 2
                RunUntil(c, MatchState.TacticEdit);
                Assert.IsTrue(c.InterimPickOpen);
                Assert.IsFalse(c.InterimPicked, "a new window starts unpicked");
                Assert.AreEqual("war2", c.InterimCandidateId);
                Assert.IsTrue(c.EndTacticEdit());
                Assert.AreEqual("war2", c.LeaderIdOf(0));
            });
        }

        [Test]
        public void ApplyPlayerTactics_KeepsTheInterimLeader()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                MatchSetup setup = Build(data);
                Find(setup.Team0, "war").CurrentHp = 0f;
                var draft = new DeckPresetData { InUse = true, Heroes = Lineup(), MoveTactic = "Phalanx", OpTactic = "LastStand",
                    LeaderHeroId = "war2" };
                c.Begin(setup, null, data, draft);

                RunUntil(c, MatchState.TacticEdit);
                Assert.IsTrue(c.SetInterimLeader("arc"));
                Assert.IsTrue(c.ApplyPlayerTactics(draft));
                Assert.AreEqual(OpTactic.LastStand, setup.Team0Tactics.Op);
                Assert.AreEqual("arc", c.LeaderIdOf(0), "WithSlots keeps the id — the draft's LeaderHeroId is not applied");
                Assert.IsTrue(c.IsLeaderInterim(0), "…and the interim flag");
            });
        }
    }
}
