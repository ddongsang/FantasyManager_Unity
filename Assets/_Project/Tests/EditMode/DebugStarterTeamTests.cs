using System;
using System.Collections.Generic;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Group C tail (match-flow spec §13) — DebugStarterTeam's locator-free
    /// core (Grant), tested directly with fakes so the GameServices statics
    /// never enter the picture (EnsureTeam() is just a thin GameServices-bound
    /// wrapper around this method, spec §13 test note).
    /// </summary>
    public class DebugStarterTeamTests
    {
        private string _tempPath;

        [TearDown]
        public void TearDown()
        {
            // Grant() calls SaveService.Save() (real IO) -> clean up, same
            // pattern as HeroCollectionSaveTests.
            if (_tempPath != null && File.Exists(_tempPath))
            {
                File.Delete(_tempPath);
            }
            _tempPath = null;
        }

        private SaveService NewSave()
        {
            _tempPath = Path.Combine(Path.GetTempPath(), $"fm_debug_starter_test_{Guid.NewGuid():N}.json");
            return new SaveService(_tempPath);
        }

        [Test]
        public void DebugStarterTeam_PopulatesCollection()
        {
            var provider = new FakeGameData();
            provider.Add(new CharacterData
            {
                Id = 1, DisplayName = "Warrior", BaseHP = 100, BaseAttack = 10, BaseDefense = 5, BaseSpeed = 50,
                InitialPersonalityId = 1, InitialBasicSkillId = 1, ClassId = "Warrior", Grade = "N", InitialLeaderTraitId = 1,
            });
            provider.Add(new CharacterData
            {
                Id = 2, DisplayName = "Archer", BaseHP = 90, BaseAttack = 15, BaseDefense = 3, BaseSpeed = 60,
                InitialPersonalityId = 1, InitialBasicSkillId = 1, ClassId = "Archer", Grade = "N", InitialLeaderTraitId = 2,
            });

            var save = NewSave();
            save.Load();
            var heroes = new HeroCollection(save);

            Assert.AreEqual(0, heroes.Count);

            DebugStarterTeam.Grant(provider, heroes, save, count: 3);

            Assert.GreaterOrEqual(heroes.Count, 1);
            foreach (var hero in heroes.GetAll())
            {
                Assert.IsTrue(hero.IsValid());
            }

            int countAfterFirstGrant = heroes.Count;

            DebugStarterTeam.Grant(provider, heroes, save, count: 3); // idempotent — already populated

            Assert.AreEqual(countAfterFirstGrant, heroes.Count);
        }
    }
}
