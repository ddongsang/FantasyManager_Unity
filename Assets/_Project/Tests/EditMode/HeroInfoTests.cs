using System;
using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class HeroInfoTests
    {
        [Test]
        public void HeroInfo_InitializeFirstGen_SetsHomozygous()
        {
            var hero = new HeroInfo();
            hero.InitializeFirstGen("hero-1", "owner-1", 1, 2, 3, 4);

            Assert.AreEqual(2, hero.Genetic.PersonalityPool.GetCount(2));
            Assert.AreEqual(2, hero.Genetic.BasicSkillPool.GetCount(3));
            Assert.AreEqual(2, hero.Genetic.LeaderTraitPool.GetCount(4));
            Assert.AreEqual(4, hero.Genetic.ExpressedLeaderTrait);
            Assert.AreEqual(1, hero.Genetic.Generation);
            Assert.IsTrue(hero.Genetic.Parent1.IsEmpty());
            Assert.IsTrue(hero.Genetic.Parent2.IsEmpty());
            Assert.IsTrue(hero.IsBreedReady(DateTime.UtcNow));
        }

        [Test]
        public void HeroGeneticInfo_IsValid_FirstGenRules()
        {
            var genetic = new HeroGeneticInfo
            {
                CharacterId = 1,
                ExpressedPersonality = 2,
                ExpressedBasicSkill = 3,
                ExpressedLeaderTrait = 4,
                Generation = 1,
            };

            Assert.IsTrue(genetic.IsValid());

            genetic.ExpressedLeaderTrait = 0; // deck-leader §2: leader trait required
            Assert.IsFalse(genetic.IsValid());
            genetic.ExpressedLeaderTrait = 4;

            genetic.Parent1.CharacterId = 5; // gen-1 with a filled parent -> invalid
            Assert.IsFalse(genetic.IsValid());
        }

        [Test]
        public void HeroInfo_BreedCooldown_BlocksUntilElapsed()
        {
            var hero = new HeroInfo();
            hero.InitializeFirstGen("hero-1", "owner-1", 1, 2, 3, 4);
            var now = DateTime.UtcNow;

            hero.StartBreedCooldown(now, 100);

            Assert.IsFalse(hero.IsBreedReady(now));
            Assert.IsFalse(hero.IsBreedReady(now.AddSeconds(50)));
            Assert.IsTrue(hero.IsBreedReady(now.AddSeconds(100)));
        }
    }
}
