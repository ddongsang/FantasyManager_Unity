using System.Collections.Generic;
using System.Text;
using FantasyManager.Core;
using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// rewards-season spec §5.5 — shared RewardDataValidator (Data layer): one test per rule, the
    /// ConstantTable-rows form used by the importer, plus the shipped-data gate (real bundled JSON
    /// must have zero errors).
    /// </summary>
    public class RewardDataValidatorTests
    {
        private static readonly List<EssenceTypeData> Essences = new()
        {
            new EssenceTypeData { Id = 1, Key = "General", DisplayName = "혈통 에센스" },
        };

        private static MatchRewardData Row(int id, string mode, string outcome, int gold = 10, string key = "General", int essence = 1) =>
            new MatchRewardData { Id = id, PvPMode = mode, MatchOutcome = outcome, GoldReward = gold, EssenceKey = key, EssenceReward = essence };

        private static List<MatchRewardData> GoodRows() => new()
        {
            Row(1, "SyncPvP", "Win"), Row(2, "SyncPvP", "Lose"), Row(3, "SyncPvP", "Draw"),
            Row(4, "AsyncPvP", "Win"), Row(5, "AsyncPvP", "Lose"), Row(6, "AsyncPvP", "Draw"),
        };

        // Valid baseline = the shipped constants.
        private static List<DataIssue> Run(List<MatchRewardData> rows = null, int min = 1, int max = 10, int bonus = 2,
            int start = 1000, int weeks = 4, List<EssenceTypeData> essences = null) =>
            RewardDataValidator.Validate(rows ?? GoodRows(), essences ?? Essences, min, max, bonus, start, weeks);

        private static bool Has(List<DataIssue> issues, bool isError, string fragment)
        {
            foreach (DataIssue i in issues)
            {
                if (i.IsError == isError && i.Message.Contains(fragment)) return true;
            }
            return false;
        }

        private static string Dump(List<DataIssue> issues)
        {
            var sb = new StringBuilder();
            foreach (DataIssue i in issues) sb.Append(i.IsError ? "[E] " : "[W] ").AppendLine(i.Message);
            return sb.ToString();
        }

        [Test]
        public void ValidData_HasNoIssues()
        {
            List<DataIssue> issues = Run();
            Assert.IsEmpty(issues, Dump(issues));
        }

        [Test]
        public void MissingAsyncPvPRow_IsError_PerOutcome()
        {
            List<MatchRewardData> rows = GoodRows();
            rows.RemoveAt(5); // AsyncPvP Draw
            List<DataIssue> issues = Run(rows);
            Assert.IsTrue(Has(issues, true, "AsyncPvP × Draw"), Dump(issues));
            Assert.IsFalse(Has(issues, true, "AsyncPvP × Win"), Dump(issues));

            List<DataIssue> none = Run(new List<MatchRewardData>());
            Assert.AreEqual(3, GachaDataValidator.CountErrors(none), Dump(none));
        }

        [Test]
        public void MissingSyncPvPRow_IsFine_InV1()
        {
            List<MatchRewardData> rows = GoodRows();
            rows.RemoveRange(0, 3);
            Assert.IsEmpty(Run(rows));
        }

        [Test]
        public void NegativeAmounts_AreErrors()
        {
            List<MatchRewardData> rows = GoodRows();
            rows[3].GoldReward = -1;
            rows[4].EssenceReward = -2;
            List<DataIssue> issues = Run(rows);
            Assert.IsTrue(Has(issues, true, "GoldReward=-1"), Dump(issues));
            Assert.IsTrue(Has(issues, true, "EssenceReward=-2"), Dump(issues));
        }

        [Test]
        public void EssenceKey_UnknownOrEmpty_WithPositiveReward_IsError()
        {
            List<MatchRewardData> rows = GoodRows();
            rows[3].EssenceKey = "Ice";
            rows[4].EssenceKey = "";
            rows[5].EssenceKey = "general"; // keys are case-sensitive
            List<DataIssue> issues = Run(rows);
            Assert.IsTrue(Has(issues, true, "EssenceKey 'Ice'"), Dump(issues));
            Assert.IsTrue(Has(issues, true, "EssenceKey ''"), Dump(issues));
            Assert.IsTrue(Has(issues, true, "EssenceKey 'general'"), Dump(issues));
        }

        [Test]
        public void EssenceKey_UnknownWithZeroReward_IsWarning_EmptyWithZeroIsFine()
        {
            List<MatchRewardData> rows = GoodRows();
            rows[3].EssenceKey = "Ice";
            rows[3].EssenceReward = 0;
            rows[4].EssenceKey = null;
            rows[4].EssenceReward = 0;
            List<DataIssue> issues = Run(rows);
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
            Assert.IsTrue(Has(issues, false, "EssenceKey 'Ice'"), Dump(issues));
            Assert.AreEqual(1, issues.Count, Dump(issues));
        }

        [Test]
        public void EssenceTable_Empty_MakesEveryPositiveEssenceRowAnError()
        {
            List<DataIssue> issues = Run(essences: new List<EssenceTypeData>());
            Assert.AreEqual(6, GachaDataValidator.CountErrors(issues), Dump(issues));
        }

        [Test]
        public void UnknownOutcome_And_DuplicatePair_AreWarnings()
        {
            List<MatchRewardData> rows = GoodRows();
            rows.Add(Row(7, "AsyncPvP", "Victory"));
            rows.Add(Row(8, "AsyncPvP", "Win"));
            List<DataIssue> issues = Run(rows);
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
            Assert.IsTrue(Has(issues, false, "'Victory' is not Win/Lose/Draw"), Dump(issues));
            Assert.IsTrue(Has(issues, false, "Id=8 (AsyncPvP/Win) duplicates"), Dump(issues));
        }

        [Test]
        public void MinGreaterThanMax_IsError_EqualIsFine()
        {
            Assert.IsTrue(Has(Run(min: 11, max: 10), true, "Match_RankPoint_Min=11 > Match_RankPoint_Max=10"));
            Assert.IsEmpty(Run(min: 10, max: 10));
        }

        [Test]
        public void MaxBelowOne_IsError()
        {
            List<DataIssue> zero = Run(min: 1, max: 0);
            Assert.IsTrue(Has(zero, true, "Match_RankPoint_Max=0 must be >= 1"), Dump(zero));
            Assert.IsTrue(Has(Run(min: 1, max: -3), true, "Match_RankPoint_Max=-3 must be >= 1"));
            Assert.IsEmpty(Run(min: 1, max: 1), "Max 1 is the smallest valid value");
        }

        [Test]
        public void MinBelowOne_IsWarningOnly()
        {
            List<DataIssue> issues = Run(min: 0);
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
            Assert.IsTrue(Has(issues, false, "Match_RankPoint_Min=0 is below 1"), Dump(issues));
        }

        [Test]
        public void NonPositiveSeasonLength_IsError()
        {
            Assert.IsTrue(Has(Run(weeks: 0), true, "Season_Length_Weeks=0"));
            Assert.IsTrue(Has(Run(weeks: -1), true, "Season_Length_Weeks=-1"));
        }

        [Test]
        public void NegativeMinBonusOrStart_AreWarnings()
        {
            List<DataIssue> issues = Run(min: -1, bonus: -2, start: -5);
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
            Assert.IsTrue(Has(issues, false, "Match_RankPoint_Min=-1"), Dump(issues));
            Assert.IsTrue(Has(issues, false, "Match_RankPoint_FullWipeBonus=-2"), Dump(issues));
            Assert.IsTrue(Has(issues, false, "Match_RankPoint_StartingValue=-5"), Dump(issues));
        }

        [Test]
        public void ConstantRowsForm_ReadsKeys_AndFallsBackToRuntimeDefaultsForMissingOnes()
        {
            Assert.IsEmpty(RewardDataValidator.Validate(GoodRows(), new List<ConstantData>(), Essences));

            var constants = new List<ConstantData>
            {
                new ConstantData { Key = "Match_RankPoint_Min", IntValue = 20 },
                new ConstantData { Key = "Season_Length_Weeks", IntValue = 0 },
            };
            List<DataIssue> issues = RewardDataValidator.Validate(GoodRows(), constants, Essences);
            Assert.IsTrue(Has(issues, true, "Match_RankPoint_Min=20 > Match_RankPoint_Max=10"), Dump(issues));
            Assert.IsTrue(Has(issues, true, "Season_Length_Weeks=0"), Dump(issues));
        }

        // ── Shipped-data gate ("verify before service") ──────────────────

        [Test]
        public void ShippedRewardData_HasZeroErrors()
        {
            var data = new BundledJsonProvider(); // real StreamingAssets/GameData (run the CSV→JSON import first)
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");

            IReadOnlyList<MatchRewardData> rewards = data.GetRows<MatchRewardData>();
            Assert.IsNotEmpty(rewards, "no shipped match rewards");

            List<DataIssue> issues = RewardDataValidator.Validate(rewards, data.GetRows<ConstantData>(), data.GetRows<EssenceTypeData>());

            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }

        [Test]
        public void ShippedRewardData_AsyncPvPRows_CarryAnEssenceKey()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            foreach (string outcome in new[] { "Win", "Lose", "Draw" })
            {
                MatchRewardData row = data.GetMatchReward(RewardDataValidator.V1PvPMode, outcome);
                Assert.IsNotNull(row, outcome);
                Assert.IsFalse(string.IsNullOrEmpty(row.EssenceKey), $"{outcome}: EssenceKey missing (re-run the CSV→JSON import)");
            }
        }
    }
}
