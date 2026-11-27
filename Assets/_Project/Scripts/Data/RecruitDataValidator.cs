using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Recruit data validator (acquisition spec §7.4). Pure, engine-free and logger-free
    /// (Data layer) — same pattern as <see cref="GachaDataValidator"/>: the Editor importer,
    /// the runtime RecruitService and the shipped-data test all apply the SAME rules.
    ///
    /// "Valid pool row" = CharacterId exists in CharacterTable AND Weight &gt; 0.
    /// "Valid time row" = Duration &gt; 0 AND Weight &gt; 0 AND a parsable Grade.
    ///
    /// Rules:
    ///  Error — no valid pool row.
    ///  Error — pool row CharacterId missing from CharacterTable.
    ///  Error — a grade present among the valid pool rows has no valid RecruitTimeTable row.
    ///  Error — RecruitTagTable.TagToken empty or duplicated.
    ///  Warn  — pool row tag token not in RecruitTagTable (never biases anything).
    ///  Warn  — tag token used by no pool row (selecting it has no effect).
    ///  Warn  — tag Category is not Class/Personality.
    ///  Warn  — RecruitTimeTable Grade is not N/R/SR/SSR (row is never drawn).
    /// </summary>
    public static class RecruitDataValidator
    {
        public const string CategoryClass = "Class";
        public const string CategoryPersonality = "Personality";

        public static List<DataIssue> Validate(
            IReadOnlyList<RecruitPoolData> pool,
            IReadOnlyList<RecruitTagData> tags,
            IReadOnlyList<RecruitTimeData> times,
            IReadOnlyList<CharacterData> characters)
        {
            var issues = new List<DataIssue>();
            pool ??= Array.Empty<RecruitPoolData>();
            tags ??= Array.Empty<RecruitTagData>();
            times ??= Array.Empty<RecruitTimeData>();
            characters ??= Array.Empty<CharacterData>();

            var gradeById = new Dictionary<int, HeroGrade>();
            for (int i = 0; i < characters.Count; i++)
            {
                CharacterData c = characters[i];
                if (c == null) continue;
                gradeById[c.Id] = HeroGrades.Of(c);
            }

            // Tag table: empty / duplicate tokens, category.
            var knownTokens = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < tags.Count; i++)
            {
                RecruitTagData tag = tags[i];
                if (tag == null) continue;

                if (string.IsNullOrEmpty(tag.TagToken))
                {
                    issues.Add(new DataIssue(true, $"RecruitTagTable: Id={tag.Id} has an empty TagToken."));
                    continue;
                }
                if (!knownTokens.Add(tag.TagToken))
                {
                    issues.Add(new DataIssue(true, $"RecruitTagTable: TagToken '{tag.TagToken}' is duplicated (Id={tag.Id})."));
                }
                if (tag.Category != CategoryClass && tag.Category != CategoryPersonality)
                {
                    issues.Add(new DataIssue(false,
                        $"RecruitTagTable: Id={tag.Id} Category '{tag.Category}' is not '{CategoryClass}' or '{CategoryPersonality}'.", DataIssueCodes.RecruitTagCategory));
                }
            }

            // Pool rows.
            int validRows = 0;
            var poolGrades = new HashSet<HeroGrade>();
            var usedTokens = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < pool.Count; i++)
            {
                RecruitPoolData row = pool[i];
                if (row == null) continue;

                bool known = gradeById.TryGetValue(row.CharacterId, out HeroGrade grade);
                if (!known)
                {
                    issues.Add(new DataIssue(true,
                        $"RecruitPoolTable: Id={row.Id} CharacterId={row.CharacterId} not found in CharacterTable."));
                }

                if (row.Tags != null)
                {
                    for (int t = 0; t < row.Tags.Length; t++)
                    {
                        string token = row.Tags[t];
                        if (string.IsNullOrEmpty(token)) continue;
                        usedTokens.Add(token);
                        if (!knownTokens.Contains(token))
                        {
                            issues.Add(new DataIssue(false,
                                $"RecruitPoolTable: Id={row.Id} tag '{token}' is not in RecruitTagTable (it never biases anything).", DataIssueCodes.RecruitPoolTagUnknown));
                        }
                    }
                }

                if (known && row.Weight > 0)
                {
                    validRows++;
                    poolGrades.Add(grade);
                }
            }

            if (validRows == 0)
            {
                issues.Add(new DataIssue(true, "RecruitPoolTable: no valid rows (known CharacterId and Weight > 0) — recruit cannot start."));
            }

            // Tags nobody uses.
            for (int i = 0; i < tags.Count; i++)
            {
                RecruitTagData tag = tags[i];
                if (tag == null || string.IsNullOrEmpty(tag.TagToken)) continue;
                if (!usedTokens.Contains(tag.TagToken))
                {
                    issues.Add(new DataIssue(false,
                        $"RecruitTagTable: TagToken '{tag.TagToken}' is used by no pool row (selecting it has no effect)."));
                }
            }

            // Time buckets per grade.
            var timeGrades = new HashSet<HeroGrade>();
            for (int i = 0; i < times.Count; i++)
            {
                RecruitTimeData time = times[i];
                if (time == null) continue;
                if (!HeroGrades.TryParse(time.Grade, out HeroGrade grade))
                {
                    issues.Add(new DataIssue(false,
                        $"RecruitTimeTable: Id={time.Id} Grade '{time.Grade}' is not one of N/R/SR/SSR (row never drawn).", DataIssueCodes.RecruitTimeGrade));
                    continue;
                }
                if (time.DurationSeconds > 0 && time.Weight > 0) timeGrades.Add(grade);
            }

            foreach (HeroGrade grade in poolGrades)
            {
                if (!timeGrades.Contains(grade))
                {
                    issues.Add(new DataIssue(true,
                        $"RecruitTimeTable: no valid row (Duration > 0, Weight > 0) for grade {grade}, which appears in the recruit pool."));
                }
            }

            return issues;
        }
    }
}
