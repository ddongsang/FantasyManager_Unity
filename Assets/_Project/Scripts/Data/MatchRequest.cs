using System;

namespace FantasyManager.Data
{
    /// <summary>
    /// Lobby -> Match handoff payload (meta-ui spec §4/§11). Carries only
    /// "which preset + which seed" — the Match scene re-reads the preset from
    /// IDeckPresets itself. Parked on SceneFlow.PendingMatch across the scene
    /// load and consumed once.
    /// </summary>
    [Serializable]
    public class MatchRequest
    {
        public int PresetIndex;
        public int MatchSeed;
    }
}
