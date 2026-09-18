namespace FantasyManager.Match
{
    /// <summary>
    /// Match-wide tuning loaded from ConstantTable at launch (match-flow spec
    /// §11). Plain POCO — this asmdef allows UnityEngine, but nothing here
    /// needs it.
    ///
    /// Match_TacticEdit_Seconds also exists in ConstantTable but is
    /// deliberately NOT read into this config: v1's between-round stub
    /// pacing is a MatchController [SerializeField] (spec §2.3/§12) so it can
    /// be tuned in Play Mode without touching data; the real 30s value is
    /// consumed starting 8단계 (carried-but-unused, same pattern as
    /// EnemyPreset's role columns).
    /// </summary>
    public class MatchConfig
    {
        public int MaxRounds;
        public float RoundLengthSeconds;
        public float TickRateHz;

        // dt for CombatSimulation. Broken data (<=0 Hz) falls back to 30 Hz, not
        // 0 — a 0 interval would soft-lock the pump (MaxTicksPerFrame spins each
        // frame with Elapsed never advancing, so the round never time-expires).
        public float TickInterval => TickRateHz > 0f ? 1f / TickRateHz : 1f / 30f;
    }
}
