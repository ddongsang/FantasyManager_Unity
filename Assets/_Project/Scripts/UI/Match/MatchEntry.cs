using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Match;
using UnityEngine;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Match scene UI entry (meta-ui spec §8.9). Polls MatchController.State in
    /// Update (no event subscription — match-flow HUD precedent) and pushes /
    /// pops the formation screen on state transitions: entering Formation →
    /// FormationScreen(Setup); entering TacticEdit → FormationScreen(TacticEdit)
    /// (S6); leaving either → pop; entering MatchEnd → MatchResultScreen (R2, once). One of the few
    /// places allowed to touch GameServices — the screen gets everything by ctor.
    /// </summary>
    [RequireComponent(typeof(UiRoot))]
    public sealed class MatchEntry : MonoBehaviour
    {
        [SerializeField] private MatchController _controller;
        [SerializeField] private MatchLauncher _launcher;

        // Single source: the stage is MatchLauncher's (only MatchLauncher._stage is wired, review S5).
        private FormationStage _stage;
        private UiRoot _ui;
        private MatchState _lastState = MatchState.Booting;
        private bool _mapFailureShown;      // map-terrain §6.5: the failure popup is shown once
        private FormationScreen _formation; // Setup or TacticEdit screen (one at a time)
        private MatchResultScreen _resultScreen; // pushed once at MatchEnd, never popped (scene unload disposes)
        private readonly List<(string heroId, Transform t)> _liveTokens = new(5); // reused TacticEdit token buffer

        private void Start()
        {
            _ui = GetComponent<UiRoot>();
            if (_controller == null || _launcher == null)
            {
                Log.Error("MatchEntry: MatchController / MatchLauncher not assigned.");
                enabled = false;
                return;
            }

            // Transparent, input-less root so the formation screen can be popped (ScreenStack never
            // pops its root) and nothing blocks the 3D view / uGUI HUD when no screen is up.
            _ui.Stack.Push(new MatchRootScreen());

            _stage = _launcher.Stage; // MatchLauncher already warns when it has no stage
            if (_stage != null && _stage.Field != null) _stage.Field.IsPointerOverUi = _ui.IsPointerOverUi;
        }

        // Plain delegate assignment (not an event) — cleared so the field never calls a destroyed UiRoot.
        private void OnDestroy()
        {
            if (_stage != null && _stage.Field != null) _stage.Field.IsPointerOverUi = null;
        }

        private void Update()
        {
            if (_controller == null || _ui == null) return;

            // map-terrain §6.5 — the match start failure (map / enemy deck, ✅M6-G) is read here with the State (no
            // event). Shown once; the match stays in Booting (no Formation), so nothing below fires.
            if (!_mapFailureShown && _launcher != null && _launcher.MapLoadFailed)
            {
                _mapFailureShown = true;
                ShowMapLoadFailure(_launcher.StartFailure);
                return;
            }

            MatchState state = _controller.State;
            if (state == _lastState) return;
            MatchState previous = _lastState;
            _lastState = state;

            // Leaving a screen state first (pop), then entering one (push) — both screen states
            // share the single _formation slot.
            if (IsScreenState(previous)) PopFormation();
            if (state == MatchState.Formation) PushSetup();
            else if (state == MatchState.TacticEdit) PushTacticEdit();
            else if (state == MatchState.MatchEnd) PushResult();
        }

        /// <summary>
        /// MatchEnd (rewards-season §7.2): push the result screen exactly once. Settlement + Stats
        /// are already final (the controller finishes both BEFORE State becomes MatchEnd). No back —
        /// the screen has [로비로] / [한번 더] only. The scene unload disposes it (UiRoot.OnDestroy).
        /// </summary>
        private void PushResult()
        {
            if (_resultScreen != null) return; // already shown (the state edge fires once; defensive)

            UiScreenCatalog catalog = _ui.Catalog;
            if (catalog == null || catalog.MatchResult == null)
            {
                // Fallback exit: without the result screen the player would be stuck at MatchEnd
                // (HUD widgets are hidden). Settlement is already saved, so returning loses nothing.
                Log.Error("MatchEntry: UiScreenCatalog / MatchResult UXML not assigned — returning to the Lobby.");
                GameServices.SceneFlow?.LoadLobby();
                return;
            }

            MatchController c = _controller;
            _resultScreen = new MatchResultScreen(new MatchResultArgs
            {
                Tree = catalog.MatchResult,
                Outcome = c.Outcome,
                Team0Hp = c.Team0SurvivingHp,
                Team0MaxHp = c.Team0MaxHp,
                Team1Hp = c.Team1SurvivingHp,
                Team1MaxHp = c.Team1MaxHp,
                Settlement = c.Settlement,
                Stats = c.Stats,
                IsTestRun = c.IsTestRun,
                Data = GameServices.Data,
                Heroes = GameServices.Heroes,
                SceneFlow = GameServices.SceneFlow,
                Presets = GameServices.DeckPresets,
            });
            _ui.Stack.Push(_resultScreen);
        }

        // map-terrain §6.2 — one-button popup; [로비로] and Back/Esc both return to the Lobby. If the popup cannot open
        // (confirm tree missing / another modal open) the player would be stuck in an empty Booting scene → go now.
        private void ShowMapLoadFailure(MatchStartFailure reason)
        {
            Action toLobby = () => GameServices.SceneFlow?.LoadLobby();
            if (ShowStartFailurePopup(_ui.Modal, reason, toLobby)) return;
            Log.Error("MatchEntry: the match-start failure popup could not be shown — returning to the Lobby.");
            toLobby();
        }

        // map-terrain §6.2 (M5a-Q2): shared ConfirmPopup, single-button mode.
        internal const string MapLoadFailedTitle = "맵 로드 실패";
        internal const string MapLoadFailedText = "맵을 불러오지 못했습니다";
        internal const string MapLoadFailedButton = "로비로";
        // map-terrain §10.2 / §6.5 (✅M6-G): enemy deck broken — same popup path, different text.
        internal const string EnemyDeckFailedTitle = "매치 준비 실패";
        internal const string EnemyDeckFailedText = "적 덱을 불러오지 못했습니다";

        /// <summary>
        /// §6.2 map-load failure popup (test seam) = <see cref="ShowStartFailurePopup"/> with
        /// <see cref="MatchStartFailure.Map"/>.
        /// </summary>
        internal static bool ShowMapLoadFailurePopup(ModalLayer modal, Action toLobby) =>
            ShowStartFailurePopup(modal, MatchStartFailure.Map, toLobby);

        /// <summary>
        /// §6.2/§6.5 match-start failure popup (test seam): text by <paramref name="reason"/> (EnemyDeck = "매치 준비 실패",
        /// anything else = the map text), one button (cancelLabel null) — OK and Back/Esc run <paramref name="toLobby"/>
        /// once. false = the modal layer refused (null / a modal already open / no tree).
        /// </summary>
        internal static bool ShowStartFailurePopup(ModalLayer modal, MatchStartFailure reason, Action toLobby)
        {
            if (modal == null) return false;
            bool deck = reason == MatchStartFailure.EnemyDeck;
            return modal.ShowConfirm(deck ? EnemyDeckFailedTitle : MapLoadFailedTitle,
                deck ? EnemyDeckFailedText : MapLoadFailedText, MapLoadFailedButton, null, toLobby);
        }

        private static bool IsScreenState(MatchState s) => s == MatchState.Formation || s == MatchState.TacticEdit;

        /// <summary>
        /// TacticEdit (meta-ui §8.8/§8.9): FormationScreen(TacticEdit) over the live battle —
        /// input = the controller's stored draft (earlier edits visible), every edit applied at
        /// once (OnDraftChanged → ApplyPlayerTactics), 준비 완료 → EndTacticEdit (state-guarded,
        /// expiry takes the same path). Tokens = living ally HeroViews (spectator camera stays).
        /// </summary>
        private void PushTacticEdit()
        {
            UiScreenCatalog catalog = _ui.Catalog;
            if (catalog == null || catalog.Formation == null)
            {
                Log.Error("MatchEntry: UiScreenCatalog / Formation UXML not assigned.");
                return;
            }

            UiRoot ui = _ui;
            MatchController controller = _controller;
            _launcher.CollectLiveAllies(_liveTokens); // consumed in the screen ctor (AttachLiveTokens)
            _formation = new FormationScreen(new FormationScreenArgs
            {
                Mode = FormationMode.TacticEdit,
                Tree = catalog.Formation,
                LineupItemTree = catalog.LineupListItem,
                TacticRowTree = catalog.TacticSlotRow,
                Data = GameServices.Data,
                Heroes = GameServices.Heroes,
                Presets = null, // no preset tabs / saving in TacticEdit (no Changed subscription either)
                Stage = _stage,
                Modal = ui.Modal,
                Toast = ui.Toast,
                RequestBack = ui.HandleBack,
                Close = null,  // back is not allowed (expiry = auto-confirm)
                InitialDraft = controller.PlayerDraftCopy(),
                OnPrimary = _ => controller.EndTacticEdit(),
                OnDraftChanged = d => controller.ApplyPlayerTactics(d),
                LiveTokens = _liveTokens,
                Map = controller.Map, // map-terrain §4.5: the match's SimMap (= MatchSetup.Map; null = open map)
                // deck-leader §8.1 / §8.2: the screen re-reads the current leader on every refresh (no event) and
                // reads LeaderAutoReplaced once when it opens (the toast).
                LeaderId = () => controller.LeaderIdOf(0),
                SetLeader = controller.SetLeader,
                LeaderAutoReplaced = () => controller.LeaderAutoReplaced,
            });
            ui.Stack.Push(_formation);
        }

        private void PushSetup()
        {
            UiScreenCatalog catalog = _ui.Catalog;
            if (catalog == null || catalog.Formation == null)
            {
                Log.Error("MatchEntry: UiScreenCatalog / Formation UXML not assigned.");
                return;
            }

            UiRoot ui = _ui;
            MatchLauncher launcher = _launcher;
            _formation = new FormationScreen(new FormationScreenArgs
            {
                Mode = FormationMode.Setup,
                Tree = catalog.Formation,
                LineupItemTree = catalog.LineupListItem,
                TacticRowTree = catalog.TacticSlotRow,
                Data = GameServices.Data,
                Heroes = GameServices.Heroes,
                Presets = GameServices.DeckPresets,
                Stage = _stage,
                Modal = ui.Modal,
                Toast = ui.Toast,
                RequestBack = ui.HandleBack,
                // Confirmed "전투 준비를 취소하고 로비로" (the screen shows the confirm first).
                Close = () => GameServices.SceneFlow?.LoadLobby(),
                OnPrimary = launcher.StartBattle,
                InitialPresetIndex = launcher.PresetIndex,
                MatchSeed = launcher.MatchSeed,
                // map-terrain §6.2 ✅N7: Setup runs before MatchSetup exists → the launcher's map (the same instance Build
                // gets later). Formation is entered only after the load succeeded, so it is final here (null = open map).
                Map = launcher.Map,
            });
            ui.Stack.Push(_formation);
        }

        private void PopFormation()
        {
            if (_formation == null) return;
            // Dispose = unbind; Setup: the launcher already deactivated the stage; TacticEdit: DetachLiveTokens.
            if (_ui.Stack.Top == _formation) _ui.Stack.Pop();
            else _formation.Dispose();                         // defensive: something covered it
            _formation = null;
        }

        /// <summary>Empty stack root for the Match scene (picking-mode Ignore, no bindings).</summary>
        private sealed class MatchRootScreen : ScreenController
        {
            public MatchRootScreen() : base(new VisualElement { name = "match-root", pickingMode = PickingMode.Ignore })
            {
            }
        }
    }
}
