using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Combat
{
    /// <summary>
    /// SkillData rows → SkillDef, resolved ONCE per match (skills spec §3.3). MatchAssembler builds one
    /// catalog per match and hands it to every CombatantFactory call (§3.4), so heroes share SkillDef
    /// instances. Assembly-time only — the tick never touches it. A missing SkillTable (pre-reimport,
    /// graceful provider load) yields an empty catalog: every Find → null → heroes fight without skills.
    /// </summary>
    public sealed class SkillCatalog
    {
        private const int EnhancedOffset = 100; // enhanced Id = base Id + 100 (genetics ApplyMutation)

        private readonly Dictionary<int, SkillDef> _byId;
        private readonly HashSet<int> _warnedFallback = new HashSet<int>();

        private SkillCatalog(Dictionary<int, SkillDef> byId) => _byId = byId;

        public int Count => _byId.Count;

        /// <summary>All SkillData rows (file order) → SkillDef. Duplicate Id: first row wins + Warn.</summary>
        public static SkillCatalog Build(IGameDataProvider data)
        {
            IReadOnlyList<SkillData> rows = data?.GetRows<SkillData>();
            int count = rows?.Count ?? 0;
            var byId = new Dictionary<int, SkillDef>(count);
            for (int i = 0; i < count; i++)
            {
                SkillData row = rows[i];
                if (row == null) continue;
                if (byId.ContainsKey(row.Id))
                {
                    Log.Warn($"[Combat] SkillCatalog: duplicate SkillTable Id={row.Id} — first row kept.");
                    continue;
                }
                byId[row.Id] = Resolve(row);
            }
            return new SkillCatalog(byId);
        }

        /// <summary>Catalog from already-built definitions (tests / tooling). Duplicate Id: first wins.</summary>
        public static SkillCatalog FromDefs(params SkillDef[] defs)
        {
            var byId = new Dictionary<int, SkillDef>(defs?.Length ?? 0);
            if (defs != null)
            {
                foreach (SkillDef d in defs)
                {
                    if (d != null && !byId.ContainsKey(d.Id)) byId[d.Id] = d;
                }
            }
            return new SkillCatalog(byId);
        }

        /// <summary>
        /// Skill by Id (spec §3.3). Hit → it. Miss in the enhanced range (100 &lt; id &lt; 200) → the base
        /// skill (id − 100) + one Warn per id, so a data set missing an enhanced row still keeps the skill.
        /// The class range (201~) has no fallback. id &lt;= 0 or still missing → null (= no skill).
        /// </summary>
        public SkillDef Find(int id)
        {
            if (id <= 0) return null;
            if (_byId.TryGetValue(id, out SkillDef def)) return def;

            if (id > EnhancedOffset && id < 2 * EnhancedOffset
                && _byId.TryGetValue(id - EnhancedOffset, out SkillDef baseDef))
            {
                if (_warnedFallback.Add(id))
                {
                    Log.Warn($"[Combat] SkillCatalog: enhanced skill Id={id} missing — using base Id={id - EnhancedOffset}.");
                }
                return baseDef;
            }

            return null;
        }

        /// <summary>
        /// One SkillData row → SkillDef (enum columns parsed via AiEnums.ParseEnum: empty = silent default,
        /// typo = Warn + default). Effect slots typed None are dropped. Assembly-time only.
        /// </summary>
        public static SkillDef Resolve(SkillData row)
        {
            int n = 0;
            var buffer = new SkillEffectDef[2];
            if (TryEffect(row.E1_Type, row.E1_Scope, row.E1_Power, row.E1_Duration, row.E1_Stat, row.E1_Mul,
                    row.E1_BonusHpBelow, row.E1_BonusPower, out SkillEffectDef e1)) buffer[n++] = e1;
            if (TryEffect(row.E2_Type, row.E2_Scope, row.E2_Power, row.E2_Duration, row.E2_Stat, row.E2_Mul,
                    row.E2_BonusHpBelow, row.E2_BonusPower, out SkillEffectDef e2)) buffer[n++] = e2;

            var effects = new SkillEffectDef[n];
            for (int i = 0; i < n; i++) effects[i] = buffer[i];

            return new SkillDef(
                id: row.Id,
                baseSkillId: row.BaseSkillId,
                displayName: row.DisplayName,
                targetSide: AiEnums.ParseEnum(row.TargetSide, SkillTargetSide.None),
                delivery: AiEnums.ParseEnum(row.Delivery, SkillDelivery.Instant),
                range: row.Range,
                projectileSpeed: row.ProjectileSpeed,
                radius: row.Radius,
                radiusCenter: AiEnums.ParseEnum(row.RadiusCenter, RadiusCenter.Target),
                cooldown: row.Cooldown,
                autoRule: AiEnums.ParseEnum(row.AutoRule, SkillAutoRule.None),
                autoParam: row.AutoParam,
                effects: effects,
                moveKind: AiEnums.ParseEnum(row.MoveKind, SkillMoveKind.None), // hero-roster §4.1 — empty = None
                moveDistance: row.MoveDistance,
                moveSeconds: row.MoveSeconds,
                tag1: ParseTag(row.Tag1, row.Id, "Tag1"),     // hero-roster §10.2.1 — empty = None
                tag2: ParseTag(row.Tag2, row.Id, "Tag2"));
        }

        // Case-sensitive tag NAME only (no number, no ',' combination). Empty (or a field an old JSON lacks) = None
        // silently; anything else that is not a tag → Warn + None (the import validator already blocks it).
        private static SkillTag ParseTag(string name, int id, string column)
        {
            if (string.IsNullOrEmpty(name)) return SkillTag.None;
            if (char.IsLetter(name[0]) && name.IndexOf(',') < 0 &&
                Enum.TryParse(name, ignoreCase: false, out SkillTag tag) &&
                Enum.IsDefined(typeof(SkillTag), tag) && tag != SkillTag.None)
            {
                return tag;
            }

            Log.Warn($"[Combat] SkillTable Id={id}: unknown {column} '{name}' — no tag.");
            return SkillTag.None;
        }

        private static bool TryEffect(string type, string scope, float power, float duration, string stat, float mul,
            float bonusHpBelow, float bonusPower, out SkillEffectDef effect)
        {
            SkillEffectType t = AiEnums.ParseEnum(type, SkillEffectType.None);
            if (t == SkillEffectType.None)
            {
                effect = default;
                return false;
            }

            effect = new SkillEffectDef(
                t,
                AiEnums.ParseEnum(scope, EffectScope.Target),
                power,
                duration,
                AiEnums.ParseEnum(stat, StatKind.None),
                mul,
                t == SkillEffectType.Damage ? bonusHpBelow : 0f, // conditional power is Damage-only (§2.1)
                t == SkillEffectType.Damage ? bonusPower : 0f);
            return true;
        }
    }
}
