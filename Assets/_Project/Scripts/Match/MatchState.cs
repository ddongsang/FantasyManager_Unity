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
    /// Why the match could not start (map-terrain §6.2 ✅M6-G) — MatchLauncher.StartFailure, set once, never reset.
    /// MatchEntry picks the popup text by it; both take the same path (popup → Lobby, nothing consumed).
    /// </summary>
    public enum MatchStartFailure
    {
        None,
        Map,        // map load failure (§6.2)
        EnemyDeck,  // enemy deck table broken / the picked deck selects 0 heroes (§10.2)
    }

    // MatchOutcome moved to Data/MatchEnums.cs (FantasyManager.Data) — rewards-season §2.2, Q1 = A.
}
