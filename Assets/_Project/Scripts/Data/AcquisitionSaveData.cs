using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    // Acquisition save sections (acquisition spec §4.3 / §5.4 / §6.1 / §7.3 / §8.4).
    // JsonUtility-friendly: fields only, lists instead of dictionaries, no
    // UnityEngine types. SchemaVersion stays 1 — missing sections load as defaults.

    [Serializable]
    public class EssenceAmountData
    {
        public string Key;
        public long Amount;
    }

    [Serializable]
    public class WalletSaveData
    {
        public bool Initialized;                              // initial grant applied
        public long Gold;
        public long Gem;
        public long Ticket;
        public List<EssenceAmountData> Essences = new();      // first-appearance order
    }

    [Serializable]
    public class GachaSaveData
    {
        public int PityCount;
        public int RateUpCount;
    }

    /// <summary>Shared timer part of recruit/breeding slots. Times are UTC ticks; InUse is authoritative.</summary>
    [Serializable]
    public class TimedSlotData
    {
        public bool InUse;
        public long StartTicks;
        public long FinishTicks;
    }

    [Serializable]
    public class RecruitSlotData
    {
        public TimedSlotData Timer = new();
        public int CharacterId;                               // result decided at Start
        public List<string> TagTokens = new();
    }

    [Serializable]
    public class BreedingSlotData
    {
        public TimedSlotData Timer = new();
        public HeroInfo PendingChild = new();                 // ignored when !Timer.InUse
        public string Parent1Id;                              // Start input, shown on the running card (§8.4); null in older saves
        public string Parent2Id;
    }
}
