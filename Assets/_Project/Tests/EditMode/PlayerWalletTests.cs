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
    /// acquisition spec §4/§16 — PlayerWallet: one-time initial grant, atomic
    /// TrySpend, Changed once per changed currency, unknown essence keys,
    /// JsonUtility round trip.
    /// </summary>
    public class PlayerWalletTests
    {
        private string _path;

        [SetUp]
        public void SetUp() => _path = MetaUiTestSupport.TempSavePath("wallet");

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(_path)) File.Delete(_path);
        }

        private static FakeGameData Data(params string[] essenceKeys)
        {
            var data = new FakeGameData()
                .SetConstant("Player_Initial_Gold", 10000)
                .SetConstant("Player_Initial_Gem", 5)
                .SetConstant("Player_Initial_Ticket", 10)
                .SetConstant("Player_Initial_Essence", 30);
            int id = 1;
            foreach (string key in essenceKeys)
            {
                data.Add(new EssenceTypeData { Id = id++, Key = key, DisplayName = key });
            }
            return data;
        }

        private SaveService LoadedSave()
        {
            var save = new SaveService(_path);
            save.Load();
            return save;
        }

        private static PlayerWallet NewInitialized(FakeGameData data, SaveService save)
        {
            var wallet = new PlayerWallet(data, save);
            wallet.EnsureInitialized();
            return wallet;
        }

        private sealed class Recorder
        {
            public readonly List<CurrencyId> Events = new();
            public Recorder(IPlayerWallet wallet) => wallet.Changed += Events.Add;
        }

        [Test]
        public void EnsureInitialized_GrantsOnce_NotAgainOnRecreate()
        {
            SaveService save = LoadedSave();
            FakeGameData data = Data("General");

            var first = new PlayerWallet(data, save);
            Assert.IsTrue(first.EnsureInitialized());
            Assert.AreEqual(10000, first.Get(CurrencyId.Gold));
            Assert.AreEqual(5, first.Get(CurrencyId.Gem));
            Assert.AreEqual(10, first.Get(CurrencyId.Ticket));
            Assert.AreEqual(30, first.Get(CurrencyId.Essence("General")));

            first.TrySpend(CurrencyId.Gold, 1000);

            var second = new PlayerWallet(data, save); // same SaveData (e.g. re-boot with the saved file)
            Assert.IsFalse(second.EnsureInitialized());
            Assert.AreEqual(9000, second.Get(CurrencyId.Gold));
        }

        [Test]
        public void EnsureInitialized_GrantsEssenceToGeneralOnly()
        {
            var wallet = NewInitialized(Data("General", "Rare"), LoadedSave());

            Assert.AreEqual(30, wallet.Get(CurrencyId.Essence("General")));
            Assert.AreEqual(0, wallet.Get(CurrencyId.Essence("Rare")));
            CollectionAssert.AreEqual(new[] { "General", "Rare" }, wallet.EssenceKeys);
        }

        [Test]
        public void EnsureInitialized_MissingGeneral_DefersWholeGrant()
        {
            SaveService save = LoadedSave();
            var wallet = new PlayerWallet(Data("Rare"), save);

            LogAssert.Expect(LogType.Error, new Regex("General"));
            Assert.IsFalse(wallet.EnsureInitialized());
            Assert.IsFalse(save.Data.Wallet.Initialized);
            Assert.AreEqual(0, wallet.Get(CurrencyId.Gold));

            // Fixed data on a later boot → full grant.
            var fixedWallet = new PlayerWallet(Data("General"), save);
            Assert.IsTrue(fixedWallet.EnsureInitialized());
            Assert.AreEqual(10000, fixedWallet.Get(CurrencyId.Gold));
            Assert.AreEqual(30, fixedWallet.Get(CurrencyId.Essence("General")));
        }

        [Test]
        public void TrySpend_Insufficient_IsAtomic_NoChangeNoEvent()
        {
            var wallet = NewInitialized(Data("General"), LoadedSave());
            var rec = new Recorder(wallet);

            var costs = new[]
            {
                new CurrencyCost(CurrencyId.Gold, 1000),             // affordable
                new CurrencyCost(CurrencyId.Essence("General"), 99), // not affordable
            };

            Assert.IsFalse(wallet.CanAfford(costs));
            Assert.IsFalse(wallet.TrySpend(costs));
            Assert.AreEqual(10000, wallet.Get(CurrencyId.Gold));
            Assert.AreEqual(30, wallet.Get(CurrencyId.Essence("General")));
            Assert.IsEmpty(rec.Events);
        }

        [Test]
        public void TrySpend_Success_FiresChangedOncePerCurrency()
        {
            var wallet = NewInitialized(Data("General"), LoadedSave());
            var rec = new Recorder(wallet);

            var costs = new[]
            {
                new CurrencyCost(CurrencyId.Gold, 400),
                new CurrencyCost(CurrencyId.Essence("General"), 3),
                new CurrencyCost(CurrencyId.Gold, 100), // same currency again: summed, one event
                new CurrencyCost(CurrencyId.Gem, 0),    // ignored
            };

            Assert.IsTrue(wallet.TrySpend(costs));
            Assert.AreEqual(9500, wallet.Get(CurrencyId.Gold));
            Assert.AreEqual(27, wallet.Get(CurrencyId.Essence("General")));
            Assert.AreEqual(5, wallet.Get(CurrencyId.Gem));
            CollectionAssert.AreEquivalent(new[] { CurrencyId.Gold, CurrencyId.Essence("General") }, rec.Events);
            Assert.AreEqual(2, rec.Events.Count);
        }

        [Test]
        public void TrySpend_SameCurrencyTotalExceedsBalance_Fails()
        {
            var wallet = NewInitialized(Data("General"), LoadedSave());

            var costs = new[]
            {
                new CurrencyCost(CurrencyId.Ticket, 6),
                new CurrencyCost(CurrencyId.Ticket, 6), // each affordable alone, total 12 > 10
            };

            Assert.IsFalse(wallet.TrySpend(costs));
            Assert.AreEqual(10, wallet.Get(CurrencyId.Ticket));
        }

        [Test]
        public void TrySpend_NonPositiveCostsOnly_SucceedsWithoutEvent()
        {
            var wallet = NewInitialized(Data("General"), LoadedSave());
            var rec = new Recorder(wallet);

            Assert.IsTrue(wallet.TrySpend(new[] { new CurrencyCost(CurrencyId.Gold, 0), new CurrencyCost(CurrencyId.Gem, -5) }));
            Assert.IsTrue(wallet.TrySpend(CurrencyId.Gold, 0));
            Assert.IsEmpty(rec.Events);
            Assert.AreEqual(10000, wallet.Get(CurrencyId.Gold));
        }

        [Test]
        public void Add_FiresChanged_AndRejectsNonPositive()
        {
            var wallet = NewInitialized(Data("General"), LoadedSave());
            var rec = new Recorder(wallet);

            wallet.Add(CurrencyId.Gem, 100);
            Assert.AreEqual(105, wallet.Get(CurrencyId.Gem));
            CollectionAssert.AreEqual(new[] { CurrencyId.Gem }, rec.Events);

            LogAssert.Expect(LogType.Warning, new Regex("rejected"));
            wallet.Add(CurrencyId.Gem, 0);
            LogAssert.Expect(LogType.Warning, new Regex("rejected"));
            wallet.Add(CurrencyId.Gem, -3);

            Assert.AreEqual(105, wallet.Get(CurrencyId.Gem));
            Assert.AreEqual(1, rec.Events.Count);
        }

        [Test]
        public void Add_UnknownEssenceKey_IsRejectedWithError()
        {
            var wallet = NewInitialized(Data("General"), LoadedSave());
            var rec = new Recorder(wallet);

            LogAssert.Expect(LogType.Error, new Regex("Nope"));
            wallet.Add(CurrencyId.Essence("Nope"), 10);

            Assert.AreEqual(0, wallet.Get(CurrencyId.Essence("Nope")));
            Assert.IsEmpty(rec.Events);
        }

        [Test]
        public void SaveEssenceNotInTable_IsPreserved_ButNotExposed()
        {
            SaveService save = LoadedSave();
            save.Data.Wallet.Essences.Add(new EssenceAmountData { Key = "Legacy", Amount = 7 });

            LogAssert.Expect(LogType.Warning, new Regex("Legacy"));
            var wallet = new PlayerWallet(Data("General"), save);
            wallet.EnsureInitialized();

            CollectionAssert.AreEqual(new[] { "General" }, wallet.EssenceKeys);
            Assert.AreEqual(7, wallet.Get(CurrencyId.Essence("Legacy")));
            Assert.IsTrue(save.Data.Wallet.Essences.Exists(e => e.Key == "Legacy" && e.Amount == 7));
        }

        [Test]
        public void SaveRoundTrip_RestoresBalancesAndSkipsReGrant()
        {
            SaveService save = LoadedSave();
            FakeGameData data = Data("General");
            var wallet = NewInitialized(data, save);
            wallet.TrySpend(CurrencyId.Ticket, 4);
            wallet.Add(CurrencyId.Essence("General"), 12);
            save.Save();

            SaveService reloaded = LoadedSave();
            var wallet2 = new PlayerWallet(data, reloaded);

            Assert.IsFalse(wallet2.EnsureInitialized());
            Assert.AreEqual(6, wallet2.Get(CurrencyId.Ticket));
            Assert.AreEqual(42, wallet2.Get(CurrencyId.Essence("General")));
            Assert.AreEqual(10000, wallet2.Get(CurrencyId.Gold));
        }

        [Test]
        public void CurrencyId_EqualityIsOrdinal()
        {
            Assert.AreEqual(CurrencyId.Essence("General"), CurrencyId.Essence("General"));
            Assert.AreNotEqual(CurrencyId.Essence("General"), CurrencyId.Essence("general"));
            Assert.AreNotEqual(CurrencyId.Gold, CurrencyId.Gem);
            Assert.AreEqual(CurrencyId.Essence("A").GetHashCode(), CurrencyId.Essence("A").GetHashCode());
        }
    }
}
