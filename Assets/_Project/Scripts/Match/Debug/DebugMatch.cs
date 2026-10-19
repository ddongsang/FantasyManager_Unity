#if UNITY_EDITOR
using FantasyManager.Core;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Dev-only match harness (first-playable spec §8), DebugAcquisition pattern. Attach to any
    /// Match-scene GameObject and use the context menu. Editor-only. Lives in the Match asmdef
    /// (App does not reference Match) so it can call MatchController's internal debug hooks.
    /// </summary>
    public sealed class DebugMatch : MonoBehaviour
    {
        [Tooltip("Optional — found in the scene on click when empty.")]
        [SerializeField] private MatchController _controller;

        // Rounds 1–2 → TacticEdit; last round → MatchEnd (+ settlement for a lobby match).
        // Must be clicked before a wipe — a wiped round has already ended the match.
        [ContextMenu("End Round Now")]
        private void EndRoundNow()
        {
            MatchController controller = ResolveController();
            if (controller == null) return;

            if (controller.DebugEndRound())
            {
                Log.Info($"DebugMatch: round {controller.CurrentRound + 1} force-ended.");
            }
            else
            {
                Log.Warn($"DebugMatch: End Round Now ignored — state={controller.State} (needs RoundInProgress).");
            }
        }

        // Click-time lookup only (never per frame).
        private MatchController ResolveController()
        {
            if (_controller == null) _controller = FindAnyObjectByType<MatchController>();
            if (_controller == null) Log.Warn("DebugMatch: no MatchController in the scene (enter Play in the Match scene).");
            return _controller;
        }
    }
}
#endif
