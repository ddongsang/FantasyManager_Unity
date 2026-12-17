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
        public ToastLayer Toast;                // shared toast (spec §19); null = warn + no-op

        public Action RequestBack;             // ← button → UiRoot.HandleBack (goes through OnBackRequested)
        public Action Close;                    // unconditional close after a confirmed leave (DeckEdit = Stack.Pop)

        // S5/S6 seams — unused in DeckEdit.
        public Action<DeckPresetData> OnPrimary; // Setup = 전투 시작 (MatchLauncher.StartBattle), TacticEdit = 준비 완료
        public DeckPresetData InitialDraft;      // TacticEdit start draft (S6); DeckEdit/Setup load from Presets
        public int InitialPresetIndex = -1;      // DeckEdit/Setup opening tab; -1 = Presets.LastUsedIndex (S5)
        public int MatchSeed;                    // Setup: enemy preview = MatchAssembler.PickEnemyDeck(seed) (S5)

        // S6 TacticEdit only (null in the other modes).
        public IReadOnlyList<(string heroId, UnityEngine.Transform t)> LiveTokens; // living ally HeroViews (select-only tokens)
        public Action<DeckPresetData> OnDraftChanged; // after EVERY draft edit (copy) → MatchController.ApplyPlayerTactics

        // Deck leader, TacticEdit only (deck-leader §6.3 / §8.1 / §8.2): the match's current Team0 leader id (read on every
        // refresh), the leader command (MatchController.SetLeader) and the one-shot "leader fell, auto-replaced" flag
        // (MatchController.LeaderAutoReplaced, read once when the screen opens → toast). Null = no window (leader UI follows the draft).
        public Func<string> LeaderId;
        public Func<string, bool> SetLeader;
        public Func<bool> LeaderAutoReplaced;

        // map-terrain §4.5/§7.3/§6.4: the match's SimMap for the waypoint snap (§4.3), the route line shape and the
        // blocked-cell placement. Null = open map (the lobby DeckEdit always). Setup = MatchLauncher.Map, TacticEdit =
        // MatchController.Map (the same instance, §6.2 ✅N7).
        public SimMap Map;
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
        // TacticEdit (team-tactics §8.4, 2026-11-16): the label's bottom edge sits this many SCREEN pixels above the battle
        // HP bar's top edge (projected). TODO tune at the Play Mode smoke.
        private const float TacticEditLabelGapPx = 8f;
        private const float MarkerAnchorHeightM = 0.5f;  // × anchor = pole middle (RouteStyle.MarkerPickLiftM)
        private const float PopupAnchorHeightM = 0.9f;  // popup anchor = capsule body centre (1.8 m capsule)
        private static readonly UnityEngine.Vector2 FallbackPopupSize = new(520f, 480f); // before first layout
        private const string AlwaysLabel = "항상";       // ConditionId 0
        private const string NoActionLabel = "없음";     // ActionId 0 (empty slot)
        private const string UnsetLabel = "-";
        // TeamInstructionTable categories (team-tactics §2.2) — one per tactic dropdown (§8).
        private const string MoveTacticCategory = "Move";
        private const string OpTacticCategory = "Op";
        private const int ParamMax = 100000;
        private const int HpParamMax = 100;              // HP = percent (combat-ai §7.3)
        private const string HpCategory = "HP";

        // TacticEdit: the popup stays below the uGUI HUD header (round / countdown / speed), spec §8.8/§8.9.
        private const float TacticEditTopInsetPx = 120f; // TODO 스모크 튜닝 (HUD 헤더 높이, panel px)

        private const float DefaultMinSpacing = 80f;
        private const float WheelStepPx = 40f;            // strip scroll per wheel delta unit (TODO tuning)
        private const string ItemClass = "lineup-item";
        private const string RowClass = "tactic-row";
        private const string FollowMarkName = "pawn-label-follow"; // hero-roster §12.4: ◎/△ line on ally name labels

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
        private readonly Action<DeckPresetData> _draftChangedCallback; // TacticEdit live apply (S6)
        private readonly List<EnemyPreviewSlot> _enemyPreview = new(5); // Setup enemy preview pawns (ids/chars)
        private bool _primaryLocked;            // TacticEdit 준비 완료 pressed once (double-click guard)
        private readonly Dictionary<string, HeroView> _liveViews = new(); // TacticEdit: heroId → battle HeroView (HP bar anchor)
        private readonly HashSet<string> _liveAllyIds = new();// TacticEdit: living ally ids (= LiveTokens) → who gets a name label
        private bool _liveTokensAttached;      // TacticEdit: stage.AttachLiveTokens done → Detach on Dispose
        private bool _cameraOnly;              // TacticEdit: stage.ActivateCameraOnly done → DeactivateCameraOnly on Dispose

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
        private readonly Dictionary<string, VisualElement> _nameLabels = new();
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
        private readonly DropdownField _tacticMove;  // team-tactics §8: 기동 slot
        private readonly DropdownField _tacticOp;    // 운영 slot
        private readonly DropdownField _tacticLeader; // deck-leader §8.1: 리더 slot
        private readonly DescRowView[] _descRows = new DescRowView[3]; // §8.1.1: 기동 / 운영 / 리더 description rows
        private readonly VisualElement _leaderChip;  // crown-only chip, parented to the leader hero's name label (§8.4)
        private readonly VisualElement _leaderChipIcon;
        // Deck leader (deck-leader §8.1): popup effect line + the leader dropdown's current items.
        private readonly Label _hpLeaderEffect;
        private List<LeaderOption> _leaderOptions = new();
        private readonly Func<string> _leaderId;                      // TacticEdit only
        private readonly Func<string, bool> _setLeader;               // TacticEdit only
        private readonly ToastLayer _toast;
        private readonly Button _btnPrimary;

        // Waypoint editing (map-terrain §7). Points live in the draft; the stage draws markers + lines.
        private readonly SimMap _map;                                   // null = open map
        private readonly CombatTuning _tuning;                          // arena bounds for WaypointRules.Normalize
        private readonly TeamTacticTuning _tacticTuning;                // ForcedMarch max ratio (personality marks, §12.4)
        private readonly WaypointPickMode _pick = new();
        private readonly Button _btnRoutePick;
        private readonly Button _btnRouteClear;
        private readonly Button _btnMarkerDelete;                       // "×" next to the selected marker (§7.2 ✅M3b)
        private string _markerHeroId;                                   // selected marker: hero + point index (null = none)
        private int _markerIndex = -1;
        private string _markerTokenId;                                  // cached WaypointTokenId (no per-frame string building)
        private readonly Label _fieldHint;                              // the always-on hint line under the field (§7.2 L2)
        private int _lastDragVersion;                                   // FormationField.DragVersion already drawn (M2 coalescing)
        private int _liveRedrawCount;                                   // test seam: live drag redraws done
        private RoutePathPreview _preview;                              // lazy (allocates the nav search buffers)
        private readonly List<SimVec2> _routePoints = new(FormationDraft.MaxWaypoints);
        private readonly List<SimVec2> _routePath = new(8);
        private readonly List<WaypointData> _snapBuffer = new(1);

        // Option lists (built once)
        private readonly List<HeroInfo> _owned = new();
        private readonly List<string> _conditionLabels = new();
        private readonly List<int> _conditionIds = new();
        private readonly Dictionary<int, string> _conditionCategories = new();
        private readonly List<string> _actionLabels = new();
        private readonly List<int> _actionIds = new();
        private readonly List<string> _targetChoices = new(TargetNames);
        private readonly List<string> _positionChoices = new(Enum.GetNames(typeof(PositionBehavior)));
        private readonly List<string> _targetPriorityChoices = new(Enum.GetNames(typeof(TargetPriority)));
        private readonly List<string> _reactionChoices = new(Enum.GetNames(typeof(ReactionPattern)));

        // Team tactic slots (team-tactics §8.5): options from TeamInstructionData; labels = names (+ the weak-Skirmish suffix).
        private TacticOptions _moveOptions = new();
        private TacticOptions _opOptions = new();
        private readonly List<string> _moveLabels = new();
        private readonly List<string> _opLabels = new();
        private bool _skirmishWeak;          // the label lists currently carry the suffix
        private bool _tacticLabelsBuilt;
        private bool _refreshingTactics;     // programmatic choices / value writes must not look like a user edit

        // One description row (deck-leader §8.1.1): the row element, its marker (badge Label / crown element) and its text Label.
        private readonly struct DescRowView
        {
            public readonly VisualElement Row;
            public readonly VisualElement Marker;
            public readonly Label Text;

            public DescRowView(VisualElement row, VisualElement marker, Label text)
            {
                Row = row;
                Marker = marker;
                Text = text;
            }
        }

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
            _toast = args.Toast;
            _map = args.Map;
            _requestBack = args.RequestBack;
            _close = args.Close;
            _onPrimary = args.OnPrimary;
            _draftChangedCallback = _mode == FormationMode.TacticEdit ? args.OnDraftChanged : null;
            _leaderId = _mode == FormationMode.TacticEdit ? args.LeaderId : null;
            _setLeader = _mode == FormationMode.TacticEdit ? args.SetLeader : null;
            _zone = _data != null
                ? PlayerZone.FromData(_data)
                : new PlayerZone(PlayerZone.DefaultXMin, PlayerZone.DefaultXMax, PlayerZone.DefaultYMin, PlayerZone.DefaultYMax);
            // TODO 튜닝: 80 sim ≈ 0.8 m (spec §8.3) — fallback = the CSV value.
            _minSpacing = _data != null ? _data.GetConstant("Formation_MinSpacing", DefaultMinSpacing) : DefaultMinSpacing;
            _tuning = _data != null ? CombatTuning.Resolve(_data) : CombatTuning.Default;
            _tacticTuning = _data != null ? TeamTacticTuning.Resolve(_data) : TeamTacticTuning.Default;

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
            _tacticMove = Require<DropdownField>("tactic-move");
            _tacticOp = Require<DropdownField>("tactic-op");
            _tacticLeader = Require<DropdownField>("tactic-leader");
            _descRows[0] = new DescRowView(Require<VisualElement>("tactic-desc-move"),
                Require<VisualElement>("tactic-desc-move-badge"), Require<Label>("tactic-desc-move-text"));
            _descRows[1] = new DescRowView(Require<VisualElement>("tactic-desc-op"),
                Require<VisualElement>("tactic-desc-op-badge"), Require<Label>("tactic-desc-op-text"));
            _descRows[2] = new DescRowView(Require<VisualElement>("tactic-desc-leader"),
                Require<VisualElement>("tactic-desc-leader-crown"), Require<Label>("tactic-desc-leader-text"));
            _hpLeaderEffect = Require<Label>("hp-leader-effect");
            // Closed box = the hero name only; the list keeps "{name} · {effect}" (deck-leader §8.1). Set once (no event to unbind).
            // The list wraps fallen heroes in a grey rich-text tag (§8.1); the value / choices stay tag-free so lookups work.
            if (_tacticLeader != null)
            {
                _tacticLeader.formatSelectedValueCallback = LeaderClosedText;
                _tacticLeader.formatListItemCallback = LeaderListItemText;
            }
            if (_mode == FormationMode.TacticEdit && args.LiveTokens != null)
            {
                for (int i = 0; i < args.LiveTokens.Count; i++)
                {
                    string liveId = args.LiveTokens[i].heroId;
                    if (string.IsNullOrEmpty(liveId)) continue;
                    _liveAllyIds.Add(liveId);
                    UnityEngine.Transform liveTransform = args.LiveTokens[i].t;
                    // The battle HeroView owns the HP bar the TacticEdit name label sits above (§8.4). One lookup here.
                    if (liveTransform != null && liveTransform.TryGetComponent(out HeroView liveView)) _liveViews[liveId] = liveView;
                }
            }
            // Leader chip = crown icon only, no text, no box (team-tactics §8.4, 2026-11-16); the icon is a USS background image.
            _leaderChip = new VisualElement { name = "leader-chip", pickingMode = PickingMode.Ignore };
            _leaderChip.AddToClassList("pawn-leader-chip");
            _leaderChipIcon = new VisualElement { name = "leader-chip-icon", pickingMode = PickingMode.Ignore };
            _leaderChipIcon.AddToClassList("leader-crown-icon");
            _leaderChip.Add(_leaderChipIcon);
            _btnPrimary = Require<Button>("btn-primary");
            _fieldArea = Require<VisualElement>("field-area");
            _btnRoutePick = Require<Button>("btn-route-pick");
            _btnRouteClear = Require<Button>("btn-route-clear");
            _btnMarkerDelete = Require<Button>("btn-marker-delete");
            SetDisplay(_btnMarkerDelete, false);
            _fieldHint = Require<Label>("field-hint");

            BuildOptionLists();
            ApplyModeLayout();
            SetupOwnedList();
            BuildTabs();
            SetupStaticDropdowns();

            RegisterClick(Require<Button>("btn-back"), OnBackClicked);
            RegisterClick(_btnPrimary, OnPrimaryClicked);
            RegisterClick(_btnRemove, OnRemoveClicked);
            RegisterClick(_btnRoutePick, OnRoutePickClicked);   // map-terrain §7.2 (unbound with the rest in Dispose)
            RegisterClick(_btnRouteClear, OnRouteClearClicked);
            RegisterClick(_btnMarkerDelete, OnMarkerDeleteClicked);
            RegisterClick(Require<Button>("btn-popup-close"), ClosePopup);
            if (_popup != null) RegisterCallback<GeometryChangedEvent>(_popup, OnPopupGeometryChanged);
            if (_formationRoot != null) RegisterCallback<GeometryChangedEvent>(_formationRoot, OnPopupGeometryChanged);
            if (_fieldArea != null) RegisterCallback<GeometryChangedEvent>(_fieldArea, OnFieldAreaGeometryChanged);
            RegisterCallback<ChangeEvent<string>>(_rolePosition, OnRolePositionChanged);
            RegisterCallback<ChangeEvent<string>>(_roleTarget, OnRoleTargetChanged);
            RegisterCallback<ChangeEvent<string>>(_roleReaction, OnRoleReactionChanged);
            RegisterCallback<ChangeEvent<string>>(_tacticMove, OnMoveTacticChanged);   // team-tactics §8.5: same helper pair
            RegisterCallback<ChangeEvent<string>>(_tacticOp, OnOpTacticChanged);       // (released together in Dispose)
            RegisterCallback<ChangeEvent<string>>(_tacticLeader, OnLeaderChanged);     // deck-leader §8.1: same helper pair
            RegisterCallback<ChangeEvent<string>>(_tacticList, OnTacticDropdownChanged);
            RegisterCallback<ChangeEvent<bool>>(_tacticList, OnTacticToggleChanged);
            RegisterCallback<ChangeEvent<int>>(_tacticList, OnTacticIntChanged);
            RegisterCallback<ClickEvent>(_tacticList, OnTacticListClicked); // ▲▼ (one delegated handler)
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
                RegisterCallback<WheelEvent>(_ownedStrip, OnStripWheel, TrickleDown.TrickleDown);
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
                Subscribe(() => field.EmptyFieldClicked += OnEmptyFieldClicked, () => field.EmptyFieldClicked -= OnEmptyFieldClicked);
            }

            // Head name labels follow the pawns every frame (drags, camera blend). Runs only while
            // the screen is in a panel; paused on hide. One scheduled item, allocation-free tick.
            // The same tick polls the field's right click (waypoint pick mode end, map-terrain §7.2).
            _labelUpdater = Root.schedule.Execute(OnFrame).Every(0);

            if (_stage != null)
            {
                // map-terrain §7.1 ✅M1: arena first (the camera frame + Lobby ground derive from it), then the zone indicator.
                _stage.SetArena(_tuning.ArenaHalfX, _tuning.ArenaHalfY);
                _stage.SetZone(_zone);
                if (_field != null) _field.SetEditable(_mode != FormationMode.TacticEdit);
                // DeckEdit owns the Lobby stage lifetime (activate here, deactivate in OnDispose).
                // Setup: MatchLauncher activates the Match-map stage and deactivates it in StartBattle.
                // TacticEdit (§8.8): NO Activate (spectator camera stays) — the living ally HeroViews
                // become select-only tokens; DetachLiveTokens in OnDispose.
                if (_mode == FormationMode.DeckEdit) _stage.Activate();
                else if (_mode == FormationMode.TacticEdit)
                {
                    _stage.AttachLiveTokens(args.LiveTokens);
                    _liveTokensAttached = true;
                    // map-terrain §7.1 ✅M1: the same fixed whole-arena view as DeckEdit / Setup (camera only — no visuals, no
                    // pawns). Back to the battle camera in OnDispose = when MatchEntry pops this screen at the next round start.
                    _stage.ActivateCameraOnly();
                    _cameraOnly = true;
                }
            }

            // Setup enemy preview (§8.6 step 4): the SAME PickEnemyDeck(seed) the battle assembly
            // uses (preview = actual). Spawned once; tab reloads respawn ally pawns only.
            if (_mode == FormationMode.Setup) SpawnEnemyPreview(args.MatchSeed);

            if (_mode == FormationMode.TacticEdit)
            {
                LoadDraft(args.InitialDraft);
                // deck-leader §8.2: the window opened with a fallen leader → one toast naming the automatic replacement.
                if (args.LeaderAutoReplaced != null && args.LeaderAutoReplaced())
                {
                    string newId = CurrentLeaderId();
                    if (!string.IsNullOrEmpty(newId))
                    {
                        ShowToast(LeaderBarRules.LeaderAutoReplacedToast(LeaderTextOf(newId).heroName ?? newId), ToastKind.Success);
                    }
                }
            }
            else
            {
                int index = args.InitialPresetIndex >= 0 ? args.InitialPresetIndex
                    : _presets != null ? _presets.LastUsedIndex : 0;
                LoadPreset(index);
            }
        }

        private void SpawnEnemyPreview(int matchSeed)
        {
            _enemyPreview.Clear();
            if (_data == null) return;
            EnemyDeckData deck = MatchAssembler.PickEnemyDeck(_data, matchSeed);
            // No EnemyDeckTable rows → NO enemy preview here, while the battle assembly spawns the
            // mirror-fallback enemies (MatchAssembler.BuildMirrorFallback: the player's own characters
            // mirrored to X = -XMax). Known gap, kept as-is (map-terrain §15 backlog, ✅M6-D5).
            if (deck == null) return;

            // map-terrain §10.2 ✅M6-D4: the preview shows the SAME start positions the battle uses
            // (clamp → X flip → blocked cell).
            if (_stage != null)
            {
                IReadOnlyList<EnemyPreviewSlot> spawned = _stage.SpawnEnemyPreviews(deck, _map, _zone);
                for (int i = 0; i < spawned.Count; i++) _enemyPreview.Add(spawned[i]);
            }
            else
            {
                EnemyPreviewSlot.Collect(deck, _enemyPreview, _map, _zone); // stage-less (tests): labels/ids only
            }
        }

        // ── Lifecycle ────────────────────────────────────────────────────

        // Covered by another screen (or about to pop) → no drag / preview pawn / popup may outlive it.
        public override void OnHide()
        {
            EndListDrag();
            CancelRelocationForTeardown();
            ClosePopup();
            DeselectMarker();
            EndPickModeQuiet();                       // no pick mode / markers under another screen (hint restored)
            if (_stage != null) _stage.ClearEditRoutes();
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
            RefreshRouteDisplay();
            _labelUpdater?.Resume();
        }

        /// <summary>
        /// Esc order (spec §8.3/§8.4, map-terrain §7.2 ✅K4): waypoint pick mode → end (FIRST); list drag → cancel
        /// preview (no change); relocation drag (pawn OR marker) → back to its pre-drag spot (no change — user
        /// 2026-10-07); open popup → close; then the mode's back handling.
        /// </summary>
        public override bool OnBackRequested()
        {
            if (_pick.Active)
            {
                EndPickMode();
                return true;
            }
            if (_markerHeroId != null) // §7.2 M3b: marker deselect comes right after the pick mode
            {
                DeselectMarker();
                return true;
            }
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
                RefreshRouteDisplay(); // the live-dragged line goes back to the stored points (M2)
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
            DeselectMarker();
            EndPickModeQuiet();
            if (_stage != null) _stage.ClearEditRoutes(); // markers / lines gone with the screen (no-op after stage OnDestroy)
            _labelUpdater?.Pause();
            if (_field != null) _field.SetSelected(null);
            if (_mode == FormationMode.DeckEdit && _stage != null) _stage.Deactivate(); // pawns despawned, camera back
            // TacticEdit: edits were already applied live (OnDraftChanged) — only the tokens go.
            // No-op after the stage's OnDestroy (scene teardown order).
            if (_liveTokensAttached && _stage != null) _stage.DetachLiveTokens();
            _liveTokensAttached = false;
            if (_cameraOnly && _stage != null) _stage.DeactivateCameraOnly(); // battle camera again (no-op after stage OnDestroy)
            _cameraOnly = false;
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

            _actionLabels.Add(NoActionLabel); // ActionId 0 = 없음 (padded empty slot, spec §8.4)
            _actionIds.Add(0);
            IReadOnlyList<TacticActionData> actions = _data != null
                ? _data.GetRows<TacticActionData>()
                : Array.Empty<TacticActionData>();
            for (int i = 0; i < actions.Count; i++)
            {
                TacticActionData a = actions[i];
                if (a == null || a.Id == 0) continue; // 0 = 없음, already first
                _actionIds.Add(a.Id);
                _actionLabels.Add(UniqueLabel(_actionLabels,
                    string.IsNullOrEmpty(a.DisplayName) ? "행동 #" + a.Id : a.DisplayName, a.Id));
            }

            // team-tactics §8.5: the two tactic option lists (TeamInstructionData rows by category, Id order;
            // fallback = the enum names without None).
            IReadOnlyList<TeamInstructionData> tacticRows = _data != null
                ? _data.GetRows<TeamInstructionData>()
                : Array.Empty<TeamInstructionData>();
            _moveOptions = TacticOptions.Build(tacticRows, MoveTacticCategory, typeof(MoveTactic));
            _opOptions = TacticOptions.Build(tacticRows, OpTacticCategory, typeof(OpTactic));
        }

        private void ApplyModeLayout()
        {
            bool tacticEdit = _mode == FormationMode.TacticEdit;
            SetDisplay(_ownedPanel, !tacticEdit);
            SetDisplay(_tabsContainer, !tacticEdit);
            SetDisplay(_btnRemove, !tacticEdit); // lineup locked mid-match
            // TacticEdit (§8.8/§8.9): the whole top bar (← · title · tabs) is hidden so the uGUI HUD
            // header (round / countdown / speed) shows through — the countdown lives in MatchHud.
            SetDisplay(Root.Q("formation-top"), !tacticEdit);
            SetDisplay(Root.Q("countdown-label"), false); // unused since S6 (HUD time cell)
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

            RefreshFieldHint();
            RefreshTitle();
        }

        // ── Field hint line (map-terrain §7.2 ✅L2) ──────────────────────

        private string NormalHintText() => _mode == FormationMode.TacticEdit
            ? "영웅을 클릭해 전술을 편집하세요"
            : "보유 영웅을 위로 끌어 필드에 배치하세요 · 영웅 클릭 = 전술 편집";

        /// <summary>Touch wording of the pick hint (no Esc / right click). Defaults to the platform; a test seam.</summary>
        internal bool UseTouchHint { get; set; } = UnityEngine.Application.isMobilePlatform; // TODO(spec §7.2): no shared touch check exists yet

        /// <summary>
        /// The hint line shows the pick text (with the NEXT point's number) while the mode is on and the mode's normal text
        /// otherwise. Called from every place the mode or the point count can change, so it can never go stale.
        /// </summary>
        private void RefreshFieldHint()
        {
            if (_fieldHint == null) return;
            _fieldHint.text = _pick.Active
                ? WaypointPickMode.Hint(_draft.WaypointCountOf(_pick.HeroId), UseTouchHint)
                : NormalHintText();
        }

        // Bottom horizontal strip (spec §8.1, 2026-10-07). Unity 6.3 ListView has no horizontal
        // virtualization, so this is a horizontal ScrollView of POOLED rows: rows are created once
        // and rebound (extras hidden) — no per-refresh element churn. v1 roster sizes (≤ ~100) are
        // fine without virtualization; revisit with a custom virtualizer if rosters grow large.
        private void SetupOwnedList()
        {
            if (_ownedStrip == null) return;
            _ownedStrip.mode = ScrollViewMode.Horizontal;
            // Drag-to-scroll is OURS (ListDragGesture Scrolling, mouse + touch, 2026-10-08). The native
            // touch scroller is neutralised: Clamped = no elastic overshoot to fight ours, and the strip's
            // trickle-down PointerMove handler stops propagation while a gesture is live, so the
            // ScrollView's own touch-drag handling never sees the moves (Play Mode / Device Simulator check).
            _ownedStrip.touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped;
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
            // The tactic dropdowns' choices + values are written by RefreshTacticBar (draft + lineup dependent).
        }

        // ── Team tactic bar (team-tactics §8.2~§8.4) ─────────────────────

        // Ranged = the class's projectile speed > 0 (same criterion as the sim, §3.2 / CombatantFactory).
        private bool IsRanged(string heroId)
        {
            HeroInfo hero = _heroes?.Get(heroId);
            if (hero == null || _data == null) return false;
            CharacterData ch = _data.GetById<CharacterData>(hero.Genetic.CharacterId);
            string classId = ch?.ClassId;
            HeroClassData cls = string.IsNullOrEmpty(classId) ? null : _data.GetByKey<HeroClassData>(classId);
            return cls != null && cls.ProjectileSpeed > 0f;
        }

        // §8.3: TacticEdit counts only LIVING ranged heroes (a fallen hero won't fight next round, so Skirmish
        // doesn't reach it); DeckEdit / Setup count the whole lineup (everyone alive there).
        private int CountRangedInLineup()
        {
            bool tacticEdit = _mode == FormationMode.TacticEdit;
            int n = 0;
            for (int i = 0; i < _draft.Heroes.Count; i++)
            {
                LineupEntryData e = _draft.Heroes[i];
                if (e == null) continue;
                if (tacticEdit && !_liveAllyIds.Contains(e.HeroId)) continue;
                if (IsRanged(e.HeroId)) n++;
            }
            return n;
        }

        private static void FillLabels(TacticOptions options, List<string> labels, bool skirmishWeak)
        {
            labels.Clear();
            for (int i = 0; i < options.Values.Count; i++)
            {
                labels.Add(TacticBarRules.ItemLabel(options.Values[i], options.Names[i], skirmishWeak));
            }
        }

        // Writes choices / selected value / description / leader chip from the draft. Choices are rebuilt only when the
        // weak-Skirmish state flips (§8.3 — recomputed whenever the lineup changes). The guard keeps the programmatic
        // writes from looking like a user edit.
        private void RefreshTacticBar()
        {
            bool weak = TacticBarRules.IsSkirmishWeak(CountRangedInLineup());
            _refreshingTactics = true;
            try
            {
                if (!_tacticLabelsBuilt || weak != _skirmishWeak)
                {
                    _skirmishWeak = weak;
                    _tacticLabelsBuilt = true;
                    FillLabels(_moveOptions, _moveLabels, weak);
                    FillLabels(_opOptions, _opLabels, weak);
                    // Fresh list copies: the dropdown must see a new choices instance to re-read the labels.
                    if (_tacticMove != null) _tacticMove.choices = new List<string>(_moveLabels);
                    if (_tacticOp != null) _tacticOp.choices = new List<string>(_opLabels);
                }
                string moveLine = WriteTacticSlot(_tacticMove, _moveOptions, _moveLabels, _draft.MoveTactic);
                string opLine = WriteTacticSlot(_tacticOp, _opOptions, _opLabels, _draft.OpTactic);
                // deck-leader §8.1 / §8.1.1: the leader dropdown, the third description row and the chip follow one leader id.
                string leaderId = CurrentLeaderId();
                RefreshLeaderDropdown(leaderId);
                (_, string leaderEffect, string leaderEffectDesc) = LeaderTextOf(leaderId);
                string leaderLine = LeaderBarRules.DescriptionLine(leaderEffect, leaderEffectDesc);
                WriteDescriptionRows(TacticBarRules.DescriptionRows(moveLine, opLine, leaderLine));
                RefreshLeaderChip(leaderId);
                RefreshFollowMarks();
            }
            finally
            {
                _refreshingTactics = false;
            }
            if (_popupOpen) RefreshPopupLeader(); // the popup's effect line follows a leader change
        }

        // ── Personality marks (hero-roster §12.4) ─────────────────────────

        // ◎/△ of the two selected tactics on each lineup hero's head name label (both modes that have a lineup show it).
        // Called on every draft / lineup change and label sync.
        private void RefreshFollowMarks()
        {
            float teamMax = TeamMaxMoveSpeed();
            foreach (KeyValuePair<string, VisualElement> pair in _nameLabels)
            {
                Label mark = pair.Value.Q<Label>(FollowMarkName);
                if (mark == null) continue; // enemy preview labels have none
                PersonalityDisplay.SetLine(mark, FollowMarksOf(pair.Key, teamMax));
            }
        }

        private string FollowMarksOf(string heroId, float teamMax)
        {
            if (!_draft.Contains(heroId)) return string.Empty; // drag preview
            HeroInfo hero = _heroes?.Get(heroId);
            if (hero == null) return string.Empty;
            // ForcedMarch has no effect on the team's fastest hero(es): the sim's ratio is 1 there (§12.4).
            bool forcedMarchEffective = TeamTacticRules.ForcedMarchRatio(teamMax, MoveSpeedOf(hero),
                _tacticTuning.ForcedMarchMaxRatio) != 1f;
            return PersonalityDisplay.FollowMarks(HeroPersonality.Of(_data, hero.Genetic), _draft.MoveTactic,
                _draft.OpTactic, IsRanged(heroId), forcedMarchEffective,
                TacticNameOf(_moveOptions, _draft.MoveTactic), TacticNameOf(_opOptions, _draft.OpTactic));
        }

        // TeamInstructionTable DisplayName of a chosen tactic (the enum name when the table has no row).
        private static string TacticNameOf(TacticOptions options, string value)
        {
            int i = options.IndexOfValue(value);
            return i >= 0 ? options.Names[i] : value;
        }

        // The sim's Stats.MoveSpeed: CharacterTable BaseSpeed × the personality speed multiplier
        // (CombatantFactory.ApplyPersonalityStats → PersonalityRules.ApplyStatMul). 0 = unknown character.
        private float MoveSpeedOf(HeroInfo hero)
        {
            CharacterData ch = _data?.GetById<CharacterData>(hero.Genetic.CharacterId);
            if (ch == null) return 0f;
            PersonalityAlleleData row = PersonalityDisplay.RowOrNull(_data, hero.Genetic.ExpressedPersonality);
            return PersonalityRules.ApplyStatMul(ch.BaseSpeed, row?.SpeedMul ?? 1f, out _);
        }

        // Same rule as TeamTacticRules.TeamMaxMoveSpeed over the team's LIVING heroes: TacticEdit = the living allies
        // (what the sim gets at round start), DeckEdit / Setup = the whole lineup.
        private float TeamMaxMoveSpeed()
        {
            bool tacticEdit = _mode == FormationMode.TacticEdit;
            float max = 0f;
            for (int i = 0; i < _draft.Heroes.Count; i++)
            {
                LineupEntryData e = _draft.Heroes[i];
                if (e == null || (tacticEdit && !_liveAllyIds.Contains(e.HeroId))) continue;
                HeroInfo hero = _heroes?.Get(e.HeroId);
                if (hero == null) continue;
                float speed = MoveSpeedOf(hero);
                if (speed > max) max = speed;
            }
            return max;
        }

        // ── Deck leader display (deck-leader §8.1 / §8.1.1 / §8.2) ───────

        // The hero the chip / dropdown / description show now (DeckLeaderRules via FormationDraft in DeckEdit / Setup; the
        // match's current leader in TacticEdit). null = empty lineup.
        private string CurrentLeaderId() =>
            LeaderBarRules.CurrentLeaderId(_mode == FormationMode.TacticEdit, _leaderId != null ? _leaderId() : null, _draft.EffectiveLeaderId);

        // Items = lineup heroes in slot order (TacticEdit: fallen ones too, grey). Empty list → disabled, value "—".
        private void RefreshLeaderDropdown(string leaderId)
        {
            if (_tacticLeader == null) return;
            bool tacticEdit = _mode == FormationMode.TacticEdit;
            var candidates = new List<LeaderCandidate>(_draft.Heroes.Count);
            for (int i = 0; i < _draft.Heroes.Count; i++)
            {
                LineupEntryData e = _draft.Heroes[i];
                if (e == null || string.IsNullOrEmpty(e.HeroId)) continue;
                // 30 s window: fallen heroes stay in the list (grey + suffix) but cannot be picked (§8.1, Q-L10).
                bool fallen = tacticEdit && !_liveAllyIds.Contains(e.HeroId);
                (string heroName, string effectName, _) = LeaderTextOf(e.HeroId);
                candidates.Add(new LeaderCandidate(e.HeroId, heroName, effectName, fallen));
            }
            _leaderOptions = LeaderBarRules.BuildOptions(candidates);

            var texts = new List<string>(_leaderOptions.Count);
            for (int i = 0; i < _leaderOptions.Count; i++) texts.Add(_leaderOptions[i].Text);
            _tacticLeader.choices = texts; // fresh list: the dropdown re-reads the labels
            int selected = LeaderBarRules.IndexOfHero(_leaderOptions, leaderId);
            _tacticLeader.SetValueWithoutNotify(selected >= 0 ? _leaderOptions[selected].Text : LeaderBarRules.EmptyName);
            _tacticLeader.SetEnabled(_leaderOptions.Count > 0);
        }

        // formatSelectedValueCallback: the closed box shows the hero name only (item text → name; "—" / unknown pass through).
        private string LeaderClosedText(string itemText)
        {
            for (int i = 0; i < _leaderOptions.Count; i++)
            {
                if (_leaderOptions[i].Text == itemText) return _leaderOptions[i].ClosedText;
            }
            return itemText;
        }

        // formatListItemCallback: an item's list text — grey rich text for a fallen hero (§8.1), otherwise unchanged.
        private string LeaderListItemText(string itemText)
        {
            for (int i = 0; i < _leaderOptions.Count; i++)
            {
                if (_leaderOptions[i].Text == itemText) return LeaderBarRules.ListItemText(itemText, _leaderOptions[i].Fallen);
            }
            return itemText;
        }

        private void OnLeaderChanged(ChangeEvent<string> evt) => ApplyLeaderChoice(evt.newValue);
        /// <summary>
        /// Leader dropdown selection (the item text) → DeckEdit / Setup: draft LeaderHeroId (dirty, OnDraftChanged);
        /// TacticEdit: MatchController.SetLeader. Either way the bar is refreshed at the end. Internal = test seam.
        /// </summary>
        internal void ApplyLeaderChoice(string itemText)
        {
            if (_refreshingTactics) return;
            string heroId = null;
            bool fallen = false;
            for (int i = 0; i < _leaderOptions.Count; i++)
            {
                if (_leaderOptions[i].Text == itemText) { heroId = _leaderOptions[i].HeroId; fallen = _leaderOptions[i].Fallen; break; }
            }
            if (heroId == null) return;

            if (_mode == FormationMode.TacticEdit)
            {
                bool refused = _setLeader != null && !_setLeader(heroId);
                RefreshTacticBar(); // re-read the match's leader (a refused pick snaps back, SetValueWithoutNotify)
                // Only a fallen pick explains itself with a toast; any other refusal just snaps back (§8.1).
                if (refused && fallen) ShowToast(LeaderBarRules.FallenPickToast, ToastKind.Failure);
                return;
            }
            if (_draft.SetLeader(heroId)) OnDraftChanged(); // dirty + chip / dropdown / description / title refresh
            else RefreshTacticBar();
        }

        // §8.1.1: three rows; an empty row is hidden. Marker: badge Label (move / op) or the gold crown (leader).
        private void WriteDescriptionRows(DescriptionRow[] rows)
        {
            for (int i = 0; i < _descRows.Length && i < rows.Length; i++)
            {
                DescRowView view = _descRows[i];
                if (view.Text != null) view.Text.text = rows[i].Text;
                SetDisplay(view.Row, rows[i].Visible);
            }
        }

        // (hero name, leader-trait name, leader-trait description) of a collection hero. Missing data = null parts.
        private (string heroName, string effectName, string effectDescription) LeaderTextOf(string heroId)
        {
            if (string.IsNullOrEmpty(heroId)) return (null, null, null);
            HeroInfo hero = _heroes?.Get(heroId);
            if (hero == null) return (heroId, null, null);
            string heroName = Describe(hero).name;
            LeaderTraitData trait = hero.Genetic.ExpressedLeaderTrait != 0 && _data != null
                ? _data.GetById<LeaderTraitData>(hero.Genetic.ExpressedLeaderTrait)
                : null;
            // hero-roster §10.13 Q23: "{0}" in the description = this hero's genetic skill tags (shared helper).
            string description = HeroDetailSections.LeaderDescriptionText(_data, hero.Genetic.ExpressedBasicSkill, trait?.Description);
            return (heroName, trait?.DisplayName, description);
        }

        // Popup: the selected hero's leader-effect line (always, §8.1 — the leader is chosen with the bottom-bar dropdown).
        private void RefreshPopupLeader()
        {
            if (_selectedHeroId == null || _hpLeaderEffect == null) return;
            (_, string effectName, string effectDescription) = LeaderTextOf(_selectedHeroId);
            string line = LeaderBarRules.PopupEffectLine(effectName, effectDescription);
            _hpLeaderEffect.text = line;
            SetDisplay(_hpLeaderEffect, line.Length > 0);
        }

        // Shows the draft value in the dropdown; returns its description line (an unknown stored value shows raw).
        private static string WriteTacticSlot(DropdownField dropdown, TacticOptions options, List<string> labels, string value)
        {
            int i = options.IndexOfValue(value);
            dropdown?.SetValueWithoutNotify(i >= 0 ? labels[i] : OrUnset(value));
            return i >= 0
                ? TacticBarRules.DescriptionLine(options.Names[i], options.Effects[i], options.Costs[i])
                : OrUnset(value);
        }

        private void OnMoveTacticChanged(ChangeEvent<string> evt) => ApplyTacticChoice(move: true, evt.newValue);
        private void OnOpTacticChanged(ChangeEvent<string> evt) => ApplyTacticChoice(move: false, evt.newValue);

        /// <summary>Dropdown selection (the displayed label) → draft slot → OnDraftChanged. Internal = test seam.</summary>
        internal void ApplyTacticChoice(bool move, string label)
        {
            if (_refreshingTactics) return;
            List<string> labels = move ? _moveLabels : _opLabels;
            TacticOptions options = move ? _moveOptions : _opOptions;
            int i = labels.IndexOf(label);
            if (i < 0) return;
            bool changed = move ? _draft.SetMoveTactic(options.Values[i]) : _draft.SetOpTactic(options.Values[i]);
            if (changed) OnDraftChanged();
        }

        // §8.4 + deck-leader §8.1 / §8.2: the chip ALWAYS sits on the leader hero's name label (DeckLeaderRules.Resolve in
        // DeckEdit / Setup; the match's current leader in TacticEdit), whatever the tactics. A leader without a label
        // (a dead hero in TacticEdit) = no chip. One gold crown, no variants (2026-11-26).
        private void RefreshLeaderChip() => RefreshLeaderChip(CurrentLeaderId());

        private void RefreshLeaderChip(string leaderId)
        {
            if (leaderId != null && _nameLabels.TryGetValue(leaderId, out VisualElement label))
            {
                if (_leaderChip.parent != label) label.Add(_leaderChip); // re-parents from the old label
            }
            else
            {
                _leaderChip.RemoveFromHierarchy();
            }
        }

        // ── Load / refresh ───────────────────────────────────────────────

        // DeckEdit: the stored preset (empty slot = empty draft to fill). Setup (§8.5/§8.6): the
        // stored preset when valid, else AutoFill (collection's first 5 + defaults) — transient,
        // never saved; a tab switch is an immediate reload (no confirm, never dirty).
        private void LoadPreset(int index)
        {
            _presetIndex = index;
            LoadDraft(_mode == FormationMode.Setup
                ? MatchLauncher.DraftFor(_data, _heroes, _presets, index)
                : _presets?.Get(index));
        }

        private void LoadDraft(DeckPresetData source)
        {
            IHeroCollection heroes = _heroes;
            IGameDataProvider data = _data;
            _draft.Load(source,
                id => heroes != null && heroes.Get(id) != null,
                id => LineupDefaults.ClassDefaultSlots(data, heroes?.Get(id))); // 0-slot entry = class default (§8.7)
            RelocateBlockedPlacements(); // map-terrain §6.4: Setup with a map only (before the pawns spawn)

            EndPickModeQuiet(); // a reload (tab switch) ends any waypoint pick mode
            RespawnPawns();
            SelectHero(null); // no auto-select: the popup opens only on a pawn click (spec §8.3) — also redraws the routes
            SyncNameLabels();
            RefreshTacticBar(); // §8: dropdown values, description, weak-Skirmish suffix, leader chip

            RefreshTabs();
            RefreshOwnedList();
            RefreshTitle();
        }

        private void RespawnPawns()
        {
            if (_stage == null || _mode == FormationMode.TacticEdit) return; // TacticEdit tokens = HeroViews (S6)
            // Ally lineup pawns only — the Setup enemy preview stays across tab reloads (§8.6, S5).
            _stage.DespawnAllies();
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
                ShowToast(LineupFullText, ToastKind.Failure);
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
            bool armedBefore = _drag.Phase != ListDragPhase.Idle && evt.pointerId == _drag.PointerId;
            // Stop while OUR gesture is live (pending / scrolling / dragging): the native touch scroller
            // must never also act on these moves (double scroll / fight).
            if (ApplyStripMove(evt.pointerId, evt.position, primaryHeld) || armedBefore) evt.StopPropagation();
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

                case ListDragMove.Cancelled: // downward intent, or the up was missed
                    _suppressStripClick = primaryHeld; // moved while held → the release is not a tap
                    EndListDrag();
                    return false;

                case ListDragMove.StartScroll:
                    // We scroll the strip ourselves (mouse never drag-scrolls a UITK ScrollView; 2026-10-08).
                    // Capture so the scroll keeps tracking outside the strip; the release is never a tap.
                    _suppressStripClick = true;
                    CaptureStripPointer();
                    ScrollStrip(_drag.ScrollDelta);
                    return true;

                case ListDragMove.Scrolling:
                    ScrollStrip(_drag.ScrollDelta);
                    return true;

                case ListDragMove.StartDrag:
                    if (!TryConfirmListDrag()) return false;
                    break;
            }

            UpdateDragPreview(pos);
            return true;
        }

        private void CaptureStripPointer()
        {
            if (_ownedStrip == null || _ownedStrip.panel == null || _drag.PointerId < 0) return; // no panel in EditMode
            _capturedPointerId = _drag.PointerId;
            _ownedStrip.CapturePointer(_capturedPointerId);
        }

        // Content follows the pointer, clamped to the content bounds. Allocation-free (struct copy).
        private void ScrollStrip(float pointerDx)
        {
            if (_ownedStrip == null || pointerDx == 0f) return;
            UnityEngine.Vector2 offset = _ownedStrip.scrollOffset;
            offset.x = ListDragGesture.ClampScroll(offset.x, pointerDx,
                _ownedStrip.contentContainer.layout.width, _ownedStrip.contentViewport.layout.width);
            _ownedStrip.scrollOffset = offset;
        }

        // Mouse wheel → horizontal strip scroll (vertical wheel notches mapped to x). Trickle-down +
        // StopImmediatePropagation so the ScrollView's own wheel handling can't double-scroll.
        private void OnStripWheel(WheelEvent evt)
        {
            float dy = evt.delta.y != 0f ? evt.delta.y : evt.delta.x;
            if (dy == 0f) return;
            ScrollStrip(-dy * WheelStepPx); // wheel down (dy > 0) → content moves left (offset grows)
            evt.StopImmediatePropagation();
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
            if (ApplyStripUp(evt.pointerId, evt.position)) evt.StopPropagation();
        }

        /// <summary>
        /// Strip pointer-up core (test seam). true = it ended a placement drag or a scroll (the
        /// caller stops propagation; the following click is suppressed). A plain tap returns false
        /// and its ClickEvent opens the popup as usual.
        /// </summary>
        internal bool ApplyStripUp(int pointerId, UnityEngine.Vector2 panelPos)
        {
            if (_drag.Phase == ListDragPhase.Idle || pointerId != _drag.PointerId) return false;

            bool wasScrolling = _drag.Phase == ListDragPhase.Scrolling;
            bool wasDragging = _drag.Up(pointerId, out string heroId); // gesture → Idle
            if (wasScrolling)
            {
                _suppressStripClick = true; // a scroll's release is never a tap (already set at StartScroll)
                EndListDrag();              // releases the scroll capture
                return true;
            }
            if (wasDragging)
            {
                _suppressStripClick = true; // a drag's release is never a tap
                // Commit BEFORE EndListDrag: CompleteListDrop turns the preview into the lineup pawn.
                if (TryDragSim(panelPos, out SimVec2 sim, out bool overFieldArea))
                {
                    CompleteListDrop(heroId, sim.X, sim.Y);
                }
                else if (overFieldArea)
                {
                    ShowToast("필드 바닥 위에 놓아 주세요.", ToastKind.Failure); // over the field but the ray missed the ground
                }
            }
            EndListDrag(); // releases capture + despawns any uncommitted preview (a plain tap → ClickEvent)
            return wasDragging;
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
                ShowToast(LineupFullText, ToastKind.Failure);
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
            DeselectMarker(); // a pawn click / popup close / reload drops the marker selection (§7.2 M3b)
            // Selecting a hero ends the pick mode (map-terrain §7.2 ✅K2: another pawn clicked = mode off + that pawn selected).
            if (_selectedHeroId != null && _pick.Active) EndPickModeQuiet(); // (the route display is redrawn at the end)
            if (_field != null) _field.SetSelected(_selectedHeroId);
            RefreshHeroPanel();
            _popupOpen = _selectedHeroId != null;
            SetDisplay(_popup, _popupOpen);
            if (_popupOpen) PositionPopup();
            RebindOwned();
            RefreshRouteDisplay(); // the selected hero's line is the thick one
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

        // map-terrain §7.1 M1 smoke: fit the arena into the part of the screen the field area leaves uncovered (the bottom strip /
        // bar and the top bar sit over the 3D view). Fractions of the panel height → FormationStage.SetViewportInsets.
        private void OnFieldAreaGeometryChanged(GeometryChangedEvent evt) => ReportViewportInsets();

        private void ReportViewportInsets()
        {
            if (_stage == null || _fieldArea?.panel == null) return; // no panel in EditMode
            float panelH = _fieldArea.panel.visualTree.layout.height;
            UnityEngine.Rect field = _fieldArea.worldBound;
            if (!(panelH > 0f) || !(field.height > 0f)) return; // before layout (NaN-safe)
            float top = field.yMin;
            if (_mode == FormationMode.TacticEdit) top += TacticEditTopInsetPx; // uGUI HUD header band (same as PopupArea)
            _stage.SetViewportInsets(UnityEngine.Mathf.Clamp01((panelH - field.yMax) / panelH),
                UnityEngine.Mathf.Clamp01(top / panelH));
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

            UnityEngine.Vector2 pos = PopupPlacement.Place(anchor, size, PopupArea());
            _popup.style.left = pos.x;
            _popup.style.top = pos.y;
        }

        // Popup clamp area = the field area; in TacticEdit (top bar hidden) minus a top band kept
        // free for the uGUI HUD header (spec §8.8 — TacticEditTopInsetPx, smoke-tuned).
        private UnityEngine.Rect PopupArea()
        {
            UnityEngine.Rect area = _fieldArea.layout;
            if (_mode == FormationMode.TacticEdit && area.height > 0f) // false for NaN (before layout)
            {
                area.yMin += UnityEngine.Mathf.Min(TacticEditTopInsetPx, area.height); // yMax kept
            }
            return area;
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
            foreach (KeyValuePair<string, VisualElement> pair in _nameLabels)
            {
                if (!WantsLabel(pair.Key)) _labelIdsBuffer.Add(pair.Key);
            }
            for (int i = 0; i < _labelIdsBuffer.Count; i++)
            {
                _nameLabels[_labelIdsBuffer[i]].RemoveFromHierarchy();
                _nameLabels.Remove(_labelIdsBuffer[i]);
            }

            // TacticEdit (§8.4/§8.8): only LIVING ally lineup heroes get a label (no enemy preview / drag preview exist
            // there; a dead hero has no token, so no label and no leader chip).
            bool tacticEdit = _mode == FormationMode.TacticEdit;
            for (int i = 0; i < _draft.Heroes.Count; i++)
            {
                string id = _draft.Heroes[i]?.HeroId;
                if (TacticBarRules.WantsAllyLabel(tacticEdit, true, id != null && _liveAllyIds.Contains(id))) EnsureLabel(id);
            }
            if (!tacticEdit)
            {
                if (_stage != null) EnsureLabel(_stage.PreviewHeroId);
                for (int i = 0; i < _enemyPreview.Count; i++) EnsureEnemyLabel(_enemyPreview[i]);
            }
            RefreshLeaderChip(); // labels came / went — the chip follows the first lineup hero (§8.4)
            RefreshFollowMarks();
        }

        // Which labels exist: DeckEdit / Setup = lineup + drag preview + enemy preview; TacticEdit = living allies only
        // (the battle HeroViews carry the HP bar there; the label floats TacticEditLabelGapPx above its top edge).
        private bool WantsLabel(string heroId) =>
            TacticBarRules.WantsAllyLabel(_mode == FormationMode.TacticEdit, _draft.Contains(heroId),
                heroId != null && _liveAllyIds.Contains(heroId)) ||
            (_mode != FormationMode.TacticEdit &&
             ((_stage != null && _stage.PreviewHeroId == heroId) || IsEnemyPreviewId(heroId)));

        private bool IsEnemyPreviewId(string id)
        {
            for (int i = 0; i < _enemyPreview.Count; i++)
            {
                if (_enemyPreview[i].Id == id) return true;
            }
            return false;
        }

        private void EnsureLabel(string heroId)
        {
            if (string.IsNullOrEmpty(heroId) || _nameLabels.ContainsKey(heroId)) return;

            HeroInfo hero = _heroes?.Get(heroId);
            (string name, string classId, _) = hero != null ? Describe(hero) : (heroId, null, null);
            AddLabel(heroId, name, classId, enemy: false);
        }

        // Enemy preview label: character name, class-coloured, ENEMY accent (spec §8.6 step 4).
        private void EnsureEnemyLabel(EnemyPreviewSlot slot)
        {
            if (string.IsNullOrEmpty(slot.Id) || _nameLabels.ContainsKey(slot.Id)) return;
            CharacterData ch = _data?.GetById<CharacterData>(slot.CharacterId);
            string name = !string.IsNullOrEmpty(ch?.DisplayName) ? ch.DisplayName : slot.Id;
            AddLabel(slot.Id, name, ch?.ClassId, enemy: true);
        }

        private void AddLabel(string id, string name, string classId, bool enemy)
        {
            // Box (VisualElement) + text (Label) child: the leader chip is parented to the BOX — a child on a Label itself
            // drops the Label's text measure, the box collapses to its padding and the text spills out (2026-11-16).
            var label = new VisualElement { name = "pawn-label-" + id, pickingMode = PickingMode.Ignore };
            label.AddToClassList("pawn-label");
            var text = new Label(name) { pickingMode = PickingMode.Ignore };
            text.AddToClassList("pawn-label-text");
            label.Add(text);
            if (!enemy)
            {
                var mark = new Label { name = FollowMarkName, pickingMode = PickingMode.Ignore };
                mark.AddToClassList(FollowMarkName);
                mark.style.display = DisplayStyle.None; // filled by RefreshFollowMarks
                label.Add(mark);
            }
            if (enemy) label.AddToClassList("pawn-label--enemy");
            string heroId = id;
            string cls = UiStyleClasses.ClassClass(classId);           // "cls-warrior" → "name-cls-warrior"
            if (cls != null) label.AddToClassList("name-" + cls);
            label.style.display = DisplayStyle.None;                  // shown by the first update tick
            _nameLayer.Add(label);
            _nameLabels[heroId] = label;
        }

        // TacticEdit (§8.4, 2026-11-16): project the battle HP bar's TOP edge to the panel, then put the label's bottom edge
        // TacticEditLabelGapPx above it — a screen-pixel rule, so the label clears the bar at any camera distance. The
        // label's translate (-50%, -100%) makes the anchor its bottom-centre. False = no HeroView / HP bar / panel.
        private bool TryGetHpBarLabelAnchor(string heroId, out UnityEngine.Vector2 panelPos)
        {
            panelPos = default;
            if (_field == null || Root.panel == null || !_liveViews.TryGetValue(heroId, out HeroView view) || view == null) return false;
            if (!view.TryGetHpBarTopWorld(out UnityEngine.Vector3 world)) return false;
            if (!_field.TryWorldToScreen(world, out UnityEngine.Vector2 screen)) return false;
            panelPos = TacticBarRules.LabelAnchorAbove(PanelCoords.ScreenToPanel(Root.panel, screen), TacticEditLabelGapPx);
            return true;
        }

        // Panel y the top of a label must stay under: the name layer's top edge (below the top bar in deck edit / setup);
        // in TacticEdit also below the uGUI HUD header band. Before layout (NaN) = 0.
        private float LabelTopLimitY()
        {
            float top = _nameLayer.worldBound.yMin;
            if (float.IsNaN(top)) top = 0f;
            return _mode == FormationMode.TacticEdit ? UnityEngine.Mathf.Max(top, TacticEditTopInsetPx) : top;
        }

        // Every frame (scheduler): follow the pawns. Allocation-free (struct math + style writes).
        private void UpdateNameLabels()
        {
            if (_nameLayer == null) return;
            foreach (KeyValuePair<string, VisualElement> pair in _nameLabels)
            {
                VisualElement label = pair.Value;
                UnityEngine.Vector2 panelPos = default;
                bool anchored = _mode == FormationMode.TacticEdit && TryGetHpBarLabelAnchor(pair.Key, out panelPos);
                if (!anchored) anchored = TryGetHeroAnchor(pair.Key, PawnLabelHeightM, out panelPos);
                if (anchored)
                {
                    // hero-roster §12.4: a label that would cross the top edge is pinned to the limit (overlaps the head).
                    float labelHeight = label.layout.height;
                    if (!(labelHeight > 0f)) labelHeight = TacticBarRules.LabelFallbackHeightPx; // before layout / NaN
                    if (_leaderChip.parent == label) labelHeight += TacticBarRules.LabelChipRoomPx;
                    panelPos.y = TacticBarRules.LabelAnchorClampedY(panelPos.y, labelHeight, LabelTopLimitY());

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
            RefreshRouteButtons();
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

            RefreshPopupLeader(); // deck-leader §8.1: the leader-effect line
            _rolePosition?.SetValueWithoutNotify(OrUnset(entry.RolePosition));
            _roleTarget?.SetValueWithoutNotify(OrUnset(entry.RoleTarget));
            _roleReaction?.SetValueWithoutNotify(OrUnset(entry.RoleReaction));

            // Tactics stay editable in every mode (spec §8.1). TacticEdit: dead heroes have no token
            // (MatchLauncher.CollectLiveAllies), so they can never be selected here (spec §8.8).
            if (entry.TacticSlots == null || _tacticList == null) return;
            for (int pos = 0; pos < entry.TacticSlots.Count; pos++)
            {
                TacticSlotData slot = entry.TacticSlots[pos];
                if (slot == null) continue;
                VisualElement row = MakeTacticRow();
                row.userData = pos;
                BindTacticRow(row, slot);
                row.Q("slot-up")?.SetEnabled(pos > 0);                               // first ▲ disabled
                row.Q("slot-down")?.SetEnabled(pos < entry.TacticSlots.Count - 1);   // last ▼ disabled
                _tacticList.Add(row);
            }
        }

        // ▲▼ (spec §8.4): ONE ClickEvent callback on #tactic-list, walks up to the row.
        private void OnTacticListClicked(ClickEvent evt)
        {
            if (evt.target is not Button button) return;
            int direction = button.name == "slot-up" ? -1 : button.name == "slot-down" ? 1 : 0;
            if (direction == 0 || !button.enabledInHierarchy) return;
            ApplySlotMove(RowPosition(button, out _), direction);
        }

        /// <summary>
        /// Swap slot <paramref name="slotPosition"/> with its neighbour + renumber SlotIndex
        /// 0..7 (FormationDraft.MoveSlot), then rebuild the rows. DeckEdit = dirty; Setup =
        /// transient (the dirty flag is never shown / saved there). Internal = test seam.
        /// </summary>
        internal bool ApplySlotMove(int slotPosition, int direction)
        {
            if (slotPosition < 0 || !_draft.MoveSlot(_selectedHeroId, slotPosition, direction)) return false;
            RefreshHeroPanel();
            OnDraftChanged();
            return true;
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
        // A waypoint marker's short click = open that hero's popup, like a pawn click (map-terrain §7.2 ✅M3; pick mode ends).
        internal void OnTokenSelected(string heroId)
        {
            if (WaypointTokenId.TryParse(heroId, out string markerHero, out int markerIndex))
            {
                HandleMarkerClick(markerHero, markerIndex);
                return;
            }
            if (!_draft.Contains(heroId)) return; // e.g. enemy preview tokens (S5)
            SelectHero(heroId); // also ends the pick mode (K2)
        }

        // Relocation drag started → close the popup + deselect (re-open only by clicking again, §8.4).
        // A marker drag leaves the popup alone. Pick mode (§7.2 ✅L1): starting a drag on ANOTHER hero's pawn ends the mode (same
        // rule as clicking another pawn); the routed hero's own pawn keeps it.
        internal void OnTokenDragStarted(string heroId)
        {
            if (WaypointTokenId.IsMarker(heroId))
            {
                if (heroId == _markerTokenId) DeselectMarker(); // dragging the selected marker drops the selection (§7.2 M3b)
                return;
            }
            if (_pick.Active && heroId != _pick.HeroId) EndPickMode();
            DeselectMarker();
            ClosePopup();
        }

        // A click on empty ground: pick mode = place the next waypoint there (§7.2); otherwise close the popup as before.
        private void OnEmptyFieldClicked()
        {
            if (!_pick.Active)
            {
                DeselectMarker();
                ClosePopup();
                return;
            }
            if (_field != null && _field.TryScreenToSim(_field.LastEmptyClickScreenPos, out SimVec2 raw)) PlaceWaypoint(raw);
        }

        // Per-frame (scheduler): name labels follow the pawns; a field right click ends the pick mode (§7.2 ✅K4).
        private void OnFrame()
        {
            if (_field != null && _field.TryConsumeRightClick() && _pick.Active) EndPickMode();
            PollLiveDrag();
            UpdateNameLabels();
            if (_markerHeroId != null) PositionMarkerDelete(); // follows the marker (camera reframe / drag redraw); allocation-free
        }

        // Live route redraw while a marker / pawn is dragged (§7.3 ✅M2): the field counts applied drag moves; this per-frame poll
        // redraws only when the count changed, so any number of moves inside one frame = one redraw. No event, no allocation.
        private void PollLiveDrag()
        {
            if (_field == null) return;
            PollLiveDragCore(_field.RelocatingHeroId, _field.DragVersion, _field.DragSim);
        }

        // The coalescing rule: nothing while no drag is live or the drag counter has not moved since the last redraw. Also the test seam.
        internal void PollLiveDragCore(string tokenId, int dragVersion, SimVec2 raw)
        {
            if (tokenId == null || dragVersion == _lastDragVersion) return;
            _lastDragVersion = dragVersion;
            ApplyLiveDrag(tokenId, raw);
        }

        /// <summary>
        /// Redraws the dragged hero's line with the token at the RAW cursor point (no Normalize, §7.3 ✅M2): a marker token
        /// replaces that waypoint, a pawn token moves the line's start. Draft untouched; the drop redraws everything. Internal =
        /// test seam (EditMode has no pointer).
        /// </summary>
        internal void ApplyLiveDrag(string tokenId, SimVec2 raw)
        {
            string heroId = tokenId;
            int markerIndex = -1;
            if (WaypointTokenId.TryParse(tokenId, out string markerHero, out int index))
            {
                heroId = markerHero;
                markerIndex = index;
            }
            IReadOnlyList<WaypointData> waypoints = _draft.WaypointsOf(heroId);
            if (!CanEditRoute(heroId) || waypoints == null || waypoints.Count == 0) return;
            if (markerIndex >= waypoints.Count) return;

            _routePoints.Clear();
            for (int k = 0; k < waypoints.Count && k < FormationDraft.MaxWaypoints; k++)
            {
                WaypointData wp = waypoints[k];
                if (wp == null) continue;
                _routePoints.Add(k == markerIndex ? raw : new SimVec2(wp.X, wp.Y));
            }
            if (_routePoints.Count == 0) return;

            LineupEntryData entry = _draft.Find(heroId);
            // A dragged pawn may be anywhere (outside the zone = about to be removed): keep the line's start on the arena grid.
            SimVec2 start = markerIndex < 0
                ? new SimVec2(Math.Clamp(raw.X, -_tuning.ArenaHalfX, _tuning.ArenaHalfX),
                    Math.Clamp(raw.Y, -_tuning.ArenaHalfY, _tuning.ArenaHalfY))
                : RouteStartSim(entry);
            _preview ??= new RoutePathPreview(_map);
            _preview.Build(start, _routePoints, 0, 0, _routePath);
            _liveRedrawCount++;
            if (_stage != null) _stage.UpdateEditRouteLine(heroId, _routePath);
        }

        internal void OnTokenMoved(string heroId, float x, float y)
        {
            if (WaypointTokenId.TryParse(heroId, out string markerHero, out int markerIndex))
            {
                HandleMarkerDrop(markerHero, markerIndex, new SimVec2(x, y));
                return;
            }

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
            if (_mode == FormationMode.TacticEdit) return; // placement locked (§8.8) — tokens are non-draggable anyway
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
        // map-terrain §6.4 ✅N8 (Setup with a map; Lobby DeckEdit has none → unchanged): a drop on a blocked cell first
        // moves to the nearest free cell centre in the PlayerZone (rule 2), then the overlap search, whose candidates
        // must not be blocked either (rule 3).
        private SimVec2 ResolveDrop(SimVec2 drop, string excludeHeroId)
        {
            FillOthers(excludeHeroId);
            return ResolvePlacement(_map, _zone, _minSpacing, _othersBuffer, drop);
        }

        private void FillOthers(string excludeHeroId)
        {
            _othersBuffer.Clear();
            IReadOnlyList<LineupEntryData> heroes = _draft.Heroes;
            for (int i = 0; i < heroes.Count; i++)
            {
                LineupEntryData e = heroes[i];
                if (e == null || e.HeroId == excludeHeroId) continue;
                _othersBuffer.Add(new SimVec2(e.PosX, e.PosY));
            }
        }

        // The pure core of ResolveDrop (test seam): blocked-cell relocation (rule 2) then the overlap search (rule 3).
        internal static SimVec2 ResolvePlacement(SimMap map, PlayerZone zone, float minSpacing, List<SimVec2> others,
            SimVec2 drop)
        {
            SimVec2 start = drop;
            if (map != null)
            {
                start = PlacementRules.RelocateIfBlocked(map, drop, 0, zone.XMin, zone.XMax, zone.YMin, zone.YMax,
                    out PlacementRelocation outcome);
                if (outcome == PlacementRelocation.NoFreeCell)
                {
                    Log.Warn($"FormationScreen: ({drop.X}, {drop.Y}) is on a blocked cell of map '{map.MapId}' and the " +
                        "player zone has no free cell — kept.");
                }
            }
            FormationMath.ResolveNonOverlapping(start, others, minSpacing, zone, map, out SimVec2 placed);
            return placed;
        }

        // §6.4 ✅M5a-Q5 (test seam): the preset-load relocation runs in Setup with an obstacle map only — on EVERY preset
        // load (start + tab switch). DeckEdit (open map) and TacticEdit (placement locked) never relocate on load.
        internal static bool ShouldRelocateOnLoad(FormationMode mode, SimMap map) =>
            map != null && map.HasObstacles && mode == FormationMode.Setup;

        // map-terrain §6.4 — Setup start / tab reload: preset positions on a blocked cell are moved by the same rule as a
        // drop (relocate + overlap search). Others keep their loaded positions; entries are processed in lineup order.
        // Called after _draft.Load and before the pawns spawn. The draft stays "clean" (a presentation of the loaded
        // preset); the stored preset is untouched (the draft is a deep copy) — the battle uses the moved values.
        private void RelocateBlockedPlacements()
        {
            if (!ShouldRelocateOnLoad(_mode, _map)) return;

            bool moved = false;
            IReadOnlyList<LineupEntryData> heroes = _draft.Heroes;
            for (int i = 0; i < heroes.Count; i++)
            {
                LineupEntryData e = heroes[i];
                if (e == null) continue;
                var pos = new SimVec2(e.PosX, e.PosY);
                FillOthers(e.HeroId);
                SimVec2 placed = RelocatePresetPoint(_map, _zone, _minSpacing, _othersBuffer, pos);
                if (placed.X == pos.X && placed.Y == pos.Y) continue;
                moved |= _draft.Move(e.HeroId, placed.X, placed.Y);
            }
            if (moved) _draft.MarkClean();
        }

        // Preset coordinate → placement (test seam). M5a 리뷰(a)4: pull into the zone FIRST (ClampToZone), then judge
        // blocked on the pulled-in coordinate (rule 1). Free after the pull-in → the ORIGINAL coordinate is returned
        // unchanged (a free out-of-zone preset coordinate was never moved before either); blocked → rules 2 + 3 from it.
        internal static SimVec2 RelocatePresetPoint(SimMap map, PlayerZone zone, float minSpacing, List<SimVec2> others,
            SimVec2 raw)
        {
            SimVec2 pos = FormationMath.ClampToZone(raw, zone);
            if (!PlacementRules.IsBlocked(map, pos, 0)) return raw;
            return ResolvePlacement(map, zone, minSpacing, others, pos);
        }

        // ── Edits ────────────────────────────────────────────────────────

        private void OnRolePositionChanged(ChangeEvent<string> evt) => SetRole(RoleAxis.Position, evt.newValue);
        private void OnRoleTargetChanged(ChangeEvent<string> evt) => SetRole(RoleAxis.Target, evt.newValue);
        private void OnRoleReactionChanged(ChangeEvent<string> evt) => SetRole(RoleAxis.Reaction, evt.newValue);

        private void SetRole(RoleAxis axis, string value)
        {
            if (_draft.SetRole(_selectedHeroId, axis, value)) OnDraftChanged();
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
                    int newId = _actionIds[i];
                    LineupEntryData entry = _draft.Find(_selectedHeroId);
                    int oldId = entry != null && pos < entry.TacticSlots.Count ? entry.TacticSlots[pos].ActionId : 0;
                    changed = _draft.SetSlotAction(_selectedHeroId, pos, newId);

                    // Empty slot ↔ action (2026-10-08): picking an action on an action-less slot
                    // enables it; going back to 없음 disables it. Manual toggling stays free otherwise.
                    bool? autoEnabled = oldId == 0 && newId != 0 ? true : newId == 0 && oldId != 0 ? false : (bool?)null;
                    if (changed && autoEnabled.HasValue)
                    {
                        _draft.SetSlotEnabled(_selectedHeroId, pos, autoEnabled.Value);
                        row.Q<Toggle>("slot-enabled")?.SetValueWithoutNotify(autoEnabled.Value);
                    }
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
            if (!CanRemove(heroId) || !_draft.Remove(heroId, out string newLeaderId)) return;

            if (_stage != null) _stage.DespawnPawn(heroId);
            if (_selectedHeroId == heroId) ClosePopup();
            if (_pick.Active && _pick.HeroId == heroId) EndPickModeQuiet(); // its hero left the lineup (§7.2)
            SyncNameLabels();
            OnDraftChanged();
            // deck-leader §5.3: removing the leader hands the crown to the new first hero + a Success toast.
            if (newLeaderId != null) ShowToast(LeaderBarRules.LeaderChangedToast(LeaderTextOf(newLeaderId).heroName ?? newLeaderId), ToastKind.Success);
        }

        // Every draft mutation path ends here (role / tactic rows / ▲▼ / team tactic slots; add / remove / move
        // are blocked in TacticEdit). TacticEdit: hand a deep copy to the match right away (live
        // apply, spec §8.8) — so expiry has nothing left to flush.
        private void OnDraftChanged()
        {
            RefreshTitle();
            RefreshTacticBar(); // lineup changes move the weak-Skirmish suffix and the leader chip (§8.3/§8.4)
            RebindOwned(); // in-lineup / full state
            RefreshRouteButtons();
            RefreshFieldHint(); // the pick hint names the NEXT point number
            RefreshRouteDisplay(); // a pawn moved / a point changed / a hero left → lines + markers follow
            _draftChangedCallback?.Invoke(_draft.ToPreset());
        }

        // ── Waypoints (map-terrain §7) ───────────────────────────────────

        // Route editing allowed for a lineup hero; TacticEdit also needs a LIVING ally (dead heroes have no token, §7.2).
        private bool CanEditRoute(string heroId) =>
            !string.IsNullOrEmpty(heroId) && _draft.Contains(heroId) &&
            (_mode != FormationMode.TacticEdit || _liveAllyIds.Contains(heroId));

        /// <summary>Popup 경로 찍기 / 지우고 다시 찍기 (§7.2). Internal = test seam for the real button path.</summary>
        internal void OnRoutePickClicked()
        {
            string heroId = _selectedHeroId;
            if (!CanEditRoute(heroId)) return;

            DeselectMarker();
            ClosePopup(); // popup closes → pick mode (the selection ring goes; the routed hero keeps the thick line)
            if (!_pick.Begin(_draft, heroId, out bool deleted))
            {
                RefreshFieldHint(); // Begin ends any old mode on refusal — keep "every end path restores the hint"
                return;
            }

            if (deleted) OnDraftChanged(); // "지우고 다시 찍기": the old two points are gone → draft edit
            RefreshFieldHint(); // the hint line carries the instruction while the mode lasts (✅L2, no toast)
            RefreshRouteDisplay();
        }

        /// <summary>
        /// "×" next to the selected marker (§7.2 ✅M3b): deletes that point (① gone → ② becomes ①), deselects, and goes through
        /// the normal draft-changed path. Internal = test seam for the real button path.
        /// </summary>
        internal void OnMarkerDeleteClicked()
        {
            string heroId = _markerHeroId;
            int index = _markerIndex;
            if (heroId == null) return;
            DeselectMarker();
            if (!CanEditRoute(heroId) || !_draft.RemoveWaypoint(heroId, index)) return;
            OnDraftChanged(); // buttons / lines / markers follow
        }

        /// <summary>Popup 지우기 — all points of the selected hero (§7.2). Internal = test seam.</summary>
        internal void OnRouteClearClicked()
        {
            DeselectMarker();
            string heroId = _selectedHeroId;
            if (!CanEditRoute(heroId)) return;
            if (_draft.ClearWaypoints(heroId)) OnDraftChanged();
        }

        // Pick-mode ground press: snap (§4.3) → append; the mode ends itself at 2 points (§7.2). Internal = test seam
        // (EditMode has no pointer / camera).
        internal bool PlaceWaypoint(SimVec2 raw)
        {
            if (!_pick.Active) return false;
            string heroId = _pick.HeroId;
            if (!CanEditRoute(heroId) || !TrySnapWaypoint(raw, heroId, out SimVec2 snapped))
            {
                EndPickMode();
                return false;
            }
            if (!_pick.Place(_draft, snapped.X, snapped.Y))
            {
                EndPickMode();
                return false;
            }

            OnDraftChanged(); // also refreshes the hint: next number while picking, the normal text once the 2nd point ended the mode
            return true;
        }

        // Marker short click (§7.2 ✅M3b): select that marker (× appears next to it). The hero popup is not opened (an open one
        // closes), a pick mode ends first. Clicking the selected marker again keeps it. A hero that cannot be edited (dead in
        // TacticEdit) or a point that does not exist = ignored. Nothing is deleted here.
        internal void HandleMarkerClick(string heroId, int index)
        {
            if (!CanEditRoute(heroId) || index < 0 || index >= _draft.WaypointCountOf(heroId)) return;
            ClosePopup();       // also drops any older marker selection (SelectHero)
            EndPickMode();      // idempotent; redraws when it ended
            _markerHeroId = heroId;
            _markerIndex = index;
            _markerTokenId = WaypointTokenId.Make(heroId, index);
            SetDisplay(_btnMarkerDelete, true);
            PositionMarkerDelete();
        }

        // Idempotent: every marker-deselect path lands here.
        private void DeselectMarker()
        {
            _markerHeroId = null;
            _markerIndex = -1;
            _markerTokenId = null;
            SetDisplay(_btnMarkerDelete, false);
        }

        // The selected point vanished (hero left / point deleted / hero not editable): selection goes with it. Called on every route redraw.
        private void ValidateMarkerSelection()
        {
            if (_markerHeroId == null) return;
            if (!CanEditRoute(_markerHeroId) || _markerIndex >= _draft.WaypointCountOf(_markerHeroId)) DeselectMarker();
        }

        // Marker world (token lifted to the pole middle) → field camera screen → panel → formation-root local — same chain as the popup.
        // Out of view / behind the camera = the button hides until the marker is visible again. No allocation.
        private void PositionMarkerDelete()
        {
            if (_btnMarkerDelete == null || _formationRoot == null || _field == null || Root.panel == null || _markerTokenId == null) return;
            if (!_field.TryGetTokenWorld(_markerTokenId, out UnityEngine.Vector3 world))
            {
                SetDisplay(_btnMarkerDelete, false); // token not (yet) registered
                return;
            }
            world.y += MarkerAnchorHeightM;
            if (!_field.TryWorldToScreen(world, out UnityEngine.Vector2 screen))
            {
                SetDisplay(_btnMarkerDelete, false);
                return;
            }
            UnityEngine.Vector2 local = _formationRoot.WorldToLocal(PanelCoords.ScreenToPanel(Root.panel, screen));
            SetDisplay(_btnMarkerDelete, true);
            _btnMarkerDelete.style.left = local.x;
            _btnMarkerDelete.style.top = local.y;
        }

        // Marker drag release (§7.2): snap (§4.3) → the point moves there ("snap to the moved spot"); anything refused
        // still redraws so the marker returns to its stored point. Works in every mode incl. TacticEdit.
        internal void HandleMarkerDrop(string heroId, int index, SimVec2 raw)
        {
            if (CanEditRoute(heroId) && TrySnapWaypoint(raw, heroId, out SimVec2 snapped) &&
                _draft.MoveWaypoint(heroId, index, snapped.X, snapped.Y))
            {
                OnDraftChanged();
                return;
            }
            RefreshRouteDisplay();
        }

        // Every end path of the pick mode lands here or in EndPickModeQuiet, so the hint line is always restored (✅L2).
        private void EndPickMode()
        {
            if (!_pick.Active) return;
            EndPickModeQuiet();
            RefreshRouteDisplay(); // the thick line goes back to the selected hero (if any)
        }

        // Ends the mode + restores the mode's normal hint; the caller redraws (or is tearing down). Idempotent.
        private void EndPickModeQuiet()
        {
            _pick.End();
            RefreshFieldHint();
        }

        // WaypointRules.Normalize on the single placed / dropped point (team 0), so the screen shows the snapped spot.
        private bool TrySnapWaypoint(SimVec2 raw, string heroId, out SimVec2 snapped)
        {
            _snapBuffer.Clear();
            _snapBuffer.Add(new WaypointData(raw.X, raw.Y));
            RoutePoints r = WaypointRules.Normalize(_snapBuffer, _map, 0, _tuning, heroId);
            snapped = r.Count > 0 ? r[0] : default;
            return r.Count > 0;
        }

        private void RefreshRouteButtons()
        {
            int count = _draft.WaypointCountOf(_selectedHeroId);
            if (_btnRoutePick != null) _btnRoutePick.text = WaypointPickMode.ButtonLabel(count);
            if (_btnRouteClear != null) _btnRouteClear.SetEnabled(count > 0);
        }

        // Edit display (§7.1): every editable ally with points gets a line + markers; the selected / routed hero thick.
        // Redrawn only on draft / selection / pick-mode changes (never per frame). No stage / no material = nothing drawn.
        private void RefreshRouteDisplay()
        {
            ValidateMarkerSelection(); // before the stage check: the selection must not outlive its point even without a stage
            if (_stage == null || !_stage.BeginEditRoutes()) return;

            string focus = _pick.Active ? _pick.HeroId : _selectedHeroId;
            _preview ??= new RoutePathPreview(_map);
            IReadOnlyList<LineupEntryData> heroes = _draft.Heroes;
            for (int i = 0; i < heroes.Count; i++)
            {
                LineupEntryData e = heroes[i];
                if (e == null || e.Waypoints == null || e.Waypoints.Count == 0 || !CanEditRoute(e.HeroId)) continue;

                _routePoints.Clear();
                for (int k = 0; k < e.Waypoints.Count && k < FormationDraft.MaxWaypoints; k++)
                {
                    WaypointData wp = e.Waypoints[k];
                    if (wp != null) _routePoints.Add(new SimVec2(wp.X, wp.Y));
                }
                if (_routePoints.Count == 0) continue;

                _preview.Build(RouteStartSim(e), _routePoints, 0, 0, _routePath);
                _stage.DrawEditRoute(e.HeroId, RouteColorOf(e.HeroId), e.HeroId == focus, _routePath, _routePoints);
            }
            _stage.EndEditRoutes();
        }

        // Route start = the hero's spot: the live token in TacticEdit (battle HeroView), the draft position otherwise.
        private SimVec2 RouteStartSim(LineupEntryData e)
        {
            if (_mode == FormationMode.TacticEdit && _field != null &&
                _field.TryGetTokenWorld(e.HeroId, out UnityEngine.Vector3 world))
            {
                return _field.WorldToSim(world);
            }
            return new SimVec2(e.PosX, e.PosY);
        }

        private UnityEngine.Color RouteColorOf(string heroId)
        {
            HeroInfo hero = _heroes?.Get(heroId);
            return hero != null ? FormationStage.ClassColorOf(_data, hero) : UnityEngine.Color.grey;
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
            // Setup: tabs reload immediately (transient edits, no confirm, spec §8.5); an empty
            // preset loads AutoFill (LoadPreset → MatchLauncher.DraftFor).
            LoadPreset(index);
        }

        internal void OnPrimaryClicked()
        {
            if (_mode == FormationMode.DeckEdit)
            {
                SaveDraft();
                return;
            }
            if (_mode == FormationMode.Setup) StartBattle();
            else ConfirmReady();
        }

        // TacticEdit 준비 완료 (§8.8): disable at once (double-click guard; the controller's
        // EndTacticEdit is state-guarded too), then OnPrimary → MatchEntry → EndTacticEdit.
        // The screen is popped by MatchEntry's next-frame poll (state left TacticEdit).
        private void ConfirmReady()
        {
            if (_primaryLocked) return;
            _primaryLocked = true;
            _btnPrimary?.SetEnabled(false);
            InvokePrimary();
        }

        internal bool IsPrimaryEnabled => _btnPrimary == null || _btnPrimary.enabledSelf;

        // 전투 시작 (§8.5/§8.6): ≥ 1 hero, SetLastUsed(current tab) when that preset is in use
        // (a remember-the-tab, not a save), then the launcher's StartBattle(draft copy).
        private void StartBattle()
        {
            if (_draft.Count == 0)
            {
                ShowToast("영웅을 1명 이상 배치해야 전투를 시작할 수 있습니다.", ToastKind.Failure);
                return;
            }
            if (_onPrimary == null)
            {
                Log.Error("FormationScreen: Setup has no OnPrimary (MatchLauncher.StartBattle) wired.");
                return;
            }
            if (_presets != null && _presets.IsValid(_presetIndex)) _presets.SetLastUsed(_presetIndex);
            _onPrimary(_draft.ToPreset());
        }

        private void InvokePrimary()
        {
            if (_onPrimary == null)
            {
                Log.Warn($"FormationScreen: no primary action wired for mode {_mode}.");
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
                ShowToast("영웅을 1명 이상 배치해야 저장할 수 있습니다.", ToastKind.Failure);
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
                ShowToast("저장에 실패했습니다.", ToastKind.Failure);
                return;
            }

            _draft.MarkClean();
            RefreshTitle();
            ShowToast("저장했습니다.", ToastKind.Success);
        }

        // ── Test seams (EditMode: no panel → no UITK event dispatch) ─────
        internal FormationDraft Draft => _draft;
        internal int PresetIndex => _presetIndex;
        internal string SelectedHeroId => _selectedHeroId;
        internal VisualElement TacticList => _tacticList;
        internal ListDragPhase ListDragPhase => _drag.Phase;
        internal bool IsRoutePickActive => _pick.Active;
        internal string RoutePickHeroId => _pick.HeroId;
        internal string RoutePickButtonText => _btnRoutePick?.text;
        internal bool RouteClearEnabled => _btnRouteClear != null && _btnRouteClear.enabledSelf;
        internal string FieldHintText => _fieldHint?.text;
        internal int LiveRedrawCount => _liveRedrawCount;
        internal void OnEmptyFieldClickedForTest() => OnEmptyFieldClicked();
        internal string SelectedMarkerHeroId => _markerHeroId;
        internal int SelectedMarkerIndex => _markerIndex;
        internal bool MarkerDeleteVisible => _btnMarkerDelete != null && _btnMarkerDelete.style.display.value == DisplayStyle.Flex;
        internal string DescRowText(int index) => _descRows[index].Text?.text;
        internal bool DescRowVisible(int index) => _descRows[index].Row != null && _descRows[index].Row.style.display.value != DisplayStyle.None;
        internal IReadOnlyList<string> MoveTacticLabels => _moveLabels;
        internal IReadOnlyList<string> OpTacticLabels => _opLabels;
        internal string MoveTacticShown => _tacticMove?.value;
        internal string OpTacticShown => _tacticOp?.value;
        internal VisualElement LeaderChipParent => _leaderChip.parent;
        /// <summary>Leader dropdown list texts (item text, unique) in list order.</summary>
        internal IReadOnlyList<string> LeaderDropdownChoices => _tacticLeader?.choices as IReadOnlyList<string>;
        /// <summary>Leader dropdown value = the item text (or "—").</summary>
        internal string LeaderDropdownValue => _tacticLeader?.value;
        /// <summary>What the closed box shows (formatSelectedValueCallback applied): the hero name only.</summary>
        internal string LeaderDropdownClosedText => _tacticLeader != null ? LeaderClosedText(_tacticLeader.value) : null;
        /// <summary>The text the expanded list shows for an item (what formatListItemCallback returns — grey tag for fallen).</summary>
        internal string LeaderDropdownListText(string itemText) =>
            _tacticLeader?.formatListItemCallback != null ? _tacticLeader.formatListItemCallback(itemText) : itemText;
        internal bool LeaderDropdownEnabled => _tacticLeader != null && _tacticLeader.enabledSelf;
        internal string PopupLeaderEffectText => _hpLeaderEffect?.text;
        internal int NameLabelCount => _nameLabels.Count;
        /// <summary>The ◎/△ line on a hero's name label ("" = none shown; null = no such ally label).</summary>
        internal string FollowMarkText(string heroId) =>
            _nameLabels.TryGetValue(heroId, out VisualElement label) ? label.Q<Label>(FollowMarkName)?.text : null;
        internal int EnemyPreviewCount => _enemyPreview.Count;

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

        private void ShowToast(string text, ToastKind kind)
        {
            if (_toast == null)
            {
                Log.Warn($"FormationScreen: ToastLayer missing — '{text}' not shown.");
                return;
            }
            _toast.Show(text, kind);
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
