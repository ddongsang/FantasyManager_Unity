using System;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class HeroCollectionTests
    {
        // No test in this file calls Load()/Save(), so the path is never
        // touched on disk (SaveService's constructor does no IO) — no
        // TearDown cleanup needed.
        private static SaveService NewSave() =>
            new(Path.Combine(Path.GetTempPath(), $"fm_hero_collection_test_{Guid.NewGuid():N}.json"));

        private static HeroInfo MakeHero(string heroId, int characterId = 1)
        {
            var hero = new HeroInfo();
            hero.InitializeFirstGen(heroId, "owner-1", characterId, 2, 3);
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
    }
}
