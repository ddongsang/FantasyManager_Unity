using System;
using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.Genetics;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// BreedingService.BreedChild tests (genetics-breeding §11). Uses a minimal
    /// IGameDataProvider serving only the 7+7 allele dominance rows; GetConstant
    /// returns the fallback, so GeneticsTuning gets the v1 defaults (mutation
    /// rate 0 → breeding is fully deterministic here).
    /// </summary>
    public class BreedingServiceTests
    {
        private const string Owner = "owner-1";

        private static IGameDataProvider Provider()
        {
            var personality = new List<PersonalityAlleleData>();
            var skill = new List<SkillBasicAlleleData>();
            for (int id = 1; id <= 7; id++)
            {
                personality.Add(new PersonalityAlleleData { Id = id, AlleleName = $"P{id}", Dominance = "Dominant" });
                skill.Add(new SkillBasicAlleleData { Id = id, AlleleName = $"S{id}", Dominance = "Dominant" });
            }
            return new GeneticsTestProvider(personality, skill);
        }

        private static HeroInfo FirstGen(string heroId, int characterId, int personality, int basicSkill,
            string owner = Owner)
        {
            var hero = new HeroInfo();
            hero.InitializeFirstGen(heroId, owner, characterId, personality, basicSkill);
            return hero;
        }

        private static HeroInfo FourthGen(string heroId, string owner = Owner)
        {
            return new HeroInfo
            {
                HeroId = heroId,
                OwnerPlayerId = owner,
                Genetic = new HeroGeneticInfo
                {
                    CharacterId = 1,
                    ExpressedPersonality = 1,
                    ExpressedBasicSkill = 1,
                    Generation = 4,
                    Parent1 = new ParentSnapshot { CharacterId = 1, ExpressedPersonality = 1, ExpressedBasicSkill = 1, Generation = 3, PersonalityPoolSize = 2, BasicSkillPoolSize = 2 },
                    Parent2 = new ParentSnapshot { CharacterId = 2, ExpressedPersonality = 2, ExpressedBasicSkill = 2, Generation = 3, PersonalityPoolSize = 2, BasicSkillPoolSize = 2 },
                },
            };
        }

        [Test]
        public void BreedChild_TwoFirstGen_ProducesSecondGen()
        {
            IGameDataProvider data = Provider();
            HeroInfo p1 = FirstGen("p1", 1, 1, 1);
            HeroInfo p2 = FirstGen("p2", 2, 3, 2);

            BreedResult r = BreedingService.BreedChild(data, p1, p2, Owner, 12345, DateTime.UtcNow);

            Assert.IsTrue(r.Success);
            HeroGeneticInfo g = r.Child.Genetic;
            Assert.AreEqual(2, g.Generation);
            Assert.Contains(g.CharacterId, new[] { 1, 2 });
            Assert.AreEqual(4, g.PersonalityPool.TotalCount());
            Assert.AreEqual(2, g.PersonalityPool.GetCount(1));
            Assert.AreEqual(2, g.PersonalityPool.GetCount(3));
            Assert.Contains(g.ExpressedPersonality, new[] { 1, 3 });
            Assert.Contains(g.ExpressedBasicSkill, new[] { 1, 2 });
            Assert.AreEqual(12345, g.BirthSeed);
            Assert.AreEqual(1, g.Parent1.CharacterId);
            Assert.AreEqual(2, g.Parent2.CharacterId);
            Assert.IsFalse(string.IsNullOrEmpty(r.Child.HeroId));
        }

        [Test]
        public void BreedChild_SameSeed_ReproducesGenetic()
        {
            IGameDataProvider data = Provider();
            DateTime now = DateTime.UtcNow;

            BreedResult a = BreedingService.BreedChild(data, FirstGen("p1", 1, 1, 1), FirstGen("p2", 2, 3, 2), Owner, 555, now);
            BreedResult b = BreedingService.BreedChild(data, FirstGen("p1", 1, 1, 1), FirstGen("p2", 2, 3, 2), Owner, 555, now);

            Assert.IsTrue(a.Success && b.Success);
            Assert.AreNotEqual(a.Child.HeroId, b.Child.HeroId, "HeroId is intentionally non-deterministic");
            AssertGeneticEqual(a.Child.Genetic, b.Child.Genetic);
        }

        [Test]
        public void BreedChild_DifferentSeed_DiffersSomewhere()
        {
            // The genetic outcome space here is small (char × personality × skill
            // ≈ 8 outcomes), so any single seed pair has a ~1/8 collision chance.
            // Sampling several distinct seeds and asserting >1 distinct signature
            // captures "different seed → different result" without a flaky pair.
            IGameDataProvider data = Provider();
            DateTime now = DateTime.UtcNow;
            var signatures = new HashSet<string>();
            foreach (int seed in new[] { 100, 999, 12345, 7, 88, 20240918 })
            {
                BreedResult r = BreedingService.BreedChild(data, FirstGen("p1", 1, 1, 1), FirstGen("p2", 2, 3, 2), Owner, seed, now);
                HeroGeneticInfo g = r.Child.Genetic;
                signatures.Add($"{g.CharacterId}-{g.ExpressedPersonality}-{g.ExpressedBasicSkill}");
            }
            Assert.Greater(signatures.Count, 1, "different seeds should not all yield identical genetics");
        }

        [Test]
        public void BreedChild_SelfSameHeroId_ReturnsSameHero()
        {
            IGameDataProvider data = Provider();
            HeroInfo p1 = FirstGen("p1", 1, 1, 1);

            BreedResult r = BreedingService.BreedChild(data, p1, p1, Owner, 1, DateTime.UtcNow);

            Assert.IsFalse(r.Success);
            Assert.AreEqual(BreedingValidation.SameHero, r.Reason);
            Assert.IsNull(r.Child);
        }

        [Test]
        public void BreedChild_SameCharacterDifferentInstance_Succeeds()
        {
            IGameDataProvider data = Provider();
            HeroInfo p1 = FirstGen("p1", 1, 1, 1);
            HeroInfo p2 = FirstGen("p2", 1, 3, 2); // same CharacterId, different HeroId

            BreedResult r = BreedingService.BreedChild(data, p1, p2, Owner, 1, DateTime.UtcNow);

            Assert.IsTrue(r.Success);
            Assert.AreEqual(1, r.Child.Genetic.CharacterId); // both parents are char 1
        }

        [Test]
        public void BreedChild_OtherOwner_ReturnsNotOwned()
        {
            IGameDataProvider data = Provider();
            HeroInfo p1 = FirstGen("p1", 1, 1, 1, owner: "someone-else");
            HeroInfo p2 = FirstGen("p2", 2, 3, 2, owner: "someone-else");

            BreedResult r = BreedingService.BreedChild(data, p1, p2, Owner, 1, DateTime.UtcNow);

            Assert.IsFalse(r.Success);
            Assert.AreEqual(BreedingValidation.NotOwnedByRequester, r.Reason);
        }

        [Test]
        public void BreedChild_OnCooldown_ReturnsOnCooldown()
        {
            IGameDataProvider data = Provider();
            DateTime now = DateTime.UtcNow;
            HeroInfo p1 = FirstGen("p1", 1, 1, 1);
            HeroInfo p2 = FirstGen("p2", 2, 3, 2);
            p1.StartBreedCooldown(now, 100);

            BreedResult r = BreedingService.BreedChild(data, p1, p2, Owner, 1, now);

            Assert.IsFalse(r.Success);
            Assert.AreEqual(BreedingValidation.OnCooldown, r.Reason);
        }

        [Test]
        public void BreedChild_FourthGenParent_ReturnsGenerationLimit()
        {
            IGameDataProvider data = Provider();
            HeroInfo p1 = FourthGen("p1");
            HeroInfo p2 = FirstGen("p2", 2, 3, 2);

            BreedResult r = BreedingService.BreedChild(data, p1, p2, Owner, 1, DateTime.UtcNow);

            Assert.IsFalse(r.Success);
            Assert.AreEqual(BreedingValidation.GenerationLimit, r.Reason);
        }

        private static void AssertGeneticEqual(HeroGeneticInfo a, HeroGeneticInfo b)
        {
            Assert.AreEqual(a.CharacterId, b.CharacterId);
            Assert.AreEqual(a.ExpressedPersonality, b.ExpressedPersonality);
            Assert.AreEqual(a.ExpressedBasicSkill, b.ExpressedBasicSkill);
            Assert.AreEqual(a.Generation, b.Generation);
            Assert.AreEqual(a.BirthSeed, b.BirthSeed);
            Assert.IsTrue(a.PersonalityPool.Equals(b.PersonalityPool));
            Assert.IsTrue(a.BasicSkillPool.Equals(b.BasicSkillPool));
            AssertSnapshotEqual(a.Parent1, b.Parent1);
            AssertSnapshotEqual(a.Parent2, b.Parent2);
        }

        private static void AssertSnapshotEqual(ParentSnapshot a, ParentSnapshot b)
        {
            Assert.AreEqual(a.CharacterId, b.CharacterId);
            Assert.AreEqual(a.ExpressedPersonality, b.ExpressedPersonality);
            Assert.AreEqual(a.ExpressedBasicSkill, b.ExpressedBasicSkill);
            Assert.AreEqual(a.Generation, b.Generation);
            Assert.AreEqual(a.PersonalityPoolSize, b.PersonalityPoolSize);
            Assert.AreEqual(a.BasicSkillPoolSize, b.BasicSkillPoolSize);
        }
    }

    /// <summary>
    /// Minimal IGameDataProvider serving only allele dominance rows (mirrors
    /// StubGameDataProvider, which is sealed so it can't be derived). GetConstant
    /// returns the fallback → GeneticsTuning resolves to the v1 defaults.
    /// </summary>
    internal sealed class GeneticsTestProvider : IGameDataProvider
    {
        private readonly IReadOnlyList<PersonalityAlleleData> _personality;
        private readonly IReadOnlyList<SkillBasicAlleleData> _skill;

        public GeneticsTestProvider(IReadOnlyList<PersonalityAlleleData> personality, IReadOnlyList<SkillBasicAlleleData> skill)
        {
            _personality = personality;
            _skill = skill;
        }

        public bool IsLoaded => true;
        public T GetConstant<T>(string key, T fallback) => fallback;
        public CharacterData GetCharacter(int id) => null;
        public IReadOnlyList<CharacterData> Characters => Array.Empty<CharacterData>();
        public HeroClassData GetHeroClass(string classId) => null;
        public TacticActionData GetTacticAction(int id) => null;
        public TacticConditionData GetTacticCondition(int id) => null;
        public DefaultTacticData[] GetDefaultTactics(string classId) => Array.Empty<DefaultTacticData>();
        public DefaultHeroRoleData GetDefaultHeroRole(string classId) => null;
        public EnemyPresetData GetEnemyPreset(int presetId) => null;
        public IReadOnlyList<EnemyPresetData> EnemyPresets => Array.Empty<EnemyPresetData>();
        public IReadOnlyList<TeamInstructionData> TeamInstructions => Array.Empty<TeamInstructionData>();
        public MatchRewardData GetMatchReward(string pvpMode, string outcome) => null;
        public IReadOnlyList<SeasonRewardData> SeasonRewards => Array.Empty<SeasonRewardData>();
        public GachaBannerData GetGachaBanner(int bannerId) => null;
        public IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId) => Array.Empty<GachaBannerCharData>();
        public IReadOnlyList<RecruitPoolData> RecruitPool => Array.Empty<RecruitPoolData>();
        public IReadOnlyList<RecruitTagData> RecruitTags => Array.Empty<RecruitTagData>();
        public IReadOnlyList<RecruitTimeData> RecruitTimes => Array.Empty<RecruitTimeData>();
        public IReadOnlyList<PersonalityAlleleData> PersonalityAlleles => _personality;
        public IReadOnlyList<SkillBasicAlleleData> SkillBasicAlleles => _skill;
    }
}
