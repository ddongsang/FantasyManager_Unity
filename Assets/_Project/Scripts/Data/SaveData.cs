using System;

namespace FantasyManager.Data
{
    /// <summary>
    /// Engine-agnostic save container POCO. Each domain service contributes
    /// its own section in later steps (contributor pattern) — this step only
    /// carries SchemaVersion for round-trip verification.
    /// </summary>
    [Serializable]
    public class SaveData
    {
        public int SchemaVersion = 1;
        // ▼ Each domain step adds its own section here, e.g.:
        //   public PlayerSaveSection Player;
        //   public HeroCollectionSaveSection Heroes;
        //   public BreedingSaveSection Breeding; ...
    }
}
