using System.Globalization;
using FantasyManager.Core;
using FantasyManager.Match;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FantasyManager.UI
{
    /// <summary>
    /// Match HUD (match-flow spec §10, meta-ui spec §8.10) — polls MatchController every
    /// frame (continuous state, no event subscriptions/lifecycle to manage). Uses only
    /// PUBLIC Match APIs (moving to the UI asmdef / FantasyManager.UI changes nothing here).
    /// S5: round / timer / speed are hidden while State == Formation (the Setup screen
    /// owns the view, meta-ui §8.6).
    /// S6: the time cell shows the TacticEdit countdown (StateTimeRemaining, label
    /// "작전 시간"); MatchEnd shows the normalized-HP verdict + score line + "로비로".
    /// </summary>
    public class MatchHud : MonoBehaviour
    {
        private const string TacticEditStateLabel = "작전 시간";

        [SerializeField] private MatchController _controller;
        [SerializeField] private TMP_Text _roundText;
        [SerializeField] private TMP_Text _timerText;
        [SerializeField] private TMP_Text _stateText;
        [SerializeField] private TMP_Text _speedButtonLabel; // shows current speed on the single cycle button
        [Tooltip("The speed cycle button's GameObject — hidden during Formation (optional; falls back to the label).")]
        [SerializeField] private GameObject _speedButton;
        [SerializeField] private GameObject _matchEndPanel;
        [SerializeField] private TMP_Text _matchEndText;   // score line (아군 HP … · 적 HP …)

        [Header("MatchEnd verdict (S6)")]
        [SerializeField] private TMP_Text _verdictText;    // 승리 / 패배 / 무승부
        [SerializeField] private Button _lobbyButton;      // OnClick → ReturnToLobby (wired in the Inspector)
        // = ui-style-guide §3.5 Win / Lose (Theme.uss --color-win / --color-lose). Draw: the guide has no
        // "warning" token — the stat "중" amber (#DCA43A) is used.
        [SerializeField] private Color _winColor = new Color32(0x3E, 0x9E, 0x6E, 0xFF);
        [SerializeField] private Color _loseColor = new Color32(0xC2, 0x4B, 0x3E, 0xFF);
        [SerializeField] private Color _drawColor = new Color32(0xDC, 0xA4, 0x3A, 0xFF);

        private bool _battleWidgetsShown = true;
        private bool _matchEndShown;       // verdict/score written once (values are final at MatchEnd)

        // Single speed button cycles 1x -> 2x -> 4x -> 1x (spec §10) — the UE
        // IA_ToggleSpeed toggle pattern, one control instead of three buttons.
        public void CycleSpeed()
        {
            if (_controller != null) _controller.SetSpeed(_controller.Speed >= 4 ? 1 : _controller.Speed * 2);
        }

        /// <summary>
        /// "로비로" (meta-ui §8.10): user click only — no automatic return (design §5.3). The button
        /// is disabled at once (no double scene load); a missing SceneFlow re-enables it + Error.
        /// </summary>
        public void ReturnToLobby()
        {
            if (_lobbyButton != null) _lobbyButton.interactable = false;

            SceneFlow flow = GameServices.SceneFlow; // plain C# service (not a UnityEngine.Object)
            if (flow == null)
            {
                Log.Error("MatchHud.ReturnToLobby: GameServices.SceneFlow is not available — cannot load the Lobby.");
                if (_lobbyButton != null) _lobbyButton.interactable = true;
                return;
            }
            flow.LoadLobby();
        }

        private void Update()
        {
            if (_controller == null) return;

            MatchState state = _controller.State;
            bool inFormation = state == MatchState.Formation;
            SetBattleWidgetsVisible(!inFormation);
            if (inFormation) return;

            bool tacticEdit = state == MatchState.TacticEdit;
            if (_roundText != null) _roundText.text = $"{_controller.CurrentRound + 1} / {_controller.MaxRounds}";
            if (_timerText != null)
            {
                // Same cell, same mm:ss (UE Txt_Time reuse): TacticEdit = edit countdown, else round time.
                _timerText.text = FormatTime(tacticEdit ? _controller.StateTimeRemaining : _controller.RoundTimeRemaining);
            }
            if (_stateText != null) _stateText.text = tacticEdit ? TacticEditStateLabel : state.ToString();
            if (_speedButtonLabel != null) _speedButtonLabel.text = $"{_controller.Speed}x";

            bool isMatchEnd = state == MatchState.MatchEnd;
            if (_matchEndPanel != null && _matchEndPanel.activeSelf != isMatchEnd) _matchEndPanel.SetActive(isMatchEnd);
            if (isMatchEnd && !_matchEndShown)
            {
                _matchEndShown = true;
                ShowMatchEnd();
            }
        }

        private void ShowMatchEnd()
        {
            // Called once per match — an unwired "로비로" leaves the player with no way back (build sheet §15).
            if (_verdictText == null || _lobbyButton == null)
            {
                Log.Warn("MatchHud: Verdict Text / Lobby Button not assigned (meta-ui §15 S6 build sheet).");
            }

            float hp0 = _controller.Team0SurvivingHp;
            float hp1 = _controller.Team1SurvivingHp;
            MatchOutcome outcome = _controller.Outcome;

            if (_verdictText != null)
            {
                _verdictText.text = outcome switch
                {
                    MatchOutcome.Win => "승리",
                    MatchOutcome.Lose => "패배",
                    _ => "무승부",
                };
                _verdictText.color = outcome switch
                {
                    MatchOutcome.Win => _winColor,
                    MatchOutcome.Lose => _loseColor,
                    _ => _drawColor,
                };
            }

            if (_matchEndText != null)
            {
                int pct0 = Mathf.RoundToInt(MatchVerdict.Ratio(hp0, _controller.Team0MaxHp) * 100f);
                int pct1 = Mathf.RoundToInt(MatchVerdict.Ratio(hp1, _controller.Team1MaxHp) * 100f);
                _matchEndText.text = string.Format(CultureInfo.InvariantCulture,
                    "아군 HP {0:F0} ({1}%) · 적 HP {2:F0} ({3}%)", hp0, pct0, hp1, pct1);
            }

            if (_lobbyButton != null) _lobbyButton.interactable = true;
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
