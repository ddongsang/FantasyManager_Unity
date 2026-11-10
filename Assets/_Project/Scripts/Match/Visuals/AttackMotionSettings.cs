using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// How the basic-attack motion tail is handled (combat-baseline §13.3). View only — never read by the sim.
    /// SpeedUp = B (play faster), CutToMove = C (blend to Move once the hero walks again).
    /// </summary>
    public enum AttackMotionMode
    {
        None = 0,
        SpeedUp = 1,
        CutToMove = 2,
        SpeedUpAndCut = 3,
    }

    /// <summary>
    /// Static, allocation-free view tuning for attack/hit motion (combat-baseline §13.3–§13.5). HeroModel reads it
    /// every time; DebugMatch (Editor) writes it from the Inspector so the modes can be compared in Play Mode.
    /// Values are TODO provisional (§13.9 Q7/Q8). Static state: tests that touch it must call
    /// <see cref="ResetToDefaults"/> in SetUp/TearDown.
    /// </summary>
    public static class AttackMotionSettings
    {
        public const AttackMotionMode DefaultMode = AttackMotionMode.CutToMove;
        public const float DefaultAttackSpeedMul = 1.3f;
        public const float DefaultCutBlendSeconds = 0.15f;
        public const float DefaultAttackProtectFraction = 0.45f;
        public const float DefaultHitSpeedMax = 2.0f;

        public static AttackMotionMode Mode = DefaultMode;
        public static float AttackSpeedMul = DefaultAttackSpeedMul;
        public static float CutBlendSeconds = DefaultCutBlendSeconds;
        public static float AttackProtectFraction = DefaultAttackProtectFraction;
        public static float HitSpeedMax = DefaultHitSpeedMax;

        // Enter Play Mode with domain reload off keeps statics: reset before any scene object (DebugMatch.OnEnable
        // pushes its Inspector values after this), so a previous session's values never leak (review 2026-11-10).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => ResetToDefaults();

        public static void ResetToDefaults()
        {
            Mode = DefaultMode;
            AttackSpeedMul = DefaultAttackSpeedMul;
            CutBlendSeconds = DefaultCutBlendSeconds;
            AttackProtectFraction = DefaultAttackProtectFraction;
            HitSpeedMax = DefaultHitSpeedMax;
        }

        public static bool UsesSpeedUp(AttackMotionMode mode) =>
            mode == AttackMotionMode.SpeedUp || mode == AttackMotionMode.SpeedUpAndCut;

        public static bool UsesCut(AttackMotionMode mode) =>
            mode == AttackMotionMode.CutToMove || mode == AttackMotionMode.SpeedUpAndCut;

        /// <summary>Value of the AttackSpeed animator parameter for a mode (§13.3 B). Pure.</summary>
        public static float AttackSpeedFor(AttackMotionMode mode, float speedMul) =>
            UsesSpeedUp(mode) && speedMul > 0f ? speedMul : 1f;

        /// <summary>
        /// Value of the HitSpeed animator parameter (§13.5): hitClipLength / stunSeconds clamped to [1, max].
        /// Unknown clip length or a non-positive stun leaves the natural speed (1). Pure.
        /// </summary>
        public static float HitSpeedFor(float hitClipLength, float stunSeconds, float max)
        {
            if (hitClipLength <= 0f || stunSeconds <= 0f) return 1f;
            float upper = max < 1f ? 1f : max;
            return Mathf.Clamp(hitClipLength / stunSeconds, 1f, upper);
        }

        /// <summary>
        /// §13.4: a basic Attack/Attack2 state shields the hero from Hit/Dodge only while its normalized time is
        /// below the protect fraction (the swing's impact). Pure.
        /// </summary>
        public static bool IsAttackProtected(float normalizedTime, float protectFraction) =>
            normalizedTime < protectFraction;
    }
}
