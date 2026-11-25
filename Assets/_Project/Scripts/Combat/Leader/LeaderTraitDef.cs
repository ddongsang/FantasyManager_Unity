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
                // §7.4 — SkillKillRefund P1 is the refunded fraction: 0~1. Out of range → clamp + Warn (a range check
                // over all data belongs to the separate data validator).
                if (type == LeaderEffectType.SkillKillRefund && !(p1 >= 0f && p1 <= 1f))
                {
                    float clamped = p1 > 1f ? 1f : 0f; // NaN → 0
                    Log.Warn($"[Combat] LeaderTraitTable Id={row.Id}: SkillKillRefund Param1 {p1} outside 0~1 — clamped to {clamped}.");
                    p1 = clamped;
                }
                return new LeaderTraitDef(row.Id, type, p1, row.Param2, row.Param3);
            }

            Log.Warn($"[Combat] LeaderTraitTable Id={row.Id}: unknown EffectType '{name}' — this leader trait has no effect.");
            return null;
        }

        public override string ToString() => $"{EffectType}#{Id}({P1}, {P2}, {P3})";
    }
}
