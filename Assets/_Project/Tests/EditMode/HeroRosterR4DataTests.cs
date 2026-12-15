using System.Collections.Generic;
using System.Linq;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEditor;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// hero-roster spec §11 (R4) — shipped data gate for the 20-hero roster, gacha banners and recruit pool.
    /// Reads the real StreamingAssets JSON (run the CSV→JSON import first).
    /// </summary>
    public class HeroRosterR4DataTests
    {
        private const string CatalogPath = "Assets/_Project/Art/Characters/KayKit/HeroVisualCatalog.asset";

        private BundledJsonProvider _data;

        [SetUp]
        public void SetUp()
        {
            _data = new BundledJsonProvider();
            _data.LoadAll();
            Assert.IsTrue(_data.IsLoaded, "bundled game data failed to load");
        }

        [Test]
        public void Roster_Has20Heroes_4PerClass_Grades3_11_6()
        {
            IReadOnlyList<CharacterData> rows = _data.GetRows<CharacterData>();
            Assert.AreEqual(20, rows.Count);
            Assert.AreEqual(Enumerable.Range(1, 20).ToArray(), rows.Select(r => r.Id).ToArray(), "Id order = file order (DebugStarterTeam)");

            foreach (string cls in new[] { "Warrior", "Archer", "Mage", "Rogue", "Healer" })
                Assert.AreEqual(4, rows.Count(r => r.ClassId == cls), cls);

            Assert.AreEqual(3, rows.Count(r => r.Grade == "SSR"));
            Assert.AreEqual(11, rows.Count(r => r.Grade == "SR"));
            Assert.AreEqual(6, rows.Count(r => r.Grade == "R"));
        }

        [Test]
        public void Roster_References_ExistInSkillLeaderPersonalityTables()
        {
            var skills = new HashSet<int>(_data.GetRows<SkillBasicAlleleData>().Select(r => r.Id));
            var leaders = new HashSet<int>(_data.GetRows<LeaderTraitData>().Select(r => r.Id));
            var persons = new HashSet<int>(_data.GetRows<PersonalityAlleleData>().Select(r => r.Id));

            foreach (CharacterData c in _data.GetRows<CharacterData>())
            {
                Assert.IsTrue(skills.Contains(c.InitialBasicSkillId), $"hero {c.Id} skill {c.InitialBasicSkillId}");
                Assert.IsTrue(leaders.Contains(c.InitialLeaderTraitId), $"hero {c.Id} leader {c.InitialLeaderTraitId}");
                Assert.IsTrue(persons.Contains(c.InitialPersonalityId), $"hero {c.Id} personality {c.InitialPersonalityId}");
            }
        }

        [Test]
        public void GachaBanners_SumTo100_AndContainExpectedHeroes()
        {
            IReadOnlyList<GachaBannerCharData> b1 = _data.GetGachaBannerChars(1);
            IReadOnlyList<GachaBannerCharData> b2 = _data.GetGachaBannerChars(2);

            Assert.AreEqual(100.0, b1.Sum(r => (double)r.Probability), 0.01);
            Assert.AreEqual(100.0, b2.Sum(r => (double)r.Probability), 0.01);
            CollectionAssert.AreEquivalent(Enumerable.Range(1, 20), b1.Select(r => r.CharacterId));
            CollectionAssert.AreEquivalent(Enumerable.Range(9, 12), b2.Select(r => r.CharacterId));

            var grade = _data.GetRows<CharacterData>().ToDictionary(c => c.Id, c => c.Grade);
            Assert.AreEqual(2.0, b1.Where(r => grade[r.CharacterId] == "SSR").Sum(r => (double)r.Probability), 0.01);
            Assert.AreEqual(42.0, b1.Where(r => grade[r.CharacterId] == "SR").Sum(r => (double)r.Probability), 0.01);
            Assert.AreEqual(56.0, b1.Where(r => grade[r.CharacterId] == "R").Sum(r => (double)r.Probability), 0.01);
        }

        [Test]
        public void GachaBanners_RateUpTargetsAreSsr()
        {
            var grade = _data.GetRows<CharacterData>().ToDictionary(c => c.Id, c => c.Grade);
            IReadOnlyList<GachaBannerData> banners = _data.GetRows<GachaBannerData>();
            Assert.AreEqual(2, banners.Count);
            Assert.AreEqual("SSR", grade[banners.First(b => b.BannerId == 2).RateUpCharacterId]);
            Assert.AreEqual(14, banners.First(b => b.BannerId == 2).RateUpCharacterId);
        }

        [Test]
        public void RecruitPool_Contains20Heroes_WithGradeBalance()
        {
            IReadOnlyList<RecruitPoolData> pool = _data.GetRows<RecruitPoolData>();
            CollectionAssert.AreEquivalent(Enumerable.Range(1, 20), pool.Select(r => r.CharacterId));
            Assert.IsTrue(pool.All(r => r.Weight > 0));

            var grade = _data.GetRows<CharacterData>().ToDictionary(c => c.Id, c => c.Grade);
            Assert.AreEqual(6, pool.Where(r => grade[r.CharacterId] == "SSR").Sum(r => r.Weight));
            Assert.AreEqual(66, pool.Where(r => grade[r.CharacterId] == "SR").Sum(r => r.Weight));
            Assert.AreEqual(66, pool.Where(r => grade[r.CharacterId] == "R").Sum(r => r.Weight));
        }

        [Test]
        public void ShippedAcquisitionData_HasZeroErrors()
        {
            IReadOnlyList<CharacterData> chars = _data.GetRows<CharacterData>();
            var gacha = GachaDataValidator.Validate(_data.GetRows<GachaBannerData>(),
                _data.GetRows<GachaBannerData>().SelectMany(b => _data.GetGachaBannerChars(b.BannerId)).ToList(),
                chars, HeroGrade.SR);
            Assert.AreEqual(0, GachaDataValidator.CountErrors(gacha), string.Join("\n", gacha.Select(i => i.Message)));

            var recruit = RecruitDataValidator.Validate(_data.GetRows<RecruitPoolData>(),
                _data.GetRows<RecruitTagData>(), _data.GetRows<RecruitTimeData>(), chars);
            Assert.AreEqual(0, GachaDataValidator.CountErrors(recruit), string.Join("\n", recruit.Select(i => i.Message)));
        }

        [Test]
        public void AllHeroes_HaveVisualCatalogEntry()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<HeroVisualCatalog>(CatalogPath);
            Assert.IsNotNull(catalog, CatalogPath);
            foreach (CharacterData c in _data.GetRows<CharacterData>())
                Assert.IsNotNull(catalog.Find(c.Id), $"HeroVisualCatalog has no entry for hero {c.Id}");
        }
    }
}
