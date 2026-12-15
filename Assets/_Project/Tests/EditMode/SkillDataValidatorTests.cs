using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Editor;
using NUnit.Framework;
using UnityEngine;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// skills spec §2.2 / §14.2 "데이터 검증" — SkillDataValidator (via CsvTableValidator.ValidateSkills, the
    /// importer entry point): the shipped rows are clean, each Error and Warn rule fires, the Data-side enum
    /// name lists match the Combat enums, plus the shipped-data gate on the real StreamingAssets JSON.
    /// </summary>
    public class SkillDataValidatorTests
    {
        private static SkillBasicAlleleData[] Alleles() =>
            Enumerable.Range(1, 7).Select(i => new SkillBasicAlleleData { Id = i, AlleleName = "A" + i, Dominance = "Dominant" }).ToArray();

        private static HeroClassData[] Classes() => new[]
        {
            new HeroClassData { Id = 1, ClassId = "Warrior", ClassSkillId = 201 },
            new HeroClassData { Id = 2, ClassId = "Rogue", ClassSkillId = 204 },
            new HeroClassData { Id = 3, ClassId = "Archer", ClassSkillId = 202 },
            new HeroClassData { Id = 4, ClassId = "Mage", ClassSkillId = 203 },
            new HeroClassData { Id = 5, ClassId = "Healer", ClassSkillId = 205 },
        };

        private static List<DataIssue> Validate(IReadOnlyList<SkillData> rows, IReadOnlyList<HeroClassData> classes = null) =>
            CsvTableValidator.ValidateSkills(rows, Alleles(), classes ?? Classes());

        private static string Dump(List<DataIssue> issues) => string.Join("\n", issues.Select(i => (i.IsError ? "E " : "W ") + i.Message));

        private static List<SkillData> Shipped() => ShippedRows().ToList();

        private static SkillData Copy(SkillData r) => UnityEngine.JsonUtility.FromJson<SkillData>(UnityEngine.JsonUtility.ToJson(r));

        [Test]
        public void ShippedRows_NoIssues()
        {
            List<DataIssue> issues = Validate(Shipped());
            Assert.IsEmpty(issues, Dump(issues));
        }

        // ── Errors ──

        [Test]
        public void Error_DuplicateId()
        {
            List<SkillData> rows = Shipped();
            rows.Add(Copy(rows[0]));
            List<DataIssue> issues = Validate(rows);
            Assert.IsTrue(issues.Any(i => i.IsError && i.Message.Contains("duplicate Id=1")), Dump(issues));
        }

        [Test]
        public void Error_BaseSkillIdMissing()
        {
            List<SkillData> rows = Shipped();
            rows.Add(Row(150, "x", 50, "Enemy", "Instant", 0, 0, 0, "Target", 5, "TargetInRange", 0,
                "Damage", "Target", 1, 0, "", 1, "None", "Target", 0, 0, "", 1));
            List<DataIssue> issues = Validate(rows);
            Assert.IsTrue(issues.Any(i => i.IsError && i.Message.Contains("BaseSkillId=50 does not exist")), Dump(issues));
        }

        [Test]
        public void Error_EnhancedIdNotBasePlus100_AndEnhancedClassSkill()
        {
            List<SkillData> rows = Shipped();
            rows.Add(Row(150, "x", 1, "Enemy", "Instant", 0, 0, 0, "Target", 5, "TargetInRange", 0,
                "Damage", "Target", 1, 0, "", 1, "None", "Target", 0, 0, "", 1));
            rows.Add(Row(301, "y", 201, "Self", "Instant", 0, 0, 200, "Caster", 9, "EnemiesInRadius", 2,
                "Damage", "Target", 1, 0, "", 1, "None", "Target", 0, 0, "", 1));
            List<DataIssue> issues = Validate(rows);
            Assert.IsTrue(issues.Any(i => i.IsError && i.Message.Contains("Id=150") && i.Message.Contains("mutation rule")), Dump(issues));
            Assert.IsTrue(issues.Any(i => i.IsError && i.Message.Contains("Id=301") && i.Message.Contains("not a genetic skill")), Dump(issues));
            Assert.IsFalse(issues.Any(i => i.Message.Contains("Id=301") && i.Message.Contains("mutation rule")), "301 = 201 + 100 is fine for that rule");
        }

        [Test]
        public void Error_CooldownNotPositive()
        {
            List<SkillData> rows = Shipped();
            rows[0].Cooldown = 0f;
            List<DataIssue> issues = Validate(rows);
            Assert.IsTrue(issues.Any(i => i.IsError && i.Message.Contains("Id=1 Cooldown=0")), Dump(issues));
        }

        // ── Warnings ──

        [Test]
        public void Warn_UnknownEnum_NegativeRadius_BonusOnNonDamage_AndProjectileRange0IsValid()
        {
            List<SkillData> rows = Shipped();
            rows[0].TargetSide = "Enemi";
            rows[1].Range = 0f;               // 2 = Projectile; Range 0 = caster AttackRange, valid (hero-roster S9)
            rows[2].Radius = -1f;
            rows[3].E1_BonusHpBelow = 50f;    // 4 = Shield
            List<DataIssue> issues = Validate(rows);

            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
            Assert.IsTrue(issues.Any(i => i.Message.Contains("unknown TargetSide 'Enemi'")), Dump(issues));
            Assert.IsFalse(issues.Any(i => i.Message.Contains("Id=2 ") && i.Message.Contains("Projectile")), Dump(issues));
            Assert.IsTrue(issues.Any(i => i.Message.Contains("Id=3 Radius=-1")), Dump(issues));
            Assert.IsTrue(issues.Any(i => i.Message.Contains("Id=4 E1_BonusHpBelow")), Dump(issues));
        }

        [Test]
        public void Warn_MissingAlleleRow_MissingEnhanced()
        {
            List<SkillData> rows = Shipped();
            rows.RemoveAll(r => r.Id == 7 || r.Id == 107 || r.Id == 103); // 107 too, else its BaseSkillId=7 is an Error
            List<DataIssue> issues = Validate(rows);

            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
            Assert.IsTrue(issues.Any(i => !i.IsError && i.Message.Contains("allele Id=7")), Dump(issues));
            Assert.IsTrue(issues.Any(i => !i.IsError && i.Message.Contains("Id=3 has no enhanced row")), Dump(issues));
        }

        [Test]
        public void Warn_ClassSkillMissingOrOutOfRange()
        {
            var classes = new[]
            {
                new HeroClassData { Id = 1, ClassId = "Warrior", ClassSkillId = 299 },
                new HeroClassData { Id = 2, ClassId = "Rogue", ClassSkillId = 6 },
                new HeroClassData { Id = 3, ClassId = "Archer", ClassSkillId = 0 }, // none — fine
            };
            List<DataIssue> issues = Validate(Shipped(), classes);

            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
            Assert.IsTrue(issues.Any(i => i.Message.Contains("Warrior ClassSkillId=299 not found")), Dump(issues));
            Assert.IsTrue(issues.Any(i => i.Message.Contains("Rogue ClassSkillId=6 is below")), Dump(issues));
            Assert.IsFalse(issues.Any(i => i.Message.Contains("Archer")));
        }

        [Test]
        public void NullCrossTables_AreSkipped()
        {
            Assert.IsEmpty(CsvTableValidator.ValidateSkills(Shipped(), null, null));
            Assert.IsEmpty(CsvTableValidator.ValidateSkills(null, null, null));
        }

        // ── Enum name lists mirror Combat (Data cannot reference Combat) ──

        [Test]
        public void EnumNameLists_MatchCombatEnums()
        {
            CollectionAssert.AreEqual(Enum.GetNames(typeof(SkillTargetSide)), SkillDataValidator.TargetSideNames);
            CollectionAssert.AreEqual(Enum.GetNames(typeof(SkillDelivery)), SkillDataValidator.DeliveryNames);
            CollectionAssert.AreEqual(Enum.GetNames(typeof(RadiusCenter)), SkillDataValidator.RadiusCenterNames);
            CollectionAssert.AreEqual(Enum.GetNames(typeof(SkillAutoRule)), SkillDataValidator.AutoRuleNames);
            CollectionAssert.AreEqual(Enum.GetNames(typeof(SkillEffectType)), SkillDataValidator.EffectTypeNames);
            CollectionAssert.AreEqual(Enum.GetNames(typeof(EffectScope)), SkillDataValidator.EffectScopeNames);
            CollectionAssert.AreEqual(Enum.GetNames(typeof(StatKind)), SkillDataValidator.StatNames);
            CollectionAssert.AreEqual(Enum.GetNames(typeof(SkillMoveKind)), SkillDataValidator.MoveKindNames);
            CollectionAssert.AreEqual(Enum.GetNames(typeof(SkillTag)), SkillDataValidator.SkillTagNames);
        }

        // ── Tags (hero-roster §10.2.1) — all Errors ──

        private static bool HasError(List<DataIssue> issues, int id, string fragment) =>
            issues.Any(i => i.IsError && i.Message.Contains($"Id={id} ") && i.Message.Contains(fragment));

        [Test]
        public void Error_Tag_UnknownName_CaseSensitive_AndNoneWord()
        {
            List<SkillData> rows = Shipped();
            rows.First(r => r.Id == 1).Tag1 = "Strik";
            rows.First(r => r.Id == 2).Tag1 = "fire";
            rows.First(r => r.Id == 3).Tag2 = "None";

            List<DataIssue> issues = Validate(rows);

            Assert.IsTrue(HasError(issues, 1, "unknown Tag1 'Strik'"), Dump(issues));
            Assert.IsTrue(HasError(issues, 2, "unknown Tag1 'fire'"), Dump(issues));
            Assert.IsTrue(HasError(issues, 3, "unknown Tag2 'None'"), Dump(issues));
        }

        [Test]
        public void Error_Tag_SecondWithoutFirst_AndDuplicate()
        {
            List<SkillData> rows = Shipped();
            SkillData only2 = rows.First(r => r.Id == 1);
            only2.Tag1 = "";
            only2.Tag2 = "Strike";
            rows.First(r => r.Id == 2).Tag2 = "Fire";

            List<DataIssue> issues = Validate(rows);

            Assert.IsTrue(HasError(issues, 1, "without Tag1"), Dump(issues));
            Assert.IsTrue(HasError(issues, 2, "are the same"), Dump(issues));
        }

        [Test]
        public void Error_Tag_EnhancedDiffersFromOriginal_OrderIgnored()
        {
            List<SkillData> rows = Shipped();
            rows.First(r => r.Id == 101).Tag1 = "Fire";
            SkillData swapped = rows.First(r => r.Id == 106);
            swapped.Tag1 = "Poison";
            swapped.Tag2 = "Strike";
            rows.First(r => r.Id == 108).Tag2 = ""; // a missing tag is a difference too

            List<DataIssue> issues = Validate(rows);

            Assert.IsTrue(HasError(issues, 101, "differ from its original Id=1"), Dump(issues));
            Assert.IsTrue(HasError(issues, 108, "differ from its original Id=8"), Dump(issues));
            Assert.IsFalse(issues.Any(i => i.Message.Contains("Id=106 ")), "same set, other order\n" + Dump(issues));
        }

        [Test]
        public void Error_Tag_GeneticBaseWithoutTag_ClassSkillExempt()
        {
            List<SkillData> rows = Shipped();
            SkillData bare = rows.First(r => r.Id == 1);
            bare.Tag1 = "";
            rows.First(r => r.Id == 101).Tag1 = ""; // keep the enhanced row equal to its original

            List<DataIssue> issues = Validate(rows);

            Assert.IsTrue(HasError(issues, 1, "has no tag"), Dump(issues));
            Assert.AreEqual(1, issues.Count(i => i.IsError), "class rows 201~205 and enhanced rows need none\n" + Dump(issues));
        }

        // ── Shipped-data gate ("verify before service") ──────────────────

        [Test]
        public void ShippedSkillData_IsTheReimportedTable_WithZeroErrors()
        {
            var data = new BundledJsonProvider(); // real StreamingAssets/GameData (run the CSV→JSON import first)
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");

            // MED-3: an absent/stale SkillTable.json must FAIL here (the graceful load would otherwise hide it).
            IReadOnlyList<SkillData> rows = data.GetRows<SkillData>();
            Assert.AreEqual(43, rows.Count, "SkillTable.json missing or stale — run the CSV→JSON import");
            SkillData[] expected = ShippedRows();
            for (int i = 0; i < expected.Length; i++) AssertSameRow(expected[i], rows[i]);

            IReadOnlyList<HeroClassData> classes = data.GetRows<HeroClassData>();
            foreach (HeroClassData c in classes)
            {
                Assert.GreaterOrEqual(c.ClassSkillId, 201, $"{c.ClassId}: HeroClassTable.json without ClassSkillId — reimport");
            }

            List<DataIssue> issues = SkillDataValidator.Validate(rows, data.GetRows<SkillBasicAlleleData>(), classes);
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }

        // MED-3: the CSV source and SkillTestSupport.ShippedRows() (used by the catalog/golden tests) must agree
        // field by field, so the tests exercise the data that actually ships.
        [Test]
        public void SkillTableCsv_MatchesShippedRowsFixture()
        {
            string path = Path.Combine(Application.dataPath, "_Project", "Data", "SkillTable.csv");
            List<string[]> table = CsvParser.Parse(File.ReadAllText(path));
            Assert.Greater(table.Count, 1, "SkillTable.csv has no rows");

            var idx = new Dictionary<string, int>();
            for (int i = 0; i < table[0].Length; i++) idx[table[0][i]] = i;

            var actual = new List<SkillData>();
            for (int r = 1; r < table.Count; r++) actual.Add(FromCsv(table[r], idx));

            SkillData[] expected = ShippedRows();
            Assert.AreEqual(expected.Length, actual.Count);
            for (int i = 0; i < expected.Length; i++) AssertSameRow(expected[i], actual[i]);

            // Descriptions (the fixture doesn't carry them): enhanced = original + " (강화)" (§2.1/§12.2).
            foreach (SkillData row in actual)
            {
                Assert.IsNotEmpty(row.Description, $"Id={row.Id}");
                if (row.Id == row.BaseSkillId) continue;
                SkillData baseRow = actual.Find(b => b.Id == row.BaseSkillId);
                Assert.AreEqual(baseRow.Description + " (강화)", row.Description, $"Id={row.Id}");
                Assert.AreEqual(baseRow.DisplayName + "+", row.DisplayName, $"Id={row.Id}");
            }
        }

        private static SkillData FromCsv(string[] row, Dictionary<string, int> idx)
        {
            string S(string col) => row[idx[col]];
            int I(string col) => int.Parse(S(col), CultureInfo.InvariantCulture);
            float F(string col) => float.Parse(S(col), NumberStyles.Float, CultureInfo.InvariantCulture);

            return new SkillData
            {
                Id = I("---"), DisplayName = S("DisplayName"), Description = S("Description"), BaseSkillId = I("BaseSkillId"),
                TargetSide = S("TargetSide"), Delivery = S("Delivery"), Range = F("Range"), ProjectileSpeed = F("ProjectileSpeed"),
                Radius = F("Radius"), RadiusCenter = S("RadiusCenter"), Cooldown = F("Cooldown"), AutoRule = S("AutoRule"),
                AutoParam = F("AutoParam"),
                E1_Type = S("E1_Type"), E1_Scope = S("E1_Scope"), E1_Power = F("E1_Power"), E1_Duration = F("E1_Duration"),
                E1_Stat = S("E1_Stat"), E1_Mul = F("E1_Mul"),
                E2_Type = S("E2_Type"), E2_Scope = S("E2_Scope"), E2_Power = F("E2_Power"), E2_Duration = F("E2_Duration"),
                E2_Stat = S("E2_Stat"), E2_Mul = F("E2_Mul"),
                E1_BonusHpBelow = F("E1_BonusHpBelow"), E1_BonusPower = F("E1_BonusPower"),
                E2_BonusHpBelow = F("E2_BonusHpBelow"), E2_BonusPower = F("E2_BonusPower"),
                MoveKind = S("MoveKind"), MoveDistance = F("MoveDistance"), MoveSeconds = F("MoveSeconds"),
                Tag1 = S("Tag1"), Tag2 = S("Tag2"),
            };
        }

        // Every column except Description (the fixture uses the name there).
        private static void AssertSameRow(SkillData e, SkillData a)
        {
            string at = $"Id={e.Id}";
            Assert.AreEqual(e.Id, a.Id, at);
            Assert.AreEqual(e.DisplayName, a.DisplayName, at);
            Assert.AreEqual(e.BaseSkillId, a.BaseSkillId, at);
            Assert.AreEqual(e.TargetSide, a.TargetSide, at);
            Assert.AreEqual(e.Delivery, a.Delivery, at);
            Assert.AreEqual(e.Range, a.Range, at);
            Assert.AreEqual(e.ProjectileSpeed, a.ProjectileSpeed, at);
            Assert.AreEqual(e.Radius, a.Radius, at);
            Assert.AreEqual(e.RadiusCenter, a.RadiusCenter, at);
            Assert.AreEqual(e.Cooldown, a.Cooldown, at);
            Assert.AreEqual(e.AutoRule, a.AutoRule, at);
            Assert.AreEqual(e.AutoParam, a.AutoParam, at);
            Assert.AreEqual(e.E1_Type, a.E1_Type, at);
            Assert.AreEqual(e.E1_Scope, a.E1_Scope, at);
            Assert.AreEqual(e.E1_Power, a.E1_Power, at);
            Assert.AreEqual(e.E1_Duration, a.E1_Duration, at);
            Assert.AreEqual(e.E1_Stat ?? "", a.E1_Stat ?? "", at);
            Assert.AreEqual(e.E1_Mul, a.E1_Mul, at);
            Assert.AreEqual(e.E2_Type, a.E2_Type, at);
            Assert.AreEqual(e.E2_Scope, a.E2_Scope, at);
            Assert.AreEqual(e.E2_Power, a.E2_Power, at);
            Assert.AreEqual(e.E2_Duration, a.E2_Duration, at);
            Assert.AreEqual(e.E2_Stat ?? "", a.E2_Stat ?? "", at);
            Assert.AreEqual(e.E2_Mul, a.E2_Mul, at);
            Assert.AreEqual(e.E1_BonusHpBelow, a.E1_BonusHpBelow, at);
            Assert.AreEqual(e.E1_BonusPower, a.E1_BonusPower, at);
            Assert.AreEqual(e.E2_BonusHpBelow, a.E2_BonusHpBelow, at);
            Assert.AreEqual(e.E2_BonusPower, a.E2_BonusPower, at);
            Assert.AreEqual(e.MoveKind ?? "", a.MoveKind ?? "", at);
            Assert.AreEqual(e.MoveDistance, a.MoveDistance, at);
            Assert.AreEqual(e.MoveSeconds, a.MoveSeconds, at);
            Assert.AreEqual(e.Tag1 ?? "", a.Tag1 ?? "", at);
            Assert.AreEqual(e.Tag2 ?? "", a.Tag2 ?? "", at);
        }
    }
}
