using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Match reward / rank-point data validator (rewards-season spec §5.5). Pure, engine-free and
    /// logger-free (Data layer) — same pattern as <see cref="GachaDataValidator"/> /
    /// <see cref="BreedingDataValidator"/>: the Editor importer, the runtime MatchSettlementService
    /// (boot) and the shipped-data gate test apply the SAME rules.
    ///
    /// Rules:
    ///  Error — no MatchRewardTable row for AsyncPvP × Win / Lose / Draw (the v1 settlement mode).
    ///  Error — GoldReward / EssenceReward &lt; 0.
    ///  Error — EssenceReward &gt; 0 and EssenceKey is empty or not an EssenceTypeTable.Key.
    ///  Error — Match_RankPoint_Min &gt; Match_RankPoint_Max (runtime corrects Min = Max).
    ///  Error — Season_Length_Weeks &lt;= 0 (runtime falls back to the default).
    ///  Error — Match_RankPoint_Max &lt; 1 (runtime uses the default 10).
    ///  Warn  — EssenceReward == 0 but EssenceKey is set and unknown (unused, likely a typo).
    ///  Warn  — MatchOutcome cell is not Win / Lose / Draw (row can never be looked up).
    ///  Warn  — duplicate PvPMode × MatchOutcome (lookup returns the first row).
    ///  Warn  — Match_RankPoint_Min &lt; 1 (runtime uses 1).
    ///  Warn  — Match_RankPoint_FullWipeBonus &lt; 0 / Match_RankPoint_StartingValue &lt; 0.
    /// The Min &gt; Max check runs on the raw values (as written in the table).
    /// </summary>
    public static class RewardDataValidator
    {
        /// <summary>v1 settlement PvP mode (Meta MatchSettlementService.V1PvPMode mirrors this).</summary>
        public const string V1PvPMode = "AsyncPvP";

        // Same defaults as the runtime tuning object (RewardTuning) for keys missing from the table.
        public const int DefaultRankPointMax = 10;
        public const int DefaultRankPointMin = 1;
        public const int DefaultFullWipeBonus = 2;
        public const int DefaultStartingRankPoint = 1000;
        public const int DefaultSeasonLengthWeeks = 4;

        private static readonly string[] OutcomeNames =
        {
            nameof(MatchOutcome.Win), nameof(MatchOutcome.Lose), nameof(MatchOutcome.Draw),
        };

        /// <summary>Raw-values form (runtime service + unit tests).</summary>
        public static List<DataIssue> Validate(
            IReadOnlyList<MatchRewardData> rewards,
            IReadOnlyList<EssenceTypeData> essenceTypes,
            int rankPointMin, int rankPointMax, int fullWipeBonus, int startingRankPoint, int seasonLengthWeeks)
        {
            var issues = new List<DataIssue>();
            rewards ??= Array.Empty<MatchRewardData>();
            essenceTypes ??= Array.Empty<EssenceTypeData>();

            var essenceKeys = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < essenceTypes.Count; i++)
            {
                EssenceTypeData e = essenceTypes[i];
                if (e != null && !string.IsNullOrEmpty(e.Key)) essenceKeys.Add(e.Key);
            }

            var seenPairs = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < rewards.Count; i++)
            {
                MatchRewardData row = rewards[i];
                if (row == null) continue;
                string tag = $"MatchRewardTable: Id={row.Id} ({row.PvPMode}/{row.MatchOutcome})";

                if (Array.IndexOf(OutcomeNames, row.MatchOutcome) < 0)
                {
                    issues.Add(new DataIssue(false, $"{tag} MatchOutcome '{row.MatchOutcome}' is not Win/Lose/Draw (row unused).", DataIssueCodes.RewardMatchOutcome));
                }
                if (!seenPairs.Add(row.PvPMode + "\u001f" + row.MatchOutcome))
                {
                    issues.Add(new DataIssue(false, $"{tag} duplicates an earlier PvPMode × MatchOutcome row (first row wins).", DataIssueCodes.RewardModeOutcomeDuplicate));
                }

                if (row.GoldReward < 0) issues.Add(new DataIssue(true, $"{tag} GoldReward={row.GoldReward} must be >= 0."));
                if (row.EssenceReward < 0) issues.Add(new DataIssue(true, $"{tag} EssenceReward={row.EssenceReward} must be >= 0."));

                bool keyKnown = !string.IsNullOrEmpty(row.EssenceKey) && essenceKeys.Contains(row.EssenceKey);
                if (row.EssenceReward > 0 && !keyKnown)
                {
                    issues.Add(new DataIssue(true,
                        $"{tag} EssenceKey '{row.EssenceKey}' is not a Key in EssenceTypeTable (essence reward cannot be granted)."));
                }
                else if (row.EssenceReward <= 0 && !string.IsNullOrEmpty(row.EssenceKey) && !keyKnown)
                {
                    issues.Add(new DataIssue(false, $"{tag} EssenceKey '{row.EssenceKey}' is not in EssenceTypeTable (unused: reward is 0).", DataIssueCodes.RewardEssenceKey));
                }
            }

            for (int o = 0; o < OutcomeNames.Length; o++)
            {
                if (!HasRow(rewards, V1PvPMode, OutcomeNames[o]))
                {
                    issues.Add(new DataIssue(true,
                        $"MatchRewardTable: no row for {V1PvPMode} × {OutcomeNames[o]} (v1 settlement grants no currency for it)."));
                }
            }

            if (rankPointMin > rankPointMax)
            {
                issues.Add(new DataIssue(true,
                    $"ConstantTable: Match_RankPoint_Min={rankPointMin} > Match_RankPoint_Max={rankPointMax} (runtime uses Min = Max)."));
            }
            // "Win ⇒ Base ≥ +1" must hold even with bad data (runtime RewardTuning corrects both).
            if (rankPointMax < 1)
            {
                issues.Add(new DataIssue(true,
                    $"ConstantTable: Match_RankPoint_Max={rankPointMax} must be >= 1 (runtime uses {DefaultRankPointMax})."));
            }
            if (rankPointMin < 1)
            {
                issues.Add(new DataIssue(false,
                    $"ConstantTable: Match_RankPoint_Min={rankPointMin} is below 1 (runtime uses {DefaultRankPointMin})."));
            }
            if (fullWipeBonus < 0) issues.Add(new DataIssue(false, $"ConstantTable: Match_RankPoint_FullWipeBonus={fullWipeBonus} is negative (bonus becomes a penalty)."));
            if (startingRankPoint < 0) issues.Add(new DataIssue(false, $"ConstantTable: Match_RankPoint_StartingValue={startingRankPoint} is negative (floored to 0)."));
            if (seasonLengthWeeks <= 0)
            {
                issues.Add(new DataIssue(true,
                    $"ConstantTable: Season_Length_Weeks={seasonLengthWeeks} must be > 0 (runtime uses {DefaultSeasonLengthWeeks})."));
            }

            return issues;
        }

        /// <summary>ConstantTable-rows form (Editor importer + shipped-data gate). Missing keys use the runtime defaults.</summary>
        public static List<DataIssue> Validate(
            IReadOnlyList<MatchRewardData> rewards,
            IReadOnlyList<ConstantData> constants,
            IReadOnlyList<EssenceTypeData> essenceTypes)
        {
            constants ??= Array.Empty<ConstantData>();
            return Validate(rewards, essenceTypes,
                Int(constants, "Match_RankPoint_Min", DefaultRankPointMin),
                Int(constants, "Match_RankPoint_Max", DefaultRankPointMax),
                Int(constants, "Match_RankPoint_FullWipeBonus", DefaultFullWipeBonus),
                Int(constants, "Match_RankPoint_StartingValue", DefaultStartingRankPoint),
                Int(constants, "Season_Length_Weeks", DefaultSeasonLengthWeeks));
        }

        private static bool HasRow(IReadOnlyList<MatchRewardData> rewards, string mode, string outcome)
        {
            for (int i = 0; i < rewards.Count; i++)
            {
                MatchRewardData r = rewards[i];
                if (r != null && string.Equals(r.PvPMode, mode, StringComparison.Ordinal) &&
                    string.Equals(r.MatchOutcome, outcome, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static int Int(IReadOnlyList<ConstantData> constants, string key, int fallback)
        {
            for (int i = 0; i < constants.Count; i++)
            {
                if (constants[i] != null && string.Equals(constants[i].Key, key, StringComparison.Ordinal))
                {
                    return (int)constants[i].IntValue;
                }
            }
            return fallback;
        }
    }
}
