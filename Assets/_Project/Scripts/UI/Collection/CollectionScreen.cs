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
        // height in Components.uss (card 180 + 2*8 margin; row 240 + 2*8 margin — 3:4 portrait card, 2026-10-19).
        public const float CardSlotWidth = 196f;
        public const float RowHeight = 256f;

        private const float ScrollbarAllowance = 16f;
        private const int DefaultColumns = 4;
        private const string AllLabel = "전체";
        private const string CardClassName = CollectionCardBinder.CardClassName;

        private static readonly string[] GradeIds = { "N", "R", "SR", "SSR" };
        private static readonly string[] SortLabels = { "획득순", "등급", "세대" };

        private readonly VisualTreeAsset _cardTree;
        private readonly IHeroCollection _heroes;
        private readonly IGameDataProvider _data;
        private readonly Action<string> _openHero;
        private readonly Action _requestBack;
        private readonly Action _save;               // writes the save file after "NEW 모두 확인" (caller-owned)
        private readonly CollectionPickArgs _pick;   // null = browse mode; set = parent pick mode (spec §10.9)

        // Class filter options = HeroClassTable rows in file order (S4-0 — data-driven; index 0 = 전체).
        private readonly List<string> _classIds = new();

        private readonly ListView _list;
        private readonly Label _countLabel;
        private readonly Label _emptyLabel;
        private readonly Button _clearNewButton;
        private readonly DropdownField _classDropdown;
        private readonly DropdownField _gradeDropdown;
        private readonly DropdownField _sortDropdown;

        private string _classFilter;   // null = 전체
        private string _gradeFilter;   // null = 전체
        private CollectionSort _sort = CollectionSort.Acquired;
        private int _columns = DefaultColumns;
        private List<List<HeroInfo>> _rows = new();

        /// <param name="save">Persists the save file once after "NEW 모두 확인" clears the NEW badges (spec §10.12).
        /// Closing the screen never clears badges; opening a hero's detail does (LobbyEntry.OpenHeroDetail).</param>
        /// <param name="pick">Parent pick mode (spec §10.9): excludes <c>ExcludeHeroId</c>, greys cards with a
        /// <c>DisabledReason</c>, a tap on a selectable card calls <c>OnPicked</c> then <paramref name="requestBack"/>.
        /// Hides "NEW 모두 확인"; never opens details (so never clears NEW).</param>
        public CollectionScreen(VisualTreeAsset tree, VisualTreeAsset cardTree, IHeroCollection heroes,
            IGameDataProvider data, Action<string> openHero, Action requestBack,
            Action save = null, CollectionPickArgs pick = null)
            : base(tree)
        {
            _cardTree = cardTree;
            _heroes = heroes;
            _data = data;
            _openHero = openHero;
            _requestBack = requestBack;
            _save = save;
            _pick = pick;

            if (_pick != null && !string.IsNullOrEmpty(_pick.Title))
            {
                Label title = Root.Q<Label>("screen-title"); // optional: older UXML without the name keeps its static title
                if (title != null) title.text = _pick.Title;
            }

            _list = Require<ListView>("hero-list");
            _countLabel = Require<Label>("owned-count");
            _emptyLabel = Require<Label>("empty-label");
            _clearNewButton = Require<Button>("btn-clear-new");
            _classDropdown = Require<DropdownField>("filter-class");
            _gradeDropdown = Require<DropdownField>("filter-grade");
            _sortDropdown = Require<DropdownField>("sort-by");

            SetupDropdowns();
            SetupList();

            RegisterClick(Require<Button>("btn-back"), OnBackClicked);
            RegisterClick(_clearNewButton, OnClearNewClicked);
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

        private VisualElement MakeCard() => CollectionCardBinder.Create(_cardTree, nameof(CollectionScreen));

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

        // card.userData = HeroId, read at click time by OnListClicked.
        // Pick mode: the disabled reason is re-evaluated on EVERY bind (virtualized rows get recycled).
        private void BindCard(VisualElement card, HeroInfo hero)
        {
            CollectionCardBinder.Bind(card, hero, _data, showHeroBadges: true);
            if (_pick != null) CollectionCardBinder.ApplyPickState(card, CollectionPickRules.ReasonOf(_pick, hero));
        }

        // ── Data → list ──────────────────────────────────────────────────

        private void Rebuild()
        {
            if (IsDisposed) return;
            RefreshClearNewButton();
            if (_list == null) return;

            IReadOnlyList<HeroInfo> all = _heroes != null ? _heroes.GetAll() : Array.Empty<HeroInfo>();
            all = CollectionPickRules.Exclude(all, _pick); // no-op in browse mode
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
                if (!(e.userData is string heroId) || heroId.Length == 0) return;

                if (_pick != null)
                {
                    // Pick mode: selectable → OnPicked once, then pop; greyed → ignored. Never opens a detail.
                    if (CollectionPickRules.TryPick(_pick, _heroes?.Get(heroId))) _requestBack?.Invoke();
                    return;
                }
                _openHero?.Invoke(heroId);
                return;
            }
        }

        private void OnBackClicked() => _requestBack?.Invoke();

        // Visible only while at least one hero is NEW (spec §10.12); refreshed on every Heroes.Changed via Rebuild.
        private void RefreshClearNewButton()
        {
            if (_clearNewButton == null) return;
            bool any = _pick == null && _heroes != null && _heroes.CountWithBadge(HeroBadge.New) > 0; // hidden in pick mode
            _clearNewButton.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void OnClearNewClicked()
        {
            if (IsDisposed) return;
            HeroBadgeActions.ClearAllNew(_heroes, _save);
        }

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
