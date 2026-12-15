using System;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Combat
{
    /// <summary>
    /// A resolved leader-trait effect (deck-leader spec §1/§7) — immutable, built once at assembly from a
    /// LeaderTraitData row (LeaderTraitCatalog), shared by every hero carrying that trait. The sim tick only reads
    /// these numbers; it never touches IGameDataProvider. P1~P3 meaning depends on <see cref="EffectType"/>
    /// (spec §3.1 / §7.2–§7.6 tables; unused cells are 0).
    /// </summary>
    public sealed class LeaderTraitDef
    {
        public readonly int Id;                 // LeaderTraitTable Id (display lookups — name / description)
        public readonly LeaderEffectType EffectType;
        public readonly float P1;
        public readonly float P2;
        public readonly float P3;

        public LeaderTraitDef(int id, LeaderEffectType effectType, float p1, float p2, float p3)
        {
            Id = id;
            EffectType = effectType;
            P1 = p1;
            P2 = p2;
            P3 = p3;
        }

        /// <summary>
        /// One row → def (case-sensitive name). An unknown / empty / numeric / "None" EffectType → Warn + null
        /// (spec §3.1: that leader has no effect). Assembly-time only (Enum parsing is reflection).
        /// </summary>
        public static LeaderTraitDef Resolve(LeaderTraitData row)
        {
            if (row == null) return null;
            string name = row.EffectType;
            // A name only: no ',' (flag combination) and no number ("3" would parse as a defined value).
            if (!string.IsNullOrEmpty(name) && char.IsLetter(name[0]) && name.IndexOf(',') < 0 &&
                Enum.TryParse(name, ignoreCase: false, out LeaderEffectType type) &&
                Enum.IsDefined(typeof(LeaderEffectType), type) && type != LeaderEffectType.None)
            {
                // Out of range → clamp + Warn (the import validator reports the same ranges as Errors).
                float p1 = ClampParam(row.Param1, row.Id, type, 1);
                float p2 = ClampParam(row.Param2, row.Id, type, 2);
                return new LeaderTraitDef(row.Id, type, p1, p2, row.Param3);
            }

            Log.Warn($"[Combat] LeaderTraitTable Id={row.Id}: unknown EffectType '{name}' — this leader trait has no effect.");
            return null;
        }

        /// <summary>
        /// Allowed range (inclusive) of Param<paramref name="param"/> (1 or 2) for an effect — the one table both
        /// <see cref="Resolve"/> and the import validator read (deck-leader §7.4 / §7.4.1, hero-roster §10.3).
        /// <paramref name="max"/> = float.MaxValue means no upper bound. false = that param is not range-checked
        /// (unused, or effects 1·2·4·5·6·7·8, deliberately left unchecked).
        /// </summary>
        public static bool TryGetParamRange(LeaderEffectType type, int param, out float min, out float max)
        {
            min = 0f;
            max = 1f;
            switch (type)
            {
                case LeaderEffectType.SkillKillRefund:      // P1 = the refunded fraction
                case LeaderEffectType.LeaderTakenDown:
                case LeaderEffectType.RangedTakenDown:
                case LeaderEffectType.SlowEnemyRanged:
                case LeaderEffectType.HealShare:
                    return param == 1;
                case LeaderEffectType.SkillCastRefund:      // P1 = the chance, P2 = the cooldown reduction
                    return param == 1 || param == 2;
                case LeaderEffectType.OpTacticAmplify:      // P1 = multiplier >= 1, P2 = HP ratio
                    if (param == 1)
                    {
                        min = 1f;
                        max = float.MaxValue;
                    }
                    return param == 1 || param == 2;
                case LeaderEffectType.MarkHighestHp:
                case LeaderEffectType.ProjectileDamageUp:
                case LeaderEffectType.SkillDamageUp:
                    max = float.MaxValue;
                    return param == 1;
                case LeaderEffectType.BloodScent:           // P2 = enemy HP ratio threshold
                    if (param == 1) max = 0.95f;            // TODO(tuning): provisional upper bound (§10.3)
                    return param == 1 || param == 2;
                case LeaderEffectType.SamePersonalityHaste:
                case LeaderEffectType.SharedSkillCooldownDown:
                    max = 0.95f;                            // TODO(tuning): provisional upper bound (§10.3)
                    return param == 1;
                case LeaderEffectType.SacrificeHeal:        // P2 = uses per round (whole number >= 1)
                    if (param == 2)
                    {
                        min = 1f;
                        max = float.MaxValue;
                    }
                    return param == 1 || param == 2;
                default:
                    return false;
            }
        }

        /// <summary>true = the param is a count: <see cref="Resolve"/> rounds it down, the validator rejects a fraction.</summary>
        public static bool IsWholeNumberParam(LeaderEffectType type, int param) =>
            type == LeaderEffectType.SacrificeHeal && param == 2;

        // In range kept as is; otherwise Warn + clamp (NaN → min). A count is rounded down first.
        private static float ClampParam(float v, int id, LeaderEffectType type, int param)
        {
            if (!TryGetParamRange(type, param, out float min, out float max)) return v;

            float result = IsWholeNumberParam(type, param) ? (float)Math.Floor(v) : v;
            if (!(result >= min)) result = min;
            else if (result > max) result = max;

            if (result != v)
            {
                string range = max == float.MaxValue ? $"{min} or more" : $"{min}~{max}";
                string rule = IsWholeNumberParam(type, param) ? "a whole number, " : string.Empty;
                Log.Warn($"[Combat] LeaderTraitTable Id={id}: {type} Param{param} {v} outside {rule}{range} — clamped to {result}.");
            }
            return result;
        }

        public override string ToString() => $"{EffectType}#{Id}({P1}, {P2}, {P3})";
    }
}
