namespace FantasyManager.Data
{
    /// <summary>
    /// Optional capability of an <see cref="IGameDataProvider"/> (map-terrain §10.2 ✅M6-G): whether EnemyDeckTable.json
    /// is broken — missing, unreadable (parse failure / null) or with a duplicate <c>Id</c>. A broken table means the
    /// match must NOT start (popup → Lobby); a table that parses with 0 rows is NOT broken (mirror fallback).
    /// Kept off IGameDataProvider so other providers / fakes need no change (same pattern as <see cref="IMapTableStatus"/>).
    /// </summary>
    public interface IEnemyDeckTableStatus
    {
        /// <summary>True when EnemyDeckTable.json is missing / unreadable / has a duplicate Id.</summary>
        bool EnemyDeckTableBroken { get; }
    }
}
