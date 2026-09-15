using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FantasyManager.Core;
using FantasyManager.Data;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Exercises BundledJsonProvider against a scratch fixture folder (test-only
    /// constructor seam — mirrors SaveService's overridePath) instead of the real
    /// StreamingAssets/GameData, which only exists after the CSV→JSON converter
    /// has been run at least once. All 17 tables are seeded with an empty-rows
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
            WriteTable("EnemyPresetTable", new EnemyPresetTable { rows = new List<EnemyPresetData>() });
            WriteTable("MatchRewardTable", new MatchRewardTable { rows = new List<MatchRewardData>() });
            WriteTable("SeasonRewardTable", new SeasonRewardTable { rows = new List<SeasonRewardData>() });
            WriteTable("GachaBannerTable", new GachaBannerTable { rows = new List<GachaBannerData>() });
            WriteTable("GachaBannerCharTable", new GachaBannerCharTable { rows = new List<GachaBannerCharData>() });
            WriteTable("RecruitPoolTable", new RecruitPoolTable { rows = new List<RecruitPoolData>() });
            WriteTable("RecruitTagTable", new RecruitTagTable { rows = new List<RecruitTagData>() });
            WriteTable("RecruitTimeTable", new RecruitTimeTable { rows = new List<RecruitTimeData>() });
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

            var archer = provider.GetHeroClass("Archer");
            Assert.IsNotNull(archer);
            Assert.AreEqual(700f, archer.BaseAttackRange);
        }

        [Test]
        public void Provider_GetCharacter_Missing()
        {
            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            LogAssert.Expect(LogType.Warning, new Regex("999"));
            Assert.IsNull(provider.GetCharacter(999));
        }

        [Test]
        public void Provider_EnemyPreset_ById()
        {
            WriteTable("EnemyPresetTable", new EnemyPresetTable
            {
                rows = new List<EnemyPresetData>
                {
                    new EnemyPresetData
                    {
                        Id = 2,
                        Slot0_CharId = 1, Slot0_PosX = 800f, Slot0_PosY = -150f,
                        Slot0_Position = "HoldLine", Slot0_Target = "Nearest", Slot0_Reaction = "Protector",
                    }
                }
            });

            var provider = new BundledJsonProvider(_fixtureFolder);
            provider.LoadAll();

            var preset = provider.GetEnemyPreset(2);
            Assert.IsNotNull(preset);
            Assert.AreEqual(1, preset.Slot0_CharId);
            Assert.AreEqual(1, provider.EnemyPresets.Count);
        }
    }
}
