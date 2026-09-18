using TMPro;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Minimal match HUD (match-flow spec §10) — polls MatchController every
    /// frame (continuous state, no event subscriptions/lifecycle to manage).
    /// v1-only placement in the Match asmdef (spec §1.2, HUD-is-pure-display
    /// exception) — opportunistic move to the UI asmdef once tactic-edit
    /// screens land in 8단계.
    /// </summary>
    public class MatchHud : MonoBehaviour
    {
        [SerializeField] private MatchController _controller;
        [SerializeField] private TMP_Text _roundText;
        [SerializeField] private TMP_Text _timerText;
        [SerializeField] private TMP_Text _stateText;
        [SerializeField] private TMP_Text _speedButtonLabel; // shows current speed on the single cycle button
        [SerializeField] private GameObject _matchEndPanel;
        [SerializeField] private TMP_Text _matchEndText;

        // Single speed button cycles 1x -> 2x -> 4x -> 1x (spec §10) — the UE
        // IA_ToggleSpeed toggle pattern, one control instead of three buttons.
        public void CycleSpeed() => _controller?.SetSpeed(_controller.Speed >= 4 ? 1 : _controller.Speed * 2);

        private void Update()
        {
            if (_controller == null) return;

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

        private static string FormatTime(float seconds)
        {
            int whole = Mathf.CeilToInt(seconds);
            int m = whole / 60;
            int s = whole % 60;
            return $"{m:00}:{s:00}";
        }
    }
}
