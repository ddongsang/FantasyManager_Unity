using System;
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
    /// <summary>Manually advanced clock — recruit timing never depends on wall time.</summary>
    internal sealed class FakeClock : IClock
    {
        public DateTime UtcNow { get; set; }

        public FakeClock(DateTime start) => UtcNow = start;

        public void Advance(TimeSpan delta) => UtcNow += delta;
    }

    /// <summary>Counts Save() calls (the §5.7 "exactly one save per commit" seam).</summary>
    internal sealed class CountingSaveService : SaveService
    {
        public int SaveCount { get; private set; }

        public CountingSaveService(string path) : base(path) { }

        public override void Save()
        {
            SaveCount++;
            base.Save();
        }
    }

    /// <summary>
    /// Test shorthand from before A3.1: Start(tags) = start in the first empty slot. Start(int, tags) is the
    /// real API (an instance method, so it always wins over this overload for two-argument calls). When
    /// no slot is empty it targets slot 0 on purpose, which is then busy → SlotBusy.
    /// </summary>
    internal static class RecruitStartTestExtensions
    {
        public static RecruitStartOutcome Start(this RecruitService service, IReadOnlyList<string> tagTokens) =>
            service.Start(Math.Max(0, service.FindEmptySlot()), tagTokens);
    }

    /// <summary>
    /// acquisition spec §7 / §16 — RecruitService: tag validation, tag-bias distribution, grade
    /// time buckets (incl. missing-bucket fallback), result fixed at Start, Claim / SkipAndClaim
    /// rules and prices, slot normalization, first-empty-slot assignment, persistence, IsNew.
    /// </summary>
    public class RecruitServiceTests
    {
        private const int Seed = 4242;
        private static readonly DateTime T0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private readonly List<string> _paths = new();

        private sealed class Ctx
        {
            public SaveService Save;
            public PlayerWallet Wallet;
            public HeroCollection Heroes;
            public FakeClock Clock;
            public RecruitService Recruit;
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

        private static RecruitPoolData Pool(int id, int charId, int weight, params string[] tags) =>
            new RecruitPoolData { Id = id, CharacterId = charId, Weight = weight, Tags = tags };

        private static RecruitTagData Tag(int id, string token, string category) =>
            new RecruitTagData { Id = id, TagToken = token, DisplayName = token, Category = category };

        private static RecruitTimeData Time(int id, string grade, int seconds, int weight) =>
            new RecruitTimeData { Id = id, Grade = grade, DurationSeconds = seconds, Weight = weight };

        // Characters 1 SSR / 2 SR / 3 R / 4 N; four known tags.
        private static FakeGameData Build(RecruitPoolData[] pool, RecruitTimeData[] times)
        {
            var data = new FakeGameData();
            data.Add(Char(1, "SSR"), Char(2, "SR"), Char(3, "R"), Char(4, "N"));
            data.Add(Tag(1, "Class_Warrior", "Class"), Tag(2, "Class_Archer", "Class"),
                Tag(3, "Pers_Calm", "Personality"), Tag(4, "Pers_Kind", "Personality"));
            data.Add(pool);
            data.Add(times);
            return data;
        }

        private static RecruitTimeData[] OneHourForEveryGrade() => new[]
        {
            Time(1, "SSR", 3600, 1), Time(2, "SR", 3600, 1), Time(3, "R", 3600, 1), Time(4, "N", 3600, 1),
        };

        private static RecruitPoolData[] EqualPool() => new[]
        {
            Pool(1, 1, 10, "Class_Warrior"), Pool(2, 2, 10, "Class_Archer"),
            Pool(3, 3, 10, "Pers_Calm"), Pool(4, 4, 10, "Pers_Kind"),
        };

        private Ctx Create(FakeGameData data, long gold = 100000, long gem = 0, int seed = Seed, Func<int> seeds = null,
            AcquisitionTuning tuning = null, Action<SaveData> prepare = null, bool validate = false)
        {
            string path = MetaUiTestSupport.TempSavePath("recruit");
            _paths.Add(path);

            var save = new CountingSaveService(path);
            save.Load();
            save.Data.UserId = "user-1";
            save.Data.Wallet.Initialized = true;
            save.Data.Wallet.Gold = gold;
            save.Data.Wallet.Gem = gem;
            prepare?.Invoke(save.Data);

            return Assemble(data, save, path, new FakeClock(T0), seeds ?? (() => seed), tuning, validate);
        }

        private Ctx Assemble(FakeGameData data, SaveService save, string path, FakeClock clock, Func<int> seeds,
            AcquisitionTuning tuning, bool validate)
        {
            var wallet = new PlayerWallet(data, save);
            var heroes = new HeroCollection(save);
            heroes.Load();
            var recruit = new RecruitService(data, save, wallet, heroes, clock, seeds, tuning ?? new AcquisitionTuning(), validate);
            return new Ctx { Save = save, Wallet = wallet, Heroes = heroes, Clock = clock, Recruit = recruit, Path = path };
        }

        private static int StoredCharacter(Ctx c, int slot) => c.Save.Data.RecruitSlots[slot].CharacterId;

        // ── Start validation ─────────────────────────────────────────────

        [Test]
        public void Start_TagValidation_RejectsOverMaxDuplicateUnknownAndEmpty_AllowsZero()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));
            long gold = c.Wallet.Get(CurrencyId.Gold);

            var overMax = new[] { "Class_Warrior", "Class_Archer", "Pers_Calm", "Pers_Kind" }; // 4 > MaxTags 3
            var duplicate = new[] { "Class_Warrior", "Class_Warrior" };
            var unknown = new[] { "Class_Warrior", "Nope" };
            var empty = new[] { "" };

            foreach (string[] tags in new[] { overMax, duplicate, unknown, empty })
            {
                RecruitStartOutcome outcome = c.Recruit.Start(tags);
                Assert.IsFalse(outcome.Success);
                Assert.AreEqual(AcquisitionFailReason.InvalidTags, outcome.Reason);
                Assert.AreEqual(-1, outcome.SlotIndex);
            }
            Assert.AreEqual(gold, c.Wallet.Get(CurrencyId.Gold), "failed starts must not spend");
            Assert.IsFalse(File.Exists(c.Path), "failed starts must not save");
            Assert.AreEqual(0, c.Recruit.FindEmptySlot());

            Assert.IsTrue(c.Recruit.Start(Array.Empty<string>()).Success, "zero tags = no bias, allowed");
            Assert.IsTrue(c.Recruit.Start(null).Success, "null tags behave like zero tags");
            Assert.IsTrue(c.Recruit.Start(new[] { "Class_Warrior", "Class_Archer", "Pers_Calm" }).Success, "exactly MaxTags is fine");
        }

        [Test]
        public void Start_NoEmptySlot_And_InsufficientGold_LeaveStateUntouched()
        {
            Ctx full = Create(Build(EqualPool(), OneHourForEveryGrade()));
            for (int i = 0; i < 3; i++) Assert.IsTrue(full.Recruit.Start(null).Success);
            long gold = full.Wallet.Get(CurrencyId.Gold);

            RecruitStartOutcome noSlot = full.Recruit.Start(null); // all busy → targets slot 0
            Assert.AreEqual(AcquisitionFailReason.SlotBusy, noSlot.Reason);
            Assert.AreEqual(gold, full.Wallet.Get(CurrencyId.Gold));

            Ctx poor = Create(Build(EqualPool(), OneHourForEveryGrade()), gold: 499);
            RecruitStartOutcome noGold = poor.Recruit.Start(null);
            Assert.AreEqual(AcquisitionFailReason.InsufficientGold, noGold.Reason);
            Assert.AreEqual(499, poor.Wallet.Get(CurrencyId.Gold));
            Assert.AreEqual(SlotState.Empty, poor.Recruit.GetSlot(0).State);
            Assert.IsFalse(File.Exists(poor.Path));
        }

        [Test]
        public void Start_EmptyPool_IsDataError()
        {
            Ctx c = Create(Build(new RecruitPoolData[0], OneHourForEveryGrade()));

            LogAssert.Expect(LogType.Error, new Regex("no valid rows"));
            RecruitStartOutcome outcome = c.Recruit.Start(null);

            Assert.AreEqual(AcquisitionFailReason.DataError, outcome.Reason);
            Assert.AreEqual(100000, c.Wallet.Get(CurrencyId.Gold));
            Assert.IsFalse(File.Exists(c.Path));
        }

        [Test]
        public void Start_Success_SpendsGoldOnce_FiresChangedOnce_AndSaves()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));
            var changed = new List<CurrencyId>();
            c.Wallet.Changed += id => changed.Add(id);

            RecruitStartOutcome outcome = c.Recruit.Start(new[] { "Pers_Calm" });

            Assert.IsTrue(outcome.Success);
            Assert.AreEqual(0, outcome.SlotIndex);
            Assert.AreEqual(100000 - 500, c.Wallet.Get(CurrencyId.Gold));
            CollectionAssert.AreEqual(new[] { CurrencyId.Gold }, changed);
            Assert.AreEqual(SlotState.Running, c.Recruit.GetSlot(0).State);
            CollectionAssert.AreEqual(new[] { "Pers_Calm" }, c.Save.Data.RecruitSlots[0].TagTokens);
            Assert.IsTrue(File.Exists(c.Path));
        }

        [Test]
        public void Start_ThrowingWalletSubscriber_StillCommitsAndPersists()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));
            c.Wallet.Changed += _ => throw new InvalidOperationException("wallet boom");

            Assert.Throws<InvalidOperationException>(() => c.Recruit.Start(0, null));

            Assert.AreEqual(100000 - 500, c.Wallet.Get(CurrencyId.Gold), "the spend already happened");
            Assert.AreEqual(SlotState.Running, c.Recruit.GetSlot(0).State, "slot committed despite the throw");

            var reloaded = new SaveService(c.Path);
            reloaded.Load();
            Assert.IsTrue(reloaded.Data.RecruitSlots[0].Timer.InUse, "Save ran in the finally");
        }

        [Test]
        public void Start_PicksFirstEmptySlot_AfterAClaimFreesAnEarlierOne()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));

            Assert.AreEqual(0, c.Recruit.Start(null).SlotIndex);
            Assert.AreEqual(1, c.Recruit.Start(null).SlotIndex);

            c.Clock.Advance(TimeSpan.FromSeconds(3601));
            Assert.IsTrue(c.Recruit.Claim(0).Success);

            Assert.AreEqual(0, c.Recruit.Start(null).SlotIndex, "slot 0 is free again (slot 1 is merely Ready)");
            Assert.AreEqual(2, c.Recruit.Start(null).SlotIndex);
        }

        // ── Draw ─────────────────────────────────────────────────────────

        [Test]
        public void Start_GoldenSequence_CharacterThenTime_FromOneMetaRng()
        {
            // Independent model of §7.1: ONE MetaRng — Range(0, Σ Weight×100) for the character, then
            // Range(0, Σ time weights) for the duration, both cumulative in row-Id order.
            const int seed = 99;
            var pool = new[] { Pool(1, 1, 5), Pool(2, 2, 15), Pool(3, 3, 30), Pool(4, 4, 50) };
            var times = new[]
            {
                Time(1, "SSR", 3600, 1), Time(2, "SSR", 7200, 3), Time(3, "SR", 3600, 1), Time(4, "SR", 7200, 3),
                Time(5, "R", 3600, 1), Time(6, "R", 7200, 3), Time(7, "N", 3600, 1), Time(8, "N", 7200, 3),
            };
            Ctx c = Create(Build(pool, times), seed: seed);

            var model = new MetaRng(unchecked((uint)seed));
            int roll = model.Range(0, 10000);
            int expectedChar = roll < 500 ? 1 : roll < 2000 ? 2 : roll < 5000 ? 3 : 4;
            int expectedSeconds = model.Range(0, 4) < 1 ? 3600 : 7200;

            Assert.IsTrue(c.Recruit.Start(null).Success);

            Assert.AreEqual(expectedChar, StoredCharacter(c, 0));
            Assert.AreEqual(TimeSpan.FromSeconds(expectedSeconds), c.Recruit.GetSlot(0).Remaining);
        }

        [Test]
        public void Start_SameSeed_SameResult()
        {
            Ctx a = Create(Build(EqualPool(), OneHourForEveryGrade()), seed: 7);
            Ctx b = Create(Build(EqualPool(), OneHourForEveryGrade()), seed: 7);

            a.Recruit.Start(new[] { "Pers_Kind" });
            b.Recruit.Start(new[] { "Pers_Kind" });

            Assert.AreEqual(StoredCharacter(a, 0), StoredCharacter(b, 0));
            Assert.AreEqual(a.Recruit.GetSlot(0).Remaining, b.Recruit.GetSlot(0).Remaining);
        }

        [Test]
        public void TagBias_RaisesMatchedShare_AndDoesNotStackAcrossMatchingTags()
        {
            // Four equal rows; only character 1 carries Class_Warrior (and Pers_Calm).
            var pool = new[]
            {
                Pool(1, 1, 10, "Class_Warrior", "Pers_Calm"), Pool(2, 2, 10, "Class_Archer"),
                Pool(3, 3, 10, "Pers_Kind"), Pool(4, 4, 10),
            };
            const int draws = 400;

            int baseline = CountCharacterOne(pool, Array.Empty<string>(), draws);
            int oneTag = CountCharacterOne(pool, new[] { "Class_Warrior" }, draws);
            int twoMatchingTags = CountCharacterOne(pool, new[] { "Class_Warrior", "Pers_Calm" }, draws);

            // Expected shares: 25% baseline, 3/6 = 50% biased (paired seeds, std ≈ 10 draws).
            Assert.Greater(oneTag, baseline + 50, $"tag bias should raise character 1 (baseline {baseline}, tagged {oneTag})");
            Assert.That(oneTag, Is.InRange(150, 250));
            Assert.AreEqual(oneTag, twoMatchingTags, "matching two tags of the same row is still a single multiplier");
        }

        private int CountCharacterOne(RecruitPoolData[] pool, string[] tags, int draws, AcquisitionTuning tuning = null)
        {
            int next = 0;
            Ctx c = Create(Build(pool, OneHourForEveryGrade()), seeds: () => ++next, tuning: tuning);

            int hits = 0;
            for (int i = 0; i < draws; i++)
            {
                c.Save.Data.Wallet.Gold = 100000;
                RecruitStartOutcome outcome = c.Recruit.Start(tags);
                Assert.IsTrue(outcome.Success, outcome.Reason.ToString());

                RecruitSlotData slot = c.Save.Data.RecruitSlots[outcome.SlotIndex];
                if (slot.CharacterId == 1) hits++;
                SlotTimer.Clear(slot.Timer); // free the slot for the next draw
            }
            return hits;
        }

        [Test]
        public void TimeBucket_UsesTheGradesOwnRows_AndSkipsInvalidRows()
        {
            // Single SSR character. The SSR bucket has one valid row (86400s); rows with Duration ≤ 0 or
            // Weight ≤ 0 are huge decoys; other grades' rows must not leak in.
            var pool = new[] { Pool(1, 1, 10) };
            var times = new[]
            {
                Time(1, "SSR", 0, 1000000), Time(2, "SSR", 5000, 0), Time(3, "SSR", 86400, 1),
                Time(4, "N", 3600, 1000000), Time(5, "R", 7200, 1000000),
            };
            Ctx c = Create(Build(pool, times));

            Assert.IsTrue(c.Recruit.Start(null).Success);

            Assert.AreEqual(TimeSpan.FromSeconds(86400), c.Recruit.GetSlot(0).Remaining);
        }

        [Test]
        public void TimeBucket_Missing_FallsBackTo3600_AndLogsErrorEveryTime()
        {
            var pool = new[] { Pool(1, 4, 10) };                       // N character
            var times = new[] { Time(1, "SSR", 86400, 1) };            // no N bucket
            Ctx c = Create(Build(pool, times));

            LogAssert.Expect(LogType.Error, new Regex("no usable RecruitTimeTable row for grade N"));
            Assert.IsTrue(c.Recruit.Start(null).Success);
            Assert.AreEqual(TimeSpan.FromSeconds(3600), c.Recruit.GetSlot(0).Remaining);

            LogAssert.Expect(LogType.Error, new Regex("no usable RecruitTimeTable row for grade N")); // not deduplicated
            Assert.IsTrue(c.Recruit.Start(null).Success);
            Assert.AreEqual(TimeSpan.FromSeconds(3600), c.Recruit.GetSlot(1).Remaining);
        }

        [Test]
        public void Constructor_LogsValidatorIssues()
        {
            FakeGameData data = Build(new[] { Pool(1, 1, 10) }, new[] { Time(1, "N", 3600, 1) }); // SSR pool, only an N bucket
            string path = MetaUiTestSupport.TempSavePath("recruit");
            _paths.Add(path);
            var save = new SaveService(path);
            save.Load();

            // Validator order: unused-tag warnings (4 tags, none used by the pool) come before the time-bucket error.
            for (int i = 0; i < 4; i++) LogAssert.Expect(LogType.Warning, new Regex("is used by no pool row"));
            LogAssert.Expect(LogType.Error, new Regex("no valid row .* for grade SSR"));
            _ = new RecruitService(data, save, new PlayerWallet(data, save), new HeroCollection(save), new FakeClock(T0),
                () => Seed, new AcquisitionTuning());
        }

        // ── Claim ────────────────────────────────────────────────────────

        [Test]
        public void Claim_YieldsTheCharacterFixedAtStart_AndClearsTheSlot()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));
            c.Recruit.Start(new[] { "Class_Archer" });
            int fixedAtStart = StoredCharacter(c, 0);

            c.Clock.Advance(TimeSpan.FromHours(1));
            Assert.AreEqual(SlotState.Ready, c.Recruit.GetSlot(0).State);
            AcquireOutcome outcome = c.Recruit.Claim(0);

            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.AreEqual(fixedAtStart, outcome.Hero.CharacterId);
            HeroInfo hero = c.Heroes.Get(outcome.Hero.HeroId);
            Assert.IsNotNull(hero);
            Assert.AreEqual(fixedAtStart, hero.Genetic.CharacterId);
            Assert.AreEqual("user-1", hero.OwnerPlayerId);

            RecruitSlotData slot = c.Save.Data.RecruitSlots[0];
            Assert.IsFalse(slot.Timer.InUse);
            Assert.AreEqual(0, slot.CharacterId);
            Assert.IsEmpty(slot.TagTokens);
            Assert.AreEqual(SlotState.Empty, c.Recruit.GetSlot(0).State);
        }

        [Test]
        public void Claim_RejectsInvalidEmptyAndNotReadySlots_WithoutChangingState()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));
            c.Recruit.Start(null);
            int fixedAtStart = StoredCharacter(c, 0);
            c.Clock.Advance(TimeSpan.FromSeconds(3599));

            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Recruit.Claim(-1).Reason);
            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Recruit.Claim(99).Reason);
            Assert.AreEqual(AcquisitionFailReason.SlotEmpty, c.Recruit.Claim(1).Reason);
            AcquireOutcome early = c.Recruit.Claim(0);

            Assert.IsFalse(early.Success);
            Assert.AreEqual(AcquisitionFailReason.SlotNotReady, early.Reason);
            Assert.AreEqual(0, c.Heroes.Count);
            Assert.AreEqual(SlotState.Running, c.Recruit.GetSlot(0).State);
            Assert.AreEqual(fixedAtStart, StoredCharacter(c, 0));
            Assert.AreEqual(100000 - 500, c.Wallet.Get(CurrencyId.Gold));
        }

        [Test]
        public void Claim_UnknownStoredCharacter_IsDataError_AndKeepsTheSlot()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));
            c.Recruit.Start(null);
            c.Save.Data.RecruitSlots[0].CharacterId = 777; // data rolled back after Start
            c.Clock.Advance(TimeSpan.FromHours(2));

            LogAssert.Expect(LogType.Error, new Regex("slot character 777"));
            AcquireOutcome outcome = c.Recruit.Claim(0);

            Assert.AreEqual(AcquisitionFailReason.DataError, outcome.Reason);
            Assert.AreEqual(0, c.Heroes.Count);
            Assert.IsTrue(c.Save.Data.RecruitSlots[0].Timer.InUse);
        }

        [Test]
        public void IsNew_TrueForFirstOfACharacter_FalseWhenOwned()
        {
            Ctx c = Create(Build(new[] { Pool(1, 1, 10) }, OneHourForEveryGrade()));
            c.Recruit.Start(null);
            c.Recruit.Start(null);
            c.Clock.Advance(TimeSpan.FromHours(1));

            Assert.IsTrue(c.Recruit.Claim(0).Hero.IsNew, "first hero of character 1");
            Assert.IsFalse(c.Recruit.Claim(1).Hero.IsNew, "character 1 is owned now");

            Ctx owned = Create(Build(new[] { Pool(1, 1, 10) }, OneHourForEveryGrade()));
            owned.Heroes.Add(MetaUiTestSupport.MakeHero("owned", 1, acquiredAtTicks: 1));
            owned.Recruit.Start(null);
            owned.Clock.Advance(TimeSpan.FromHours(1));
            Assert.IsFalse(owned.Recruit.Claim(0).Hero.IsNew);
        }

        [Test]
        public void Claim_ReportsTheGradeFromTheCharacterTable()
        {
            Ctx c = Create(Build(new[] { Pool(1, 2, 10) }, OneHourForEveryGrade())); // SR only
            c.Recruit.Start(null);
            c.Clock.Advance(TimeSpan.FromHours(1));

            Assert.AreEqual(HeroGrade.SR, c.Recruit.Claim(0).Hero.Grade);
        }

        // ── SkipAndClaim ─────────────────────────────────────────────────

        private Ctx TwoHourCtx(long gem)
        {
            // Every grade has one 7200s bucket → remaining after Start = exactly 2h. 10 gems per hour.
            var times = new[] { Time(1, "SSR", 7200, 1), Time(2, "SR", 7200, 1), Time(3, "R", 7200, 1), Time(4, "N", 7200, 1) };
            Ctx c = Create(Build(EqualPool(), times), gem: gem);
            Assert.IsTrue(c.Recruit.Start(null).Success);
            return c;
        }

        [Test]
        public void SkipGemCost_AtHourBoundaries()
        {
            Ctx c = TwoHourCtx(gem: 0);

            Assert.AreEqual(20, c.Recruit.GetSlot(0).SkipGemCost, "exactly 2h left");

            c.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.AreEqual(20, c.Recruit.GetSlot(0).SkipGemCost, "1:59:59 rounds up to 2h");

            c.Clock.Advance(TimeSpan.FromSeconds(3599)); // elapsed 3600 → exactly 1h left
            Assert.AreEqual(10, c.Recruit.GetSlot(0).SkipGemCost, "exactly 1h left");

            c.Clock.Advance(TimeSpan.FromSeconds(3599)); // 1s left
            Assert.AreEqual(10, c.Recruit.GetSlot(0).SkipGemCost, "1s left rounds up to 1h");

            c.Clock.Advance(TimeSpan.FromSeconds(1));
            RecruitSlotView ready = c.Recruit.GetSlot(0);
            Assert.AreEqual(SlotState.Ready, ready.State);
            Assert.AreEqual(0, ready.SkipGemCost);
            Assert.AreEqual(TimeSpan.Zero, ready.Remaining);
        }

        [Test]
        public void SkipAndClaim_Running_PaysTheServiceComputedCost_ClaimsAndPersists()
        {
            Ctx c = TwoHourCtx(gem: 1000);
            c.Clock.Advance(TimeSpan.FromHours(1)); // exactly 1h left → 10 gems
            int fixedAtStart = StoredCharacter(c, 0);
            var changed = new List<CurrencyId>();
            c.Wallet.Changed += id => changed.Add(id);

            AcquireOutcome outcome = c.Recruit.SkipAndClaim(0);

            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.AreEqual(fixedAtStart, outcome.Hero.CharacterId);
            Assert.AreEqual(990, c.Wallet.Get(CurrencyId.Gem));
            CollectionAssert.AreEqual(new[] { CurrencyId.Gem }, changed);
            Assert.AreEqual(1, c.Heroes.Count);
            Assert.AreEqual(SlotState.Empty, c.Recruit.GetSlot(0).State);

            var reloaded = new SaveService(c.Path);
            reloaded.Load();
            Assert.AreEqual(1, reloaded.Data.Heroes.Count);
            Assert.AreEqual(990, reloaded.Data.Wallet.Gem);
            Assert.IsFalse(reloaded.Data.RecruitSlots[0].Timer.InUse);
        }

        [Test]
        public void SkipAndClaim_InsufficientGem_LeavesEverythingUnchanged()
        {
            Ctx c = TwoHourCtx(gem: 19); // price is 20
            int fixedAtStart = StoredCharacter(c, 0);

            AcquireOutcome outcome = c.Recruit.SkipAndClaim(0);

            Assert.IsFalse(outcome.Success);
            Assert.AreEqual(AcquisitionFailReason.InsufficientGem, outcome.Reason);
            Assert.AreEqual(19, c.Wallet.Get(CurrencyId.Gem));
            Assert.AreEqual(0, c.Heroes.Count);
            Assert.AreEqual(SlotState.Running, c.Recruit.GetSlot(0).State);
            Assert.AreEqual(fixedAtStart, StoredCharacter(c, 0));
        }

        [Test]
        public void SkipAndClaim_Ready_CostsNothing_And_Empty_IsSlotEmpty()
        {
            Ctx c = TwoHourCtx(gem: 0);
            Assert.AreEqual(AcquisitionFailReason.SlotEmpty, c.Recruit.SkipAndClaim(1).Reason);
            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Recruit.SkipAndClaim(9).Reason);

            c.Clock.Advance(TimeSpan.FromHours(2));
            AcquireOutcome outcome = c.Recruit.SkipAndClaim(0);

            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.AreEqual(0, c.Wallet.Get(CurrencyId.Gem));
            Assert.AreEqual(1, c.Heroes.Count);
        }

        // ── Slot list ────────────────────────────────────────────────────

        [Test]
        public void Normalization_PadsMissingSlots_AndTrimsEmptyExtras()
        {
            Ctx padded = Create(Build(EqualPool(), OneHourForEveryGrade()));
            Assert.AreEqual(3, padded.Recruit.SlotCount);
            Assert.AreEqual(3, padded.Save.Data.RecruitSlots.Count);

            Ctx trimmed = Create(Build(EqualPool(), OneHourForEveryGrade()),
                prepare: d => { for (int i = 0; i < 5; i++) d.RecruitSlots.Add(new RecruitSlotData()); });
            Assert.AreEqual(3, trimmed.Recruit.SlotCount);
        }

        [Test]
        public void Normalization_KeepsInUseExtraSlot_WithWarning_ButNeverStartsInIt()
        {
            LogAssert.Expect(LogType.Warning, new Regex("slot 4 is in use beyond the configured count 3"));
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()), prepare: d =>
            {
                for (int i = 0; i < 4; i++) d.RecruitSlots.Add(new RecruitSlotData());          // slots 0..3 empty
                var extra = new RecruitSlotData { CharacterId = 3 };
                SlotTimer.Start(extra.Timer, T0, 0);                                            // slot 4: in use, instantly ready
                d.RecruitSlots.Add(extra);
            });

            // Empty extra (index 3) trimmed, in-use extra kept → [0,1,2,extra].
            Assert.AreEqual(4, c.Recruit.SlotCount);
            Assert.AreEqual(SlotState.Ready, c.Recruit.GetSlot(3).State);

            for (int i = 0; i < 3; i++) Assert.IsTrue(c.Recruit.Start(null).Success);
            Assert.IsTrue(c.Recruit.Claim(3).Success, "the kept extra is claimable");
            Assert.AreEqual(-1, c.Recruit.FindEmptySlot(), "a claimed extra is never a Start target");
            Assert.AreEqual(AcquisitionFailReason.SlotBusy, c.Recruit.Start(null).Reason);
            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Recruit.Start(3, null).Reason,
                "the claimed (now empty) extra slot is beyond the configured count");
        }

        [Test]
        public void GetSlot_OutOfRange_IsEmpty()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));

            Assert.AreEqual(SlotState.Empty, c.Recruit.GetSlot(-1).State);
            Assert.AreEqual(SlotState.Empty, c.Recruit.GetSlot(50).State);
        }

        [Test]
        public void ConfiguredValues_AreExposed()
        {
            var tuning = new AcquisitionTuning(recruitGoldCost: 750, recruitMaxTags: 2, recruitSlotCount: 5);
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()), tuning: tuning);

            Assert.AreEqual(750, c.Recruit.GoldCost);
            Assert.AreEqual(2, c.Recruit.MaxTags);
            Assert.AreEqual(5, c.Recruit.SlotCount);
        }

        // ── Review follow-ups ────────────────────────────────────────────

        private static int Saves(Ctx c) => ((CountingSaveService)c.Save).SaveCount;

        private static RecruitTimeData[] TwoHourBuckets() => new[]
        {
            Time(1, "SSR", 7200, 1), Time(2, "SR", 7200, 1), Time(3, "R", 7200, 1), Time(4, "N", 7200, 1),
        };

        [Test]
        public void SaveCount_ZeroOnEveryFailurePath_ExactlyOneOnEachSuccess()
        {
            Ctx c = Create(Build(EqualPool(), TwoHourBuckets()), gem: 0);

            // Failures on an empty list.
            Assert.IsFalse(c.Recruit.Start(new[] { "Nope" }).Success);
            Assert.IsFalse(c.Recruit.Claim(-1).Success);
            Assert.IsFalse(c.Recruit.Claim(0).Success);          // SlotEmpty
            Assert.IsFalse(c.Recruit.SkipAndClaim(0).Success);   // SlotEmpty
            Assert.IsFalse(c.Recruit.SkipAndClaim(99).Success);  // InvalidSlot
            Assert.AreEqual(0, Saves(c));

            Assert.IsTrue(c.Recruit.Start(null).Success);
            Assert.AreEqual(1, Saves(c), "Start = exactly one save");

            // Failures with a running slot.
            Assert.IsFalse(c.Recruit.Start(new[] { "Class_Warrior", "Class_Warrior" }).Success);
            Assert.IsFalse(c.Recruit.Claim(0).Success);          // SlotNotReady
            Assert.IsFalse(c.Recruit.SkipAndClaim(0).Success);   // InsufficientGem (0 gems)
            c.Save.Data.Wallet.Gold = 100;
            Assert.IsFalse(c.Recruit.Start(null).Success);       // InsufficientGold
            c.Save.Data.Wallet.Gold = 100000;
            Assert.AreEqual(1, Saves(c));

            c.Clock.Advance(TimeSpan.FromHours(2));
            Assert.IsTrue(c.Recruit.Claim(0).Success);
            Assert.AreEqual(2, Saves(c), "Claim = exactly one save");

            Assert.IsTrue(c.Recruit.Start(null).Success);
            c.Save.Data.Wallet.Gem = 1000;
            Assert.IsTrue(c.Recruit.SkipAndClaim(0).Success);
            Assert.AreEqual(4, Saves(c), "Start + SkipAndClaim = one save each (spend, finish and claim share one)");
        }

        [Test]
        public void SkipAndClaim_UnknownStoredCharacter_IsDataError_NoSpendNoSave()
        {
            Ctx c = Create(Build(EqualPool(), TwoHourBuckets()), gem: 1000);
            c.Recruit.Start(null);
            c.Save.Data.RecruitSlots[0].CharacterId = 777;
            c.Clock.Advance(TimeSpan.FromHours(1)); // price would be 10
            int savesBefore = Saves(c);

            LogAssert.Expect(LogType.Error, new Regex("slot character 777"));
            AcquireOutcome outcome = c.Recruit.SkipAndClaim(0);

            Assert.AreEqual(AcquisitionFailReason.DataError, outcome.Reason);
            Assert.AreEqual(1000, c.Wallet.Get(CurrencyId.Gem));
            Assert.IsTrue(c.Save.Data.RecruitSlots[0].Timer.InUse);
            Assert.AreEqual(0, c.Heroes.Count);
            Assert.AreEqual(savesBefore, Saves(c));
        }

        [Test]
        public void Claim_WhenAChangedSubscriberThrows_SlotIsClearedAndSavedWithTheHero()
        {
            Ctx c = Create(Build(EqualPool(), TwoHourBuckets()));
            c.Recruit.Start(null);
            c.Clock.Advance(TimeSpan.FromHours(2));
            c.Heroes.Changed += () => throw new InvalidOperationException("boom");

            Assert.Throws<InvalidOperationException>(() => c.Recruit.Claim(0));

            Assert.IsFalse(c.Save.Data.RecruitSlots[0].Timer.InUse, "slot cleared before the hero was added");
            Assert.AreEqual(1, c.Heroes.Count);
            Assert.AreEqual(2, Saves(c), "Start + the claim's single (finally) save");

            var reloaded = new SaveService(c.Path);
            reloaded.Load();
            Assert.AreEqual(1, reloaded.Data.Heroes.Count);
            Assert.IsFalse(reloaded.Data.RecruitSlots[0].Timer.InUse);
        }

        [Test]
        public void SkipAndClaim_WhenAChangedSubscriberThrows_SpendHeroAndClearedSlotArePersisted()
        {
            Ctx c = Create(Build(EqualPool(), TwoHourBuckets()), gem: 1000);
            c.Recruit.Start(null);
            c.Clock.Advance(TimeSpan.FromHours(1)); // 10 gems
            c.Heroes.Changed += () => throw new InvalidOperationException("boom");

            Assert.Throws<InvalidOperationException>(() => c.Recruit.SkipAndClaim(0));

            Assert.AreEqual(990, c.Wallet.Get(CurrencyId.Gem));
            Assert.IsFalse(c.Save.Data.RecruitSlots[0].Timer.InUse);

            var reloaded = new SaveService(c.Path);
            reloaded.Load();
            Assert.AreEqual(990, reloaded.Data.Wallet.Gem);
            Assert.AreEqual(1, reloaded.Data.Heroes.Count);
            Assert.IsFalse(reloaded.Data.RecruitSlots[0].Timer.InUse);
        }

        [Test]
        public void Start_PoolAndTimeRowsInShuffledIdOrder_GiveTheAscendingIdResult()
        {
            // Rows are inserted in descending / shuffled Id order; the draw contract is Id ascending
            // (§7.1), so the result must match the ascending-order model (fails if the Sorts are removed).
            var pool = new[] { Pool(4, 4, 50), Pool(2, 2, 15), Pool(3, 3, 30), Pool(1, 1, 5) };
            var times = new[]
            {
                Time(8, "SSR", 7200, 3), Time(2, "SSR", 7200, 3), Time(1, "SSR", 3600, 1),
                Time(7, "SR", 7200, 3), Time(4, "SR", 7200, 3), Time(3, "SR", 3600, 1),
                Time(6, "R", 7200, 3), Time(5, "R", 3600, 1), Time(9, "R", 7200, 3),
                Time(12, "N", 7200, 3), Time(11, "N", 7200, 3), Time(10, "N", 3600, 1),
            };

            // Per grade the ascending order is [3600 w1, then 7200 w3 rows]: weights {1,3,3}, total 7.
            for (int seed = 100; seed < 120; seed++)
            {
                Ctx c = Create(Build(pool, times), seed: seed);

                var model = new MetaRng(unchecked((uint)seed));
                int roll = model.Range(0, 10000);
                int expectedChar = roll < 500 ? 1 : roll < 2000 ? 2 : roll < 5000 ? 3 : 4;
                int expectedSeconds = model.Range(0, 7) < 1 ? 3600 : 7200;

                Assert.IsTrue(c.Recruit.Start(null).Success);
                Assert.AreEqual(expectedChar, StoredCharacter(c, 0), $"seed {seed}");
                Assert.AreEqual(TimeSpan.FromSeconds(expectedSeconds), c.Recruit.GetSlot(0).Remaining, $"seed {seed}");
            }
        }

        [Test]
        public void TagBiasMultiplier_NotPositive_FallsBackToOne_WithWarning()
        {
            var pool = new[]
            {
                Pool(1, 1, 10, "Class_Warrior"), Pool(2, 2, 10), Pool(3, 3, 10), Pool(4, 4, 10),
            };
            var tags = new[] { "Class_Warrior" };

            LogAssert.Expect(LogType.Warning, new Regex("Recruit_TagBias_Multiplier=0 is invalid"));
            int invalid = CountCharacterOne(pool, tags, 60, new AcquisitionTuning(recruitTagBiasMultiplier: 0f));
            int one = CountCharacterOne(pool, tags, 60, new AcquisitionTuning(recruitTagBiasMultiplier: 1f));
            int none = CountCharacterOne(pool, Array.Empty<string>(), 60);

            Assert.AreEqual(one, invalid, "an invalid multiplier behaves as 1");
            Assert.AreEqual(none, invalid, "multiplier 1 = no bias");
        }

        [Test]
        public void TagBiasMultiplier_Fractional_RoundsHalfAwayFromZero()
        {
            // 0.125 is exact in binary: weight 1 × 100 × 0.125 = 12.5 → 13 (banker's rounding would give 12).
            // Row A (char 1, tagged) = 13, row B (char 2) = 100 → total 113.
            var pool = new[] { Pool(1, 1, 1, "Class_Warrior"), Pool(2, 2, 1) };
            int seed = 0;
            Ctx c = Create(Build(pool, OneHourForEveryGrade()), seeds: () => seed,
                tuning: new AcquisitionTuning(recruitTagBiasMultiplier: 0.125f));

            // Weights are 13 / 100 only for the tagged row; row B is 100 (untagged, base).
            for (seed = 1; seed <= 300; seed++)
            {
                c.Save.Data.Wallet.Gold = 100000;
                var model = new MetaRng(unchecked((uint)seed));
                int expected = model.Range(0, 113) < 13 ? 1 : 2;

                RecruitStartOutcome outcome = c.Recruit.Start(new[] { "Class_Warrior" });
                Assert.IsTrue(outcome.Success);
                RecruitSlotData slot = c.Save.Data.RecruitSlots[outcome.SlotIndex];
                Assert.AreEqual(expected, slot.CharacterId, $"seed {seed}");
                SlotTimer.Clear(slot.Timer);
            }
        }

        // ── Start(slot, tags) — A3.1 slot selection (spec §10.5) ─────────

        [Test]
        public void StartSlot_UsesTheGivenSlot_NotTheFirstEmpty()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));

            RecruitStartOutcome outcome = c.Recruit.Start(2, new[] { "Class_Archer" });

            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.AreEqual(2, outcome.SlotIndex);
            Assert.AreEqual(SlotState.Empty, c.Recruit.GetSlot(0).State);
            Assert.AreEqual(SlotState.Empty, c.Recruit.GetSlot(1).State);
            Assert.AreEqual(SlotState.Running, c.Recruit.GetSlot(2).State);
            Assert.AreEqual(0, c.Recruit.FindEmptySlot(), "FindEmptySlot is unchanged");
        }

        [Test]
        public void StartSlot_BusySlot_IsSlotBusy_WithNoStateChangeAndNoSave()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));
            Assert.IsTrue(c.Recruit.Start(1, null).Success);
            long gold = c.Wallet.Get(CurrencyId.Gold);
            int fixedAtStart = StoredCharacter(c, 1);
            int saves = Saves(c);

            RecruitStartOutcome outcome = c.Recruit.Start(1, new[] { "Pers_Calm" });

            Assert.IsFalse(outcome.Success);
            Assert.AreEqual(AcquisitionFailReason.SlotBusy, outcome.Reason);
            Assert.AreEqual(-1, outcome.SlotIndex);
            Assert.AreEqual(gold, c.Wallet.Get(CurrencyId.Gold));
            Assert.AreEqual(fixedAtStart, StoredCharacter(c, 1));
            Assert.IsEmpty(c.Save.Data.RecruitSlots[1].TagTokens, "the running slot keeps its original (empty) tags");
            Assert.AreEqual(saves, Saves(c));
        }

        [Test]
        public void StartSlot_OutOfRange_IsInvalidSlot_WithNoStateChangeAndNoSave()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));
            long gold = c.Wallet.Get(CurrencyId.Gold);

            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Recruit.Start(-1, null).Reason);
            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Recruit.Start(3, null).Reason);
            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Recruit.Start(99, null).Reason);

            Assert.AreEqual(gold, c.Wallet.Get(CurrencyId.Gold));
            Assert.AreEqual(0, Saves(c));
        }

        [Test]
        public void StartSlot_PreservedExtraSlot_IsInvalidSlot()
        {
            LogAssert.Expect(LogType.Warning, new Regex("slot 4 is in use beyond the configured count 3"));
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()), prepare: d =>
            {
                for (int i = 0; i < 4; i++) d.RecruitSlots.Add(new RecruitSlotData());
                var extra = new RecruitSlotData { CharacterId = 3 };
                SlotTimer.Start(extra.Timer, T0, 0);
                d.RecruitSlots.Add(extra);
            });
            Assert.AreEqual(4, c.Recruit.SlotCount);

            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Recruit.Start(3, null).Reason, "extra slot (in use)");
            Assert.IsTrue(c.Recruit.Claim(3).Success);
            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Recruit.Start(3, null).Reason, "extra slot (claimed, empty)");
        }

        [Test]
        public void GetSlot_ExposesTheChosenTagsWhileRunning_ButNeverTheCharacter()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));
            Assert.IsEmpty(c.Recruit.GetSlot(0).TagTokens, "empty slot");

            Assert.IsTrue(c.Recruit.Start(0, new[] { "Class_Warrior", "Pers_Calm" }).Success);

            RecruitSlotView running = c.Recruit.GetSlot(0);
            CollectionAssert.AreEqual(new[] { "Class_Warrior", "Pers_Calm" }, running.TagTokens);
            Assert.AreEqual(SlotState.Running, running.State);

            // The view has no result member at all (spec §10.5 — tags are an input, the character stays hidden).
            foreach (System.Reflection.FieldInfo field in typeof(RecruitSlotView).GetFields())
            {
                StringAssert.DoesNotContain("Character", field.Name);
                StringAssert.DoesNotContain("Hero", field.Name);
            }

            c.Clock.Advance(TimeSpan.FromHours(1));
            CollectionAssert.AreEqual(new[] { "Class_Warrior", "Pers_Calm" }, c.Recruit.GetSlot(0).TagTokens, "still shown when Ready");

            Assert.IsTrue(c.Recruit.Claim(0).Success);
            Assert.IsEmpty(c.Recruit.GetSlot(0).TagTokens, "cleared with the claim");
        }

        [Test]
        public void GetSlot_TagTokens_AreACopy()
        {
            Ctx c = Create(Build(EqualPool(), OneHourForEveryGrade()));
            c.Recruit.Start(0, new[] { "Class_Warrior" });

            var tags = (string[])c.Recruit.GetSlot(0).TagTokens;
            tags[0] = "tampered";

            CollectionAssert.AreEqual(new[] { "Class_Warrior" }, c.Save.Data.RecruitSlots[0].TagTokens);
        }

        // ── Persistence ──────────────────────────────────────────────────

        [Test]
        public void RoundTrip_ReloadedSaveKeepsSlotsHeroesAndWallet()
        {
            FakeGameData data = Build(EqualPool(), OneHourForEveryGrade());
            Ctx first = Create(data, gem: 25);
            first.Recruit.Start(new[] { "Class_Warrior", "Pers_Calm" });
            int fixedAtStart = StoredCharacter(first, 0);

            // Restart: fresh SaveService / services over the same file, same clock instant.
            var reloaded = new SaveService(first.Path);
            reloaded.Load();
            Ctx second = Assemble(data, reloaded, first.Path, new FakeClock(T0), () => Seed, null, validate: false);

            Assert.AreEqual(100000 - 500, second.Wallet.Get(CurrencyId.Gold));
            Assert.AreEqual(25, second.Wallet.Get(CurrencyId.Gem));
            Assert.AreEqual(SlotState.Running, second.Recruit.GetSlot(0).State);
            Assert.AreEqual(TimeSpan.FromHours(1), second.Recruit.GetSlot(0).Remaining);
            CollectionAssert.AreEqual(new[] { "Class_Warrior", "Pers_Calm" }, reloaded.Data.RecruitSlots[0].TagTokens);

            second.Clock.Advance(TimeSpan.FromHours(1));
            AcquireOutcome claimed = second.Recruit.Claim(0);
            Assert.IsTrue(claimed.Success, claimed.Reason.ToString());
            Assert.AreEqual(fixedAtStart, claimed.Hero.CharacterId, "the stored result survives the restart");

            var again = new SaveService(first.Path);
            again.Load();
            Assert.AreEqual(1, again.Data.Heroes.Count);
            Assert.AreEqual(fixedAtStart, again.Data.Heroes[0].Genetic.CharacterId);
            Assert.IsFalse(again.Data.RecruitSlots[0].Timer.InUse);
            Assert.AreEqual(100000 - 500, again.Data.Wallet.Gold);
            Assert.AreEqual(25, again.Data.Wallet.Gem);
        }
    }
}
