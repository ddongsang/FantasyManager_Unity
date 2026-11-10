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

        // Attack motion comparison (combat-baseline §13.3). Mirrors AttackMotionSettings; pushed on enable and on
        // every Inspector edit (OnValidate also fires for edits made in Play Mode). Defaults match the settings.
        [Header("Attack motion (combat-baseline §13.3) — TODO provisional")]
        [Tooltip("None / SpeedUp (B: play faster) / CutToMove (C: blend to Move when the hero walks again) / SpeedUpAndCut (B+C).")]
        [SerializeField] private AttackMotionMode _attackMotionMode = AttackMotionSettings.DefaultMode;
        [Tooltip("B: playback speed multiplier of basic Attack/Attack2 states. Needs the AttackSpeed animator parameter (rebuild animators).")]
        [SerializeField] private float _attackSpeedMul = AttackMotionSettings.DefaultAttackSpeedMul;
        [Tooltip("C: seconds to blend from an attack motion into Move.")]
        [SerializeField] private float _cutBlendSeconds = AttackMotionSettings.DefaultCutBlendSeconds;
        [Tooltip("Fraction of the attack motion (normalized time) up to which Hit/Dodge cannot cut it.")]
        [Range(0f, 1f)]
        [SerializeField] private float _attackProtectFraction = AttackMotionSettings.DefaultAttackProtectFraction;
        [Tooltip("Max playback speed of the stun Hit motion (clip length / stun seconds, clamped to 1..this). Needs the HitSpeed parameter.")]
        [SerializeField] private float _hitSpeedMax = AttackMotionSettings.DefaultHitSpeedMax;

        private void OnEnable() => PushAttackMotionSettings();

        private void OnValidate() => PushAttackMotionSettings();

        private void PushAttackMotionSettings()
        {
            AttackMotionSettings.Mode = _attackMotionMode;
            AttackMotionSettings.AttackSpeedMul = Mathf.Max(0.1f, _attackSpeedMul);
            AttackMotionSettings.CutBlendSeconds = Mathf.Max(0f, _cutBlendSeconds);
            AttackMotionSettings.AttackProtectFraction = Mathf.Clamp01(_attackProtectFraction);
            AttackMotionSettings.HitSpeedMax = Mathf.Max(1f, _hitSpeedMax);
        }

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
