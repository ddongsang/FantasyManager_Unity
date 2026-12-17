using System;
using System.IO;
using System.Text.RegularExpressions;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Meta;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// hero-roster §12.4 — personality display: the UI judgment equals the sim's, formation ◎/△ marks, hero detail and
    /// result screens (real UXML, no panel). Test heroes express personality 2 with 2 alleles (MakeHero).
    /// </summary>
    public class PersonalityDisplayTests
    {
        private const string ScreensPath = "Assets/_Project/UI/Screens/";
        private const string ComponentsPath = "Assets/_Project/UI/Components/";

        private string _savePath;
        private FormationScreen _formation;

        [TearDown]
        public void TearDown()
        {
            _formation?.Dispose();
            _formation = null;
            if (_savePath != null && File.Exists(_savePath)) File.Delete(_savePath);
            _savePath = null;
        }

        private static VisualTreeAsset Load(string path)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            Assert.IsNotNull(tree, $"UXML not found/imported: {path}");
            return tree;
        }

        private static FakeGameData Data()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(new HeroClassData { Id = 2, ClassId = "Archer", DisplayName = "궁수", ProjectileSpeed = 1500f });
            data.Add(new PersonalityAlleleData
            {
                Id = 2, AlleleName = "비겁", Dominance = "Recessive", AttackMul = 0.92f, SpeedMul = 1.08f,
                BoostTactics = new[] { "Skirmish", "Preserve", "ForcedMarch" }, ReducedTactics = new[] { "FocusFire" },
                Description = "제 몸부터 챙긴다",
            });
            data.Add(new PersonalityTierData { Id = 1, MinCount = 1, Name = "옅음", BoostMul = 1.3f, ReduceMul = 0.7f, PreserveShift = 0.12f });
            data.Add(new PersonalityTierData { Id = 2, MinCount = 4, Name = "뚜렷함", BoostMul = 1.5f, ReduceMul = 0.5f, PreserveShift = 0.15f });
            string[] move = { "ForcedMarch", "Skirmish", "Phalanx" };
            string[] moveNames = { "강행군", "유격", "방진" };
            string[] op = { "FocusFire", "Preserve" };
            string[] opNames = { "일점사", "보존" };
            for (int i = 0; i < move.Length; i++)
            {
                data.Add(new TeamInstructionData { Id = 1 + i, Category = "Move", Value = move[i], DisplayName = moveNames[i] });
            }
            for (int i = 0; i < op.Length; i++)
            {
                data.Add(new TeamInstructionData { Id = 10 + i, Category = "Op", Value = op[i], DisplayName = opNames[i] });
            }
            return data;
        }

        // ── UI judgment = sim judgment ───────────────────────────────────

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(4)]
        [TestCase(8)]
        public void TierAndFollow_MatchTheSimCatalog(int count)
        {
            FakeGameData data = Data();
            var genetic = new HeroGeneticInfo { ExpressedPersonality = 2 };
            if (count > 0) genetic.PersonalityPool.AddAllele(2, count);

            HeroPersonality ui = HeroPersonality.Of(data, genetic);
            PersonalityProfile sim = PersonalityCatalog.Build(data).CreateProfile(2, count, "h");

            Assert.AreSame(sim.Tier, ui.Tier);
            Assert.AreEqual(sim.AlleleCount, ui.Count);
            foreach (MoveTactic t in Enum.GetValues(typeof(MoveTactic)))
            {
                Assert.AreEqual(sim.MoveFollow(t), PersonalityDisplay.Follow(ui, t.ToString()), t.ToString());
            }
            foreach (OpTactic t in Enum.GetValues(typeof(OpTactic)))
            {
                Assert.AreEqual(sim.OpFollow(t), PersonalityDisplay.Follow(ui, t.ToString()), t.ToString());
            }
        }

        [Test]
        public void FollowMarks_BothSlots_MeleeSkirmishNeverMarked()
        {
            var genetic = new HeroGeneticInfo { ExpressedPersonality = 2 };
            genetic.PersonalityPool.AddAllele(2, 2);
            HeroPersonality p = HeroPersonality.Of(Data(), genetic);

            // Marks name the tactics (display names), not the slots.
            Assert.AreEqual("강행군 ◎ · 일점사 △", PersonalityDisplay.FollowMarks(p, "ForcedMarch", "FocusFire", ranged: false,
                moveName: "강행군", opName: "일점사"));
            Assert.AreEqual("유격 ◎ · 보존 ◎", PersonalityDisplay.FollowMarks(p, "Skirmish", "Preserve", ranged: true,
                moveName: "유격", opName: "보존"));
            Assert.AreEqual("보존 ◎", PersonalityDisplay.FollowMarks(p, "Skirmish", "Preserve", ranged: false,
                moveName: "유격", opName: "보존"));
            Assert.AreEqual("ForcedMarch ◎", PersonalityDisplay.FollowMarks(p, "ForcedMarch", "AllIn", ranged: true),
                "no display name given → the enum name");
            Assert.AreEqual(string.Empty, PersonalityDisplay.FollowMarks(p, "Phalanx", "AllIn", ranged: true));
            Assert.AreEqual(string.Empty, PersonalityDisplay.FollowMarks(default, "Skirmish", "Preserve", ranged: true));

            // The team's fastest hero (ForcedMarch ratio 1): no ForcedMarch mark, the Op mark stays.
            Assert.AreEqual("일점사 △", PersonalityDisplay.FollowMarks(p, "ForcedMarch", "FocusFire", ranged: true,
                forcedMarchEffective: false, moveName: "강행군", opName: "일점사"));
        }

        [Test]
        public void HeaderAndLines_UseTierNameCountAndTacticNames()
        {
            FakeGameData data = Data();
            var genetic = new HeroGeneticInfo { ExpressedPersonality = 2 };
            genetic.PersonalityPool.AddAllele(2, 4);
            HeroPersonality p = HeroPersonality.Of(data, genetic);

            Assert.AreEqual("비겁 (뚜렷함 · 인자 4개)", PersonalityDisplay.Header("비겁", p, withCount: true));
            Assert.AreEqual("비겁 (뚜렷함)", PersonalityDisplay.Header("비겁", p, withCount: false));
            (string boost, string reduced) = PersonalityDisplay.FollowLines(data, p, ranged: true);
            Assert.AreEqual("잘 따름: 강행군·유격·보존", boost);
            Assert.AreEqual("덜 따름: 일점사", reduced);

            // melee: Skirmish leaves the lines, ForcedMarch stays (team-independent)
            (string meleeBoost, _) = PersonalityDisplay.FollowLines(data, p, ranged: false);
            Assert.AreEqual("잘 따름: 강행군·보존", meleeBoost);
        }

        [Test]
        public void FollowLines_Balanced_AreEmpty()
        {
            FakeGameData data = Data();
            data.Add(new PersonalityAlleleData { Id = 5, AlleleName = "균형", Dominance = "Recessive", Description = "무난" });
            var genetic = new HeroGeneticInfo { ExpressedPersonality = 5 };
            genetic.PersonalityPool.AddAllele(5, 2);

            (string boost, string reduced) = PersonalityDisplay.FollowLines(data, HeroPersonality.Of(data, genetic), ranged: true);

            Assert.AreEqual(string.Empty, boost);
            Assert.AreEqual(string.Empty, reduced);
        }

        // ── Formation ────────────────────────────────────────────────────

        private void BuildFormation(FakeGameData data, params (string id, int charId)[] ids)
        {
            HeroCollection heroes = MetaUiTestSupport.Collection(ids);
            _savePath = MetaUiTestSupport.TempSavePath("personality_display");
            var save = new SaveService(_savePath);
            save.Load();
            var presets = new DeckPresetService(data, save);
            var preset = new DeckPresetData { InUse = true };
            for (int i = 0; i < ids.Length; i++)
            {
                preset.Heroes.Add(LineupDefaults.CreateDefault(data, heroes.Get(ids[i].id), -300f, 200f * i));
            }
            presets.Save(0, preset);
            presets.SetLastUsed(0);

            LogAssert.Expect(LogType.Warning, new Regex("no FormationStage"));
            _formation = new FormationScreen(new FormationScreenArgs
            {
                Mode = FormationMode.DeckEdit,
                Tree = Load(ScreensPath + "Formation.uxml"),
                LineupItemTree = Load(ComponentsPath + "LineupListItem.uxml"),
                TacticRowTree = Load(ComponentsPath + "TacticSlotRow.uxml"),
                Data = data,
                Heroes = heroes,
                Presets = presets,
            });
        }

        // Personality 2 has SpeedMul 1.08: w1 = 90 × 1.08 = 97.2, a1 = 100 × 1.08 = 108 (the team's fastest).
        [Test]
        public void Formation_ForcedMarch_HiddenForTheFastest_TieAndLineupChange()
        {
            BuildFormation(Data(), ("w1", MetaUiTestSupport.WarriorCharId), ("a1", MetaUiTestSupport.ArcherCharId));
            Choose(move: true, index: 0); // 강행군
            Choose(move: false, index: 0); // 일점사
            Assert.AreEqual("강행군 ◎ · 일점사 △", _formation.FollowMarkText("w1"), "slower hero still marked");
            Assert.AreEqual("일점사 △", _formation.FollowMarkText("a1"), "fastest: ForcedMarch ratio 1 → no mark");

            _formation.SelectHero("a1");
            _formation.OnRemoveClicked(); // lineup change: w1 is now the fastest
            Assert.AreEqual("일점사 △", _formation.FollowMarkText("w1"));
        }

        [Test]
        public void Formation_ForcedMarch_TieCountsAsFastest()
        {
            BuildFormation(Data(), ("w1", MetaUiTestSupport.WarriorCharId), ("w2", MetaUiTestSupport.WarriorCharId));
            Choose(move: true, index: 0);
            Choose(move: false, index: 0);
            Assert.AreEqual("일점사 △", _formation.FollowMarkText("w1"));
            Assert.AreEqual("일점사 △", _formation.FollowMarkText("w2"));
        }

        [Test]
        public void Formation_MarksLineupHeroes_AndRefreshesOnTacticChange()
        {
            BuildFormation(Data(), ("w1", MetaUiTestSupport.WarriorCharId), ("a1", MetaUiTestSupport.ArcherCharId));

            Choose(move: true, index: 1); // 유격
            Choose(move: false, index: 1); // 보존
            Assert.AreEqual("보존 ◎", _formation.FollowMarkText("w1"), "melee: Skirmish is never marked");
            Assert.AreEqual("유격 ◎ · 보존 ◎", _formation.FollowMarkText("a1"));

            Choose(move: true, index: 2); // 방진 (normal)
            Assert.AreEqual("보존 ◎", _formation.FollowMarkText("a1"));
        }

        private void Choose(bool move, int index)
        {
            var labels = move ? _formation.MoveTacticLabels : _formation.OpTacticLabels;
            _formation.ApplyTacticChoice(move, labels[index]);
        }

        // ── Hero detail / results ────────────────────────────────────────

        [Test]
        public void HeroDetail_ShowsPersonality_AndAppliedStats()
        {
            FakeGameData data = Data();
            HeroCollection heroes = MetaUiTestSupport.Collection(("war", MetaUiTestSupport.WarriorCharId));
            using var s = new HeroDetailScreen(Load(ScreensPath + "HeroDetail.uxml"), data, heroes, "war", null);

            Assert.AreEqual("비겁 (옅음 · 인자 2개)", s.Root.Q<Label>("expressed-personality").text);
            Assert.AreEqual("제 몸부터 챙긴다", s.Root.Q<Label>("personality-desc").text);
            Assert.AreEqual("잘 따름: 강행군·보존", s.Root.Q<Label>("personality-boost").text, "melee: no Skirmish");
            Assert.AreEqual("덜 따름: 일점사", s.Root.Q<Label>("personality-reduced").text);

            VisualElement list = s.Root.Q("stats-list");
            Assert.AreEqual("500", ((Label)list[0][1]).text);
            Assert.AreEqual("36.8", ((Label)list[1][1]).text);
            Assert.AreEqual("97.2", ((Label)list[3][1]).text);
            Assert.AreEqual(string.Empty, Delta(list[0]).text);
            Assert.AreEqual("−8%", Delta(list[1]).text);
            Assert.IsTrue(Delta(list[1]).ClassListContains("stat-delta--down"));
            Assert.AreEqual("+8%", Delta(list[3]).text);
            Assert.IsTrue(Delta(list[3]).ClassListContains("stat-delta--up"));
            // bar maximum = table max (HP 500) × largest multiplier (1.08)
            Assert.AreEqual(100f / 1.08f, list[0].Q(className: "stat-fill").style.width.value.value, 0.01f);
        }

        [Test]
        public void AppliedStats_EqualTheSimStats()
        {
            FakeGameData data = Data();
            CharacterData ch = data.GetById<CharacterData>(MetaUiTestSupport.WarriorCharId);
            PersonalityProfile profile = PersonalityCatalog.Build(data).CreateProfile(2, 2, "h");
            CombatStats sim = CombatantFactory.ApplyPersonalityStats(CombatantFactory.BuildStats(ch, null, 1f), profile);
            var list = new VisualElement();

            HeroDetailSections.BuildAppliedStats(list, ch, data, PersonalityDisplay.RowOrNull(data, 2));

            var culture = System.Globalization.CultureInfo.InvariantCulture;
            Assert.AreEqual(sim.MaxHp.ToString("0.#", culture), ((Label)list[0][1]).text);
            Assert.AreEqual(sim.Attack.ToString("0.#", culture), ((Label)list[1][1]).text);
            Assert.AreEqual(sim.Defense.ToString("0.#", culture), ((Label)list[2][1]).text);
            Assert.AreEqual(sim.MoveSpeed.ToString("0.#", culture), ((Label)list[3][1]).text);
        }

        [Test]
        public void ResultScreens_ShowTierAndFollowLines()
        {
            FakeGameData data = Data();
            HeroCollection heroes = MetaUiTestSupport.Collection(("war", MetaUiTestSupport.WarriorCharId));

            using var recruit = new RecruitResultScreen(new RecruitResultArgs
            {
                Tree = Load(ScreensPath + "RecruitResult.uxml"),
                Hero = new AcquiredHero("war", MetaUiTestSupport.WarriorCharId, HeroGrade.N, true),
                Data = data,
                Heroes = heroes,
            });
            using var breeding = new BreedingResultScreen(new BreedingResultArgs
            {
                Tree = Load(ScreensPath + "BreedingResult.uxml"),
                Data = data,
                Heroes = heroes,
                HeroId = "war",
            });

            Assert.AreEqual("비겁 (옅음)", recruit.Root.Q<Label>("expressed-personality").text);
            Assert.AreEqual("잘 따름: 강행군·보존", recruit.Root.Q<Label>("personality-boost").text, "melee: no Skirmish");
            Assert.AreEqual("덜 따름: 일점사", recruit.Root.Q<Label>("personality-reduced").text);
            Assert.AreEqual("비겁 (옅음)", breeding.Root.Q<Label>("child-personality").text);
            Assert.AreEqual("잘 따름: 강행군·보존", breeding.Root.Q<Label>("child-personality-boost").text);
            Assert.AreEqual("덜 따름: 일점사", breeding.Root.Q<Label>("child-personality-reduced").text);

            // result stat bars carry the personality (attack 40 × 0.92, speed 90 × 1.08), with the marks
            foreach (VisualElement list in new[] { recruit.Root.Q("stats-list"), breeding.Root.Q("stats-list") })
            {
                Assert.AreEqual("36.8", ((Label)list[1][1]).text);
                Assert.AreEqual("97.2", ((Label)list[3][1]).text);
                Assert.AreEqual("−8%", Delta(list[1]).text);
                Assert.AreEqual("+8%", Delta(list[3]).text);
            }
        }

        [Test]
        public void ResultScreens_BalancedHidesBothLines_MissingHeroHidesLines()
        {
            FakeGameData data = Data();
            data.Add(new PersonalityAlleleData { Id = 5, AlleleName = "균형", Dominance = "Recessive", Description = "무난" });
            HeroCollection heroes = MetaUiTestSupport.Collection(("war", MetaUiTestSupport.WarriorCharId));
            HeroInfo hero = heroes.Get("war");
            hero.Genetic.ExpressedPersonality = 5;
            hero.Genetic.PersonalityPool.AddAllele(5, 2);

            using var recruit = new RecruitResultScreen(new RecruitResultArgs
            {
                Tree = Load(ScreensPath + "RecruitResult.uxml"),
                Hero = new AcquiredHero("war", MetaUiTestSupport.WarriorCharId, HeroGrade.N, true),
                Data = data,
                Heroes = heroes,
            });
            Assert.AreEqual(DisplayStyle.None, recruit.Root.Q("personality-boost").style.display.value);
            Assert.AreEqual(DisplayStyle.None, recruit.Root.Q("personality-reduced").style.display.value);

            LogAssert.Expect(LogType.Warning, new Regex("not found"));
            using var missing = new HeroDetailScreen(Load(ScreensPath + "HeroDetail.uxml"), data, heroes, "ghost", null);
            Assert.AreEqual(DisplayStyle.None, missing.Root.Q("personality-desc").style.display.value);
            Assert.AreEqual(DisplayStyle.None, missing.Root.Q("personality-boost").style.display.value);
        }

        private static Label Delta(VisualElement row) => row.Q<Label>(className: HeroDetailSections.StatDeltaClass);
    }
}
