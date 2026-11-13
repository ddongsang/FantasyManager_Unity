using System;
using System.Text.RegularExpressions;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// rewards-season spec §5.3 — MatchController settles exactly once, on the MatchEnd transition,
    /// BEFORE State becomes MatchEnd; the input mirrors the controller's HP; no settlement → null
    /// result (test run flag passes through). Driven via the internal Step seam (no player loop).
    /// </summary>
    public class MatchControllerSettlementTests
    {
        private sealed class RecordingSettlement : IMatchSettlement
        {
            private readonly Func<MatchState> _stateProbe;
            public int Calls;
            public MatchState StateAtCall;
            public MatchSettlementInput LastInput;
            public readonly MatchSettlementResult Result = new MatchSettlementResult();
            public bool Throw;

            public RecordingSettlement(Func<MatchState> stateProbe) => _stateProbe = stateProbe;

            public MatchSettlementResult Settle(MatchSettlementInput input)
            {
                Calls++;
                StateAtCall = _stateProbe();
                LastInput = input;
                if (Throw) throw new InvalidOperationException("boom");
                return Result;
            }
        }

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

        // Default: one short round → ends by time → last round → MatchEnd. (1 warrior vs 1 warrior,
        // 2 s rounds — the teams start far apart, so nobody dies by time.)
        private static MatchSetup Setup(FakeGameData data, int maxRounds = 1)
        {
            HeroCollection heroes = MetaUiTestSupport.Collection(("war", MetaUiTestSupport.WarriorCharId));
            var draft = new DeckPresetData { InUse = true, Heroes = LineupDefaults.AutoFill(data, heroes) };
            var cfg = new MatchConfig { MaxRounds = maxRounds, RoundLengthSeconds = 2f, TickRateHz = 30f, TacticEditSeconds = 30f };
            return MatchAssembler.Build(data, heroes, draft.Heroes, 77, cfg, draft.MoveTactic, draft.OpTactic);
        }

        private static void RunUntil(MatchController c, MatchState target)
        {
            for (int guard = 0; guard < 5000 && c.State != target && c.State != MatchState.MatchEnd; guard++) c.Step(0.5f);
            Assert.AreEqual(target, c.State);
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

        private static void RunToEnd(MatchController c)
        {
            for (int guard = 0; guard < 5000 && c.State != MatchState.MatchEnd; guard++) c.Step(0.5f);
            Assert.AreEqual(MatchState.MatchEnd, c.State);
        }

        [Test]
        public void Settles_ExactlyOnce_BeforeMatchEnd()
        {
            WithController(c =>
            {
                var settlement = new RecordingSettlement(() => c.State);
                FakeGameData data = Data();
                c.Begin(Setup(data), null, data, null, settlement);

                RunToEnd(c);
                for (int i = 0; i < 20; i++) c.Step(0.5f); // MatchEnd idles — no re-settle

                Assert.AreEqual(1, settlement.Calls);
                Assert.AreEqual(MatchState.RoundEnd, settlement.StateAtCall, "settled before the MatchEnd transition");
                Assert.AreSame(settlement.Result, c.Settlement);
                Assert.IsFalse(c.IsTestRun);

                Assert.AreEqual(c.Team0SurvivingHp, settlement.LastInput.Team0Hp);
                Assert.AreEqual(c.Team1SurvivingHp, settlement.LastInput.Team1Hp);
                Assert.AreEqual(c.Team0MaxHp, settlement.LastInput.Team0MaxHp);
                Assert.AreEqual(c.Team1MaxHp, settlement.LastInput.Team1MaxHp);
                Assert.AreEqual(c.Team0SurvivingHp <= 0f, settlement.LastInput.Team0Wiped);
                Assert.AreEqual(c.Team1SurvivingHp <= 0f, settlement.LastInput.Team1Wiped);
            });
        }

        [Test]
        public void EarlyTeamWipe_EndsInRoundOne_SettlesOnce_WithWipeFlag()
        {
            WithController(c =>
            {
                var settlement = new RecordingSettlement(() => c.State);
                FakeGameData data = Data();
                MatchSetup setup = Setup(data, maxRounds: 3);
                foreach (var enemy in setup.Team1) enemy.CurrentHp = 0f; // enemy team dead → TeamWiped on the first tick
                Assert.IsTrue(c.Begin(setup, null, data, null, settlement));

                RunToEnd(c);
                for (int i = 0; i < 20; i++) c.Step(0.5f);

                Assert.AreEqual(0, c.CurrentRound, "ended in round 1 of 3 (early wipe, not last round)");
                Assert.AreEqual(1, settlement.Calls);
                Assert.AreEqual(MatchState.RoundEnd, settlement.StateAtCall);
                Assert.IsTrue(settlement.LastInput.Team1Wiped);
                Assert.IsFalse(settlement.LastInput.Team0Wiped);
                Assert.AreEqual(0f, settlement.LastInput.Team1Hp);
            });
        }

        [Test]
        public void MultiRound_SettlesOnlyAtMatchEnd_ExactlyOnce()
        {
            WithController(c =>
            {
                var settlement = new RecordingSettlement(() => c.State);
                FakeGameData data = Data();
                c.Begin(Setup(data, maxRounds: 2), null, data, null, settlement);

                RunUntil(c, MatchState.TacticEdit);
                Assert.AreEqual(0, settlement.Calls, "a non-final RoundEnd → TacticEdit never settles");
                Assert.IsNull(c.Settlement);

                Assert.IsTrue(c.EndTacticEdit());
                Assert.AreEqual(1, c.CurrentRound);
                RunToEnd(c);
                for (int i = 0; i < 20; i++) c.Step(0.5f);

                Assert.AreEqual(1, settlement.Calls);
                Assert.AreEqual(MatchState.RoundEnd, settlement.StateAtCall);
                Assert.IsFalse(settlement.LastInput.Team0Wiped);
                Assert.IsFalse(settlement.LastInput.Team1Wiped);
                Assert.AreSame(settlement.Result, c.Settlement);
            });
        }

        [Test]
        public void SecondBegin_AfterMatchEnd_IsRefused_NoSecondSettlement()
        {
            WithController(c =>
            {
                var settlement = new RecordingSettlement(() => c.State);
                FakeGameData data = Data();
                Assert.IsTrue(c.Begin(Setup(data), null, data, null, settlement));
                RunToEnd(c);
                Assert.AreEqual(1, settlement.Calls);

                LogAssert.Expect(LogType.Warning, new Regex("MatchController.Begin ignored in state MatchEnd"));
                Assert.IsFalse(c.Begin(Setup(data), null, data, null, settlement));
                for (int i = 0; i < 50; i++) c.Step(0.5f);

                Assert.AreEqual(MatchState.MatchEnd, c.State);
                Assert.AreEqual(1, settlement.Calls, "the once-guard is never re-armed");
                Assert.AreSame(settlement.Result, c.Settlement);
            });
        }

        [Test]
        public void SecondBegin_MidMatch_IsRefused()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                c.Begin(Setup(data, maxRounds: 2), null, data, null, null);

                LogAssert.Expect(LogType.Warning, new Regex("MatchController.Begin ignored in state RoundInProgress"));
                Assert.IsFalse(c.Begin(Setup(data), null, data, null, null));
                Assert.AreEqual(2, c.MaxRounds, "first setup kept");
            });
        }

        [Test]
        public void NoSettlement_TestRun_ResultIsNull()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                c.Begin(Setup(data), null, data, null, null, isTestRun: true);

                RunToEnd(c);

                Assert.IsNull(c.Settlement);
                Assert.IsTrue(c.IsTestRun);
            });
        }

        [Test]
        public void SettlementThrows_MatchStillEnds_ResultNull()
        {
            WithController(c =>
            {
                var settlement = new RecordingSettlement(() => c.State) { Throw = true };
                FakeGameData data = Data();
                c.Begin(Setup(data), null, data, null, settlement);

                LogAssert.Expect(LogType.Error, new Regex("settlement failed"));
                RunToEnd(c);

                Assert.AreEqual(1, settlement.Calls);
                Assert.IsNull(c.Settlement);
            });
        }
    }
}
