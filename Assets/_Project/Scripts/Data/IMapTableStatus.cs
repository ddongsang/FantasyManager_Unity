namespace FantasyManager.Data
{
    /// <summary>
    /// Optional capability of an <see cref="IGameDataProvider"/> (map-terrain §6.4 M5a 리뷰(b)1): whether MapTable.json
    /// EXISTS but could not be read (parse failure / IO error). A missing file is NOT unreadable (open map, §6.1).
    /// Kept off IGameDataProvider so other providers / fakes need no change; the map load checks it with a type test.
    /// </summary>
    public interface IMapTableStatus
    {
        /// <summary>True when MapTable.json exists but is unreadable — the map load must fail (no open-map fallback).</summary>
        bool MapTableUnreadable { get; }
    }
}
