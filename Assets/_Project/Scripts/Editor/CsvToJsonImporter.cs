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
    /// Validation (spec §4.4): header/type/duplicate-id failures are HARD
    /// errors — that table's JSON is not written, other tables continue.
    /// Cross-table reference checks (spec §13 Q11) are WARNING only and
    /// never block writing.
    /// </summary>
    public static class CsvToJsonImporter
    {
        [MenuItem("FantasyManager/Data/Convert CSV → JSON")]
        public static void ConvertAll()
        {
            string dataFolder = Path.Combine(Application.dataPath, "_Project", "Data");
            string outputFolder = Path.Combine(Application.dataPath, "StreamingAssets", "GameData");
            Directory.CreateDirectory(outputFolder);

            // ── Phase 1: parse + self-contained validation (header/type/dup id) ──
            bool okConstant = TryConvertConstantTable(dataFolder, out var constantRows);
            bool okCharacter = TryConvertCharacterTable(dataFolder, out var characterRows);
            bool okPersonality = TryConvertPersonalityDominanceTable(dataFolder, out var personalityRows);
            bool okSkillBasic = TryConvertSkillBasicDominanceTable(dataFolder, out var skillBasicRows);
            bool okHeroClass = TryConvertHeroClassTable(dataFolder, out var heroClassRows);
            bool okTacticCondition = TryConvertTacticConditionTable(dataFolder, out var tacticConditionRows);
            bool okTacticAction = TryConvertTacticActionTable(dataFolder, out var tacticActionRows);
            bool okDefaultTactic = TryConvertDefaultTacticTable(dataFolder, out var defaultTacticRows);
            bool okDefaultHeroRole = TryConvertDefaultHeroRoleTable(dataFolder, out var defaultHeroRoleRows);
            bool okEnemyPreset = TryConvertEnemyPresetTable(dataFolder, out var enemyPresetRows);
            bool okTeamInstruction = TryConvertTeamInstructionTable(dataFolder, out var teamInstructionRows);
            bool okMatchReward = TryConvertMatchRewardTable(dataFolder, out var matchRewardRows);
            bool okSeasonReward = TryConvertSeasonRewardTable(dataFolder, out var seasonRewardRows);
            bool okGachaBanner = TryConvertGachaBannerTable(dataFolder, out var gachaBannerRows);
            bool okGachaBannerChar = TryConvertGachaBannerCharTable(dataFolder, out var gachaBannerCharRows);
            bool okRecruitPool = TryConvertRecruitPoolTable(dataFolder, out var recruitPoolRows);
            bool okRecruitTag = TryConvertRecruitTagTable(dataFolder, out var recruitTagRows);
            bool okRecruitTime = TryConvertRecruitTimeTable(dataFolder, out var recruitTimeRows);
            bool okEssenceType = TryConvertEssenceTypeTable(dataFolder, out var essenceTypeRows);
            bool okSkill = TryConvertSkillTable(dataFolder, out var skillRows);
            bool okLeaderTrait = TryConvertLeaderTraitTable(dataFolder, out var leaderTraitRows);

            // ── Phase 2: cross-table reference checks — warning only (spec §13 Q11) ──
            if (okCharacter && okHeroClass)
            {
                var classIds = new HashSet<string>(heroClassRows.Select(c => c.ClassId));
                foreach (var c in characterRows)
                {
                    if (!classIds.Contains(c.ClassId))
                        Log.Warn($"CharacterTable: Id={c.Id} ClassId '{c.ClassId}' not found in HeroClassTable.");
                }
            }

            // combat-projectile §2: negative ProjectileSpeed → Error + written as 0 (melee). Never blocks JSON.
            if (okHeroClass)
            {
                foreach (DataIssue issue in CsvTableValidator.SanitizeProjectileSpeeds(heroClassRows))
                {
                    if (issue.IsError) Log.Error(issue.Message);
                    else Log.Warn(issue.Message);
                }
            }

            // Acquisition spec §3.1: grade consistency + probability sum + pool references.
            if (okCharacter && okGachaBanner && okGachaBannerChar)
            {
                // Gacha_TenPull_MinGrade from the freshly converted ConstantTable (fallback SR = runtime default).
                HeroGrade tenPullMinGrade = HeroGrade.SR;
                if (okConstant)
                {
                    ConstantData minGrade = constantRows.FirstOrDefault(c => c.Key == "Gacha_TenPull_MinGrade");
                    if (minGrade != null) tenPullMinGrade = (HeroGrade)minGrade.IntValue;
                }

                foreach (DataIssue issue in CsvTableValidator.ValidateBanners(gachaBannerRows, gachaBannerCharRows, characterRows, tenPullMinGrade))
                {
                    if (issue.IsError) Log.Error(issue.Message);
                    else Log.Warn(issue.Message);
                }
            }

            // Acquisition spec §7.4: recruit pool / tag / time checks (shared RecruitDataValidator; log only,
            // never blocks JSON). Supersedes the old inline pool CharacterId check.
            if (okCharacter && okRecruitPool && okRecruitTag && okRecruitTime)
            {
                foreach (DataIssue issue in CsvTableValidator.ValidateRecruit(recruitPoolRows, recruitTagRows, recruitTimeRows, characterRows))
                {
                    if (issue.IsError) Log.Error(issue.Message);
                    else Log.Warn(issue.Message);
                }
            }

            // Acquisition spec §8.5: breeding constants + essence type (shared BreedingDataValidator; log only).
            if (okConstant && okEssenceType)
            {
                foreach (DataIssue issue in CsvTableValidator.ValidateBreeding(constantRows, essenceTypeRows))
                {
                    if (issue.IsError) Log.Error(issue.Message);
                    else Log.Warn(issue.Message);
                }
            }

            // Rewards-season spec §5.5: match reward rows + rank-point/season constants (shared RewardDataValidator; log only).
            if (okMatchReward && okConstant && okEssenceType)
            {
                foreach (DataIssue issue in CsvTableValidator.ValidateRewards(matchRewardRows, constantRows, essenceTypeRows))
                {
                    if (issue.IsError) Log.Error(issue.Message);
                    else Log.Warn(issue.Message);
                }
            }

            // Skills spec §2.2: SkillTable rules + allele / class-skill references (shared SkillDataValidator; log only).
            if (okSkill)
            {
                foreach (DataIssue issue in CsvTableValidator.ValidateSkills(skillRows,
                             okSkillBasic ? skillBasicRows : null, okHeroClass ? heroClassRows : null))
                {
                    if (issue.IsError) Log.Error(issue.Message);
                    else Log.Warn(issue.Message);
                }
            }

            // deck-leader §3.2/§3.3: leader-trait references (warning only, never blocks JSON).
            if (okCharacter && okLeaderTrait)
            {
                var traitIds = new HashSet<int>(leaderTraitRows.Select(t => t.Id));
                foreach (var c in characterRows)
                {
                    if (!traitIds.Contains(c.InitialLeaderTraitId))
                        Log.Warn($"CharacterTable: Id={c.Id} InitialLeaderTraitId {c.InitialLeaderTraitId} not found in LeaderTraitTable.");
                }
            }
            if (okEnemyPreset)
            {
                foreach (var p in enemyPresetRows)
                {
                    if (p.LeaderSlot < 0 || p.LeaderSlot > 4)
                        Log.Warn($"EnemyPresetTable: Id={p.Id} LeaderSlot {p.LeaderSlot} out of range 0~4.");
                }
            }

            // ── Phase 3: write (only for tables that passed Phase 1) ──
            int success = 0;
            success += WriteIfOk(okConstant, outputFolder, "ConstantTable", new ConstantTable { rows = constantRows });
            success += WriteIfOk(okCharacter, outputFolder, "CharacterTable", new CharacterTable { rows = characterRows });
            success += WriteIfOk(okPersonality, outputFolder, "PersonalityDominanceTable", new PersonalityDominanceTable { rows = personalityRows });
            success += WriteIfOk(okSkillBasic, outputFolder, "SkillBasicDominanceTable", new SkillBasicDominanceTable { rows = skillBasicRows });
            success += WriteIfOk(okHeroClass, outputFolder, "HeroClassTable", new HeroClassTable { rows = heroClassRows });
            success += WriteIfOk(okTacticCondition, outputFolder, "TacticConditionTable", new TacticConditionTable { rows = tacticConditionRows });
            success += WriteIfOk(okTacticAction, outputFolder, "TacticActionTable", new TacticActionTable { rows = tacticActionRows });
            success += WriteIfOk(okDefaultTactic, outputFolder, "DefaultTacticTable", new DefaultTacticTable { rows = defaultTacticRows });
            success += WriteIfOk(okDefaultHeroRole, outputFolder, "DefaultHeroRoleTable", new DefaultHeroRoleTable { rows = defaultHeroRoleRows });
            success += WriteIfOk(okEnemyPreset, outputFolder, "EnemyPresetTable", new EnemyPresetTable { rows = enemyPresetRows });
            success += WriteIfOk(okTeamInstruction, outputFolder, "TeamInstructionTable", new TeamInstructionTable { rows = teamInstructionRows });
            success += WriteIfOk(okMatchReward, outputFolder, "MatchRewardTable", new MatchRewardTable { rows = matchRewardRows });
            success += WriteIfOk(okSeasonReward, outputFolder, "SeasonRewardTable", new SeasonRewardTable { rows = seasonRewardRows });
            success += WriteIfOk(okGachaBanner, outputFolder, "GachaBannerTable", new GachaBannerTable { rows = gachaBannerRows });
            success += WriteIfOk(okGachaBannerChar, outputFolder, "GachaBannerCharTable", new GachaBannerCharTable { rows = gachaBannerCharRows });
            success += WriteIfOk(okRecruitPool, outputFolder, "RecruitPoolTable", new RecruitPoolTable { rows = recruitPoolRows });
            success += WriteIfOk(okRecruitTag, outputFolder, "RecruitTagTable", new RecruitTagTable { rows = recruitTagRows });
            success += WriteIfOk(okRecruitTime, outputFolder, "RecruitTimeTable", new RecruitTimeTable { rows = recruitTimeRows });
            success += WriteIfOk(okEssenceType, outputFolder, "EssenceTypeTable", new EssenceTypeTable { rows = essenceTypeRows });
            success += WriteIfOk(okSkill, outputFolder, "SkillTable", new SkillTable { rows = skillRows });
            success += WriteIfOk(okLeaderTrait, outputFolder, "LeaderTraitTable", new LeaderTraitTable { rows = leaderTraitRows });

            const int totalTables = 21;
            Log.Info($"CsvToJsonImporter: converted {success}/{totalTables} tables (failed {totalTables - success}).");

            AssetDatabase.Refresh();
        }

        private static int WriteIfOk<TWrapper>(bool ok, string outputFolder, string tableName, TWrapper wrapper)
        {
            if (!ok)
            {
                Log.Error($"{tableName}: skipped writing JSON due to validation errors above.");
                return 0;
            }

            string json = JsonUtility.ToJson(wrapper, prettyPrint: true);
            File.WriteAllText(Path.Combine(outputFolder, tableName + ".json"), json);
            return 1;
        }

        // ── §3.4 Global ──────────────────────────────────────────────────
        private static bool TryConvertConstantTable(string dataFolder, out List<ConstantData> rows) =>
            TryConvertTable(
                "ConstantTable", dataFolder,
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
        private static bool TryConvertCharacterTable(string dataFolder, out List<CharacterData> rows) =>
            TryConvertTable(
                "CharacterTable", dataFolder,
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

        private static bool TryConvertPersonalityDominanceTable(string dataFolder, out List<PersonalityAlleleData> rows) =>
            TryConvertTable(
                "PersonalityDominanceTable", dataFolder,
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
        private static bool TryConvertLeaderTraitTable(string dataFolder, out List<LeaderTraitData> rows) =>
            TryConvertTable(
                "LeaderTraitTable", dataFolder,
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

        private static bool TryConvertSkillBasicDominanceTable(string dataFolder, out List<SkillBasicAlleleData> rows) =>
            TryConvertTable(
                "SkillBasicDominanceTable", dataFolder,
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
        private static bool TryConvertHeroClassTable(string dataFolder, out List<HeroClassData> rows) =>
            TryConvertTable(
                "HeroClassTable", dataFolder,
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

        private static bool TryConvertTacticConditionTable(string dataFolder, out List<TacticConditionData> rows) =>
            TryConvertTable(
                "TacticConditionTable", dataFolder,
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

        private static bool TryConvertTacticActionTable(string dataFolder, out List<TacticActionData> rows) =>
            TryConvertTable(
                "TacticActionTable", dataFolder,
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

        private static bool TryConvertDefaultTacticTable(string dataFolder, out List<DefaultTacticData> rows) =>
            TryConvertTable(
                "DefaultTacticTable", dataFolder,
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

        private static bool TryConvertDefaultHeroRoleTable(string dataFolder, out List<DefaultHeroRoleData> rows) =>
            TryConvertTable(
                "DefaultHeroRoleTable", dataFolder,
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

        private static bool TryConvertEnemyPresetTable(string dataFolder, out List<EnemyPresetData> rows)
        {
            return TryConvertTable(
                "EnemyPresetTable", dataFolder,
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

        private static bool TryConvertTeamInstructionTable(string dataFolder, out List<TeamInstructionData> rows) =>
            TryConvertTable(
                "TeamInstructionTable", dataFolder,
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
        private static bool TryConvertSkillTable(string dataFolder, out List<SkillData> rows) =>
            TryConvertTable(
                "SkillTable", dataFolder,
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

        private static bool TryConvertMatchRewardTable(string dataFolder, out List<MatchRewardData> rows) =>
            TryConvertTable(
                "MatchRewardTable", dataFolder,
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

        private static bool TryConvertSeasonRewardTable(string dataFolder, out List<SeasonRewardData> rows) =>
            TryConvertTable(
                "SeasonRewardTable", dataFolder,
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
        private static bool TryConvertGachaBannerTable(string dataFolder, out List<GachaBannerData> rows) =>
            TryConvertTable(
                "GachaBannerTable", dataFolder,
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

        private static bool TryConvertGachaBannerCharTable(string dataFolder, out List<GachaBannerCharData> rows) =>
            TryConvertTable(
                "GachaBannerCharTable", dataFolder,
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

        private static bool TryConvertRecruitPoolTable(string dataFolder, out List<RecruitPoolData> rows) =>
            TryConvertTable(
                "RecruitPoolTable", dataFolder,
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

        private static bool TryConvertRecruitTagTable(string dataFolder, out List<RecruitTagData> rows) =>
            TryConvertTable(
                "RecruitTagTable", dataFolder,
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

        private static bool TryConvertRecruitTimeTable(string dataFolder, out List<RecruitTimeData> rows) =>
            TryConvertTable(
                "RecruitTimeTable", dataFolder,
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

        private static bool TryConvertEssenceTypeTable(string dataFolder, out List<EssenceTypeData> rows) =>
            TryConvertTable(
                "EssenceTypeTable", dataFolder,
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
            string dataFolder,
            string[] expectedColumns,
            Func<string[], Dictionary<string, int>, TRow> mapRow,
            Func<TRow, string> idKeySelector,
            out List<TRow> rows)
        {
            rows = null;
            string csvPath = Path.Combine(dataFolder, tableName + ".csv");
            if (!File.Exists(csvPath))
            {
                Log.Error($"{tableName}: CSV not found at {csvPath}");
                return false;
            }

            List<string[]> table;
            try
            {
                table = CsvParser.Parse(File.ReadAllText(csvPath));
            }
            catch (Exception e)
            {
                Log.Error($"{tableName}: CSV read failed — {e.Message}");
                return false;
            }

            if (table.Count == 0)
            {
                Log.Error($"{tableName}: CSV has no header row.");
                return false;
            }

            string[] header = table[0];
            if (!CsvTableValidator.HeaderMatches(header, expectedColumns))
            {
                Log.Error($"{tableName}: header column mismatch. Expected=[{string.Join(",", expectedColumns)}] Actual=[{string.Join(",", header)}]");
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
                    Log.Error($"{tableName}: row {r} has {csvRow.Length} columns, expected {header.Length}.");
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
                    Log.Error($"{tableName}: row {r} — {e.Message}");
                    ok = false;
                    continue;
                }

                result.Add(mapped);
            }

            if (ok && CsvTableValidator.TryFindDuplicate(result.Select(idKeySelector), out string dup))
            {
                Log.Error($"{tableName}: duplicate id/key '{dup}'.");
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
