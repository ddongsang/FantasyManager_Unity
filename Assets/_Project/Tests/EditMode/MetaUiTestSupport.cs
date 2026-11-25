using System;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Shared helpers for the meta-ui S1 EditMode tests (meta-ui spec §13): a
    /// seeded FakeGameData with the AI tables (default tactics/roles,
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
            hero.InitializeFirstGen(heroId, "owner-1", characterId, 2, 3, 1);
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
        public static FakeGameData StandardProvider()
        {
            var p = new FakeGameData();
            p.Add(new CharacterData
            {
                Id = WarriorCharId, DisplayName = "Warrior", BaseHP = 500, BaseAttack = 40, BaseDefense = 20,
                BaseSpeed = 90, ClassId = "Warrior", Grade = "N",
            });
            p.Add(new CharacterData
            {
                Id = ArcherCharId, DisplayName = "Archer", BaseHP = 300, BaseAttack = 30, BaseDefense = 8,
                BaseSpeed = 100, ClassId = "Archer", Grade = "N",
            });
            p.Add(new CharacterData
            {
                Id = NoClassCharId, DisplayName = "Nobody", BaseHP = 100, BaseAttack = 10, BaseDefense = 1,
                BaseSpeed = 50, ClassId = "Unlisted", Grade = "N",
            });

            p.Add(new TacticConditionData { Id = 1, Category = "HP", Comparator = "LessThan", DisplayName = "HP <" });
            p.Add(new TacticConditionData { Id = 2, Category = "Distance", Comparator = "LessEqual", DisplayName = "Dist <=" });
            p.Add(new TacticActionData { Id = 1, Category = "Attack", TargetSelector = "Nearest", DisplayName = "Nearest" });
            p.Add(new TacticActionData { Id = 2, Category = "Attack", TargetSelector = "LowestHP", DisplayName = "LowestHP" });
            p.Add(new TacticActionData { Id = 3, Category = "Attack", TargetSelector = "HighestHP", DisplayName = "HighestHP" });

            // Rows deliberately out of SlotIndex order — both paths must sort.
            p.Add(new DefaultTacticData
            {
                Id = 2, ClassId = "Warrior", SlotIndex = 1, ConditionId = 1, ConditionTarget = "Enemy",
                ConditionParam = 30, ActionId = 2, bEnabled = true, UtilityScore = 1.2f,
            });
            p.Add(new DefaultTacticData
            {
                Id = 1, ClassId = "Warrior", SlotIndex = 0, ConditionId = 0, ConditionTarget = "Self",
                ConditionParam = 0, ActionId = 1, bEnabled = true, UtilityScore = 1.0f,
            });
            p.Add(new DefaultTacticData
            {
                Id = 5, ClassId = "Archer", SlotIndex = 0, ConditionId = 0, ConditionTarget = "Self",
                ConditionParam = 0, ActionId = 2, bEnabled = true, UtilityScore = 1.0f,
            });
            p.Add(new DefaultTacticData
            {
                Id = 6, ClassId = "Archer", SlotIndex = 1, ConditionId = 2, ConditionTarget = "Enemy",
                ConditionParam = 5, ActionId = 3, bEnabled = false, UtilityScore = 1.1f,
            });

            p.Add(new DefaultHeroRoleData { Id = 1, ClassId = "Warrior", Position = "Advance", Target = "Nearest", Reaction = "Protector" });
            p.Add(new DefaultHeroRoleData { Id = 2, ClassId = "Archer", Position = "HoldLine", Target = "LowestHP", Reaction = "Assistant" });

            p.SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);
            p.SetConstant("Match_PlayerZone_XMin", -1000f);
            p.SetConstant("Match_PlayerZone_XMax", -200f);
            p.SetConstant("Match_PlayerZone_YMin", -700f);
            p.SetConstant("Match_PlayerZone_YMax", 700f);
            return p;
        }
    }
}
