using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// SkillTable validator (skills spec §2.2). Pure, engine-free and logger-free (Data layer) — same
    /// pattern as <see cref="BreedingDataValidator"/> / <see cref="GachaDataValidator"/>: the Editor importer
    /// (CsvTableValidator.ValidateSkills) and the shipped-data test apply the SAME rules. At import, any Error blocks ALL JSON (data-validator spec §2).
    ///
    /// Rules:
    ///  Error — duplicate Id.
    ///  Error — BaseSkillId points at a row that does not exist.
    ///  Error — enhanced row (Id != BaseSkillId) whose Id != BaseSkillId + 100 (genetics ApplyMutation rule).
    ///  Error — enhanced row whose base is not in the genetic range 1~99 (class skills have no enhanced form).
    ///  Error — Cooldown &lt;= 0.
    ///  Warn  — unknown enum string (non-empty, case-insensitive, same as AiEnums.ParseEnum).
    ///  (Projectile with Range 0 is valid: 0 = the caster's AttackRange — hero-roster S9, no Warn.)
    ///  Error — LifeSteal with Scope != Caster, or Power &lt;= 0; Warn — LifeSteal without a Damage part (hero-roster S5).
    ///  Warn  — Radius &lt; 0.
    ///  Warn  — a SkillBasicDominanceTable allele Id has no SkillTable row.
    ///  Warn  — a genetic base skill (1~99) has no enhanced row (+100).
    ///  Warn  — BonusHpBelow &gt; 0 on an effect that is not Damage.
    ///  Warn  — HeroClassTable.ClassSkillId != 0 but missing from SkillTable, or below 200 (§3.4 range check).
    ///
    /// The enum name sets below mirror FantasyManager.Combat's skill enums (Data cannot reference Combat —
    /// layering rule). SkillDataValidatorTests cross-checks them against the real enums so they cannot drift.
    /// </summary>
    public static class SkillDataValidator
    {
        public const int EnhancedOffset = 100;   // enhanced Id = base Id + 100 (genetics ApplyMutation)
        public const int GeneticMaxId = 99;      // genetic base range 1~99
        public const int ClassMinId = 200;       // class skills live at 201~ (validator Warns below 200, §3.4)

        public static readonly string[] TargetSideNames = { "None", "Enemy", "Ally", "Self" };
        public static readonly string[] DeliveryNames = { "Instant", "Projectile" };
        public static readonly string[] RadiusCenterNames = { "Target", "Caster" };
        public static readonly string[] AutoRuleNames =
            { "None", "TargetInRange", "AllyHpBelow", "AllyRecentlyAttacked", "HasTarget", "EnemiesInRadius" };
        public static readonly string[] EffectTypeNames = { "None", "Damage", "Heal", "Shield", "StatMod", "DoT", "Taunt", "LifeSteal" };
        public static readonly string[] EffectScopeNames = { "Target", "Caster" };
        public static readonly string[] StatNames = { "None", "MoveSpeed", "AttackCooldown", "Defense" };

        public static List<DataIssue> Validate(
            IReadOnlyList<SkillData> skills,
            IReadOnlyList<SkillBasicAlleleData> alleles,
            IReadOnlyList<HeroClassData> classes)
        {
            var issues = new List<DataIssue>();
            skills ??= Array.Empty<SkillData>();

            // Id index (first row wins) + duplicate check.
            var byId = new Dictionary<int, SkillData>(skills.Count);
            for (int i = 0; i < skills.Count; i++)
            {
                SkillData s = skills[i];
                if (s == null) continue;
                if (!byId.ContainsKey(s.Id)) byId[s.Id] = s;
                else issues.Add(new DataIssue(true, $"SkillTable: duplicate Id={s.Id}."));
            }

            for (int i = 0; i < skills.Count; i++)
            {
                SkillData s = skills[i];
                if (s == null) continue;
                string at = $"SkillTable: Id={s.Id}";

                // ── Errors ──
                if (!byId.ContainsKey(s.BaseSkillId))
                {
                    issues.Add(new DataIssue(true, $"{at} BaseSkillId={s.BaseSkillId} does not exist."));
                }

                if (s.Id != s.BaseSkillId)
                {
                    if (s.Id != s.BaseSkillId + EnhancedOffset)
                    {
                        issues.Add(new DataIssue(true,
                            $"{at} is enhanced but Id != BaseSkillId + {EnhancedOffset} (BaseSkillId={s.BaseSkillId}) — breaks the mutation rule."));
                    }
                    if (s.BaseSkillId < 1 || s.BaseSkillId > GeneticMaxId)
                    {
                        issues.Add(new DataIssue(true,
                            $"{at} is enhanced but its base {s.BaseSkillId} is not a genetic skill (1~{GeneticMaxId}) — class skills have no enhanced form."));
                    }
                }

                if (!(s.Cooldown > 0f))
                {
                    issues.Add(new DataIssue(true, $"{at} Cooldown={s.Cooldown} must be > 0."));
                }

                // hero-roster §3.4 LifeSteal: Scope must be Caster (empty scope = Target default → Error), Power > 0,
                // and the skill should have a Damage part (else it never heals).
                CheckLifeSteal(issues, at, s.E1_Type, s.E1_Scope, s.E1_Power, "E1");
                CheckLifeSteal(issues, at, s.E2_Type, s.E2_Scope, s.E2_Power, "E2");
                if ((Is(s.E1_Type, "LifeSteal") || Is(s.E2_Type, "LifeSteal"))
                    && !Is(s.E1_Type, "Damage") && !Is(s.E2_Type, "Damage"))
                {
                    issues.Add(new DataIssue(false, $"{at} has a LifeSteal part but no Damage part — it never heals."));
                }

                // ── Warnings ──
                WarnUnknown(issues, at, "TargetSide", s.TargetSide, TargetSideNames);
                WarnUnknown(issues, at, "Delivery", s.Delivery, DeliveryNames);
                WarnUnknown(issues, at, "RadiusCenter", s.RadiusCenter, RadiusCenterNames);
                WarnUnknown(issues, at, "AutoRule", s.AutoRule, AutoRuleNames);
                WarnUnknown(issues, at, "E1_Type", s.E1_Type, EffectTypeNames);
                WarnUnknown(issues, at, "E1_Scope", s.E1_Scope, EffectScopeNames);
                WarnUnknown(issues, at, "E1_Stat", s.E1_Stat, StatNames);
                WarnUnknown(issues, at, "E2_Type", s.E2_Type, EffectTypeNames);
                WarnUnknown(issues, at, "E2_Scope", s.E2_Scope, EffectScopeNames);
                WarnUnknown(issues, at, "E2_Stat", s.E2_Stat, StatNames);

                if (s.Radius < 0f)
                {
                    issues.Add(new DataIssue(false, $"{at} Radius={s.Radius} is negative (treated as single-target)."));
                }
                if (s.E1_BonusHpBelow > 0f && !Is(s.E1_Type, "Damage"))
                {
                    issues.Add(new DataIssue(false, $"{at} E1_BonusHpBelow={s.E1_BonusHpBelow} on a non-Damage effect ({s.E1_Type}) is ignored."));
                }
                if (s.E2_BonusHpBelow > 0f && !Is(s.E2_Type, "Damage"))
                {
                    issues.Add(new DataIssue(false, $"{at} E2_BonusHpBelow={s.E2_BonusHpBelow} on a non-Damage effect ({s.E2_Type}) is ignored."));
                }

                // Genetic base skill without its enhanced form (+100).
                if (s.Id == s.BaseSkillId && s.Id >= 1 && s.Id <= GeneticMaxId && !byId.ContainsKey(s.Id + EnhancedOffset))
                {
                    issues.Add(new DataIssue(false,
                        $"{at} has no enhanced row (Id={s.Id + EnhancedOffset}) — a mutation falls back to the base skill."));
                }
            }

            // Every skill allele (1~7) needs a SkillTable row.
            if (alleles != null)
            {
                for (int i = 0; i < alleles.Count; i++)
                {
                    SkillBasicAlleleData a = alleles[i];
                    if (a == null || byId.ContainsKey(a.Id)) continue;
                    issues.Add(new DataIssue(false,
                        $"SkillTable: no row for SkillBasicDominanceTable allele Id={a.Id} ({a.AlleleName}) — heroes with it have no genetic skill."));
                }
            }

            // Class skill references.
            if (classes != null)
            {
                for (int i = 0; i < classes.Count; i++)
                {
                    HeroClassData c = classes[i];
                    if (c == null || c.ClassSkillId == 0) continue;
                    if (!byId.ContainsKey(c.ClassSkillId))
                    {
                        issues.Add(new DataIssue(false,
                            $"HeroClassTable: {c.ClassId} ClassSkillId={c.ClassSkillId} not found in SkillTable — class skill slot stays empty."));
                    }
                    if (c.ClassSkillId < ClassMinId) // §3.4: class skills must not share the genetic/enhanced range
                    {
                        issues.Add(new DataIssue(false,
                            $"HeroClassTable: {c.ClassId} ClassSkillId={c.ClassSkillId} is below the class range (>= {ClassMinId})."));
                    }
                }
            }

            return issues;
        }

        private static void WarnUnknown(List<DataIssue> issues, string at, string column, string value, string[] names)
        {
            if (string.IsNullOrEmpty(value)) return; // empty = silent fallback (AiEnums.ParseEnum parity)
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], value, StringComparison.OrdinalIgnoreCase)) return;
            }
            issues.Add(new DataIssue(false, $"{at} unknown {column} '{value}' (falls back to the default).", DataIssueCodes.SkillUnknownEnum));
        }

        private static void CheckLifeSteal(List<DataIssue> issues, string at, string type, string scope, float power, string slot)
        {
            if (!Is(type, "LifeSteal")) return;
            if (!Is(scope, "Caster"))
            {
                issues.Add(new DataIssue(true, $"{at} {slot} LifeSteal must have Scope=Caster (got '{scope}')."));
            }
            if (!(power > 0f))
            {
                issues.Add(new DataIssue(true, $"{at} {slot} LifeSteal Power={power} must be > 0."));
            }
        }

        private static bool Is(string value, string name) =>
            string.Equals(value, name, StringComparison.OrdinalIgnoreCase);
    }
}
