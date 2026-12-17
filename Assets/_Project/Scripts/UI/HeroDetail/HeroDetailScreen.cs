using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Hero detail as an overlay dialog, display only (meta-ui spec 6.2, mockup 02,
    /// style-guide 10). Pushed with ScreenStack overlay:true; close = ✕ button,
    /// backdrop click, or Esc (UiRoot).
    /// Built once in the ctor from a snapshot of the hero. Missing data
    /// (unknown hero / character / class / allele) shows "?" and logs one
    /// warning per kind — it never throws. No event subscriptions besides the
    /// back button (via the base helper).
    /// </summary>
    public sealed class HeroDetailScreen : ScreenController
    {
        private const string Unknown = HeroDetailSections.Unknown;
        public const string SkillEnhancedClass = "skill-enhanced";

        private readonly IGameDataProvider _data;
        private readonly string _heroId;
        private readonly Action _requestBack;
        private readonly HashSet<string> _warned = new();
        private readonly VisualElement _backdrop;
        private bool _pressStartedOnBackdrop;

        public HeroDetailScreen(VisualTreeAsset tree, IGameDataProvider data, IHeroCollection heroes,
            string heroId, Action requestBack)
            : base(tree)
        {
            _data = data;
            _heroId = heroId;
            _requestBack = requestBack;

            RegisterClick(Require<Button>("btn-close"), OnBackClicked);
            _backdrop = Require<VisualElement>("backdrop");
            RegisterCallback<PointerDownEvent>(_backdrop, OnBackdropPointerDown);
            RegisterCallback<ClickEvent>(_backdrop, OnBackdropClicked);

            HeroInfo hero = heroes?.Get(heroId);
            if (hero == null)
            {
                WarnOnce("hero", $"HeroDetailScreen: hero '{heroId}' not found.");
                SetText("hd-name", Unknown);
                SetText("hd-class", Unknown);
                SetText("hd-gen", Unknown);
                SetText("hd-level", Unknown);
                SetText("hd-grade", Unknown);
                SetText("expressed-personality", Unknown);
                SetText("expressed-skill", Unknown);
                SetVisible("class-skill-block", false);
                HidePersonalityLines();
                ShowFirstGen(false); // unknown hero — don't claim "1세대 (부모 없음)"
                return;
            }

            CharacterData character = _data?.GetById<CharacterData>(hero.Genetic.CharacterId);
            if (character == null)
            {
                WarnOnce("character", $"HeroDetailScreen: character {hero.Genetic.CharacterId} not found (hero '{_heroId}').");
            }
            string classId = character?.ClassId;
            HeroClassData cls = string.IsNullOrEmpty(classId) ? null : _data?.GetByKey<HeroClassData>(classId);
            if (cls == null)
            {
                WarnOnce("class", $"HeroDetailScreen: class '{classId}' not found (hero '{_heroId}').");
            }

            BuildHeader(hero, character, cls, classId);
            HeroPersonality personality = HeroPersonality.Of(_data, hero.Genetic);
            BuildStats(character, cls, personality.Row);
            BuildGenetics(hero.Genetic);
            BuildPersonality(hero.Genetic, personality, PersonalityDisplay.IsRanged(_data, character));
            BuildSkills(hero.Genetic, cls);
            BuildLineage(hero.Genetic);
            // No role 3-axis section (user decision 2026-10-02, style-guide §10): roles belong to
            // a deck preset, not the hero — they are shown/edited only in the formation screen (S4).
        }

        // ── Sections ─────────────────────────────────────────────────────

        private void BuildHeader(HeroInfo hero, CharacterData character, HeroClassData cls, string classId)
        {
            string name = !string.IsNullOrEmpty(hero.DisplayName) ? hero.DisplayName : character?.DisplayName;
            SetText("hd-name", string.IsNullOrEmpty(name) ? Unknown : name);
            SetText("hd-gen", "G" + hero.Genetic.Generation);
            SetText("hd-level", "Lv." + hero.Level);

            Label gradeLabel = Root.Q<Label>("hd-grade");
            if (gradeLabel != null)
            {
                string grade = character?.Grade;
                gradeLabel.text = string.IsNullOrEmpty(grade) ? Unknown : grade.ToUpperInvariant();
                UiStyleClasses.SetExclusive(gradeLabel, UiStyleClasses.AllGradeClasses, UiStyleClasses.GradeClass(grade));
            }

            Label classLabel = Root.Q<Label>("hd-class");
            if (classLabel != null)
            {
                classLabel.text = cls != null && !string.IsNullOrEmpty(cls.DisplayName) ? cls.DisplayName
                    : string.IsNullOrEmpty(classId) ? Unknown : classId;
                UiStyleClasses.SetExclusive(classLabel, UiStyleClasses.AllClassClasses, UiStyleClasses.ClassClass(classId));
            }
        }

        private void BuildStats(CharacterData character, HeroClassData cls, PersonalityAlleleData personality)
        {
            VisualElement list = Require<VisualElement>("stats-list");
            if (list == null) return;

            // Stat-bar building lives in HeroDetailSections (shared with BreedingResultScreen, spec §10.8).
            // Stats with the personality applied (hero-roster §12.4), single-color bar.
            // (Tier colors parked: StatTiering is kept for the future stat-grade design.)
            HeroDetailSections.BuildAppliedStats(list, character, _data, personality);

            // Class modifiers (user decision 2026-10-02): same row layout, bar = value / max of that stat
            // across the class table — ready for when growth/equipment make these vary per hero.
            // Class list = every HeroClassTable row (S4-0: data-driven, replaced the hard-coded v1 id list).
            VisualElement classList = Require<VisualElement>("class-stats-list");
            if (classList == null) return;

            HeroDetailSections.BuildClassStats(classList, cls, _data);
        }

        // hero-roster §12.4: "name (tier · count)" + description + followed / less-followed tactics.
        private void BuildPersonality(HeroGeneticInfo genetic, in HeroPersonality personality, bool ranged)
        {
            SetText("expressed-personality",
                PersonalityDisplay.Header(PersonalityName(genetic.ExpressedPersonality), personality, withCount: true));
            (string boost, string reduced) = PersonalityDisplay.FollowLines(_data, personality, ranged);
            PersonalityDisplay.SetLine(Root.Q<Label>("personality-desc"), personality.Row?.Description);
            PersonalityDisplay.SetLine(Root.Q<Label>("personality-boost"), boost);
            PersonalityDisplay.SetLine(Root.Q<Label>("personality-reduced"), reduced);
        }

        // Unknown hero: the three personality lines must not stay as empty visible labels.
        private void HidePersonalityLines()
        {
            PersonalityDisplay.SetLine(Root.Q<Label>("personality-desc"), null);
            PersonalityDisplay.SetLine(Root.Q<Label>("personality-boost"), null);
            PersonalityDisplay.SetLine(Root.Q<Label>("personality-reduced"), null);
        }

        private void BuildGenetics(HeroGeneticInfo genetic)
        {
            HeroDetailSections.BuildPool(Root.Q("pool-personality"), genetic.PersonalityPool, PersonalityName);
            HeroDetailSections.BuildPool(Root.Q("pool-skill"), genetic.BasicSkillPool, SkillName);

            // deck-leader §8.4: third gene line + description, and the third pool in the same chip style.
            LeaderTraitData leaderTrait = HeroDetailSections.LeaderTraitOrNull(_data, genetic.ExpressedLeaderTrait);
            SetText("expressed-leader-trait", HeroDetailSections.LeaderTraitLine(leaderTrait?.DisplayName));
            SetText("leader-trait-desc",
                HeroDetailSections.LeaderDescriptionText(_data, genetic.ExpressedBasicSkill, leaderTrait?.Description) ?? string.Empty);
            HeroDetailSections.BuildPool(Root.Q("pool-leader"), genetic.LeaderTraitPool, LeaderTraitName);

            // No dominant/recessive tag (user decision 2026-10-02): dominance only matters when two pools
            // merge at breeding — that preview belongs to the breeding screen (9단계 / v2 교배 미리보기).
            SetText("pool-legend", "xN = 풀 보유 수");
        }

        // Two skill sections (skills spec §10): genetic (expressed basic skill, may be enhanced) on top, the class
        // skill (HeroClassData.ClassSkillId) below. The class section is hidden when the class has none.
        private void BuildSkills(HeroGeneticInfo genetic, HeroClassData cls)
        {
            int geneticId = genetic.ExpressedBasicSkill;
            SkillData geneticSkill = HeroDetailSections.SkillDataOrNull(_data, geneticId);
            SetText("expressed-skill", SkillName(geneticId));
            SetSkillTags("expressed-skill-tags", geneticSkill);
            SetText("skill-desc", geneticSkill?.Description ?? string.Empty);
            SetText("skill-cooldown", geneticSkill != null ? HeroDetailSections.SkillCooldownText(geneticSkill.Cooldown) : string.Empty);
            Label geneticName = Root.Q<Label>("expressed-skill");
            bool enhanced = HeroDetailSections.IsEnhancedSkill(_data, geneticId);
            geneticName?.EnableInClassList(SkillEnhancedClass, enhanced);
            SetText("skill-mutant-chip", BreedingUiRules.MutationText); // skills §10.2 — same word as the breeding result chip
            SetVisible("skill-mutant-chip", enhanced);

            int classId = cls != null ? cls.ClassSkillId : 0;
            SkillData classSkill = HeroDetailSections.SkillDataOrNull(_data, classId);
            SetVisible("class-skill-block", classSkill != null);
            if (classSkill == null) return;

            SetText("class-skill", HeroDetailSections.SkillNameOrNull(_data, classId) ?? Unknown);
            SetSkillTags("class-skill-tags", classSkill);
            SetText("class-skill-desc", classSkill.Description ?? string.Empty);
            SetText("class-skill-cooldown", HeroDetailSections.SkillCooldownText(classSkill.Cooldown));
        }

        // hero-roster §10.13 Q23 — "[타격·이동]" beside the skill name; hidden when the skill has no tag.
        private void SetSkillTags(string elementName, SkillData skill)
        {
            string tags = HeroDetailSections.SkillTagText(skill);
            SetText(elementName, tags);
            SetVisible(elementName, tags.Length > 0);
        }

        private void SetVisible(string elementName, bool visible)
        {
            VisualElement element = Root.Q(elementName);
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private string PersonalityName(int id)
        {
            string name = HeroDetailSections.PersonalityNameOrNull(_data, id);
            if (name != null) return name;
            WarnOnce("personality", $"HeroDetailScreen: personality allele {id} not found.");
            return Unknown;
        }

        private string LeaderTraitName(int id)
        {
            string name = HeroDetailSections.LeaderTraitOrNull(_data, id)?.DisplayName;
            if (!string.IsNullOrEmpty(name)) return name;
            WarnOnce("leader", $"HeroDetailScreen: leader trait {id} not found.");
            return Unknown;
        }

        private string SkillName(int id)
        {
            string name = HeroDetailSections.SkillNameOrNull(_data, id);
            if (name != null) return name;
            WarnOnce("skill", $"HeroDetailScreen: basic-skill allele {id} not found.");
            return Unknown;
        }

        private void BuildLineage(HeroGeneticInfo genetic)
        {
            bool firstGen = genetic.IsFirstGen();
            ShowFirstGen(firstGen);
            if (firstGen) return;

            SetText("parent1-text", ParentText(genetic.Parent1));
            SetText("parent2-text", ParentText(genetic.Parent2));
        }

        private void ShowFirstGen(bool firstGen)
        {
            VisualElement firstLabel = Root.Q("lineage-first-gen");
            VisualElement parents = Root.Q("parent-row");
            if (firstLabel != null) firstLabel.style.display = firstGen ? DisplayStyle.Flex : DisplayStyle.None;
            if (parents != null) parents.style.display = firstGen ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private string ParentText(ParentSnapshot parent)
        {
            if (parent == null || parent.IsEmpty()) return Unknown;

            CharacterData character = _data?.GetById<CharacterData>(parent.CharacterId);
            if (character == null) WarnOnce("parent", $"HeroDetailScreen: parent character {parent.CharacterId} not found.");
            string name = character != null && !string.IsNullOrEmpty(character.DisplayName) ? character.DisplayName : Unknown;

            string className = Unknown;
            if (character != null && !string.IsNullOrEmpty(character.ClassId))
            {
                HeroClassData cls = _data?.GetByKey<HeroClassData>(character.ClassId);
                className = cls != null && !string.IsNullOrEmpty(cls.DisplayName) ? cls.DisplayName : character.ClassId;
            }

            return $"{name} · {className}\nG{parent.Generation}\n성격 풀 {parent.PersonalityPoolSize} · 스킬 풀 {parent.BasicSkillPoolSize}";
        }

        // ── Helpers ──────────────────────────────────────────────────────

        private void SetText(string elementName, string text)
        {
            Label label = Root.Q<Label>(elementName);
            if (label != null) label.text = text;
        }

        private void WarnOnce(string kind, string message)
        {
            if (_warned.Add(kind)) Log.Warn(message);
        }

        private void OnBackClicked() => _requestBack?.Invoke();

        // Only a click that both STARTS and ends on the dim backdrop closes. A ClickEvent's target is the
        // common ancestor of down/up, so pressing inside the dialog (scrollbar drag, text) and releasing
        // over the dim would otherwise target the backdrop and close unexpectedly.
        private void OnBackdropPointerDown(PointerDownEvent evt) => _pressStartedOnBackdrop = evt.target == _backdrop;

        private void OnBackdropClicked(ClickEvent evt)
        {
            bool close = _pressStartedOnBackdrop && evt.target == _backdrop;
            _pressStartedOnBackdrop = false;
            if (close) _requestBack?.Invoke();
        }
    }
}
