using System;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>Everything BreedingResultScreen needs (args bag precedent: AcquireResultArgs).</summary>
    public sealed class BreedingResultArgs
    {
        public VisualTreeAsset Tree;          // BreedingResult.uxml
        public IGameDataProvider Data;
        public IHeroCollection Heroes;
        public string HeroId;                 // the claimed child
        public Action Close;                  // pop this overlay (확인 / backdrop)
        public Action<string> OpenDetail;     // "상세 보기" → LobbyEntry.OpenHeroDetail (the single NEW-clearing choke point)
    }

    /// <summary>
    /// Breeding result overlay (acquisition spec §10.8, mockup 07b): left 40% child reveal, right = summary line,
    /// a LARGE "부모 → 자식" lineage diagram (parent nodes from the child's ParentSnapshots, a highlighted child node
    /// and bracket lines), inheritance tags (which parent expressed the same allele, else "풀에서 발현") and the stat
    /// bars (shared HeroDetailSections). Display only; built once in the ctor from a snapshot of the child.
    ///
    /// Opening this screen is NOT a detail open, so the child keeps its NEW badge (spec §10.12); only
    /// "상세 보기" goes through <see cref="BreedingResultArgs.OpenDetail"/> which clears it.
    /// Missing data shows "?" and never throws. Bindings go through the base helpers (ctor ↔ Dispose).
    /// </summary>
    public sealed class BreedingResultScreen : ScreenController
    {
        private const string Unknown = BreedingUiRules.Unknown;

        private readonly BreedingResultArgs _args;
        private readonly VisualElement _backdrop;
        private bool _pressStartedOnBackdrop;

        public BreedingResultScreen(BreedingResultArgs args)
            : base(args?.Tree)
        {
            _args = args ?? new BreedingResultArgs();

            RegisterClick(Require<Button>("btn-confirm"), OnConfirmClicked);
            RegisterClick(Require<Button>("btn-detail"), OnDetailClicked);
            _backdrop = Require<VisualElement>("backdrop");
            RegisterCallback<PointerDownEvent>(_backdrop, OnBackdropPointerDown);
            RegisterCallback<ClickEvent>(_backdrop, OnBackdropClicked);

            HeroInfo child = _args.Heroes?.Get(_args.HeroId);
            if (child == null)
            {
                Log.Warn($"BreedingResultScreen: hero '{_args.HeroId}' not found.");
                SetText("child-name", Unknown);
                PersonalityDisplay.SetLine(Root.Q<Label>("child-personality"), null);
                PersonalityDisplay.SetLine(Root.Q<Label>("child-personality-boost"), null);
                PersonalityDisplay.SetLine(Root.Q<Label>("child-personality-reduced"), null);
                return;
            }

            HeroGeneticInfo genetic = child.Genetic;
            CharacterData character = _args.Data?.GetById<CharacterData>(genetic.CharacterId);
            string classId = character?.ClassId;
            string classCss = UiStyleClasses.ClassClass(classId);

            BuildReveal(child, character, classId, classCss);
            SetText("result-summary", $"인자 풀 {genetic.PersonalityPool.TotalCount() + genetic.BasicSkillPool.TotalCount()}개 · {genetic.Generation}세대");
            BuildLineage(child, character, classId, classCss);
            BuildInheritance(genetic);
            HeroPersonality personality = HeroPersonality.Of(_args.Data, genetic);
            BuildPersonality(genetic, personality, PersonalityDisplay.IsRanged(_args.Data, character));
            // hero-roster §12.4: result stat bars carry the personality, same as the hero detail.
            HeroDetailSections.BuildAppliedStats(Root.Q("stats-list"), character, _args.Data, personality.Row);
        }

        // hero-roster §12.4: "name (tier)" + the two follow lines.
        private void BuildPersonality(HeroGeneticInfo genetic, in HeroPersonality personality, bool ranged)
        {
            string name = HeroDetailSections.PersonalityNameOrNull(_args.Data, genetic.ExpressedPersonality) ?? Unknown;
            SetText("child-personality", PersonalityDisplay.Header(name, personality, withCount: false));
            (string boost, string reduced) = PersonalityDisplay.FollowLines(_args.Data, personality, ranged);
            PersonalityDisplay.SetLine(Root.Q<Label>("child-personality-boost"), boost);
            PersonalityDisplay.SetLine(Root.Q<Label>("child-personality-reduced"), reduced);
        }

        // ── Sections ─────────────────────────────────────────────────────

        private void BuildReveal(HeroInfo child, CharacterData character, string classId, string classCss)
        {
            string name = ChildName(child, character);
            SetText("child-name", name);
            SetText("child-gen", "G" + child.Genetic.Generation);

            Label grade = Root.Q<Label>("child-grade");
            if (grade != null)
            {
                string g = character?.Grade;
                grade.text = string.IsNullOrEmpty(g) ? Unknown : g.ToUpperInvariant();
                UiStyleClasses.SetExclusive(grade, UiStyleClasses.AllGradeClasses, UiStyleClasses.GradeClass(g));
            }

            Label classLabel = Root.Q<Label>("child-class");
            if (classLabel != null)
            {
                classLabel.text = ClassDisplayName(classId);
                UiStyleClasses.SetExclusive(classLabel, UiStyleClasses.AllClassClasses, classCss);
            }

            // v1 art = class-colored placeholder box (real art is v2).
            UiStyleClasses.SetExclusive(Root.Q("child-art"), UiStyleClasses.AllClassClasses, classCss);
        }

        private void BuildLineage(HeroInfo child, CharacterData character, string classId, string classCss)
        {
            HeroGeneticInfo genetic = child.Genetic;
            BindParentNode("p1", genetic.Parent1);
            BindParentNode("p2", genetic.Parent2);

            SetText("c-name", ChildName(child, character));
            SetText("c-meta", $"{ClassDisplayName(classId)} · G{genetic.Generation} · (신규)");
            UiStyleClasses.SetExclusive(Root.Q("c-band"), UiStyleClasses.AllClassClasses, classCss);
        }

        // Parent node from a frozen snapshot: name / class color / G / expressed personality + skill / pool sizes.
        private void BindParentNode(string prefix, ParentSnapshot snap)
        {
            if (snap == null || snap.IsEmpty())
            {
                SetText(prefix + "-name", Unknown);
                SetText(prefix + "-meta", string.Empty);
                SetText(prefix + "-genes", string.Empty);
                SetText(prefix + "-pools", string.Empty);
                return;
            }

            CharacterData character = _args.Data?.GetById<CharacterData>(snap.CharacterId);
            string classId = character?.ClassId;
            SetText(prefix + "-name", BreedingUiRules.CharacterName(_args.Data, snap.CharacterId));
            SetText(prefix + "-meta", $"{ClassDisplayName(classId)} · G{snap.Generation}");
            SetText(prefix + "-genes",
                $"성격 {HeroDetailSections.PersonalityNameOrNull(_args.Data, snap.ExpressedPersonality) ?? Unknown}" +
                $" · 스킬 {HeroDetailSections.SkillNameOrNull(_args.Data, snap.ExpressedBasicSkill) ?? Unknown}");
            SetText(prefix + "-pools", $"풀 성격 {snap.PersonalityPoolSize} · 스킬 {snap.BasicSkillPoolSize}");
            UiStyleClasses.SetExclusive(Root.Q(prefix + "-band"), UiStyleClasses.AllClassClasses, UiStyleClasses.ClassClass(classId));
        }

        // Child's expressed personality + basic skill, each tagged with the parent(s) whose snapshot expressed the same id.
        private void BuildInheritance(HeroGeneticInfo genetic)
        {
            VisualElement container = Root.Q("inherit-tags");
            if (container == null) return;

            ParentSnapshot p1 = genetic.Parent1;
            ParentSnapshot p2 = genetic.Parent2;
            AddInheritTag(container, "성격",
                HeroDetailSections.PersonalityNameOrNull(_args.Data, genetic.ExpressedPersonality) ?? Unknown,
                BreedingUiRules.SourceOf(genetic.ExpressedPersonality, p1?.ExpressedPersonality ?? 0, p2?.ExpressedPersonality ?? 0));
            AddInheritTag(container, "기본 스킬",
                HeroDetailSections.SkillNameOrNull(_args.Data, genetic.ExpressedBasicSkill) ?? Unknown,
                BreedingUiRules.SkillSourceOf(_args.Data, genetic.ExpressedBasicSkill, p1?.ExpressedBasicSkill ?? 0, p2?.ExpressedBasicSkill ?? 0),
                BreedingUiRules.IsSkillMutation(_args.Data, genetic.ExpressedBasicSkill));
            // deck-leader §8.5: the expressed leader trait next to personality / skill (no mutation for this pool).
            AddInheritTag(container, "리더 자질",
                HeroDetailSections.LeaderTraitOrNull(_args.Data, genetic.ExpressedLeaderTrait)?.DisplayName ?? Unknown,
                BreedingUiRules.SourceOf(genetic.ExpressedLeaderTrait, p1?.ExpressedLeaderTrait ?? 0, p2?.ExpressedLeaderTrait ?? 0));
        }

        private static void AddInheritTag(VisualElement container, string kind, string alleleName, InheritSource source,
            bool mutation = false)
        {
            var row = new VisualElement();
            row.AddToClassList("inherit-tag");

            var kindLabel = new Label(kind);
            kindLabel.AddToClassList("text-soft");
            kindLabel.AddToClassList("inherit-kind");
            row.Add(kindLabel);

            var nameLabel = new Label(alleleName);
            nameLabel.AddToClassList("inherit-name");
            row.Add(nameLabel);

            // Color band(s): parent 1 = left node color, parent 2 = right node color, both = two chips, pool = neutral.
            switch (source)
            {
                case InheritSource.Parent1: row.Add(SourceChip("부모1", "inherit-src--p1")); break;
                case InheritSource.Parent2: row.Add(SourceChip("부모2", "inherit-src--p2")); break;
                case InheritSource.Both:
                    row.Add(SourceChip("부모1", "inherit-src--p1"));
                    row.Add(SourceChip("부모2", "inherit-src--p2"));
                    break;
                default: row.Add(SourceChip(BreedingUiRules.SourceText(InheritSource.Pool), "inherit-src--pool")); break;
            }
            if (mutation) row.Add(SourceChip(BreedingUiRules.MutationText, "inherit-src--mutation"));
            container.Add(row);
        }

        private static Label SourceChip(string text, string cssClass)
        {
            var chip = new Label(text) { pickingMode = PickingMode.Ignore };
            chip.AddToClassList("inherit-src");
            chip.AddToClassList(cssClass);
            return chip;
        }

        // ── Helpers ──────────────────────────────────────────────────────

        private static string ChildName(HeroInfo child, CharacterData character)
        {
            string name = !string.IsNullOrEmpty(child.DisplayName) ? child.DisplayName : character?.DisplayName;
            return string.IsNullOrEmpty(name) ? Unknown : name;
        }

        private string ClassDisplayName(string classId)
        {
            if (string.IsNullOrEmpty(classId)) return Unknown;
            HeroClassData cls = _args.Data?.GetByKey<HeroClassData>(classId);
            return cls != null && !string.IsNullOrEmpty(cls.DisplayName) ? cls.DisplayName : classId;
        }

        private void SetText(string elementName, string text)
        {
            Label label = Root.Q<Label>(elementName);
            if (label != null) label.text = text;
        }

        private void OnConfirmClicked() => _args.Close?.Invoke();

        // Opens the regular detail via the single choke point (clears this hero's NEW badge). The result stays below.
        private void OnDetailClicked()
        {
            if (string.IsNullOrEmpty(_args.HeroId)) return;
            _args.OpenDetail?.Invoke(_args.HeroId);
        }

        // Same rule as HeroDetailScreen: only a click that both starts and ends on the dim backdrop closes.
        private void OnBackdropPointerDown(PointerDownEvent evt) => _pressStartedOnBackdrop = evt.target == _backdrop;

        private void OnBackdropClicked(ClickEvent evt)
        {
            bool close = _pressStartedOnBackdrop && evt.target == _backdrop;
            _pressStartedOnBackdrop = false;
            if (close) _args.Close?.Invoke();
        }
    }
}
