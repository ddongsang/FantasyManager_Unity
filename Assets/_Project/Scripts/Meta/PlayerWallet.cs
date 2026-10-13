using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Player currency wallet (acquisition spec §4). Operates directly on
    /// <c>SaveData.Wallet</c> (in-memory) and NEVER saves — the orchestration
    /// operation that spends/adds calls <see cref="SaveService.Save"/> once at its end.
    ///
    /// Essences are data-defined (EssenceTypeTable): a runtime key→entry map mirrors
    /// the save list (same entry objects, so they cannot drift). Save keys that
    /// are not in the table are PRESERVED (data rollback must not destroy
    /// amounts) with a one-time warning, and are not exposed in <see cref="EssenceKeys"/>.
    /// Pure .NET apart from the Core logger — server-authoritative tier.
    /// </summary>
    public sealed class PlayerWallet : IPlayerWallet
    {
        private readonly IGameDataProvider _data;
        private readonly SaveService _save;
        private readonly List<string> _essenceKeys = new();
        private readonly HashSet<string> _knownKeys = new(StringComparer.Ordinal);
        private readonly Dictionary<string, EssenceAmountData> _essences = new(StringComparer.Ordinal);

        public event Action<CurrencyId> Changed;

        public IReadOnlyList<string> EssenceKeys => _essenceKeys;

        private WalletSaveData Section => _save.Data.Wallet;

        public PlayerWallet(IGameDataProvider data, SaveService save)
        {
            _data = data;
            _save = save;

            _save.Data.Wallet ??= new WalletSaveData();
            Section.Essences ??= new List<EssenceAmountData>();

            foreach (EssenceTypeData row in _data.GetRows<EssenceTypeData>())
            {
                if (row == null || string.IsNullOrEmpty(row.Key)) continue;
                if (_knownKeys.Add(row.Key)) _essenceKeys.Add(row.Key);
            }

            List<EssenceAmountData> list = Section.Essences;
            for (int i = 0; i < list.Count; i++)
            {
                EssenceAmountData entry = list[i];
                if (entry == null || string.IsNullOrEmpty(entry.Key)) continue;

                if (!_essences.TryAdd(entry.Key, entry))
                {
                    Log.Warn($"PlayerWallet: duplicate essence key '{entry.Key}' in save — first entry kept.");
                    continue;
                }
                if (!_knownKeys.Contains(entry.Key))
                {
                    Log.Warn($"PlayerWallet: save essence '{entry.Key}' is not in EssenceTypeTable — preserved, not exposed.");
                }
            }
        }

        // ── Initial grant (spec §4.4) ────────────────────────────────────
        /// <summary>
        /// One-time initial grant for a new save or a pre-9단계 save (Wallet section
        /// absent → Initialized=false). Returns true when it applied values — the
        /// caller (bootstrap) then saves once. Does not fire Changed (no
        /// subscribers exist at boot).
        /// </summary>
        public bool EnsureInitialized()
        {
            WalletSaveData w = Section;
            if (w.Initialized) return false;

            // All-or-nothing: if the essence table is missing/stale, grant nothing and
            // leave Initialized=false so a later boot with fixed data grants everything
            // (otherwise the save would be permanently stuck at 0 essence — A1 review MED).
            const string generalKey = AcquisitionTuning.DefaultEssenceKey;
            if (!_knownKeys.Contains(generalKey))
            {
                Log.Error($"PlayerWallet: EssenceTypeTable has no '{generalKey}' — initial grant deferred to a later boot (data error).");
                return false;
            }

            w.Gold = _data.GetConstant("Player_Initial_Gold", 10000);
            w.Gem = _data.GetConstant("Player_Initial_Gem", 0);
            w.Ticket = _data.GetConstant("Player_Initial_Ticket", 10);
            SetEssence(generalKey, _data.GetConstant("Player_Initial_Essence", 30));

            w.Initialized = true;
            return true;
        }

        // ── Queries ──────────────────────────────────────────────────────
        public long Get(CurrencyId id)
        {
            WalletSaveData w = Section;
            switch (id.Type)
            {
                case CurrencyType.Gold: return w.Gold;
                case CurrencyType.Gem: return w.Gem;
                case CurrencyType.Ticket: return w.Ticket;
                case CurrencyType.Essence:
                    return id.EssenceKey != null && _essences.TryGetValue(id.EssenceKey, out EssenceAmountData e) ? e.Amount : 0;
                default: return 0;
            }
        }

        public bool CanAfford(CurrencyId id, long amount) => amount <= 0 || Get(id) >= amount;

        public bool CanAfford(IReadOnlyList<CurrencyCost> costs)
        {
            if (costs == null) return true;
            for (int i = 0; i < costs.Count; i++)
            {
                if (!IsFirstPositive(costs, i)) continue;
                if (Get(costs[i].Id) < TotalFor(costs, i)) return false;
            }
            return true;
        }

        // ── Mutations ────────────────────────────────────────────────────
        public bool TrySpend(CurrencyId id, long amount)
        {
            if (amount <= 0) return true;
            if (Get(id) < amount) return false;
            Apply(id, -amount);
            Changed?.Invoke(id);
            return true;
        }

        public bool TrySpend(IReadOnlyList<CurrencyCost> costs)
        {
            if (!CanAfford(costs)) return false;
            if (costs == null) return true;

            // Pass 1: apply every currency's total (same currency repeated in the
            // list is summed). Pass 2: fire Changed once per currency — after all
            // values are final so listeners see a consistent wallet.
            for (int i = 0; i < costs.Count; i++)
            {
                if (IsFirstPositive(costs, i)) Apply(costs[i].Id, -TotalFor(costs, i));
            }
            for (int i = 0; i < costs.Count; i++)
            {
                if (IsFirstPositive(costs, i)) Changed?.Invoke(costs[i].Id);
            }
            return true;
        }

        public void Add(CurrencyId id, long amount)
        {
            if (amount <= 0)
            {
                Log.Warn($"PlayerWallet: Add({id}, {amount}) rejected — amount must be > 0.");
                return;
            }
            if (id.Type == CurrencyType.Essence && (id.EssenceKey == null || !_knownKeys.Contains(id.EssenceKey)))
            {
                Log.Error($"PlayerWallet: Add to unknown essence '{id.EssenceKey}' ignored (not in EssenceTypeTable).");
                return;
            }

            long current = Get(id);
            long next = long.MaxValue - current < amount ? long.MaxValue : current + amount;
            if (next == current) return; // saturated — no change, no event
            Apply(id, next - current);
            Changed?.Invoke(id);
        }

        // ── Internals ────────────────────────────────────────────────────
        // Costs with Amount <= 0 are ignored; a currency repeated in the list is
        // handled at its first positive occurrence only.
        private static bool IsFirstPositive(IReadOnlyList<CurrencyCost> costs, int index)
        {
            if (costs[index].Amount <= 0) return false;
            for (int j = 0; j < index; j++)
            {
                if (costs[j].Amount > 0 && costs[j].Id.Equals(costs[index].Id)) return false;
            }
            return true;
        }

        private static long TotalFor(IReadOnlyList<CurrencyCost> costs, int index)
        {
            long total = 0;
            CurrencyId id = costs[index].Id;
            for (int j = index; j < costs.Count; j++)
            {
                if (costs[j].Amount > 0 && costs[j].Id.Equals(id)) total += costs[j].Amount;
            }
            return total;
        }

        private void Apply(CurrencyId id, long delta)
        {
            WalletSaveData w = Section;
            switch (id.Type)
            {
                case CurrencyType.Gold: w.Gold += delta; break;
                case CurrencyType.Gem: w.Gem += delta; break;
                case CurrencyType.Ticket: w.Ticket += delta; break;
                case CurrencyType.Essence: SetEssence(id.EssenceKey, Get(id) + delta); break;
            }
        }

        private void SetEssence(string key, long amount)
        {
            if (!_essences.TryGetValue(key, out EssenceAmountData entry))
            {
                entry = new EssenceAmountData { Key = key };
                _essences[key] = entry;
                Section.Essences.Add(entry);
            }
            entry.Amount = amount;
        }
    }
}
