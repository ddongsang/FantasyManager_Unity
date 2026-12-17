using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Exercises BundledJsonProvider against a scratch fixture folder (test-only
    /// constructor seam — mirrors SaveService's overridePath) instead of the real
    /// StreamingAssets/GameData, which only exists after the CSV→JSON converter
    /// has been run at least once. All 18 core tables are seeded with an empty-rows
    /// fixture so LoadAll() reports IsLoaded=true with no spurious errors; each
    /// test then overwrites just the table(s) it needs.
    /// </summary>
    public class BundledJsonProviderTests
    {
        private string _fixtureFolder;

        [SetUp]
        public void SetUp()
        {
            _fixtureFolder = Path.Combine(Path.GetTempPath(), "FM_BundledJsonProviderTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_fixtureFolder);

            WriteTable("ConstantTable", new ConstantTable { rows = new List<ConstantData>() });
            WriteTable("CharacterTable", new CharacterTable { rows = new List<CharacterData>() });
            WriteTable("PersonalityDominanceTable", new PersonalityDominanceTable { rows = new List<PersonalityAlleleData>() });
            WriteTable("SkillBasicDominanceTable", new SkillBasicDominanceTable { rows = new List<SkillBasicAlleleData>() });
            WriteTable("HeroClassTable", new HeroClassTable { rows = new List<HeroClassData>() });
            WriteTable("TacticConditionTable", new TacticConditionTable { rows = new List<TacticConditionData>() });
            WriteTable("TacticActionTable", new TacticActionTable { rows = new List<TacticActionData>() });
            WriteTable("DefaultTacticTable", new DefaultTacticTable { rows = new List<DefaultTacticData>() });
            WriteTable("DefaultHeroRoleTable", new DefaultHeroRoleTable { rows = new List<DefaultHeroRoleData>() });
            WriteTable("MatchRewardTable", new MatchRewardTable { rows = new List<MatchRewardData>() });
            WriteTable("SeasonRewardTable", new SeasonRewardTable { rows = new List<SeasonRewardData>() });
            WriteTable("GachaBannerTable", new GachaBannerTable { rows = new List<GachaBannerData>() });
            WriteTable("GachaBannerCharTable", new GachaBannerCharTable { rows = new List<GachaBannerCharData>() });
            WriteTable("RecruitPoolTable", new RecruitPoolTable { rows = new List<RecruitPoolData>() });
            WriteTable("RecruitTagTable", new RecruitTagTable { rows = new List<RecruitTagData>() });
            WriteTable("RecruitTimeTable", new RecruitTimeTable { rows = new List<RecruitTimeData>() });
            WriteTable("EssenceTypeTable", new EssenceTypeTable { rows = new List<EssenceTypeData>() });
            WriteTable("LeaderTraitTable", new LeaderTraitTable { rows = new List<LeaderTraitData>() }); // required (deck-leader §3.1)
            WriteTable("PersonalityTierTable", new PersonalityTierTable { rows = new List<PersonalityTierData>() }); // required (hero-roster §12.6)
            WriteTable("MapTable", new MapTable { rows = new List<MapData>() }); // graceful (map-terrain §6.1) — avoids the missing-file Warn
            WriteTable("EnemyDeckTable", new EnemyDeckTable { rows = new List<EnemyDeckData>() }); // missing = Error (map-terrain §10.2 ✅M6-G)
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_fixtureFolder)) Directory.Delete(_fixtureFolder, true);
        }

        private void WriteTable<T>(string tableName, T wrapper)
        {
            string json = JsonUtility.ToJson(wrapper);
            File.WriteAllText(Path.Combine(_fixtureFolder, tableName + ".json"), json);
        }

        [Test]
        public void Provider_GetConstant_Types()
        {
            WriteTable("ConstantTable", new ConstantTable
            {
                rows = new List<ConstantData>
                {
                    new ConstantData { Key = "IntKey", IntValue = 42, FloatValue = 0f, StringValue = "" },
                    new ConstantData { Key = "LongKey", IntValue = 9999999999L, FloatValue = 0f, StringValue = "" },
                    new ConstantData { Key = "FloatKey", IntValue = 0, FloatValue = 3.5f, StringValue = "" },
                    new ConstantData { Key = "BoolKey", IntValue = 1, FloatValue = 0f, StringValue = "" },
                    new ConstantData { Key = "StringKey", IntValue = 0, FloatValue = 0f, StringValue = "hello" },
                }
            });

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.IsTrue(provider.IsLoaded);
            Assert.AreEqual(42, provider.GetConstant("IntKey", 0));
            Assert.AreEqual(9999999999L, provider.GetConstant("LongKey", 0L));
            Assert.AreEqual(3.5f, provider.GetConstant("FloatKey", 0f));
            Assert.IsTrue(provider.GetConstant("BoolKey", false));
            Assert.AreEqual("hello", provider.GetConstant("StringKey", ""));
        }

        [Test]
        public void Provider_GetConstant_Missing()
        {
            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            LogAssert.Expect(LogType.Warning, new Regex("Nope"));
            Assert.AreEqual(7, provider.GetConstant("Nope", 7));
        }

        [Test]
        public void Provider_GetHeroClass_Lookup()
        {
            WriteTable("HeroClassTable", new HeroClassTable
            {
                rows = new List<HeroClassData>
                {
                    new HeroClassData
                    {
                        Id = 3, ClassId = "Archer", DisplayName = "궁수",
                        BaseAttackRange = 700f, BaseEvadeChance = 5f, BaseCritChance = 10f, BaseCritMultiplier = 1.5f,
                        BaseClassId = "Archer", TierLevel = 1, ClassColorHex = "#33994DFF", ClassIconKey = "class-archer",
                    }
                }
            });

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            var archer = provider.GetByKey<HeroClassData>("Archer");
            Assert.IsNotNull(archer);
            Assert.AreEqual(700f, archer.BaseAttackRange);
        }

        // combat-projectile §2 — a pre-reimport JSON (no ProjectileSpeed field) parses to 0 (melee);
        // a reimported one carries the value.
        [Test]
        public void Provider_HeroClass_ProjectileSpeed_OldJsonDefaultsToZero()
        {
            File.WriteAllText(Path.Combine(_fixtureFolder, "HeroClassTable.json"),
                "{\"rows\":[" +
                "{\"Id\":3,\"ClassId\":\"Archer\",\"DisplayName\":\"궁수\",\"BaseAttackRange\":700.0,\"BaseEvadeChance\":5.0," +
                "\"BaseCritChance\":10.0,\"BaseCritMultiplier\":1.5,\"BaseClassId\":\"Archer\",\"TierLevel\":1," +
                "\"ClassColorHex\":\"#33994DFF\",\"ClassIconKey\":\"class-archer\"}," +
                "{\"Id\":4,\"ClassId\":\"Mage\",\"BaseAttackRange\":800.0,\"ProjectileSpeed\":1000.0}" +
                "]}");

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            HeroClassData archer = provider.GetByKey<HeroClassData>("Archer");
            Assert.IsNotNull(archer);
            Assert.AreEqual(700f, archer.BaseAttackRange);
            Assert.AreEqual(0f, archer.ProjectileSpeed, "field absent → JsonUtility default 0");
            Assert.AreEqual(1000f, provider.GetByKey<HeroClassData>("Mage").ProjectileSpeed);
        }

        [Test]
        public void Provider_GetCharacter_Missing()
        {
            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            LogAssert.Expect(LogType.Warning, new Regex("999"));
            Assert.IsNull(provider.GetById<CharacterData>(999));
        }

        // map-terrain §2.4 (M6) — an enemy deck snapshot round-trips through JsonUtility (HeroInfo + DeckPresetData).
        [Test]
        public void Provider_EnemyDeck_ById()
        {
            var hero = new HeroInfo();
            hero.InitializeFirstGen("E2_0", "enemy", 1, 1, 1, 1);
            WriteTable("EnemyDeckTable", new EnemyDeckTable
            {
                rows = new List<EnemyDeckData>
                {
                    new EnemyDeckData
                    {
                        Id = 2, Name = "deck 2",
                        Heroes = new List<HeroInfo> { hero },
                        Deck = new DeckPresetData
                        {
                            InUse = true, MoveTactic = "Phalanx", OpTactic = "Preserve", LeaderHeroId = "E2_0",
                            Heroes = new List<LineupEntryData>
                            {
                                new LineupEntryData
                                {
                                    HeroId = "E2_0", PosX = -800f, PosY = -150f, RolePosition = "HoldLine",
                                    RoleTarget = "Nearest", RoleReaction = "Protector",
                                    Waypoints = new List<WaypointData> { new WaypointData(-500f, 100f) },
                                },
                            },
                        },
                    }
                }
            });

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.IsTrue(provider.IsLoaded);
            Assert.IsFalse(provider.EnemyDeckTableBroken);
            EnemyDeckData deck = provider.GetById<EnemyDeckData>(2);
            Assert.IsNotNull(deck);
            Assert.AreEqual(1, provider.GetRows<EnemyDeckData>().Count);
            Assert.AreEqual(1, deck.Heroes[0].Genetic.CharacterId);
            Assert.AreEqual(2, deck.Heroes[0].Genetic.PersonalityPool.GetCount(1), "pools survive the round trip");
            Assert.AreEqual(-800f, deck.Deck.Heroes[0].PosX);
            Assert.AreEqual(-500f, deck.Deck.Heroes[0].Waypoints[0].X);
            Assert.AreEqual("E2_0", deck.Deck.LeaderHeroId);
        }

        // map-terrain §10.2 ✅M6-G1~G3 — a missing / unreadable EnemyDeckTable.json or a duplicate Id = Error log +
        // EnemyDeckTableBroken, no rows registered; the boot (IsLoaded) is not gated — the MATCH start fails instead.
        [Test]
        public void Provider_MissingEnemyDeckTable_IsBroken()
        {
            File.Delete(Path.Combine(_fixtureFolder, "EnemyDeckTable.json"));
            LogAssert.Expect(LogType.Error, new Regex("EnemyDeckTable.*broken.*missing"));

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.IsTrue(provider.EnemyDeckTableBroken);
            Assert.IsTrue(provider.IsLoaded, "boot is not gated");
            Assert.AreEqual(0, provider.GetRows<EnemyDeckData>().Count);
        }

        [Test]
        public void Provider_UnreadableEnemyDeckTable_IsBroken()
        {
            File.WriteAllText(Path.Combine(_fixtureFolder, "EnemyDeckTable.json"), "{ this is not json");
            LogAssert.Expect(LogType.Error, new Regex("EnemyDeckTable.*broken"));

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.IsTrue(provider.EnemyDeckTableBroken);
            Assert.IsTrue(provider.IsLoaded);
            Assert.AreEqual(0, provider.GetRows<EnemyDeckData>().Count);
        }

        [Test]
        public void Provider_DuplicateEnemyDeckId_IsBroken_NoRowsRegistered()
        {
            WriteTable("EnemyDeckTable", new EnemyDeckTable
            {
                rows = new List<EnemyDeckData>
                {
                    new EnemyDeckData { Id = 1, Name = "a" },
                    new EnemyDeckData { Id = 2, Name = "b" },
                    new EnemyDeckData { Id = 1, Name = "c" },
                }
            });
            LogAssert.Expect(LogType.Error, new Regex("EnemyDeckTable.*broken.*duplicate Id 1"));

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.IsTrue(provider.EnemyDeckTableBroken);
            Assert.IsTrue(provider.IsLoaded, "boot is not gated (no ReportBadKey Error)");
            Assert.AreEqual(0, provider.GetRows<EnemyDeckData>().Count, "rows are not registered");
        }

        // A table that parses with 0 rows is NOT broken (mirror fallback path, §10.2).
        [Test]
        public void Provider_EmptyEnemyDeckTable_IsNotBroken()
        {
            var provider = new BundledJsonProvider(_fixtureFolder); // SetUp wrote an empty-rows EnemyDeckTable
            provider.LoadAll();

            Assert.IsFalse(provider.EnemyDeckTableBroken);
            Assert.IsTrue(provider.IsLoaded);
            Assert.AreEqual(0, provider.GetRows<EnemyDeckData>().Count);
        }

        // ── Generic lookup (meta-ui S4-0) ────────────────────────────────

        // Row types in the Data assembly that the provider intentionally does
        // NOT load (with reason). (MapData left this set in map-terrain M5a — MapTable is registered now.)
        private static readonly HashSet<Type> NotProviderLoaded = new();

        [Test]
        public void Provider_RegistersEveryTableRowType()
        {
            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            var registered = new HashSet<Type>(provider.RegisteredRowTypes);
            var missing = new List<string>();
            foreach (Type t in typeof(ITableRow).Assembly.GetTypes())
            {
                if (!t.IsClass || t.IsAbstract || !typeof(ITableRow).IsAssignableFrom(t)) continue;
                if (NotProviderLoaded.Contains(t)) continue;
                if (!registered.Contains(t)) missing.Add(t.Name);
            }

            Assert.IsEmpty(missing, "ITableRow types not registered by BundledJsonProvider: " + string.Join(", ", missing));
            Assert.AreEqual(23, registered.Count,
                "23 tables (19 core incl. LeaderTraitTable + PersonalityTierTable + graceful TeamInstructionTable + SkillTable + MapTable + EnemyDeckTable)");
        }

        [Test]
        public void Provider_MissingPersonalityTierTable_IsError_AndNotLoaded()
        {
            File.Delete(Path.Combine(_fixtureFolder, "PersonalityTierTable.json"));
            LogAssert.Expect(LogType.Error, new Regex("PersonalityTierTable"));
            LogAssert.Expect(LogType.Error, new Regex("one or more core tables failed"));

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.IsFalse(provider.IsLoaded);
        }

        // hero-roster §12.2 — JSON from before the new columns must not zero the stats.
        [Test]
        public void Provider_Personality_OldJsonStatMultipliersDefaultToOne()
        {
            File.WriteAllText(Path.Combine(_fixtureFolder, "PersonalityDominanceTable.json"),
                "{\"rows\":[{\"Id\":1,\"AlleleName\":\"A\",\"Dominance\":\"Dominant\"}]}");

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            PersonalityAlleleData row = provider.GetById<PersonalityAlleleData>(1);
            Assert.AreEqual(1f, row.HpMul);
            Assert.AreEqual(1f, row.AttackMul);
            Assert.AreEqual(1f, row.DefenseMul);
            Assert.AreEqual(1f, row.SpeedMul);
        }

        // map-terrain §6.1 / §1 — MapTable rows by MapId (file order kept).
        [Test]
        public void Provider_MapTable_ByKey()
        {
            WriteTable("MapTable", new MapTable
            {
                rows = new List<MapData>
                {
                    new MapData { MapId = "Fortress", DisplayName = "성채 앞 들판", PrefabAddress = "Maps/Fortress", Obstacles = new List<MapObstacleData>() },
                    new MapData
                    {
                        MapId = "Forest", DisplayName = "숲속 공터", PrefabAddress = "Maps/Forest",
                        Obstacles = new List<MapObstacleData>
                        {
                            new MapObstacleData { Shape = MapObstacleData.ShapeCircle, Points = new List<float>(), CX = 0f, CY = 130f, Radius = 110f },
                        },
                    },
                }
            });

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.IsTrue(provider.IsLoaded);
            IReadOnlyList<MapData> rows = provider.GetRows<MapData>();
            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual("Fortress", rows[0].MapId, "file order");
            MapData forest = provider.GetByKey<MapData>("Forest");
            Assert.IsNotNull(forest);
            Assert.AreEqual("Maps/Forest", forest.PrefabAddress);
            Assert.AreEqual(110f, forest.Obstacles[0].Radius);
        }

        // map-terrain §5.2 R4 / §6.1 — no MapTable.json (0 map prefabs) is NOT a boot failure: Warn, empty rows, loaded.
        [Test]
        public void Provider_MissingMapTable_IsGraceful()
        {
            File.Delete(Path.Combine(_fixtureFolder, "MapTable.json"));
            LogAssert.Expect(LogType.Warning, new Regex("MapTable"));

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.IsTrue(provider.IsLoaded);
            Assert.AreEqual(0, provider.GetRows<MapData>().Count);
            Assert.IsFalse(provider.MapTableUnreadable, "a MISSING file is the open map, not a failure");
        }

        // map-terrain §6.4 M5a 리뷰(b)1 — MapTable.json EXISTS but is corrupt: no open-map fallback → the map load fails.
        [Test]
        public void Provider_CorruptMapTable_IsUnreadable_AndMapLoadFails()
        {
            File.WriteAllText(Path.Combine(_fixtureFolder, "MapTable.json"), "{ this is not json");
            LogAssert.Expect(LogType.Error, new Regex("MapTable.*unreadable"));

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.IsTrue(provider.MapTableUnreadable);
            Assert.IsTrue(provider.IsLoaded, "boot is not gated — the MATCH map load fails instead");
            Assert.AreEqual(0, provider.GetRows<MapData>().Count);

            MapLoadResult result = null;
            int calls = 0;
            MapLoader.Load(provider, null, 11, null, r => { result = r; calls++; });
            Assert.AreEqual(1, calls, "callback exactly once");
            Assert.IsTrue(result.Failed, "corrupt MapTable → load failure, not the open map");
            Assert.IsNull(result.Row);
            StringAssert.Contains("unreadable", result.Error);
        }

        [Test]
        public void Provider_EmptyMapTableRows_IsOpenMap_NotUnreadable()
        {
            var provider = new BundledJsonProvider(_fixtureFolder); // SetUp wrote an empty-rows MapTable
            provider.LoadAll();

            Assert.IsFalse(provider.MapTableUnreadable);
            MapLoadResult result = null;
            MapLoader.Load(provider, null, 11, null, r => result = r);
            Assert.IsFalse(result.Failed);
            Assert.IsNull(result.Row, "open map");
        }

        [Test]
        public void Provider_MissingLeaderTraitTable_IsError_AndNotLoaded()
        {
            File.Delete(Path.Combine(_fixtureFolder, "LeaderTraitTable.json"));
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, new System.Text.RegularExpressions.Regex("LeaderTraitTable"));
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, new System.Text.RegularExpressions.Regex("one or more core tables failed"));

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.IsFalse(provider.IsLoaded);
        }

        [Test]
        public void Provider_GetRows_KeepsFileOrder()
        {
            WriteTable("CharacterTable", new CharacterTable
            {
                rows = new List<CharacterData>
                {
                    new CharacterData { Id = 3, DisplayName = "C" },
                    new CharacterData { Id = 1, DisplayName = "A" },
                    new CharacterData { Id = 2, DisplayName = "B" },
                }
            });

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            IReadOnlyList<CharacterData> rows = provider.GetRows<CharacterData>();
            Assert.AreEqual(3, rows.Count);
            Assert.AreEqual(3, rows[0].Id); // never re-sorted
            Assert.AreEqual(1, rows[1].Id);
            Assert.AreEqual(2, rows[2].Id);
        }

        [Test]
        public void Provider_GetById_HitAndMiss()
        {
            WriteTable("TacticConditionTable", new TacticConditionTable
            {
                rows = new List<TacticConditionData>
                {
                    new TacticConditionData { Id = 7, Category = "HP", Comparator = "LessThan", DisplayName = "HP <" },
                }
            });

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.AreEqual("HP <", provider.GetById<TacticConditionData>(7).DisplayName);

            LogAssert.Expect(LogType.Warning, new Regex("tactic condition missing: id=8"));
            Assert.IsNull(provider.GetById<TacticConditionData>(8));
        }

        [Test]
        public void Provider_GetByKey_HitMissAndNullKey()
        {
            WriteTable("DefaultHeroRoleTable", new DefaultHeroRoleTable
            {
                rows = new List<DefaultHeroRoleData>
                {
                    new DefaultHeroRoleData { Id = 1, ClassId = "Warrior", Position = "Advance", Target = "Nearest", Reaction = "Protector" },
                }
            });

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.AreEqual("Advance", provider.GetByKey<DefaultHeroRoleData>("Warrior").Position);

            // Case-sensitive (unchanged from the pre-S4-0 dictionary lookup).
            LogAssert.Expect(LogType.Warning, new Regex("default hero role missing: classId=warrior"));
            Assert.IsNull(provider.GetByKey<DefaultHeroRoleData>("warrior"));

            LogAssert.Expect(LogType.Warning, new Regex("default hero role missing"));
            Assert.IsNull(provider.GetByKey<DefaultHeroRoleData>(null));
        }

        [Test]
        public void Provider_GachaBanner_KeyedByBannerId()
        {
            WriteTable("GachaBannerTable", new GachaBannerTable
            {
                rows = new List<GachaBannerData> { new GachaBannerData { Id = 1, BannerId = 100, DisplayName = "B" } }
            });

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            Assert.IsNotNull(provider.GetById<GachaBannerData>(100)); // same as old GetGachaBanner(bannerId)
        }

        [Test]
        public void Provider_UnregisteredRowType_ReturnsEmpty()
        {
            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            // Warns once per type (a repeat warning would not fail an EditMode
            // test, so only the first one is asserted here).
            LogAssert.Expect(LogType.Warning, new Regex(nameof(UnregisteredRow)));
            Assert.AreEqual(0, provider.GetRows<UnregisteredRow>().Count);
            Assert.AreEqual(0, provider.GetRows<UnregisteredRow>().Count);
            // Not asserting "no second warning" via LogAssert.NoUnexpectedReceived(): it also trips on
            // LoadAll's own normal Info/Warn lines in this fixture. Warn-once is a HashSet guard in GetRows.
        }

        [Test]
        public void Provider_DuplicateSecondaryKey_IsNonFatal_FirstRowWins()
        {
            // The importer only checks the `Id` column for duplicates; a repeated ClassId
            // must not throw out of boot (S4-0 review) — first row wins, IsLoaded=false.
            WriteTable("DefaultHeroRoleTable", new DefaultHeroRoleTable
            {
                rows = new List<DefaultHeroRoleData>
                {
                    new DefaultHeroRoleData { Id = 1, ClassId = "Warrior", Position = "Advance" },
                    new DefaultHeroRoleData { Id = 2, ClassId = "Warrior", Position = "HoldLine" },
                }
            });

            var provider = new BundledJsonProvider(_fixtureFolder);
            LogAssert.Expect(LogType.Error, new Regex("default hero role has a duplicate/empty classId=Warrior"));
            LogAssert.Expect(LogType.Error, new Regex("IsLoaded stays false"));
            Assert.DoesNotThrow(() => provider.LoadAll());

            Assert.IsFalse(provider.IsLoaded);
            Assert.AreEqual("Advance", provider.GetByKey<DefaultHeroRoleData>("Warrior").Position);
            Assert.AreEqual(2, provider.GetRows<DefaultHeroRoleData>().Count); // rows list untouched
        }

        // Test-only row type that no provider registers.
        private sealed class UnregisteredRow : ITableRow { }
    }
}
