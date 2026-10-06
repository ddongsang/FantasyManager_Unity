using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Fallback-only provider registered at boot until BundledJsonProvider
    /// (§2단계) replaces it, and a data-free stand-in for tests/early-boot
    /// code. Every lookup returns null/empty (silently); IsLoaded is always
    /// false so callers know not to trust the (lack of) data.
    /// </summary>
    public sealed class StubGameDataProvider : IGameDataProvider
    {
        public bool IsLoaded => false;

        public T GetConstant<T>(string key, T fallback) => fallback;

        public IReadOnlyList<T> GetRows<T>() where T : class, ITableRow => Array.Empty<T>();
        public T GetById<T>(int id) where T : class, IIntKeyedRow => null;
        public T GetByKey<T>(string key) where T : class, IStringKeyedRow => null;

        public DefaultTacticData[] GetDefaultTactics(string classId) => Array.Empty<DefaultTacticData>();
        public MatchRewardData GetMatchReward(string pvpMode, string outcome) => null;
        public IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId) => Array.Empty<GachaBannerCharData>();
    }
}
