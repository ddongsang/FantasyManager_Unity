using System;

namespace FantasyManager.Data
{
    /// <summary>
    /// SeasonService save section (rewards-season spec §4.2 / §9). JsonUtility defaults on an
    /// older save (Initialized=false) trigger the first-run initialization.
    /// </summary>
    [Serializable]
    public class SeasonSaveData
    {
        public bool Initialized;
        public int SeasonId;
        public int RankPoint;
        public long SeasonStartUnixSeconds; // pinned on first run (UE reset it every boot — spec §1 #10)
    }
}
