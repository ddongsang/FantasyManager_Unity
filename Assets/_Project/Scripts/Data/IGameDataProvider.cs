using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Single-responsibility static game data contract (ADR 2026-09-08).
    /// Implemented by BundledJsonProvider (Core, static-data-pipeline spec
    /// §2단계) — the CSV→JSON pipeline's runtime reader — and by
    /// StubGameDataProvider (data-free fallback). No GameData facade (spec
    /// §13 Q5 = not adopted): callers use GameServices.Data directly; the
    /// combat sim receives this interface as a parameter instead
    /// (locator-free, 1단계 rule).
    ///
    /// Lookup API (meta-ui S4-0): generic, compile-time-safe access keyed by
    /// row type instead of one member per table. A new table only needs its
    /// DTO to implement ITableRow (or a keyed variant, see TableRow.cs) and a
    /// registration in the provider — no interface change.
    /// </summary>
    public interface IGameDataProvider
    {
        bool IsLoaded { get; }

        // ── ConstantTable: key → scalar. Value type varies per key, so a
        //    single generic covers it. Implementations branch on typeof(T)
        //    for int/long/float/bool/string parsing. Missing/failed → fallback.
        T GetConstant<T>(string key, T fallback);

        /// <summary>
        /// Whole table in source (file) order — never re-sorted, so callers
        /// that iterate (combat stance, allele dominance, enemy presets) see
        /// a deterministic order. Unregistered row type → empty list
        /// (implementations warn once per type).
        /// </summary>
        IReadOnlyList<T> GetRows<T>() where T : class, ITableRow;

        /// <summary>Row by its unique int key (IIntKeyedRow.RowKey). Miss → warning + null.</summary>
        T GetById<T>(int id) where T : class, IIntKeyedRow;

        /// <summary>
        /// Row by its unique string key (IStringKeyedRow.RowKey; ordinal,
        /// case-sensitive). Miss or null/empty key → warning + null.
        /// </summary>
        T GetByKey<T>(string key) where T : class, IStringKeyedRow;

        // ── Special lookups (non-unique / composite keys) ────────────────
        DefaultTacticData[] GetDefaultTactics(string classId);   // all slots for a class (file order); miss → empty
        MatchRewardData GetMatchReward(string pvpMode, string outcome);   // composite key; miss → null
        IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId);   // grouped by banner; miss → empty
    }
}
