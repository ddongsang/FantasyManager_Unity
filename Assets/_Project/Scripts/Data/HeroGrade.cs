using System;

namespace FantasyManager.Data
{
    /// <summary>
    /// Hero grade (acquisition spec §3.1). Integer values are part of the
    /// ConstantTable contract (Gacha_TenPull_MinGrade = 2 means SR).
    /// </summary>
    public enum HeroGrade
    {
        N = 0,
        R = 1,
        SR = 2,
        SSR = 3,
    }

    /// <summary>
    /// Grade parsing. The single source of a hero's grade is
    /// <see cref="CharacterData.Grade"/>; every consumer goes through <see cref="Of"/>.
    /// Data is dependency-free (no logger), so <see cref="Of"/> falls back to N
    /// silently — callers that want the once-per-character warning use
    /// <see cref="TryParse"/> and log at the call site.
    /// </summary>
    public static class HeroGrades
    {
        /// <summary>Case-insensitive parse of "N" / "R" / "SR" / "SSR". Anything else → false (grade = N).</summary>
        public static bool TryParse(string text, out HeroGrade grade)
        {
            grade = HeroGrade.N;
            if (string.IsNullOrEmpty(text)) return false;

            if (string.Equals(text, "N", StringComparison.OrdinalIgnoreCase)) { grade = HeroGrade.N; return true; }
            if (string.Equals(text, "R", StringComparison.OrdinalIgnoreCase)) { grade = HeroGrade.R; return true; }
            if (string.Equals(text, "SR", StringComparison.OrdinalIgnoreCase)) { grade = HeroGrade.SR; return true; }
            if (string.Equals(text, "SSR", StringComparison.OrdinalIgnoreCase)) { grade = HeroGrade.SSR; return true; }
            return false;
        }

        /// <summary>Grade of a character row; null row or unparsable text → N.</summary>
        public static HeroGrade Of(CharacterData character)
        {
            if (character == null) return HeroGrade.N;
            return TryParse(character.Grade, out HeroGrade grade) ? grade : HeroGrade.N;
        }
    }
}
