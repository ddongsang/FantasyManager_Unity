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
    /// (S6); leaving either → pop. One of the few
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
        private FormationScreen _formation; // Setup or TacticEdit screen (one at a time)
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

            MatchState state = _controller.State;
            if (state == _lastState) return;
            MatchState previous = _lastState;
            _lastState = state;

            // Leaving a screen state first (pop), then entering one (push) — both screen states
            // share the single _formation slot.
            if (IsScreenState(previous)) PopFormation();
            if (state == MatchState.Formation) PushSetup();
            else if (state == MatchState.TacticEdit) PushTacticEdit();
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
                RequestBack = ui.HandleBack,
                Close = null,   // back is not allowed (expiry = auto-confirm)
                InitialDraft = controller.PlayerDraftCopy(),
                OnPrimary = _ => controller.EndTacticEdit(),
                OnDraftChanged = d => controller.ApplyPlayerTactics(d),
                LiveTokens = _liveTokens,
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
                RequestBack = ui.HandleBack,
                // Confirmed "전투 준비를 취소하고 로비로" (the screen shows the confirm first).
                Close = () => GameServices.SceneFlow?.LoadLobby(),
                OnPrimary = launcher.StartBattle,
                InitialPresetIndex = launcher.PresetIndex,
                MatchSeed = launcher.MatchSeed,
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
