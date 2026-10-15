using System;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Match;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// rewards-season spec §7 / §8 — result-screen text rules (MatchResultText), the screen bound to
    /// the real MatchResult.uxml (texts per case, hidden rows, sign colors, button guards), and the
    /// lobby rank-label formatting (RankLabelText).
    /// </summary>
    public class MatchResultTests
    {
        private const string UxmlPath = "Assets/_Project/UI/Screens/MatchResult.uxml";

        // ── MatchResultText ──────────────────────────────────────────────

        [Test]
        public void Text_Verdicts()
        {
            Assert.AreEqual("승리", MatchResultText.Verdict(MatchOutcome.Win));
            Assert.AreEqual("패배", MatchResultText.Verdict(MatchOutcome.Lose));
            Assert.AreEqual("무승부", MatchResultText.Verdict(MatchOutcome.Draw));
        }

        [Test]
        public void Text_ScoreLine_UsesThousandsAndNormalizedPercent()
        {
            Assert.AreEqual("아군 HP 1,234 (62%) · 적 HP 567 (28%)",
                MatchResultText.ScoreLine(1234f, 2000f, 567f, 2000f));
            Assert.AreEqual("아군 HP 0 (0%) · 적 HP 0 (0%)", MatchResultText.ScoreLine(0f, 0f, 0f, 0f), "max 0 → 0%");
        }

        [Test]
        public void Text_TimeRoundsNumbers()
        {
            Assert.AreEqual("01:45", MatchResultText.Time(105.9f));
            Assert.AreEqual("00:00", MatchResultText.Time(-3f));
            Assert.AreEqual("3 / 3", MatchResultText.Rounds(3, 3));
            Assert.AreEqual("12,568", MatchResultText.Number(12568.4));
            Assert.AreEqual("+100", MatchResultText.Plus(100));
        }

        [Test]
        public void Text_SignedDeltaAndWipeLine()
        {
            Assert.AreEqual("+7", MatchResultText.SignedDelta(7));
            Assert.AreEqual("−5", MatchResultText.SignedDelta(-5));
            Assert.AreEqual("0", MatchResultText.SignedDelta(0));
            Assert.AreEqual("1,000 → 1,007", MatchResultText.RankTransition(1000, 1007));
            Assert.AreEqual("전멸 보너스 +2 포함", MatchResultText.WipeLine(2));
            Assert.AreEqual("전멸 페널티 −2 포함", MatchResultText.WipeLine(-2));
            Assert.IsNull(MatchResultText.WipeLine(0));
        }

        // ── MatchResultScreen on the real UXML ───────────────────────────

        private static VisualTreeAsset Tree()
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            Assert.IsNotNull(tree, UxmlPath + " missing");
            return tree;
        }

        private static FakeGameData Data()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(new EssenceTypeData { Id = 1, Key = "General", DisplayName = "혈통 에센스" });
            return data;
        }

        private static MatchResultScreen Screen(MatchSettlementResult settlement, MatchStatsSnapshot stats = null,
            bool isTestRun = false, MatchOutcome outcome = MatchOutcome.Win, SceneFlow flow = null, IDeckPresets presets = null)
        {
            return new MatchResultScreen(new MatchResultArgs
            {
                Tree = Tree(),
                Outcome = outcome,
                Team0Hp = 900f, Team0MaxHp = 1000f, Team1Hp = 0f, Team1MaxHp = 1000f,
                Settlement = settlement,
                Stats = stats,
                IsTestRun = isTestRun,
                Data = Data(),
                Heroes = MetaUiTestSupport.Collection(("war", MetaUiTestSupport.WarriorCharId)),
                SceneFlow = flow,
                Presets = presets,
            });
        }

        private static string Text(MatchResultScreen s, string name) => s.Root.Q<Label>(name).text;
        private static bool Hidden(MatchResultScreen s, string name) =>
            s.Root.Q(name).style.display.value == DisplayStyle.None;

        [Test]
        public void Screen_FullSettlement_ShowsEveryLine()
        {
            var r = new MatchSettlementResult
            {
                Outcome = MatchOutcome.Win, BaseDelta = 5, WipeBonus = 2, Rank = new RankPointChange(1000, 1007, 7),
                Gold = 100, EssenceKey = "General", Essence = 10,
            };
            var stats = new MatchStatsSnapshot
            {
                BattleSeconds = 105f, RoundsPlayed = 2, MaxRounds = 3,
                Team0DamageDealt = 12568f, Team0DamageTaken = 3425f, MvpHeroId = "war", MvpDamage = 5000f,
            };

            using var s = Screen(r, stats);

            Assert.AreEqual("승리", Text(s, "verdict-label"));
            Assert.IsTrue(s.Root.Q("verdict-label").ClassListContains("mr-verdict--win"));
            Assert.AreEqual("아군 HP 900 (90%) · 적 HP 0 (0%)", Text(s, "score-label"));

            Assert.AreEqual("01:45", Text(s, "stat-time"));
            Assert.AreEqual("2 / 3", Text(s, "stat-rounds"));
            Assert.AreEqual("12,568", Text(s, "stat-dealt"));
            Assert.AreEqual("3,425", Text(s, "stat-taken"));
            Assert.AreEqual("Warrior", Text(s, "stat-mvp"));

            Assert.AreEqual("+100", Text(s, "reward-gold"));
            Assert.AreEqual("혈통 에센스", Text(s, "essence-name"));
            Assert.AreEqual("+10", Text(s, "reward-essence"));
            Assert.AreEqual("+7", Text(s, "reward-rp"));
            Assert.IsTrue(s.Root.Q("reward-rp").ClassListContains("mr-value--pos"));
            Assert.AreEqual("1,000 → 1,007", Text(s, "rp-transition"));
            Assert.AreEqual("전멸 보너스 +2 포함", Text(s, "wipe-line"));
            Assert.IsFalse(Hidden(s, "wipe-line"));
            Assert.IsTrue(Hidden(s, "reward-note"));
        }

        [Test]
        public void Screen_NegativeRp_UsesLoseColorAndNoWipeLine()
        {
            var r = new MatchSettlementResult
            {
                Outcome = MatchOutcome.Lose, BaseDelta = -5, WipeBonus = 0, Rank = new RankPointChange(1000, 995, -5),
                Gold = 25, EssenceKey = "General", Essence = 3,
            };

            using var s = Screen(r, outcome: MatchOutcome.Lose);

            Assert.AreEqual("패배", Text(s, "verdict-label"));
            Assert.AreEqual("−5", Text(s, "reward-rp"));
            Assert.IsTrue(s.Root.Q("reward-rp").ClassListContains("mr-value--neg"));
            Assert.IsFalse(s.Root.Q("reward-rp").ClassListContains("mr-value--pos"));
            Assert.IsTrue(Hidden(s, "wipe-line"), "wipe line only when the bonus is non-zero");
        }

        [Test]
        public void Screen_ZeroRp_IsDefaultInk()
        {
            var r = new MatchSettlementResult
            {
                Outcome = MatchOutcome.Draw, Rank = new RankPointChange(1000, 1000, 0), Gold = 50,
                EssenceKey = "General", Essence = 5,
            };

            using var s = Screen(r, outcome: MatchOutcome.Draw);

            Assert.AreEqual("0", Text(s, "reward-rp"));
            Assert.IsFalse(s.Root.Q("reward-rp").ClassListContains("mr-value--pos"));
            Assert.IsFalse(s.Root.Q("reward-rp").ClassListContains("mr-value--neg"));
        }

        [Test]
        public void Screen_NoSettlement_TestRun_ShowsTestNote_AndHidesRows()
        {
            using var s = Screen(null, isTestRun: true);

            Assert.AreEqual("정산 없음 (테스트 실행)", Text(s, "reward-note"));
            Assert.IsTrue(Hidden(s, "row-gold"));
            Assert.IsTrue(Hidden(s, "row-essence"));
            Assert.IsTrue(Hidden(s, "row-rp"));
            Assert.AreEqual("—", Text(s, "stat-time"), "no stats → dash");
            Assert.AreEqual("—", Text(s, "stat-mvp"));
        }

        [Test]
        public void Screen_NoSettlement_ServiceMissing_ShowsPlainNote()
        {
            using var s = Screen(null, isTestRun: false);
            Assert.AreEqual("정산 없음", Text(s, "reward-note"));
        }

        [Test]
        public void Screen_RewardMissing_ShowsNote_KeepsRpRow()
        {
            var r = new MatchSettlementResult
            {
                Outcome = MatchOutcome.Win, BaseDelta = 3, Rank = new RankPointChange(1000, 1003, 3), RewardMissing = true,
            };

            using var s = Screen(r);

            Assert.AreEqual("보상 데이터 없음", Text(s, "reward-note"));
            Assert.IsTrue(Hidden(s, "row-gold"));
            Assert.IsTrue(Hidden(s, "row-essence"));
            Assert.IsFalse(Hidden(s, "row-rp"));
            Assert.AreEqual("+3", Text(s, "reward-rp"));
        }

        [Test]
        public void Screen_UnknownEssenceKey_FallsBackToKey_UnknownMvp_ToDash()
        {
            var r = new MatchSettlementResult
            {
                Outcome = MatchOutcome.Win, Rank = new RankPointChange(0, 1, 1), Gold = 1, EssenceKey = "Mystery", Essence = 2,
            };
            var stats = new MatchStatsSnapshot { MvpHeroId = "ghost", MaxRounds = 3 };

            using var s = Screen(r, stats);

            Assert.AreEqual("Mystery", Text(s, "essence-name"));
            Assert.AreEqual("—", Text(s, "stat-mvp"));
        }

        [Test]
        public void Screen_Back_IsSwallowed()
        {
            using var s = Screen(null);
            Assert.IsTrue(s.OnBackRequested(), "no back/Esc on the result screen");
        }

        private sealed class StubPresets : IDeckPresets
        {
            public int MaxPresets => 3;
            public int LastUsedIndex { get; set; }
            public event Action Changed { add { } remove { } }
            public DeckPresetData Get(int index) => null;
            public bool IsValid(int index) => false;
            public void Save(int index, DeckPresetData preset) { }
            public void SetLastUsed(int index) { }
        }

        [Test]
        public void Screen_LobbyButton_LoadsLobby_AndDisablesBoth()
        {
            string loaded = null;
            using var s = Screen(null, flow: new SceneFlow(n => loaded = n));

            s.OnLobbyClicked();

            Assert.AreEqual(SceneFlow.LobbySceneName, loaded);
            Assert.IsFalse(s.Root.Q<Button>("btn-lobby").enabledSelf);
            Assert.IsFalse(s.Root.Q<Button>("btn-again").enabledSelf);
        }

        [Test]
        public void Screen_AgainButton_LoadsMatchWithLastUsedPreset()
        {
            string loaded = null;
            var flow = new SceneFlow(n => loaded = n);
            using var s = Screen(null, flow: flow, presets: new StubPresets { LastUsedIndex = 2 });

            s.OnAgainClicked();

            Assert.AreEqual(SceneFlow.MatchSceneName, loaded);
            Assert.IsNotNull(flow.PendingMatch);
            Assert.AreEqual(2, flow.PendingMatch.PresetIndex);
            Assert.IsFalse(s.Root.Q<Button>("btn-lobby").enabledSelf);
            Assert.IsFalse(s.Root.Q<Button>("btn-again").enabledSelf);
        }

        [Test]
        public void Screen_MissingServices_ErrorAndReEnable()
        {
            using var s = Screen(null, flow: null, presets: null);

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("SceneFlow is not available"));
            s.OnLobbyClicked();
            Assert.IsTrue(s.Root.Q<Button>("btn-lobby").enabledSelf);
            Assert.IsTrue(s.Root.Q<Button>("btn-again").enabledSelf);

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("cannot start another match"));
            s.OnAgainClicked();
            Assert.IsTrue(s.Root.Q<Button>("btn-lobby").enabledSelf);
            Assert.IsTrue(s.Root.Q<Button>("btn-again").enabledSelf);
        }

        [Test]
        public void Uxml_HasEveryElementTheScreenQueries()
        {
            TemplateContainer root = Tree().Instantiate();
            string[] names =
            {
                "verdict-label", "score-label", "stat-time", "stat-rounds", "stat-dealt", "stat-taken", "stat-mvp",
                "row-gold", "reward-gold", "row-essence", "essence-name", "reward-essence", "row-rp", "reward-rp",
                "rp-transition", "wipe-line", "reward-note", "btn-lobby", "btn-again",
            };
            foreach (string n in names) Assert.IsNotNull(root.Q(n), "MatchResult.uxml missing #" + n);
        }

        [Test]
        public void LobbyUxml_HasRankLabelInTopBar()
        {
            var lobby = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Screens/Lobby.uxml");
            Assert.IsNotNull(lobby);
            TemplateContainer root = lobby.Instantiate();
            Assert.IsNotNull(root.Q<Label>("rank-label"), "Lobby.uxml needs #rank-label (rewards-season spec 8)");
            Assert.IsNotNull(root.Q<Label>("player-label"));
            Assert.IsNotNull(root.Q("lobby-top")?.Q<Label>("rank-label"), "rank-label lives inside lobby-top");
        }

        // ── RankLabelText (lobby chip) ───────────────────────────────────

        [Test]
        public void RankLabel_DaysLeft_IsCeil()
        {
            Assert.AreEqual("RP 1,007 · 시즌 1 · 27일 남음",
                RankLabelText.Format(1007, 1, TimeSpan.FromDays(26.2), false));
            Assert.AreEqual("RP 1,000 · 시즌 1 · 28일 남음",
                RankLabelText.Format(1000, 1, TimeSpan.FromDays(28), false));
        }

        [Test]
        public void RankLabel_UnderOneDay_ShowsCountdown()
        {
            Assert.AreEqual("RP 1,007 · 시즌 1 · 05:00:00 남음",
                RankLabelText.Format(1007, 1, TimeSpan.FromHours(5), false));
            Assert.AreEqual("RP 1,007 · 시즌 1 · 05:12:10 남음",
                RankLabelText.Format(1007, 1, new TimeSpan(0, 5, 12, 9, 300), false), "partial second rounds up");
            Assert.AreEqual("RP 1,007 · 시즌 1 · 00:00:01 남음",
                RankLabelText.Format(1007, 1, TimeSpan.FromMilliseconds(10), false), "never 00:00:00 while time is left");
        }

        [Test]
        public void RankLabel_NextChangeIn()
        {
            // ≥ 1 day: wake exactly when ceil(days) drops — 26.25d → 0.25d later (then "26일 남음").
            Assert.AreEqual(TimeSpan.FromDays(0.25), RankLabelText.NextChangeIn(TimeSpan.FromDays(26.25), false));
            // exactly N days: the next drop is a full day away (ceil stays N until N-1 boundary)
            Assert.AreEqual(TimeSpan.FromDays(1), RankLabelText.NextChangeIn(TimeSpan.FromDays(3), false));
            // 1.5d → 0.5d later it crosses under a day (countdown starts)
            Assert.AreEqual(TimeSpan.FromDays(0.5), RankLabelText.NextChangeIn(TimeSpan.FromDays(1.5), false));
            // < 1 day: next whole second
            Assert.AreEqual(TimeSpan.FromMilliseconds(300), RankLabelText.NextChangeIn(new TimeSpan(0, 5, 0, 0, 300), false));
            Assert.AreEqual(TimeSpan.FromSeconds(1), RankLabelText.NextChangeIn(TimeSpan.FromHours(5), false));
            // expired: never
            Assert.IsNull(RankLabelText.NextChangeIn(TimeSpan.Zero, false));
            Assert.IsNull(RankLabelText.NextChangeIn(TimeSpan.FromDays(3), true));
        }

        [Test]
        public void RankLabel_Expired()
        {
            Assert.AreEqual("RP 1,007 · 시즌 1 종료 · 정산 대기",
                RankLabelText.Format(1007, 1, TimeSpan.Zero, true));
            Assert.AreEqual("RP 0 · 시즌 1 종료 · 정산 대기",
                RankLabelText.Format(0, 1, TimeSpan.Zero, false), "zero remaining counts as expired");
        }
    }
}
