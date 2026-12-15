using System.Collections.Generic;
using System.Linq;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// skills spec K2 (§10 menus, §11 content, §12 mutation): skill-name lookup order, base-id inheritance tag,
    /// hero-detail skill sections bound to the real HeroDetail.uxml, enhanced-row numbers, and the shipped-data
    /// gate for the three new heroes (run the CSV to JSON import first).
    /// </summary>
    public class SkillMenuContentTests
    {
        private const string UxmlPath = "Assets/_Project/UI/Screens/HeroDetail.uxml";
        private const string HeroId = "war";

        // ── §10.1 SkillNameOrNull order ──────────────────────────────────

        [Test]
        public void SkillNameOrNull_SkillTableFirst_ThenAllele_ThenNull()
        {
            var data = new FakeGameData();
            data.Add(new SkillBasicAlleleData { Id = 1, AlleleName = "알레일이름", Dominance = "Dominant" });
            data.Add(new SkillBasicAlleleData { Id = 2, AlleleName = "알레일만", Dominance = "Dominant" });
            data.Add(new SkillData { Id = 1, DisplayName = "강타", BaseSkillId = 1 });
            data.Add(new SkillData { Id = 101, DisplayName = "강타+", BaseSkillId = 1 });

            Assert.AreEqual("강타", HeroDetailSections.SkillNameOrNull(data, 1), "SkillTable wins over the allele name");
            Assert.AreEqual("강타+", HeroDetailSections.SkillNameOrNull(data, 101), "enhanced id has no allele row");
            Assert.AreEqual("알레일만", HeroDetailSections.SkillNameOrNull(data, 2), "allele fallback when no SkillTable row");
            Assert.IsNull(HeroDetailSections.SkillNameOrNull(data, 99));
            Assert.IsNull(HeroDetailSections.SkillNameOrNull(data, 0));
            Assert.IsNull(HeroDetailSections.SkillNameOrNull(null, 1));
        }

        [Test]
        public void SkillNameOrNull_EmptySkillTableName_FallsBackToAllele()
        {
            var data = new FakeGameData();
            data.Add(new SkillBasicAlleleData { Id = 1, AlleleName = "알레일", Dominance = "Dominant" });
            data.Add(new SkillData { Id = 1, DisplayName = "", BaseSkillId = 1 });

            Assert.AreEqual("알레일", HeroDetailSections.SkillNameOrNull(data, 1));
        }

        // ── §10.1 SourceOf by base skill id ──────────────────────────────

        [Test]
        public void SkillSourceOf_ComparesByBaseSkillId_WithSkillTable()
        {
            var data = new FakeGameData();
            data.Add(SkillTestSupport.ShippedRows());

            Assert.AreEqual(InheritSource.Parent1, BreedingUiRules.SkillSourceOf(data, 101, 1, 4), "mutated 101 vs parent 1");
            Assert.AreEqual(InheritSource.Parent2, BreedingUiRules.SkillSourceOf(data, 101, 4, 1));
            Assert.AreEqual(InheritSource.Both, BreedingUiRules.SkillSourceOf(data, 101, 1, 101), "enhanced parent counts too");
            Assert.AreEqual(InheritSource.Pool, BreedingUiRules.SkillSourceOf(data, 101, 2, 4));
            Assert.AreEqual(InheritSource.Pool, BreedingUiRules.SkillSourceOf(data, 0, 0, 0), "id 0 never matches");
        }

        [Test]
        public void SkillSourceOf_WithoutSkillTable_UsesMinus100Rule()
        {
            var data = new FakeGameData(); // SkillTable not loaded

            Assert.AreEqual(InheritSource.Parent1, BreedingUiRules.SkillSourceOf(data, 101, 1, 4));
            Assert.AreEqual(InheritSource.Pool, BreedingUiRules.SkillSourceOf(null, 107, 1, 4));
            Assert.AreEqual(InheritSource.Both, BreedingUiRules.SkillSourceOf(null, 3, 3, 3));
        }

        [Test]
        public void SourceOf_PersonalityOverload_Unchanged()
        {
            Assert.AreEqual(InheritSource.Pool, BreedingUiRules.SourceOf(101, 1, 4), "plain id compare");
        }

        [Test]
        public void IsSkillMutation_TrueOnlyForEnhanced()
        {
            var data = new FakeGameData();
            data.Add(SkillTestSupport.ShippedRows());

            Assert.IsTrue(BreedingUiRules.IsSkillMutation(data, 101));
            Assert.IsFalse(BreedingUiRules.IsSkillMutation(data, 1));
            Assert.IsFalse(BreedingUiRules.IsSkillMutation(data, 201), "class skill is not enhanced");
            Assert.IsFalse(BreedingUiRules.IsSkillMutation(data, 0));
            Assert.IsTrue(BreedingUiRules.IsSkillMutation(null, 105), "no table: 101~199 rule");
        }

        [Test]
        public void SkillCooldownText_Formats()
        {
            Assert.AreEqual("쿨다운 6초", HeroDetailSections.SkillCooldownText(6f));
            Assert.AreEqual("쿨다운 2.5초", HeroDetailSections.SkillCooldownText(2.5f));
        }

        // ── §10 HeroDetailScreen skill sections ──────────────────────────

        private static FakeGameData ScreenData(int classSkillId)
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(new HeroClassData { ClassId = "Warrior", DisplayName = "전사", BaseAttackRange = 2f, ClassSkillId = classSkillId });
            data.Add(new PersonalityAlleleData { Id = 2, AlleleName = "용감", Dominance = "Dominant" });
            data.Add(new SkillBasicAlleleData { Id = 3, AlleleName = "치유", Dominance = "Dominant" });
            data.Add(SkillTestSupport.ShippedRows());
            // ShippedRows copies use the name as the description — give 3 a real one (replaced in place by key).
            data.Add(new SkillData { Id = 3, DisplayName = "치유", Description = "아군 하나의 체력 회복", BaseSkillId = 3, Cooldown = 5f });
            return data;
        }

        private static HeroDetailScreen Screen(FakeGameData data, int expressedSkill)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            Assert.IsNotNull(tree, UxmlPath + " missing");
            var heroes = MetaUiTestSupport.Collection((HeroId, MetaUiTestSupport.WarriorCharId));
            heroes.Get(HeroId).Genetic.ExpressedBasicSkill = expressedSkill;
            return new HeroDetailScreen(tree, data, heroes, HeroId, null);
        }

        private static string Text(HeroDetailScreen s, string name) => s.Root.Q<Label>(name).text;

        [Test]
        public void HeroDetail_ShowsGeneticAndClassSkill()
        {
            using var s = Screen(ScreenData(201), 3);

            Assert.AreEqual("치유", Text(s, "expressed-skill"));
            Assert.AreEqual("아군 하나의 체력 회복", Text(s, "skill-desc"));
            Assert.AreEqual("쿨다운 5초", Text(s, "skill-cooldown"));
            Assert.IsFalse(s.Root.Q<Label>("expressed-skill").ClassListContains(HeroDetailScreen.SkillEnhancedClass));
            Assert.AreEqual(DisplayStyle.None, s.Root.Q("skill-mutant-chip").style.display.value, "no chip on a plain skill");

            Assert.AreNotEqual(DisplayStyle.None, s.Root.Q("class-skill-block").style.display.value);
            Assert.AreEqual("휩쓸기", Text(s, "class-skill"));
            Assert.AreEqual("쿨다운 9초", Text(s, "class-skill-cooldown"));
        }

        [Test]
        public void HeroDetail_EnhancedGeneticSkill_GetsEnhancedClass()
        {
            using var s = Screen(ScreenData(201), 101);

            Assert.AreEqual("강타+", Text(s, "expressed-skill"));
            Assert.IsTrue(s.Root.Q<Label>("expressed-skill").ClassListContains(HeroDetailScreen.SkillEnhancedClass));
            Assert.AreNotEqual(DisplayStyle.None, s.Root.Q("skill-mutant-chip").style.display.value, "enhanced skill shows the chip");
            Assert.AreEqual("변이", Text(s, "skill-mutant-chip"));
        }

        [Test]
        public void HeroDetail_NoClassSkillId_HidesClassSection()
        {
            using var s = Screen(ScreenData(0), 3);

            Assert.AreEqual(DisplayStyle.None, s.Root.Q("class-skill-block").style.display.value);
            Assert.AreEqual("치유", Text(s, "expressed-skill"), "genetic section unaffected");
        }

        [Test]
        public void HeroDetail_ClassSkillMissingFromTable_HidesClassSection()
        {
            using var s = Screen(ScreenData(299), 3);

            Assert.AreEqual(DisplayStyle.None, s.Root.Q("class-skill-block").style.display.value);
        }

        // ── hero-roster Q23 skill tags ───────────────────────────────────

        [Test]
        public void SkillTagText_KoreanNames_TagOrder_EmptyWithoutTags()
        {
            Assert.AreEqual("[타격·이동]", HeroDetailSections.SkillTagText(new SkillData { Tag1 = "Strike", Tag2 = "Movement" }));
            Assert.AreEqual("[화염]", HeroDetailSections.SkillTagText(new SkillData { Tag1 = "Fire", Tag2 = "" }));
            Assert.AreEqual(string.Empty, HeroDetailSections.SkillTagText(new SkillData()), "no tag fields (old JSON)");
            Assert.AreEqual(string.Empty, HeroDetailSections.SkillTagText(new SkillData { Tag1 = "Unknown", Tag2 = "1" }));
            Assert.AreEqual(string.Empty, HeroDetailSections.SkillTagText(null));
        }

        [Test]
        public void SkillTagName_EveryTagHasAName_NoneHasNot()
        {
            var expected = new[] { "타격", "사격", "화염", "암흑", "독", "회복", "보호", "강화", "약화", "이동" };
            string[] actual = System.Enum.GetValues(typeof(FantasyManager.Combat.SkillTag))
                .Cast<FantasyManager.Combat.SkillTag>()
                .Where(t => t != FantasyManager.Combat.SkillTag.None)
                .Select(HeroDetailSections.SkillTagName)
                .ToArray();
            CollectionAssert.AreEqual(expected, actual);
            Assert.IsNull(HeroDetailSections.SkillTagName(FantasyManager.Combat.SkillTag.None));
        }

        // ── Q23: "{0}" in a leader description = the hero's genetic skill tags ──

        private static FakeGameData TagData()
        {
            var data = new FakeGameData();
            data.Add(new SkillData { Id = 8, DisplayName = "도약 강타", BaseSkillId = 8, Tag1 = "Strike", Tag2 = "Movement" });
            data.Add(new SkillData { Id = 108, DisplayName = "도약 강타+", BaseSkillId = 8, Tag1 = "Strike", Tag2 = "Movement" });
            data.Add(new SkillData { Id = 5, DisplayName = "가속", BaseSkillId = 5, Tag1 = "Buff" });
            data.Add(new SkillData { Id = 9, DisplayName = "무태그", BaseSkillId = 9 });
            return data;
        }

        [Test]
        public void LeaderDescriptionText_ReplacesPlaceholder_WithTags_NoTags_OrNoSkill()
        {
            FakeGameData data = TagData();
            const string d = "스킬 태그 {0}를 공유";
            Assert.AreEqual("스킬 태그 [타격·이동]를 공유", HeroDetailSections.LeaderDescriptionText(data, 8, d));
            Assert.AreEqual("스킬 태그 [타격·이동]를 공유", HeroDetailSections.LeaderDescriptionText(data, 108, d), "mutation row");
            Assert.AreEqual("스킬 태그 [강화]를 공유", HeroDetailSections.LeaderDescriptionText(data, 5, d));
            Assert.AreEqual("스킬 태그 [없음]를 공유", HeroDetailSections.LeaderDescriptionText(data, 9, d), "skill without tags");
            Assert.AreEqual("스킬 태그 [없음]를 공유", HeroDetailSections.LeaderDescriptionText(data, 0, d), "no genetic skill");
            Assert.AreEqual("스킬 태그 [없음]를 공유", HeroDetailSections.LeaderDescriptionText(null, 8, d), "no provider");
            Assert.AreEqual("[타격·이동] 그리고 [타격·이동]", HeroDetailSections.LeaderDescriptionText(data, 8, "{0} 그리고 {0}"));
        }

        [Test]
        public void LeaderDescriptionText_WithoutPlaceholder_Untouched_OtherBracesStay()
        {
            FakeGameData data = TagData();
            Assert.AreEqual("피해 10% 증가", HeroDetailSections.LeaderDescriptionText(data, 8, "피해 10% 증가"));
            Assert.AreEqual("a {1} {name} b", HeroDetailSections.LeaderDescriptionText(data, 8, "a {1} {name} b"));
            Assert.AreEqual("[타격·이동] {1}", HeroDetailSections.LeaderDescriptionText(data, 8, "{0} {1}"));
            Assert.IsNull(HeroDetailSections.LeaderDescriptionText(data, 8, null));
            Assert.AreEqual(string.Empty, HeroDetailSections.LeaderDescriptionText(data, 8, string.Empty));
        }

        [Test]
        public void HeroDetail_LeaderDescription_ReplacesPlaceholder()
        {
            FakeGameData data = ScreenData(201);
            data.Add(new SkillData { Id = 3, DisplayName = "치유", BaseSkillId = 3, Cooldown = 5f, Tag1 = "Heal" });
            data.Add(new LeaderTraitData { Id = 18, DisplayName = "같은 가르침", Description = "태그 {0} 공유" });
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            var heroes = MetaUiTestSupport.Collection((HeroId, MetaUiTestSupport.WarriorCharId));
            heroes.Get(HeroId).Genetic.ExpressedBasicSkill = 3;
            heroes.Get(HeroId).Genetic.ExpressedLeaderTrait = 18;
            using var s = new HeroDetailScreen(tree, data, heroes, HeroId, null);

            Assert.AreEqual("태그 [회복] 공유", Text(s, "leader-trait-desc"));
        }

        [Test]
        public void HeroDetail_SkillTags_ShownBesideTheName_HiddenWithoutTags()
        {
            FakeGameData data = ScreenData(201);
            data.Add(new SkillData { Id = 3, DisplayName = "치유", BaseSkillId = 3, Cooldown = 5f, Tag1 = "Heal" });
            using var s = Screen(data, 3);

            Assert.AreEqual("[회복]", Text(s, "expressed-skill-tags"));
            Assert.AreNotEqual(DisplayStyle.None, s.Root.Q("expressed-skill-tags").style.display.value);
            Assert.AreEqual(DisplayStyle.None, s.Root.Q("class-skill-tags").style.display.value, "class skills have no tags");
        }

        // ── §12.2 enhanced rows follow the numeric rule ──────────────────

        [Test]
        public void EnhancedRows_FollowSection12_2Rule()
        {
            Dictionary<int, SkillData> rows = SkillTestSupport.ShippedRows().ToDictionary(r => r.Id);
            for (int baseId = 1; baseId <= 7; baseId++)
            {
                SkillData b = rows[baseId];
                SkillData e = rows[baseId + 100];
                Assert.AreEqual(baseId, e.BaseSkillId, $"{e.Id} base");
                Assert.AreEqual(b.Cooldown, e.Cooldown, $"{e.Id} cooldown same");
                Assert.AreEqual(b.Range, e.Range, $"{e.Id} range same");
                Assert.AreEqual(b.Radius, e.Radius, $"{e.Id} radius same");
                AssertEnhancedPart(e.Id, 1, b.E1_Type, b.E1_Power, b.E1_Duration, b.E1_Mul, e.E1_Power, e.E1_Duration, e.E1_Mul);
                AssertEnhancedPart(e.Id, 2, b.E2_Type, b.E2_Power, b.E2_Duration, b.E2_Mul, e.E2_Power, e.E2_Duration, e.E2_Mul);
            }
        }

        private static void AssertEnhancedPart(int id, int slot, string type, float power, float duration, float mul,
            float ePower, float eDuration, float eMul)
        {
            string at = $"{id} E{slot}";
            if (type == "None") return;
            bool scalesPower = type == "Damage" || type == "Heal" || type == "Shield" || type == "DoT";
            Assert.AreEqual(scalesPower ? power * 1.3f : power, ePower, 0.011f, at + " power");
            Assert.AreEqual(duration > 0f ? duration + 1f : duration, eDuration, 1e-4f, at + " duration");
            Assert.AreEqual(type == "StatMod" ? 1f + (mul - 1f) * 1.3f : mul, eMul, 0.011f, at + " mul");
        }

        // ── §11 shipped-data gate (needs the reimport) ───────────────────

        private static BundledJsonProvider Shipped()
        {
            var data = new BundledJsonProvider(); // real StreamingAssets/GameData (run the CSV→JSON import first)
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            return data;
        }

        [Test]
        public void Shipped_NewHeroes_AreValidCharacters()
        {
            BundledJsonProvider data = Shipped();
            var expected = new (int id, string cls, int skill)[] { (6, "Warrior", 7), (7, "Rogue", 5), (8, "Healer", 4) };
            foreach (var (id, cls, skill) in expected)
            {
                CharacterData c = data.GetById<CharacterData>(id);
                Assert.IsNotNull(c, $"character {id} missing");
                Assert.AreEqual(cls, c.ClassId);
                Assert.IsNotNull(data.GetByKey<HeroClassData>(c.ClassId), $"class {c.ClassId}");
                Assert.AreEqual(skill, c.InitialBasicSkillId);
                Assert.IsNotNull(data.GetById<SkillData>(c.InitialBasicSkillId), $"genetic skill {skill}");
                Assert.IsTrue(data.GetRows<PersonalityAlleleData>().Any(p => p.Id == c.InitialPersonalityId),
                    $"personality {c.InitialPersonalityId}");
            }
        }

        [Test]
        public void Shipped_GachaBanner_SumsTo100_AndIncludesNewHeroes_WarningFree()
        {
            BundledJsonProvider data = Shipped();
            IReadOnlyList<GachaBannerCharData> chars = data.GetGachaBannerChars(1);
            Assert.AreEqual(100f, chars.Sum(c => c.Probability), 0.001f);
            foreach (int id in new[] { 6, 7, 8 }) Assert.IsTrue(chars.Any(c => c.CharacterId == id), $"banner 1 lacks {id}");

            var minGrade = (HeroGrade)data.GetConstant("Gacha_TenPull_MinGrade", (int)HeroGrade.SR);
            List<DataIssue> issues = GachaDataValidator.Validate(data.GetRows<GachaBannerData>(),
                data.GetRows<GachaBannerCharData>(), data.GetRows<CharacterData>(), minGrade);
            Assert.AreEqual(0, issues.Count, Dump(issues));
        }

        private static string Dump(List<DataIssue> issues) => string.Join("\n", issues.Select(i => (i.IsError ? "E " : "W ") + i.Message));

        [Test]
        public void Shipped_RecruitPool_IncludesNewHeroes_WarningFree()
        {
            BundledJsonProvider data = Shipped();
            IReadOnlyList<RecruitPoolData> pool = data.GetRows<RecruitPoolData>();
            foreach (int id in new[] { 6, 7, 8 }) Assert.IsTrue(pool.Any(p => p.CharacterId == id && p.Weight > 0), $"pool lacks {id}");

            List<DataIssue> issues = RecruitDataValidator.Validate(pool, data.GetRows<RecruitTagData>(),
                data.GetRows<RecruitTimeData>(), data.GetRows<CharacterData>());
            Assert.AreEqual(0, issues.Count, Dump(issues));
        }

        [Test]
        public void Shipped_EnemyPreset1_UsesTauntWarrior()
        {
            BundledJsonProvider data = Shipped();
            EnemyDeckData preset = data.GetById<EnemyDeckData>(1); // map-terrain M6: the converted preset 1
            Assert.IsNotNull(preset);
            var slots = new List<int>();
            foreach (HeroInfo h in preset.Heroes) slots.Add(h.Genetic.CharacterId);
            Assert.Contains(6, slots);
            Assert.IsNotNull(data.GetById<CharacterData>(6));
        }

        [Test]
        public void Shipped_MutationRate_IsEnabled()
        {
            BundledJsonProvider data = Shipped();
            Assert.AreEqual(0.4f, data.GetConstant("Genetics_Mutation_Rate_Percent", 0f), 1e-5f);
        }
    }
}
