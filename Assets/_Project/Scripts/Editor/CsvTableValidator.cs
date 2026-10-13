using System;
using System.Collections.Generic;
using FantasyManager.Data;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Table-agnostic validation primitives (static-data-pipeline spec §4.4)
    /// — pure static, unit-testable. Header/duplicate checks are hard
    /// errors that block writing that table's JSON. Cross-table reference
    /// checks are handled separately by CsvToJsonImporter as warnings only
    /// (spec §13 Q11) — not part of this class.
    /// </summary>
    public static class CsvTableValidator
    {
        // Order-agnostic set comparison — column reordering in the CSV isn't
        // an error, only missing/extra/renamed/duplicated columns are.
        public static bool HeaderMatches(string[] header, string[] expectedColumns)
        {
            if (header == null || expectedColumns == null) return false;
            if (header.Length != expectedColumns.Length) return false;

            var headerSet = new HashSet<string>(header);
            if (headerSet.Count != header.Length) return false; // duplicate column name in the header itself

            return headerSet.SetEquals(expectedColumns);
        }

        /// <summary>One cross-table finding. Errors are logged as errors; the importer still never blocks writing.</summary>
        public readonly struct Issue
        {
            public readonly bool IsError;
            public readonly string Message;

            public Issue(bool isError, string message)
            {
                IsError = isError;
                Message = message;
            }
        }

        /// <summary>
        /// Acquisition spec §3.1 banner checks: referenced CharacterId missing →
        /// error; rate-up character not SSR → warn; per-banner Probability sum
        /// ≠ 100 (±0.01) → warn; CharacterTable.Grade not N/R/SR/SSR → warn.
        /// </summary>
        public static List<Issue> ValidateBanners(
            IReadOnlyList<GachaBannerData> banners,
            IReadOnlyList<GachaBannerCharData> bannerChars,
            IReadOnlyList<CharacterData> characters)
        {
            var issues = new List<Issue>();
            var byId = new Dictionary<int, CharacterData>();
            foreach (CharacterData c in characters)
            {
                byId[c.Id] = c;
                // Grade single source of truth (spec §3.1) — runtime HeroGrades.Of falls back
                // to N silently, so a typo must surface here at import time.
                if (!HeroGrades.TryParse(c.Grade, out _))
                {
                    issues.Add(new Issue(false, $"CharacterTable: Id={c.Id} Grade '{c.Grade}' is not one of N/R/SR/SSR (runtime treats it as N)."));
                }
            }

            var sums = new Dictionary<int, double>();
            foreach (GachaBannerCharData g in bannerChars)
            {
                if (!byId.ContainsKey(g.CharacterId))
                {
                    issues.Add(new Issue(true, $"GachaBannerCharTable: Id={g.Id} CharacterId={g.CharacterId} not found in CharacterTable."));
                }
                sums.TryGetValue(g.BannerId, out double sum);
                sums[g.BannerId] = sum + g.Probability;
            }

            foreach (GachaBannerData b in banners)
            {
                if (b.RateUpCharacterId != 0)
                {
                    if (!byId.TryGetValue(b.RateUpCharacterId, out CharacterData rateUp))
                    {
                        issues.Add(new Issue(true, $"GachaBannerTable: BannerId={b.BannerId} RateUpCharacterId={b.RateUpCharacterId} not found in CharacterTable."));
                    }
                    else if (!HeroGrades.TryParse(rateUp.Grade, out HeroGrade grade) || grade != HeroGrade.SSR)
                    {
                        issues.Add(new Issue(false, $"GachaBannerTable: BannerId={b.BannerId} rate-up character {rateUp.Id} grade is '{rateUp.Grade}', expected SSR."));
                    }
                }

                sums.TryGetValue(b.BannerId, out double total);
                if (Math.Abs(total - 100.0) > 0.01)
                {
                    issues.Add(new Issue(false, $"GachaBannerCharTable: BannerId={b.BannerId} Probability sum is {total:0.###}, expected 100."));
                }
            }
            return issues;
        }

        public static bool TryFindDuplicate(IEnumerable<string> keys, out string duplicate)
        {
            var seen = new HashSet<string>();
            foreach (var key in keys)
            {
                if (!seen.Add(key))
                {
                    duplicate = key;
                    return true;
                }
            }
            duplicate = null;
            return false;
        }
    }
}
