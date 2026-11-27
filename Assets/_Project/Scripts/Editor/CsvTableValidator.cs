using System;
using System.Collections.Generic;
using FantasyManager.Data;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Table-agnostic validation primitives (static-data-pipeline spec §4.4)
    /// — pure static, unit-testable. Header/duplicate checks are hard
    /// errors. Cross-table rules live in DataValidator; any Error (here or
    /// there) blocks writing ALL JSON (data-validator spec §2).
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

        /// <summary>
        /// Acquisition spec §3.1 banner checks — delegates to the shared Data-layer
        /// <see cref="GachaDataValidator"/> (same rules as runtime GachaService and the
        /// shipped-data test), incl. the CharacterTable.Grade check. The importer logs
        /// the issues; any Error blocks ALL JSON (data-validator spec §2).
        /// </summary>
        public static List<DataIssue> ValidateBanners(
            IReadOnlyList<GachaBannerData> banners,
            IReadOnlyList<GachaBannerCharData> bannerChars,
            IReadOnlyList<CharacterData> characters,
            HeroGrade tenPullMinGrade) =>
            GachaDataValidator.Validate(banners, bannerChars, characters, tenPullMinGrade);

        /// <summary>
        /// Acquisition spec §7.4 recruit checks — delegates to the shared Data-layer
        /// <see cref="RecruitDataValidator"/> (same rules as runtime RecruitService and the
        /// shipped-data test). Any Error blocks ALL JSON at import (DataValidator, data-validator spec §2).
        /// </summary>
        public static List<DataIssue> ValidateRecruit(
            IReadOnlyList<RecruitPoolData> pool,
            IReadOnlyList<RecruitTagData> tags,
            IReadOnlyList<RecruitTimeData> times,
            IReadOnlyList<CharacterData> characters) =>
            RecruitDataValidator.Validate(pool, tags, times, characters);

        /// <summary>
        /// Acquisition spec §8.5 breeding constant checks — delegates to the shared Data-layer
        /// <see cref="BreedingDataValidator"/> (same rules as runtime BreedingSlotService and the
        /// shipped-data test). Any Error blocks ALL JSON at import (DataValidator, data-validator spec §2).
        /// </summary>
        public static List<DataIssue> ValidateBreeding(
            IReadOnlyList<ConstantData> constants,
            IReadOnlyList<EssenceTypeData> essenceTypes) =>
            BreedingDataValidator.Validate(constants, essenceTypes);

        /// <summary>
        /// Rewards-season spec §5.5 reward checks — delegates to the shared Data-layer
        /// <see cref="RewardDataValidator"/> (same rules as runtime MatchSettlementService and the
        /// shipped-data test). Any Error blocks ALL JSON at import (DataValidator, data-validator spec §2).
        /// </summary>
        public static List<DataIssue> ValidateRewards(
            IReadOnlyList<MatchRewardData> rewards,
            IReadOnlyList<ConstantData> constants,
            IReadOnlyList<EssenceTypeData> essenceTypes) =>
            RewardDataValidator.Validate(rewards, constants, essenceTypes);

        /// <summary>
        /// Skills spec §2.2 SkillTable checks — delegates to the shared Data-layer
        /// <see cref="SkillDataValidator"/> (same rules as the shipped-data test). Alleles / classes may be
        /// null (that table failed to convert) — their cross-checks are then skipped. The importer logs the
        /// issues; any Error blocks ALL JSON (data-validator spec §2).
        /// </summary>
        public static List<DataIssue> ValidateSkills(
            IReadOnlyList<SkillData> skills,
            IReadOnlyList<SkillBasicAlleleData> alleles,
            IReadOnlyList<HeroClassData> classes) =>
            SkillDataValidator.Validate(skills, alleles, classes);

        /// <summary>
        /// combat-projectile §2 — a negative HeroClassTable.ProjectileSpeed is an Error and is
        /// corrected IN PLACE to 0 (melee) so the written JSON is sane. 0 (melee) and positive values
        /// pass untouched. Any Error blocks ALL JSON at import (DataValidator, data-validator spec §2). (Runtime
        /// CombatantFactory.BuildStats applies the same "&lt;= 0 → 0" floor for un-sanitized data.)
        /// </summary>
        public static List<DataIssue> SanitizeProjectileSpeeds(IReadOnlyList<HeroClassData> rows)
        {
            var issues = new List<DataIssue>();
            if (rows == null) return issues;

            for (int i = 0; i < rows.Count; i++)
            {
                HeroClassData row = rows[i];
                if (row == null || !(row.ProjectileSpeed < 0f)) continue;

                issues.Add(new DataIssue(true,
                    $"HeroClassTable: Id={row.Id} ({row.ClassId}) ProjectileSpeed={row.ProjectileSpeed} must be >= 0 (written as 0 = melee)."));
                row.ProjectileSpeed = 0f;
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
