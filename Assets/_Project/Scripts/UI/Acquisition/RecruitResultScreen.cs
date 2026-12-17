using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>Everything RecruitResultScreen needs (args bag precedent: BreedingResultArgs).</summary>
    public sealed class RecruitResultArgs
    {
        public VisualTreeAsset Tree;        // RecruitResult.uxml
        public AcquiredHero Hero;           // Claim / SkipAndClaim result
        public string TagsText;             // "전사 · 냉정함" / "태그 없음" (RecruitScreen computes it from the slot before claiming)
        public IGameDataProvider Data;
        public IHeroCollection Heroes;      // HeroId → HeroInfo (Genetic, Level)
        public Action Close;                // pop (확인 / 배경 / Esc)
    }

    /// <summary>
    /// Recruit result overlay (acquisition spec §10.4a): a one-hero reveal. Left = art / grade frame / badges /
    /// name / recruit tags; right = base + class stats and genes (shared HeroDetailSections, incl. BuildPool).
    /// Display only, built once in the ctor. Opening it is not a detail open, so the hero keeps its NEW badge.
    /// Missing hero / data shows "?" with a single warning per kind, never throws. No subscriptions besides the
    /// click / backdrop callbacks (base helpers, ctor ↔ Dispose). Close paths: confirm button, backdrop click that
    /// starts AND ends on the backdrop, Esc (UiRoot.HandleBack pops the top screen) — all end in the same pop.
    /// </summary>
    public sealed class RecruitResultScreen : ScreenController
    {
        private const string Unknown = HeroDetailSections.Unknown;
        private const string NoTagsText = "태그 없음";
        private const string TagsPrefix = "모집 태그: ";

        private readonly RecruitResultArgs _args;
        private readonly VisualElement _backdrop;
        private readonly HashSet<string> _warned = new();
        private bool _pressStartedOnBackdrop;

        public RecruitResultScreen(RecruitResultArgs args)
            : base(args?.Tree)
        {
            _args = args ?? new RecruitResultArgs();

            RegisterClick(Require<Button>("btn-confirm"), OnConfirmClicked);
            _backdrop = Require<VisualElement>("backdrop");
            RegisterCallback<PointerDownEvent>(_backdrop, OnBackdropPointerDown);
            RegisterCallback<ClickEvent>(_backdrop, OnBackdropClicked);

            SetDisplay(Require<VisualElement>("result-new"), _args.Hero.IsNew);
            SetText("rr-tags", TagsPrefix + (string.IsNullOrEmpty(_args.TagsText) ? NoTagsText : _args.TagsText));

            HeroInfo hero = _args.Heroes?.Get(_args.Hero.HeroId);
            if (hero == null)
            {
                WarnOnce("hero", $"RecruitResultScreen: hero '{_args.Hero.HeroId}' not found.");
                SetText("rr-name", Unknown);
                SetText("rr-class", Unknown);
                SetText("rr-grade", Unknown);
                SetText("rr-gen", Unknown);
                SetText("rr-level", Unknown);
                SetText("expressed-personality", Unknown);
                SetText("expressed-skill", Unknown);
                HeroDetailSections.BuildBaseStats(Root.Q("stats-list"), null, _args.Data);
                HeroDetailSections.BuildClassStats(Root.Q("class-stats-list"), null, _args.Data);
                PersonalityDisplay.SetLine(Root.Q<Label>("personality-boost"), null);
                PersonalityDisplay.SetLine(Root.Q<Label>("personality-reduced"), null);
                return;
            }

            CharacterData character = _args.Data?.GetById<CharacterData>(hero.Genetic.CharacterId);
            if (character == null)
            {
                WarnOnce("character", $"RecruitResultScreen: character {hero.Genetic.CharacterId} not found (hero '{hero.HeroId}').");
            }
            string classId = character?.ClassId;
            HeroClassData cls = string.IsNullOrEmpty(classId) ? null : _args.Data?.GetByKey<HeroClassData>(classId);
            if (cls == null)
            {
                WarnOnce("class", $"RecruitResultScreen: class '{classId}' not found (hero '{hero.HeroId}').");
            }

            BuildReveal(hero, character, cls, classId);
            HeroPersonality personality = HeroPersonality.Of(_args.Data, hero.Genetic);
            // hero-roster §12.4: result stat bars carry the personality, same as the hero detail.
            HeroDetailSections.BuildAppliedStats(Root.Q("stats-list"), character, _args.Data, personality.Row);
            HeroDetailSections.BuildClassStats(Root.Q("class-stats-list"), cls, _args.Data);
            BuildGenetics(hero.Genetic);
            BuildPersonality(hero.Genetic, personality, PersonalityDisplay.IsRanged(_args.Data, character));
        }

        // hero-roster §12.4: "name (tier)" + the two follow lines.
        private void BuildPersonality(HeroGeneticInfo genetic, in HeroPersonality personality, bool ranged)
        {
            SetText("expressed-personality",
                PersonalityDisplay.Header(PersonalityName(genetic.ExpressedPersonality), personality, withCount: false));
            (string boost, string reduced) = PersonalityDisplay.FollowLines(_args.Data, personality, ranged);
            PersonalityDisplay.SetLine(Root.Q<Label>("personality-boost"), boost);
            PersonalityDisplay.SetLine(Root.Q<Label>("personality-reduced"), reduced);
        }

        // ── Sections ─────────────────────────────────────────────────────

        private void BuildReveal(HeroInfo hero, CharacterData character, HeroClassData cls, string classId)
        {
            string name = !string.IsNullOrEmpty(hero.DisplayName) ? hero.DisplayName : character?.DisplayName;
            SetText("rr-name", string.IsNullOrEmpty(name) ? Unknown : name);
            SetText("rr-gen", "G" + hero.Genetic.Generation);
            SetText("rr-level", "Lv." + hero.Level);

            string grade = character?.Grade;
            string gradeCss = UiStyleClasses.GradeClass(grade);
            string classCss = UiStyleClasses.ClassClass(classId);

            Label gradeLabel = Root.Q<Label>("rr-grade");
            if (gradeLabel != null)
            {
                gradeLabel.text = string.IsNullOrEmpty(grade) ? Unknown : grade.ToUpperInvariant();
                UiStyleClasses.SetExclusive(gradeLabel, UiStyleClasses.AllGradeClasses, gradeCss);
            }

            Label classLabel = Root.Q<Label>("rr-class");
            if (classLabel != null)
            {
                classLabel.text = cls != null && !string.IsNullOrEmpty(cls.DisplayName) ? cls.DisplayName
                    : string.IsNullOrEmpty(classId) ? Unknown : classId;
                UiStyleClasses.SetExclusive(classLabel, UiStyleClasses.AllClassClasses, classCss);
            }

            // Two elements because class and grade tints both drive background-color (spec §10.4a).
            UiStyleClasses.SetExclusive(Root.Q("rr-art"), UiStyleClasses.AllClassClasses, classCss);
            UiStyleClasses.SetExclusive(Root.Q("rr-frame"), UiStyleClasses.AllGradeClasses, gradeCss);
        }

        private void BuildGenetics(HeroGeneticInfo genetic)
        {
            SetText("expressed-skill", SkillName(genetic.ExpressedBasicSkill));
            HeroDetailSections.BuildPool(Root.Q("pool-personality"), genetic.PersonalityPool, PersonalityName);
            HeroDetailSections.BuildPool(Root.Q("pool-skill"), genetic.BasicSkillPool, SkillName);
        }

        private string PersonalityName(int id)
        {
            string name = HeroDetailSections.PersonalityNameOrNull(_args.Data, id);
            if (name != null) return name;
            WarnOnce("personality", $"RecruitResultScreen: personality allele {id} not found.");
            return Unknown;
        }

        private string SkillName(int id)
        {
            string name = HeroDetailSections.SkillNameOrNull(_args.Data, id);
            if (name != null) return name;
            WarnOnce("skill", $"RecruitResultScreen: basic-skill allele {id} not found.");
            return Unknown;
        }

        // ── Helpers ──────────────────────────────────────────────────────

        private void SetText(string elementName, string text)
        {
            Label label = Root.Q<Label>(elementName);
            if (label != null) label.text = text;
        }

        private static void SetDisplay(VisualElement element, bool visible)
        {
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void WarnOnce(string kind, string message)
        {
            if (_warned.Add(kind)) Log.Warn(message);
        }

        private void OnConfirmClicked() => _args.Close?.Invoke();

        // Only a click that both STARTS and ends on the dim backdrop closes (same rule as HeroDetailScreen).
        private void OnBackdropPointerDown(PointerDownEvent evt) => _pressStartedOnBackdrop = evt.target == _backdrop;

        private void OnBackdropClicked(ClickEvent evt)
        {
            bool close = _pressStartedOnBackdrop && evt.target == _backdrop;
            _pressStartedOnBackdrop = false;
            if (close) _args.Close?.Invoke();
        }
    }
}
