using System;
using System.Collections.Generic;
using System.IO;
using FantasyManager.Data;
using FantasyManager.Editor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    // data-validator spec §4 / §8. Rule tests build a minimal consistent ImportedTables (tables not needed by a
    // rule stay null = skipped) and mutate one cell; the baseline test runs the real CSVs through Convert.
    public class DataValidatorTests
    {
        // ── fixtures ──────────────────────────────────────────────────────
        private static ImportedTables Baseline()
        {
            return new ImportedTables
            {
                HeroClass = new List<HeroClassData>
                {
                    new HeroClassData
                    {
                        Id = 1, ClassId = "Warrior", BaseAttackRange = 200f, BaseEvadeChance = 0f, BaseCritChance = 5f,
                        BaseCritMultiplier = 1.5f, BaseClassId = "Warrior", TierLevel = 1,
                    },
                },
                PersonalityDominance = new List<PersonalityAlleleData> { new PersonalityAlleleData { Id = 1, AlleleName = "A", Dominance = "Dominant" } },
                SkillBasicDominance = new List<SkillBasicAlleleData> { new SkillBasicAlleleData { Id = 1, AlleleName = "S", Dominance = "Recessive" } },
                LeaderTrait = new List<LeaderTraitData>
                {
                    new LeaderTraitData { Id = 1, EffectType = "MeleeDamageUp", Param1 = 0.03f, Dominance = "Dominant" },
                },
                Character = new List<CharacterData>
                {
                    new CharacterData
                    {
                        Id = 1, ClassId = "Warrior", Grade = "SR", BaseHP = 100, BaseAttack = 10, BaseDefense = 0, BaseSpeed = 100,
                        InitialPersonalityId = 1, InitialBasicSkillId = 1, InitialLeaderTraitId = 1,
                    },
                },
                TacticCondition = new List<TacticConditionData> { new TacticConditionData { Id = 1, Category = "HP", Comparator = "LessThan" } },
                TacticAction = new List<TacticActionData> { new TacticActionData { Id = 1, Category = "Attack", TargetSelector = "Nearest" } },
                DefaultTactic = new List<DefaultTacticData>
                {
                    new DefaultTacticData { Id = 1, ClassId = "Warrior", SlotIndex = 0, ConditionId = 1, ConditionTarget = "Enemy", ActionId = 1, UtilityScore = 1f },
                },
                DefaultHeroRole = new List<DefaultHeroRoleData>
                {
                    new DefaultHeroRoleData { Id = 1, ClassId = "Warrior", Position = "HoldLine", Target = "Nearest", Reaction = "Independent" },
                },
                TeamInstruction = new List<TeamInstructionData>
                {
                    new TeamInstructionData { Id = 1, Category = "Move", Value = "ForcedMarch" },
                    new TeamInstructionData { Id = 2, Category = "Op", Value = "FocusFire" },
                },
                MatchReward = new List<MatchRewardData> { new MatchRewardData { Id = 1, PvPMode = "AsyncPvP", MatchOutcome = "Win" } },
                SeasonReward = new List<SeasonRewardData> { new SeasonRewardData { Id = 1 } },
            };
        }

        private static List<DataIssue> Errors(ImportedTables t)
        {
            var errors = new List<DataIssue>();
            foreach (DataIssue i in DataValidator.Validate(t))
            {
                if (i.IsError) errors.Add(i);
            }
            return errors;
        }

        private static void AssertError(Action<ImportedTables> mutate, string fragment)
        {
            ImportedTables t = Baseline();
            mutate(t);
            List<DataIssue> errors = Errors(t);
            foreach (DataIssue e in errors)
            {
                if (e.Message.Contains(fragment)) return;
            }
            Assert.Fail($"expected an Error containing '{fragment}', got: [{string.Join(" | ", errors.ConvertAll(e => e.Message))}]");
        }

        private static void AssertClean(Action<ImportedTables> mutate)
        {
            ImportedTables t = Baseline();
            mutate(t);
            List<DataIssue> errors = Errors(t);
            Assert.AreEqual(0, errors.Count, string.Join(" | ", errors.ConvertAll(e => e.Message)));
        }

        // ── baseline ──────────────────────────────────────────────────────
        [Test]
        public void Baseline_Fixture_HasNoErrors() => AssertClean(_ => { });

        [Test]
        public void RealCsv_HasZeroErrors()
        {
            LogAssert.ignoreFailingMessages = true; // Convert logs; a failure is reported through the assert below
            string tmp = NewTempDir();
            try
            {
                string data = CopyRealCsvs(tmp);
                DataValidationResult r = CsvToJsonImporter.Convert(data, Path.Combine(tmp, "out"), Path.Combine(tmp, "result.json"));
                Assert.AreEqual(0, r.errorCount, string.Join("\n", r.errors));
                Assert.IsTrue(r.passed);
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
                Directory.Delete(tmp, true);
            }
        }

        // ── references (§4.2) ─────────────────────────────────────────────
        [Test] public void Ref_CharacterPersonalityMissing() => AssertError(t => t.Character[0].InitialPersonalityId = 9, "InitialPersonalityId");
        [Test] public void Ref_CharacterPersonalityZeroIsError() => AssertError(t => t.Character[0].InitialPersonalityId = 0, "InitialPersonalityId");
        [Test] public void Ref_CharacterSkillMissing() => AssertError(t => t.Character[0].InitialBasicSkillId = 9, "InitialBasicSkillId");
        [Test] public void Ref_CharacterClassMissing() => AssertError(t => t.Character[0].ClassId = "Ghost", "ClassId 'Ghost'");
        [Test] public void Ref_CharacterClassCaseSensitive() => AssertError(t => t.Character[0].ClassId = "warrior", "ClassId 'warrior'");
        [Test] public void Ref_CharacterLeaderTraitMissing() => AssertError(t => t.Character[0].InitialLeaderTraitId = 9, "InitialLeaderTraitId");
        [Test] public void Ref_CharacterLeaderTraitZeroIsError() => AssertError(t => t.Character[0].InitialLeaderTraitId = 0, "InitialLeaderTraitId");
        [Test] public void Ref_HeroClassBaseClassMissing() => AssertError(t => t.HeroClass[0].BaseClassId = "Ghost", "BaseClassId");
        [Test] public void Ref_HeroClassBaseClassEmptyIsError() => AssertError(t => t.HeroClass[0].BaseClassId = "", "BaseClassId");
        [Test] public void Ref_DefaultTacticClassMissing() => AssertError(t => t.DefaultTactic[0].ClassId = "Ghost", "DefaultTacticTable: Id=1 ClassId");
        [Test] public void Ref_DefaultHeroRoleClassMissing() => AssertError(t => t.DefaultHeroRole[0].ClassId = "Ghost", "DefaultHeroRoleTable: Id=1 ClassId");

        [Test] public void Ref_ConditionIdZeroPasses() => AssertClean(t => t.DefaultTactic[0].ConditionId = 0);
        [Test] public void Ref_ConditionIdMissing() => AssertError(t => t.DefaultTactic[0].ConditionId = 9, "ConditionId");
        [Test] public void Ref_ActionIdMissing() => AssertError(t => t.DefaultTactic[0].ActionId = 9, "ActionId");

        [Test]
        public void Ref_ActionIdZeroWithConditionZeroPasses() => AssertClean(t =>
        {
            t.DefaultTactic[0].ConditionId = 0;
            t.DefaultTactic[0].ActionId = 0;
        });

        [Test] public void Ref_ActionIdZeroWithConditionIsError() => AssertError(t => t.DefaultTactic[0].ActionId = 0, "ActionId");

        // EnemyPresetTable rules (slot chars / LeaderSlot / enemy enums / tactics) retired with the CSV in map-terrain M6
        // (§10.3); the enemy deck snapshot rules are §8.2 (EnemyDeckValidator_Rules, M6b).

        [Test]
        public void Ref_TeamInstructionValueMustMatchCategory() =>
            AssertError(t => t.TeamInstruction[0].Value = "FocusFire", "TeamInstructionTable: Id=1 Value");

        [Test] public void Ref_TeamInstructionNoneValueIsError() => AssertError(t => t.TeamInstruction[1].Value = "None", "Value");

        // ── enum names (§4.1 / §4.2) ──────────────────────────────────────
        [Test] public void Enum_GradeEmptyIsError() => AssertError(t => t.Character[0].Grade = "", "Grade");
        [Test] public void Enum_GradeUnknownIsError() => AssertError(t => t.Character[0].Grade = "SSS", "Grade");
        [Test] public void Enum_GradeIsCaseInsensitive() => AssertClean(t => t.Character[0].Grade = "ssr");

        [Test] public void Enum_DominanceUnknown() => AssertError(t => t.PersonalityDominance[0].Dominance = "Both", "PersonalityDominanceTable: Id=1 Dominance");
        [Test] public void Enum_DominanceEmpty() => AssertError(t => t.SkillBasicDominance[0].Dominance = "", "SkillBasicDominanceTable: Id=1 Dominance");
        [Test] public void Enum_DominanceNumeric() => AssertError(t => t.LeaderTrait[0].Dominance = "1", "LeaderTraitTable: Id=1 Dominance");
        [Test] public void Enum_DominanceIsCaseInsensitive() => AssertClean(t => t.LeaderTrait[0].Dominance = "dominant");

        [Test]
        public void LeaderDescription_PlaceholderOnlyForSharedSkillCooldownDown()
        {
            ImportedTables t = Baseline();
            t.LeaderTrait[0].Description = "태그 {0} 공유";
            DataIssue warn = Find(DataValidator.Validate(t), "Description contains");
            Assert.IsFalse(warn.IsError, "a Warn, not an Error");

            t = Baseline();
            t.LeaderTrait[0].EffectType = "SharedSkillCooldownDown";
            t.LeaderTrait[0].Param1 = 0.15f;
            t.LeaderTrait[0].Description = "태그 {0} 공유";
            foreach (DataIssue i in DataValidator.Validate(t)) Assert.IsFalse(i.Message.Contains("Description contains"), i.Message);
        }

        [Test] public void Enum_LeaderEffectCaseSensitive() => AssertError(t => t.LeaderTrait[0].EffectType = "meleedamageup", "EffectType");
        [Test] public void Enum_LeaderEffectNoneIsError() => AssertError(t => t.LeaderTrait[0].EffectType = "None", "EffectType");
        [Test] public void Enum_LeaderEffectNumeric() => AssertError(t => t.LeaderTrait[0].EffectType = "3", "EffectType");
        [Test] public void Enum_LeaderEffectCommaCombination() => AssertError(t => t.LeaderTrait[0].EffectType = "MeleeDamageUp, KillHeal", "EffectType");
        [Test] public void Enum_LeaderEffectEmpty() => AssertError(t => t.LeaderTrait[0].EffectType = "", "EffectType");

        [Test] public void Enum_ConditionTargetUnknown() => AssertError(t => t.DefaultTactic[0].ConditionTarget = "Foe", "ConditionTarget");
        [Test] public void Enum_ConditionTargetEmpty() => AssertError(t => t.DefaultTactic[0].ConditionTarget = "", "ConditionTarget");
        [Test] public void Enum_ConditionTargetIsCaseInsensitive() => AssertClean(t => t.DefaultTactic[0].ConditionTarget = "self");

        [Test] public void Enum_ConditionCategoryNoneIsError() => AssertError(t => t.TacticCondition[0].Category = "None", "TacticConditionTable: Id=1 Category");
        [Test] public void Enum_ConditionComparatorUnknown() => AssertError(t => t.TacticCondition[0].Comparator = "Less", "Comparator");
        [Test] public void Enum_ConditionCategoryIsCaseInsensitive() => AssertClean(t => t.TacticCondition[0].Category = "hp");
        [Test] public void Enum_ActionCategoryUnknown() => AssertError(t => t.TacticAction[0].Category = "Hit", "TacticActionTable: Id=1 Category");
        [Test] public void Enum_ActionTargetSelectorNoneIsError() => AssertError(t => t.TacticAction[0].TargetSelector = "None", "TargetSelector");

        [Test] public void Enum_RolePositionNumeric() => AssertError(t => t.DefaultHeroRole[0].Position = "1", "Position");
        [Test] public void Enum_RoleTargetEmpty() => AssertError(t => t.DefaultHeroRole[0].Target = "", "Target");
        [Test] public void Enum_RoleReactionComma() => AssertError(t => t.DefaultHeroRole[0].Reaction = "Independent, Protector", "Reaction");
        [Test] public void Enum_RolePositionIsCaseInsensitive() => AssertClean(t => t.DefaultHeroRole[0].Position = "holdline");

        [Test] public void Enum_TeamInstructionCategoryCaseSensitive() => AssertError(t => t.TeamInstruction[0].Category = "move", "Category");
        [Test] public void Enum_TeamInstructionCategoryEmpty() => AssertError(t => t.TeamInstruction[0].Category = "", "Category");

        [Test] public void Enum_MatchRewardPvPModeCaseSensitive() => AssertError(t => t.MatchReward[0].PvPMode = "asyncpvp", "PvPMode");
        [Test] public void Enum_MatchRewardPvPModeEmpty() => AssertError(t => t.MatchReward[0].PvPMode = "", "PvPMode");
        [Test] public void Enum_MatchRewardSyncPvPPasses() => AssertClean(t => t.MatchReward[0].PvPMode = "SyncPvP");

        // ── ranges (§4.2) ─────────────────────────────────────────────────
        [Test] public void Range_BaseHpZero() => AssertError(t => t.Character[0].BaseHP = 0, "BaseHP");
        [Test] public void Range_BaseAttackZero() => AssertError(t => t.Character[0].BaseAttack = 0, "BaseAttack");
        [Test] public void Range_BaseSpeedZero() => AssertError(t => t.Character[0].BaseSpeed = 0, "BaseSpeed");
        [Test] public void Range_BaseDefenseNegative() => AssertError(t => t.Character[0].BaseDefense = -1, "BaseDefense");
        [Test] public void Range_BaseDefenseZeroPasses() => AssertClean(t => t.Character[0].BaseDefense = 0);

        [Test] public void Range_AttackRangeZero() => AssertError(t => t.HeroClass[0].BaseAttackRange = 0f, "BaseAttackRange");
        [Test] public void Range_EvadeOver100() => AssertError(t => t.HeroClass[0].BaseEvadeChance = 100.5f, "BaseEvadeChance");
        [Test] public void Range_EvadeNegative() => AssertError(t => t.HeroClass[0].BaseEvadeChance = -1f, "BaseEvadeChance");
        [Test] public void Range_Evade100Passes() => AssertClean(t => t.HeroClass[0].BaseEvadeChance = 100f);
        [Test] public void Range_CritOver100() => AssertError(t => t.HeroClass[0].BaseCritChance = 101f, "BaseCritChance");
        [Test] public void Range_CritMultiplierBelowOne() => AssertError(t => t.HeroClass[0].BaseCritMultiplier = 0.9f, "BaseCritMultiplier");
        [Test] public void Range_CritMultiplierOnePasses() => AssertClean(t => t.HeroClass[0].BaseCritMultiplier = 1f);
        [Test] public void Range_TierLevelZero() => AssertError(t => t.HeroClass[0].TierLevel = 0, "TierLevel");

        [Test] public void Range_SlotIndexNegative() => AssertError(t => t.DefaultTactic[0].SlotIndex = -1, "SlotIndex");
        [Test] public void Range_UtilityScoreNegative() => AssertError(t => t.DefaultTactic[0].UtilityScore = -0.1f, "UtilityScore");

        [Test]
        public void Range_DefaultTacticDuplicateSlot() => AssertError(t =>
        {
            DefaultTacticData d = t.DefaultTactic[0];
            t.DefaultTactic.Add(new DefaultTacticData
            {
                Id = 2, ClassId = d.ClassId, SlotIndex = d.SlotIndex, ConditionId = 1, ConditionTarget = "Enemy", ActionId = 1, UtilityScore = 1f,
            });
        }, "SlotIndex");

        [Test]
        public void Range_DefaultHeroRoleDuplicateClass() => AssertError(t =>
        {
            DefaultHeroRoleData d = t.DefaultHeroRole[0];
            t.DefaultHeroRole.Add(new DefaultHeroRoleData { Id = 2, ClassId = d.ClassId, Position = d.Position, Target = d.Target, Reaction = d.Reaction });
        }, "duplicates");

        [Test]
        public void Range_RefundParamAboveOne() => AssertError(t =>
        {
            t.LeaderTrait[0].EffectType = "SkillCastRefund";
            t.LeaderTrait[0].Param1 = 1.5f;
        }, "Param1");

        [Test]
        public void Range_CastRefundParam2Negative() => AssertError(t =>
        {
            t.LeaderTrait[0].EffectType = "SkillCastRefund";
            t.LeaderTrait[0].Param1 = 0.2f;
            t.LeaderTrait[0].Param2 = -0.1f;
        }, "Param2");

        [Test]
        public void Range_OtherEffectsParamUnchecked() => AssertClean(t =>
        {
            t.LeaderTrait[0].EffectType = "LeaderAuraTakenDown";
            t.LeaderTrait[0].Param1 = 400f;
        });

        // ── hero-roster §10.3 leader ranges (R3a) ─────────────────────────
        [TestCase("OpTacticAmplify", 0.9f, 0.5f, "Param1")]
        [TestCase("OpTacticAmplify", float.NaN, 0.5f, "Param1")]
        [TestCase("OpTacticAmplify", 1.5f, 1.1f, "Param2")]
        [TestCase("MarkHighestHp", -0.1f, 0f, "Param1")]
        [TestCase("ProjectileDamageUp", -0.1f, 0f, "Param1")]
        [TestCase("SkillDamageUp", -0.1f, 0f, "Param1")]
        [TestCase("LeaderTakenDown", 1.1f, 0f, "Param1")]
        [TestCase("RangedTakenDown", -0.1f, 0f, "Param1")]
        [TestCase("BloodScent", 0.96f, 0.5f, "Param1")]
        [TestCase("BloodScent", 0.1f, -0.1f, "Param2")]
        [TestCase("SamePersonalityHaste", 0.96f, 0f, "Param1")]
        [TestCase("SharedSkillCooldownDown", 0.96f, 0f, "Param1")]
        [TestCase("SlowEnemyRanged", 1.1f, 0f, "Param1")]
        [TestCase("HealShare", 1.1f, 0f, "Param1")]
        [TestCase("SacrificeHeal", 1.1f, 3f, "Param1")]
        [TestCase("SacrificeHeal", 0.05f, 0f, "Param2")]
        [TestCase("SacrificeHeal", 0.05f, 2.5f, "Param2")]
        public void Range_LeaderR3_OutOfRange(string effect, float p1, float p2, string column) => AssertError(t =>
        {
            t.LeaderTrait[0].EffectType = effect;
            t.LeaderTrait[0].Param1 = p1;
            t.LeaderTrait[0].Param2 = p2;
        }, "LeaderTraitTable: Id=1 " + column);

        [TestCase("OpTacticAmplify", 1f, 1f)]
        [TestCase("MarkHighestHp", 5f, 0f)]
        [TestCase("BloodScent", 0.95f, 0f)]
        [TestCase("SacrificeHeal", 1f, 1f)]
        public void Range_LeaderR3_EdgesPass(string effect, float p1, float p2) => AssertClean(t =>
        {
            t.LeaderTrait[0].EffectType = effect;
            t.LeaderTrait[0].Param1 = p1;
            t.LeaderTrait[0].Param2 = p2;
        });

        [Test] public void Range_SeasonGoldNegative() => AssertError(t => t.SeasonReward[0].GoldReward = -1, "GoldReward");
        [Test] public void Range_SeasonEssenceNegative() => AssertError(t => t.SeasonReward[0].EssenceReward = -1, "EssenceReward");
        [Test] public void Range_SeasonPremiumNegative() => AssertError(t => t.SeasonReward[0].PremiumCurrencyReward = -1, "PremiumCurrencyReward");

        // ── personality columns / tiers (hero-roster §12.2) ───────────────
        [Test] public void Personality_HpMulZero() => AssertError(t => t.PersonalityDominance[0].HpMul = 0f, "PersonalityDominanceTable: Id=1 HpMul");
        [Test] public void Personality_AttackMulNegative() => AssertError(t => t.PersonalityDominance[0].AttackMul = -1f, "PersonalityDominanceTable: Id=1 AttackMul");
        [Test] public void Personality_DefenseMulNaN() => AssertError(t => t.PersonalityDominance[0].DefenseMul = float.NaN, "PersonalityDominanceTable: Id=1 DefenseMul");
        [Test] public void Personality_SpeedMulInfinity() => AssertError(t => t.PersonalityDominance[0].SpeedMul = float.PositiveInfinity, "PersonalityDominanceTable: Id=1 SpeedMul");

        [TestCase("Nope")]
        [TestCase("None")]
        [TestCase("phalanx")]
        [TestCase("1")]
        [TestCase("")]
        public void Personality_UnknownTacticName(string name)
        {
            AssertError(t => t.PersonalityDominance[0].BoostTactics = new[] { name }, "PersonalityDominanceTable: Id=1 BoostTactics");
            AssertError(t => t.PersonalityDominance[0].ReducedTactics = new[] { name }, "PersonalityDominanceTable: Id=1 ReducedTactics");
        }

        [Test]
        public void Personality_SameTacticInBothColumns() => AssertError(t =>
        {
            t.PersonalityDominance[0].BoostTactics = new[] { "Phalanx" };
            t.PersonalityDominance[0].ReducedTactics = new[] { "Phalanx" };
        }, "is also in BoostTactics");

        [Test]
        public void Personality_MoveAndOpNamesPass() => AssertClean(t =>
        {
            t.PersonalityDominance[0].BoostTactics = new[] { "ForcedMarch", "LastStand" };
            t.PersonalityDominance[0].ReducedTactics = new string[0];
        });

        [Test]
        public void Personality_EmptyDescriptionIsWarn()
        {
            ImportedTables t = Baseline();
            t.PersonalityDominance[0].Description = "";
            Assert.IsFalse(Find(DataValidator.Validate(t), "Description is empty").IsError);
        }

        private static PersonalityTierData Tier(int id, int min, float boost = 1.5f, float reduce = 0.5f, float shift = 0.15f, string name = "t") =>
            new PersonalityTierData { Id = id, MinCount = min, Name = name, BoostMul = boost, ReduceMul = reduce, PreserveShift = shift };

        private static Action<ImportedTables> WithTiers(params PersonalityTierData[] rows) =>
            t => t.PersonalityTier = new List<PersonalityTierData>(rows);

        [Test] public void Tier_ValidRowsPass() => AssertClean(WithTiers(Tier(1, 1, 1f, 1f, 0f), Tier(2, 4, 1.5f, 0.01f, 0.4f)));
        [Test] public void Tier_NoRows() => AssertError(WithTiers(), "PersonalityTierTable: has no rows");
        [Test] public void Tier_FirstMinCountNotOne() => AssertError(WithTiers(Tier(1, 2)), "PersonalityTierTable: Id=1 MinCount");
        [Test] public void Tier_MinCountDescending() => AssertError(WithTiers(Tier(1, 1), Tier(2, 8), Tier(3, 4)), "PersonalityTierTable: Id=3 MinCount");
        [Test] public void Tier_MinCountDuplicate() => AssertError(WithTiers(Tier(1, 1), Tier(2, 1)), "PersonalityTierTable: Id=2 MinCount");
        [Test] public void Tier_BoostBelowOne() => AssertError(WithTiers(Tier(1, 1, boost: 0.99f)), "BoostMul");
        [Test] public void Tier_ReduceAboveOne() => AssertError(WithTiers(Tier(1, 1, reduce: 1.01f)), "ReduceMul");
        [Test] public void Tier_ReduceNegative() => AssertError(WithTiers(Tier(1, 1, reduce: -0.1f)), "ReduceMul");
        [Test] public void Tier_ReduceZero() => AssertError(WithTiers(Tier(1, 1, reduce: 0f)), "ReduceMul");
        [Test] public void Tier_ShiftAboveMax() => AssertError(WithTiers(Tier(1, 1, shift: 0.41f)), "PreserveShift");
        [Test] public void Tier_ShiftNegative() => AssertError(WithTiers(Tier(1, 1, shift: -0.01f)), "PreserveShift");

        [Test]
        public void Tier_EmptyNameIsWarn()
        {
            ImportedTables t = Baseline();
            WithTiers(Tier(1, 1, name: ""))(t);
            Assert.IsFalse(Find(DataValidator.Validate(t), "Name is empty").IsError);
        }

        // ── null tables (failed Phase 1) skip their rules ─────────────────
        [Test]
        public void NullReferenceTarget_SkipsRule()
        {
            ImportedTables t = Baseline();
            t.HeroClass = null;
            t.Character[0].ClassId = "Ghost";
            Assert.AreEqual(0, Errors(t).Count);
        }

        // ── §4.3 promotions (by Code) ─────────────────────────────────────
        private static DataIssue Find(List<DataIssue> issues, string fragment)
        {
            foreach (DataIssue i in issues)
            {
                if (i.Message.Contains(fragment)) return i;
            }
            Assert.Fail($"no issue containing '{fragment}' in: [{string.Join(" | ", issues.ConvertAll(e => e.Message))}]");
            return default;
        }

        private static ImportedTables WithRewards(string outcome, string mode = "AsyncPvP", string essenceKey = "", int essenceReward = 0)
        {
            ImportedTables t = Baseline();
            t.Constant = new List<ConstantData>();
            t.EssenceType = new List<EssenceTypeData> { new EssenceTypeData { Id = 1, Key = "Common" } };
            t.MatchReward = new List<MatchRewardData>
            {
                new MatchRewardData { Id = 1, PvPMode = mode, MatchOutcome = outcome, EssenceKey = essenceKey, EssenceReward = essenceReward },
            };
            return t;
        }

        [Test]
        public void Promoted_RewardMatchOutcome()
        {
            DataIssue i = Find(new List<DataIssue>(DataValidator.Validate(WithRewards("Won"))), "MatchOutcome 'Won'");
            Assert.IsTrue(i.IsError);
        }

        [Test]
        public void Promoted_RewardModeOutcomeDuplicate()
        {
            ImportedTables t = WithRewards("Win");
            t.MatchReward.Add(new MatchRewardData { Id = 2, PvPMode = "AsyncPvP", MatchOutcome = "Win" });
            Assert.IsTrue(Find(DataValidator.Validate(t), "duplicates an earlier").IsError);
        }

        [Test]
        public void Promoted_RewardEssenceKeyUnknownWithZeroReward()
        {
            ImportedTables t = WithRewards("Win", essenceKey: "Nope", essenceReward: 0);
            Assert.IsTrue(Find(DataValidator.Validate(t), "EssenceKey 'Nope'").IsError);
        }

        [Test]
        public void Promoted_SkillUnknownEnum()
        {
            ImportedTables t = Baseline();
            t.Skill = new List<SkillData>
            {
                new SkillData { Id = 1, BaseSkillId = 1, Cooldown = 5f, TargetSide = "Enemie", Delivery = "Instant", Tag1 = "Strike" },
            };
            Assert.IsTrue(Find(DataValidator.Validate(t), "unknown TargetSide 'Enemie'").IsError);
        }

        private static ImportedTables WithRecruit(string tagCategory = "Class", string poolTag = "Class_Warrior", string timeGrade = "SR")
        {
            ImportedTables t = Baseline();
            t.RecruitTag = new List<RecruitTagData> { new RecruitTagData { Id = 1, TagToken = "Class_Warrior", Category = tagCategory } };
            t.RecruitPool = new List<RecruitPoolData> { new RecruitPoolData { Id = 1, CharacterId = 1, Weight = 1, Tags = new[] { poolTag } } };
            t.RecruitTime = new List<RecruitTimeData> { new RecruitTimeData { Id = 1, Grade = timeGrade, DurationSeconds = 10, Weight = 1 } };
            return t;
        }

        [Test]
        public void Recruit_ValidFixtureHasNoErrors() => Assert.AreEqual(0, Errors(WithRecruit()).Count);

        [Test]
        public void Promoted_RecruitTagCategory() =>
            Assert.IsTrue(Find(DataValidator.Validate(WithRecruit(tagCategory: "Clas")), "Category 'Clas'").IsError);

        [Test]
        public void Promoted_RecruitPoolTagUnknown() =>
            Assert.IsTrue(Find(DataValidator.Validate(WithRecruit(poolTag: "Class_Ghost")), "tag 'Class_Ghost'").IsError);

        [Test]
        public void Promoted_RecruitTimeGrade() =>
            Assert.IsTrue(Find(DataValidator.Validate(WithRecruit(timeGrade: "SSS")), "Grade 'SSS'").IsError);

        [Test]
        public void Promoted_GradeParseReportedOnce()
        {
            ImportedTables t = Baseline();
            t.Character[0].Grade = "XX";
            t.GachaBanner = new List<GachaBannerData>();
            t.GachaBannerChar = new List<GachaBannerCharData>();
            int count = 0;
            foreach (DataIssue i in DataValidator.Validate(t))
            {
                if (i.Message.Contains("Grade 'XX'")) count++;
            }
            Assert.AreEqual(1, count);
        }

        [Test]
        public void SkillProjectileWithRange0_IsValid_NoWarn()
        {
            // hero-roster S9: Range 0 = the caster's AttackRange — the old Warn was removed.
            ImportedTables t = Baseline();
            t.Skill = new List<SkillData>
            {
                new SkillData { Id = 1, BaseSkillId = 1, Cooldown = 5f, Delivery = "Projectile", Range = 0f, Tag1 = "Shot" },
            };
            foreach (DataIssue i in DataValidator.Validate(t))
            {
                Assert.IsFalse(i.Message.Contains("Delivery=Projectile"), i.Message);
            }
        }

        [Test]
        public void KeptWarn_RecruitUnusedTag()
        {
            ImportedTables t = WithRecruit();
            t.RecruitTag.Add(new RecruitTagData { Id = 2, TagToken = "Pers_Unused", Category = "Personality" });
            Assert.IsFalse(Find(DataValidator.Validate(t), "used by no pool row").IsError);
        }

        [Test]
        public void KeptWarn_NegativeFullWipeBonus()
        {
            ImportedTables t = WithRewards("Win");
            t.Constant.Add(new ConstantData { Key = "Match_RankPoint_FullWipeBonus", IntValue = -1 });
            Assert.IsFalse(Find(DataValidator.Validate(t), "FullWipeBonus").IsError);
        }

        [Test]
        public void Promoted_NegativeProjectileSpeedStaysError()
        {
            ImportedTables t = Baseline();
            t.HeroClass[0].ProjectileSpeed = -5f;
            Assert.IsTrue(Find(DataValidator.Validate(t), "ProjectileSpeed").IsError);
        }

        // ── map-terrain constants (§2.2 / §8.1, ✅S1) ─────────────────────
        private static Action<ImportedTables> WithNav(float? cell, float? radius) => t =>
        {
            t.Constant = new List<ConstantData>();
            if (cell.HasValue) t.Constant.Add(new ConstantData { Key = "Combat_Nav_CellSize", FloatValue = cell.Value, StringValue = "" });
            if (radius.HasValue) t.Constant.Add(new ConstantData { Key = "Combat_Hero_Radius", FloatValue = radius.Value, StringValue = "" });
        };

        [Test]
        public void DataValidator_CellSizeBound()
        {
            AssertClean(WithNav(50f, 40f));                 // 50 ≤ 53.3 (the shipped values)
            AssertClean(WithNav(40f, 30f));                 // exactly R × 4/3 → allowed (≤)
            AssertClean(WithNav(null, null));               // both defaults (50 / 40)
            AssertError(WithNav(54f, 40f), "Combat_Nav_CellSize 54 must be <=");
            AssertError(WithNav(50f, 30f), "Combat_Nav_CellSize 50 must be <=");
            AssertError(WithNav(60f, null), "Combat_Hero_Radius 40 (default)"); // missing radius → default 40 → 60 > 53.3
            AssertError(WithNav(null, 30f), "Combat_Nav_CellSize 50 (default)"); // missing cell → default 50 > 40

            // A value already out of its own range reports only that error, not the bound (or the arena rule) as well.
            ImportedTables t = Baseline();
            WithNav(-1f, 40f)(t);
            List<DataIssue> errors = Errors(t);
            Assert.AreEqual(1, errors.Count, string.Join(" | ", errors.ConvertAll(e => e.Message)));
            StringAssert.Contains("must be > 0", errors[0].Message);

            // R = 0 is an Error (✅S1 supplement: range rule radius > 0).
            AssertError(WithNav(50f, 0f), "Key=Combat_Hero_Radius FloatValue '0' must be > 0");
        }

        private static Action<ImportedTables> WithArena(float? halfX, float? halfY, float? cell) => t =>
        {
            WithNav(cell, 40f)(t);
            if (halfX.HasValue) t.Constant.Add(new ConstantData { Key = "Combat_Arena_HalfX", FloatValue = halfX.Value, StringValue = "" });
            if (halfY.HasValue) t.Constant.Add(new ConstantData { Key = "Combat_Arena_HalfY", FloatValue = halfY.Value, StringValue = "" });
        };

        [Test]
        public void DataValidator_ArenaMultipleOfCellSize()
        {
            // map-terrain §2.2 / §8.1 (✅S2 supplement) — 2·Half must be a whole multiple of the cell size.
            AssertClean(WithArena(1100f, 700f, 50f));             // 2200 / 50 = 44, 1400 / 50 = 28 (shipped)
            AssertClean(WithArena(null, null, null));             // all defaults
            AssertClean(WithArena(1100f, 700f, 40f));             // 55 × 35
            AssertClean(WithArena(0f, -5f, 50f));                 // non-positive half → the sim's default (1100 / 700)

            AssertError(WithArena(1110f, 700f, 50f), "2 × Combat_Arena_HalfX (2220) must be a whole multiple");
            AssertError(WithArena(1100f, 710f, 50f), "2 × Combat_Arena_HalfY (1420) must be a whole multiple");
            AssertError(WithArena(1110f, null, null), "Combat_Nav_CellSize 50 (default)");   // missing cell → default 50
            AssertError(WithArena(null, null, 30f), "2 × Combat_Arena_HalfX (2200)");         // 73.33 cells
            AssertError(WithArena(null, null, 30f), "2 × Combat_Arena_HalfY (1400)");         // 46.67 cells

            // Runtime arithmetic, no tolerance (MED-3): ratios a hair off a whole number are Errors.
            AssertError(WithArena(1100.00025f, 700f, 50f), "2 × Combat_Arena_HalfX");         // 2200.0005 / 50 ≈ 44.00001
            AssertError(WithArena(1099.99975f, 700f, 50f), "2 × Combat_Arena_HalfX");         // ≈ 43.99999
            AssertError(WithArena(1100f, 700.0001f, 50f), "2 × Combat_Arena_HalfY");          // ≈ 28.000004
            AssertError(WithArena(1100f, 700f, 50.00001f), "2 × Combat_Arena_HalfX");         // cell a hair off
            Assert.IsTrue(FantasyManager.Combat.NavGrid.IsWholeCellMultiple(1100f, 50f));
            Assert.IsFalse(FantasyManager.Combat.NavGrid.IsWholeCellMultiple(1100.00025f, 50f));
        }

        // ── helpers shared with CsvImportAtomicTests ──────────────────────
        internal static string NewTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "fm-dv-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>Copies every real *.csv into &lt;tmp&gt;/data and returns that folder.</summary>
        internal static string CopyRealCsvs(string tmp)
        {
            string src = Path.Combine(Application.dataPath, "_Project", "Data");
            string dst = Path.Combine(tmp, "data");
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src, "*.csv"))
            {
                if (string.Equals(Path.GetExtension(f), ".csv", StringComparison.OrdinalIgnoreCase))
                    File.Copy(f, Path.Combine(dst, Path.GetFileName(f)));
            }
            return dst;
        }
    }
}
