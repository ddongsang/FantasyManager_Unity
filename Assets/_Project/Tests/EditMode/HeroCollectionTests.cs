using System;
using System.Collections.Generic;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class HeroCollectionTests
    {
        // No test in this file writes the save (SaveService's constructor does
        // no IO, and Load() on a missing path only creates an in-memory slot)
        // — no TearDown cleanup needed.
        private static SaveService NewSave() =>
            new(Path.Combine(Path.GetTempPath(), $"fm_hero_collection_test_{Guid.NewGuid():N}.json"));

        private static HeroInfo MakeHero(string heroId, int characterId = 1)
        {
            var hero = new HeroInfo();
            hero.InitializeFirstGen(heroId, "owner-1", characterId, 2, 3, 1);
            return hero;
        }

        [Test]
        public void HeroCollection_Add_Get_Remove()
        {
            var collection = new HeroCollection(NewSave());
            var hero = MakeHero("hero-1");

            collection.Add(hero);

            Assert.AreEqual(1, collection.Count);
            Assert.AreSame(hero, collection.Get("hero-1"));

            bool removed = collection.Remove("hero-1");

            Assert.IsTrue(removed);
            Assert.AreEqual(0, collection.Count);
            Assert.IsNull(collection.Get("hero-1"));
        }

        // 9단계 A2 fix (hero-data-model §4.2): Add/Remove mirror into SaveData.Heroes
        // immediately, so a plain SaveService.Save() by any service persists them.
        [Test]
        public void HeroCollection_AddRemove_MirrorsSaveSection_WithoutExplicitSave()
        {
            SaveService save = NewSave();
            save.Load(); // in-memory slot only (missing path) — no file IO
            var collection = new HeroCollection(save);

            collection.Add(MakeHero("hero-1"));
            collection.Add(MakeHero("hero-2"));
            CollectionAssert.AreEqual(new[] { "hero-1", "hero-2" }, Ids(save.Data.Heroes));

            collection.Remove("hero-1");
            CollectionAssert.AreEqual(new[] { "hero-2" }, Ids(save.Data.Heroes));

            // Rejected adds leave the section untouched — not even re-synced: every successful
            // mutation replaces the list instance, so the SAME reference proves no sync ran.
            List<HeroInfo> before = save.Data.Heroes;
            HeroInfo storedHero2 = before[0];
            collection.Add(MakeHero("hero-2"));
            Assert.AreSame(before, save.Data.Heroes);
            Assert.AreEqual(1, save.Data.Heroes.Count);
            Assert.AreSame(storedHero2, save.Data.Heroes[0]);
        }

        [Test]
        public void HeroCollection_Add_DuplicateHeroId_Rejected()
        {
            var collection = new HeroCollection(NewSave());
            var first = MakeHero("hero-1");
            var duplicate = MakeHero("hero-1");

            collection.Add(first);
            collection.Add(duplicate);

            Assert.AreEqual(1, collection.Count);
            Assert.AreSame(first, collection.Get("hero-1"));
        }

        [Test]
        public void HeroCollection_GetByCharacterId_Filters()
        {
            var collection = new HeroCollection(NewSave());
            collection.Add(MakeHero("hero-1", characterId: 1));
            collection.Add(MakeHero("hero-2", characterId: 2));
            collection.Add(MakeHero("hero-3", characterId: 1));

            var filtered = collection.GetByCharacterId(1);

            Assert.AreEqual(2, filtered.Count);
        }

        [Test]
        public void HeroCollection_Changed_FiresOnAddRemove()
        {
            var collection = new HeroCollection(NewSave());
            int fireCount = 0;
            collection.Changed += () => fireCount++;

            collection.Add(MakeHero("hero-1"));
            Assert.AreEqual(1, fireCount);

            collection.Add(MakeHero("hero-1")); // duplicate -> rejected, no fire
            Assert.AreEqual(1, fireCount);

            collection.Remove("hero-1");
            Assert.AreEqual(2, fireCount);

            collection.Remove("hero-1"); // already removed -> no fire
            Assert.AreEqual(2, fireCount);
        }

        // ── meta-ui spec §3.4 / §13 — acquisition stamp + deterministic order ──

        [Test]
        public void HeroCollection_Add_StampsAcquiredAt_OnlyWhenZero()
        {
            var collection = new HeroCollection(NewSave());
            var fresh = MakeHero("hero-1");
            var preStamped = MakeHero("hero-2");
            preStamped.AcquiredAtTicks = 12345;

            long before = DateTime.UtcNow.Ticks;
            collection.Add(fresh);
            collection.Add(preStamped);
            long after = DateTime.UtcNow.Ticks;

            Assert.GreaterOrEqual(fresh.AcquiredAtTicks, before);
            Assert.LessOrEqual(fresh.AcquiredAtTicks, after);
            Assert.AreEqual(12345L, preStamped.AcquiredAtTicks); // non-zero preserved
        }

        [Test]
        public void HeroCollection_Add_BatchGrant_KeepsInsertionOrder()
        {
            // Same-frame grants (DebugStarterTeam loop) must not tie on the clock
            // and fall back to HeroId — stamp is strictly monotonic (spec §3.4).
            var collection = new HeroCollection(NewSave());
            collection.Add(MakeHero("zz"));
            collection.Add(MakeHero("mm"));
            collection.Add(MakeHero("aa"));

            CollectionAssert.AreEqual(new[] { "zz", "mm", "aa" }, Ids(collection.GetAll()));
        }

        [Test]
        public void HeroCollection_GetAll_OrderedByAcquiredThenHeroId()
        {
            var collection = new HeroCollection(NewSave());
            collection.Add(WithTicks(MakeHero("c"), 300));
            collection.Add(WithTicks(MakeHero("b"), 100));
            collection.Add(WithTicks(MakeHero("a"), 300)); // ties with "c" -> ordinal HeroId
            collection.Add(WithTicks(MakeHero("B"), 300)); // ordinal: "B" < "a" < "c"

            CollectionAssert.AreEqual(new[] { "b", "B", "a", "c" }, Ids(collection.GetAll()));
        }

        [Test]
        public void HeroCollection_GetAll_RemoveThenAdd_KeepsOrder()
        {
            var collection = new HeroCollection(NewSave());
            collection.Add(WithTicks(MakeHero("h1"), 100));
            collection.Add(WithTicks(MakeHero("h2"), 200));
            collection.Add(WithTicks(MakeHero("h3"), 300));

            // Freed Dictionary slot gets reused by the next insert — order must
            // still follow AcquiredAt, not insertion slot.
            collection.Remove("h1");
            collection.Add(WithTicks(MakeHero("h4"), 400));
            CollectionAssert.AreEqual(new[] { "h2", "h3", "h4" }, Ids(collection.GetAll()));

            collection.Remove("h3");
            collection.Add(WithTicks(MakeHero("h1"), 100)); // re-added with its original stamp
            CollectionAssert.AreEqual(new[] { "h1", "h2", "h4" }, Ids(collection.GetAll()));
        }

        [Test]
        public void HeroCollection_GetByCharacterId_SameOrderAsGetAll()
        {
            var collection = new HeroCollection(NewSave());
            collection.Add(WithTicks(MakeHero("z", characterId: 1), 100));
            collection.Add(WithTicks(MakeHero("y", characterId: 2), 200));
            collection.Add(WithTicks(MakeHero("x", characterId: 1), 300));
            collection.Add(WithTicks(MakeHero("w", characterId: 1), 50));

            CollectionAssert.AreEqual(new[] { "w", "z", "x" }, Ids(collection.GetByCharacterId(1)));
        }

        [Test]
        public void HeroCollection_Load_OldSaveZeroTicks_OrderedByHeroId_NotRestamped()
        {
            SaveService save = NewSave();
            save.Load(); // path doesn't exist -> fresh SaveData, no IO write
            save.Data.Heroes.Add(MakeHero("m")); // AcquiredAtTicks = 0 (pre-8단계 save)
            save.Data.Heroes.Add(MakeHero("k"));
            save.Data.Heroes.Add(MakeHero("l"));

            var collection = new HeroCollection(save);
            collection.Load();

            IReadOnlyList<HeroInfo> all = collection.GetAll();
            CollectionAssert.AreEqual(new[] { "k", "l", "m" }, Ids(all));
            foreach (HeroInfo h in all) Assert.AreEqual(0L, h.AcquiredAtTicks); // Load never stamps
        }

        private static HeroInfo WithTicks(HeroInfo hero, long ticks)
        {
            hero.AcquiredAtTicks = ticks;
            return hero;
        }

        private static List<string> Ids(IReadOnlyList<HeroInfo> heroes)
        {
            var ids = new List<string>(heroes.Count);
            foreach (HeroInfo h in heroes) ids.Add(h.HeroId);
            return ids;
        }
    }
}
