namespace FantasyManager.Match
{
    /// <summary>
    /// Match-wide tuning loaded from ConstantTable at launch (match-flow spec
    /// §11). Plain POCO — this asmdef allows UnityEngine, but nothing here
    /// needs it.
    ///
    /// TacticEditSeconds = ConstantTable Match_TacticEdit_Seconds (meta-ui
    /// §8.8, S6): the real between-round edit window, read by
    /// MatchLauncher.LoadConfig (fallback 30). It replaces the pre-S6
    /// MatchController stub field. Wall-clock seconds (speed-independent) —
    /// it never feeds the sim, so it is determinism-neutral.
    /// </summary>
    public class MatchConfig
    {
        public const float DefaultTacticEditSeconds = 30f;

        public int MaxRounds;
        public float RoundLengthSeconds;
        public float TickRateHz;
        public float TacticEditSeconds = DefaultTacticEditSeconds;

        // dt for CombatSimulation. Broken data (<=0 Hz) falls back to 30 Hz, not
        // 0 — a 0 interval would soft-lock the pump (MaxTicksPerFrame spins each
        // frame with Elapsed never advancing, so the round never time-expires).
        public float TickInterval => TickRateHz > 0f ? 1f / TickRateHz : 1f / 30f;

        // Broken data (<=0) falls back to the default window instead of skipping the
        // edit phase silently (same guard philosophy as TickInterval).
        public float TacticEditDuration => TacticEditSeconds > 0f ? TacticEditSeconds : DefaultTacticEditSeconds;
    }
}
