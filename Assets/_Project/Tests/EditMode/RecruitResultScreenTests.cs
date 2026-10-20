using System;
using System.Linq;
using System.Text.RegularExpressions;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// acquisition spec §10.4a / §16 — RecruitResultScreen bound to the real RecruitResult.uxml (no panel):
    /// texts, NEW pill, tags line, missing hero, close path, stat / pool rows, and the shared BuildPool.
    /// The backdrop press+release rule is the same code as HeroDetailScreen and needs a live panel to dispatch
    /// pointer events, so only the confirm button path is driven here.
    /// </summary>
    public class RecruitResultScreenTests
    {
        private const string UxmlPath = "Assets/_Project/UI/Screens/RecruitResult.uxml";
        private const string HeroId = "war";

        private static VisualTreeAsset Tree()
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            Assert.IsNotNull(tree, UxmlPath + " missing");
            return tree;
        }

        private static FakeGameData Data()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(new HeroClassData { ClassId = "Warrior", DisplayName = "전사", BaseAttackRange = 2f, BaseEvadeChance = 0f, BaseCritChance = 5f, BaseCritMultiplier = 1.5f });
            data.Add(new PersonalityAlleleData { Id = 2, AlleleName = "용감", Dominance = "Dominant" });
            data.Add(new PersonalityAlleleData { Id = 5, AlleleName = "냉정", Dominance = "Recessive" });
            data.Add(new SkillBasicAlleleData { Id = 3, AlleleName = "강타", Dominance = "Dominant" });
            return data;
        }

        private static HeroCollection Heroes()
        {
            HeroCollection heroes = MetaUiTestSupport.Collection((HeroId, MetaUiTestSupport.WarriorCharId));
            heroes.Get(HeroId).Genetic.PersonalityPool.AddAllele(5); // 2 personality rows, 1 skill row
            return heroes;
        }

        private static RecruitResultScreen Screen(bool isNew = true, string tags = "전사 · 냉정함",
            string heroId = HeroId, Action close = null)
        {
            return new RecruitResultScreen(new RecruitResultArgs
            {
                Tree = Tree(),
                Hero = new AcquiredHero(heroId, MetaUiTestSupport.WarriorCharId, HeroGrade.N, isNew),
                TagsText = tags,
                Data = Data(),
                Heroes = Heroes(),
                Close = close,
            });
        }

        private static string Text(RecruitResultScreen s, string name) => s.Root.Q<Label>(name).text;

        private static void Click(Button button)
        {
            System.Reflection.FieldInfo field = typeof(Clickable).GetField("clicked",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field == null) Assert.Ignore("Clickable.clicked backing field not found in this Unity version.");
            (field.GetValue(button.clickable) as Action)?.Invoke();
        }

        [Test]
        public void Binds_RevealTexts()
        {
            using var s = Screen();

            Assert.AreEqual("Warrior", Text(s, "rr-name"));
            Assert.AreEqual("N", Text(s, "rr-grade"));
            Assert.AreEqual("G1", Text(s, "rr-gen"));
            Assert.AreEqual("Lv.1", Text(s, "rr-level"));
            Assert.AreEqual("전사", Text(s, "rr-class"));
            Assert.AreEqual("모집 태그: 전사 · 냉정함", Text(s, "rr-tags"));
            Assert.IsTrue(s.Root.Q("rr-art").ClassListContains("cls-warrior"));
            Assert.IsTrue(s.Root.Q<Label>("rr-class").ClassListContains("cls-warrior"));
            Assert.AreEqual("용감", Text(s, "expressed-personality"));
            Assert.AreEqual("강타", Text(s, "expressed-skill"));
        }

        [Test]
        public void NewPill_VisibleOnlyWhenIsNew()
        {
            using (var s = Screen(isNew: true))
            {
                Assert.AreNotEqual(DisplayStyle.None, s.Root.Q("result-new").style.display.value);
            }
            using (var s = Screen(isNew: false))
            {
                Assert.AreEqual(DisplayStyle.None, s.Root.Q("result-new").style.display.value);
            }
        }

        [Test]
        public void EmptyTags_ShowsNoTagsText()
        {
            using var s = Screen(tags: null);
            Assert.AreEqual("모집 태그: 태그 없음", Text(s, "rr-tags"));
        }

        [Test]
        public void MissingHero_ShowsQuestionMarks_WarnsOnce_NoThrow()
        {
            LogAssert.Expect(LogType.Warning, new Regex("hero 'ghost' not found"));
            using var s = Screen(heroId: "ghost");

            Assert.AreEqual("?", Text(s, "rr-name"));
            Assert.AreEqual("?", Text(s, "rr-class"));
            Assert.AreEqual("?", Text(s, "expressed-personality"));
            Assert.AreEqual("?", Text(s, "expressed-skill"));
        }

        [Test]
        public void ConfirmButton_ClosesOnce()
        {
            int closes = 0;
            using var s = Screen(close: () => closes++);

            Click(s.Root.Q<Button>("btn-confirm"));

            Assert.AreEqual(1, closes);
        }

        [Test]
        public void Builds_StatRows_And_ClassModRows()
        {
            using var s = Screen();

            Assert.AreEqual(4, s.Root.Q("stats-list").Children().Count());
            Assert.AreEqual(4, s.Root.Q("class-stats-list").Children().Count());
        }

        [Test]
        public void PoolRows_MatchPoolEntries()
        {
            using var s = Screen();

            VisualElement personality = s.Root.Q("pool-personality");
            VisualElement skill = s.Root.Q("pool-skill");
            Assert.AreEqual(2, personality.Children().Count());
            Assert.AreEqual(1, skill.Children().Count());
            Assert.AreEqual("x2", personality[0].Q<Label>(className: "chip").text);
            Assert.AreEqual("x1", personality[1].Q<Label>(className: "chip").text);
        }

        [Test]
        public void BuildPool_SharedHelper_NullSafeAndBuildsRows()
        {
            var pool = new AllelePool();
            pool.AddAllele(7, 3);
            var container = new VisualElement();

            HeroDetailSections.BuildPool(null, pool, id => "n");   // no throw
            HeroDetailSections.BuildPool(container, null, id => "n");
            HeroDetailSections.BuildPool(container, pool, id => "name" + id);

            Assert.AreEqual(1, container.childCount);
            Assert.IsTrue(container[0].ClassListContains("pool-row"));
            Assert.AreEqual("name7", container[0].Q<Label>(className: "pool-name").text);
            Assert.AreEqual("x3", container[0].Q<Label>(className: "chip").text);
        }
    }
}
