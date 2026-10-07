using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Match;
using FantasyManager.Meta;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Everything FormationScreen needs, injected by the scene entry (LobbyEntry
    /// now, MatchEntry in S5/S6). A bag instead of a long ctor so S5/S6 add
    /// fields (OnPrimary, InitialDraft, ...) without touching existing call sites.
    /// </summary>
    public sealed class FormationScreenArgs
    {
        public FormationMode Mode = FormationMode.DeckEdit;

        public VisualTreeAsset Tree;            // Formation.uxml
        public VisualTreeAsset LineupItemTree;  // LineupListItem.uxml
        public VisualTreeAsset TacticRowTree;   // TacticSlotRow.uxml

        public IGameDataProvider Data;
        public IHeroCollection Heroes;
        public IDeckPresets Presets;
        public FormationStage Stage;            // pawns + field (Lobby stage / Match map)
        public ModalLayer Modal;

        public Action RequestBack;              // ← button → UiRoot.HandleBack (goes through OnBackRequested)
        public Action Close;                    // unconditional close after a confirmed leave (DeckEdit = Stack.Pop)

        // S5/S6 seams — unused in DeckEdit.
        public Action<DeckPresetData> OnPrimary; // Setup = 전투 시작, TacticEdit = 준비 완료
        public DeckPresetData InitialDraft;      // Setup/TacticEdit start draft (DeckEdit loads from Presets)
    }

    /// <summary>
    /// Formation screen (meta-ui spec §8, style-guide §8) — one screen, three
    /// modes; S4 implements DeckEdit (Lobby stage). Edits a FormationDraft
    /// (deep copy, §8.2), mirrors it on the 3D stage via FormationStage /
    /// FormationField (§8.3) and saves through IDeckPresets (§8.5).
    ///
    /// Bindings: ctor &lt;-&gt; Dispose through the base helpers only (UITK
    /// callbacks, IDeckPresets/IHeroCollection.Changed, FormationField events).
    /// Tactic rows are rebuilt per selection, so their ChangeEvents are handled
    /// by ONE callback per event type on #tactic-list (bubbling) — no per-row
    /// handlers that could accumulate. Owned-strip taps use the same
    /// single-ClickEvent delegation as CollectionScreen.
    ///
    /// Layout (2026-10-07, UE match-ui §12–§14): full-width field, bottom owned
    /// strip (drag UP to place), per-hero CONTEXT POPUP opened only by a pawn
    /// click (never after a drop), screen-space head name labels per pawn.
    /// </summary>
    public sealed class FormationScreen : ScreenController
    {
        private const float PawnLabelHeightM = 2.1f;     // name label anchor above the pawn root (world m)
        private const float PopupAnchorHeightM = 0.9f;   // popup anchor = capsule body centre (1.8 m capsule)
        private static readonly UnityEngine.Vector2 FallbackPopupSize = new(520f, 480f); // before first layout
        private const string AlwaysLabel = "항상";       // ConditionId 0
        private const string UnsetLabel = "-";
        private const string StanceCategory = "CombatStance";
        private const int ParamMax = 100000;
        private const int HpParamMax = 100;              // HP = percent (combat-ai §7.3)
        private const string HpCategory = "HP";

        private const float DefaultMinSpacing = 80f;
        private const string ItemClass = "lineup-item";
        private const string RowClass = "tactic-row";

        private static readonly string LineupFullText = $"라인업은 최대 {FormationDraft.MaxHeroes}명입니다.";

        private static readonly string[] TargetNames =
            { nameof(TacticTarget.Self), nameof(TacticTarget.Ally), nameof(TacticTarget.Enemy) }; // v1 targets

        private readonly FormationMode _mode;
        private readonly VisualTreeAsset _itemTree;
        private readonly VisualTreeAsset _rowTree;
        private readonly IGameDataProvider _data;
        private readonly IHeroCollection _heroes;
        private readonly IDeckPresets _presets;
        private readonly FormationStage _stage;
        private readonly FormationField _field;
        private readonly ModalLayer _modal;
        private readonly Action _requestBack;
        private readonly Action _close;
        private readonly Action<DeckPresetData> _onPrimary;

        private readonly FormationDraft _draft = new();
        private readonly PlayerZone _zone;
        private readonly float _minSpacing;                         // ConstantTable Formation_MinSpacing
        private readonly List<SimVec2> _othersBuffer = new(FormationDraft.MaxHeroes);
        private int _presetIndex;
        private string _selectedHeroId;
        private string _appliedClassClass;

        // Owned list → field drag
        private readonly ListDragGesture _drag = new();
        private int _capturedPointerId = -1;    // pointer captured by _ownedStrip while Dragging
        private bool _suppressStripClick;       // next strip ClickEvent belongs to a scroll/drag, not a tap
        private readonly VisualElement _fieldArea;

        // Elements
        private readonly Label _title;
        private readonly VisualElement _tabsContainer;
        private readonly List<Button> _tabs = new();
        private readonly VisualElement _ownedPanel;
        private readonly ScrollView _ownedStrip;            // bottom horizontal strip (pooled .owned-row items)
        private readonly List<VisualElement> _ownedRows = new(); // pool: grows to the hero count, extras hidden
        private readonly Label _ownedEmpty;
        private readonly VisualElement _formationRoot;
        private readonly VisualElement _popup;              // per-hero context popup (spec §8.4)
        private readonly VisualElement _nameLayer;          // pawn head name labels (spec §8.3)
        private readonly Dictionary<string, Label> _nameLabels = new();
        private readonly List<string> _labelIdsBuffer = new();
        private IVisualElementScheduledItem _labelUpdater;
        private bool _popupOpen;
        private readonly Label _hpName;
        private readonly Label _hpClass;
        private readonly DropdownField _rolePosition;
        private readonly DropdownField _roleTarget;
        private readonly DropdownField _roleReaction;
        private readonly VisualElement _tacticList;
        private readonly Button _btnRemove;
        private readonly DropdownField _stance;
        private readonly Label _status;
        private readonly Button _btnPrimary;

        // Option lists (built once)
        private readonly List<HeroInfo> _owned = new();
        private readonly List<string> _conditionLabels = new();
        private readonly List<int> _conditionIds = new();
        private readonly Dictionary<int, string> _conditionCategories = new();
        private readonly List<string> _actionLabels = new();
        private readonly List<int> _actionIds = new();
        private readonly List<string> _stanceLabels = new();
        private readonly List<string> _stanceValues = new();
        private readonly List<string> _targetChoices = new(TargetNames);
        private readonly List<string> _positionChoices = new(Enum.GetNames(typeof(PositionBehavior)));
        private readonly List<string> _targetPriorityChoices = new(Enum.GetNames(typeof(TargetPriority)));
        private readonly List<string> _reactionChoices = new(Enum.GetNames(typeof(ReactionPattern)));

        public FormationScreen(FormationScreenArgs args)
            : base(args?.Tree)
        {
            args ??= new FormationScreenArgs();
            _mode = args.Mode;
            _itemTree = args.LineupItemTree;
            _rowTree = args.TacticRowTree;
            _data = args.Data;
            _heroes = args.Heroes;
            _presets = args.Presets;
            _stage = args.Stage;
            _field = _stage != null ? _stage.Field : null; // Unity null check (destroyed stage = null)
            _modal = args.Modal;
            _requestBack = args.RequestBack;
            _close = args.Close;
            _onPrimary = args.OnPrimary;
            _zone = _data != null
                ? PlayerZone.FromData(_data)
                : new PlayerZone(PlayerZone.DefaultXMin, PlayerZone.DefaultXMax, PlayerZone.DefaultYMin, PlayerZone.DefaultYMax);
            // TODO 튜닝: 80 sim ≈ 0.8 m (spec §8.3) — fallback = the CSV value.
            _minSpacing = _data != null ? _data.GetConstant("Formation_MinSpacing", DefaultMinSpacing) : DefaultMinSpacing;

            // Warn (not Error): the screen stays fully usable without a stage (EditMode tests run this way);
            // the scene-side missing-stage case is already an Error in LobbyEntry.
            if (_stage == null) Log.Warn("FormationScreen: no FormationStage — the 3D field is disabled.");

            _title = Require<Label>("formation-title");
            _tabsContainer = Require<VisualElement>("preset-tabs");
            _ownedPanel = Require<VisualElement>("owned-panel");
            _ownedStrip = Require<ScrollView>("owned-scroll");
            _ownedEmpty = Require<Label>("owned-empty");
            _formationRoot = Require<VisualElement>("formation-root");
            _popup = Require<VisualElement>("hero-popup");
            _nameLayer = Require<VisualElement>("name-layer");
            _hpName = Require<Label>("hp-name");
            _hpClass = Require<Label>("hp-class");
            _rolePosition = Require<DropdownField>("role-position");
            _roleTarget = Require<DropdownField>("role-target");
            _roleReaction = Require<DropdownField>("role-reaction");
            _tacticList = Require<VisualElement>("tactic-list");
            _btnRemove = Require<Button>("btn-remove");
            _stance = Require<DropdownField>("stance");
            _status = Require<Label>("status-label");
            _btnPrimary = Require<Button>("btn-primary");
            _fieldArea = Require<VisualElement>("field-area");

            BuildOptionLists();
            ApplyModeLayout();
            SetupOwnedList();
            BuildTabs();
            SetupStaticDropdowns();

            RegisterClick(Require<Button>("btn-back"), OnBackClicked);
            RegisterClick(_btnPrimary, OnPrimaryClicked);
            RegisterClick(_btnRemove, OnRemoveClicked);
            RegisterClick(Require<Button>("btn-popup-close"), ClosePopup);
            if (_popup != null) RegisterCallback<GeometryChangedEvent>(_popup, OnPopupGeometryChanged);
            if (_formationRoot != null) RegisterCallback<GeometryChangedEvent>(_formationRoot, OnPopupGeometryChanged);
            RegisterCallback<ChangeEvent<string>>(_rolePosition, OnRolePositionChanged);
            RegisterCallback<ChangeEvent<string>>(_roleTarget, OnRoleTargetChanged);
            RegisterCallback<ChangeEvent<string>>(_roleReaction, OnRoleReactionChanged);
            RegisterCallback<ChangeEvent<string>>(_stance, OnStanceChanged);
            RegisterCallback<ChangeEvent<string>>(_tacticList, OnTacticDropdownChanged);
            RegisterCallback<ChangeEvent<bool>>(_tacticList, OnTacticToggleChanged);
            RegisterCallback<ChangeEvent<int>>(_tacticList, OnTacticIntChanged);
            if (_ownedStrip != null) RegisterCallback<ClickEvent>(_ownedStrip, OnOwnedListClicked);
            if (_ownedStrip != null && _mode != FormationMode.TacticEdit)
            {
                // TrickleDown: seen before the ScrollView's own handlers can stop propagation.
                RegisterCallback<PointerDownEvent>(_ownedStrip, OnListPointerDown, TrickleDown.TrickleDown);
                RegisterCallback<PointerMoveEvent>(_ownedStrip, OnListPointerMove, TrickleDown.TrickleDown);
                RegisterCallback<PointerUpEvent>(_ownedStrip, OnListPointerUp, TrickleDown.TrickleDown);
                RegisterCallback<PointerCancelEvent>(_ownedStrip, OnListPointerCancel, TrickleDown.TrickleDown);
                RegisterCallback<PointerCaptureOutEvent>(_ownedStrip, OnListPointerCaptureOut);
                RegisterCallback<PointerLeaveEvent>(_ownedStrip, OnListPointerLeave);
            }

            if (_heroes != null)
            {
                Subscribe(() => _heroes.Changed += OnHeroesChanged, () => _heroes.Changed -= OnHeroesChanged);
            }
            if (_presets != null)
            {
                Subscribe(() => _presets.Changed += RefreshTabs, () => _presets.Changed -= RefreshTabs);
            }
            if (_field != null)
            {
                FormationField field = _field;
                Subscribe(() => field.TokenSelected += OnTokenSelected, () => field.TokenSelected -= OnTokenSelected);
                Subscribe(() => field.TokenMoved += OnTokenMoved, () => field.TokenMoved -= OnTokenMoved);
                Subscribe(() => field.TokenDragStarted += OnTokenDragStarted, () => field.TokenDragStarted -= OnTokenDragStarted);
                Subscribe(() => field.EmptyFieldClicked += ClosePopup, () => field.EmptyFieldClicked -= ClosePopup);
            }

            // Head name labels follow the pawns every frame (drags, camera blend). Runs only while
            // the screen is in a panel; paused on hide. One scheduled item, allocation-free tick.
            _labelUpdater = Root.schedule.Execute(UpdateNameLabels).Every(0);

            if (_stage != null)
            {
                _stage.SetZone(_zone);
                if (_field != null) _field.SetEditable(_mode != FormationMode.TacticEdit);
                // DeckEdit owns the Lobby stage lifetime (activate here, deactivate in OnDispose).
                // TODO S5/S6: Setup/TacticEdit stage activation is driven by the Match side.
                if (_mode == FormationMode.DeckEdit) _stage.Activate();
            }

            if (_mode == FormationMode.DeckEdit) LoadPreset(_presets != null ? _presets.LastUsedIndex : 0);
            else LoadDraft(args.InitialDraft);
        }

        // ── Lifecycle ────────────────────────────────────────────────────

        // Covered by another screen (or about to pop) → no drag / preview pawn / popup may outlive it.
        public override void OnHide()
        {
            EndListDrag();
            CancelRelocationForTeardown();
            ClosePopup();
            _labelUpdater?.Pause();
        }

        // Teardown cancel (hide / dispose): put a mid-drag pawn back where it was (same as Esc).
        // No TokenMoved, no draft change.
        private void CancelRelocationForTeardown()
        {
            if (_field != null && _field.IsRelocating) _field.CancelDrag(restorePosition: true);
        }

        public override void OnShow()
        {
            RefreshOwnedList();
            RefreshTabs();
            _labelUpdater?.Resume();
        }

        /// <summary>
        /// Esc order (spec §8.3/§8.4): list drag → cancel preview (no change); relocation drag →
        /// pawn back to its pre-drag spot (no change — user 2026-10-07); open popup → close;
        /// then the mode's back handling.
        /// </summary>
        public override bool OnBackRequested()
        {
            if (_drag.Phase == ListDragPhase.Dragging)
            {
                EndListDrag(); // Esc cancels an in-progress list drag first
                return true;
            }
            if (_field != null && _field.IsRelocating)
            {
                // Esc = return to the pre-drag spot (user decision 2026-10-07, overrides UE 2026-07-13
                // "cancel = delete"). No TokenMoved, no draft change, not dirty. Removing is done by
                // dropping on the strip / outside the zone, or 제외.
                _field.CancelDrag(restorePosition: true);
                return true;
            }
            if (_popupOpen)
            {
                ClosePopup();
                return true;
            }

            switch (_mode)
            {
                case FormationMode.TacticEdit:
                    return true; // back is not allowed — expiry auto-confirms (spec §8.1, S6)

                case FormationMode.Setup:
                    ConfirmThen("나가기", "전투 준비를 취소하고 로비로 돌아갈까요?", "나가기", _close);
                    return true;

                default: // DeckEdit
                    if (!_draft.IsDirty) return false; // stack pops → Dispose → stage.Deactivate
                    ConfirmThen("나가기", "저장 안 한 변경이 있습니다. 저장 없이 나갈까요?", "나가기", _close);
                    return true;
            }
        }

        protected override void OnDispose()
        {
            EndListDrag(); // releases pointer capture + despawns an uncommitted preview pawn
            CancelRelocationForTeardown();
            ClosePopup();
            _labelUpdater?.Pause();
            if (_field != null) _field.SetSelected(null);
            if (_mode == FormationMode.DeckEdit && _stage != null) _stage.Deactivate(); // pawns despawned, camera back
        }

        // ── Setup ────────────────────────────────────────────────────────

        private void BuildOptionLists()
        {
            _conditionLabels.Add(AlwaysLabel);
            _conditionIds.Add(0);
            IReadOnlyList<TacticConditionData> conditions = _data != null
                ? _data.GetRows<TacticConditionData>()
                : Array.Empty<TacticConditionData>();
            for (int i = 0; i < conditions.Count; i++)
            {
                TacticConditionData c = conditions[i];
                if (c == null || c.Id == 0) continue; // 0 = 항상, already first
                _conditionIds.Add(c.Id);
                _conditionLabels.Add(UniqueLabel(_conditionLabels,
                    string.IsNullOrEmpty(c.DisplayName) ? "조건 #" + c.Id : c.DisplayName, c.Id));
                _conditionCategories[c.Id] = c.Category;
            }

            IReadOnlyList<TacticActionData> actions = _data != null
                ? _data.GetRows<TacticActionData>()
                : Array.Empty<TacticActionData>();
            for (int i = 0; i < actions.Count; i++)
            {
                TacticActionData a = actions[i];
                if (a == null) continue;
                _actionIds.Add(a.Id);
                _actionLabels.Add(UniqueLabel(_actionLabels,
                    string.IsNullOrEmpty(a.DisplayName) ? "행동 #" + a.Id : a.DisplayName, a.Id));
            }

            IReadOnlyList<TeamInstructionData> instructions = _data != null
                ? _data.GetRows<TeamInstructionData>()
                : Array.Empty<TeamInstructionData>();
            for (int i = 0; i < instructions.Count; i++)
            {
                TeamInstructionData r = instructions[i];
                if (r == null || r.Category != StanceCategory || string.IsNullOrEmpty(r.Value)) continue;
                _stanceValues.Add(r.Value);
                _stanceLabels.Add(UniqueLabel(_stanceLabels, string.IsNullOrEmpty(r.DisplayName) ? r.Value : r.DisplayName, r.Id));
            }
            if (_stanceValues.Count == 0)
            {
                // Table not imported yet (combat-ai §6.3 graceful path) — raw enum names.
                foreach (string s in Enum.GetNames(typeof(CombatStance)))
                {
                    _stanceValues.Add(s);
                    _stanceLabels.Add(s);
                }
            }
        }

        private void ApplyModeLayout()
        {
            bool showList = _mode != FormationMode.TacticEdit;
            SetDisplay(_ownedPanel, showList);
            SetDisplay(_tabsContainer, showList);
            SetDisplay(_btnRemove, _mode != FormationMode.TacticEdit);
            SetDisplay(Root.Q("countdown-label"), _mode == FormationMode.TacticEdit); // text set by S6
            SetDisplay(_popup, false); // context popup: hidden until a pawn is clicked (spec §8.4)

            if (_btnPrimary != null)
            {
                _btnPrimary.text = _mode switch
                {
                    FormationMode.Setup => "전투 시작",
                    FormationMode.TacticEdit => "준비 완료",
                    _ => "저장",
                };
            }

            Label hint = Root.Q<Label>("field-hint");
            if (hint != null)
            {
                hint.text = _mode == FormationMode.TacticEdit
                    ? "영웅을 클릭해 전술을 편집하세요"
                    : "보유 영웅을 위로 끌어 필드에 배치하세요 · 영웅 클릭 = 전술 편집";
            }
            RefreshTitle();
        }

        // Bottom horizontal strip (spec §8.1, 2026-10-07). Unity 6.3 ListView has no horizontal
        // virtualization, so this is a horizontal ScrollView of POOLED rows: rows are created once
        // and rebound (extras hidden) — no per-refresh element churn. v1 roster sizes (≤ ~100) are
        // fine without virtualization; revisit with a custom virtualizer if rosters grow large.
        private void SetupOwnedList()
        {
            if (_ownedStrip == null) return;
            _ownedStrip.mode = ScrollViewMode.Horizontal;
        }

        private void BuildTabs()
        {
            if (_tabsContainer == null || _presets == null) return;
            for (int i = 0; i < _presets.MaxPresets; i++)
            {
                int index = i;
                var tab = new Button { name = "preset-tab-" + i };
                tab.AddToClassList("btn");
                tab.AddToClassList("btn--secondary");
                tab.AddToClassList("preset-tab");
                _tabsContainer.Add(tab);
                _tabs.Add(tab);
                RegisterClick(tab, () => OnTabClicked(index)); // fixed tab set: one closure per tab, once
            }
            RefreshTabs();
        }

        private void SetupStaticDropdowns()
        {
            if (_rolePosition != null) _rolePosition.choices = _positionChoices;
            if (_roleTarget != null) _roleTarget.choices = _targetPriorityChoices;
            if (_roleReaction != null) _roleReaction.choices = _reactionChoices;
            if (_stance != null) _stance.choices = _stanceLabels;

            // Placeholders for the 3 not-yet-live team-instruction categories (spec §8.4): disabled in UXML,
            // labelled with the categories found in data where available.
            var others = new List<string>(3);
            IReadOnlyList<TeamInstructionData> rows = _data != null
                ? _data.GetRows<TeamInstructionData>()
                : Array.Empty<TeamInstructionData>();
            for (int i = 0; i < rows.Count && others.Count < 3; i++)
            {
                string cat = rows[i]?.Category;
                if (string.IsNullOrEmpty(cat) || cat == StanceCategory || others.Contains(cat)) continue;
                others.Add(cat);
            }
            for (int i = 0; i < 3; i++)
            {
                DropdownField ph = Root.Q<DropdownField>("instr-placeholder-" + (i + 1));
                if (ph == null) continue;
                if (i < others.Count) ph.label = others[i];
                ph.SetValueWithoutNotify("준비 중");
            }
        }

        // ── Load / refresh ───────────────────────────────────────────────

        private void LoadPreset(int index)
        {
            _presetIndex = index;
            LoadDraft(_presets?.Get(index));
        }

        private void LoadDraft(DeckPresetData source)
        {
            IHeroCollection heroes = _heroes;
            _draft.Load(source, id => heroes != null && heroes.Get(id) != null);

            RespawnPawns();
            SelectHero(null); // no auto-select: the popup opens only on a pawn click (spec §8.3)
            SyncNameLabels();

            RefreshStance();
            RefreshTabs();
            RefreshOwnedList();
            SetStatus(string.Empty);
            RefreshTitle();
        }

        private void RespawnPawns()
        {
            if (_stage == null || _mode == FormationMode.TacticEdit) return; // TacticEdit tokens = HeroViews (S6)
            // TODO S5: DespawnAll also removes the Setup enemy-preview pawns — respawn them (or despawn
            // player pawns only) once Setup spawns enemy previews through this stage.
            _stage.DespawnAll();
            _stage.SpawnPawns(_draft.Heroes, _data, _heroes);
        }

        private void RefreshTitle()
        {
            if (_title == null) return;
            string baseTitle = _mode switch
            {
                FormationMode.Setup => "전투 준비",
                FormationMode.TacticEdit => "전술 편집",
                _ => "덱 편집",
            };
            _title.text = _mode == FormationMode.DeckEdit && _draft.IsDirty ? baseTitle + " (변경됨)" : baseTitle;
        }

        private void RefreshTabs()
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                Button tab = _tabs[i];
                bool valid = _presets != null && _presets.IsValid(i);
                tab.text = valid ? $"프리셋 {i + 1}" : $"프리셋 {i + 1} (비어 있음)";
                tab.EnableInClassList("preset-tab--empty", !valid);
                tab.EnableInClassList("preset-tab--active", i == _presetIndex);
            }
        }

        private void RefreshStance()
        {
            if (_stance == null) return;
            int i = _stanceValues.IndexOf(_draft.TeamStance);
            _stance.SetValueWithoutNotify(i >= 0 ? _stanceLabels[i] : _draft.TeamStance ?? UnsetLabel);
        }

        private void RefreshOwnedList()
        {
            if (_ownedStrip == null) return;
            _owned.Clear();
            if (_heroes != null) _owned.AddRange(_heroes.GetAll());
            while (_ownedRows.Count < _owned.Count)
            {
                VisualElement row = MakeOwnedItem();
                _ownedRows.Add(row);
                _ownedStrip.Add(row);
            }
            RebindOwned();
            SetDisplay(_ownedEmpty, _owned.Count == 0);
        }

        // Rebind every pooled row (in-lineup / selected / full state); rows past the roster hidden.
        private void RebindOwned()
        {
            for (int i = 0; i < _ownedRows.Count; i++)
            {
                VisualElement row = _ownedRows[i];
                bool used = i < _owned.Count;
                row.style.display = used ? DisplayStyle.Flex : DisplayStyle.None;
                BindOwnedItem(row, used ? i : -1);
            }
        }

        private void OnHeroesChanged() => RefreshOwnedList();

        // ── Owned list ───────────────────────────────────────────────────

        // Row = a plain wrapper VisualElement with the template's .lineup-item as its CHILD (same
        // pattern as CollectionScreen's card rows; kept from the S4 smoke fix).
        private VisualElement MakeOwnedItem()
        {
            var row = new VisualElement();
            row.AddToClassList("owned-row");
            if (_itemTree == null)
            {
                Log.Error("FormationScreen: LineupListItem UXML is not assigned in UiScreenCatalog.");
                var fallback = new VisualElement();
                fallback.AddToClassList(ItemClass);
                row.Add(fallback);
                return row;
            }
            TemplateContainer container = _itemTree.Instantiate();
            VisualElement item = container.Q(className: ItemClass) ?? container;
            row.Add(item); // re-parents .lineup-item out of the TemplateContainer
            return row;
        }

        private void BindOwnedItem(VisualElement row, int index)
        {
            VisualElement item = row.Q(className: ItemClass) ?? row;
            HeroInfo hero = index >= 0 && index < _owned.Count ? _owned[index] : null;
            item.userData = hero?.HeroId;
            if (hero == null) return;

            (string name, string classId, string className) = Describe(hero);
            SetText(item, "item-name", name);
            SetText(item, "item-class", className);
            UiStyleClasses.SetExclusive(item.Q("item-band"), UiStyleClasses.AllClassClasses, UiStyleClasses.ClassClass(classId));

            bool inLineup = _draft.Contains(hero.HeroId);
            item.EnableInClassList("lineup-item--in-lineup", inLineup);
            item.EnableInClassList("lineup-item--selected", hero.HeroId == _selectedHeroId);
            item.EnableInClassList("lineup-item--disabled", !inLineup && _draft.IsFull);
            SetDisplay(item.Q("item-check"), inLineup);
        }

        private void OnOwnedListClicked(ClickEvent evt)
        {
            for (var e = evt.target as VisualElement; e != null && e != _ownedStrip; e = e.parent)
            {
                if (!e.ClassListContains(ItemClass)) continue;
                if (e.userData is string heroId && heroId.Length > 0) HandleStripClick(heroId);
                return;
            }
        }

        /// <summary>
        /// Strip ClickEvent core (test seam). A click that ends a gesture already cancelled by
        /// MOVEMENT (sideways scroll / downward) or that ended a drag is swallowed once — the
        /// user scrolled the strip, they didn't tap a hero. The flag resets on the next down.
        /// </summary>
        internal void HandleStripClick(string heroId)
        {
            if (_suppressStripClick)
            {
                _suppressStripClick = false;
                return;
            }
            OnOwnedHeroTapped(heroId);
        }

        /// <summary>
        /// Tap on a strip item: a lineup hero is selected (field ring + context popup at its pawn).
        /// A hero NOT in the lineup is no longer added by tap (user decision
        /// 2026-10-07 — tap-add landed in slots outside the camera view); adding =
        /// drag the item onto the field (CompleteListDrop).
        /// </summary>
        internal void OnOwnedHeroTapped(string heroId)
        {
            if (_mode == FormationMode.TacticEdit) return;
            if (_draft.Contains(heroId)) SelectHero(heroId);
        }

        /// <summary>
        /// List → field drop result (spec §8.3): add the hero at the dropped sim
        /// position (outside the zone = rejected; overlap-resolved by Formation_MinSpacing, §8.3),
        /// spawn its pawn — NO auto-select / popup (UE 2026-07-06 "placement and edit entry are
        /// separate", spec §8.3). Heroes already in the lineup are ignored (moved on the field instead).
        /// </summary>
        internal bool CompleteListDrop(string heroId, float simX, float simY)
        {
            if (_mode == FormationMode.TacticEdit || string.IsNullOrEmpty(heroId)) return false;
            if (_draft.Contains(heroId)) return false;
            if (_draft.IsFull)
            {
                SetStatus(LineupFullText);
                return false;
            }

            // §8.3: a new drop outside the zone is rejected (preview despawned by the caller's
            // EndListDrag); inside → nearest non-overlapping point (Formation_MinSpacing).
            var drop = new SimVec2(simX, simY);
            if (!FormationMath.IsInZone(drop, _zone)) return false;
            SimVec2 placed = ResolveDrop(drop, excludeHeroId: null);

            HeroInfo hero = _heroes?.Get(heroId);
            LineupEntryData entry = _draft.Add(_data, hero, placed.X, placed.Y, _zone);
            if (entry == null) return false;

            if (_stage != null)
            {
                // The drag preview pawn becomes the lineup pawn in place (no despawn/respawn pop);
                // without a preview (test seam / no field) spawn normally.
                if (_stage.CommitPreview(entry) == null) _stage.SpawnPawn(entry, _data, _heroes);
            }
            SyncNameLabels();
            OnDraftChanged();
            return true;
        }

        // ── Owned list → field drag (spec §8.3, user decision 2026-10-07) ──
        // Gesture transitions live in ListDragGesture (pure, tested). Down on an item
        // = Pending (no capture: horizontal moves keep scrolling the bottom strip). Moving
        // ≥ threshold mostly UPWARD toward the field (or leaving the strip upward) starts the drag →
        // capture the pointer + spawn the hero's REAL preview pawn on the stage
        // (match-ui §13.14: no ghost). Each move: event panel pos → screen → sim
        // (TryDragSim) → move the preview; hidden while over UI / off the ground.
        // Up with a valid point = commit (draft add + preview becomes the lineup
        // pawn); anywhere else / cancel / capture loss / leave while Pending /
        // button no longer held / Esc / hide / Dispose = preview despawned, no change.

        private static string HeroIdAt(VisualElement from, VisualElement stopAt)
        {
            for (VisualElement e = from; e != null && e != stopAt; e = e.parent)
            {
                if (e.ClassListContains(ItemClass)) return e.userData as string;
            }
            return null;
        }

        private void OnListPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0) // primary button / touch only
            {
                EndListDrag();
                _suppressStripClick = false;
                return;
            }
            ApplyStripDown(evt.pointerId, HeroIdAt(evt.target as VisualElement, _ownedStrip), evt.position);
        }

        /// <summary>Strip pointer-down core (test seam): resets click suppression, arms the gesture.</summary>
        internal void ApplyStripDown(int pointerId, string heroId, UnityEngine.Vector2 panelPos)
        {
            EndListDrag();
            _suppressStripClick = false; // a new press: its own click decides
            if (_mode == FormationMode.TacticEdit || string.IsNullOrEmpty(heroId)) return;
            _drag.Arm(pointerId, heroId, panelPos);
        }

        private void OnListPointerMove(PointerMoveEvent evt)
        {
            bool primaryHeld = (evt.pressedButtons & 1) != 0; // mouse left / touch contact / pen tip
            if (ApplyStripMove(evt.pointerId, evt.position, primaryHeld)) evt.StopPropagation();
        }

        /// <summary>
        /// Strip pointer-move core (test seam). true = a drag is (now) in progress — the caller
        /// stops propagation. A movement-cancelled gesture swallows the following ClickEvent.
        /// </summary>
        internal bool ApplyStripMove(int pointerId, UnityEngine.Vector2 pos, bool primaryHeld)
        {
            switch (_drag.Move(pointerId, pos, primaryHeld))
            {
                case ListDragMove.Ignored:
                case ListDragMove.Waiting:
                    return false;

                case ListDragMove.Cancelled: // horizontal (= scroll) / downward intent, or the up was missed
                    _suppressStripClick = primaryHeld; // moved while held → the release is not a tap
                    EndListDrag();
                    return false;

                case ListDragMove.StartDrag:
                    if (!TryConfirmListDrag()) return false;
                    break;
            }

            UpdateDragPreview(pos);
            return true;
        }

        private bool TryConfirmListDrag()
        {
            if (!BeginListDrag())
            {
                EndListDrag(); // refused (in lineup / full / unknown hero)
                return false;
            }
            _drag.ConfirmDrag();
            return true;
        }

        private void OnListPointerUp(PointerUpEvent evt)
        {
            if (_drag.Phase == ListDragPhase.Idle || evt.pointerId != _drag.PointerId) return;

            UnityEngine.Vector2 panelPos = evt.position;
            bool wasDragging = _drag.Up(evt.pointerId, out string heroId); // gesture → Idle
            if (wasDragging)
            {
                evt.StopPropagation();
                _suppressStripClick = true; // a drag's release is never a tap
                // Commit BEFORE EndListDrag: CompleteListDrop turns the preview into the lineup pawn.
                if (TryDragSim(panelPos, out SimVec2 sim, out bool overFieldArea))
                {
                    CompleteListDrop(heroId, sim.X, sim.Y);
                }
                else if (overFieldArea)
                {
                    SetStatus("필드 바닥 위에 놓아 주세요."); // over the field but the ray missed the ground
                }
            }
            EndListDrag(); // releases capture + despawns any uncommitted preview (a plain tap → ClickEvent)
        }

        private void OnListPointerCancel(PointerCancelEvent evt) => EndListDrag();

        // Only OUR capture loss cancels — a child (the inner ScrollView) losing its own capture must not.
        private void OnListPointerCaptureOut(PointerCaptureOutEvent evt)
        {
            if (evt.target == _ownedStrip) EndListDrag();
        }

        // Leaving the strip while Pending (not captured): upward with the button held = start the
        // drag (the strip is short); otherwise end the arm, so a missed up can't leave it alive.
        private void OnListPointerLeave(PointerLeaveEvent evt)
        {
            if (evt.target != _ownedStrip) return; // not a child's leave
            UnityEngine.Vector2 pos = evt.position;
            switch (_drag.Leave(evt.pointerId, pos, (evt.pressedButtons & 1) != 0))
            {
                case ListDragMove.StartDrag:
                    if (TryConfirmListDrag()) UpdateDragPreview(pos);
                    break;
                case ListDragMove.Cancelled:
                    _suppressStripClick = true; // left the strip mid-press: not a tap
                    EndListDrag();
                    break;
            }
        }

        private bool BeginListDrag()
        {
            string dragHeroId = _drag.HeroId;
            if (_draft.Contains(dragHeroId)) return false; // lineup heroes are moved on the field
            if (_draft.IsFull)
            {
                SetStatus(LineupFullText);
                return false;
            }

            if (_heroes?.Get(dragHeroId) == null) return false;

            ClosePopup(); // drag start closes the context popup (spec §8.3)

            // The real pawn (class color) — hidden until the first valid point; not a field token yet.
            if (_stage != null) _stage.SpawnPreviewPawn(dragHeroId, _data, _heroes);
            SyncNameLabels(); // the preview pawn shows its head label too

            if (_ownedStrip != null && _ownedStrip.panel != null) // no panel (EditMode) = nothing to capture
            {
                _capturedPointerId = _drag.PointerId;
                _ownedStrip.CapturePointer(_capturedPointerId);
            }
            return true;
        }

        // Per move while dragging — allocation-free (structs + delegate call only).
        private void UpdateDragPreview(UnityEngine.Vector2 panelPos)
        {
            if (_stage == null) return;
            if (TryDragSim(panelPos, out SimVec2 sim, out _))
            {
                // Follows the pointer out of the zone (no clamp); outside = "drop removes" look (§8.3).
                _stage.MovePreview(sim.X, sim.Y, dropInvalid: !FormationMath.IsInZone(sim, _zone));
            }
            else
            {
                _stage.SetPreviewVisible(false);
            }
        }

        /// <summary>
        /// Event panel position → (unclamped) sim point, valid only when the pointer
        /// is inside #field-area, not over real UI, and its ray hits the ground
        /// (ListDragGesture.PreviewVisible). The screen point always comes from the
        /// EVENT (panel → screen), never a later device read.
        /// </summary>
        private bool TryDragSim(UnityEngine.Vector2 panelPos, out SimVec2 sim, out bool overFieldArea)
        {
            sim = default;
            overFieldArea = _fieldArea != null && _fieldArea.worldBound.Contains(panelPos);
            if (!overFieldArea || _field == null) return false;

            UnityEngine.Vector2 screen = PanelCoords.PanelToScreen(Root.panel, panelPos);
            bool overUi = _field.IsPointerOverUi != null && _field.IsPointerOverUi(screen);
            bool rayHit = !overUi && _field.TryScreenToSim(screen, out sim);
            return ListDragGesture.PreviewVisible(overFieldArea, overUi, rayHit);
        }

        // Idempotent; every drag end path lands here. Gesture + capture state are cleared
        // BEFORE ReleasePointer so the resulting PointerCaptureOutEvent finds nothing to cancel,
        // and any uncommitted preview pawn is despawned (never left behind).
        private void EndListDrag()
        {
            _drag.End();
            int pointerId = _capturedPointerId;
            _capturedPointerId = -1;

            if (_stage != null && _stage.PreviewHeroId != null)
            {
                _stage.CancelPreview();
                SyncNameLabels(); // drop the preview's label
            }
            if (pointerId >= 0 && _ownedStrip != null && _ownedStrip.HasPointerCapture(pointerId))
            {
                _ownedStrip.ReleasePointer(pointerId);
            }
        }

        // ── Selection / per-hero panel ───────────────────────────────────

        /// <summary>
        /// Select a lineup hero = selection ring + context popup next to its pawn (spec §8.4).
        /// null (or a hero not in the lineup) = deselect + close the popup.
        /// </summary>
        internal void SelectHero(string heroId)
        {
            _selectedHeroId = heroId != null && _draft.Contains(heroId) ? heroId : null;
            if (_field != null) _field.SetSelected(_selectedHeroId);
            RefreshHeroPanel();
            _popupOpen = _selectedHeroId != null;
            SetDisplay(_popup, _popupOpen);
            if (_popupOpen) PositionPopup();
            RebindOwned();
        }

        /// <summary>Close the context popup + deselect (✕, empty-field click, drag start, Esc, hide).</summary>
        internal void ClosePopup()
        {
            if (!_popupOpen && _selectedHeroId == null) return;
            SelectHero(null);
        }

        internal bool IsPopupOpen => _popupOpen;

        private void OnPopupGeometryChanged(GeometryChangedEvent evt)
        {
            if (_popupOpen) PositionPopup(); // popup measured / window resized
        }

        // Pawn world → screen (field camera) → panel → formation-root local; placed by the pure
        // PopupPlacement inside the field area (between the top bar and the bottom strip).
        private void PositionPopup()
        {
            if (_popup == null || _formationRoot == null || _fieldArea == null) return;
            // Anchor = pawn BODY centre, not the feet (spec §8.4 "centred on the pawn").
            if (!TryGetHeroAnchor(_selectedHeroId, PopupAnchorHeightM, out UnityEngine.Vector2 anchorPanel)) return;

            UnityEngine.Vector2 anchor = _formationRoot.WorldToLocal(anchorPanel);
            float w = _popup.resolvedStyle.width;
            float h = _popup.resolvedStyle.height;
            var size = new UnityEngine.Vector2(
                float.IsNaN(w) || w <= 0f ? FallbackPopupSize.x : w,
                float.IsNaN(h) || h <= 0f ? FallbackPopupSize.y : h);

            UnityEngine.Vector2 pos = PopupPlacement.Place(anchor, size, _fieldArea.layout);
            _popup.style.left = pos.x;
            _popup.style.top = pos.y;
        }

        // Hero's pawn (lineup pawn, drag preview, or a non-pawn token) + heightM → panel position.
        private bool TryGetHeroAnchor(string heroId, float heightM, out UnityEngine.Vector2 panelPos)
        {
            panelPos = default;
            if (heroId == null || _field == null || Root.panel == null) return false;

            UnityEngine.Vector3 world = default;
            bool found = _stage != null && _stage.TryGetPawnWorld(heroId, out world);
            if (!found) found = _field.TryGetTokenWorld(heroId, out world);
            if (!found) return false;

            world.y += heightM;
            if (!_field.TryWorldToScreen(world, out UnityEngine.Vector2 screen)) return false;
            panelPos = PanelCoords.ScreenToPanel(Root.panel, screen);
            return true;
        }

        // ── Head name labels (spec §8.3: name + ally accent + class-colored name) ──

        // Labels for every lineup hero + the drag preview. Called on draft / preview changes.
        private void SyncNameLabels()
        {
            if (_nameLayer == null) return;

            _labelIdsBuffer.Clear();
            foreach (KeyValuePair<string, Label> pair in _nameLabels)
            {
                if (!WantsLabel(pair.Key)) _labelIdsBuffer.Add(pair.Key);
            }
            for (int i = 0; i < _labelIdsBuffer.Count; i++)
            {
                _nameLabels[_labelIdsBuffer[i]].RemoveFromHierarchy();
                _nameLabels.Remove(_labelIdsBuffer[i]);
            }

            for (int i = 0; i < _draft.Heroes.Count; i++) EnsureLabel(_draft.Heroes[i]?.HeroId);
            if (_stage != null) EnsureLabel(_stage.PreviewHeroId);
        }

        private bool WantsLabel(string heroId) =>
            _draft.Contains(heroId) || (_stage != null && _stage.PreviewHeroId == heroId);

        private void EnsureLabel(string heroId)
        {
            if (string.IsNullOrEmpty(heroId) || _nameLabels.ContainsKey(heroId)) return;

            HeroInfo hero = _heroes?.Get(heroId);
            (string name, string classId, _) = hero != null ? Describe(hero) : (heroId, null, null);
            var label = new Label(name) { name = "pawn-label-" + heroId, pickingMode = PickingMode.Ignore };
            label.AddToClassList("pawn-label");
            string cls = UiStyleClasses.ClassClass(classId);           // "cls-warrior" → "name-cls-warrior"
            if (cls != null) label.AddToClassList("name-" + cls);
            label.style.display = DisplayStyle.None;                  // shown by the first update tick
            _nameLayer.Add(label);
            _nameLabels[heroId] = label;
        }

        // Every frame (scheduler): follow the pawns. Allocation-free (struct math + style writes).
        private void UpdateNameLabels()
        {
            if (_nameLayer == null) return;
            foreach (KeyValuePair<string, Label> pair in _nameLabels)
            {
                Label label = pair.Value;
                if (TryGetHeroAnchor(pair.Key, PawnLabelHeightM, out UnityEngine.Vector2 panelPos))
                {
                    UnityEngine.Vector2 local = _nameLayer.WorldToLocal(panelPos);
                    label.style.left = local.x;
                    label.style.top = local.y;
                    label.style.display = DisplayStyle.Flex;
                }
                else
                {
                    label.style.display = DisplayStyle.None; // hidden preview / behind the camera
                }
            }
        }

        private void RefreshHeroPanel()
        {
            LineupEntryData entry = _draft.Find(_selectedHeroId);
            _tacticList?.Clear();
            if (entry == null) return;

            HeroInfo hero = _heroes?.Get(entry.HeroId);
            (string name, string classId, string className) = hero != null ? Describe(hero) : (entry.HeroId, null, UnsetLabel);
            if (_hpName != null) _hpName.text = name;
            if (_hpClass != null)
            {
                _hpClass.text = className;
                if (_appliedClassClass != null) _hpClass.RemoveFromClassList(_appliedClassClass);
                _appliedClassClass = UiStyleClasses.ClassClass(classId);
                if (_appliedClassClass != null) _hpClass.AddToClassList(_appliedClassClass);
            }

            _rolePosition?.SetValueWithoutNotify(OrUnset(entry.RolePosition));
            _roleTarget?.SetValueWithoutNotify(OrUnset(entry.RoleTarget));
            _roleReaction?.SetValueWithoutNotify(OrUnset(entry.RoleReaction));

            // Tactics stay editable in every mode (spec §8.1). TODO S6: disable rows for dead heroes.
            if (entry.TacticSlots == null || _tacticList == null) return;
            for (int pos = 0; pos < entry.TacticSlots.Count; pos++)
            {
                TacticSlotData slot = entry.TacticSlots[pos];
                if (slot == null) continue;
                VisualElement row = MakeTacticRow();
                row.userData = pos;
                BindTacticRow(row, slot);
                _tacticList.Add(row);
            }
        }

        private VisualElement MakeTacticRow()
        {
            if (_rowTree == null)
            {
                Log.Error("FormationScreen: TacticSlotRow UXML is not assigned in UiScreenCatalog.");
                var fallback = new VisualElement();
                fallback.AddToClassList(RowClass);
                return fallback;
            }
            TemplateContainer container = _rowTree.Instantiate();
            VisualElement row = container.Q(className: RowClass) ?? container;
            row.RemoveFromHierarchy();
            return row;
        }

        private void BindTacticRow(VisualElement row, TacticSlotData slot)
        {
            row.Q<Toggle>("slot-enabled")?.SetValueWithoutNotify(slot.Enabled);

            DropdownField cond = row.Q<DropdownField>("slot-condition");
            if (cond != null)
            {
                cond.choices = _conditionLabels;
                cond.SetValueWithoutNotify(LabelFor(_conditionIds, _conditionLabels, slot.ConditionId));
            }

            DropdownField target = row.Q<DropdownField>("slot-target");
            if (target != null)
            {
                target.choices = _targetChoices;
                target.SetValueWithoutNotify(string.IsNullOrEmpty(slot.ConditionTarget)
                    ? nameof(TacticTarget.Self) // ResolveSlot fallback
                    : slot.ConditionTarget);
            }

            row.Q<IntegerField>("slot-param")?.SetValueWithoutNotify(slot.ConditionParam);

            DropdownField action = row.Q<DropdownField>("slot-action");
            if (action != null)
            {
                action.choices = _actionLabels;
                action.SetValueWithoutNotify(LabelFor(_actionIds, _actionLabels, slot.ActionId));
            }

            UpdateRowConditionState(row, slot.ConditionId);
        }

        // ConditionId 0 = 항상 → target/param are meaningless.
        private static void UpdateRowConditionState(VisualElement row, int conditionId)
        {
            bool hasCondition = conditionId != 0;
            row.Q("slot-target")?.SetEnabled(hasCondition);
            row.Q("slot-param")?.SetEnabled(hasCondition);
        }

        // ── Field events ─────────────────────────────────────────────────

        // Short click on a pawn (FormationField fires on release, not press) → popup.
        private void OnTokenSelected(string heroId)
        {
            if (!_draft.Contains(heroId)) return; // e.g. enemy preview tokens (S5)
            SelectHero(heroId);
        }

        // Relocation drag started → close the popup + deselect (re-open only by clicking again, §8.4).
        private void OnTokenDragStarted(string heroId) => ClosePopup();

        private void OnTokenMoved(string heroId, float x, float y)
        {
            bool overList = false;
            if (_field != null && _ownedPanel != null && Root.panel != null &&
                _ownedPanel.resolvedStyle.display != DisplayStyle.None)
            {
                UnityEngine.Vector2 panelPos = PanelCoords.ScreenToPanel(Root.panel, _field.LastReleaseScreenPos);
                overList = _ownedPanel.worldBound.Contains(panelPos);
            }
            HandleRelocationDrop(heroId, x, y, overList);
        }

        /// <summary>
        /// Field relocation drop (unclamped sim, meta-ui §8.3): released on the bottom owned
        /// strip or outside the zone = removed from the lineup (like 제외); inside = nearest
        /// non-overlapping point, the pawn snaps there. No auto-select. Internal = test seam.
        /// </summary>
        internal void HandleRelocationDrop(string heroId, float x, float y, bool droppedOnOwnedList)
        {
            if (!_draft.Contains(heroId)) return;

            var drop = new SimVec2(x, y);
            if (droppedOnOwnedList || !FormationMath.IsInZone(drop, _zone))
            {
                RemoveHero(heroId);
                return;
            }

            SimVec2 placed = ResolveDrop(drop, excludeHeroId: heroId);
            if (!_draft.Move(heroId, placed.X, placed.Y)) return;
            if (_stage != null) _stage.MovePawn(heroId, placed.X, placed.Y); // snap to the resolved point
            OnDraftChanged();
        }

        // Overlap avoidance (§8.3): others = every other lineup hero; reused buffer (no per-drop list).
        private SimVec2 ResolveDrop(SimVec2 drop, string excludeHeroId)
        {
            _othersBuffer.Clear();
            IReadOnlyList<LineupEntryData> heroes = _draft.Heroes;
            for (int i = 0; i < heroes.Count; i++)
            {
                LineupEntryData e = heroes[i];
                if (e == null || e.HeroId == excludeHeroId) continue;
                _othersBuffer.Add(new SimVec2(e.PosX, e.PosY));
            }
            FormationMath.ResolveNonOverlapping(drop, _othersBuffer, _minSpacing, _zone, out SimVec2 placed);
            return placed;
        }

        // ── Edits ────────────────────────────────────────────────────────

        private void OnRolePositionChanged(ChangeEvent<string> evt) => SetRole(RoleAxis.Position, evt.newValue);
        private void OnRoleTargetChanged(ChangeEvent<string> evt) => SetRole(RoleAxis.Target, evt.newValue);
        private void OnRoleReactionChanged(ChangeEvent<string> evt) => SetRole(RoleAxis.Reaction, evt.newValue);

        private void SetRole(RoleAxis axis, string value)
        {
            if (_draft.SetRole(_selectedHeroId, axis, value)) OnDraftChanged();
        }

        private void OnStanceChanged(ChangeEvent<string> evt)
        {
            int i = _stanceLabels.IndexOf(evt.newValue);
            if (i >= 0 && _draft.SetStance(_stanceValues[i])) OnDraftChanged();
        }

        // Event callbacks only unwrap the event; the Apply* cores are internal so
        // EditMode tests (no panel = no event dispatch) can drive them directly.
        private void OnTacticDropdownChanged(ChangeEvent<string> evt)
        {
            if (evt.target is DropdownField dd) ApplyTacticDropdown(dd, evt.newValue); // ignore inner text-field string events
        }

        private void OnTacticToggleChanged(ChangeEvent<bool> evt)
        {
            if (evt.target is Toggle toggle) ApplyTacticToggle(toggle, evt.newValue);
        }

        private void OnTacticIntChanged(ChangeEvent<int> evt)
        {
            if (evt.target is IntegerField field) ApplyTacticInt(field, evt.newValue);
        }

        internal void ApplyTacticDropdown(DropdownField dd, string newValue)
        {
            int pos = RowPosition(dd, out VisualElement row);
            if (pos < 0) return;

            bool changed = false;
            switch (dd.name)
            {
                case "slot-condition":
                {
                    int i = _conditionLabels.IndexOf(newValue);
                    if (i < 0) return;
                    int id = _conditionIds[i];
                    changed = _draft.SetSlotCondition(_selectedHeroId, pos, id);
                    UpdateRowConditionState(row, id);
                    IntegerField param = row.Q<IntegerField>("slot-param");
                    if (param != null && changed)
                    {
                        int clamped = ClampParam(id, param.value); // HP condition → 0..100
                        if (clamped != param.value)
                        {
                            param.SetValueWithoutNotify(clamped);
                            _draft.SetSlotParam(_selectedHeroId, pos, clamped);
                        }
                    }
                    break;
                }
                case "slot-target":
                    changed = _draft.SetSlotTarget(_selectedHeroId, pos, newValue);
                    break;
                case "slot-action":
                {
                    int i = _actionLabels.IndexOf(newValue);
                    if (i < 0) return;
                    changed = _draft.SetSlotAction(_selectedHeroId, pos, _actionIds[i]);
                    break;
                }
            }
            if (changed) OnDraftChanged();
        }

        internal void ApplyTacticToggle(Toggle toggle, bool newValue)
        {
            if (toggle == null || toggle.name != "slot-enabled") return;
            int pos = RowPosition(toggle, out _);
            if (pos >= 0 && _draft.SetSlotEnabled(_selectedHeroId, pos, newValue)) OnDraftChanged();
        }

        internal void ApplyTacticInt(IntegerField field, int newValue)
        {
            if (field == null || field.name != "slot-param") return;
            int pos = RowPosition(field, out _);
            if (pos < 0) return;

            LineupEntryData entry = _draft.Find(_selectedHeroId);
            int conditionId = entry != null && pos < entry.TacticSlots.Count ? entry.TacticSlots[pos].ConditionId : 0;
            int value = ClampParam(conditionId, newValue);
            if (value != newValue) field.SetValueWithoutNotify(value);
            if (_draft.SetSlotParam(_selectedHeroId, pos, value)) OnDraftChanged();
        }

        private int ClampParam(int conditionId, int value)
        {
            int max = _conditionCategories.TryGetValue(conditionId, out string cat) && cat == HpCategory ? HpParamMax : ParamMax;
            return Math.Clamp(value, 0, max);
        }

        // 제외 button (popup). Internal = test seam for the real button path.
        internal void OnRemoveClicked()
        {
            if (_selectedHeroId == null || _mode == FormationMode.TacticEdit) return;
            RemoveHero(_selectedHeroId);
        }

        private bool CanRemove(string heroId) => _mode != FormationMode.TacticEdit && _draft.Contains(heroId);

        // Shared by 제외 and out-of-zone / onto-the-strip drops (§8.3):
        // draft remove + pawn despawn + its label + popup closed if it was that hero's + dirty.
        private void RemoveHero(string heroId)
        {
            if (!CanRemove(heroId) || !_draft.Remove(heroId)) return;

            if (_stage != null) _stage.DespawnPawn(heroId);
            if (_selectedHeroId == heroId) ClosePopup();
            SyncNameLabels();
            OnDraftChanged();
        }

        private void OnDraftChanged()
        {
            SetStatus(string.Empty);
            RefreshTitle();
            RebindOwned(); // in-lineup / full state
        }

        // ── Tabs / primary / back ────────────────────────────────────────

        internal void OnTabClicked(int index)
        {
            if (index == _presetIndex) return;

            if (_mode == FormationMode.DeckEdit && _draft.IsDirty)
            {
                ConfirmThen("프리셋 전환", "저장 안 한 변경이 있습니다. 저장 없이 전환할까요?", "전환", () => LoadPreset(index));
                return;
            }
            // Setup: tabs reload immediately (transient edits, spec §8.5). TODO S5: empty preset → AutoFill.
            LoadPreset(index);
        }

        internal void OnPrimaryClicked()
        {
            if (_mode == FormationMode.DeckEdit)
            {
                SaveDraft();
                return;
            }
            if (_onPrimary == null)
            {
                Log.Warn($"FormationScreen: no primary action wired for mode {_mode} (S5/S6).");
                return;
            }
            _onPrimary(_draft.ToPreset());
        }

        private void SaveDraft()
        {
            if (_presets == null)
            {
                Log.Error("FormationScreen: IDeckPresets missing — cannot save.");
                return;
            }
            if (_draft.Count == 0)
            {
                SetStatus("영웅을 1명 이상 배치해야 저장할 수 있습니다.");
                return;
            }

            // IDeckPresets.Save is void and rejects silently (out-of-range index / null preset), so verify
            // the stored copy before claiming success; on failure the draft stays dirty.
            int expected = _draft.Count;
            _presets.Save(_presetIndex, _draft.ToPreset()); // deep copy stored; fires Changed → RefreshTabs

            DeckPresetData stored = _presets.IsValid(_presetIndex) ? _presets.Get(_presetIndex) : null;
            if (stored?.Heroes == null || stored.Heroes.Count != expected)
            {
                Log.Error($"FormationScreen: saving preset {_presetIndex} failed (stored copy missing or " +
                    $"hero count {stored?.Heroes?.Count ?? 0} != {expected}).");
                SetStatus("저장에 실패했습니다.");
                return;
            }

            _draft.MarkClean();
            RefreshTitle();
            SetStatus("저장했습니다.");
        }

        // ── Test seams (EditMode: no panel → no UITK event dispatch) ─────
        internal FormationDraft Draft => _draft;
        internal int PresetIndex => _presetIndex;
        internal string SelectedHeroId => _selectedHeroId;
        internal string StatusText => _status?.text;
        internal VisualElement TacticList => _tacticList;
        internal ListDragPhase ListDragPhase => _drag.Phase;

        internal int NameLabelCount => _nameLabels.Count;

        /// <summary>Test seam: down on <paramref name="heroId"/> + a confirmed upward drag (no panel in EditMode).</summary>
        internal bool StartListDragForTest(string heroId, int pointerId = 1)
        {
            EndListDrag();
            _drag.Arm(pointerId, heroId, UnityEngine.Vector2.zero);
            if (_drag.Move(pointerId, new UnityEngine.Vector2(0f, -100f), true) != ListDragMove.StartDrag ||
                !BeginListDrag())
            {
                EndListDrag();
                return false;
            }
            _drag.ConfirmDrag();
            return true;
        }

        private void OnBackClicked() => _requestBack?.Invoke(); // → UiRoot.HandleBack → OnBackRequested

        private void ConfirmThen(string title, string body, string okLabel, Action onOk)
        {
            if (_modal == null)
            {
                Log.Error("FormationScreen: ModalLayer missing — confirm skipped, action cancelled.");
                return;
            }
            _modal.ShowConfirm(title, body, okLabel, "취소", onOk); // false = a modal is already open; ignore
        }

        // ── Helpers ──────────────────────────────────────────────────────

        private (string name, string classId, string className) Describe(HeroInfo hero)
        {
            CharacterData ch = _data?.GetById<CharacterData>(hero.Genetic.CharacterId);
            string name = !string.IsNullOrEmpty(hero.DisplayName) ? hero.DisplayName : ch?.DisplayName;
            string classId = ch?.ClassId;
            HeroClassData cls = string.IsNullOrEmpty(classId) ? null : _data.GetByKey<HeroClassData>(classId);
            string className = cls != null && !string.IsNullOrEmpty(cls.DisplayName) ? cls.DisplayName : classId ?? UnsetLabel;
            return (string.IsNullOrEmpty(name) ? hero.HeroId : name, classId, className);
        }

        private static int RowPosition(VisualElement from, out VisualElement row)
        {
            for (VisualElement e = from; e != null; e = e.parent)
            {
                if (!e.ClassListContains(RowClass)) continue;
                row = e;
                return e.userData is int pos ? pos : -1;
            }
            row = null;
            return -1;
        }

        // Unknown id (data drift) shows as "#id" without becoming a choice.
        private static string LabelFor(List<int> ids, List<string> labels, int id)
        {
            int i = ids.IndexOf(id);
            return i >= 0 ? labels[i] : "#" + id;
        }

        // DropdownField maps value -> index by text, so labels must be unique.
        private static string UniqueLabel(List<string> existing, string label, int id) =>
            existing.Contains(label) ? $"{label} #{id}" : label;

        private static string OrUnset(string s) => string.IsNullOrEmpty(s) ? UnsetLabel : s;

        private void SetStatus(string text)
        {
            if (_status != null) _status.text = text;
        }

        private static void SetText(VisualElement parent, string labelName, string text)
        {
            Label label = parent.Q<Label>(labelName);
            if (label != null) label.text = text;
        }

        private static void SetDisplay(VisualElement element, bool visible)
        {
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
