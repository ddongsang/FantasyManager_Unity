using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>One data-validation finding. Errors break a gacha guarantee or a row; warnings are suspicious data.</summary>
    public readonly struct DataIssue
    {
        public readonly bool IsError;
        public readonly string Message;

        /// <summary>Optional rule code (null for most issues). The Editor DataValidator promotes selected Warn codes to Error at import time (data-validator spec §4.3).</summary>
        public readonly string Code;

        public DataIssue(bool isError, string message, string code = null)
        {
            IsError = isError;
            Message = message;
            Code = code;
        }
    }

    /// <summary>Rule codes for <see cref="DataIssue.Code"/> (data-validator spec §4.3 — the Warn rules the Editor import promotes to Error).</summary>
    public static class DataIssueCodes
    {
        public const string GachaGradeParse = "Gacha.GradeParse";
        public const string RewardMatchOutcome = "Reward.MatchOutcome";
        public const string RewardModeOutcomeDuplicate = "Reward.ModeOutcomeDuplicate";
        public const string RewardEssenceKey = "Reward.EssenceKey";
        public const string SkillUnknownEnum = "Skill.UnknownEnum";
        public const string RecruitTagCategory = "Recruit.TagCategory";
        public const string RecruitPoolTagUnknown = "Recruit.PoolTagUnknown";
        public const string RecruitTimeGrade = "Recruit.TimeGrade";
    }

    /// <summary>
    /// Gacha banner data validator (acquisition spec §3.1 / §6). Pure, engine-free and
    /// logger-free (Data layer), so the Editor importer, the runtime GachaService and a
    /// future server all apply the SAME rules. Callers decide how to report.
    ///
    /// "Valid row" = its CharacterId exists in CharacterTable AND its draw weight
    /// (<see cref="ToWeight"/>) is &gt; 0 — exactly what GachaService can draw.
    ///
    /// Rules:
    ///  Error — GachaBannerCharTable row references a CharacterId missing from CharacterTable.
    ///  Error — banner has zero valid rows.
    ///  Error — RateUpCharacterId != 0 and (character missing, OR no valid row for it in the banner, OR grade ≠ SSR).
    ///  Error — banner has no valid SSR row (60 pity has nothing to give).
    ///  Error — banner has no valid row with grade ≥ tenPullMinGrade (10-pull guarantee has nothing to give).
    ///  Warn  — CharacterTable.Grade is not N/R/SR/SSR (runtime treats it as N).
    ///  Warn  — banner Probability sum ≠ 100 (±0.01).
    ///  Warn  — duplicate CharacterId within one banner.
    ///  Warn  — GachaBannerCharTable row whose BannerId has no GachaBannerTable row.
    /// </summary>
    public static class GachaDataValidator
    {
        public const int ProbabilityScale = 1000;      // weight unit = 0.001%
        private const double SumTolerance = 0.01;

        /// <summary>Draw weight = round(Probability% × 1000); NaN/≤ 0 → 0 (row not drawable). Shared with GachaService.</summary>
        public static int ToWeight(float probabilityPercent)
        {
            double scaled = Math.Round((double)probabilityPercent * ProbabilityScale, MidpointRounding.AwayFromZero);
            if (double.IsNaN(scaled) || scaled <= 0) return 0;
            return scaled >= int.MaxValue ? int.MaxValue : (int)scaled;
        }

        public static List<DataIssue> Validate(
            IReadOnlyList<GachaBannerData> banners,
            IReadOnlyList<GachaBannerCharData> bannerChars,
            IReadOnlyList<CharacterData> characters,
            HeroGrade tenPullMinGrade)
        {
            var issues = new List<DataIssue>();
            banners ??= Array.Empty<GachaBannerData>();
            bannerChars ??= Array.Empty<GachaBannerCharData>();
            characters ??= Array.Empty<CharacterData>();

            // CharacterTable grades (single source of hero grade, §3.1).
            var gradeById = new Dictionary<int, HeroGrade>();
            for (int i = 0; i < characters.Count; i++)
            {
                CharacterData c = characters[i];
                if (c == null) continue;
                if (!HeroGrades.TryParse(c.Grade, out HeroGrade grade))
                {
                    issues.Add(new DataIssue(false,
                        $"CharacterTable: Id={c.Id} Grade '{c.Grade}' is not one of N/R/SR/SSR (runtime treats it as N).",
                        DataIssueCodes.GachaGradeParse));
                }
                gradeById[c.Id] = grade;
            }

            var bannerIds = new HashSet<int>();
            for (int i = 0; i < banners.Count; i++)
            {
                if (banners[i] != null) bannerIds.Add(banners[i].BannerId);
            }

            // Row-level checks (once per row, independent of banner).
            for (int i = 0; i < bannerChars.Count; i++)
            {
                GachaBannerCharData row = bannerChars[i];
                if (row == null) continue;
                if (!gradeById.ContainsKey(row.CharacterId))
                {
                    issues.Add(new DataIssue(true,
                        $"GachaBannerCharTable: Id={row.Id} CharacterId={row.CharacterId} not found in CharacterTable."));
                }
                if (!bannerIds.Contains(row.BannerId))
                {
                    issues.Add(new DataIssue(false,
                        $"GachaBannerCharTable: Id={row.Id} BannerId={row.BannerId} has no GachaBannerTable row (row unused)."));
                }
            }

            // Banner-level checks.
            for (int b = 0; b < banners.Count; b++)
            {
                GachaBannerData banner = banners[b];
                if (banner == null) continue;
                string tag = $"Banner {banner.BannerId}";

                double sum = 0;
                int validRows = 0;
                bool hasSsr = false;
                bool hasMinGrade = false;
                bool hasRateUpRow = false;
                var seenChars = new HashSet<int>();

                for (int i = 0; i < bannerChars.Count; i++)
                {
                    GachaBannerCharData row = bannerChars[i];
                    if (row == null || row.BannerId != banner.BannerId) continue;

                    sum += row.Probability;
                    if (!seenChars.Add(row.CharacterId))
                    {
                        issues.Add(new DataIssue(false,
                            $"{tag}: CharacterId={row.CharacterId} appears in more than one row (Id={row.Id})."));
                    }

                    if (!gradeById.TryGetValue(row.CharacterId, out HeroGrade grade)) continue; // already an Error above
                    if (ToWeight(row.Probability) <= 0) continue;

                    validRows++;
                    if (grade == HeroGrade.SSR) hasSsr = true;
                    if (grade >= tenPullMinGrade) hasMinGrade = true;
                    if (banner.RateUpCharacterId != 0 && row.CharacterId == banner.RateUpCharacterId) hasRateUpRow = true;
                }

                if (validRows == 0)
                {
                    issues.Add(new DataIssue(true, $"{tag}: no valid rows (known CharacterId and Probability > 0) — banner cannot be pulled."));
                }

                if (banner.RateUpCharacterId != 0)
                {
                    if (!gradeById.TryGetValue(banner.RateUpCharacterId, out HeroGrade rateUpGrade))
                    {
                        issues.Add(new DataIssue(true,
                            $"{tag}: RateUpCharacterId={banner.RateUpCharacterId} not found in CharacterTable."));
                    }
                    else
                    {
                        if (!hasRateUpRow)
                        {
                            issues.Add(new DataIssue(true,
                                $"{tag}: RateUpCharacterId={banner.RateUpCharacterId} has no valid row in this banner (120 pity has nothing to give)."));
                        }
                        if (rateUpGrade != HeroGrade.SSR)
                        {
                            issues.Add(new DataIssue(true,
                                $"{tag}: rate-up character {banner.RateUpCharacterId} grade is {rateUpGrade}, expected SSR."));
                        }
                    }
                }

                if (validRows > 0 && !hasSsr)
                {
                    issues.Add(new DataIssue(true, $"{tag}: no valid SSR row (60 pity has nothing to give)."));
                }
                if (validRows > 0 && !hasMinGrade)
                {
                    issues.Add(new DataIssue(true,
                        $"{tag}: no valid row with grade ≥ {tenPullMinGrade} (10-pull guarantee has nothing to give)."));
                }

                if (Math.Abs(sum - 100.0) > SumTolerance)
                {
                    issues.Add(new DataIssue(false, $"{tag}: Probability sum is {sum:0.###}, expected 100."));
                }
            }

            return issues;
        }

        public static int CountErrors(IReadOnlyList<DataIssue> issues)
        {
            int n = 0;
            if (issues == null) return 0;
            for (int i = 0; i < issues.Count; i++)
            {
                if (issues[i].IsError) n++;
            }
            return n;
        }
    }
}
