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
    ///  hero-roster §4.3 movement: Error — unknown MoveKind; MoveKind != None with Delivery != Instant or TargetSide != Enemy;
    ///  Leap/Vault with MoveSeconds &lt;= 0; Vault with MoveDistance &lt;= 0; enhanced row whose MoveKind differs from its
    ///  original (Id − 100); Leap with Radius &lt;= 0 or RadiusCenter != Caster; TargetBeyond with Range &lt;= 0, or
    ///  (Range &gt; 0) AutoParam &gt;= Range; EnemyWithin with AutoParam &lt;= 0.
    ///  Warn — Blink with MoveSeconds != 0; Leap/Blink with MoveDistance != 0 (both ignored).
    ///  hero-roster §10.2.1 tags: Error — Tag1/Tag2 not one of the 10 tag names (case-sensitive; "None" included —
    ///  no tag = empty cell); Tag2 without Tag1; Tag1 == Tag2; enhanced row whose tag set differs from its original
    ///  (Id − 100); genetic base skill (1~99) without any tag.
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
        {
            "None", "TargetInRange", "AllyHpBelow", "AllyRecentlyAttacked", "HasTarget", "EnemiesInRadius",
            "TargetBeyond", "EnemyWithin",
        };
        public static readonly string[] MoveKindNames = { "None", "Leap", "Blink", "Vault" };
        public static readonly string[] EffectTypeNames = { "None", "Damage", "Heal", "Shield", "StatMod", "DoT", "Taunt", "LifeSteal" };
        public static readonly string[] EffectScopeNames = { "Target", "Caster" };
        public static readonly string[] StatNames = { "None", "MoveSpeed", "AttackCooldown", "Defense" };
        public static readonly string[] SkillTagNames =
        {
            "None", "Strike", "Shot", "Fire", "Dark", "Poison", "Heal", "Protect", "Buff", "Debuff", "Movement",
        };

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

                // hero-roster §4.3 — movement columns + the two movement auto rules.
                CheckMove(issues, at, s, byId);
                CheckMoveAutoRules(issues, at, s);

                // hero-roster §10.2.1 — skill tags.
                CheckTags(issues, at, s, byId);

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

        // §4.3 rows 1–8. An unknown MoveKind is an Error (unlike the other enum columns' Warn) and skips the rest.
        private static void CheckMove(List<DataIssue> issues, string at, SkillData s, Dictionary<int, SkillData> byId)
        {
            if (!TryMoveKind(s.MoveKind, out string kind))
            {
                issues.Add(new DataIssue(true, $"{at} unknown MoveKind '{s.MoveKind}'."));
                return;
            }

            if (kind != "None")
            {
                if (!string.IsNullOrEmpty(s.Delivery) && !Is(s.Delivery, "Instant")) // empty = Instant (catalog default)
                {
                    issues.Add(new DataIssue(true, $"{at} MoveKind={kind} requires Delivery=Instant (got '{s.Delivery}')."));
                }
                if (!Is(s.TargetSide, "Enemy"))
                {
                    issues.Add(new DataIssue(true, $"{at} MoveKind={kind} requires TargetSide=Enemy (got '{s.TargetSide}')."));
                }
            }

            switch (kind)
            {
                case "Leap":
                case "Vault":
                    if (!(s.MoveSeconds > 0f))
                    {
                        issues.Add(new DataIssue(true, $"{at} MoveKind={kind} MoveSeconds={s.MoveSeconds} must be > 0."));
                    }
                    break;
                case "Blink":
                    if (s.MoveSeconds != 0f)
                    {
                        issues.Add(new DataIssue(false, $"{at} MoveKind=Blink MoveSeconds={s.MoveSeconds} is ignored (instant)."));
                    }
                    break;
            }

            // §4.3 (2026-12-11) — the landing effect is defined only as an area around the landing point.
            if (kind == "Leap" && (!(s.Radius > 0f) || !Is(s.RadiusCenter, "Caster")))
            {
                issues.Add(new DataIssue(true,
                    $"{at} MoveKind=Leap requires Radius > 0 and RadiusCenter=Caster (got Radius={s.Radius}, RadiusCenter='{s.RadiusCenter}')."));
            }

            if (kind == "Vault" && !(s.MoveDistance > 0f))
            {
                issues.Add(new DataIssue(true, $"{at} MoveKind=Vault MoveDistance={s.MoveDistance} must be > 0."));
            }
            if ((kind == "Leap" || kind == "Blink") && s.MoveDistance != 0f)
            {
                issues.Add(new DataIssue(false,
                    $"{at} MoveKind={kind} MoveDistance={s.MoveDistance} is ignored (the distance comes from Range)."));
            }

            // Enhanced row (Id − 100) must move like its original. Missing original = the BaseSkillId Error above.
            if (s.Id != s.BaseSkillId && byId.TryGetValue(s.Id - EnhancedOffset, out SkillData original)
                && TryMoveKind(original.MoveKind, out string originalKind) && originalKind != kind)
            {
                issues.Add(new DataIssue(true,
                    $"{at} MoveKind={kind} differs from its original Id={original.Id} (MoveKind={originalKind})."));
            }
        }

        // §4.3 rows 9–10.
        private static void CheckMoveAutoRules(List<DataIssue> issues, string at, SkillData s)
        {
            if (Is(s.AutoRule, "TargetBeyond") && !(s.Range > 0f))
            {
                issues.Add(new DataIssue(true,
                    $"{at} TargetBeyond requires explicit Range > 0; 0 = caster attack range is unknown to the validator (Range={s.Range})."));
            }
            else if (Is(s.AutoRule, "TargetBeyond") && s.AutoParam >= s.Range)
            {
                issues.Add(new DataIssue(true,
                    $"{at} AutoRule=TargetBeyond AutoParam={s.AutoParam} >= Range={s.Range} — it never fires."));
            }
            if (Is(s.AutoRule, "EnemyWithin") && !(s.AutoParam > 0f))
            {
                issues.Add(new DataIssue(true, $"{at} AutoRule=EnemyWithin AutoParam={s.AutoParam} must be > 0."));
            }
        }

        // §10.2.1 — every tag rule is an Error. Names are case-sensitive (SkillCatalog parity).
        private static void CheckTags(List<DataIssue> issues, string at, SkillData s, Dictionary<int, SkillData> byId)
        {
            CheckTagName(issues, at, "Tag1", s.Tag1);
            CheckTagName(issues, at, "Tag2", s.Tag2);

            bool has1 = !string.IsNullOrEmpty(s.Tag1);
            bool has2 = !string.IsNullOrEmpty(s.Tag2);
            if (!has1 && has2)
            {
                issues.Add(new DataIssue(true, $"{at} Tag2='{s.Tag2}' without Tag1."));
            }
            if (has1 && string.Equals(s.Tag1, s.Tag2, StringComparison.Ordinal))
            {
                issues.Add(new DataIssue(true, $"{at} Tag1 and Tag2 are the same ('{s.Tag1}')."));
            }

            // Enhanced row (Id − 100) carries the same tag set as its original (order does not matter).
            if (s.Id != s.BaseSkillId && byId.TryGetValue(s.Id - EnhancedOffset, out SkillData original)
                && !SameTagSet(s, original))
            {
                issues.Add(new DataIssue(true,
                    $"{at} tags [{s.Tag1},{s.Tag2}] differ from its original Id={original.Id} [{original.Tag1},{original.Tag2}]."));
            }

            if (s.Id == s.BaseSkillId && s.Id >= 1 && s.Id <= GeneticMaxId && !has1 && !has2)
            {
                issues.Add(new DataIssue(true, $"{at} genetic skill has no tag (Tag1/Tag2 are both empty)."));
            }
        }

        private static void CheckTagName(List<DataIssue> issues, string at, string column, string value)
        {
            if (string.IsNullOrEmpty(value)) return; // empty = no tag
            for (int i = 1; i < SkillTagNames.Length; i++) // 0 = "None" is not a valid cell value
            {
                if (string.Equals(SkillTagNames[i], value, StringComparison.Ordinal)) return;
            }
            issues.Add(new DataIssue(true, $"{at} unknown {column} '{value}'."));
        }

        private static bool SameTagSet(SkillData a, SkillData b) =>
            HasTag(b, a.Tag1) && HasTag(b, a.Tag2) && HasTag(a, b.Tag1) && HasTag(a, b.Tag2);

        // An empty tag is "no tag" (null and "" alike) — always contained.
        private static bool HasTag(SkillData s, string tag) =>
            string.IsNullOrEmpty(tag)
            || string.Equals(s.Tag1, tag, StringComparison.Ordinal)
            || string.Equals(s.Tag2, tag, StringComparison.Ordinal);

        // Empty = None (AiEnums.ParseEnum parity); case-insensitive; canonical name out. false = not a MoveKind name.
        private static bool TryMoveKind(string value, out string kind)
        {
            if (string.IsNullOrEmpty(value))
            {
                kind = "None";
                return true;
            }
            for (int i = 0; i < MoveKindNames.Length; i++)
            {
                if (string.Equals(MoveKindNames[i], value, StringComparison.OrdinalIgnoreCase))
                {
                    kind = MoveKindNames[i];
                    return true;
                }
            }
            kind = null;
            return false;
        }

        private static bool Is(string value, string name) =>
            string.Equals(value, name, StringComparison.OrdinalIgnoreCase);
    }
}
