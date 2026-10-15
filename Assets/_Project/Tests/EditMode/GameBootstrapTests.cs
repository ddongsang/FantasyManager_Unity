using System;
using System.IO;
using FantasyManager.App;
using FantasyManager.Core;
using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class GameBootstrapTests
    {
        // Inject a temp-path SaveService so bootstrap (esp. EnsureLocalUserId's
        // first-run write) never touches the developer's real save slot.
        private string _tempSavePath;

        [SetUp]
        public void SetUp()
        {
            _tempSavePath = Path.Combine(Path.GetTempPath(), $"fm_bootstrap_test_{Guid.NewGuid():N}.json");
        }

        [TearDown]
        public void TearDown()
        {
            GameServices.Reset(); // avoid cross-test static leakage
            if (File.Exists(_tempSavePath))
            {
                File.Delete(_tempSavePath);
            }
        }

        private void Init() => GameBootstrap.InitializeServices(new SaveService(_tempSavePath));

        [Test]
        public void GameBootstrap_InitRegistersServices()
        {
            Init();

            Assert.IsTrue(GameServices.IsReady);
            Assert.IsNotNull(GameServices.Data);
            Assert.IsNotNull(GameServices.Save);
            Assert.IsNotNull(GameServices.Heroes);
            Assert.IsNotNull(GameServices.DeckPresets);
            Assert.IsNotNull(GameServices.SceneFlow);
            // DeckPresetService size-normalizes the save section at construction (meta-ui §3.2).
            Assert.AreEqual(GameServices.DeckPresets.MaxPresets, GameServices.Save.Data.DeckPresets.Count);
        }

        [Test]
        public void GameBootstrap_RegistersClockAndWallet_WithInitialGrant()
        {
            Init(); // fresh save (no Wallet section content) -> one-time initial grant

            Assert.IsNotNull(GameServices.Clock);
            Assert.IsInstanceOf<OffsetClock>(GameServices.Clock);
            Assert.IsNotNull(GameServices.Wallet);
            Assert.IsTrue(GameServices.Save.Data.Wallet.Initialized);
            Assert.AreEqual(GameServices.Data.GetConstant("Player_Initial_Gold", -1), GameServices.Wallet.Get(CurrencyId.Gold));
            Assert.AreEqual(GameServices.Data.GetConstant("Player_Initial_Ticket", -1), GameServices.Wallet.Get(CurrencyId.Ticket));
            Assert.AreEqual(GameServices.Data.GetConstant("Player_Initial_Essence", -1), GameServices.Wallet.Get(CurrencyId.Essence("General")));
        }

        [Test]
        public void GameBootstrap_ExistingSaveWithoutWallet_GrantsOnce()
        {
            // Pre-9단계 save: a file whose JSON has no Wallet section at all.
            File.WriteAllText(_tempSavePath, "{\"SchemaVersion\":1,\"UserId\":\"abc\"}");

            Init();
            long goldAfterFirstBoot = GameServices.Wallet.Get(CurrencyId.Gold);
            Assert.Greater(goldAfterFirstBoot, 0);
            GameServices.Wallet.TrySpend(CurrencyId.Gold, 100);
            GameServices.Save.Save();

            Init(); // second boot must NOT re-grant
            Assert.AreEqual(goldAfterFirstBoot - 100, GameServices.Wallet.Get(CurrencyId.Gold));
        }

        [Test]
        public void GameBootstrap_InitTwice_CleanState()
        {
            Init();
            Init();

            Assert.IsTrue(GameServices.IsReady);
            Assert.IsNotNull(GameServices.Data);
            Assert.IsNotNull(GameServices.Save);
            Assert.IsNotNull(GameServices.Heroes);
        }

        [Test]
        public void GameServices_ResetClears()
        {
            Init();

            GameServices.Reset();

            Assert.IsFalse(GameServices.IsReady);
            Assert.IsNull(GameServices.Data);
            Assert.IsNull(GameServices.Save);
            Assert.IsNull(GameServices.Heroes);
            Assert.IsNull(GameServices.DeckPresets);
            Assert.IsNull(GameServices.SceneFlow);
            Assert.IsNull(GameServices.Clock);
            Assert.IsNull(GameServices.Wallet);
            Assert.IsNull(GameServices.Gacha);
            Assert.IsNull(GameServices.Recruit);
            Assert.IsNull(GameServices.Breeding);
            Assert.IsNull(GameServices.Season);
            Assert.IsNull(GameServices.Settlement);
        }

        [Test]
        public void GameBootstrap_RegistersSeasonAndSettlement_PersistsPinnedStart()
        {
            Init(); // fresh save → season initialized in memory, persisted once by the bootstrap

            Assert.IsNotNull(GameServices.Season);
            Assert.IsNotNull(GameServices.Settlement);
            Assert.AreEqual(1, GameServices.Season.SeasonId);
            Assert.AreEqual(GameServices.Data.GetConstant("Match_RankPoint_StartingValue", -1), GameServices.Season.RankPoint);
            Assert.IsFalse(GameServices.Season.IsExpired);

            long pinned = GameServices.Save.Data.Season.SeasonStartUnixSeconds;
            Init(); // second boot restores (no re-pin) from the file
            Assert.AreEqual(pinned, GameServices.Save.Data.Season.SeasonStartUnixSeconds);
        }

        [Test]
        public void GameBootstrap_SeasonOnlyInitialization_IsPersistedToDisk_ByTheBootstrap()
        {
            // UserId set (no EnsureLocalUserId save) + wallet already granted (no grant save) + no Season
            // section → the ONLY reason to save is the season's first-run init (ModifiedOnLoad).
            File.WriteAllText(_tempSavePath, "{\"SchemaVersion\":1,\"UserId\":\"abc\",\"Wallet\":{\"Initialized\":true,\"Gold\":5}}");

            var save = new CountingSaveService(_tempSavePath);
            GameBootstrap.InitializeServices(save);
            Assert.AreEqual(1, save.SaveCount, "exactly one boot save, triggered by the season init");
            long pinned = GameServices.Save.Data.Season.SeasonStartUnixSeconds;
            Assert.AreNotEqual(0L, pinned);

            // Re-read straight from disk — no explicit Save() in this test.
            var fromDisk = new SaveService(_tempSavePath);
            fromDisk.Load();
            Assert.IsNotNull(fromDisk.Data.Season);
            Assert.IsTrue(fromDisk.Data.Season.Initialized);
            Assert.AreEqual(1, fromDisk.Data.Season.SeasonId);
            Assert.AreEqual(pinned, fromDisk.Data.Season.SeasonStartUnixSeconds);
            Assert.AreEqual(GameServices.Season.RankPoint, fromDisk.Data.Season.RankPoint);
        }

        [Test]
        public void GameBootstrap_ExistingSaveWithoutSeason_InitializesOnce_KeepsRp()
        {
            // Pre-10단계 save: wallet already granted, no Season section.
            File.WriteAllText(_tempSavePath, "{\"SchemaVersion\":1,\"UserId\":\"abc\",\"Wallet\":{\"Initialized\":true,\"Gold\":5}}");

            Init();
            Assert.IsTrue(GameServices.Save.Data.Season.Initialized);
            GameServices.Season.ApplyDelta(-10);
            GameServices.Save.Save();
            int rp = GameServices.Season.RankPoint;

            Init(); // must restore, not re-initialize
            Assert.AreEqual(rp, GameServices.Season.RankPoint);
            Assert.AreEqual(5, GameServices.Wallet.Get(CurrencyId.Gold), "wallet not re-granted");
        }

        [Test]
        public void GameBootstrap_RegistersBreeding()
        {
            Init();

            Assert.IsNotNull(GameServices.Breeding);
            Assert.AreEqual(GameServices.Data.GetConstant("Breeding_Slot_Count", -1), GameServices.Breeding.ConfiguredSlotCount);
            Assert.AreEqual(GameServices.Breeding.SlotCount, GameServices.Save.Data.BreedingSlots.Count);
            Assert.AreEqual(0, GameServices.Breeding.FindEmptySlot());
            Assert.AreEqual(GameServices.Data.GetConstant("Breeding_Gold_Cost", -1), GameServices.Breeding.GetCost().Gold);
        }

        [Test]
        public void GameBootstrap_RegistersRecruit()
        {
            Init();

            Assert.IsNotNull(GameServices.Recruit);
            Assert.AreEqual(GameServices.Data.GetConstant("Recruit_Slot_Count", -1), GameServices.Recruit.SlotCount);
            Assert.AreEqual(GameServices.Data.GetConstant("Recruit_Gold_Cost", -1), GameServices.Recruit.GoldCost);
            Assert.AreEqual(GameServices.Data.GetConstant("Recruit_Max_Tags", -1), GameServices.Recruit.MaxTags);
            Assert.AreEqual(GameServices.Recruit.SlotCount, GameServices.Save.Data.RecruitSlots.Count);
            Assert.AreEqual(0, GameServices.Recruit.FindEmptySlot());
        }

        [Test]
        public void GameBootstrap_RegistersGacha()
        {
            Init();

            Assert.IsNotNull(GameServices.Gacha);
            GachaStatus status = GameServices.Gacha.GetStatus();
            Assert.AreEqual(GameServices.Data.GetConstant("Gacha_Pity_SSR_Count", -1), status.PityThreshold);
            Assert.AreEqual(GameServices.Data.GetConstant("Gacha_Pity_RateUp_Count", -1), status.RateUpThreshold);
            Assert.AreEqual(0, status.PityCount);
            Assert.AreEqual(0, status.RateUpCount);
        }
    }
}
