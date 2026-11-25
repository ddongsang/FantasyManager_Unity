using System;
using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.Genetics;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// deck-leader §2 / §11.1 — leader-trait allele (third pool). Golden values (character / personality / skill per
    /// seed) were captured from the pre-leader code; never recompute them from current code.
    /// </summary>
    public class LeaderTraitGeneticsTests
    {
        private const string Owner = "owner-1";

        private static FakeGameData Provider(string leaderDominance = "Dominant")
        {
            var data = new FakeGameData();
            for (int id = 1; id <= 7; id++)
            {
                // Golden dominance (captured pre-change): personality 3 and skill 2 are Recessive, all else Dominant.
                data.Add(new PersonalityAlleleData { Id = id, AlleleName = $"P{id}", Dominance = id == 3 ? "Recessive" : "Dominant" });
                data.Add(new SkillBasicAlleleData { Id = id, AlleleName = $"S{id}", Dominance = id == 2 ? "Recessive" : "Dominant" });
            }
            for (int id = 1; id <= 8; id++)
            {
                data.Add(new LeaderTraitData { Id = id, DisplayName = $"L{id}", Dominance = leaderDominance });
            }
            return data;
        }

        private static HeroInfo FirstGen(string heroId, int characterId, int personality, int skill, int leader)
        {
            var hero = new HeroInfo();
            hero.InitializeFirstGen(heroId, Owner, characterId, personality, skill, leader);
            return hero;
        }

        [Test]
        public void FirstGen_LeaderTraitIsHomozygousAndExpressed()
        {
            HeroInfo h = FirstGen("h", 1, 2, 3, 5);

            Assert.AreEqual(5, h.Genetic.ExpressedLeaderTrait);
            Assert.AreEqual(2, h.Genetic.LeaderTraitPool.GetCount(5));
            Assert.AreEqual(2, h.Genetic.LeaderTraitPool.TotalCount());
            Assert.IsTrue(h.IsValid());
        }

        [Test]
        public void FirstGen_ZeroLeaderTrait_IsInvalid()
        {
            Assert.IsFalse(FirstGen("h", 1, 2, 3, 0).IsValid());
        }

        [Test]
        public void Breed_MergesLeaderPools_ExpressesOneOfThem_AndSnapshots()
        {
            FakeGameData data = Provider();
            HeroInfo p1 = FirstGen("p1", 1, 1, 1, 1);
            HeroInfo p2 = FirstGen("p2", 2, 3, 2, 3);

            BreedResult r = BreedingService.BreedChild(data, p1, p2, Owner, 12345, DateTime.UtcNow);

            Assert.IsTrue(r.Success);
            HeroGeneticInfo g = r.Child.Genetic;
            Assert.AreEqual(4, g.LeaderTraitPool.TotalCount());
            Assert.AreEqual(2, g.LeaderTraitPool.GetCount(1));
            Assert.AreEqual(2, g.LeaderTraitPool.GetCount(3));
            Assert.Contains(g.ExpressedLeaderTrait, new[] { 1, 3 });
            Assert.IsTrue(r.Child.IsValid());

            Assert.AreEqual(1, g.Parent1.ExpressedLeaderTrait);
            Assert.AreEqual(2, g.Parent1.LeaderTraitPoolSize);
            Assert.AreEqual(3, g.Parent2.ExpressedLeaderTrait);
            Assert.AreEqual(2, g.Parent2.LeaderTraitPoolSize);
        }

        [Test]
        public void Breed_SameSeed_SameLeaderTrait()
        {
            FakeGameData data = Provider();
            DateTime now = DateTime.UtcNow;

            BreedResult a = BreedingService.BreedChild(data, FirstGen("p1", 1, 1, 1, 1), FirstGen("p2", 2, 3, 2, 4), Owner, 777, now);
            BreedResult b = BreedingService.BreedChild(data, FirstGen("p1", 1, 1, 1, 1), FirstGen("p2", 2, 3, 2, 4), Owner, 777, now);

            Assert.AreEqual(a.Child.Genetic.ExpressedLeaderTrait, b.Child.Genetic.ExpressedLeaderTrait);
            Assert.IsTrue(a.Child.Genetic.LeaderTraitPool.Equals(b.Child.Genetic.LeaderTraitPool));
        }

        // Golden literals captured from the pre-leader code (deck-leader §11.1): the leader draw is appended last, so
        // character / personality / skill per seed must not change. Never recompute from current code.
        [TestCase(100, 2, 1, 2)]
        [TestCase(999, 2, 1, 1)]
        [TestCase(12345, 2, 1, 1)]
        [TestCase(7, 1, 1, 1)]
        [TestCase(88, 1, 3, 1)]
        [TestCase(20240918, 1, 1, 1)]
        public void Breed_Golden_CharacterPersonalitySkill_UnchangedByLeaderDraw(int seed, int character, int personality, int skill)
        {
            FakeGameData data = Provider();
            HeroInfo p1 = FirstGen("p1", 1, 1, 1, 2);
            HeroInfo p2 = FirstGen("p2", 2, 3, 2, 6);

            BreedResult r = BreedingService.BreedChild(data, p1, p2, Owner, seed, DateTime.UtcNow);

            Assert.IsTrue(r.Success);
            Assert.AreEqual(character, r.Child.Genetic.CharacterId, "character");
            Assert.AreEqual(personality, r.Child.Genetic.ExpressedPersonality, "personality");
            Assert.AreEqual(skill, r.Child.Genetic.ExpressedBasicSkill, "skill");
        }

        // The leader pool must not influence any earlier outcome: same (seed, character/personality/skill parents),
        // different parent leader traits → identical character / personality / skill.
        [Test]
        public void Breed_ChangingParentLeaderTraits_DoesNotChangeEarlierOutcomes()
        {
            FakeGameData data = Provider();
            foreach (int seed in new[] { 3, 42, 4242, 987654 })
            {
                BreedResult a = BreedingService.BreedChild(data, FirstGen("p1", 1, 1, 1, 1), FirstGen("p2", 2, 3, 2, 2), Owner, seed, DateTime.UtcNow);
                BreedResult b = BreedingService.BreedChild(data, FirstGen("p1", 1, 1, 1, 7), FirstGen("p2", 2, 3, 2, 8), Owner, seed, DateTime.UtcNow);

                Assert.AreEqual(a.Child.Genetic.CharacterId, b.Child.Genetic.CharacterId, $"seed {seed}");
                Assert.AreEqual(a.Child.Genetic.ExpressedPersonality, b.Child.Genetic.ExpressedPersonality, $"seed {seed}");
                Assert.AreEqual(a.Child.Genetic.ExpressedBasicSkill, b.Child.Genetic.ExpressedBasicSkill, $"seed {seed}");
            }
        }

        [Test]
        public void ExpressLeaderTrait_EmptyPool_ReturnsZero()
        {
            var data = Provider();
            var tuning = new GeneticsTuning(data);
            var rng = new GeneticsRng(1u);

            Assert.AreEqual(0, AlleleExpression.ExpressLeaderTrait(new AllelePool(), new Dictionary<int, AlleleDominance>(), tuning, ref rng));
        }

        [Test]
        public void ExpressLeaderTrait_DominantWinsMoreOften_NoMutation()
        {
            var data = Provider();
            var tuning = new GeneticsTuning(data);
            var dom = new Dictionary<int, AlleleDominance>
            {
                [1] = AlleleDominance.Dominant,
                [2] = AlleleDominance.Recessive,
            };
            var pool = new AllelePool();
            pool.AddAllele(1);
            pool.AddAllele(2);

            int dominantWins = 0, recessiveWins = 0;
            for (uint seed = 1; seed <= 300; seed++)
            {
                var rng = new GeneticsRng(seed);
                int e = AlleleExpression.ExpressLeaderTrait(pool, dom, tuning, ref rng);
                if (e == 1) dominantWins++;
                else if (e == 2) recessiveWins++;
                else Assert.Fail($"unexpected expressed id {e} (mutation must not apply)");
            }

            Assert.Greater(dominantWins, recessiveWins);
            Assert.Greater(recessiveWins, 0);
        }

        [Test]
        public void Breed_ParentWithoutLeaderTrait_IsRejectedAsInvalid()
        {
            FakeGameData data = Provider();
            HeroInfo bad = FirstGen("p1", 1, 1, 1, 0);

            BreedResult r = BreedingService.BreedChild(data, bad, FirstGen("p2", 2, 3, 2, 3), Owner, 1, DateTime.UtcNow);

            Assert.IsFalse(r.Success);
            Assert.AreEqual(BreedingValidation.NullOrInvalidParent, r.Reason);
        }
    }
}
