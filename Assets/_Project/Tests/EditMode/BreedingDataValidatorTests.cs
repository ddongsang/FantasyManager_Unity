using System.Collections.Generic;
using System.Text;
using FantasyManager.Core;
using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// acquisition spec §8.5 — shared BreedingDataValidator (Data layer): one test per rule, the ConstantTable-rows
    /// form used by the importer, plus the shipped-data gate (real bundled JSON must have zero errors).
    /// </summary>
    public class BreedingDataValidatorTests
    {
        private static readonly List<EssenceTypeData> Essences = new()
        {
            new EssenceTypeData { Id = 1, Key = "General", DisplayName = "혈통 에센스" },
        };

        // Valid baseline = the shipped values.
        private static List<DataIssue> Run(string essenceType = "General", int gold = 1000, int essence = 3,
            int t1 = 3600, int t2 = 7200, int t3 = 14400, int cooldown = 28800, int slots = 3, int gemPerHour = 10,
            List<EssenceTypeData> essences = null) =>
            BreedingDataValidator.Validate(essenceType, gold, essence, t1, t2, t3, cooldown, slots, gemPerHour, essences ?? Essences);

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
        public void EssenceTypeNotInTable_IsError()
        {
            Assert.IsTrue(Has(Run(essenceType: "Rare"), true, "Breeding_Essence_Type 'Rare'"));
            Assert.IsTrue(Has(Run(essenceType: ""), true, "Breeding_Essence_Type"));
            Assert.IsTrue(Has(Run(essences: new List<EssenceTypeData>()), true, "Breeding_Essence_Type 'General'"), "empty table");
            Assert.IsTrue(Has(Run(essenceType: "general"), true, "Breeding_Essence_Type"), "keys are case-sensitive");
        }

        [Test]
        public void NonPositiveGenerationTime_IsError_PerGeneration()
        {
            Assert.IsTrue(Has(Run(t1: 0), true, "Breeding_Time_1G_Seconds=0"));
            Assert.IsTrue(Has(Run(t2: -1), true, "Breeding_Time_2G_Seconds=-1"));
            Assert.IsTrue(Has(Run(t3: 0), true, "Breeding_Time_3G_Seconds=0"));

            List<DataIssue> onlyOne = Run(t2: 0);
            Assert.IsFalse(Has(onlyOne, true, "1G"), Dump(onlyOne));
            Assert.IsFalse(Has(onlyOne, true, "3G"), Dump(onlyOne));
        }

        [Test]
        public void NegativeCooldown_IsError_ZeroIsFine()
        {
            Assert.IsTrue(Has(Run(cooldown: -1), true, "Breeding_Cooldown_Seconds=-1"));
            Assert.IsEmpty(Run(cooldown: 0));
        }

        [Test]
        public void NonPositiveSlotCount_IsError()
        {
            Assert.IsTrue(Has(Run(slots: 0), true, "Breeding_Slot_Count=0"));
            Assert.IsTrue(Has(Run(slots: -2), true, "Breeding_Slot_Count=-2"));
        }

        [Test]
        public void NegativeCosts_AreWarningsOnly()
        {
            List<DataIssue> gold = Run(gold: -1);
            Assert.IsTrue(Has(gold, false, "Breeding_Gold_Cost=-1"), Dump(gold));
            Assert.AreEqual(0, GachaDataValidator.CountErrors(gold));

            List<DataIssue> essence = Run(essence: -5);
            Assert.IsTrue(Has(essence, false, "Breeding_Essence_Cost=-5"), Dump(essence));
            Assert.AreEqual(0, GachaDataValidator.CountErrors(essence));

            Assert.IsEmpty(Run(gold: 0, essence: 0), "free breeding is allowed without any issue");
        }

        [Test]
        public void NonPositiveSpeedUpPrice_IsWarning()
        {
            List<DataIssue> issues = Run(gemPerHour: 0);
            Assert.IsTrue(Has(issues, false, "Breeding_SpeedUp_Gem_Per_Hour=0"), Dump(issues));
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues));
        }

        [Test]
        public void ConstantRowsForm_ReadsKeys_AndFallsBackToRuntimeDefaultsForMissingOnes()
        {
            // Empty table → every constant falls back to the runtime default → valid with the shipped essence row.
            Assert.IsEmpty(BreedingDataValidator.Validate(new List<ConstantData>(), Essences));

            var constants = new List<ConstantData>
            {
                new ConstantData { Key = "Breeding_Essence_Type", StringValue = "Rare" },
                new ConstantData { Key = "Breeding_Time_2G_Seconds", IntValue = 0 },
            };
            List<DataIssue> issues = BreedingDataValidator.Validate(constants, Essences);
            Assert.IsTrue(Has(issues, true, "Breeding_Essence_Type 'Rare'"), Dump(issues));
            Assert.IsTrue(Has(issues, true, "Breeding_Time_2G_Seconds=0"), Dump(issues));
            Assert.IsFalse(Has(issues, true, "1G"), Dump(issues));
        }

        [Test]
        public void ConstantRowsForm_EmptyEssenceTypeString_UsesTheDefaultKey()
        {
            var constants = new List<ConstantData> { new ConstantData { Key = "Breeding_Essence_Type", StringValue = "" } };

            Assert.IsEmpty(BreedingDataValidator.Validate(constants, Essences), "mirrors AcquisitionTuning: empty → General");
        }

        // ── Shipped-data gate ("verify before service") ──────────────────

        [Test]
        public void ShippedBreedingData_HasZeroErrors()
        {
            var data = new BundledJsonProvider(); // real StreamingAssets/GameData (run the CSV→JSON import first)
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");

            IReadOnlyList<ConstantData> constants = data.GetRows<ConstantData>();
            Assert.IsNotEmpty(constants, "no shipped constants");

            List<DataIssue> issues = BreedingDataValidator.Validate(constants, data.GetRows<EssenceTypeData>());

            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }
    }
}
