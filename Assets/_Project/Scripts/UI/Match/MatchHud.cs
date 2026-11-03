using FantasyManager.Match;
using TMPro;
using UnityEngine;

namespace FantasyManager.UI
{
    /// <summary>
    /// Match HUD (match-flow spec §10, meta-ui spec §8.10) — polls MatchController every
    /// frame (continuous state, no event subscriptions/lifecycle to manage). Uses only
    /// PUBLIC Match APIs (moving to the UI asmdef / FantasyManager.UI changes nothing here).
    /// S5: round / timer / speed are hidden while State == Formation (the Setup screen
    /// owns the view, meta-ui §8.6).
    /// S6: the time cell shows the TacticEdit countdown (StateTimeRemaining, label
    /// "작전 시간"); the speed button is greyed + locked there (wall-clock window, first-playable I-3).
    /// R2 (rewards-season §7.4): the uGUI MatchEnd panel (verdict / score / 로비로) moved to the UITK
    /// MatchResultScreen; here the battle widgets are simply hidden at MatchEnd (same path as Formation).
    /// </summary>
    public class MatchHud : MonoBehaviour
    {
        private const string TacticEditStateLabel = "작전 시간";

        [SerializeField] private MatchController _controller;
        [SerializeField] private TMP_Text _roundText;
        [SerializeField] private TMP_Text _timerText;
        [SerializeField] private TMP_Text _stateText;
        [SerializeField] private TMP_Text _speedButtonLabel; // shows current speed on the single cycle button
        [Tooltip("The speed cycle button's GameObject — hidden during Formation / MatchEnd (optional; falls back to the label).")]
        [SerializeField] private GameObject _speedButton;
        [SerializeField] private SpectatorCameraRig _cameraRig;
        [SerializeField] private TMP_Text _zoomButtonLabel; // shows the current camera mode on the toggle button
        [Tooltip("The zoom toggle button's GameObject — hidden during Formation / MatchEnd (optional; falls back to the label).")]
        [SerializeField] private GameObject _zoomButton;

        private const float SpeedLockedAlpha = 0.4f;
        private const string ZoomOnLabel = "줌 ON";
        private const string ZoomOffLabel = "줌 OFF";

        private bool _battleWidgetsShown = true;
        private bool _speedLocked;
        // Speed lock in TacticEdit (first-playable I-3) — a CanvasGroup blocks the Button without
        // referencing the uGUI assembly (UI asmdef has no UnityEngine.UI reference). Added at runtime.
        private CanvasGroup _speedGroup;

        private void Awake()
        {
            if (_speedButton != null && !_speedButton.TryGetComponent(out _speedGroup))
            {
                _speedGroup = _speedButton.AddComponent<CanvasGroup>();
            }
        }

        // Single speed button cycles 1x -> 2x -> 4x -> 1x (spec §10) — the UE
        // IA_ToggleSpeed toggle pattern, one control instead of three buttons.
        // Ignored in TacticEdit (wall-clock window — speed has no effect there, I-3).
        public void CycleSpeed()
        {
            if (_controller == null || _controller.State == MatchState.TacticEdit) return;
            _controller.SetSpeed(_controller.Speed >= 4 ? 1 : _controller.Speed * 2);
        }

        // Full view <-> closer view (match-flow spec §9). Stays usable in TacticEdit: same spectator camera.
        public void ToggleCameraZoom()
        {
            if (_cameraRig != null) _cameraRig.SetCloseUp(!_cameraRig.CloseUp);
        }

        private void Update()
        {
            if (_controller == null) return;

            MatchState state = _controller.State;
            // Formation: the Setup screen owns the view. MatchEnd: the result screen owns it (no overlap).
            bool hideWidgets = state == MatchState.Formation || state == MatchState.MatchEnd;
            SetBattleWidgetsVisible(!hideWidgets);
            if (hideWidgets) return;

            bool tacticEdit = state == MatchState.TacticEdit;
            SetSpeedLocked(tacticEdit);
            if (_roundText != null) _roundText.text = $"{_controller.CurrentRound + 1} / {_controller.MaxRounds}";
            if (_timerText != null)
            {
                // Same cell, same mm:ss (UE Txt_Time reuse): TacticEdit = edit countdown, else round time.
                _timerText.text = FormatTime(tacticEdit ? _controller.StateTimeRemaining : _controller.RoundTimeRemaining);
            }
            if (_stateText != null) _stateText.text = tacticEdit ? TacticEditStateLabel : state.ToString();
            if (_speedButtonLabel != null) _speedButtonLabel.text = $"{_controller.Speed}x";
            if (_zoomButtonLabel != null && _cameraRig != null)
            {
                _zoomButtonLabel.text = _cameraRig.CloseUp ? ZoomOnLabel : ZoomOffLabel;
            }
        }

        // Toggles only on change (no per-frame SetActive churn).
        private void SetBattleWidgetsVisible(bool visible)
        {
            if (_battleWidgetsShown == visible) return;
            _battleWidgetsShown = visible;

            SetActive(_roundText, visible);
            SetActive(_timerText, visible);
            SetActive(_stateText, visible);
            if (_speedButton != null) _speedButton.SetActive(visible);
            else SetActive(_speedButtonLabel, visible);
            if (_zoomButton != null) _zoomButton.SetActive(visible);
            else SetActive(_zoomButtonLabel, visible);
        }

        // Greyed + non-interactable while locked; toggles only on change.
        private void SetSpeedLocked(bool locked)
        {
            if (_speedLocked == locked || _speedGroup == null) return;
            _speedLocked = locked;
            _speedGroup.interactable = !locked;
            _speedGroup.blocksRaycasts = !locked;
            _speedGroup.alpha = locked ? SpeedLockedAlpha : 1f;
        }

        private static void SetActive(Component c, bool active)
        {
            if (c != null) c.gameObject.SetActive(active);
        }

        private static string FormatTime(float seconds)
        {
            int whole = Mathf.CeilToInt(seconds);
            int m = whole / 60;
            int s = whole % 60;
            return $"{m:00}:{s:00}";
        }
    }
}
