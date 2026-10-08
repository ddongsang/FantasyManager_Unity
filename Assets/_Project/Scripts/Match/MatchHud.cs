using TMPro;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Minimal match HUD (match-flow spec §10) — polls MatchController every
    /// frame (continuous state, no event subscriptions/lifecycle to manage).
    /// v1-only placement in the Match asmdef (spec §1.2, HUD-is-pure-display
    /// exception) — the move to the UI asmdef + "로비로" button is S6 (meta-ui §8.10).
    /// S5: round / timer / speed are hidden while State == Formation (the Setup
    /// screen owns the view, meta-ui §8.6).
    /// </summary>
    public class MatchHud : MonoBehaviour
    {
        [SerializeField] private MatchController _controller;
        [SerializeField] private TMP_Text _roundText;
        [SerializeField] private TMP_Text _timerText;
        [SerializeField] private TMP_Text _stateText;
        [SerializeField] private TMP_Text _speedButtonLabel; // shows current speed on the single cycle button
        [Tooltip("The speed cycle button's GameObject — hidden during Formation (optional; falls back to the label).")]
        [SerializeField] private GameObject _speedButton;
        [SerializeField] private GameObject _matchEndPanel;
        [SerializeField] private TMP_Text _matchEndText;

        private bool _battleWidgetsShown = true;

        // Single speed button cycles 1x -> 2x -> 4x -> 1x (spec §10) — the UE
        // IA_ToggleSpeed toggle pattern, one control instead of three buttons.
        public void CycleSpeed() => _controller?.SetSpeed(_controller.Speed >= 4 ? 1 : _controller.Speed * 2);

        private void Update()
        {
            if (_controller == null) return;

            bool inFormation = _controller.State == MatchState.Formation;
            SetBattleWidgetsVisible(!inFormation);
            if (inFormation) return;

            if (_roundText != null) _roundText.text = $"{_controller.CurrentRound + 1} / {_controller.MaxRounds}";
            if (_timerText != null) _timerText.text = FormatTime(_controller.RoundTimeRemaining);
            if (_stateText != null) _stateText.text = _controller.State.ToString();
            if (_speedButtonLabel != null) _speedButtonLabel.text = $"{_controller.Speed}x";

            bool isMatchEnd = _controller.State == MatchState.MatchEnd;
            if (_matchEndPanel != null) _matchEndPanel.SetActive(isMatchEnd);
            if (isMatchEnd && _matchEndText != null)
            {
                _matchEndText.text = $"Team0 HP {_controller.Team0SurvivingHp:F0}  -  Team1 HP {_controller.Team1SurvivingHp:F0}";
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
            if (!visible && _matchEndPanel != null) _matchEndPanel.SetActive(false);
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
