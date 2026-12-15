using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Combat-domain static data (static-data-pipeline spec §3.2) — class
    /// stats, tactic conditions/actions, default tactics/roles,
    /// match/season rewards. Enum-like columns (Position/Target/
    /// Reaction/Comparator/Category/...) are kept as string — Data cannot
    /// reference Combat's enums (assembly layering, ADR 2026-09-11); the
    /// consuming domain parses them.
    /// </summary>
    [Serializable]
    public class HeroClassData : IStringKeyedRow
    {
        string IStringKeyedRow.RowKey => ClassId;   // looked up by ClassId (case-sensitive), not Id

        public int Id;
        public string ClassId;
        public string DisplayName;
        public float BaseAttackRange;
        public float BaseEvadeChance;
        public float BaseCritChance;
        public float BaseCritMultiplier;
        public string BaseClassId;
        public int TierLevel;
        public string ClassColorHex;      // UE FLinearColor "(R=..,G=..)" -> "#RRGGBBAA" (reshape, spec Q2)
        public string ClassIconKey;       // UE sprite path -> leaf key (reshape, spec Q3)

        // combat-projectile §2 — sim units/second; 0 = melee (instant hit). Appended LAST; an older JSON
        // without the field parses to 0 (JsonUtility default) -> every class melee until reimport (graceful).
        public float ProjectileSpeed;

        // skills §2.5 — the class skill (SkillTable Id, 201~). Appended LAST; an older JSON without the field
        // parses to 0 (JsonUtility default) = no class skill until reimport (graceful).
        public int ClassSkillId;
    }

    [Serializable]
    public class HeroClassTable
    {
        public List<HeroClassData> rows;
    }

    [Serializable]
    public class TacticConditionData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;

        public int Id;
        public string Category;
        public string Comparator;
        public string DisplayName;
    }

    [Serializable]
    public class TacticConditionTable
    {
        public List<TacticConditionData> rows;
    }

    [Serializable]
    public class TacticActionData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;

        public int Id;
        public string Category;
        public string TargetSelector;
        public string AbilityId;          // UE GameplayTag "Combat.Ability.BasicAttack" -> last segment (reshape, spec Q4)
        public string DisplayName;
    }

    [Serializable]
    public class TacticActionTable
    {
        public List<TacticActionData> rows;
    }

    // Skill static data (skills spec §2.1). Id ranges: genetic 1~7 / enhanced 101~107 (= base + 100, the
    // genetics ApplyMutation rule) / class 201~205. Enum-like columns (TargetSide/Delivery/RadiusCenter/
    // AutoRule/E*_Type/E*_Scope/E*_Stat) stay string — Data cannot reference Combat's skill enums
    // (layering rule); Combat parses them once at assembly (SkillCatalog). Two flat effect slots (E1/E2)
    // mirror the CSV so JsonUtility (de)serializes without a nested-array workaround; the four Bonus
    // columns are appended LAST (conditional power, Damage only — design §5b).
    [Serializable]
    public class SkillData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;

        public int Id;
        public string DisplayName;
        public string Description;
        public int BaseSkillId;          // own Id for a base skill, original Id for an enhanced one
        public string TargetSide;        // Enemy / Ally / Self
        public string Delivery;          // Instant / Projectile
        public float Range;              // 0 = caster's basic AttackRange
        public float ProjectileSpeed;    // Projectile only; 0 = caster class → Skill_DefaultProjectileSpeed
        public float Radius;             // > 0 = area
        public string RadiusCenter;      // Target / Caster
        public float Cooldown;           // seconds
        public string AutoRule;
        public float AutoParam;

        public string E1_Type; public string E1_Scope; public float E1_Power; public float E1_Duration;
        public string E1_Stat; public float E1_Mul;

        public string E2_Type; public string E2_Scope; public float E2_Power; public float E2_Duration;
        public string E2_Stat; public float E2_Mul;

        public float E1_BonusHpBelow; public float E1_BonusPower;   // % (0 = none) / power used below it
        public float E2_BonusHpBelow; public float E2_BonusPower;

        // hero-roster §4.1 — skill movement, appended LAST. An old JSON without them = None / 0 (no movement).
        public string MoveKind;          // None / Leap / Blink / Vault (empty = None)
        public float MoveDistance;       // Vault only
        public float MoveSeconds;        // Leap / Vault flight time (seconds); Blink = 0

        // hero-roster §10.2.1 — skill tags (leader effect M2), appended LAST. Empty = no tag; an old JSON without
        // them = no tags.
        public string Tag1;              // SkillTag name (never "None")
        public string Tag2;              // only together with Tag1
    }

    [Serializable]
    public class SkillTable
    {
        public List<SkillData> rows;
    }

    [Serializable]
    public class DefaultTacticData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;   // per-class lists stay on GetDefaultTactics(classId)

        public int Id;
        public string ClassId;
        public int SlotIndex;
        public int ConditionId;
        public string ConditionTarget;
        public int ConditionParam;
        public int ActionId;
        public int ActionParam;
        public bool bEnabled;
        public float UtilityScore;
    }

    [Serializable]
    public class DefaultTacticTable
    {
        public List<DefaultTacticData> rows;
    }

    [Serializable]
    public class DefaultHeroRoleData : IStringKeyedRow
    {
        string IStringKeyedRow.RowKey => ClassId;   // one row per class, looked up by ClassId

        public int Id;
        public string ClassId;
        public string Position;
        public string Target;
        public string Reaction;
    }

    [Serializable]
    public class DefaultHeroRoleTable
    {
        public List<DefaultHeroRoleData> rows;
    }

    // Team-tactic DISPLAY data (team-tactics spec §2.2, ✅ Q-D) — one row per tactic: Category "Move" (기동 slot)
    // or "Op" (운영 slot), Value = the Combat enum NAME (MoveTactic / OpTactic), plus the on-screen name /
    // effect / cost text. No numbers here: the tactic values live in ConstantTable (TeamTacticTuning, §2.3).
    // Enum-like columns stay string (Data cannot reference Combat's enums — layering rule).
    [Serializable]
    public class TeamInstructionData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;   // UI iterates GetRows (file order = dropdown order, §8.2)

        public int Id;
        public string Category;     // "Move" / "Op"
        public string Value;        // MoveTactic / OpTactic enum name
        public string DisplayName;
        public string Effect;       // TODO: wording polished at the Play Mode check (⏸ Q-F)
        public string Cost;
    }

    [Serializable]
    public class TeamInstructionTable
    {
        public List<TeamInstructionData> rows;
    }

    // EnemyPresetData (flat 5-slot CSV preset) retired in map-terrain M6 (§10.3) — enemy decks are full
    // snapshots now: EnemyDeckData (EnemyDeckTableData.cs).

    [Serializable]
    public class MatchRewardData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;   // gameplay lookup = GetMatchReward(mode, outcome)

        public int Id;
        public string PvPMode;
        public string MatchOutcome;
        public int GoldReward;
        public string EssenceKey;    // EssenceTypeTable.Key (rewards-season §3.1); absent in old JSON → null (settlement skips essence)
        public int EssenceReward;
        public int HeroExpReward;    // kept in data, NOT granted in v1 (rewards-season §18 ⏸)
        public string Notes;
    }

    [Serializable]
    public class MatchRewardTable
    {
        public List<MatchRewardData> rows;
    }

    [Serializable]
    public class SeasonRewardData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;

        public int Id;
        public int RankAbsoluteMax;
        public int RankPercentTopMax;
        public int GoldReward;
        public int EssenceReward;
        public int PremiumCurrencyReward;
        public string Title;
    }

    [Serializable]
    public class SeasonRewardTable
    {
        public List<SeasonRewardData> rows;
    }
}
