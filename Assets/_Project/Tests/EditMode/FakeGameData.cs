using System;
using System.Collections;
using System.Collections.Generic;
using FantasyManager.Data;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Shared seeded IGameDataProvider for EditMode tests (meta-ui S4-0) —
    /// replaces the per-test hand-written fakes. Seed rows with Add(...) and
    /// constants with SetConstant(...); everything not seeded is empty/null.
    ///
    /// Semantics:
    /// - GetRows&lt;T&gt;() = rows in insertion order (unseeded type → empty, silent).
    /// - Add on a keyed row whose key already exists REPLACES that row in place
    ///   (mirrors the old dictionary-backed fakes: overwrite, original position).
    /// - GetById/GetByKey misses return null silently (fakes never warn).
    /// - GetConstant returns the seeded value only when its boxed type is T
    ///   (e.g. SetConstant("X", 1f) serves GetConstant&lt;float&gt;), else the fallback.
    /// - Special lookups derive from the seeded rows: GetDefaultTactics(classId)
    ///   filters DefaultTacticData by ClassId (insertion order), etc.
    /// </summary>
    internal sealed class FakeGameData : IGameDataProvider
    {
        private readonly Dictionary<Type, IList> _rows = new();
        private readonly Dictionary<string, object> _constants = new();

        public bool IsLoaded { get; set; } = true;

        public FakeGameData Add<T>(params T[] rows) where T : class, ITableRow
        {
            List<T> list = ListOf<T>();
            foreach (T row in rows)
            {
                if (row == null) continue;
                int existing = IndexOfSameKey(list, row);
                if (existing >= 0) list[existing] = row;
                else list.Add(row);
            }
            return this;
        }

        public FakeGameData SetConstant(string key, object value)
        {
            _constants[key] = value;
            return this;
        }

        // ── IGameDataProvider ────────────────────────────────────────────

        public T GetConstant<T>(string key, T fallback) =>
            key != null && _constants.TryGetValue(key, out object v) && v is T typed ? typed : fallback;

        public IReadOnlyList<T> GetRows<T>() where T : class, ITableRow =>
            _rows.TryGetValue(typeof(T), out IList list) ? (IReadOnlyList<T>)list : Array.Empty<T>();

        public T GetById<T>(int id) where T : class, IIntKeyedRow
        {
            IReadOnlyList<T> rows = GetRows<T>();
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].RowKey == id) return rows[i];
            }
            return null;
        }

        public T GetByKey<T>(string key) where T : class, IStringKeyedRow
        {
            if (string.IsNullOrEmpty(key)) return null;
            IReadOnlyList<T> rows = GetRows<T>();
            for (int i = 0; i < rows.Count; i++)
            {
                if (string.Equals(rows[i].RowKey, key, StringComparison.Ordinal)) return rows[i];
            }
            return null;
        }

        public DefaultTacticData[] GetDefaultTactics(string classId)
        {
            var result = new List<DefaultTacticData>();
            foreach (DefaultTacticData row in GetRows<DefaultTacticData>())
            {
                if (row.ClassId == classId) result.Add(row);
            }
            return result.ToArray();
        }

        public MatchRewardData GetMatchReward(string pvpMode, string outcome)
        {
            foreach (MatchRewardData row in GetRows<MatchRewardData>())
            {
                if (row.PvPMode == pvpMode && row.MatchOutcome == outcome) return row;
            }
            return null;
        }

        public IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId)
        {
            var result = new List<GachaBannerCharData>();
            foreach (GachaBannerCharData row in GetRows<GachaBannerCharData>())
            {
                if (row.BannerId == bannerId) result.Add(row);
            }
            return result;
        }

        // ── Helpers ──────────────────────────────────────────────────────

        private List<T> ListOf<T>() where T : class, ITableRow
        {
            if (_rows.TryGetValue(typeof(T), out IList list)) return (List<T>)list;
            var created = new List<T>();
            _rows[typeof(T)] = created;
            return created;
        }

        private static int IndexOfSameKey<T>(List<T> list, T row) where T : class, ITableRow
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (row is IIntKeyedRow ir && list[i] is IIntKeyedRow il && ir.RowKey == il.RowKey) return i;
                if (row is IStringKeyedRow sr && list[i] is IStringKeyedRow sl &&
                    string.Equals(sr.RowKey, sl.RowKey, StringComparison.Ordinal)) return i;
            }
            return -1;
        }
    }
}
