using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEditor;
using UnityEngine;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Editor CSV→JSON converter (static-data-pipeline spec §4). Manual
    /// trigger only (no AssetPostprocessor hook — v2 backlog §14). Reads
    /// Assets/_Project/Data/{Table}.csv, validates, reshapes UE-only fields,
    /// and writes Assets/StreamingAssets/GameData/{Table}.json.
    ///
    /// Validation (data-validator spec): Phase 1 (header/type/duplicate-id) and
    /// Phase 2 (DataValidator: references, enum names, ranges) failures are all
    /// Errors, and ANY Error blocks ALL JSON (atomic write). A result file with
    /// pass/fail + CSV hashes is always written (read by the commit hook).
    /// </summary>
    public static class CsvToJsonImporter
    {
        private const int TotalTables = 21;

        /// <summary>Default location of the validation result file (git-ignored, survives Unity launches).</summary>
        public static string DefaultResultPath =>
            Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "data-validation", "last-result.json");

        [MenuItem("FantasyManager/Data/Convert CSV → JSON")]
        public static void ConvertAll()
        {
            string dataFolder = Path.Combine(Application.dataPath, "_Project", "Data");
            string outputFolder = Path.Combine(Application.dataPath, "StreamingAssets", "GameData");

            DataValidationResult result = Convert(dataFolder, outputFolder, DefaultResultPath);

            if (result.JsonWritten || result.writeFailed) AssetDatabase.Refresh(); // writeFailed: some JSON may have changed
            if (Application.isBatchMode) EditorApplication.Exit(result.passed && result.ResultFileWritten ? 0 : 1);
        }

        /// <summary>
        /// Testable core of <see cref="ConvertAll"/> (paths injected). Never calls Exit / AssetDatabase.Refresh.
        /// </summary>
        public static DataValidationResult Convert(string dataFolder, string outputFolder, string resultPath)
        {
            try
            {
                return ConvertCore(dataFolder, outputFolder, resultPath);
            }
            catch (Exception e)
            {
                // Unexpected exception in parse/validate: still overwrite the result file with passed=false so a stale
                // "passed" result can never satisfy the commit hook (spec §3 "result file always written").
                string msg = $"CsvToJsonImporter: unexpected exception — {e.GetType().Name}: {e.Message}";
                Log.Error(msg);
                var failed = new DataValidationResult
                {
                    schema = DataValidationResult.CurrentSchema,
                    finishedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                    passed = false,
                    writeFailed = false,
                    errorCount = 1,
                    warnCount = 0,
                    csv = new List<DataValidationResult.CsvHash>(),
                    errors = new List<string> { msg },
                    warnings = new List<string>(),
                };
                failed.ResultFileWritten = failed.Write(resultPath);
                return failed;
            }
        }

        private static DataValidationResult ConvertCore(string dataFolder, string outputFolder, string resultPath)
        {
            var csv = new CsvSnapshot(dataFolder);

            // ── Phase 1: parse + self-contained validation (header/type/dup id) ──
            bool okConstant = TryConvertConstantTable(csv, out var constantRows);
            bool okCharacter = TryConvertCharacterTable(csv, out var characterRows);
            bool okPersonality = TryConvertPersonalityDominanceTable(csv, out var personalityRows);
            bool okSkillBasic = TryConvertSkillBasicDominanceTable(csv, out var skillBasicRows);
            bool okHeroClass = TryConvertHeroClassTable(csv, out var heroClassRows);
            bool okTacticCondition = TryConvertTacticConditionTable(csv, out var tacticConditionRows);
            bool okTacticAction = TryConvertTacticActionTable(csv, out var tacticActionRows);
            bool okDefaultTactic = TryConvertDefaultTacticTable(csv, out var defaultTacticRows);
            bool okDefaultHeroRole = TryConvertDefaultHeroRoleTable(csv, out var defaultHeroRoleRows);
            bool okEnemyPreset = TryConvertEnemyPresetTable(csv, out var enemyPresetRows);
            bool okTeamInstruction = TryConvertTeamInstructionTable(csv, out var teamInstructionRows);
            bool okMatchReward = TryConvertMatchRewardTable(csv, out var matchRewardRows);
            bool okSeasonReward = TryConvertSeasonRewardTable(csv, out var seasonRewardRows);
            bool okGachaBanner = TryConvertGachaBannerTable(csv, out var gachaBannerRows);
            bool okGachaBannerChar = TryConvertGachaBannerCharTable(csv, out var gachaBannerCharRows);
            bool okRecruitPool = TryConvertRecruitPoolTable(csv, out var recruitPoolRows);
            bool okRecruitTag = TryConvertRecruitTagTable(csv, out var recruitTagRows);
            bool okRecruitTime = TryConvertRecruitTimeTable(csv, out var recruitTimeRows);
            bool okEssenceType = TryConvertEssenceTypeTable(csv, out var essenceTypeRows);
            bool okSkill = TryConvertSkillTable(csv, out var skillRows);
            bool okLeaderTrait = TryConvertLeaderTraitTable(csv, out var leaderTraitRows);

            // ── Phase 2: DataValidator (references / enum names / ranges / promoted rules) ──
            var tables = new ImportedTables
            {
                Constant = constantRows, Character = characterRows, PersonalityDominance = personalityRows,
                SkillBasicDominance = skillBasicRows, HeroClass = heroClassRows, TacticCondition = tacticConditionRows,
                TacticAction = tacticActionRows, DefaultTactic = defaultTacticRows, DefaultHeroRole = defaultHeroRoleRows,
                EnemyPreset = enemyPresetRows, TeamInstruction = teamInstructionRows, MatchReward = matchRewardRows,
                SeasonReward = seasonRewardRows, GachaBanner = gachaBannerRows, GachaBannerChar = gachaBannerCharRows,
                RecruitPool = recruitPoolRows, RecruitTag = recruitTagRows, RecruitTime = recruitTimeRows,
                EssenceType = essenceTypeRows, Skill = skillRows, LeaderTrait = leaderTraitRows,
            };

            var errors = new List<string>(csv.Errors);
            var warnings = new List<string>();
            foreach (DataIssue issue in DataValidator.Validate(tables))
            {
                if (issue.IsError)
                {
                    Log.Error(issue.Message);
                    errors.Add(issue.Message);
                }
                else
                {
                    Log.Warn(issue.Message);
                    warnings.Add(issue.Message);
                }
            }

            // ── Phase 3: atomic write — any Phase-1 failure or Phase-2 Error → zero JSON (data-validator spec §2/§3) ──
            bool writeFailed = false;
            bool jsonWritten = false;
            bool phase1Ok = okConstant && okCharacter && okPersonality && okSkillBasic && okHeroClass && okTacticCondition &&
                            okTacticAction && okDefaultTactic && okDefaultHeroRole && okEnemyPreset && okTeamInstruction &&
                            okMatchReward && okSeasonReward && okGachaBanner && okGachaBannerChar && okRecruitPool &&
                            okRecruitTag && okRecruitTime && okEssenceType && okSkill && okLeaderTrait;
            bool passed = errors.Count == 0 && phase1Ok;
            if (passed)
            {
                try
                {
                    Directory.CreateDirectory(outputFolder);
                    WriteJson(outputFolder, "ConstantTable", new ConstantTable { rows = constantRows });
                    WriteJson(outputFolder, "CharacterTable", new CharacterTable { rows = characterRows });
                    WriteJson(outputFolder, "PersonalityDominanceTable", new PersonalityDominanceTable { rows = personalityRows });
                    WriteJson(outputFolder, "SkillBasicDominanceTable", new SkillBasicDominanceTable { rows = skillBasicRows });
                    WriteJson(outputFolder, "HeroClassTable", new HeroClassTable { rows = heroClassRows });
                    WriteJson(outputFolder, "TacticConditionTable", new TacticConditionTable { rows = tacticConditionRows });
                    WriteJson(outputFolder, "TacticActionTable", new TacticActionTable { rows = tacticActionRows });
                    WriteJson(outputFolder, "DefaultTacticTable", new DefaultTacticTable { rows = defaultTacticRows });
                    WriteJson(outputFolder, "DefaultHeroRoleTable", new DefaultHeroRoleTable { rows = defaultHeroRoleRows });
                    WriteJson(outputFolder, "EnemyPresetTable", new EnemyPresetTable { rows = enemyPresetRows });
                    WriteJson(outputFolder, "TeamInstructionTable", new TeamInstructionTable { rows = teamInstructionRows });
                    WriteJson(outputFolder, "MatchRewardTable", new MatchRewardTable { rows = matchRewardRows });
                    WriteJson(outputFolder, "SeasonRewardTable", new SeasonRewardTable { rows = seasonRewardRows });
                    WriteJson(outputFolder, "GachaBannerTable", new GachaBannerTable { rows = gachaBannerRows });
                    WriteJson(outputFolder, "GachaBannerCharTable", new GachaBannerCharTable { rows = gachaBannerCharRows });
                    WriteJson(outputFolder, "RecruitPoolTable", new RecruitPoolTable { rows = recruitPoolRows });
                    WriteJson(outputFolder, "RecruitTagTable", new RecruitTagTable { rows = recruitTagRows });
                    WriteJson(outputFolder, "RecruitTimeTable", new RecruitTimeTable { rows = recruitTimeRows });
                    WriteJson(outputFolder, "EssenceTypeTable", new EssenceTypeTable { rows = essenceTypeRows });
                    WriteJson(outputFolder, "SkillTable", new SkillTable { rows = skillRows });
                    WriteJson(outputFolder, "LeaderTraitTable", new LeaderTraitTable { rows = leaderTraitRows });
                    jsonWritten = true;
                }
                catch (Exception e)
                {
                    writeFailed = true;
                    passed = false;
                    string msg = $"CsvToJsonImporter: writing JSON failed — {e.Message} (JSON set may be mixed).";
                    Log.Error(msg);
                    errors.Add(msg);
                }
            }

            // ── Result file (always) ──
            var result = new DataValidationResult
            {
                schema = DataValidationResult.CurrentSchema,
                finishedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                passed = passed,
                writeFailed = writeFailed,
                errorCount = errors.Count,
                warnCount = warnings.Count,
                csv = csv.HashEntries(),
                errors = DataValidationResult.Cap(errors),
                warnings = DataValidationResult.Cap(warnings),
                JsonWritten = jsonWritten,
            };
            result.ResultFileWritten = result.Write(resultPath);

            if (passed)
                Log.Info($"CsvToJsonImporter: converted {TotalTables}/{TotalTables} tables ({warnings.Count} warning(s)).");
            else if (writeFailed)
                Log.Error($"CsvToJsonImporter: JSON write failed — {errors.Count} error(s), {warnings.Count} warning(s); JSON set may be mixed.");
            else
                Log.Error($"CsvToJsonImporter: validation failed — {errors.Count} error(s), {warnings.Count} warning(s); no JSON written.");

            return result;
        }

        private static void WriteJson<TWrapper>(string outputFolder, string tableName, TWrapper wrapper)
        {
            string json = JsonUtility.ToJson(wrapper, prettyPrint: true);
            File.WriteAllText(Path.Combine(outputFolder, tableName + ".json"), json);
        }

        /// <summary>
        /// Phase-1 input: every *.csv in the data folder read ONCE as bytes. The same bytes feed both the parser and
        /// the SHA-256 in the result file (data-validator spec §3.1), so the hash always matches what was validated.
        /// Phase-1 failures are also collected in <see cref="Errors"/> for the result file.
        /// </summary>
        private sealed class CsvSnapshot
        {
            public readonly string Folder;
            public readonly SortedDictionary<string, byte[]> Files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            public readonly Dictionary<string, string> ReadErrors = new Dictionary<string, string>(StringComparer.Ordinal);
            public readonly List<string> Errors = new List<string>();

            public CsvSnapshot(string folder)
            {
                Folder = folder;
                string[] paths;
                try
                {
                    paths = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.csv", SearchOption.TopDirectoryOnly) : Array.Empty<string>();
                }
                catch (Exception e)
                {
                    Fail($"CsvToJsonImporter: cannot list CSV folder {folder} — {e.Message}");
                    return;
                }

                foreach (string path in paths)
                {
                    string name = Path.GetFileName(path);
                    // "*.csv" can also match longer extensions (".csvx") on some runtimes — keep exact .csv only.
                    if (!string.Equals(Path.GetExtension(name), ".csv", StringComparison.OrdinalIgnoreCase)) continue;
                    try { Files[name] = File.ReadAllBytes(path); }
                    catch (Exception e) { ReadErrors[name] = e.Message; }
                }
            }

            public void Fail(string message)
            {
                Log.Error(message);
                Errors.Add(message);
            }

            // Same decoding as File.ReadAllText (UTF-8, BOM detected).
            public static string Decode(byte[] bytes)
            {
                using (var reader = new StreamReader(new MemoryStream(bytes), System.Text.Encoding.UTF8, true))
                    return reader.ReadToEnd();
            }

            public List<DataValidationResult.CsvHash> HashEntries()
            {
                var list = new List<DataValidationResult.CsvHash>(Files.Count);
                foreach (KeyValuePair<string, byte[]> kv in Files)
                    list.Add(new DataValidationResult.CsvHash { file = kv.Key, sha256 = DataValidationResult.Sha256Hex(kv.Value) });
                return list;
            }
        }

        // ── §3.4 Global ──────────────────────────────────────────────────
        private static bool TryConvertConstantTable(CsvSnapshot csv, out List<ConstantData> rows) =>
            TryConvertTable(
                "ConstantTable", csv,
                new[] { "---", "IntValue", "FloatValue", "StringValue" },
                (row, idx) => new ConstantData
                {
                    Key = Str(row, idx, "---"),
                    IntValue = Long(row, idx, "IntValue"),
                    FloatValue = Float(row, idx, "FloatValue"),
                    StringValue = Str(row, idx, "StringValue"),
                },
                r => r.Key,
                out rows);

        // ── §3.1 Genetics ────────────────────────────────────────────────
        private static bool TryConvertCharacterTable(CsvSnapshot csv, out List<CharacterData> rows) =>
            TryConvertTable(
                "CharacterTable", csv,
                new[] { "---", "DisplayName", "SpawnClass", "BaseHP", "BaseAttack", "BaseDefense", "BaseSpeed", "InitialPersonalityId", "InitialBasicSkillId", "ClassId", "Grade", "InitialLeaderTraitId" },
                (row, idx) => new CharacterData
                {
                    Id = Int(row, idx, "---"),
                    DisplayName = Str(row, idx, "DisplayName"),
                    SpawnClassKey = CsvFieldReshape.SpawnClassToKey(Str(row, idx, "SpawnClass")),
                    BaseHP = Int(row, idx, "BaseHP"),
                    BaseAttack = Int(row, idx, "BaseAttack"),
                    BaseDefense = Int(row, idx, "BaseDefense"),
                    BaseSpeed = Int(row, idx, "BaseSpeed"),
                    InitialPersonalityId = Int(row, idx, "InitialPersonalityId"),
                    InitialBasicSkillId = Int(row, idx, "InitialBasicSkillId"),
                    ClassId = Str(row, idx, "ClassId"),
                    Grade = Str(row, idx, "Grade"),
                    InitialLeaderTraitId = Int(row, idx, "InitialLeaderTraitId"),
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertPersonalityDominanceTable(CsvSnapshot csv, out List<PersonalityAlleleData> rows) =>
            TryConvertTable(
                "PersonalityDominanceTable", csv,
                new[] { "---", "AlleleName", "Dominance" },
                (row, idx) => new PersonalityAlleleData
                {
                    Id = Int(row, idx, "---"),
                    AlleleName = Str(row, idx, "AlleleName"),
                    Dominance = Str(row, idx, "Dominance"),
                },
                r => r.Id.ToString(),
                out rows);

        // deck-leader §3.1 — Param1~3 meaning varies by EffectType; unused = 0.
        private static bool TryConvertLeaderTraitTable(CsvSnapshot csv, out List<LeaderTraitData> rows) =>
            TryConvertTable(
                "LeaderTraitTable", csv,
                new[] { "---", "DisplayName", "Description", "EffectType", "Param1", "Param2", "Param3", "Dominance" },
                (row, idx) => new LeaderTraitData
                {
                    Id = Int(row, idx, "---"),
                    DisplayName = Str(row, idx, "DisplayName"),
                    Description = Str(row, idx, "Description"),
                    EffectType = Str(row, idx, "EffectType"),
                    Param1 = Float(row, idx, "Param1"),
                    Param2 = Float(row, idx, "Param2"),
                    Param3 = Float(row, idx, "Param3"),
                    Dominance = Str(row, idx, "Dominance"),
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertSkillBasicDominanceTable(CsvSnapshot csv, out List<SkillBasicAlleleData> rows) =>
            TryConvertTable(
                "SkillBasicDominanceTable", csv,
                new[] { "---", "AlleleName", "Dominance" },
                (row, idx) => new SkillBasicAlleleData
                {
                    Id = Int(row, idx, "---"),
                    AlleleName = Str(row, idx, "AlleleName"),
                    Dominance = Str(row, idx, "Dominance"),
                },
                r => r.Id.ToString(),
                out rows);

        // ── §3.2 Combat ──────────────────────────────────────────────────
        private static bool TryConvertHeroClassTable(CsvSnapshot csv, out List<HeroClassData> rows) =>
            TryConvertTable(
                "HeroClassTable", csv,
                new[] { "---", "ClassId", "DisplayName", "BaseAttackRange", "BaseEvadeChance", "BaseCritChance", "BaseCritMultiplier", "BaseClassId", "TierLevel", "ClassColor", "ClassIcon", "ProjectileSpeed", "ClassSkillId" },
                (row, idx) => new HeroClassData
                {
                    Id = Int(row, idx, "---"),
                    ClassId = Str(row, idx, "ClassId"),
                    DisplayName = Str(row, idx, "DisplayName"),
                    BaseAttackRange = Float(row, idx, "BaseAttackRange"),
                    BaseEvadeChance = Float(row, idx, "BaseEvadeChance"),
                    BaseCritChance = Float(row, idx, "BaseCritChance"),
                    BaseCritMultiplier = Float(row, idx, "BaseCritMultiplier"),
                    BaseClassId = Str(row, idx, "BaseClassId"),
                    TierLevel = Int(row, idx, "TierLevel"),
                    ClassColorHex = CsvFieldReshape.LinearColorToHex(Str(row, idx, "ClassColor")),
                    ClassIconKey = CsvFieldReshape.AssetPathToLeafKey(Str(row, idx, "ClassIcon")),
                    ProjectileSpeed = Float(row, idx, "ProjectileSpeed"), // combat-projectile §2 (negative -> Error + 0 below)
                    ClassSkillId = Int(row, idx, "ClassSkillId"),          // skills §2.5 (0 = no class skill)
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertTacticConditionTable(CsvSnapshot csv, out List<TacticConditionData> rows) =>
            TryConvertTable(
                "TacticConditionTable", csv,
                new[] { "---", "Category", "Comparator", "DisplayName" },
                (row, idx) => new TacticConditionData
                {
                    Id = Int(row, idx, "---"),
                    Category = Str(row, idx, "Category"),
                    Comparator = Str(row, idx, "Comparator"),
                    DisplayName = Str(row, idx, "DisplayName"),
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertTacticActionTable(CsvSnapshot csv, out List<TacticActionData> rows) =>
            TryConvertTable(
                "TacticActionTable", csv,
                new[] { "---", "Category", "TargetSelector", "AbilityTag", "DisplayName" },
                (row, idx) => new TacticActionData
                {
                    Id = Int(row, idx, "---"),
                    Category = Str(row, idx, "Category"),
                    TargetSelector = Str(row, idx, "TargetSelector"),
                    AbilityId = CsvFieldReshape.StripAbilityTag(Str(row, idx, "AbilityTag")),
                    DisplayName = Str(row, idx, "DisplayName"),
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertDefaultTacticTable(CsvSnapshot csv, out List<DefaultTacticData> rows) =>
            TryConvertTable(
                "DefaultTacticTable", csv,
                new[] { "---", "ClassId", "SlotIndex", "ConditionId", "ConditionTarget", "ConditionParam", "ActionId", "ActionParam", "bEnabled", "UtilityScore" },
                (row, idx) => new DefaultTacticData
                {
                    Id = Int(row, idx, "---"),
                    ClassId = Str(row, idx, "ClassId"),
                    SlotIndex = Int(row, idx, "SlotIndex"),
                    ConditionId = Int(row, idx, "ConditionId"),
                    ConditionTarget = Str(row, idx, "ConditionTarget"),
                    ConditionParam = Int(row, idx, "ConditionParam"),
                    ActionId = Int(row, idx, "ActionId"),
                    ActionParam = Int(row, idx, "ActionParam"),
                    bEnabled = Bool(row, idx, "bEnabled"),
                    UtilityScore = Float(row, idx, "UtilityScore"),
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertDefaultHeroRoleTable(CsvSnapshot csv, out List<DefaultHeroRoleData> rows) =>
            TryConvertTable(
                "DefaultHeroRoleTable", csv,
                new[] { "---", "ClassId", "Position", "Target", "Reaction" },
                (row, idx) => new DefaultHeroRoleData
                {
                    Id = Int(row, idx, "---"),
                    ClassId = Str(row, idx, "ClassId"),
                    Position = Str(row, idx, "Position"),
                    Target = Str(row, idx, "Target"),
                    Reaction = Str(row, idx, "Reaction"),
                },
                r => r.Id.ToString(),
                out rows);

        /// <summary>
        /// EnemyPresetTable header (Id + 5 slots × 6 fields + the two preset tactics, team-tactics §2.4 — appended
        /// LAST, replacing EnemyStance). Public so the EditMode import test checks the shipped CSV against it.
        /// </summary>
        public static string[] EnemyPresetColumns()
        {
            var expected = new List<string> { "---" };
            for (int s = 0; s <= 4; s++)
            {
                expected.Add($"Slot{s}_CharId");
                expected.Add($"Slot{s}_PosX");
                expected.Add($"Slot{s}_PosY");
                expected.Add($"Slot{s}_Position");
                expected.Add($"Slot{s}_Target");
                expected.Add($"Slot{s}_Reaction");
            }
            expected.Add("EnemyMoveTactic");
            expected.Add("EnemyOpTactic");
            expected.Add("LeaderSlot"); // deck-leader §3.3 — appended LAST
            return expected.ToArray();
        }

        /// <summary>TeamInstructionTable header (team-tactics §2.2 — display data only, no HoldMul).</summary>
        public static string[] TeamInstructionColumns() =>
            new[] { "---", "Category", "Value", "DisplayName", "Effect", "Cost" };

        private static bool TryConvertEnemyPresetTable(CsvSnapshot csv, out List<EnemyPresetData> rows)
        {
            return TryConvertTable(
                "EnemyPresetTable", csv,
                EnemyPresetColumns(),
                (row, idx) => new EnemyPresetData
                {
                    Id = Int(row, idx, "---"),

                    Slot0_CharId = Int(row, idx, "Slot0_CharId"), Slot0_PosX = Float(row, idx, "Slot0_PosX"), Slot0_PosY = Float(row, idx, "Slot0_PosY"),
                    Slot0_Position = Str(row, idx, "Slot0_Position"), Slot0_Target = Str(row, idx, "Slot0_Target"), Slot0_Reaction = Str(row, idx, "Slot0_Reaction"),

                    Slot1_CharId = Int(row, idx, "Slot1_CharId"), Slot1_PosX = Float(row, idx, "Slot1_PosX"), Slot1_PosY = Float(row, idx, "Slot1_PosY"),
                    Slot1_Position = Str(row, idx, "Slot1_Position"), Slot1_Target = Str(row, idx, "Slot1_Target"), Slot1_Reaction = Str(row, idx, "Slot1_Reaction"),

                    Slot2_CharId = Int(row, idx, "Slot2_CharId"), Slot2_PosX = Float(row, idx, "Slot2_PosX"), Slot2_PosY = Float(row, idx, "Slot2_PosY"),
                    Slot2_Position = Str(row, idx, "Slot2_Position"), Slot2_Target = Str(row, idx, "Slot2_Target"), Slot2_Reaction = Str(row, idx, "Slot2_Reaction"),

                    Slot3_CharId = Int(row, idx, "Slot3_CharId"), Slot3_PosX = Float(row, idx, "Slot3_PosX"), Slot3_PosY = Float(row, idx, "Slot3_PosY"),
                    Slot3_Position = Str(row, idx, "Slot3_Position"), Slot3_Target = Str(row, idx, "Slot3_Target"), Slot3_Reaction = Str(row, idx, "Slot3_Reaction"),

                    Slot4_CharId = Int(row, idx, "Slot4_CharId"), Slot4_PosX = Float(row, idx, "Slot4_PosX"), Slot4_PosY = Float(row, idx, "Slot4_PosY"),
                    Slot4_Position = Str(row, idx, "Slot4_Position"), Slot4_Target = Str(row, idx, "Slot4_Target"), Slot4_Reaction = Str(row, idx, "Slot4_Reaction"),

                    EnemyMoveTactic = Str(row, idx, "EnemyMoveTactic"),
                    EnemyOpTactic = Str(row, idx, "EnemyOpTactic"),
                    LeaderSlot = LeaderSlotOrZero(row, idx),
                },
                r => r.Id.ToString(),
                out rows);
        }

        private static bool TryConvertTeamInstructionTable(CsvSnapshot csv, out List<TeamInstructionData> rows) =>
            TryConvertTable(
                "TeamInstructionTable", csv,
                TeamInstructionColumns(),
                (row, idx) => new TeamInstructionData
                {
                    Id = Int(row, idx, "---"),
                    Category = Str(row, idx, "Category"),
                    Value = Str(row, idx, "Value"),
                    DisplayName = Str(row, idx, "DisplayName"),
                    Effect = Str(row, idx, "Effect"),
                    Cost = Str(row, idx, "Cost"),
                },
                r => r.Id.ToString(),
                out rows);

        // Skills spec §2.1 — 25 columns + 4 trailing conditional-power columns. Enum-like columns stay string
        // (validated as Warn by SkillDataValidator, parsed by Combat's SkillCatalog at assembly).
        private static bool TryConvertSkillTable(CsvSnapshot csv, out List<SkillData> rows) =>
            TryConvertTable(
                "SkillTable", csv,
                new[]
                {
                    "---", "DisplayName", "Description", "BaseSkillId", "TargetSide", "Delivery", "Range", "ProjectileSpeed",
                    "Radius", "RadiusCenter", "Cooldown", "AutoRule", "AutoParam",
                    "E1_Type", "E1_Scope", "E1_Power", "E1_Duration", "E1_Stat", "E1_Mul",
                    "E2_Type", "E2_Scope", "E2_Power", "E2_Duration", "E2_Stat", "E2_Mul",
                    "E1_BonusHpBelow", "E1_BonusPower", "E2_BonusHpBelow", "E2_BonusPower",
                },
                (row, idx) => new SkillData
                {
                    Id = Int(row, idx, "---"),
                    DisplayName = Str(row, idx, "DisplayName"),
                    Description = Str(row, idx, "Description"),
                    BaseSkillId = Int(row, idx, "BaseSkillId"),
                    TargetSide = Str(row, idx, "TargetSide"),
                    Delivery = Str(row, idx, "Delivery"),
                    Range = Float(row, idx, "Range"),
                    ProjectileSpeed = Float(row, idx, "ProjectileSpeed"),
                    Radius = Float(row, idx, "Radius"),
                    RadiusCenter = Str(row, idx, "RadiusCenter"),
                    Cooldown = Float(row, idx, "Cooldown"),
                    AutoRule = Str(row, idx, "AutoRule"),
                    AutoParam = Float(row, idx, "AutoParam"),

                    E1_Type = Str(row, idx, "E1_Type"), E1_Scope = Str(row, idx, "E1_Scope"),
                    E1_Power = Float(row, idx, "E1_Power"), E1_Duration = Float(row, idx, "E1_Duration"),
                    E1_Stat = Str(row, idx, "E1_Stat"), E1_Mul = Float(row, idx, "E1_Mul"),

                    E2_Type = Str(row, idx, "E2_Type"), E2_Scope = Str(row, idx, "E2_Scope"),
                    E2_Power = Float(row, idx, "E2_Power"), E2_Duration = Float(row, idx, "E2_Duration"),
                    E2_Stat = Str(row, idx, "E2_Stat"), E2_Mul = Float(row, idx, "E2_Mul"),

                    E1_BonusHpBelow = Float(row, idx, "E1_BonusHpBelow"), E1_BonusPower = Float(row, idx, "E1_BonusPower"),
                    E2_BonusHpBelow = Float(row, idx, "E2_BonusHpBelow"), E2_BonusPower = Float(row, idx, "E2_BonusPower"),
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertMatchRewardTable(CsvSnapshot csv, out List<MatchRewardData> rows) =>
            TryConvertTable(
                "MatchRewardTable", csv,
                new[] { "---", "PvPMode", "MatchOutcome", "GoldReward", "EssenceKey", "EssenceReward", "HeroExpReward", "Notes" },
                (row, idx) => new MatchRewardData
                {
                    Id = Int(row, idx, "---"),
                    PvPMode = Str(row, idx, "PvPMode"),
                    MatchOutcome = Str(row, idx, "MatchOutcome"),
                    GoldReward = Int(row, idx, "GoldReward"),
                    EssenceKey = Str(row, idx, "EssenceKey"), // rewards-season §3.1 (EssenceTypeTable.Key)
                    EssenceReward = Int(row, idx, "EssenceReward"),
                    HeroExpReward = Int(row, idx, "HeroExpReward"),
                    Notes = Str(row, idx, "Notes"),
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertSeasonRewardTable(CsvSnapshot csv, out List<SeasonRewardData> rows) =>
            TryConvertTable(
                "SeasonRewardTable", csv,
                new[] { "---", "RankAbsoluteMax", "RankPercentTopMax", "GoldReward", "EssenceReward", "PremiumCurrencyReward", "Title" },
                (row, idx) => new SeasonRewardData
                {
                    Id = Int(row, idx, "---"),
                    RankAbsoluteMax = Int(row, idx, "RankAbsoluteMax"),
                    RankPercentTopMax = Int(row, idx, "RankPercentTopMax"),
                    GoldReward = Int(row, idx, "GoldReward"),
                    EssenceReward = Int(row, idx, "EssenceReward"),
                    PremiumCurrencyReward = Int(row, idx, "PremiumCurrencyReward"),
                    Title = Str(row, idx, "Title"),
                },
                r => r.Id.ToString(),
                out rows);

        // ── §3.3 Meta ────────────────────────────────────────────────────
        private static bool TryConvertGachaBannerTable(CsvSnapshot csv, out List<GachaBannerData> rows) =>
            TryConvertTable(
                "GachaBannerTable", csv,
                new[] { "---", "BannerId", "DisplayName", "RateUpCharacterId" },
                (row, idx) => new GachaBannerData
                {
                    Id = Int(row, idx, "---"),
                    BannerId = Int(row, idx, "BannerId"),
                    DisplayName = Str(row, idx, "DisplayName"),
                    RateUpCharacterId = Int(row, idx, "RateUpCharacterId"),
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertGachaBannerCharTable(CsvSnapshot csv, out List<GachaBannerCharData> rows) =>
            TryConvertTable(
                "GachaBannerCharTable", csv,
                new[] { "---", "BannerId", "CharacterId", "Probability" },
                (row, idx) => new GachaBannerCharData
                {
                    Id = Int(row, idx, "---"),
                    BannerId = Int(row, idx, "BannerId"),
                    CharacterId = Int(row, idx, "CharacterId"),
                    Probability = Float(row, idx, "Probability"),
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertRecruitPoolTable(CsvSnapshot csv, out List<RecruitPoolData> rows) =>
            TryConvertTable(
                "RecruitPoolTable", csv,
                new[] { "---", "CharacterId", "Weight", "Tags" },
                (row, idx) =>
                {
                    string[] tags = CsvFieldReshape.SplitTags(Str(row, idx, "Tags"));
                    foreach (var tag in tags)
                    {
                        if (string.IsNullOrEmpty(tag)) throw new FormatException("column 'Tags' contains an empty segment");
                    }

                    return new RecruitPoolData
                    {
                        Id = Int(row, idx, "---"),
                        CharacterId = Int(row, idx, "CharacterId"),
                        Weight = Int(row, idx, "Weight"),
                        Tags = tags,
                    };
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertRecruitTagTable(CsvSnapshot csv, out List<RecruitTagData> rows) =>
            TryConvertTable(
                "RecruitTagTable", csv,
                new[] { "---", "TagId", "TagToken", "DisplayName", "Category" },
                (row, idx) =>
                {
                    // "TagId" duplicates the RowName(---) value in this table's source
                    // data; Id is taken from RowName (the pipeline-wide convention) —
                    // TagId is still type-validated so a corrupted cell is still caught.
                    _ = Int(row, idx, "TagId");
                    return new RecruitTagData
                    {
                        Id = Int(row, idx, "---"),
                        TagToken = Str(row, idx, "TagToken"),
                        DisplayName = Str(row, idx, "DisplayName"),
                        Category = Str(row, idx, "Category"),
                    };
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertRecruitTimeTable(CsvSnapshot csv, out List<RecruitTimeData> rows) =>
            TryConvertTable(
                "RecruitTimeTable", csv,
                new[] { "---", "Grade", "DurationSeconds", "Weight" },
                (row, idx) => new RecruitTimeData
                {
                    Id = Int(row, idx, "---"),
                    Grade = Str(row, idx, "Grade"),
                    DurationSeconds = Int(row, idx, "DurationSeconds"),
                    Weight = Int(row, idx, "Weight"),
                },
                r => r.Id.ToString(),
                out rows);

        private static bool TryConvertEssenceTypeTable(CsvSnapshot csv, out List<EssenceTypeData> rows) =>
            TryConvertTable(
                "EssenceTypeTable", csv,
                new[] { "---", "Key", "DisplayName" },
                (row, idx) =>
                {
                    string key = Str(row, idx, "Key");
                    if (string.IsNullOrEmpty(key)) throw new FormatException("column 'Key' is empty");
                    return new EssenceTypeData
                    {
                        Id = Int(row, idx, "---"),
                        Key = key,
                        DisplayName = Str(row, idx, "DisplayName"),
                    };
                },
                r => r.Id.ToString(),
                out rows);

        // ── Shared per-table pipeline: read → parse → validate header/type/dup ──
        private static bool TryConvertTable<TRow>(
            string tableName,
            CsvSnapshot snapshot,
            string[] expectedColumns,
            Func<string[], Dictionary<string, int>, TRow> mapRow,
            Func<TRow, string> idKeySelector,
            out List<TRow> rows)
        {
            rows = null;
            string fileName = tableName + ".csv";
            if (snapshot.ReadErrors.TryGetValue(fileName, out string readError))
            {
                snapshot.Fail($"{tableName}: CSV read failed — {readError}");
                return false;
            }
            if (!snapshot.Files.TryGetValue(fileName, out byte[] bytes))
            {
                snapshot.Fail($"{tableName}: CSV not found at {Path.Combine(snapshot.Folder, fileName)}");
                return false;
            }

            List<string[]> table;
            try
            {
                table = CsvParser.Parse(CsvSnapshot.Decode(bytes));
            }
            catch (Exception e)
            {
                snapshot.Fail($"{tableName}: CSV read failed — {e.Message}");
                return false;
            }

            if (table.Count == 0)
            {
                snapshot.Fail($"{tableName}: CSV has no header row.");
                return false;
            }

            string[] header = table[0];
            if (!CsvTableValidator.HeaderMatches(header, expectedColumns))
            {
                snapshot.Fail($"{tableName}: header column mismatch. Expected=[{string.Join(",", expectedColumns)}] Actual=[{string.Join(",", header)}]");
                return false;
            }

            var idx = new Dictionary<string, int>();
            for (int i = 0; i < header.Length; i++) idx[header[i]] = i;

            var result = new List<TRow>(table.Count - 1);
            bool ok = true;

            for (int r = 1; r < table.Count; r++)
            {
                string[] csvRow = table[r];
                if (csvRow.Length != header.Length)
                {
                    snapshot.Fail($"{tableName}: row {r} has {csvRow.Length} columns, expected {header.Length}.");
                    ok = false;
                    continue;
                }

                TRow mapped;
                try
                {
                    mapped = mapRow(csvRow, idx);
                }
                catch (Exception e)
                {
                    snapshot.Fail($"{tableName}: row {r} — {e.Message}");
                    ok = false;
                    continue;
                }

                result.Add(mapped);
            }

            if (ok && CsvTableValidator.TryFindDuplicate(result.Select(idKeySelector), out string dup))
            {
                snapshot.Fail($"{tableName}: duplicate id/key '{dup}'.");
                ok = false;
            }

            if (!ok) return false;

            rows = result;
            return true;
        }

        // ── Cell parse helpers — throw FormatException naming the column so the
        //    outer catch in TryConvertTable can report table+row+column (spec §4.4) ──
        private static string Str(string[] row, Dictionary<string, int> idx, string column) => row[idx[column]];

        private static int Int(string[] row, Dictionary<string, int> idx, string column)
        {
            string raw = row[idx[column]];
            if (!int.TryParse(raw, out int v)) throw new FormatException($"column '{column}' value '{raw}' is not a valid int");
            return v;
        }

        // deck-leader §3.3: empty LeaderSlot cell = 0; non-empty must be a valid int.
        private static int LeaderSlotOrZero(string[] row, Dictionary<string, int> idx) =>
            string.IsNullOrWhiteSpace(row[idx["LeaderSlot"]]) ? 0 : Int(row, idx, "LeaderSlot");

        private static long Long(string[] row, Dictionary<string, int> idx, string column)
        {
            string raw = row[idx[column]];
            if (!long.TryParse(raw, out long v)) throw new FormatException($"column '{column}' value '{raw}' is not a valid long");
            return v;
        }

        private static float Float(string[] row, Dictionary<string, int> idx, string column)
        {
            string raw = row[idx[column]];
            if (!float.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v))
                throw new FormatException($"column '{column}' value '{raw}' is not a valid float");
            return v;
        }

        private static bool Bool(string[] row, Dictionary<string, int> idx, string column)
        {
            string raw = row[idx[column]];
            if (!bool.TryParse(raw, out bool v)) throw new FormatException($"column '{column}' value '{raw}' is not a valid bool");
            return v;
        }
    }
}
