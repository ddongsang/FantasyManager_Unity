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
            var provider = new FakeCharacterProvider();
            provider.Add(new CharacterData
            {
                Id = 1, DisplayName = "Warrior", BaseHP = 100, BaseAttack = 10, BaseDefense = 5, BaseSpeed = 50,
                InitialPersonalityId = 1, InitialBasicSkillId = 1, ClassId = "Warrior", Grade = "N",
            });
            provider.Add(new CharacterData
            {
                Id = 2, DisplayName = "Archer", BaseHP = 90, BaseAttack = 15, BaseDefense = 3, BaseSpeed = 60,
                InitialPersonalityId = 1, InitialBasicSkillId = 1, ClassId = "Archer", Grade = "N",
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

        private sealed class FakeCharacterProvider : IGameDataProvider
        {
            private readonly List<CharacterData> _characters = new();

            public void Add(CharacterData ch) => _characters.Add(ch);

            public bool IsLoaded => true;
            public T GetConstant<T>(string key, T fallback) => fallback;
            public CharacterData GetCharacter(int id) => _characters.Find(c => c.Id == id);
            public IReadOnlyList<CharacterData> Characters => _characters;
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
            public IReadOnlyList<PersonalityAlleleData> PersonalityAlleles => Array.Empty<PersonalityAlleleData>();
            public IReadOnlyList<SkillBasicAlleleData> SkillBasicAlleles => Array.Empty<SkillBasicAlleleData>();
        }
    }
}
