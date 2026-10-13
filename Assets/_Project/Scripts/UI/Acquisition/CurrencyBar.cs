using System;
using System.Collections.Generic;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Shared currency bar (acquisition spec §10.1). Plain C# IDisposable: builds
    /// one chip (color dot + value label) per SHOWN currency — currencies not in
    /// the list are never created. Owned by a screen: created in the screen ctor,
    /// disposed in its OnDispose (ScreenController pair rule). Subscription is
    /// -= then += in the ctor and -= in Dispose (idempotent).
    /// </summary>
    public sealed class CurrencyBar : IDisposable
    {
        public const string ChipClass = "currency-chip";
        public const string DotClass = "currency-dot";
        public const string ValueClass = "currency-value";

        private readonly IPlayerWallet _wallet;
        private readonly Dictionary<CurrencyId, Label> _valueLabels = new();
        private readonly List<VisualElement> _chips = new();
        private bool _disposed;

        public CurrencyBar(VisualElement container, IPlayerWallet wallet, IGameDataProvider data,
            IReadOnlyList<CurrencyId> shown)
        {
            _wallet = wallet;
            if (container == null || shown == null) return;

            for (int i = 0; i < shown.Count; i++)
            {
                CurrencyId id = shown[i];
                if (_valueLabels.ContainsKey(id)) continue; // one chip per currency

                var chip = new VisualElement { name = "currency-chip-" + ChipSuffix(id) };
                chip.AddToClassList(ChipClass);

                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.AddToClassList(DotClass);
                dot.AddToClassList(DotClass + "--" + TypeSuffix(id.Type));
                chip.Add(dot);

                var value = new Label { pickingMode = PickingMode.Ignore };
                value.AddToClassList(ValueClass);
                chip.Add(value);

                if (id.Type == CurrencyType.Essence)
                {
                    EssenceTypeData essence = data?.GetByKey<EssenceTypeData>(id.EssenceKey);
                    chip.tooltip = essence != null && !string.IsNullOrEmpty(essence.DisplayName)
                        ? essence.DisplayName
                        : id.EssenceKey;
                }

                container.Add(chip);
                _chips.Add(chip);
                _valueLabels[id] = value;
                value.text = Format(id);
            }

            if (_wallet != null)
            {
                _wallet.Changed -= OnChanged; // -= then +=
                _wallet.Changed += OnChanged;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_wallet != null) _wallet.Changed -= OnChanged;
            for (int i = 0; i < _chips.Count; i++) _chips[i].RemoveFromHierarchy();
            _chips.Clear();
            _valueLabels.Clear();
        }

        // Updates only the chip of the currency that changed.
        private void OnChanged(CurrencyId id)
        {
            if (_valueLabels.TryGetValue(id, out Label label)) label.text = Format(id);
        }

        private string Format(CurrencyId id) =>
            _wallet != null ? _wallet.Get(id).ToString("N0") : "0";

        private static string TypeSuffix(CurrencyType type) => type switch
        {
            CurrencyType.Gold => "gold",
            CurrencyType.Gem => "gem",
            CurrencyType.Ticket => "ticket",
            _ => "essence",
        };

        private static string ChipSuffix(CurrencyId id) =>
            id.Type == CurrencyType.Essence ? "essence-" + id.EssenceKey : TypeSuffix(id.Type);
    }
}
