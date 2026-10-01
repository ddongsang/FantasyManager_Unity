using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Engine-agnostic save container POCO. Each domain service contributes
    /// its own section (contributor pattern).
    /// </summary>
    [Serializable]
    public class SaveData
    {
        public int SchemaVersion = 1;

        public string UserId; // first-run local owner id (hero-data-model spec §5, Q2=b); 9단계 PlayerInfo promotes this
        public List<HeroInfo> Heroes = new(); // HeroCollection contributor section — raw-primitive direct serialization (ADR 2026-09-16)

        // DeckPresetService contributor section (meta-ui spec §3.1). SchemaVersion
        // stays 1 — JsonUtility fills missing fields with defaults, so pre-8단계
        // saves load as "no presets" and the service size-normalizes the list.
        public List<DeckPresetData> DeckPresets = new();
        public int LastUsedPresetIndex;

        // ▼ Each domain step adds its own section here, e.g.:
        //   public PlayerSaveSection Player;
        //   public BreedingSaveSection Breeding; ...
    }
}
