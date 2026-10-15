namespace FantasyManager.Data
{
    /// <summary>
    /// Match result from Team0's (player's) point of view (meta-ui §8.10) —
    /// judged by MatchVerdict.Judge (Meta) on normalized remaining HP.
    /// Lives in Data (rewards-season spec §2.2, Q1 = A, ADR 2026-10-14) because the
    /// settlement result POCO / IMatchSettlement carry it and GameServices (Core) holds them.
    /// Enum names double as the MatchRewardTable "MatchOutcome" column values (spec §3.1).
    /// </summary>
    public enum MatchOutcome
    {
        Win,
        Lose,
        Draw,
    }
}
