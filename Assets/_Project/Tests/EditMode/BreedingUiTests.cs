using System;
using System.Collections.Generic;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Meta;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// acquisition A4 UI logic that needs no panel / UXML asset: inheritance-tag rule, parent-name fallback,
    /// remembered parent selection, start-button blocker order (BreedingUiRules), collection pick-mode rules
    /// (CollectionPickRules + card grey state), the shared stat-bar builder (HeroDetailSections) and the
    /// name-contract behavior of TimedSlotRowView with optional elements missing.
    /// </summary>
    public class BreedingUiTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private readonly List<string> _paths = new();

        [TearDown]
        public void TearDown()
        {
            foreach (string path in _paths)
            {
                if (File.Exists(path)) File.Delete(path);
            }
            _paths.Clear();
        }

        private static FakeGameData Data()
        {
            var data = new FakeGameData();
            data.Add(new CharacterData { Id = 1, DisplayName = "그라르", ClassId = "Warrior", Grade = "SSR", BaseHP = 500, BaseAttack = 50, BaseDefense = 20, BaseSpeed = 90 });
            data.Add(new CharacterData { Id = 2, DisplayName = "리나", ClassId = "Archer", Grade = "SR", BaseHP = 250, BaseAttack = 25, BaseDefense = 10, BaseSpeed = 100 });
            data.Add(new EssenceTypeData { Id = 1, Key = "General", DisplayName = "혈통 에센스" });
            data.Add(new HeroClassData { ClassId = "Warrior", DisplayName = "전사", BaseAttackRange = 2f, BaseEvadeChance = 0f, BaseCritChance = 5f, BaseCritMultiplier = 1.5f });
            data.Add(new PersonalityAlleleData { Id = 4, AlleleName = "용감", Dominance = "Dominant" });
            data.Add(new SkillBasicAlleleData { Id = 5, AlleleName = "강타", Dominance = "Dominant" });
            return data;
        }

        // ── Inheritance tag source ───────────────────────────────────────

        [Test]
        public void SourceOf_ParentPoolAndBoth()
        {
            Assert.AreEqual(InheritSource.Parent1, BreedingUiRules.SourceOf(4, 4, 7));
            Assert.AreEqual(InheritSource.Parent2, BreedingUiRules.SourceOf(4, 7, 4));
            Assert.AreEqual(InheritSource.Both, BreedingUiRules.SourceOf(4, 4, 4));
            Assert.AreEqual(InheritSource.Pool, BreedingUiRules.SourceOf(4, 1, 2), "neither parent expressed it");
            Assert.AreEqual(InheritSource.Pool, BreedingUiRules.SourceOf(0, 0, 0), "id 0 (unset) never matches");
        }

        [Test]
        public void SourceText_HasACaptionForEverySource()
        {
            Assert.AreEqual("부모1", BreedingUiRules.SourceText(InheritSource.Parent1));
            Assert.AreEqual("부모2", BreedingUiRules.SourceText(InheritSource.Parent2));
            Assert.AreEqual("부모1·2", BreedingUiRules.SourceText(InheritSource.Both));
            Assert.AreEqual("풀에서 발현", BreedingUiRules.SourceText(InheritSource.Pool));
        }

        // ── Parent name fallback ─────────────────────────────────────────

        [Test]
        public void ParentName_LiveHero_ThenSnapshot_ThenQuestionMark()
        {
            FakeGameData data = Data();
            var named = new HeroInfo { HeroId = "n", DisplayName = "별명", Genetic = new HeroGeneticInfo { CharacterId = 1 } };
            var plain = new HeroInfo { HeroId = "p", Genetic = new HeroGeneticInfo { CharacterId = 2 } };
            var snapshot = new ParentSnapshot { CharacterId = 1 };

            Assert.AreEqual("별명", BreedingUiRules.ParentName(named, null, data), "hero DisplayName first");
            Assert.AreEqual("리나", BreedingUiRules.ParentName(plain, null, data), "then the CharacterTable name");
            Assert.AreEqual("그라르", BreedingUiRules.ParentName(null, snapshot, data), "hero gone → snapshot character");
            Assert.AreEqual("?", BreedingUiRules.ParentName(null, null, data), "hero gone, no snapshot");
            Assert.AreEqual("?", BreedingUiRules.ParentName(null, new ParentSnapshot(), data), "empty snapshot");
            Assert.AreEqual("?", BreedingUiRules.ParentName(null, new ParentSnapshot { CharacterId = 99 }, data), "unknown character");
        }

        [Test]
        public void CostText_And_ParentsSubText()
        {
            FakeGameData data = Data();
            string essence = BreedingUiRules.EssenceName(data, "General");

            Assert.AreEqual("혈통 에센스", essence);
            Assert.AreEqual("Gold 1,000 · 혈통 에센스 3", BreedingUiRules.CostText(new BreedingCostView(1000, "General", 3), essence));
            Assert.AreEqual("Rare", BreedingUiRules.EssenceName(data, "Rare"), "unknown key → the key itself");
            Assert.AreEqual("A\nB", BreedingUiRules.ParentsSubText("A", "B"));
        }

        // ── Remembered selection (Q-A4-2) ────────────────────────────────

        [Test]
        public void ParentSelection_SetClear_AndDropMissingKeepsIneligibleHeroes()
        {
            string path = MetaUiTestSupport.TempSavePath("breeding_ui");
            _paths.Add(path);
            var heroes = new HeroCollection(new SaveService(path));
            heroes.Add(MetaUiTestSupport.MakeHero("kept", 1));

            var selection = new BreedingParentSelection();
            selection.Set(1, "kept");
            selection.Set(2, "gone");
            Assert.AreEqual("kept", selection.Get(1));
            Assert.AreEqual("gone", selection.Get(2));

            selection.DropMissing(heroes);
            Assert.AreEqual("kept", selection.Parent1Id, "an existing hero is kept (eligibility is shown, not enforced here)");
            Assert.IsNull(selection.Parent2Id, "a hero that no longer exists is dropped");

            selection.Clear();
            Assert.IsNull(selection.Parent1Id);
            Assert.IsNull(selection.Parent2Id);
        }

        // ── Start blocker order ──────────────────────────────────────────

        private sealed class FakeBreeding : IBreedingSlots
        {
            public int Configured = 3;
            public Func<HeroInfo, ParentEligibility> Eligibility = _ => ParentEligibility.Ok;
            public int SlotCount => Configured;
            public int ConfiguredSlotCount => Configured;
            public BreedingCostView GetCost() => new BreedingCostView(1000, "General", 3);
            public BreedingSlotView GetSlot(int index) => default;
            public int FindEmptySlot() => 0;
            public ParentEligibility EvaluateParent(HeroInfo hero) => Eligibility(hero);
            public BreedStartOutcome Start(int slotIndex, string parent1Id, string parent2Id) => BreedStartOutcome.Fail(AcquisitionFailReason.DataError);
            public AcquireOutcome Claim(int slot) => default;
            public AcquireOutcome SkipAndClaim(int slot) => default;
        }

        private (HeroCollection heroes, PlayerWallet wallet) World(long gold, long essence)
        {
            string path = MetaUiTestSupport.TempSavePath("breeding_ui");
            _paths.Add(path);
            var save = new SaveService(path);
            save.Load();
            save.Data.Wallet.Initialized = true;
            save.Data.Wallet.Gold = gold;
            save.Data.Wallet.Essences.Add(new EssenceAmountData { Key = "General", Amount = essence });
            var wallet = new PlayerWallet(Data(), save);
            var heroes = new HeroCollection(save);
            heroes.Add(MetaUiTestSupport.MakeHero("a", 1));
            heroes.Add(MetaUiTestSupport.MakeHero("b", 2));
            return (heroes, wallet);
        }

        [Test]
        public void StartBlockText_FollowsTheServiceOrder()
        {
            var breeding = new FakeBreeding();
            (HeroCollection heroes, PlayerWallet wallet) = World(gold: 5000, essence: 10);

            Assert.AreEqual(AcquisitionText.Of(AcquisitionFailReason.InvalidSlot),
                BreedingUiRules.StartBlockText(breeding, wallet, heroes, 3, "a", "b"), "slot beyond the configured count");
            Assert.AreEqual(BreedingUiRules.NeedParentsText, BreedingUiRules.StartBlockText(breeding, wallet, heroes, 0, "a", null));
            Assert.AreEqual(BreedingUiRules.NeedParentsText, BreedingUiRules.StartBlockText(breeding, wallet, heroes, 0, "", "b"));
            Assert.AreEqual(AcquisitionText.Of(AcquisitionFailReason.InvalidParent),
                BreedingUiRules.StartBlockText(breeding, wallet, heroes, 0, "a", "missing"));
            Assert.AreEqual(AcquisitionText.Of(AcquisitionFailReason.SameParent),
                BreedingUiRules.StartBlockText(breeding, wallet, heroes, 0, "a", "a"));
            Assert.IsNull(BreedingUiRules.StartBlockText(breeding, wallet, heroes, 0, "a", "b"), "everything fine → startable");
        }

        [Test]
        public void StartBlockText_EligibilityNamesTheParent_BeforeResources()
        {
            var breeding = new FakeBreeding();
            (HeroCollection heroes, PlayerWallet poorWallet) = World(gold: 0, essence: 0);

            breeding.Eligibility = h => h.HeroId == "b" ? ParentEligibility.OnCooldown : ParentEligibility.Ok;
            Assert.AreEqual("부모 2: 쿨다운 중", BreedingUiRules.StartBlockText(breeding, poorWallet, heroes, 0, "a", "b"),
                "eligibility is reported before resources");

            breeding.Eligibility = h => h.HeroId == "a" ? ParentEligibility.GenerationLimit : ParentEligibility.OnCooldown;
            Assert.AreEqual("부모 1: 최종 세대", BreedingUiRules.StartBlockText(breeding, poorWallet, heroes, 0, "a", "b"), "parent 1 first");
        }

        [Test]
        public void StartBlockText_GoldBeforeEssence()
        {
            var breeding = new FakeBreeding();

            (HeroCollection heroes, PlayerWallet bothShort) = World(gold: 999, essence: 2);
            Assert.AreEqual(AcquisitionText.Of(AcquisitionFailReason.InsufficientGold),
                BreedingUiRules.StartBlockText(breeding, bothShort, heroes, 0, "a", "b"));

            (HeroCollection heroes2, PlayerWallet noEssence) = World(gold: 1000, essence: 2);
            Assert.AreEqual(AcquisitionText.Of(AcquisitionFailReason.InsufficientEssence),
                BreedingUiRules.StartBlockText(breeding, noEssence, heroes2, 0, "a", "b"));
        }

        // ── Collection pick mode ─────────────────────────────────────────

        private static HeroInfo H(string id) => MetaUiTestSupport.MakeHero(id, 1);

        [Test]
        public void PickExclude_RemovesTheOtherParent_BrowseModeIsUntouched()
        {
            var heroes = new List<HeroInfo> { H("a"), H("b"), H("c") };

            IReadOnlyList<HeroInfo> browse = CollectionPickRules.Exclude(heroes, null);
            Assert.AreSame(heroes, browse, "browse mode (pick == null) returns the list as is");

            IReadOnlyList<HeroInfo> picked = CollectionPickRules.Exclude(heroes, new CollectionPickArgs { ExcludeHeroId = "b" });
            CollectionAssert.AreEqual(new[] { "a", "c" }, new List<string> { picked[0].HeroId, picked[1].HeroId });
            Assert.AreEqual(2, picked.Count);

            Assert.AreEqual(3, CollectionPickRules.Exclude(heroes, new CollectionPickArgs()).Count, "no exclusion id → nothing removed");
            Assert.AreEqual(0, CollectionPickRules.Exclude(null, new CollectionPickArgs()).Count);
        }

        [Test]
        public void PickTap_SelectableCallsOnPickedOnce_GreyedAndUnknownAreIgnored()
        {
            var picked = new List<string>();
            var pick = new CollectionPickArgs
            {
                DisabledReason = hero => hero.HeroId == "cool" ? "쿨다운 중" : null,
                OnPicked = picked.Add,
            };

            Assert.IsTrue(CollectionPickRules.TryPick(pick, H("ok")));
            CollectionAssert.AreEqual(new[] { "ok" }, picked, "OnPicked exactly once with the hero id");

            Assert.IsFalse(CollectionPickRules.TryPick(pick, H("cool")), "greyed card is ignored");
            Assert.IsFalse(CollectionPickRules.TryPick(pick, null));
            Assert.IsFalse(CollectionPickRules.TryPick(null, H("ok")), "browse mode never picks");
            Assert.AreEqual(1, picked.Count);
        }

        [Test]
        public void PickReason_IsReevaluatedEveryTime_SoARecycledCardLosesItsGreyState()
        {
            bool cooling = true;
            var pick = new CollectionPickArgs { DisabledReason = _ => cooling ? "쿨다운 중" : null };
            HeroInfo hero = H("h");
            var card = new VisualElement();

            CollectionCardBinder.ApplyPickState(card, CollectionPickRules.ReasonOf(pick, hero));
            Assert.IsTrue(card.ClassListContains(CollectionCardBinder.PickDisabledClass));
            Label label = card.Q<Label>(CollectionCardBinder.PickReasonName);
            Assert.AreEqual("쿨다운 중", label.text);
            Assert.AreEqual(DisplayStyle.Flex, label.style.display.value);

            cooling = false; // the row is recycled for a selectable hero
            CollectionCardBinder.ApplyPickState(card, CollectionPickRules.ReasonOf(pick, hero));
            Assert.IsFalse(card.ClassListContains(CollectionCardBinder.PickDisabledClass));
            Assert.AreEqual(DisplayStyle.None, card.Q<Label>(CollectionCardBinder.PickReasonName).style.display.value);
            Assert.AreEqual(1, card.Query<Label>(CollectionCardBinder.PickReasonName).ToList().Count, "the label is reused, never duplicated");

            var untouched = new VisualElement();
            CollectionCardBinder.ApplyPickState(untouched, null);
            Assert.IsNull(untouched.Q<Label>(CollectionCardBinder.PickReasonName), "a selectable card never gets a label");
        }

        [Test]
        public void PickReason_UsesTheBreedingServiceEligibilityText()
        {
            var breeding = new FakeBreeding { Eligibility = h => h.HeroId == "old" ? ParentEligibility.GenerationLimit : ParentEligibility.Ok };
            var pick = new CollectionPickArgs { DisabledReason = h => AcquisitionText.Of(breeding.EvaluateParent(h)) };

            Assert.AreEqual("최종 세대", CollectionPickRules.ReasonOf(pick, H("old")));
            Assert.IsNull(CollectionPickRules.ReasonOf(pick, H("young")));
        }

        // ── Shared stat bars ─────────────────────────────────────────────

        [Test]
        public void BaseStatBars_FillIsValueOverMaxAcrossCharacterTable_WithAMinSliver()
        {
            FakeGameData data = Data();
            var list = new VisualElement();

            HeroDetailSections.BuildBaseStats(list, data.GetById<CharacterData>(2), data); // half of every max

            Assert.AreEqual(4, list.childCount);
            Assert.AreEqual("HP", ((Label)list[0][0]).text);
            Assert.AreEqual("250", ((Label)list[0][1]).text);
            Assert.AreEqual(50f, FillPercent(list[0]), 0.01f);
            Assert.AreEqual(50f, FillPercent(list[1]), 0.01f);
            Assert.AreEqual("속도", ((Label)list[3][0]).text);
            Assert.AreEqual(100f, FillPercent(list[3]), 0.01f, "speed 100 is the table max");
        }

        [Test]
        public void StatBars_MissingCharacterOrClass_ShowQuestionMarksWithoutBars()
        {
            FakeGameData data = Data();
            var baseList = new VisualElement();
            var classList = new VisualElement();

            HeroDetailSections.BuildBaseStats(baseList, null, data);
            HeroDetailSections.BuildClassStats(classList, null, data);

            Assert.AreEqual(4, baseList.childCount);
            Assert.AreEqual(4, classList.childCount);
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual("?", ((Label)baseList[i][1]).text);
                Assert.AreEqual(0, baseList[i].Q(className: "stat-bar").childCount, "no fill element");
                Assert.AreEqual("?", ((Label)classList[i][1]).text);
            }
        }

        [Test]
        public void ClassStatBars_RealZeroKeepsAnEmptyTrack_AndFormatsUnits()
        {
            FakeGameData data = Data();
            var list = new VisualElement();

            HeroDetailSections.BuildClassStats(list, data.GetByKey<HeroClassData>("Warrior"), data);

            Assert.AreEqual("회피", ((Label)list[1][0]).text);
            Assert.AreEqual("0%", ((Label)list[1][1]).text);
            Assert.AreEqual(0f, FillPercent(list[1]), 0.01f, "0 stays 0 (no min sliver for class modifiers)");
            Assert.AreEqual("x1.5", ((Label)list[3][1]).text, "invariant formatting, 'x' prefix");
            Assert.AreEqual(100f, FillPercent(list[3]), 0.01f);
        }

        private static float FillPercent(VisualElement row)
        {
            VisualElement fill = row.Q(className: "stat-fill");
            return fill == null ? 0f : fill.style.width.value.value;
        }

        [Test]
        public void AlleleNameLookup_ReturnsNullWhenMissing()
        {
            FakeGameData data = Data();

            Assert.AreEqual("용감", HeroDetailSections.PersonalityNameOrNull(data, 4));
            Assert.AreEqual("강타", HeroDetailSections.SkillNameOrNull(data, 5));
            Assert.IsNull(HeroDetailSections.PersonalityNameOrNull(data, 99));
            Assert.IsNull(HeroDetailSections.SkillNameOrNull(null, 5));
        }

        // ── TimedSlotRowView name contract ───────────────────────────────

        // Only the four REQUIRED elements, inside an unnamed card (no "slot-row" name) wrapped like a TemplateContainer.
        private static VisualElement MinimalTemplate(out Label status, out Label time, out Button skip, out Button claim)
        {
            var wrapper = new VisualElement();
            var card = new VisualElement();
            status = new Label { name = "slot-status" };
            time = new Label { name = "slot-time" };
            skip = new Button { name = "btn-skip" };
            claim = new Button { name = "btn-claim" };
            card.Add(status);
            card.Add(time);
            card.Add(skip);
            card.Add(claim);
            wrapper.Add(card);
            return wrapper;
        }

        [Test]
        public void SlotView_OptionalElementsMissing_NoExceptions_StateClassesOnTheFirstChild()
        {
            VisualElement root = MinimalTemplate(out Label status, out Label time, out Button skip, out Button claim);
            VisualElement card = root[0];
            var view = new TimedSlotRowView(root, 0, "배양 중", "교배 시작 ▸", _ => { }, _ => { }, _ => { });

            Assert.IsTrue(card.ClassListContains(TimedSlotRowView.EmptyClass));
            Assert.AreEqual("교배 시작 ▸", status.text, "no slot-empty-action → the status label carries the action text");

            Assert.DoesNotThrow(() => view.Bind(new TimedSlotDisplay(SlotState.Running, TimeSpan.FromSeconds(3661), 20, true, "A\nB")));
            Assert.IsTrue(card.ClassListContains(TimedSlotRowView.RunningClass));
            Assert.IsFalse(card.ClassListContains(TimedSlotRowView.EmptyClass));
            Assert.AreEqual("01:01:01", time.text);
            Assert.AreEqual("● 배양 중", status.text);
            Assert.IsTrue(skip.enabledSelf);

            Assert.DoesNotThrow(() => view.Bind(new TimedSlotDisplay(SlotState.Ready, TimeSpan.Zero, 0, false, "A\nB")));
            Assert.IsTrue(card.ClassListContains(TimedSlotRowView.ReadyClass));
            Assert.AreEqual(TimedSlotRowView.ReadyText, status.text);
            Assert.AreEqual(DisplayStyle.Flex, claim.style.display.value);

            Assert.DoesNotThrow(() => view.Bind(new TimedSlotDisplay(SlotState.Empty, TimeSpan.Zero, 0, false)));
            Assert.IsTrue(card.ClassListContains(TimedSlotRowView.EmptyClass));
            view.Dispose();
        }

        [Test]
        public void SlotView_SubTextAllowsLineBreaks_AndEmptyActionLabelTakesOverWhenPresent()
        {
            VisualElement root = MinimalTemplate(out Label status, out _, out _, out _);
            VisualElement card = root[0];
            var sub = new Label { name = "slot-sub" };
            var emptyAction = new Label { name = "slot-empty-action" };
            card.Add(sub);
            card.Add(emptyAction);
            var view = new TimedSlotRowView(root, 0, "배양 중", "교배 시작 ▸", _ => { }, _ => { }, _ => { });

            Assert.AreEqual("교배 시작 ▸", emptyAction.text);
            Assert.AreEqual(DisplayStyle.None, status.style.display.value, "status hidden while the dedicated action label shows");

            view.Bind(new TimedSlotDisplay(SlotState.Running, TimeSpan.FromSeconds(60), 10, true, "그라르\n리나"));
            Assert.AreEqual("그라르\n리나", sub.text);
            Assert.AreEqual(DisplayStyle.Flex, sub.style.display.value);
            Assert.AreEqual(DisplayStyle.None, emptyAction.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, status.style.display.value);
            view.Dispose();
        }

        [Test]
        public void SlotView_ReadyLabelIsOwnerSupplied_DefaultsToWanryo()
        {
            VisualElement custom = MinimalTemplate(out Label customStatus, out _, out _, out _);
            var customView = new TimedSlotRowView(custom, 0, "배양 중", "교배 시작 ▸", _ => { }, _ => { }, _ => { }, "배양 완료");
            customView.Bind(new TimedSlotDisplay(SlotState.Ready, TimeSpan.Zero, 0, false));
            Assert.AreEqual("배양 완료", customStatus.text);

            VisualElement plain = MinimalTemplate(out Label plainStatus, out _, out _, out _);
            var plainView = new TimedSlotRowView(plain, 0, "배양 중", "교배 시작 ▸", _ => { }, _ => { }, _ => { });
            plainView.Bind(new TimedSlotDisplay(SlotState.Ready, TimeSpan.Zero, 0, false));
            Assert.AreEqual(TimedSlotRowView.ReadyText, plainStatus.text);
        }

        [Test]
        public void SlotDisplay_FromBreedingView_CopiesTheServiceFields()
        {
            var view = new BreedingSlotView(SlotState.Running, TimeSpan.FromMinutes(5), 10, "a", "b");

            TimedSlotDisplay display = TimedSlotDisplay.From(view, canAffordSkip: true, subText: "x");

            Assert.AreEqual(SlotState.Running, display.State);
            Assert.AreEqual(TimeSpan.FromMinutes(5), display.Remaining);
            Assert.AreEqual(10, display.SkipGemCost);
            Assert.IsTrue(display.CanAffordSkip);
            Assert.AreEqual("x", display.SubText);
        }
    }
}
