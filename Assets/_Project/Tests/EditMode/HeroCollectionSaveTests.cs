using System;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class HeroCollectionSaveTests
    {
        private string _tempPath;

        [TearDown]
        public void TearDown()
        {
            if (_tempPath != null && File.Exists(_tempPath))
            {
                File.Delete(_tempPath);
            }
            _tempPath = null;
        }

        [Test]
        public void Save_HeroRoundTrip_PreservesGenetic()
        {
            _tempPath = Path.Combine(Path.GetTempPath(), $"fm_hero_save_test_{Guid.NewGuid():N}.json");

            var writerSave = new SaveService(_tempPath);
            writerSave.Load(); // no file yet -> fresh SaveData
            var writerCollection = new HeroCollection(writerSave);

            var hero = new HeroInfo();
            hero.InitializeFirstGen("hero-1", "owner-1", 7, 2, 3, 4);
            writerCollection.Add(hero);
            writerCollection.Save();

            var readerSave = new SaveService(_tempPath);
            readerSave.Load();
            var readerCollection = new HeroCollection(readerSave);
            readerCollection.Load();

            var restored = readerCollection.Get("hero-1");

            Assert.IsNotNull(restored);
            Assert.AreEqual("owner-1", restored.OwnerPlayerId);
            Assert.AreEqual(7, restored.Genetic.CharacterId);
            Assert.AreEqual(2, restored.Genetic.ExpressedPersonality);
            Assert.AreEqual(3, restored.Genetic.ExpressedBasicSkill);
            Assert.AreEqual(2, restored.Genetic.PersonalityPool.GetCount(2));
            Assert.AreEqual(2, restored.Genetic.BasicSkillPool.GetCount(3));
            Assert.IsTrue(restored.Genetic.Parent1.IsEmpty());
        }

        [Test]
        public void Save_EmptyCollection_FirstRun()
        {
            _tempPath = Path.Combine(Path.GetTempPath(), $"fm_hero_save_empty_test_{Guid.NewGuid():N}.json");

            var save = new SaveService(_tempPath);
            save.Load(); // no file yet -> fresh SaveData
            var collection = new HeroCollection(save);
            collection.Load();

            Assert.AreEqual(0, collection.Count);
        }
    }
}
