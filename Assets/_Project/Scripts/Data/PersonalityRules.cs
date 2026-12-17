using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>How closely a personality follows a team tactic (hero-roster §12.1.2): ◎ / normal / △.</summary>
    public enum PersonalityFollow { Normal, Boost, Reduced }

    /// <summary>
    /// Pure personality rules shared by the combat sim and the UI (hero-roster §12.1 / §12.8), so both always
    /// reach the same judgment and numbers. No RNG, no allocation, no logging (Data cannot reference Core):
    /// a <c>replaced</c> out flag tells the caller that bad input was replaced and a Warn is due.
    /// Every intermediate is pinned with (float) casts; multiplier 1 returns the input bit-identically.
    /// </summary>
    public static class PersonalityRules
    {
        /// <summary>Allele count assumed for a mirror opponent, which has no pool (§12.1.3).</summary>
        public const int MirrorAlleleCount = 2;

        /// <summary>A multiplier that is &lt;= 0 or NaN becomes 1 (§12.8).</summary>
        public static float SanitizeMul(float mul, out bool replaced)
        {
            replaced = !(mul > 0f);
            return replaced ? 1f : mul;
        }

        /// <summary>HP / attack / defense / speed: (float)(base × mul) (§12.3).</summary>
        public static float ApplyStatMul(float baseValue, float mul, out bool replaced)
        {
            float m = SanitizeMul(mul, out replaced);
            return m == 1f ? baseValue : (float)(baseValue * m);
        }

        /// <summary>
        /// Tier of an allele count: the row with the highest MinCount &lt;= count; a count below every MinCount
        /// (0 = broken data) takes the first tier (lowest MinCount). No rows → null.
        /// </summary>
        public static PersonalityTierData ResolveTier(IReadOnlyList<PersonalityTierData> tiers, int count)
        {
            if (tiers == null) return null;

            PersonalityTierData lowest = null;
            PersonalityTierData best = null;
            for (int i = 0; i < tiers.Count; i++)
            {
                PersonalityTierData row = tiers[i];
                if (row == null) continue;
                if (lowest == null || row.MinCount < lowest.MinCount) lowest = row;
                if (row.MinCount <= count && (best == null || row.MinCount > best.MinCount)) best = row;
            }
            return best ?? lowest;
        }

        /// <summary>◎ / △ / normal for a MoveTactic or OpTactic enum name (ordinal). Unknown personality → normal.</summary>
        public static PersonalityFollow Judge(PersonalityAlleleData personality, string tacticName)
        {
            if (personality == null || string.IsNullOrEmpty(tacticName)) return PersonalityFollow.Normal;
            if (Contains(personality.BoostTactics, tacticName)) return PersonalityFollow.Boost;
            if (Contains(personality.ReducedTactics, tacticName)) return PersonalityFollow.Reduced;
            return PersonalityFollow.Normal;
        }

        /// <summary>The hero's m for one tactic slot: ◎ = BoostMul, △ = ReduceMul, normal / no tier = 1.</summary>
        public static float TacticMul(PersonalityFollow follow, PersonalityTierData tier, out bool replaced)
        {
            replaced = false;
            if (tier == null || follow == PersonalityFollow.Normal) return 1f;
            return SanitizeMul(follow == PersonalityFollow.Boost ? tier.BoostMul : tier.ReduceMul, out replaced);
        }

        /// <summary>Multiplier f → 1 + (f − 1) × m (§12.1.4). A result &lt;= 0 becomes 1 (§12.8).</summary>
        public static float ScaleFactor(float f, float m, out bool replaced)
        {
            replaced = false;
            if (m == 1f) return f;

            float delta = (float)(f - 1f);
            float scaled = (float)(delta * m);
            float result = (float)(1f + scaled);
            if (result > 0f) return result;

            replaced = true;
            return 1f;
        }

        /// <summary>Additive term t → t × m (§12.1.4).</summary>
        public static float ScaleTerm(float t, float m) => m == 1f ? t : (float)(t * m);

        /// <summary>
        /// Scales the difference between an untouched value and the tactic value (Skirmish stop time / backstep
        /// speed): base + (tactic − base) × m. m == 1 returns the tactic value unchanged.
        /// </summary>
        public static float ScaleDifference(float baseValue, float tacticValue, float m)
        {
            if (m == 1f) return tacticValue;

            float delta = (float)(tacticValue - baseValue);
            float scaled = (float)(delta * m);
            return (float)(baseValue + scaled);
        }

        /// <summary>Skirmish stop time after an attack: floor 0 (§12.8).</summary>
        public static float ClampStopSeconds(float seconds) => seconds < 0f ? 0f : seconds;

        /// <summary>Skirmish backstep speed ratio: cap 1 (§12.8).</summary>
        public static float ClampBackstepSpeed(float ratio) => ratio > 1f ? 1f : ratio;

        /// <summary>
        /// Preserve retreat threshold: ◎ adds the tier's shift, △ subtracts it, then clamp 0~1. Normal / no tier
        /// returns the threshold unchanged.
        /// </summary>
        public static float PreserveThreshold(float threshold, PersonalityFollow follow, PersonalityTierData tier)
        {
            if (tier == null || follow == PersonalityFollow.Normal) return threshold;

            float shift = float.IsNaN(tier.PreserveShift) ? 0f : tier.PreserveShift;
            float result = follow == PersonalityFollow.Boost ? (float)(threshold + shift) : (float)(threshold - shift);
            if (result < 0f) return 0f;
            return result > 1f ? 1f : result;
        }

        private static bool Contains(string[] names, string name)
        {
            if (names == null) return false;
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], name, StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }
}
