using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// acquisition spec §6 / §16 — GachaService: validation leaves state untouched,
    /// 60/120 pity boundaries + priority, rate-up fallback, 10-pull guarantee,
    /// counter rules (Q2), IsNew, determinism, persistence.
    ///
    /// "Dominant" rows use Probability 100000 (weight 1e8) against "rare" rows of
    /// 0.001 (weight 1), so with a fixed seed the outcome of an unrestricted draw is
    /// the dominant row; restricted pools (pity / guarantee) prove themselves by
    /// yielding the rare row.
    /// </summary>
    public class GachaServiceTests
    {
        private const int BannerId = 1;
        private const int SsrA = 10;  // SSR (rate-up candidate)
        private const int SsrB = 11;  // SSR
        private const int SrC = 20;   // SR
        private const int RD = 30;    // R
        private const int RE = 31;    // R

        private const float Dominant = 100000f;
        private const float Rare = 0.001f;
        private const int Seed = 12345;

        private readonly List<string> _paths = new();

        private sealed class Ctx
        {
            public SaveService Save;
            public PlayerWallet Wallet;
            public HeroCollection Heroes;
            public GachaService Gacha;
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

        private static CharacterData Char(int id, string grade) => new CharacterData
        {
            Id = id, DisplayName = "C" + id, ClassId = "Warrior", Grade = grade,
            InitialPersonalityId = 1, InitialBasicSkillId = 1, InitialLeaderTraitId = 1,
        };

        private static FakeGameData Data(int rateUpId, params (int rowId, int charId, float prob)[] rows)
        {
            var data = new FakeGameData();
            data.Add(Char(SsrA, "SSR"), Char(SsrB, "SSR"), Char(SrC, "SR"), Char(RD, "R"), Char(RE, "R"));
            data.Add(new GachaBannerData { Id = 1, BannerId = BannerId, DisplayName = "Test", RateUpCharacterId = rateUpId });
            foreach ((int rowId, int charId, float prob) in rows)
            {
                data.Add(new GachaBannerCharData { Id = rowId, BannerId = BannerId, CharacterId = charId, Probability = prob });
            }
            return data;
        }

        private Ctx Create(FakeGameData data, long tickets, int pity = 0, int rateUp = 0, int seed = Seed,
            AcquisitionTuning tuning = null)
        {
            string path = MetaUiTestSupport.TempSavePath("gacha");
            _paths.Add(path);

            var save = new SaveService(path);
            save.Load();
            save.Data.UserId = "user-1";
            save.Data.Wallet.Initialized = true;
            save.Data.Wallet.Ticket = tickets;
            save.Data.Gacha.PityCount = pity;
            save.Data.Gacha.RateUpCount = rateUp;

            var wallet = new PlayerWallet(data, save);
            var heroes = new HeroCollection(save);
            // validateData:false — these banners are deliberately partial (boot validation is covered
            // by Constructor_LogsValidatorIssues + GachaDataValidatorTests).
            var gacha = new GachaService(data, save, wallet, heroes, () => seed, tuning ?? new AcquisitionTuning(), validateData: false);
            return new Ctx { Save = save, Wallet = wallet, Heroes = heroes, Gacha = gacha, Path = path };
        }

        private static int[] CharIds(GachaPullOutcome outcome)
        {
            var ids = new int[outcome.Results.Count];
            for (int i = 0; i < ids.Length; i++) ids[i] = outcome.Results[i].CharacterId;
            return ids;
        }

        // ── Validation ───────────────────────────────────────────────────

        [Test]
        public void Pull_InsufficientTicket_LeavesStateUnchanged_AndDoesNotSave()
        {
            Ctx c = Create(Data(0, (1, RD, Dominant)), tickets: 5, pity: 7, rateUp: 9);

            GachaPullOutcome outcome = c.Gacha.Pull(BannerId, 10);

            Assert.IsFalse(outcome.Success);
            Assert.AreEqual(AcquisitionFailReason.InsufficientTicket, outcome.Reason);
            Assert.IsEmpty(outcome.Results);
            Assert.AreEqual(5, c.Wallet.Get(CurrencyId.Ticket));
            Assert.AreEqual(0, c.Heroes.Count);
            Assert.AreEqual(7, c.Save.Data.Gacha.PityCount);
            Assert.AreEqual(9, c.Save.Data.Gacha.RateUpCount);
            Assert.IsFalse(File.Exists(c.Path), "a failed pull must not save");
        }

        [Test]
        public void Pull_InvalidCount_And_InvalidBanner()
        {
            Ctx c = Create(Data(0, (1, RD, Dominant)), tickets: 100);

            Assert.AreEqual(AcquisitionFailReason.InvalidCount, c.Gacha.Pull(BannerId, 5).Reason);
            Assert.AreEqual(AcquisitionFailReason.InvalidCount, c.Gacha.Pull(BannerId, 0).Reason);
            Assert.AreEqual(AcquisitionFailReason.InvalidBanner, c.Gacha.Pull(99, 1).Reason);
            Assert.AreEqual(100, c.Wallet.Get(CurrencyId.Ticket));
            Assert.IsFalse(File.Exists(c.Path));
        }

        [Test]
        public void Pull_BannerWithOnlyUnknownCharacters_IsInvalidBanner()
        {
            Ctx c = Create(Data(0, (1, 999, Dominant)), tickets: 100);

            LogAssert.Expect(LogType.Error, new Regex("unknown character 999"));
            LogAssert.Expect(LogType.Error, new Regex("no valid rows"));
            GachaPullOutcome outcome = c.Gacha.Pull(BannerId, 1);

            Assert.AreEqual(AcquisitionFailReason.InvalidBanner, outcome.Reason);
            Assert.AreEqual(100, c.Wallet.Get(CurrencyId.Ticket));
        }

        [Test]
        public void GetTicketCost_And_GetBanners()
        {
            Ctx c = Create(Data(SsrA, (1, RD, Dominant)), tickets: 0);

            Assert.AreEqual(1, c.Gacha.GetTicketCost(1));
            Assert.AreEqual(10, c.Gacha.GetTicketCost(10));
            Assert.AreEqual(-1, c.Gacha.GetTicketCost(2));

            IReadOnlyList<GachaBannerView> banners = c.Gacha.GetBanners();
            Assert.AreEqual(1, banners.Count);
            Assert.AreEqual(BannerId, banners[0].BannerId);
            Assert.AreEqual(SsrA, banners[0].RateUpCharacterId);
        }

        // ── Pity ─────────────────────────────────────────────────────────

        [Test]
        public void Pity60_TriggersExactlyOnThe60thDrawSinceLastSsr()
        {
            Ctx c = Create(Data(0, (1, SsrB, Rare), (2, RD, Dominant)), tickets: 10, pity: 58);

            GachaPullOutcome draw59 = c.Gacha.Pull(BannerId, 1);
            Assert.AreEqual(RD, draw59.Results[0].CharacterId, "59th draw is unrestricted");
            Assert.AreEqual(59, c.Gacha.GetStatus().PityCount);

            GachaPullOutcome draw60 = c.Gacha.Pull(BannerId, 1);
            Assert.AreEqual(SsrB, draw60.Results[0].CharacterId, "60th draw is SSR-guaranteed");
            Assert.AreEqual(HeroGrade.SSR, draw60.Results[0].Grade);
            Assert.AreEqual(0, c.Gacha.GetStatus().PityCount, "SSR resets the pity counter");
        }

        [Test]
        public void Pity60_InsideTenPull_HitsTheRightDraw()
        {
            Ctx c = Create(Data(0, (1, SsrB, Rare), (2, RD, Dominant)), tickets: 10, pity: 55);

            int[] ids = CharIds(c.Gacha.Pull(BannerId, 10));

            // p=55 → draw index 4 is the 60th since the last SSR.
            CollectionAssert.AreEqual(new[] { RD, RD, RD, RD, SsrB, RD, RD, RD, RD, RD }, ids);
            Assert.AreEqual(5, c.Gacha.GetStatus().PityCount);
        }

        [Test]
        public void RateUp120_HasPriorityOver60_WhenBothReached()
        {
            // Inside the SSR pool SsrB dominates — so getting SsrA proves the rate-up pool (①) was used.
            FakeGameData data = Data(SsrA, (1, SsrA, Rare), (2, SsrB, Dominant), (3, RD, Dominant));

            Ctx onlyPity = Create(data, tickets: 1, pity: 59, rateUp: 0);
            Assert.AreEqual(SsrB, onlyPity.Gacha.Pull(BannerId, 1).Results[0].CharacterId, "60 alone → SSR pool");

            Ctx both = Create(data, tickets: 1, pity: 59, rateUp: 119);
            GachaPullOutcome outcome = both.Gacha.Pull(BannerId, 1);

            Assert.AreEqual(SsrA, outcome.Results[0].CharacterId, "120 wins over 60");
            Assert.AreEqual(0, both.Gacha.GetStatus().PityCount);
            Assert.AreEqual(0, both.Gacha.GetStatus().RateUpCount);
        }

        [Test]
        public void RateUp120_LowerBoundary_119thDrawIsNotForced()
        {
            // r=118 → this draw is the 119th since the last rate-up: unrestricted (rate-up row is rare).
            Ctx c = Create(Data(SsrA, (1, SsrA, Rare), (2, RD, Dominant)), tickets: 1, pity: 0, rateUp: 118);

            Assert.AreEqual(RD, c.Gacha.Pull(BannerId, 1).Results[0].CharacterId);
            Assert.AreEqual(119, c.Gacha.GetStatus().RateUpCount);
        }

        [Test]
        public void RateUp120_WithoutRateUpRow_FallsBackToSsrPool_LogsError_AndConsumesGuarantee()
        {
            // Banner declares SsrA as rate-up but has no row for it.
            Ctx c = Create(Data(SsrA, (1, SsrB, Rare), (2, RD, Dominant)), tickets: 1, pity: 0, rateUp: 119);

            LogAssert.Expect(LogType.Error, new Regex(@"draw #1 .*RateUp pool is empty, falling back to SSR"));
            GachaPullOutcome outcome = c.Gacha.Pull(BannerId, 1);

            Assert.IsTrue(outcome.Success);
            Assert.AreEqual(SsrB, outcome.Results[0].CharacterId);
            Assert.AreEqual(0, c.Gacha.GetStatus().PityCount);
            Assert.AreEqual(0, c.Gacha.GetStatus().RateUpCount, "a ①-tier draw consumes the 120 guarantee even after fallback");
        }

        [Test]
        public void Ssr60_WithoutSsrRow_FallsBack_LogsError_AndConsumesGuarantee()
        {
            // No SSR row at all: the 60th draw falls to the next non-empty pool (③ SR+ → SrC).
            Ctx c = Create(Data(0, (1, SrC, Rare), (2, RD, Dominant)), tickets: 1, pity: 59);

            LogAssert.Expect(LogType.Error, new Regex(@"draw #1 .*SSR pool is empty, falling back to TenPullGuarantee"));
            GachaPullOutcome outcome = c.Gacha.Pull(BannerId, 1);

            Assert.IsTrue(outcome.Success);
            Assert.AreEqual(SrC, outcome.Results[0].CharacterId);
            Assert.AreEqual(0, c.Gacha.GetStatus().PityCount, "a ②-tier draw consumes the 60 guarantee even after fallback");
        }

        [Test]
        public void Fallback_LogsErrorEveryTime_NotDeduplicated()
        {
            Ctx c = Create(Data(SsrA, (1, SsrB, Rare), (2, RD, Dominant)), tickets: 2, rateUp: 119);

            LogAssert.Expect(LogType.Error, new Regex("RateUp pool is empty"));
            c.Gacha.Pull(BannerId, 1);

            c.Save.Data.Gacha.RateUpCount = 119; // reach the guarantee again
            LogAssert.Expect(LogType.Error, new Regex("RateUp pool is empty"));
            c.Gacha.Pull(BannerId, 1);
        }

        [Test]
        public void Constructor_LogsValidatorIssues()
        {
            FakeGameData data = Data(SsrA, (1, SsrB, 50f), (2, RD, 50f)); // rate-up SsrA has no row
            string path = MetaUiTestSupport.TempSavePath("gacha");
            _paths.Add(path);
            var save = new SaveService(path);
            save.Load();

            LogAssert.Expect(LogType.Error, new Regex("RateUpCharacterId=10 has no valid row"));
            _ = new GachaService(data, save, new PlayerWallet(data, save), new HeroCollection(save), () => Seed,
                new AcquisitionTuning());
        }

        [Test]
        public void GoldenSequence_FixedSeed_OneRangeDrawPerPull_InIdOrder()
        {
            // Guarantees disabled (huge thresholds, min grade N) so every draw is an unrestricted pick.
            // Expected ids come from an independent model of the draw contract: one
            // MetaRng.Range(0, total) per draw, cumulative weights in row-Id order. Any change in RNG
            // consumption (extra draws, reordering, different mapping) breaks this.
            const int seed = 424242;
            int[] charIds = { SsrA, SsrB, SrC, RD, RE };
            int[] weights = { 5000, 10000, 15000, 30000, 40000 }; // Probability 5/10/15/30/40 %
            FakeGameData data = Data(0, (1, SsrA, 5f), (2, SsrB, 10f), (3, SrC, 15f), (4, RD, 30f), (5, RE, 40f));
            var tuning = new AcquisitionTuning(gachaPitySsrCount: 100000, gachaPityRateUpCount: 100000,
                gachaTenPullMinGrade: HeroGrade.N);
            Ctx c = Create(data, tickets: 10, seed: seed, tuning: tuning);

            var model = new MetaRng(unchecked((uint)seed));
            var expected = new int[10];
            for (int i = 0; i < 10; i++)
            {
                int roll = model.Range(0, 100000);
                int cumulative = 0;
                for (int k = 0; k < weights.Length; k++)
                {
                    cumulative += weights[k];
                    if (roll < cumulative) { expected[i] = charIds[k]; break; }
                }
            }

            CollectionAssert.AreEqual(expected, CharIds(c.Gacha.Pull(BannerId, 10)));
        }

        // ── 10-pull guarantee ────────────────────────────────────────────

        [Test]
        public void TenPull_WithoutSrPlus_TenthDrawIsRestrictedToSrPlus()
        {
            Ctx c = Create(Data(0, (1, SrC, Rare), (2, RD, Dominant)), tickets: 10);

            GachaPullOutcome outcome = c.Gacha.Pull(BannerId, 10);

            CollectionAssert.AreEqual(new[] { RD, RD, RD, RD, RD, RD, RD, RD, RD, SrC }, CharIds(outcome));
            Assert.AreEqual(HeroGrade.SR, outcome.Results[9].Grade);
            Assert.AreEqual(10, c.Gacha.GetStatus().PityCount, "SR does not reset the SSR pity");
        }

        [Test]
        public void TenPull_ThatAlreadyHadSrPlus_IsNotRestricted()
        {
            // p=59 forces an SSR on draw 1 → the 10th draw stays unrestricted (dominant R).
            Ctx c = Create(Data(0, (1, SsrB, Rare), (2, SrC, Rare), (3, RD, Dominant)), tickets: 10, pity: 59);

            GachaPullOutcome outcome = c.Gacha.Pull(BannerId, 10);

            Assert.AreEqual(SsrB, outcome.Results[0].CharacterId);
            Assert.AreEqual(RD, outcome.Results[9].CharacterId);
            Assert.AreEqual(9, c.Gacha.GetStatus().PityCount);
        }

        [Test]
        public void SinglePull_IsNeverGuaranteeRestricted()
        {
            Ctx c = Create(Data(0, (1, SrC, Rare), (2, RD, Dominant)), tickets: 1);

            Assert.AreEqual(RD, c.Gacha.Pull(BannerId, 1).Results[0].CharacterId);
        }

        // ── Counters (Q2) ────────────────────────────────────────────────

        [Test]
        public void Counters_NaturalRateUpDraw_ResetsBoth()
        {
            Ctx c = Create(Data(SsrA, (1, SsrA, Dominant), (2, RD, Rare)), tickets: 1, pity: 10, rateUp: 50);

            Assert.AreEqual(SsrA, c.Gacha.Pull(BannerId, 1).Results[0].CharacterId);
            Assert.AreEqual(0, c.Gacha.GetStatus().PityCount);
            Assert.AreEqual(0, c.Gacha.GetStatus().RateUpCount);
        }

        [Test]
        public void Counters_OtherSsr_ResetsPityOnly()
        {
            Ctx c = Create(Data(SsrA, (1, SsrA, Rare), (2, SsrB, Dominant)), tickets: 1, pity: 10, rateUp: 50);

            Assert.AreEqual(SsrB, c.Gacha.Pull(BannerId, 1).Results[0].CharacterId);
            Assert.AreEqual(0, c.Gacha.GetStatus().PityCount);
            Assert.AreEqual(51, c.Gacha.GetStatus().RateUpCount);
        }

        [Test]
        public void Counters_NonSsr_IncrementsBoth()
        {
            Ctx c = Create(Data(SsrA, (1, SsrA, Rare), (2, RD, Dominant)), tickets: 1, pity: 10, rateUp: 50);

            c.Gacha.Pull(BannerId, 1);
            Assert.AreEqual(11, c.Gacha.GetStatus().PityCount);
            Assert.AreEqual(51, c.Gacha.GetStatus().RateUpCount);
        }

        // ── IsNew ────────────────────────────────────────────────────────

        [Test]
        public void IsNew_FirstOccurrenceOnly_AndNotForOwnedCharacters()
        {
            Ctx c = Create(Data(0, (1, SrC, Rare), (2, RD, Dominant)), tickets: 11);
            c.Heroes.Add(MetaUiTestSupport.MakeHero("owned-sr", SrC, acquiredAtTicks: 1));

            GachaPullOutcome outcome = c.Gacha.Pull(BannerId, 10);

            Assert.AreEqual(RD, outcome.Results[0].CharacterId);
            Assert.IsTrue(outcome.Results[0].IsNew, "first RD in this pull, not owned before");
            for (int i = 1; i < 9; i++) Assert.IsFalse(outcome.Results[i].IsNew, $"duplicate RD at {i}");
            Assert.AreEqual(SrC, outcome.Results[9].CharacterId);
            Assert.IsFalse(outcome.Results[9].IsNew, "SrC was owned before the pull");

            Assert.IsFalse(c.Gacha.Pull(BannerId, 1).Results[0].IsNew, "RD is owned now");
        }

        // ── Determinism / commit ─────────────────────────────────────────

        [Test]
        public void SameSeedAndState_GiveSameResults()
        {
            FakeGameData data = Data(SsrA, (1, SsrA, 25f), (2, SsrB, 25f), (3, SrC, 25f), (4, RD, 25f), (5, RE, 25f));

            Ctx a = Create(data, tickets: 10, pity: 3, rateUp: 40, seed: 777);
            Ctx b = Create(data, tickets: 10, pity: 3, rateUp: 40, seed: 777);

            GachaPullOutcome ra = a.Gacha.Pull(BannerId, 10);
            GachaPullOutcome rb = b.Gacha.Pull(BannerId, 10);

            CollectionAssert.AreEqual(CharIds(ra), CharIds(rb));
            Assert.AreEqual(a.Gacha.GetStatus().PityCount, b.Gacha.GetStatus().PityCount);
            Assert.AreEqual(a.Gacha.GetStatus().RateUpCount, b.Gacha.GetStatus().RateUpCount);
        }

        [Test]
        public void Success_CommitsSpendHeroesCountersAndPersistsThem()
        {
            Ctx c = Create(Data(0, (1, SrC, Rare), (2, RD, Dominant)), tickets: 10);
            int changedEvents = 0;
            c.Wallet.Changed += _ => changedEvents++;

            GachaPullOutcome outcome = c.Gacha.Pull(BannerId, 10);

            Assert.IsTrue(outcome.Success);
            Assert.AreEqual(10, outcome.Results.Count);
            Assert.AreEqual(0, c.Wallet.Get(CurrencyId.Ticket));
            Assert.AreEqual(1, changedEvents, "one Changed(Ticket)");
            Assert.AreEqual(10, c.Heroes.Count);
            for (int i = 0; i < 10; i++)
            {
                HeroInfo hero = c.Heroes.Get(outcome.Results[i].HeroId);
                Assert.IsNotNull(hero);
                Assert.AreEqual("user-1", hero.OwnerPlayerId);
                Assert.AreEqual(outcome.Results[i].CharacterId, hero.Genetic.CharacterId);
            }

            // The save file holds the new heroes too (not just the wallet/counters).
            Assert.IsTrue(File.Exists(c.Path));
            var reloaded = new SaveService(c.Path);
            reloaded.Load();
            Assert.AreEqual(10, reloaded.Data.Heroes.Count);
            Assert.AreEqual(0, reloaded.Data.Wallet.Ticket);
            Assert.AreEqual(10, reloaded.Data.Gacha.PityCount);
            Assert.AreEqual(10, reloaded.Data.Gacha.RateUpCount);
        }

        [Test]
        public void Pull_WhenAChangedSubscriberThrows_CountersWrittenAllHeroesAddedAndSaved()
        {
            Ctx c = Create(Data(0, (1, SrC, Rare), (2, RD, Dominant)), tickets: 10);
            int calls = 0;
            c.Heroes.Changed += () =>
            {
                calls++;
                if (calls == 1) throw new System.InvalidOperationException("boom");
            };

            Assert.Throws<System.InvalidOperationException>(() => c.Gacha.Pull(BannerId, 10));

            // Spend + counters committed, no hero lost to the throwing first notification.
            Assert.AreEqual(0, c.Wallet.Get(CurrencyId.Ticket));
            Assert.AreEqual(10, c.Gacha.GetStatus().PityCount);
            Assert.AreEqual(10, c.Heroes.Count);
            Assert.AreEqual(10, calls, "every Add still notified");

            var reloaded = new SaveService(c.Path);
            reloaded.Load();
            Assert.AreEqual(10, reloaded.Data.Heroes.Count);
            Assert.AreEqual(0, reloaded.Data.Wallet.Ticket);
            Assert.AreEqual(10, reloaded.Data.Gacha.PityCount);
        }

        [Test]
        public void ResetPity_ZeroesCountersAndSaves()
        {
            Ctx c = Create(Data(0, (1, RD, Dominant)), tickets: 0, pity: 33, rateUp: 77);

            c.Gacha.ResetPity();

            Assert.AreEqual(0, c.Gacha.GetStatus().PityCount);
            Assert.AreEqual(0, c.Gacha.GetStatus().RateUpCount);
            Assert.IsTrue(File.Exists(c.Path));
        }

        [Test]
        public void SeedSource_Default_DiffersOnConsecutiveCalls()
        {
            System.Func<int> next = SeedSource.Default();
            Assert.AreNotEqual(next(), next());
        }
    }
}
