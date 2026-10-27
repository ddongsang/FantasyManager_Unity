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
    /// and the IGameDataProvider round trip (seeded FakeGameData).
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

        // combat-projectile §2 — ProjectileSpeed maps through; missing class / negative data = 0 (melee).
        [Test]
        public void Factory_ProjectileSpeed_MapsAndFallsBackToZero()
        {
            var character = new CharacterData
            {
                Id = 3, DisplayName = "Archer", BaseHP = 800, BaseAttack = 90, BaseDefense = 40, BaseSpeed = 100,
                ClassId = "Archer", Grade = "N",
            };

            var archerClass = new HeroClassData { Id = 3, ClassId = "Archer", BaseAttackRange = 700f, BaseCritMultiplier = 1.5f, ProjectileSpeed = 1400f };
            Assert.AreEqual(1400f, CombatantFactory.BuildStats(character, archerClass, 1f).ProjectileSpeed);

            var meleeClass = new HeroClassData { Id = 1, ClassId = "Warrior", BaseAttackRange = 200f, BaseCritMultiplier = 1.5f, ProjectileSpeed = 0f };
            Assert.AreEqual(0f, CombatantFactory.BuildStats(character, meleeClass, 1f).ProjectileSpeed);

            var badClass = new HeroClassData { Id = 9, ClassId = "Bad", BaseAttackRange = 200f, BaseCritMultiplier = 1.5f, ProjectileSpeed = -50f };
            Assert.AreEqual(0f, CombatantFactory.BuildStats(character, badClass, 1f).ProjectileSpeed, "negative floors to melee");

            Assert.AreEqual(0f, CombatantFactory.BuildStats(character, cls: null, attackCooldown: 1f).ProjectileSpeed,
                "missing class = melee");

            var provider = new StubGameDataProvider(); // missing CharacterData → graceful fallback stats
            var hero = new HeroInfo { HeroId = "hero-x" };
            hero.Genetic.CharacterId = 999;
            Assert.AreEqual(0f, CombatantFactory.Create(provider, hero, 0, new SimVec2(0f, 0f)).Stats.ProjectileSpeed);
            Assert.AreEqual(0f, CombatantFactory.CreateFromCharacter(provider, 999, "E", 1, new SimVec2(0f, 0f)).Stats.ProjectileSpeed);

            Assert.AreEqual(0f, new CombatStats(1f, 1f, 1f, 1f, 1f, 0f, 0f, 1f, 1f).ProjectileSpeed,
                "pre-projectile ctor call sites default to melee");
        }

        [Test]
        public void Factory_Create_MissingCharacter_GracefulNoThrow()
        {
            var provider = new StubGameDataProvider(); // GetById<CharacterData> → null, GetConstant → fallback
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
            var provider = SeededProvider(character, heroClass, cooldown: 1.25f);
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

        // Group B (match-flow spec §13) — CombatantFactory.CreateFromCharacter.
        // Enemy-preset combatants have no HeroInfo, so this overload is
        // exercised directly with a CharacterId rather than through a hero.
        [Test]
        public void CreateFromCharacter_MapsStats()
        {
            var character = new CharacterData
            {
                Id = 11, DisplayName = "Grunt", BaseHP = 400, BaseAttack = 35, BaseDefense = 12, BaseSpeed = 80,
                ClassId = "Rogue", Grade = "N",
            };
            var heroClass = new HeroClassData
            {
                Id = 5, ClassId = "Rogue", DisplayName = "도적",
                BaseAttackRange = 120f, BaseEvadeChance = 8f, BaseCritChance = 15f, BaseCritMultiplier = 1.75f,
                BaseClassId = "Rogue", TierLevel = 1,
            };
            var provider = SeededProvider(character, heroClass, cooldown: 0.9f);

            HeroCombatant c = CombatantFactory.CreateFromCharacter(provider, characterId: 11, combatantId: "E1_0",
                teamId: 1, pos: new SimVec2(150f, -300f));

            Assert.AreEqual(400f, c.Stats.MaxHp);
            Assert.AreEqual(35f, c.Stats.Attack);
            Assert.AreEqual(12f, c.Stats.Defense);
            Assert.AreEqual(80f, c.Stats.MoveSpeed);
            Assert.AreEqual(120f, c.Stats.AttackRange);
            Assert.AreEqual(8f, c.Stats.EvadeChance);
            Assert.AreEqual(15f, c.Stats.CritChance);
            Assert.AreEqual(1.75f, c.Stats.CritMultiplier);
            Assert.AreEqual(0.9f, c.Stats.AttackCooldown);
            Assert.AreEqual("E1_0", c.HeroId);
            Assert.AreEqual(1, c.TeamId);
            Assert.AreEqual("Rogue", c.ClassId);
            Assert.AreEqual("Grunt", c.DisplayName);
            Assert.AreEqual(c.Stats.MaxHp, c.CurrentHp);
            Assert.AreEqual(150f, c.Position.X);
            Assert.AreEqual(-300f, c.Position.Y);
        }

        [Test]
        public void CreateFromCharacter_MissingCharacter_GracefulNoThrow()
        {
            var provider = new StubGameDataProvider(); // GetById<CharacterData> -> null always

            HeroCombatant c = null;
            Assert.DoesNotThrow(() =>
                c = CombatantFactory.CreateFromCharacter(provider, characterId: 999, combatantId: "E9_9",
                    teamId: 1, pos: new SimVec2(1f, 2f)));

            Assert.AreEqual(1f, c.Stats.MaxHp);                       // graceful non-lethal floor
            Assert.AreEqual(0f, c.Stats.Attack);
            Assert.AreEqual(CombatantFactory.FallbackAttackRange, c.Stats.AttackRange);
            Assert.AreEqual(1f, c.Stats.AttackCooldown);              // GetConstant fallback
            Assert.AreEqual("E9_9", c.DisplayName);                   // never null, falls back to combatantId
            Assert.AreEqual(string.Empty, c.ClassId);
            Assert.AreEqual(1, c.TeamId);
            Assert.AreEqual(c.Stats.MaxHp, c.CurrentHp);
        }

        // S5 — padded empty slots (ConditionId 0 / ActionId 0) resolve WITHOUT any data lookup
        // (no "missing" warning spam) and are inert: ActionCategory None.
        [Test]
        public void ResolveTacticSlots_EmptySlot_SkipsActionLookup_AndIsInert()
        {
            var provider = new LookupCountingProvider(MetaUiTestSupport.StandardProvider());
            var slots = new List<TacticSlotData>
            {
                new TacticSlotData { SlotIndex = 0, ConditionId = 0, ActionId = 1, Enabled = true, UtilityScore = 1f },
                new TacticSlotData { SlotIndex = 1, ConditionId = 0, ActionId = 0, Enabled = true, UtilityScore = 1f },
            };

            TacticSlot[] resolved = CombatantFactory.ResolveTacticSlots(provider, slots);

            Assert.AreEqual(1, provider.ActionLookups, "only the real action was looked up");
            Assert.AreEqual(0, provider.ConditionLookups, "ConditionId 0 never looked up");
            Assert.AreEqual(ActionCategory.Attack, resolved[0].ActionCategory);
            Assert.AreEqual(ActionCategory.None, resolved[1].ActionCategory);
            Assert.AreEqual(TargetSelector.None, resolved[1].ActionSelector);
        }

        /// <summary>Wraps a provider and counts tactic condition/action id lookups.</summary>
        private sealed class LookupCountingProvider : IGameDataProvider
        {
            private readonly IGameDataProvider _inner;
            public int ActionLookups;
            public int ConditionLookups;

            public LookupCountingProvider(IGameDataProvider inner) => _inner = inner;

            public bool IsLoaded => _inner.IsLoaded;
            public T GetConstant<T>(string key, T fallback) => _inner.GetConstant(key, fallback);
            public IReadOnlyList<T> GetRows<T>() where T : class, ITableRow => _inner.GetRows<T>();

            public T GetById<T>(int id) where T : class, IIntKeyedRow
            {
                if (typeof(T) == typeof(TacticActionData)) ActionLookups++;
                if (typeof(T) == typeof(TacticConditionData)) ConditionLookups++;
                return _inner.GetById<T>(id);
            }

            public T GetByKey<T>(string key) where T : class, IStringKeyedRow => _inner.GetByKey<T>(key);
            public DefaultTacticData[] GetDefaultTactics(string classId) => _inner.GetDefaultTactics(classId);
            public MatchRewardData GetMatchReward(string pvpMode, string outcome) => _inner.GetMatchReward(pvpMode, outcome);
            public IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId) => _inner.GetGachaBannerChars(bannerId);
        }

        // Seeded provider — only the rows/constant Create() touches; the rest is empty.
        private static FakeGameData SeededProvider(CharacterData character, HeroClassData heroClass, float cooldown) =>
            new FakeGameData()
                .Add(character)
                .Add(heroClass)
                .SetConstant("Combat_BasicAttack_Cooldown_Seconds", cooldown);
    }
}
