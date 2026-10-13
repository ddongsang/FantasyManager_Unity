using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Breeding constants validator (acquisition spec §8.5). Pure, engine-free and logger-free
    /// (Data layer) — same pattern as <see cref="GachaDataValidator"/> / <see cref="RecruitDataValidator"/>:
    /// the Editor importer, the runtime BreedingSlotService and the shipped-data test apply the SAME rules.
    ///
    /// Rules:
    ///  Error — Breeding_Essence_Type is not an EssenceTypeTable.Key (the essence price can never be paid).
    ///  Error — Breeding_Time_1G/2G/3G_Seconds &lt;= 0.
    ///  Error — Breeding_Cooldown_Seconds &lt; 0.
    ///  Error — Breeding_Slot_Count &lt;= 0.
    ///  Warn  — Breeding_Gold_Cost / Breeding_Essence_Cost &lt; 0 (treated as free).
    ///  Warn  — Breeding_SpeedUp_Gem_Per_Hour &lt;= 0 (skipping is free).
    /// </summary>
    public static class BreedingDataValidator
    {
        // Same defaults as the runtime tuning object (AcquisitionTuning) for keys missing from the table.
        private const string DefaultEssenceType = "General";

        /// <summary>Raw-values form (runtime service + unit tests).</summary>
        public static List<DataIssue> Validate(
            string essenceType, int goldCost, int essenceCost,
            int time1GSeconds, int time2GSeconds, int time3GSeconds,
            int cooldownSeconds, int slotCount, int speedUpGemPerHour,
            IReadOnlyList<EssenceTypeData> essenceTypes)
        {
            var issues = new List<DataIssue>();
            essenceTypes ??= Array.Empty<EssenceTypeData>();

            bool essenceKnown = false;
            if (!string.IsNullOrEmpty(essenceType))
            {
                for (int i = 0; i < essenceTypes.Count; i++)
                {
                    EssenceTypeData e = essenceTypes[i];
                    if (e != null && string.Equals(e.Key, essenceType, StringComparison.Ordinal))
                    {
                        essenceKnown = true;
                        break;
                    }
                }
            }
            if (!essenceKnown)
            {
                issues.Add(new DataIssue(true,
                    $"ConstantTable: Breeding_Essence_Type '{essenceType}' is not a Key in EssenceTypeTable (breeding cost cannot be paid)."));
            }

            if (time1GSeconds <= 0) issues.Add(new DataIssue(true, $"ConstantTable: Breeding_Time_1G_Seconds={time1GSeconds} must be > 0."));
            if (time2GSeconds <= 0) issues.Add(new DataIssue(true, $"ConstantTable: Breeding_Time_2G_Seconds={time2GSeconds} must be > 0."));
            if (time3GSeconds <= 0) issues.Add(new DataIssue(true, $"ConstantTable: Breeding_Time_3G_Seconds={time3GSeconds} must be > 0."));
            if (cooldownSeconds < 0) issues.Add(new DataIssue(true, $"ConstantTable: Breeding_Cooldown_Seconds={cooldownSeconds} must be >= 0."));
            if (slotCount <= 0) issues.Add(new DataIssue(true, $"ConstantTable: Breeding_Slot_Count={slotCount} must be > 0."));

            if (goldCost < 0) issues.Add(new DataIssue(false, $"ConstantTable: Breeding_Gold_Cost={goldCost} is negative (treated as free)."));
            if (essenceCost < 0) issues.Add(new DataIssue(false, $"ConstantTable: Breeding_Essence_Cost={essenceCost} is negative (treated as free)."));
            if (speedUpGemPerHour <= 0) issues.Add(new DataIssue(false, $"ConstantTable: Breeding_SpeedUp_Gem_Per_Hour={speedUpGemPerHour} is not positive (skipping is free)."));

            return issues;
        }

        /// <summary>ConstantTable-rows form (Editor importer + shipped-data gate). Missing keys use the runtime defaults.</summary>
        public static List<DataIssue> Validate(IReadOnlyList<ConstantData> constants, IReadOnlyList<EssenceTypeData> essenceTypes)
        {
            constants ??= Array.Empty<ConstantData>();
            string essenceType = Str(constants, "Breeding_Essence_Type", DefaultEssenceType);
            if (string.IsNullOrEmpty(essenceType)) essenceType = DefaultEssenceType; // mirrors AcquisitionTuning

            return Validate(
                essenceType,
                Int(constants, "Breeding_Gold_Cost", 1000),
                Int(constants, "Breeding_Essence_Cost", 3),
                Int(constants, "Breeding_Time_1G_Seconds", 3600),
                Int(constants, "Breeding_Time_2G_Seconds", 7200),
                Int(constants, "Breeding_Time_3G_Seconds", 14400),
                Int(constants, "Breeding_Cooldown_Seconds", 28800),
                Int(constants, "Breeding_Slot_Count", 3),
                Int(constants, "Breeding_SpeedUp_Gem_Per_Hour", 10),
                essenceTypes);
        }

        private static ConstantData Find(IReadOnlyList<ConstantData> constants, string key)
        {
            for (int i = 0; i < constants.Count; i++)
            {
                if (constants[i] != null && string.Equals(constants[i].Key, key, StringComparison.Ordinal)) return constants[i];
            }
            return null;
        }

        private static int Int(IReadOnlyList<ConstantData> constants, string key, int fallback)
        {
            ConstantData c = Find(constants, key);
            return c == null ? fallback : (int)c.IntValue;
        }

        private static string Str(IReadOnlyList<ConstantData> constants, string key, string fallback)
        {
            ConstantData c = Find(constants, key);
            return c == null ? fallback : c.StringValue;
        }
    }
}
