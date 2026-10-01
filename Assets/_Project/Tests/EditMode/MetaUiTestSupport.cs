using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Shared helpers for the meta-ui S1 EditMode tests (meta-ui spec §13): a
    /// seeded IGameDataProvider with the AI tables (default tactics/roles,
    /// conditions, actions) populated, plus hero/collection builders.
    /// </summary>
    internal static class MetaUiTestSupport
    {
        public const int WarriorCharId = 1;
        public const int ArcherCharId = 2;
        public const int NoClassCharId = 3; // character whose class has no AI rows

        public static string TempSavePath(string tag) =>
            Path.Combine(Path.GetTempPath(), $"fm_{tag}_test_{Guid.NewGuid():N}.json");

        public static HeroInfo MakeHero(string heroId, int characterId, long acquiredAtTicks = 0)
        {
            var hero = new HeroInfo();
            hero.InitializeFirstGen(heroId, "owner-1", characterId, 2, 3);
            hero.AcquiredAtTicks = acquiredAtTicks;
            return hero;
        }

        // Collection with explicit, increasing acquisition ticks so the GetAll
        // order is fully controlled by the test (no wall-clock dependence).
        public static HeroCollection Collection(params (string heroId, int charId)[] heroes)
        {
            var collection = new HeroCollection(new SaveService(TempSavePath("meta_ui_collection")));
            for (int i = 0; i < heroes.Length; i++)
            {
                collection.Add(MakeHero(heroes[i].heroId, heroes[i].charId, acquiredAtTicks: 1000 + i));
            }
            return collection;
        }

        /// <summary>Warrior + Archer with real-looking AI rows (CSV shapes).</summary>
        public static FakeLineupDataProvider StandardProvider()
        {
            var p = new FakeLineupDataProvider();
            p.AddCharacter(new CharacterData
            {
                Id = WarriorCharId, DisplayName = "Warrior", BaseHP = 500, BaseAttack = 40, BaseDefense = 20,
                BaseSpeed = 90, ClassId = "Warrior", Grade = "N",
            });
            p.AddCharacter(new CharacterData
            {
                Id = ArcherCharId, DisplayName = "Archer", BaseHP = 300, BaseAttack = 30, BaseDefense = 8,
                BaseSpeed = 100, ClassId = "Archer", Grade = "N",
            });
            p.AddCharacter(new CharacterData
            {
                Id = NoClassCharId, DisplayName = "Nobody", BaseHP = 100, BaseAttack = 10, BaseDefense = 1,
                BaseSpeed = 50, ClassId = "Unlisted", Grade = "N",
            });

            p.AddCondition(new TacticConditionData { Id = 1, Category = "HP", Comparator = "LessThan", DisplayName = "HP <" });
            p.AddCondition(new TacticConditionData { Id = 2, Category = "Distance", Comparator = "LessEqual", DisplayName = "Dist <=" });
            p.AddAction(new TacticActionData { Id = 1, Category = "Attack", TargetSelector = "Nearest", DisplayName = "Nearest" });
            p.AddAction(new TacticActionData { Id = 2, Category = "Attack", TargetSelector = "LowestHP", DisplayName = "LowestHP" });
            p.AddAction(new TacticActionData { Id = 3, Category = "Attack", TargetSelector = "HighestHP", DisplayName = "HighestHP" });

            // Rows deliberately out of SlotIndex order — both paths must sort.
            p.AddDefaultTactic(new DefaultTacticData
            {
                Id = 2, ClassId = "Warrior", SlotIndex = 1, ConditionId = 1, ConditionTarget = "Enemy",
                ConditionParam = 30, ActionId = 2, bEnabled = true, UtilityScore = 1.2f,
            });
            p.AddDefaultTactic(new DefaultTacticData
            {
                Id = 1, ClassId = "Warrior", SlotIndex = 0, ConditionId = 0, ConditionTarget = "Self",
                ConditionParam = 0, ActionId = 1, bEnabled = true, UtilityScore = 1.0f,
            });
            p.AddDefaultTactic(new DefaultTacticData
            {
                Id = 5, ClassId = "Archer", SlotIndex = 0, ConditionId = 0, ConditionTarget = "Self",
                ConditionParam = 0, ActionId = 2, bEnabled = true, UtilityScore = 1.0f,
            });
            p.AddDefaultTactic(new DefaultTacticData
            {
                Id = 6, ClassId = "Archer", SlotIndex = 1, ConditionId = 2, ConditionTarget = "Enemy",
                ConditionParam = 5, ActionId = 3, bEnabled = false, UtilityScore = 1.1f,
            });

            p.AddDefaultRole(new DefaultHeroRoleData { Id = 1, ClassId = "Warrior", Position = "Advance", Target = "Nearest", Reaction = "Protector" });
            p.AddDefaultRole(new DefaultHeroRoleData { Id = 2, ClassId = "Archer", Position = "HoldLine", Target = "LowestHP", Reaction = "Assistant" });

            p.SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);
            p.SetConstant("Match_PlayerZone_XMin", -1000f);
            p.SetConstant("Match_PlayerZone_XMax", -200f);
            p.SetConstant("Match_PlayerZone_YMin", -700f);
            p.SetConstant("Match_PlayerZone_YMax", 700f);
            return p;
        }
    }

    /// <summary>
    /// Seeded IGameDataProvider fake with the AI tables populated. Members not
    /// touched by S1 code mirror StubGameDataProvider (null/empty).
    /// </summary>
    internal sealed class FakeLineupDataProvider : IGameDataProvider
    {
        private readonly Dictionary<int, CharacterData> _characters = new();
        private readonly Dictionary<string, HeroClassData> _classes = new();
        private readonly Dictionary<int, TacticConditionData> _conditions = new();
        private readonly Dictionary<int, TacticActionData> _actions = new();
        private readonly List<DefaultTacticData> _defaultTactics = new();
        private readonly Dictionary<string, DefaultHeroRoleData> _defaultRoles = new();
        private readonly List<EnemyPresetData> _presets = new();
        private readonly Dictionary<string, object> _constants = new();

        public void AddCharacter(CharacterData ch) => _characters[ch.Id] = ch;
        public void AddClass(HeroClassData cls) => _classes[cls.ClassId] = cls;
        public void AddCondition(TacticConditionData c) => _conditions[c.Id] = c;
        public void AddAction(TacticActionData a) => _actions[a.Id] = a;
        public void AddDefaultTactic(DefaultTacticData row) => _defaultTactics.Add(row);
        public void AddDefaultRole(DefaultHeroRoleData row) => _defaultRoles[row.ClassId] = row;
        public void AddPreset(EnemyPresetData preset) => _presets.Add(preset);
        public void SetConstant(string key, object value) => _constants[key] = value;

        public bool IsLoaded => true;

        public T GetConstant<T>(string key, T fallback) =>
            _constants.TryGetValue(key, out object v) && v is T typed ? typed : fallback;

        public CharacterData GetCharacter(int id) => _characters.TryGetValue(id, out var ch) ? ch : null;
        public IReadOnlyList<CharacterData> Characters => _characters.Values.ToList();

        public HeroClassData GetHeroClass(string classId) =>
            classId != null && _classes.TryGetValue(classId, out var cls) ? cls : null;

        public TacticActionData GetTacticAction(int id) => _actions.TryGetValue(id, out var a) ? a : null;
        public TacticConditionData GetTacticCondition(int id) => _conditions.TryGetValue(id, out var c) ? c : null;

        public DefaultTacticData[] GetDefaultTactics(string classId) =>
            _defaultTactics.Where(r => r.ClassId == classId).ToArray();

        public DefaultHeroRoleData GetDefaultHeroRole(string classId) =>
            classId != null && _defaultRoles.TryGetValue(classId, out var r) ? r : null;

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
