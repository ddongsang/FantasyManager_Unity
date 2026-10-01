using System;

namespace FantasyManager.Data
{
    /// <summary>
    /// Deck preset store contract (meta-ui spec §3.2). Lives in Data so
    /// GameServices (Core) can hold it without referencing the Meta domain
    /// asmdef — same pattern as IHeroCollection. Implemented by
    /// DeckPresetService (FantasyManager.Meta).
    /// </summary>
    public interface IDeckPresets
    {
        int MaxPresets { get; }   // ConstantTable Deck_MaxPresets (fallback 3)
        int LastUsedIndex { get; }

        DeckPresetData Get(int index);                // deep copy; out of range -> null
        bool IsValid(int index);                      // InUse && Heroes.Count > 0
        void Save(int index, DeckPresetData preset);  // deep-copy store + LastUsed=index + persist + Changed
        void SetLastUsed(int index);                  // + persist + Changed

        // Fires on successful Save/SetLastUsed only (rejected out-of-range
        // calls do not fire). Subscribers must follow the matched-lifecycle-
        // pair rule (controller ctor <-> Dispose, CLAUDE.md UI Conventions).
        event Action Changed;
    }
}
