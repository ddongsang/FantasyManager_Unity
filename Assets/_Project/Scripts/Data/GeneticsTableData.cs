using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Genetics-domain static data (static-data-pipeline spec §3.1) —
    /// CharacterTable / PersonalityDominanceTable / PersonalityTierTable / SkillBasicDominanceTable.
    /// Engine-agnostic POCOs: populated by CsvToJsonImporter (Editor) and
    /// loaded by BundledJsonProvider (Core). "rows" wrapper classes exist
    /// because JsonUtility cannot deserialize a top-level JSON array.
    /// </summary>
    [Serializable]
    public class CharacterData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;   // not serialized (property)

        public int Id;                    // csv ---
        public string DisplayName;
        public string SpawnClassKey;      // UE BP path -> leaf prefab key (reshape, spec Q1)
        public int BaseHP;
        public int BaseAttack;
        public int BaseDefense;
        public int BaseSpeed;
        public int InitialPersonalityId;
        public int InitialBasicSkillId;
        public string ClassId;            // HeroClassTable.ClassId reference (e.g. "Warrior")
        public string Grade;              // N/R/SR/SSR — SINGLE SOURCE of hero grade (acquisition spec §3.1); parse via HeroGrades.Of
        public int InitialLeaderTraitId;  // deck-leader §3.2 — LeaderTraitTable Id; appended LAST (old JSON = 0)
    }

    [Serializable]
    public class CharacterTable
    {
        public List<CharacterData> rows;
    }

    [Serializable]
    public class PersonalityAlleleData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;

        public int Id;
        public string AlleleName;
        public string Dominance;          // "Dominant"/"Recessive" (Genetics enum) kept as string — Data can't ref Genetics

        // hero-roster §12.2 — appended LAST. Stat multipliers default to 1 (old JSON must not zero the stats).
        public float HpMul = 1f;
        public float AttackMul = 1f;
        public float DefenseMul = 1f;
        public float SpeedMul = 1f;
        public string[] BoostTactics;     // MoveTactic/OpTactic names (Data cannot reference Combat); empty = none
        public string[] ReducedTactics;
        public string Description;
    }

    [Serializable]
    public class PersonalityDominanceTable
    {
        public List<PersonalityAlleleData> rows;
    }

    // hero-roster §12.1.3 — allele-count tier of the expressed personality.
    [Serializable]
    public class PersonalityTierData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;

        public int Id;
        public int MinCount;
        public string Name;
        public float BoostMul;
        public float ReduceMul;
        public float PreserveShift;
    }

    [Serializable]
    public class PersonalityTierTable
    {
        public List<PersonalityTierData> rows;
    }

    // deck-leader §3.1 — leader-trait allele (third pool). Param1~3 meaning depends on EffectType (spec §7);
    // EffectType stays string (Data cannot reference Combat's LeaderEffectType).
    [Serializable]
    public class LeaderTraitData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;

        public int Id;
        public string DisplayName;
        public string Description;
        public string EffectType;
        public float Param1;
        public float Param2;
        public float Param3;
        public string Dominance;          // "Dominant"/"Recessive" kept as string (PersonalityAlleleData precedent)
    }

    [Serializable]
    public class LeaderTraitTable
    {
        public List<LeaderTraitData> rows;
    }

    [Serializable]
    public class SkillBasicAlleleData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;

        public int Id;
        public string AlleleName;
        public string Dominance;
    }

    [Serializable]
    public class SkillBasicDominanceTable
    {
        public List<SkillBasicAlleleData> rows;
    }
}
