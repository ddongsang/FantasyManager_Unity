using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Meta-domain static data (static-data-pipeline spec §3.3) — gacha
    /// banners/rates, recruit pool/tags/times.
    /// </summary>
    [Serializable]
    public class GachaBannerData : IIntKeyedRow
    {
        // Keyed by BannerId, NOT the CSV row Id — preserves the pre-S4-0
        // GetGachaBanner(bannerId) semantics (GetById<GachaBannerData>(bannerId)).
        int IIntKeyedRow.RowKey => BannerId;

        public int Id;
        public int BannerId;
        public string DisplayName;
        public int RateUpCharacterId;
    }

    [Serializable]
    public class GachaBannerTable
    {
        public List<GachaBannerData> rows;
    }

    [Serializable]
    public class GachaBannerCharData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;   // per-banner lists stay on GetGachaBannerChars(bannerId)

        public int Id;
        public int BannerId;
        public int CharacterId;
        public float Probability;         // percent; grade comes from CharacterData.Grade (single source, acquisition spec §3.1)
    }

    [Serializable]
    public class GachaBannerCharTable
    {
        public List<GachaBannerCharData> rows;
    }

    [Serializable]
    public class RecruitPoolData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;

        public int Id;
        public int CharacterId;
        public int Weight;
        public string[] Tags;             // csv "Class_Warrior|Pers_Aggressive" -> Split('|')
    }

    [Serializable]
    public class RecruitPoolTable
    {
        public List<RecruitPoolData> rows;
    }

    [Serializable]
    public class RecruitTagData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;

        public int Id;
        public string TagToken;
        public string DisplayName;
        public string Category;
    }

    [Serializable]
    public class RecruitTagTable
    {
        public List<RecruitTagData> rows;
    }

    [Serializable]
    public class RecruitTimeData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;

        public int Id;
        public string Grade;
        public int DurationSeconds;
        public int Weight;
    }

    [Serializable]
    public class RecruitTimeTable
    {
        public List<RecruitTimeData> rows;
    }

    /// <summary>
    /// Essence kinds (acquisition spec §3.3) — data-defined, so adding a kind is
    /// a CSV row only. Keyed by <see cref="Key"/> (ordinal, case-sensitive).
    /// </summary>
    [Serializable]
    public class EssenceTypeData : IStringKeyedRow
    {
        string IStringKeyedRow.RowKey => Key;

        public int Id;
        public string Key;
        public string DisplayName;
    }

    [Serializable]
    public class EssenceTypeTable
    {
        public List<EssenceTypeData> rows;
    }
}
