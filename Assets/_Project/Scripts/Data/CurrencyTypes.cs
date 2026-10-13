using System;

namespace FantasyManager.Data
{
    public enum CurrencyType
    {
        Gold,
        Gem,
        Ticket,
        Essence,
    }

    /// <summary>
    /// Currency identity (acquisition spec §4.1). Essence is data-defined: the
    /// <see cref="EssenceKey"/> references EssenceTypeTable.Key (ordinal compare).
    /// </summary>
    public readonly struct CurrencyId : IEquatable<CurrencyId>
    {
        public readonly CurrencyType Type;
        public readonly string EssenceKey;   // only when Type == Essence, otherwise null

        public static readonly CurrencyId Gold = new CurrencyId(CurrencyType.Gold, null);
        public static readonly CurrencyId Gem = new CurrencyId(CurrencyType.Gem, null);
        public static readonly CurrencyId Ticket = new CurrencyId(CurrencyType.Ticket, null);

        private CurrencyId(CurrencyType type, string essenceKey)
        {
            Type = type;
            EssenceKey = essenceKey;
        }

        public static CurrencyId Essence(string key) => new CurrencyId(CurrencyType.Essence, key);

        public bool Equals(CurrencyId other) =>
            Type == other.Type && string.Equals(EssenceKey, other.EssenceKey, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is CurrencyId other && Equals(other);

        public override int GetHashCode() =>
            unchecked(((int)Type * 397) ^ (EssenceKey != null ? StringComparer.Ordinal.GetHashCode(EssenceKey) : 0));

        public static bool operator ==(CurrencyId a, CurrencyId b) => a.Equals(b);
        public static bool operator !=(CurrencyId a, CurrencyId b) => !a.Equals(b);

        public override string ToString() => Type == CurrencyType.Essence ? $"Essence[{EssenceKey}]" : Type.ToString();
    }

    /// <summary>One price line. Amounts ≤ 0 are ignored by the wallet.</summary>
    public readonly struct CurrencyCost
    {
        public readonly CurrencyId Id;
        public readonly long Amount;

        public CurrencyCost(CurrencyId id, long amount)
        {
            Id = id;
            Amount = amount;
        }
    }
}
