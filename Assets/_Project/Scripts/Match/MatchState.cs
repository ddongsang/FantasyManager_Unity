namespace FantasyManager.Match
{
    /// <summary>
    /// Match Scene state machine states (match-flow spec §2.1). TacticEdit
    /// exists as a placeholder — v1 passes through it as an automatic stub
    /// (spec §2.3, no editing UI yet); 6단계 AI + 8단계 UI fill it with the
    /// real 30s tactic-edit flow. Keeping the state now means a later step
    /// only has to fill it in, not restructure the state machine.
    /// </summary>
    public enum MatchState
    {
        Booting,
        RoundInProgress,
        RoundEnd,
        TacticEdit,
        MatchEnd,
    }
}
