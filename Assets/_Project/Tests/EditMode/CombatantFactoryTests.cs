using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Group C (combat-sim-core spec §9) — CombatantFactory tests. BuildStats is
    /// tested directly with inline CharacterData/HeroClassData POCOs; Create() is
    /// covered for both the missing-CharacterId graceful path (StubGameDataProvider)
    /// and the IGameDataProvider round trip (a seeded fake).
    /// </summary>
    public class CombatantFactoryTests
    {
        [Test]
        public void Factory_MapsCharacterAndClassStats()
        {
            var character = new CharacterData
            {
                Id = 1, DisplayName = "Warrior", SpawnClassKey = "warrior",
                BaseHP = 1000, BaseAttack = 80, BaseDefense = 50, BaseSpeed = 100,
                InitialPersonalityId = 1, InitialBasicSkillId = 1, ClassId = "Warrior", Grade = "N",
            };
            var heroClass = new HeroClassData
            {
                Id = 1, ClassId = "Warrior", DisplayName = "전사",
                BaseAttackRange = 150f, BaseEvadeChance = 5f, BaseCritChance = 10f, BaseCritMultiplier = 1.5f,
                BaseClassId = "Warrior", TierLevel = 1, ClassColorHex = "#FF0000FF", ClassIconKey = "class-warrior",
            };

            CombatStats stats = CombatantFactory.BuildStats(character, heroClass, attackCooldown: 1f);

            Assert.AreEqual(1000f, stats.MaxHp);
            Assert.AreEqual(80f, stats.Attack);
            Assert.AreEqual(50f, stats.Defense);
            Assert.AreEqual(100f, stats.MoveSpeed);
            Assert.AreEqual(150f, stats.AttackRange);
            Assert.AreEqual(5f, stats.EvadeChance);
            Assert.AreEqual(10f, stats.CritChance);
            Assert.AreEqual(1.5f, stats.CritMultiplier);
            Assert.AreEqual(1f, stats.AttackCooldown);
        }

        [Test]
        public void Factory_MissingClass_GracefulFallback()
        {
            var character = new CharacterData
            {
                Id = 2, DisplayName = "Mystery",
                BaseHP = 500, BaseAttack = 40, BaseDefense = 20, BaseSpeed = 90,
                ClassId = "NoSuchClass", Grade = "N",
            };

            CombatStats stats = CombatantFactory.BuildStats(character, cls: null, attackCooldown: 1f);

            Assert.AreEqual(500f, stats.MaxHp); // character stats still map through
            Assert.AreEqual(0f, stats.EvadeChance);
            Assert.AreEqual(0f, stats.CritChance);
            Assert.AreEqual(1f, stats.CritMultiplier);
            Assert.AreEqual(CombatantFactory.FallbackAttackRange, stats.AttackRange);
        }

        [Test]
        public void Factory_Create_MissingCharacter_GracefulNoThrow()
        {
            var provider = new StubGameDataProvider(); // GetCharacter → null, GetConstant → fallback
            var hero = new HeroInfo { HeroId = "hero-1", DisplayName = string.Empty };
            hero.Genetic.CharacterId = 999; // unresolvable

            HeroCombatant c = null;
            Assert.DoesNotThrow(() =>
                c = CombatantFactory.Create(provider, hero, teamId: 1, position: new SimVec2(3f, 4f)));

            Assert.AreEqual(1f, c.Stats.MaxHp);                       // graceful non-lethal floor
            Assert.AreEqual(0f, c.Stats.Attack);
            Assert.AreEqual(CombatantFactory.FallbackAttackRange, c.Stats.AttackRange);
            Assert.AreEqual(1f, c.Stats.AttackCooldown);              // GetConstant fallback
            Assert.AreEqual(1, c.TeamId);
            Assert.AreEqual(c.Stats.MaxHp, c.CurrentHp);
            Assert.AreEqual("hero-1", c.DisplayName);                 // name falls back to HeroId, never null
            Assert.AreEqual(string.Empty, c.ClassId);
        }

        [Test]
        public void Factory_Create_FromProvider_MapsStatsAndPosition()
        {
            var character = new CharacterData
            {
                Id = 7, DisplayName = "그라르", BaseHP = 900, BaseAttack = 70, BaseDefense = 45,
                BaseSpeed = 110, ClassId = "Archer", Grade = "N",
            };
            var heroClass = new HeroClassData
            {
                Id = 3, ClassId = "Archer", DisplayName = "궁수",
                BaseAttackRange = 700f, BaseEvadeChance = 5f, BaseCritChance = 10f, BaseCritMultiplier = 1.5f,
                BaseClassId = "Archer", TierLevel = 1,
            };
            var provider = new FakeGameDataProvider(character, heroClass, cooldown: 1.25f);
            var hero = new HeroInfo { HeroId = "hero-2", DisplayName = "리나" };
            hero.Genetic.CharacterId = 7;

            HeroCombatant c = CombatantFactory.Create(provider, hero, teamId: 0, position: new SimVec2(-500f, 200f));

            Assert.AreEqual(900f, c.Stats.MaxHp);
            Assert.AreEqual(70f, c.Stats.Attack);
            Assert.AreEqual(700f, c.Stats.AttackRange);               // from class via provider
            Assert.AreEqual(5f, c.Stats.EvadeChance);
            Assert.AreEqual(1.25f, c.Stats.AttackCooldown);           // from GetConstant
            Assert.AreEqual("리나", c.DisplayName);                    // hero name wins over char name
            Assert.AreEqual("Archer", c.ClassId);
            Assert.AreEqual(-500f, c.Position.X);
            Assert.AreEqual(200f, c.Position.Y);
        }

        // Minimal seeded IGameDataProvider — only the members Create() touches
        // return real data; the rest mirror StubGameDataProvider (null/empty).
        private sealed class FakeGameDataProvider : IGameDataProvider
        {
            private readonly CharacterData _character;
            private readonly HeroClassData _class;
            private readonly float _cooldown;

            public FakeGameDataProvider(CharacterData character, HeroClassData heroClass, float cooldown)
            {
                _character = character; _class = heroClass; _cooldown = cooldown;
            }

            public bool IsLoaded => true;

            public T GetConstant<T>(string key, T fallback)
            {
                if (key == "Combat_BasicAttack_Cooldown_Seconds" && typeof(T) == typeof(float))
                    return (T)(object)_cooldown;
                return fallback;
            }

            public CharacterData GetCharacter(int id) => id == _character.Id ? _character : null;
            public HeroClassData GetHeroClass(string classId) => classId == _class.ClassId ? _class : null;

            public IReadOnlyList<CharacterData> Characters => new[] { _character };
            public TacticActionData GetTacticAction(int id) => null;
            public TacticConditionData GetTacticCondition(int id) => null;
            public DefaultTacticData[] GetDefaultTactics(string classId) => System.Array.Empty<DefaultTacticData>();
            public DefaultHeroRoleData GetDefaultHeroRole(string classId) => null;
            public EnemyPresetData GetEnemyPreset(int presetId) => null;
            public IReadOnlyList<EnemyPresetData> EnemyPresets => System.Array.Empty<EnemyPresetData>();
            public MatchRewardData GetMatchReward(string pvpMode, string outcome) => null;
            public IReadOnlyList<SeasonRewardData> SeasonRewards => System.Array.Empty<SeasonRewardData>();
            public GachaBannerData GetGachaBanner(int bannerId) => null;
            public IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId) => System.Array.Empty<GachaBannerCharData>();
            public IReadOnlyList<RecruitPoolData> RecruitPool => System.Array.Empty<RecruitPoolData>();
            public IReadOnlyList<RecruitTagData> RecruitTags => System.Array.Empty<RecruitTagData>();
            public IReadOnlyList<RecruitTimeData> RecruitTimes => System.Array.Empty<RecruitTimeData>();
            public IReadOnlyList<PersonalityAlleleData> PersonalityAlleles => System.Array.Empty<PersonalityAlleleData>();
            public IReadOnlyList<SkillBasicAlleleData> SkillBasicAlleles => System.Array.Empty<SkillBasicAlleleData>();
        }
    }
}
