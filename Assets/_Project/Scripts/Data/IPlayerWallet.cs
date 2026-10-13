using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Player currency wallet (acquisition spec §4.2). Implemented by Meta
    /// (PlayerWallet). The wallet mutates the in-memory SaveData section only —
    /// it NEVER saves; orchestration operations call SaveService.Save() once at
    /// the end (spec §5.7). Cost lines with Amount ≤ 0 are ignored.
    /// </summary>
    public interface IPlayerWallet
    {
        /// <summary>Current amount; unknown essence key → 0.</summary>
        long Get(CurrencyId id);

        bool CanAfford(IReadOnlyList<CurrencyCost> costs);

        /// <summary>All-or-nothing. On success fires Changed once per currency whose value changed.</summary>
        bool TrySpend(IReadOnlyList<CurrencyCost> costs);

        /// <summary>amount &gt; 0 only (else rejected + warn). Unknown essence key → error + ignored.</summary>
        void Add(CurrencyId id, long amount);

        /// <summary>Essence keys in EssenceTypeTable file order.</summary>
        IReadOnlyList<string> EssenceKeys { get; }

        /// <summary>Fires only when a value actually changed.</summary>
        event Action<CurrencyId> Changed;

        // Convenience single-line overloads.
        bool CanAfford(CurrencyId id, long amount);
        bool TrySpend(CurrencyId id, long amount);
    }
}
