using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Group C (match-flow spec §13) — MatchAssembler.Build, headless. Needs
    /// FantasyManager.Match added to this asmdef's references (spec §1.3).
    /// </summary>
    public class MatchAssemblerTests
    {
        private static SaveService NewSave() =>
            new(Path.Combine(Path.GetTempPath(), $"fm_match_assembler_test_{Guid.NewGuid():N}.json"));

        private static HeroInfo MakeHero(string heroId, int characterId)
        {
            var hero = new HeroInfo();
            hero.InitializeFirstGen(heroId, "owner-1", characterId, 2, 3);
            return hero;
        }

        private static MatchConfig MakeConfig() =>
            new MatchConfig { MaxRounds = 3, RoundLengthSeconds = 60f, TickRateHz = 30f };

        private static EnemyPresetData MakePreset(int id, int charId0, int charId1 = 0, int charId2 = 0,
            int charId3 = 0, int charId4 = 0)
        {
            return new EnemyPresetData
            {
                Id = id,
                Slot0_CharId = charId0, Slot0_PosX = 500f, Slot0_PosY = 0f,
                Slot1_CharId = charId1, Slot1_PosX = 500f, Slot1_PosY = 100f,
                Slot2_CharId = charId2, Slot2_PosX = 500f, Slot2_PosY = 200f,
                Slot3_CharId = charId3, Slot3_PosX = 500f, Slot3_PosY = 300f,
                Slot4_CharId = charId4, Slot4_PosX = 500f, Slot4_PosY = 400f,
            };
        }

        [Test]
        public void Assembler_EnemyPreset_SelectedBySeed_Deterministic()
        {
            var provider = new FakeMatchDataProvider();
            provider.AddCharacter(new CharacterData
            {
                Id = 1, DisplayName = "Grunt1", BaseHP = 100, BaseAttack = 10, BaseDefense = 5, BaseSpeed = 50,
                ClassId = "Warrior", Grade = "N",
            });
            provider.SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);
            provider.AddPreset(MakePreset(id: 1, charId0: 1));
            provider.AddPreset(MakePreset(id: 2, charId0: 1));

            var heroes = new HeroCollection(NewSave());
            MatchConfig cfg = MakeConfig();

            MatchSetup first = MatchAssembler.Build(provider, heroes, matchSeed: 5, cfg);
            MatchSetup second = MatchAssembler.Build(provider, heroes, matchSeed: 5, cfg);
            Assert.AreEqual(first.Team1[0].HeroId, second.Team1[0].HeroId); // same seed -> same preset

            // sorted ids [1,2], count=2 -> seed%count picks the preset deterministically.
            MatchSetup bySeed0 = MatchAssembler.Build(provider, heroes, matchSeed: 0, cfg);
            MatchSetup bySeed1 = MatchAssembler.Build(provider, heroes, matchSeed: 1, cfg);
            Assert.IsTrue(bySeed0.Team1[0].HeroId.StartsWith("E1_"));
            Assert.IsTrue(bySeed1.Team1[0].HeroId.StartsWith("E2_"));
        }

        [Test]
        public void Assembler_EnemyPreset_SkipsEmptySlots()
        {
            var provider = new FakeMatchDataProvider();
            provider.AddCharacter(new CharacterData
            {
                Id = 1, DisplayName = "Grunt1", BaseHP = 100, BaseAttack = 10, BaseDefense = 5, BaseSpeed = 50,
                ClassId = "Warrior", Grade = "N",
            });
            provider.AddCharacter(new CharacterData
            {
                Id = 2, DisplayName = "Grunt2", BaseHP = 120, BaseAttack = 12, BaseDefense = 6, BaseSpeed = 55,
                ClassId = "Warrior", Grade = "N",
            });
            provider.SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);
            provider.AddPreset(MakePreset(id: 1, charId0: 1, charId1: 0, charId2: 2, charId3: 0, charId4: 0));

            var heroes = new HeroCollection(NewSave());
            MatchConfig cfg = MakeConfig();

            MatchSetup setup = MatchAssembler.Build(provider, heroes, matchSeed: 0, cfg);

            Assert.AreEqual(2, setup.Team1.Count); // only slot0 + slot2 are non-empty
            Assert.AreEqual(500f, setup.Team1[0].Position.X);
            Assert.AreEqual(0f, setup.Team1[0].Position.Y);
            Assert.AreEqual(500f, setup.Team1[1].Position.X);
            Assert.AreEqual(200f, setup.Team1[1].Position.Y);
        }

        [Test]
        public void Assembler_EmptyPresets_FallsBackToMirror()
        {
            var provider = new FakeMatchDataProvider();
            provider.AddCharacter(new CharacterData
            {
                Id = 3, DisplayName = "Warrior", BaseHP = 500, BaseAttack = 40, BaseDefense = 20, BaseSpeed = 90,
                ClassId = "Warrior", Grade = "N",
            });
            provider.SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);
            provider.SetConstant("Match_PlayerZone_XMin", -1000f);
            provider.SetConstant("Match_PlayerZone_XMax", -200f);
            provider.SetConstant("Match_PlayerZone_YMin", -700f);
            provider.SetConstant("Match_PlayerZone_YMax", 700f);
            // No presets added -> EnemyPresets is empty.

            var heroes = new HeroCollection(NewSave());
            heroes.Add(MakeHero("hero-1", characterId: 3));
            heroes.Add(MakeHero("hero-2", characterId: 3));

            MatchConfig cfg = MakeConfig();

            MatchSetup setup = null;
            Assert.DoesNotThrow(() => setup = MatchAssembler.Build(provider, heroes, matchSeed: 42, cfg));

            Assert.AreEqual(setup.Team0.Count, setup.Team1.Count);
            for (int i = 0; i < setup.Team0.Count; i++)
            {
                Assert.AreEqual(setup.Team0[i].ClassId, setup.Team1[i].ClassId); // same CharacterId source
                Assert.AreEqual(-setup.Team0[i].Position.X, setup.Team1[i].Position.X, 1e-3f); // mirrored X
            }
        }

        [Test]
        public void Assembler_PlayerTeam_FromCollection_MaxFive()
        {
            var provider = new FakeMatchDataProvider();
            provider.AddCharacter(new CharacterData
            {
                Id = 4, DisplayName = "Archer", BaseHP = 300, BaseAttack = 30, BaseDefense = 8, BaseSpeed = 100,
                ClassId = "Archer", Grade = "N",
            });
            provider.SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);
            provider.SetConstant("Match_PlayerZone_XMin", -1000f);
            provider.SetConstant("Match_PlayerZone_XMax", -200f);
            provider.SetConstant("Match_PlayerZone_YMin", -700f);
            provider.SetConstant("Match_PlayerZone_YMax", 700f);
            provider.AddPreset(MakePreset(id: 1, charId0: 4)); // keeps this test on the preset path

            var heroes = new HeroCollection(NewSave());
            for (int i = 0; i < 7; i++)
            {
                heroes.Add(MakeHero($"hero-{i}", characterId: 4));
            }

            MatchConfig cfg = MakeConfig();

            MatchSetup setup = MatchAssembler.Build(provider, heroes, matchSeed: 0, cfg);

            Assert.AreEqual(5, setup.Team0.Count);
            foreach (HeroCombatant c in setup.Team0)
            {
                Assert.GreaterOrEqual(c.Position.X, -1000f);
                Assert.LessOrEqual(c.Position.X, -200f);
                Assert.GreaterOrEqual(c.Position.Y, -700f);
                Assert.LessOrEqual(c.Position.Y, 700f);
            }
        }

        // Minimal seeded IGameDataProvider fake — supports the members
        // MatchAssembler/CombatantFactory touch; the rest mirror
        // StubGameDataProvider (null/empty).
        private sealed class FakeMatchDataProvider : IGameDataProvider
        {
            private readonly Dictionary<int, CharacterData> _characters = new();
            private readonly Dictionary<string, HeroClassData> _classes = new();
            private readonly List<EnemyPresetData> _presets = new();
            private readonly Dictionary<string, object> _constants = new();

            public void AddCharacter(CharacterData ch) => _characters[ch.Id] = ch;
            public void AddClass(HeroClassData cls) => _classes[cls.ClassId] = cls;
            public void AddPreset(EnemyPresetData preset) => _presets.Add(preset);
            public void SetConstant(string key, object value) => _constants[key] = value;

            public bool IsLoaded => true;

            public T GetConstant<T>(string key, T fallback) =>
                _constants.TryGetValue(key, out object v) && v is T typed ? typed : fallback;

            public CharacterData GetCharacter(int id) => _characters.TryGetValue(id, out var ch) ? ch : null;
            public IReadOnlyList<CharacterData> Characters => _characters.Values.ToList();

            public HeroClassData GetHeroClass(string classId) =>
                classId != null && _classes.TryGetValue(classId, out var cls) ? cls : null;

            public TacticActionData GetTacticAction(int id) => null;
            public TacticConditionData GetTacticCondition(int id) => null;
            public DefaultTacticData[] GetDefaultTactics(string classId) => Array.Empty<DefaultTacticData>();
            public DefaultHeroRoleData GetDefaultHeroRole(string classId) => null;

            public EnemyPresetData GetEnemyPreset(int presetId) => _presets.Find(p => p.Id == presetId);
            public IReadOnlyList<EnemyPresetData> EnemyPresets => _presets;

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
