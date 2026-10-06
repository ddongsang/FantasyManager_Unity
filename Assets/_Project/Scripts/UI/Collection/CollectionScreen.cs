using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Hero collection (meta-ui spec 6.1, mockup 03). A virtualized ListView
    /// whose rows each hold N cards (N from the list width). Filter/sort logic
    /// lives in CollectionQuery. Dependencies are ctor-injected (no
    /// GameServices access); every binding goes through the base helpers, so
    /// Dispose releases them. Card taps use ONE ClickEvent handler on the list
    /// (target walk-up), so rebinding/recycling rows can never accumulate
    /// per-card handlers and no unbindItem is needed.
    /// </summary>
    public sealed class CollectionScreen : ScreenController
    {
        // Must match .collection-card width + horizontal margins and .card-row
        // height in Components.uss (card 180 + 2*8 margin; row 152 + 2*8 margin).
        public const float CardSlotWidth = 196f;
        public const float RowHeight = 168f;

        private const float ScrollbarAllowance = 16f;
        private const int DefaultColumns = 4;
        private const string AllLabel = "전체";
        private const string CardClassName = "collection-card";

        private static readonly string[] GradeIds = { "N", "R", "SR", "SSR" };
        private static readonly string[] SortLabels = { "획득순", "등급", "세대" };

        private readonly VisualTreeAsset _cardTree;
        private readonly IHeroCollection _heroes;
        private readonly IGameDataProvider _data;
        private readonly Action<string> _openHero;
        private readonly Action _requestBack;

        // Class filter options = HeroClassTable rows in file order (S4-0 — data-driven; index 0 = 전체).
        private readonly List<string> _classIds = new();

        private readonly ListView _list;
        private readonly Label _countLabel;
        private readonly Label _emptyLabel;
        private readonly DropdownField _classDropdown;
        private readonly DropdownField _gradeDropdown;
        private readonly DropdownField _sortDropdown;

        private string _classFilter;   // null = 전체
        private string _gradeFilter;   // null = 전체
        private CollectionSort _sort = CollectionSort.Acquired;
        private int _columns = DefaultColumns;
        private List<List<HeroInfo>> _rows = new();

        public CollectionScreen(VisualTreeAsset tree, VisualTreeAsset cardTree, IHeroCollection heroes,
            IGameDataProvider data, Action<string> openHero, Action requestBack)
            : base(tree)
        {
            _cardTree = cardTree;
            _heroes = heroes;
            _data = data;
            _openHero = openHero;
            _requestBack = requestBack;

            _list = Require<ListView>("hero-list");
            _countLabel = Require<Label>("owned-count");
            _emptyLabel = Require<Label>("empty-label");
            _classDropdown = Require<DropdownField>("filter-class");
            _gradeDropdown = Require<DropdownField>("filter-grade");
            _sortDropdown = Require<DropdownField>("sort-by");

            SetupDropdowns();
            SetupList();

            RegisterClick(Require<Button>("btn-back"), OnBackClicked);
            RegisterCallback<ChangeEvent<string>>(_classDropdown, OnClassChanged);
            RegisterCallback<ChangeEvent<string>>(_gradeDropdown, OnGradeChanged);
            RegisterCallback<ChangeEvent<string>>(_sortDropdown, OnSortChanged);
            if (_list != null)
            {
                RegisterCallback<GeometryChangedEvent>(_list, OnListGeometryChanged);
                RegisterCallback<ClickEvent>(_list, OnListClicked);
            }

            if (_heroes != null)
            {
                Subscribe(() => _heroes.Changed += Rebuild, () => _heroes.Changed -= Rebuild);
            }

            Rebuild();
        }

        // ── Setup ────────────────────────────────────────────────────────

        private void SetupDropdowns()
        {
            if (_classDropdown != null)
            {
                IReadOnlyList<HeroClassData> classes = _data != null
                    ? _data.GetRows<HeroClassData>()
                    : Array.Empty<HeroClassData>();
                var labels = new List<string>(classes.Count + 1) { AllLabel };
                for (int i = 0; i < classes.Count; i++)
                {
                    HeroClassData cls = classes[i];
                    if (cls == null || string.IsNullOrEmpty(cls.ClassId)) continue;
                    _classIds.Add(cls.ClassId);
                    labels.Add(!string.IsNullOrEmpty(cls.DisplayName) ? cls.DisplayName : cls.ClassId);
                }
                _classDropdown.choices = labels;
                _classDropdown.index = 0;
            }

            if (_gradeDropdown != null)
            {
                var labels = new List<string>(GradeIds.Length + 1) { AllLabel };
                labels.AddRange(GradeIds);
                _gradeDropdown.choices = labels;
                _gradeDropdown.index = 0;
            }

            if (_sortDropdown != null)
            {
                _sortDropdown.choices = new List<string>(SortLabels);
                _sortDropdown.index = 0;
            }
        }

        private void SetupList()
        {
            if (_list == null) return;
            _list.selectionType = SelectionType.None;
            _list.virtualizationMethod = CollectionVirtualizationMethod.FixedHeight;
            _list.fixedItemHeight = RowHeight;
            _list.makeItem = MakeRow;
            _list.bindItem = BindRow;
            _list.itemsSource = _rows;
        }

        // ── Row / card ───────────────────────────────────────────────────

        private VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("card-row");
            for (int i = 0; i < _columns; i++)
            {
                row.Add(MakeCard());
            }
            return row;
        }

        private VisualElement MakeCard()
        {
            if (_cardTree == null)
            {
                Log.Error("CollectionScreen: CollectionCard UXML is not assigned in UiScreenCatalog.");
                var fallback = new VisualElement();
                fallback.AddToClassList(CardClassName);
                return fallback;
            }

            TemplateContainer container = _cardTree.Instantiate();
            VisualElement card = container.Q(className: CardClassName) ?? container;
            card.RemoveFromHierarchy(); // drop the TemplateContainer wrapper from the layout
            return card;
        }

        private void BindRow(VisualElement row, int index)
        {
            List<HeroInfo> slice = index >= 0 && index < _rows.Count ? _rows[index] : null;
            for (int c = 0; c < row.childCount; c++)
            {
                VisualElement card = row[c];
                if (slice != null && c < slice.Count)
                {
                    card.style.display = DisplayStyle.Flex;
                    BindCard(card, slice[c]);
                }
                else
                {
                    card.style.display = DisplayStyle.None;
                    card.userData = null;
                }
            }
        }

        private void BindCard(VisualElement card, HeroInfo hero)
        {
            card.userData = hero.HeroId; // read at click time by OnListClicked

            CharacterData character = _data?.GetById<CharacterData>(hero.Genetic.CharacterId);
            string name = !string.IsNullOrEmpty(hero.DisplayName) ? hero.DisplayName : character?.DisplayName;

            SetText(card, "card-name", string.IsNullOrEmpty(name) ? hero.HeroId : name);
            SetText(card, "card-gen", "G" + hero.Genetic.Generation);
            SetText(card, "card-level", "Lv." + hero.Level);

            string grade = character?.Grade;
            Label gradeBadge = card.Q<Label>("card-grade");
            if (gradeBadge != null)
            {
                gradeBadge.text = string.IsNullOrEmpty(grade) ? "N" : grade.ToUpperInvariant();
                UiStyleClasses.SetExclusive(gradeBadge, UiStyleClasses.AllGradeClasses, UiStyleClasses.GradeClass(grade));
            }

            UiStyleClasses.SetExclusive(card.Q("card-band"), UiStyleClasses.AllClassClasses,
                UiStyleClasses.ClassClass(character?.ClassId));
        }

        private static void SetText(VisualElement card, string labelName, string text)
        {
            Label label = card.Q<Label>(labelName);
            if (label != null) label.text = text;
        }

        // ── Data → list ──────────────────────────────────────────────────

        private void Rebuild()
        {
            if (_list == null) return;

            IReadOnlyList<HeroInfo> all = _heroes != null ? _heroes.GetAll() : Array.Empty<HeroInfo>();
            List<HeroInfo> filtered = CollectionQuery.Apply(all, _data, _classFilter, _gradeFilter, _sort);
            _rows = CollectionQuery.Chunk(filtered, _columns);
            _list.itemsSource = _rows;
            _list.RefreshItems();

            if (_countLabel != null) _countLabel.text = $"{all.Count}명";
            if (_emptyLabel != null)
            {
                bool empty = filtered.Count == 0;
                _emptyLabel.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
                _emptyLabel.text = all.Count == 0 ? "보유한 영웅이 없습니다" : "조건에 맞는 영웅이 없습니다";
            }
        }

        // Columns changed → rows hold a different card count, so the row
        // template itself must be rebuilt (not just refreshed).
        private void OnListGeometryChanged(GeometryChangedEvent evt)
        {
            float width = _list.resolvedStyle.width;
            if (float.IsNaN(width) || width <= 0f) return;

            int columns = CollectionQuery.ColumnsFor(width - ScrollbarAllowance, CardSlotWidth);
            if (columns == _columns) return;

            _columns = columns;
            _list.Rebuild(); // re-runs makeItem with the new column count
            Rebuild();
        }

        // ── Input ────────────────────────────────────────────────────────

        private void OnListClicked(ClickEvent evt)
        {
            for (var e = evt.target as VisualElement; e != null && e != _list; e = e.parent)
            {
                if (!e.ClassListContains(CardClassName)) continue;
                if (e.userData is string heroId && heroId.Length > 0) _openHero?.Invoke(heroId);
                return;
            }
        }

        private void OnBackClicked() => _requestBack?.Invoke();

        private void OnClassChanged(ChangeEvent<string> evt)
        {
            int i = _classDropdown.index;
            _classFilter = i > 0 && i <= _classIds.Count ? _classIds[i - 1] : null;
            Rebuild();
        }

        private void OnGradeChanged(ChangeEvent<string> evt)
        {
            int i = _gradeDropdown.index;
            _gradeFilter = i > 0 && i <= GradeIds.Length ? GradeIds[i - 1] : null;
            Rebuild();
        }

        private void OnSortChanged(ChangeEvent<string> evt)
        {
            int i = _sortDropdown.index;
            _sort = i >= 0 && i < SortLabels.Length ? (CollectionSort)i : CollectionSort.Acquired;
            Rebuild();
        }
    }
}
