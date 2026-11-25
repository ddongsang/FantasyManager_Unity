using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Deck preset store (meta-ui spec §3.2) — SaveData.DeckPresets contributor
    /// (contributor pattern, same as HeroCollection). Pure C#; created and
    /// registered by the App composition root.
    ///
    /// Deep copies on BOTH Get and Save so an edit draft never shares
    /// references with the stored copy (a draft edit must not silently change
    /// the saved preset). Changed fires on successful Save/SetLastUsed only.
    /// </summary>
    public class DeckPresetService : IDeckPresets
    {
        public const int FallbackMaxPresets = 3;

        private readonly SaveService _save;

        public int MaxPresets { get; }
        public int LastUsedIndex => _save.Data.LastUsedPresetIndex;

        public event Action Changed;

        public DeckPresetService(IGameDataProvider data, SaveService save)
        {
            _save = save;

            int max = data != null ? data.GetConstant("Deck_MaxPresets", FallbackMaxPresets) : FallbackMaxPresets;
            if (max <= 0)
            {
                Log.Warn($"DeckPresetService: invalid Deck_MaxPresets={max}; using {FallbackMaxPresets}.");
                max = FallbackMaxPresets;
            }
            MaxPresets = max;

            Normalize(_save.Data);
        }

        // Size-normalize to MaxPresets (missing slots = empty InUse=false
        // presets). Extra slots beyond MaxPresets (constant lowered later) are
        // kept in the save but unreachable through the API — no silent data
        // loss. Not persisted here; the next Save writes the normalized list.
        private void Normalize(SaveData d)
        {
            d.DeckPresets ??= new List<DeckPresetData>();
            for (int i = 0; i < d.DeckPresets.Count; i++)
            {
                d.DeckPresets[i] ??= new DeckPresetData();
                d.DeckPresets[i].Heroes ??= new List<LineupEntryData>();
            }
            while (d.DeckPresets.Count < MaxPresets)
            {
                d.DeckPresets.Add(new DeckPresetData { InUse = false });
            }
            if (d.LastUsedPresetIndex < 0 || d.LastUsedPresetIndex >= MaxPresets)
            {
                d.LastUsedPresetIndex = 0;
            }
        }

        private bool InRange(int index) => index >= 0 && index < MaxPresets;

        public DeckPresetData Get(int index)
        {
            if (!InRange(index))
            {
                Log.Warn($"DeckPresetService.Get: index {index} out of range [0,{MaxPresets}).");
                return null;
            }
            return _save.Data.DeckPresets[index].DeepCopy();
        }

        public bool IsValid(int index)
        {
            if (!InRange(index)) return false;
            DeckPresetData p = _save.Data.DeckPresets[index];
            return p.InUse && p.Heroes != null && p.Heroes.Count > 0;
        }

        public void Save(int index, DeckPresetData preset)
        {
            if (!InRange(index))
            {
                Log.Warn($"DeckPresetService.Save: rejected — index {index} out of range [0,{MaxPresets}).");
                return;
            }
            if (preset == null)
            {
                Log.Warn($"DeckPresetService.Save: rejected — null preset for index {index}.");
                return;
            }

            DeckPresetData stored = preset.DeepCopy();
            // deck-leader §5.3: the stored leader id is always a lineup member ("" when the lineup is empty).
            var lineupIds = new List<string>(stored.Heroes.Count);
            foreach (LineupEntryData entry in stored.Heroes) lineupIds.Add(entry?.HeroId);
            stored.LeaderHeroId = DeckLeaderRules.Resolve(lineupIds, stored.LeaderHeroId) ?? string.Empty;
            stored.InUse = true; // a written slot is in use; IsValid additionally requires >= 1 hero
            _save.Data.DeckPresets[index] = stored;
            _save.Data.LastUsedPresetIndex = index;
            _save.Save();
            Changed?.Invoke();
        }

        public void SetLastUsed(int index)
        {
            if (!InRange(index))
            {
                Log.Warn($"DeckPresetService.SetLastUsed: rejected — index {index} out of range [0,{MaxPresets}).");
                return;
            }

            _save.Data.LastUsedPresetIndex = index;
            _save.Save();
            Changed?.Invoke();
        }
    }
}
