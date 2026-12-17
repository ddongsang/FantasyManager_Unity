using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Genetics;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Import-time data validation (data-validator spec §4): cross-table references, enum names, value ranges,
    /// plus the existing runtime validators with selected Warn rules re-classified as Error (by
    /// <see cref="DataIssue.Code"/>). Pure static, engine-free. A null table (failed Phase 1) skips every rule
    /// that reads it, as the source or as a reference target (spec §10).
    ///
    /// Enum names are checked against the REAL enums (Combat / Genetics) with the same rules as the runtime
    /// parsers: a name only — no numeric string ("3") and no comma combination ("A, B") — case rule per column.
    /// </summary>
    public static class DataValidator
    {
        private static readonly string[] PvPModes = { "SyncPvP", "AsyncPvP" };

        public static List<DataIssue> Validate(ImportedTables t)
        {
            var o = new List<DataIssue>();
            if (t == null) return o;

            ValidateCharacter(t, o);
            ValidateHeroClass(t, o);
            ValidateDominanceTables(t, o);
            ValidatePersonalityEffects(t, o);
            ValidatePersonalityTiers(t, o);
            ValidateLeaderTrait(t, o);
            ValidateTactics(t, o);
            ValidateTeamInstruction(t, o);
            ValidateMatchReward(t, o);
            ValidateSeasonReward(t, o);
            ValidateConstants(t, o);
            RunRuntimeValidators(t, o);
            return o;
        }

        // ── ConstantTable value ranges (map-terrain §8.1) ─────────────────
        // A missing key passes (the runtime falls back to the CombatTuning default); a present key must be in range.
        private static void ValidateConstants(ImportedTables t, List<DataIssue> o)
        {
            if (t.Constant == null) return;

            // Effective values for the cross-key rules below (missing key → the CombatTuning default, like the runtime;
            // a non-positive arena half extent → the default too, exactly as MapFactory / CombatSimulation resolve it).
            ConstantData cellRow = null, radiusRow = null;
            float cell = CombatTuning.DefaultNavCellSize, radius = CombatTuning.DefaultHeroRadius;
            float halfX = CombatTuning.DefaultArenaHalfX, halfY = CombatTuning.DefaultArenaHalfY;
            bool cellOk = true, radiusOk = true;

            foreach (ConstantData c in t.Constant)
            {
                if (c == null || c.Key == null) continue;
                switch (c.Key)
                {
                    case "Combat_Nav_CellSize":
                        if (!(c.FloatValue > 0f)) { BadConstant(o, c, "must be > 0"); cellOk = false; }
                        cellRow = c;
                        cell = c.FloatValue;
                        break;
                    case "Combat_Hero_Radius":
                        // §8.1 (✅S1 supplement): 0 is an Error too — no inflation lets bodies sink into rocks.
                        if (!(c.FloatValue > 0f)) { BadConstant(o, c, "must be > 0"); radiusOk = false; }
                        radiusRow = c;
                        radius = c.FloatValue;
                        break;
                    case "Combat_Route_ArriveRadius":
                        if (!(c.FloatValue > 0f)) BadConstant(o, c, "must be > 0");
                        break;
                    case "Combat_Arena_HalfX":
                        if (c.FloatValue > 0f) halfX = c.FloatValue;
                        break;
                    case "Combat_Arena_HalfY":
                        if (c.FloatValue > 0f) halfY = c.FloatValue;
                        break;
                }
            }

            // map-terrain §2.2 / §8.1 (✅S2 supplement): arena width / height (2·HalfX, 2·HalfY) must be whole multiples
            // of the cell size — otherwise the grid is not left-right symmetric and the team-mirror rules break.
            if (cellOk)
            {
                CheckArenaMultiple(o, "Combat_Arena_HalfX", halfX, cell, cellRow != null);
                CheckArenaMultiple(o, "Combat_Arena_HalfY", halfY, cell, cellRow != null);
            }

            // map-terrain §2.2 / §8.1 (✅S1): CellSize ≤ HeroRadius × 4/3 — the straight-line segment test skips the
            // start and end cells (§3.5), so a coarser grid could cover a thin wall with one cell and walk through it.
            // Compared as cell × 3 > radius × 4 (no division). Skipped when either value already failed its own range.
            if (cellOk && radiusOk && (float)(cell * 3f) > (float)(radius * 4f))
            {
                string cellText = cellRow != null ? cell.ToString() : $"{cell} (default)";
                string radiusText = radiusRow != null ? radius.ToString() : $"{radius} (default)";
                o.Add(new DataIssue(true,
                    $"ConstantTable: Combat_Nav_CellSize {cellText} must be <= Combat_Hero_Radius {radiusText} × 4/3 " +
                    "(map-terrain §2.2 — larger cells let the segment test miss a thin wall)."));
            }
        }

        // Runtime arithmetic, no tolerance (re-review MED-3): the cell count is NavGrid's own ceil expression, and
        // count × cell must equal 2·half exactly in float — the condition for the grid to be X-mirror exact.
        private static void CheckArenaMultiple(List<DataIssue> o, string halfKey, float half, float cell, bool cellFromTable)
        {
            if (NavGrid.IsWholeCellMultiple(half, cell)) return;

            int cells = NavGrid.AxisCellCount(half, cell);
            string cellText = cellFromTable ? cell.ToString("R") : $"{cell.ToString("R")} (default)";
            o.Add(new DataIssue(true,
                $"ConstantTable: 2 × {halfKey} ({(2f * half).ToString("R")}) must be a whole multiple of " +
                $"Combat_Nav_CellSize {cellText} (grid {cells} cells × cell = {((float)(cells * cell)).ToString("R")}) — " +
                "map-terrain §2.2, otherwise the nav grid is not mirror-symmetric."));
        }

        private static void BadConstant(List<DataIssue> o, ConstantData c, string reason) =>
            o.Add(new DataIssue(true, $"ConstantTable: Key={c.Key} FloatValue '{c.FloatValue}' {reason}."));

        // ── CharacterTable ────────────────────────────────────────────────
        private static void ValidateCharacter(ImportedTables t, List<DataIssue> o)
        {
            if (t.Character == null) return;

            HashSet<int> personalityIds = IdSet(t.PersonalityDominance, r => r.Id);
            HashSet<int> skillIds = IdSet(t.SkillBasicDominance, r => r.Id);
            HashSet<int> traitIds = IdSet(t.LeaderTrait, r => r.Id);
            HashSet<string> classIds = StringSet(t.HeroClass, r => r.ClassId);

            foreach (CharacterData c in t.Character)
            {
                if (c == null) continue;
                const string T = "CharacterTable";

                if (personalityIds != null && !personalityIds.Contains(c.InitialPersonalityId))
                    Bad(o, T, c.Id, "InitialPersonalityId", c.InitialPersonalityId, "not found in PersonalityDominanceTable");
                if (skillIds != null && !skillIds.Contains(c.InitialBasicSkillId))
                    Bad(o, T, c.Id, "InitialBasicSkillId", c.InitialBasicSkillId, "not found in SkillBasicDominanceTable");
                if (classIds != null && (c.ClassId == null || !classIds.Contains(c.ClassId)))
                    Bad(o, T, c.Id, "ClassId", c.ClassId, "not found in HeroClassTable");
                if (traitIds != null && !traitIds.Contains(c.InitialLeaderTraitId))
                    Bad(o, T, c.Id, "InitialLeaderTraitId", c.InitialLeaderTraitId, "not found in LeaderTraitTable");

                if (!HeroGrades.TryParse(c.Grade, out _))
                    Bad(o, T, c.Id, "Grade", c.Grade, "is not one of N/R/SR/SSR");

                if (!(c.BaseHP > 0)) Bad(o, T, c.Id, "BaseHP", c.BaseHP, "must be > 0");
                if (!(c.BaseAttack > 0)) Bad(o, T, c.Id, "BaseAttack", c.BaseAttack, "must be > 0");
                if (!(c.BaseSpeed > 0)) Bad(o, T, c.Id, "BaseSpeed", c.BaseSpeed, "must be > 0");
                if (!(c.BaseDefense >= 0)) Bad(o, T, c.Id, "BaseDefense", c.BaseDefense, "must be >= 0");
            }
        }

        // ── HeroClassTable ────────────────────────────────────────────────
        private static void ValidateHeroClass(ImportedTables t, List<DataIssue> o)
        {
            if (t.HeroClass == null) return;
            HashSet<string> classIds = StringSet(t.HeroClass, r => r.ClassId);

            foreach (HeroClassData h in t.HeroClass)
            {
                if (h == null) continue;
                const string T = "HeroClassTable";

                if (h.BaseClassId == null || !classIds.Contains(h.BaseClassId))
                    Bad(o, T, h.Id, "BaseClassId", h.BaseClassId, "not found in HeroClassTable.ClassId");

                if (!(h.BaseAttackRange > 0f)) Bad(o, T, h.Id, "BaseAttackRange", h.BaseAttackRange, "must be > 0");
                if (!InRange(h.BaseEvadeChance, 0f, 100f)) Bad(o, T, h.Id, "BaseEvadeChance", h.BaseEvadeChance, "must be within 0~100");
                if (!InRange(h.BaseCritChance, 0f, 100f)) Bad(o, T, h.Id, "BaseCritChance", h.BaseCritChance, "must be within 0~100");
                if (!(h.BaseCritMultiplier >= 1f)) Bad(o, T, h.Id, "BaseCritMultiplier", h.BaseCritMultiplier, "must be >= 1");
                if (!(h.TierLevel >= 1)) Bad(o, T, h.Id, "TierLevel", h.TierLevel, "must be >= 1");
            }
        }

        // ── Dominance columns (Personality / SkillBasic) ──────────────────
        private static void ValidateDominanceTables(ImportedTables t, List<DataIssue> o)
        {
            if (t.PersonalityDominance != null)
            {
                foreach (PersonalityAlleleData r in t.PersonalityDominance)
                {
                    if (r != null && !IsEnumName<AlleleDominance>(r.Dominance, true, false))
                        Bad(o, "PersonalityDominanceTable", r.Id, "Dominance", r.Dominance, "is not Dominant/Recessive");
                }
            }
            if (t.SkillBasicDominance != null)
            {
                foreach (SkillBasicAlleleData r in t.SkillBasicDominance)
                {
                    if (r != null && !IsEnumName<AlleleDominance>(r.Dominance, true, false))
                        Bad(o, "SkillBasicDominanceTable", r.Id, "Dominance", r.Dominance, "is not Dominant/Recessive");
                }
            }
        }

        // ── Personality combat columns / tiers (hero-roster §12.2) ────────
        // Missing / non-numeric cells already fail Phase 1 (importer float parse).
        private static void ValidatePersonalityEffects(ImportedTables t, List<DataIssue> o)
        {
            if (t.PersonalityDominance == null) return;
            const string T = "PersonalityDominanceTable";

            foreach (PersonalityAlleleData r in t.PersonalityDominance)
            {
                if (r == null) continue;

                CheckStatMul(o, r.Id, "HpMul", r.HpMul);
                CheckStatMul(o, r.Id, "AttackMul", r.AttackMul);
                CheckStatMul(o, r.Id, "DefenseMul", r.DefenseMul);
                CheckStatMul(o, r.Id, "SpeedMul", r.SpeedMul);

                CheckTacticNames(o, r.Id, "BoostTactics", r.BoostTactics);
                CheckTacticNames(o, r.Id, "ReducedTactics", r.ReducedTactics);

                if (r.BoostTactics != null && r.ReducedTactics != null)
                {
                    foreach (string name in r.BoostTactics)
                    {
                        if (Array.IndexOf(r.ReducedTactics, name) >= 0)
                            Bad(o, T, r.Id, "ReducedTactics", name, "is also in BoostTactics");
                    }
                }

                if (string.IsNullOrEmpty(r.Description))
                    o.Add(new DataIssue(false, $"{T}: Id={r.Id} Description is empty."));
            }
        }

        private static void CheckStatMul(List<DataIssue> o, int id, string column, float value)
        {
            if (!(value > 0f) || float.IsInfinity(value))
                Bad(o, "PersonalityDominanceTable", id, column, value, "must be a number > 0");
        }

        // Case-sensitive: PersonalityRules.Judge matches the names ordinally.
        private static void CheckTacticNames(List<DataIssue> o, int id, string column, string[] names)
        {
            if (names == null) return;
            foreach (string name in names)
            {
                if (!IsEnumName<MoveTactic>(name, false, true) && !IsEnumName<OpTactic>(name, false, true))
                    Bad(o, "PersonalityDominanceTable", id, column, name, "is not a MoveTactic/OpTactic");
            }
        }

        private static void ValidatePersonalityTiers(ImportedTables t, List<DataIssue> o)
        {
            if (t.PersonalityTier == null) return;
            const string T = "PersonalityTierTable";

            if (t.PersonalityTier.Count == 0)
            {
                o.Add(new DataIssue(true, $"{T}: has no rows."));
                return;
            }

            PersonalityTierData previous = null;
            foreach (PersonalityTierData r in t.PersonalityTier)
            {
                if (r == null) continue;

                if (previous == null)
                {
                    if (r.MinCount != 1) Bad(o, T, r.Id, "MinCount", r.MinCount, "must be 1 on the first row");
                }
                else if (r.MinCount <= previous.MinCount)
                {
                    Bad(o, T, r.Id, "MinCount", r.MinCount, "must be greater than the previous row's");
                }
                previous = r;

                if (!(r.BoostMul >= 1f) || float.IsInfinity(r.BoostMul)) Bad(o, T, r.Id, "BoostMul", r.BoostMul, "must be >= 1");
                if (!(r.ReduceMul > 0f && r.ReduceMul <= 1f)) Bad(o, T, r.Id, "ReduceMul", r.ReduceMul, "must be greater than 0 and at most 1");
                if (!InRange(r.PreserveShift, 0f, 0.4f)) Bad(o, T, r.Id, "PreserveShift", r.PreserveShift, "must be within 0~0.4");
                if (string.IsNullOrEmpty(r.Name)) o.Add(new DataIssue(false, $"{T}: Id={r.Id} Name is empty."));
            }
        }

        // ── LeaderTraitTable ──────────────────────────────────────────────
        private static void ValidateLeaderTrait(ImportedTables t, List<DataIssue> o)
        {
            if (t.LeaderTrait == null) return;
            const string T = "LeaderTraitTable";

            foreach (LeaderTraitData r in t.LeaderTrait)
            {
                if (r == null) continue;

                if (!IsEnumName<AlleleDominance>(r.Dominance, true, false))
                    Bad(o, T, r.Id, "Dominance", r.Dominance, "is not Dominant/Recessive");

                // hero-roster §10.13 Q23: "{0}" (the hero's skill tags) only makes sense for SharedSkillCooldownDown.
                if (!string.IsNullOrEmpty(r.Description) && r.Description.Contains("{0}") &&
                    r.EffectType != nameof(LeaderEffectType.SharedSkillCooldownDown))
                    o.Add(new DataIssue(false, $"{T}: Id={r.Id} Description contains '{{0}}' but EffectType is not SharedSkillCooldownDown."));

                // Case-sensitive, None excluded (LeaderTraitDef.Resolve parity).
                if (!IsEnumName<LeaderEffectType>(r.EffectType, false, true))
                {
                    Bad(o, T, r.Id, "EffectType", r.EffectType, "is not a LeaderEffectType");
                    continue;
                }

                LeaderEffectType type = (LeaderEffectType)Enum.Parse(typeof(LeaderEffectType), r.EffectType, false);
                // Same ranges as LeaderTraitDef.Resolve (hero-roster §10.3) — the runtime clamps, the import rejects.
                CheckLeaderParam(o, r.Id, type, 1, r.Param1);
                CheckLeaderParam(o, r.Id, type, 2, r.Param2);
            }
        }

        private static void CheckLeaderParam(List<DataIssue> o, int id, LeaderEffectType type, int param, float value)
        {
            if (!LeaderTraitDef.TryGetParamRange(type, param, out float min, out float max)) return;

            bool whole = LeaderTraitDef.IsWholeNumberParam(type, param);
            if (InRange(value, min, max) && (!whole || value == (float)Math.Floor(value))) return;

            string range = max == float.MaxValue ? $"{min} or more" : $"within {min}~{max}";
            string rule = whole ? "a whole number, " : string.Empty;
            Bad(o, "LeaderTraitTable", id, "Param" + param, value, $"must be {rule}{range} for {type}");
        }

        // ── Tactic condition / action / default tactic / default hero role ─
        private static void ValidateTactics(ImportedTables t, List<DataIssue> o)
        {
            if (t.TacticCondition != null)
            {
                foreach (TacticConditionData r in t.TacticCondition)
                {
                    if (r == null) continue;
                    if (!IsEnumName<ConditionCategory>(r.Category, true, true))
                        Bad(o, "TacticConditionTable", r.Id, "Category", r.Category, "is not a ConditionCategory");
                    if (!IsEnumName<Comparator>(r.Comparator, true, true))
                        Bad(o, "TacticConditionTable", r.Id, "Comparator", r.Comparator, "is not a Comparator");
                }
            }

            if (t.TacticAction != null)
            {
                foreach (TacticActionData r in t.TacticAction)
                {
                    if (r == null) continue;
                    if (!IsEnumName<ActionCategory>(r.Category, true, true))
                        Bad(o, "TacticActionTable", r.Id, "Category", r.Category, "is not an ActionCategory");
                    if (!IsEnumName<TargetSelector>(r.TargetSelector, true, true))
                        Bad(o, "TacticActionTable", r.Id, "TargetSelector", r.TargetSelector, "is not a TargetSelector");
                }
            }

            HashSet<string> classIds = StringSet(t.HeroClass, r => r.ClassId);
            HashSet<int> conditionIds = IdSet(t.TacticCondition, r => r.Id);
            HashSet<int> actionIds = IdSet(t.TacticAction, r => r.Id);

            if (t.DefaultTactic != null)
            {
                const string T = "DefaultTacticTable";
                var seenSlots = new HashSet<string>(StringComparer.Ordinal);

                foreach (DefaultTacticData r in t.DefaultTactic)
                {
                    if (r == null) continue;

                    if (classIds != null && (r.ClassId == null || !classIds.Contains(r.ClassId)))
                        Bad(o, T, r.Id, "ClassId", r.ClassId, "not found in HeroClassTable");

                    // ConditionId 0 = no condition (ConditionEvaluator parity).
                    if (r.ConditionId != 0 && conditionIds != null && !conditionIds.Contains(r.ConditionId))
                        Bad(o, T, r.Id, "ConditionId", r.ConditionId, "not found in TacticConditionTable");

                    // ActionId 0 = empty slot — valid only together with ConditionId 0 (LineupDefaults.IsEmptySlot).
                    if (r.ActionId == 0)
                    {
                        if (r.ConditionId != 0)
                            Bad(o, T, r.Id, "ActionId", r.ActionId, "is 0 (empty) but ConditionId is not 0");
                    }
                    else if (actionIds != null && !actionIds.Contains(r.ActionId))
                    {
                        Bad(o, T, r.Id, "ActionId", r.ActionId, "not found in TacticActionTable");
                    }

                    if (!IsEnumName<TacticTarget>(r.ConditionTarget, true, false))
                        Bad(o, T, r.Id, "ConditionTarget", r.ConditionTarget, "is not a TacticTarget");

                    if (!(r.SlotIndex >= 0)) Bad(o, T, r.Id, "SlotIndex", r.SlotIndex, "must be >= 0");
                    if (!seenSlots.Add(r.ClassId + "\u001f" + r.SlotIndex))
                        Bad(o, T, r.Id, "SlotIndex", r.SlotIndex, $"duplicates an earlier row of ClassId '{r.ClassId}'");
                    if (!(r.UtilityScore >= 0f)) Bad(o, T, r.Id, "UtilityScore", r.UtilityScore, "must be >= 0");
                }
            }

            if (t.DefaultHeroRole != null)
            {
                const string T = "DefaultHeroRoleTable";
                var seenClasses = new HashSet<string>(StringComparer.Ordinal);

                foreach (DefaultHeroRoleData r in t.DefaultHeroRole)
                {
                    if (r == null) continue;

                    if (classIds != null && (r.ClassId == null || !classIds.Contains(r.ClassId)))
                        Bad(o, T, r.Id, "ClassId", r.ClassId, "not found in HeroClassTable");
                    if (r.ClassId != null && !seenClasses.Add(r.ClassId))
                        Bad(o, T, r.Id, "ClassId", r.ClassId, "duplicates an earlier row");

                    if (!IsEnumName<PositionBehavior>(r.Position, true, false))
                        Bad(o, T, r.Id, "Position", r.Position, "is not a PositionBehavior");
                    if (!IsEnumName<TargetPriority>(r.Target, true, false))
                        Bad(o, T, r.Id, "Target", r.Target, "is not a TargetPriority");
                    if (!IsEnumName<ReactionPattern>(r.Reaction, true, false))
                        Bad(o, T, r.Id, "Reaction", r.Reaction, "is not a ReactionPattern");
                }
            }
        }

        // EnemyPresetTable rules retired in map-terrain M6 (§10.3) — the enemy deck snapshot validator is §8.2 (M6b).

        // ── TeamInstructionTable ──────────────────────────────────────────
        private static void ValidateTeamInstruction(ImportedTables t, List<DataIssue> o)
        {
            if (t.TeamInstruction == null) return;
            const string T = "TeamInstructionTable";

            foreach (TeamInstructionData r in t.TeamInstruction)
            {
                if (r == null) continue;

                if (string.Equals(r.Category, "Move", StringComparison.Ordinal))
                {
                    if (!IsEnumName<MoveTactic>(r.Value, true, true))
                        Bad(o, T, r.Id, "Value", r.Value, "is not a MoveTactic");
                }
                else if (string.Equals(r.Category, "Op", StringComparison.Ordinal))
                {
                    if (!IsEnumName<OpTactic>(r.Value, true, true))
                        Bad(o, T, r.Id, "Value", r.Value, "is not an OpTactic");
                }
                else
                {
                    Bad(o, T, r.Id, "Category", r.Category, "is not Move/Op");
                }
            }
        }

        // ── MatchRewardTable / SeasonRewardTable ──────────────────────────
        private static void ValidateMatchReward(ImportedTables t, List<DataIssue> o)
        {
            if (t.MatchReward == null) return;
            foreach (MatchRewardData r in t.MatchReward)
            {
                if (r != null && Array.IndexOf(PvPModes, r.PvPMode) < 0)
                    Bad(o, "MatchRewardTable", r.Id, "PvPMode", r.PvPMode, "is not SyncPvP/AsyncPvP");
            }
        }

        private static void ValidateSeasonReward(ImportedTables t, List<DataIssue> o)
        {
            if (t.SeasonReward == null) return;
            foreach (SeasonRewardData r in t.SeasonReward)
            {
                if (r == null) continue;
                if (!(r.GoldReward >= 0)) Bad(o, "SeasonRewardTable", r.Id, "GoldReward", r.GoldReward, "must be >= 0");
                if (!(r.EssenceReward >= 0)) Bad(o, "SeasonRewardTable", r.Id, "EssenceReward", r.EssenceReward, "must be >= 0");
                if (!(r.PremiumCurrencyReward >= 0)) Bad(o, "SeasonRewardTable", r.Id, "PremiumCurrencyReward", r.PremiumCurrencyReward, "must be >= 0");
            }
        }

        // ── Shared runtime validators (Data layer) + §4.3 promotion by Code ─
        private static void RunRuntimeValidators(ImportedTables t, List<DataIssue> o)
        {
            // combat-projectile §2: negative ProjectileSpeed → Error (+ corrected to 0 in place; nothing is written anyway).
            if (t.HeroClass != null)
                AddPromoted(o, CsvTableValidator.SanitizeProjectileSpeeds(t.HeroClass));

            // Gacha_TenPull_MinGrade from ConstantTable (fallback SR = runtime default).
            if (t.Character != null && t.GachaBanner != null && t.GachaBannerChar != null)
            {
                HeroGrade tenPullMinGrade = HeroGrade.SR;
                if (t.Constant != null)
                {
                    foreach (ConstantData c in t.Constant)
                    {
                        if (c != null && c.Key == "Gacha_TenPull_MinGrade") { tenPullMinGrade = (HeroGrade)c.IntValue; break; }
                    }
                }
                AddPromoted(o, CsvTableValidator.ValidateBanners(t.GachaBanner, t.GachaBannerChar, t.Character, tenPullMinGrade));
            }

            if (t.Character != null && t.RecruitPool != null && t.RecruitTag != null && t.RecruitTime != null)
                AddPromoted(o, CsvTableValidator.ValidateRecruit(t.RecruitPool, t.RecruitTag, t.RecruitTime, t.Character));

            if (t.Constant != null && t.EssenceType != null)
                AddPromoted(o, CsvTableValidator.ValidateBreeding(t.Constant, t.EssenceType));

            if (t.MatchReward != null && t.Constant != null && t.EssenceType != null)
                AddPromoted(o, CsvTableValidator.ValidateRewards(t.MatchReward, t.Constant, t.EssenceType));

            if (t.Skill != null)
                AddPromoted(o, CsvTableValidator.ValidateSkills(t.Skill, t.SkillBasicDominance, t.HeroClass));
        }

        private static void AddPromoted(List<DataIssue> o, List<DataIssue> issues)
        {
            foreach (DataIssue issue in issues)
            {
                if (!issue.IsError && issue.Code != null)
                {
                    // The Gacha Grade parse failure is already an Error from the CharacterTable.Grade rule above
                    // (spec §4.3 "하나로") — drop the duplicate instead of listing it twice.
                    if (issue.Code == DataIssueCodes.GachaGradeParse) continue;
                    if (IsPromotedCode(issue.Code))
                    {
                        o.Add(new DataIssue(true, issue.Message, issue.Code));
                        continue;
                    }
                }
                o.Add(issue);
            }
        }

        private static bool IsPromotedCode(string code)
        {
            switch (code)
            {
                case DataIssueCodes.RewardMatchOutcome:
                case DataIssueCodes.RewardModeOutcomeDuplicate:
                case DataIssueCodes.RewardEssenceKey:
                case DataIssueCodes.SkillUnknownEnum:
                case DataIssueCodes.RecruitTagCategory:
                case DataIssueCodes.RecruitPoolTagUnknown:
                case DataIssueCodes.RecruitTimeGrade:
                    return true;
                default:
                    return false;
            }
        }

        // ── helpers ───────────────────────────────────────────────────────
        /// <summary>
        /// Name-only enum check: non-empty, starts with a letter, no ',' (flag combination), parses (ignoreCase per
        /// column) to a DEFINED value; optionally rejects the zero/None value. Numeric strings never pass.
        /// </summary>
        public static bool IsEnumName<T>(string s, bool ignoreCase, bool excludeNone) where T : struct, Enum
        {
            if (string.IsNullOrEmpty(s) || !char.IsLetter(s[0]) || s.IndexOf(',') >= 0) return false;
            if (!Enum.TryParse(s, ignoreCase, out T v) || !Enum.IsDefined(typeof(T), v)) return false;
            return !excludeNone || !EqualityComparer<T>.Default.Equals(v, default);
        }

        private static bool InRange(float v, float min, float max) => v >= min && v <= max; // NaN → false

        private static void Bad(List<DataIssue> o, string table, int id, string column, object value, string reason) =>
            o.Add(new DataIssue(true, $"{table}: Id={id} {column} '{value}' {reason}."));

        private static HashSet<int> IdSet<TRow>(List<TRow> rows, Func<TRow, int> id) where TRow : class
        {
            if (rows == null) return null;
            var set = new HashSet<int>();
            foreach (TRow r in rows)
            {
                if (r != null) set.Add(id(r));
            }
            return set;
        }

        private static HashSet<string> StringSet<TRow>(List<TRow> rows, Func<TRow, string> key) where TRow : class
        {
            if (rows == null) return null;
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (TRow r in rows)
            {
                string k = r != null ? key(r) : null;
                if (k != null) set.Add(k);
            }
            return set;
        }
    }
}
