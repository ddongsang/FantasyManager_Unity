namespace FantasyManager.Match
{
    /// <summary>
    /// Match Scene state machine states (match-flow spec §2.1, meta-ui spec §8.6).
    /// Booting → Formation (Setup screen, S5) → RoundInProgress → RoundEnd →
    /// TacticEdit (30s edit window, S6) → … → MatchEnd.
    /// Formation is appended LAST so existing int values never shift (no
    /// serialized MatchState exists today; kept defensive).
    /// </summary>
    public enum MatchState
    {
        Booting,
        RoundInProgress,
        RoundEnd,
        TacticEdit,
        MatchEnd,
        Formation,  // pre-battle Setup (meta-ui §8.6): MatchEntry pushes FormationScreen(Setup)
    }

    /// <summary>
    /// Match result from Team0's (player's) point of view (meta-ui §8.10) —
    /// judged by MatchVerdict.Judge on normalized remaining HP.
    /// </summary>
    public enum MatchOutcome
    {
        Win,
        Lose,
        Draw,
    }
}
