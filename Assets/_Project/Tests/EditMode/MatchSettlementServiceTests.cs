using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// rewards-season spec §5.4 / §15 — MatchSettlementService: Win/Lose/Draw grants (AsyncPvP rows
    /// only), missing row → no currency but RP applied, empty/unknown EssenceKey → only the essence is
    /// skipped (one Error, no double log), exactly one Save per settlement, save round trip, and the
    /// boot-time validator hook.
    /// </summary>
    public class MatchSettlementServiceTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);

        private readonly List<string> _paths = new();

        private sealed class Ctx
        {
            public CountingSaveService Save;
            public PlayerWallet Wallet;
            public SeasonService Season;
            public MatchSettlementService Settlement;
            public string Path;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (string path in _paths)
            {
                if (File.Exists(path)) File.Delete(path);
            }
            _paths.Clear();
        }

        // ── Fixtures ─────────────────────────────────────────────────────

        private static MatchRewardData Row(int id, string mode, string outcome, int gold, string key, int essence) =>
            new MatchRewardData
            {
                Id = id, PvPMode = mode, MatchOutcome = outcome, GoldReward = gold, EssenceKey = key,
                EssenceReward = essence, HeroExpReward = 999,
            };

        // Shipped-like table; SyncPvP rows carry different values to prove only AsyncPvP is read.
        private static FakeGameData Data(params MatchRewardData[] rows)
        {
            var data = new FakeGameData();
            data.Add(new EssenceTypeData { Id = 1, Key = "General", DisplayName = "혈통 에센스" },
                new EssenceTypeData { Id = 2, Key = "Fire", DisplayName = "불 에센스" });
            data.Add(rows.Length > 0 ? rows : ShippedRows());
            return data;
        }

        private static MatchRewardData[] ShippedRows() => new[]
        {
            Row(1, "SyncPvP", "Win", 200, "General", 20),
            Row(2, "SyncPvP", "Lose", 50, "General", 5),
            Row(3, "SyncPvP", "Draw", 100, "General", 10),
            Row(4, "AsyncPvP", "Win", 100, "General", 10),
            Row(5, "AsyncPvP", "Lose", 25, "General", 3),
            Row(6, "AsyncPvP", "Draw", 50, "General", 5),
        };

        private Ctx Create(FakeGameData data, bool validate = false)
        {
            string path = MetaUiTestSupport.TempSavePath("settlement");
            _paths.Add(path);

            var save = new CountingSaveService(path);
            save.Load();
            save.Data.Wallet.Initialized = true;
            save.Data.Wallet.Gold = 1000;

            var tuning = new RewardTuning();
            var wallet = new PlayerWallet(data, save);
            var season = new SeasonService(data, save, new FakeClock(T0), tuning);
            var settlement = new MatchSettlementService(data, wallet, season, save, tuning, validate);
            return new Ctx { Save = save, Wallet = wallet, Season = season, Settlement = settlement, Path = path };
        }

        private static long Gold(Ctx c) => c.Wallet.Get(CurrencyId.Gold);
        private static long Essence(Ctx c, string key = "General") => c.Wallet.Get(CurrencyId.Essence(key));

        private static MatchSettlementInput Win() => new MatchSettlementInput(450f, 1000f, 0f, 1000f, false, true);   // +7
        private static MatchSettlementInput Lose() => new MatchSettlementInput(0f, 1000f, 1000f, 1000f, true, false); // −12
        private static MatchSettlementInput Draw() => new MatchSettlementInput(500f, 1000f, 500f, 1000f, false, false); // 0

        // ── Grants ───────────────────────────────────────────────────────

        [Test]
        public void Win_GrantsAsyncPvPWinRow_AndRp()
        {
            Ctx c = Create(Data());
            MatchSettlementResult r = c.Settlement.Settle(Win());

            Assert.AreEqual(MatchOutcome.Win, r.Outcome);
            Assert.AreEqual(5, r.BaseDelta);
            Assert.AreEqual(2, r.WipeBonus);
            Assert.AreEqual(100, r.Gold);
            Assert.AreEqual("General", r.EssenceKey);
            Assert.AreEqual(10, r.Essence);
            Assert.IsFalse(r.RewardMissing);
            Assert.AreEqual(1000, r.Rank.Before);
            Assert.AreEqual(1007, r.Rank.After);

            Assert.AreEqual(1100, Gold(c));
            Assert.AreEqual(10, Essence(c));
            Assert.AreEqual(1007, c.Season.RankPoint);
        }

        [Test]
        public void Lose_GrantsLoseRow_AndSubtractsRp()
        {
            Ctx c = Create(Data());
            MatchSettlementResult r = c.Settlement.Settle(Lose());

            Assert.AreEqual(MatchOutcome.Lose, r.Outcome);
            Assert.AreEqual(-12, r.RequestedDelta);
            Assert.AreEqual(25, r.Gold);
            Assert.AreEqual(3, r.Essence);
            Assert.AreEqual(1025, Gold(c));
            Assert.AreEqual(3, Essence(c));
            Assert.AreEqual(988, c.Season.RankPoint);
        }

        [Test]
        public void Draw_GrantsDrawRow_RpUnchanged()
        {
            Ctx c = Create(Data());
            int rpEvents = 0;
            c.Season.RankPointChanged += _ => rpEvents++;

            MatchSettlementResult r = c.Settlement.Settle(Draw());

            Assert.AreEqual(MatchOutcome.Draw, r.Outcome);
            Assert.AreEqual(0, r.Rank.AppliedDelta);
            Assert.AreEqual(50, r.Gold);
            Assert.AreEqual(5, r.Essence);
            Assert.AreEqual(1000, c.Season.RankPoint);
            Assert.AreEqual(0, rpEvents, "no RP change → no event");
        }

        [Test]
        public void ZeroAmounts_GrantNothing_NoWalletEvents()
        {
            Ctx c = Create(Data(Row(4, "AsyncPvP", "Win", 0, "General", 0)));
            int walletEvents = 0;
            c.Wallet.Changed += _ => walletEvents++;

            MatchSettlementResult r = c.Settlement.Settle(Win());

            Assert.AreEqual(0, r.Gold);
            Assert.AreEqual(0, r.Essence);
            Assert.AreEqual(0, walletEvents);
            Assert.AreEqual(1007, c.Season.RankPoint);
        }

        // ── Missing / broken reward data ─────────────────────────────────

        [Test]
        public void MissingRow_NoCurrency_RpStillApplied_SavedOnce()
        {
            Ctx c = Create(Data(Row(5, "AsyncPvP", "Lose", 25, "General", 3))); // no Win row

            LogAssert.Expect(LogType.Error, new Regex("no MatchRewardTable row for AsyncPvP × Win"));
            MatchSettlementResult r = c.Settlement.Settle(Win());

            Assert.IsTrue(r.RewardMissing);
            Assert.AreEqual(0, r.Gold);
            Assert.AreEqual(0, r.Essence);
            Assert.IsNull(r.EssenceKey);
            Assert.AreEqual(1000, Gold(c));
            Assert.AreEqual(1007, c.Season.RankPoint, "RP is independent of the reward table (spec §1 #14)");
            Assert.AreEqual(1, c.Save.SaveCount);
        }

        [Test]
        public void EmptyEssenceKey_SkipsEssenceOnly()
        {
            Ctx c = Create(Data(Row(4, "AsyncPvP", "Win", 100, null, 10)));

            LogAssert.Expect(LogType.Error, new Regex("no EssenceKey — essence skipped"));
            MatchSettlementResult r = c.Settlement.Settle(Win());

            Assert.AreEqual(100, r.Gold);
            Assert.AreEqual(0, r.Essence);
            Assert.AreEqual(1100, Gold(c));
            Assert.AreEqual(0, Essence(c));
            Assert.AreEqual(1007, c.Season.RankPoint);
        }

        [Test]
        public void UnknownEssenceKey_SkipsEssenceOnly_WithExactlyOneError()
        {
            Ctx c = Create(Data(Row(4, "AsyncPvP", "Win", 100, "Ice", 10)));

            LogAssert.Expect(LogType.Error, new Regex("EssenceKey 'Ice' is not in EssenceTypeTable"));
            // Only ONE Error is expected: had the wallet's own "unknown essence" Error fired too, the
            // test framework would fail this test on the unexpected Error log.
            MatchSettlementResult r = c.Settlement.Settle(Win());

            Assert.AreEqual("Ice", r.EssenceKey);
            Assert.AreEqual(0, r.Essence);
            Assert.AreEqual(100, r.Gold);
            Assert.AreEqual(0, Essence(c, "Ice"));
        }

        [Test]
        public void NonGeneralKnownKey_IsGranted()
        {
            Ctx c = Create(Data(Row(4, "AsyncPvP", "Win", 100, "Fire", 4)));
            c.Settlement.Settle(Win());
            Assert.AreEqual(4, Essence(c, "Fire"));
            Assert.AreEqual(0, Essence(c, "General"));
        }

        // ── Save discipline ──────────────────────────────────────────────

        [Test]
        public void Settle_SavesExactlyOnce()
        {
            Ctx c = Create(Data());
            Assert.AreEqual(0, c.Save.SaveCount, "construction saves nothing");

            c.Settlement.Settle(Win());
            Assert.AreEqual(1, c.Save.SaveCount);

            c.Settlement.Settle(Lose());
            Assert.AreEqual(2, c.Save.SaveCount, "one save per settlement");
        }

        [Test]
        public void SaveRoundTrip_PersistsCurrenciesAndRp()
        {
            Ctx c = Create(Data());
            c.Settlement.Settle(Win());

            var reloaded = new SaveService(c.Path);
            reloaded.Load();
            FakeGameData data = Data();
            var wallet = new PlayerWallet(data, reloaded);
            var season = new SeasonService(data, reloaded, new FakeClock(T0.AddDays(1)), new RewardTuning());

            Assert.AreEqual(1100, wallet.Get(CurrencyId.Gold));
            Assert.AreEqual(10, wallet.Get(CurrencyId.Essence("General")));
            Assert.AreEqual(1007, season.RankPoint);
            Assert.AreEqual(T0, season.SeasonStartUtc, "the season start pinned at first run is persisted by the settlement save");
        }

        // ── Boot-time validation ─────────────────────────────────────────

        [Test]
        public void Constructor_LogsValidatorIssues()
        {
            LogAssert.Expect(LogType.Error, new Regex("MatchSettlementService data: .*AsyncPvP × Draw"));
            Create(Data(Row(4, "AsyncPvP", "Win", 100, "General", 10), Row(5, "AsyncPvP", "Lose", 25, "General", 3)),
                validate: true);
        }

        [Test]
        public void Constructor_ShippedLikeData_LogsNoErrors()
        {
            // Any validator Error would be an unexpected Error log → the framework fails the test.
            Ctx c = Create(Data(), validate: true);
            Assert.IsNotNull(c.Settlement);
        }
    }
}
