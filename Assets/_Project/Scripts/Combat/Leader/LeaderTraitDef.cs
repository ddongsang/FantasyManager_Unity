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
                float p1 = row.Param1;
                float p2 = row.Param2;
                // Fractions are 0~1; out of range → clamp + Warn (a range check over all data belongs to the separate
                // data validator). §7.4 — SkillKillRefund P1 = the refunded fraction. §7.4.1 — SkillCastRefund P1 = the
                // chance, P2 = the cooldown reduction.
                if (type == LeaderEffectType.SkillKillRefund)
                {
                    p1 = ClampFraction(p1, row.Id, type, "Param1");
                }
                else if (type == LeaderEffectType.SkillCastRefund)
                {
                    p1 = ClampFraction(p1, row.Id, type, "Param1");
                    p2 = ClampFraction(p2, row.Id, type, "Param2");
                }
                return new LeaderTraitDef(row.Id, type, p1, p2, row.Param3);
            }

            Log.Warn($"[Combat] LeaderTraitTable Id={row.Id}: unknown EffectType '{name}' — this leader trait has no effect.");
            return null;
        }

        // 0~1 inclusive kept as is; outside (or NaN) → Warn + clamp (NaN → 0).
        private static float ClampFraction(float v, int id, LeaderEffectType type, string column)
        {
            if (v >= 0f && v <= 1f) return v;
            float clamped = v > 1f ? 1f : 0f; // NaN → 0
            Log.Warn($"[Combat] LeaderTraitTable Id={id}: {type} {column} {v} outside 0~1 — clamped to {clamped}.");
            return clamped;
        }

        public override string ToString() => $"{EffectType}#{Id}({P1}, {P2}, {P3})";
    }
}
