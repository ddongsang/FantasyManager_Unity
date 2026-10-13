using System.Collections.Generic;
using System.Text;
using FantasyManager.Core;
using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// acquisition A2 follow-up — shared GachaDataValidator (Data layer): one test per
    /// rule, plus the shipped-data gate (real bundled JSON must have zero errors).
    /// </summary>
    public class GachaDataValidatorTests
    {
        private const int B = 1;

        private static CharacterData Char(int id, string grade) => new CharacterData { Id = id, Grade = grade };

        private static readonly List<CharacterData> Chars = new()
        {
            Char(1, "SSR"), Char(2, "SR"), Char(3, "R"), Char(4, "R"),
        };

        private static GachaBannerData Banner(int rateUp = 1) =>
            new GachaBannerData { Id = 1, BannerId = B, DisplayName = "T", RateUpCharacterId = rateUp };

        private static GachaBannerCharData Row(int id, int charId, float prob, int bannerId = B) =>
            new GachaBannerCharData { Id = id, BannerId = bannerId, CharacterId = charId, Probability = prob };

        // Valid baseline: SSR rate-up + SR + R, sum 100.
        private static List<GachaBannerCharData> GoodRows() => new()
        {
            Row(1, 1, 10f), Row(2, 2, 30f), Row(3, 3, 60f),
        };

        private static List<DataIssue> Run(GachaBannerData banner, List<GachaBannerCharData> rows,
            List<CharacterData> chars = null, HeroGrade minGrade = HeroGrade.SR) =>
            GachaDataValidator.Validate(new[] { banner }, rows, chars ?? Chars, minGrade);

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
        public void ValidBanner_HasNoIssues()
        {
            List<DataIssue> issues = Run(Banner(), GoodRows());
            Assert.IsEmpty(issues, Dump(issues));
        }

        [Test]
        public void ZeroValidRows_IsError()
        {
            // Unknown character + zero probability → nothing drawable.
            List<DataIssue> issues = Run(Banner(0), new() { Row(1, 99, 50f), Row(2, 3, 0f) });
            Assert.IsTrue(Has(issues, true, "no valid rows"), Dump(issues));
        }

        [Test]
        public void RateUp_MissingCharacter_IsError()
        {
            List<DataIssue> issues = Run(Banner(rateUp: 77), GoodRows());
            Assert.IsTrue(Has(issues, true, "RateUpCharacterId=77 not found"), Dump(issues));
        }

        [Test]
        public void RateUp_NoValidRow_IsError()
        {
            var rows = new List<GachaBannerCharData> { Row(1, 1, 0f), Row(2, 2, 40f), Row(3, 3, 60f) }; // rate-up row has 0%
            List<DataIssue> issues = Run(Banner(), rows);
            Assert.IsTrue(Has(issues, true, "RateUpCharacterId=1 has no valid row"), Dump(issues));
        }

        [Test]
        public void RateUp_NotSsr_IsError()
        {
            List<DataIssue> issues = Run(Banner(rateUp: 2), GoodRows());
            Assert.IsTrue(Has(issues, true, "grade is SR, expected SSR"), Dump(issues));
        }

        [Test]
        public void NoSsrRow_IsError()
        {
            var rows = new List<GachaBannerCharData> { Row(1, 2, 40f), Row(2, 3, 60f) };
            List<DataIssue> issues = Run(Banner(0), rows);
            Assert.IsTrue(Has(issues, true, "no valid SSR row"), Dump(issues));
        }

        [Test]
        public void NoRowAtTenPullMinGrade_IsError()
        {
            var rows = new List<GachaBannerCharData> { Row(1, 3, 40f), Row(2, 4, 60f) }; // R only
            List<DataIssue> issues = Run(Banner(0), rows);
            Assert.IsTrue(Has(issues, true, "grade ≥ SR"), Dump(issues));

            // Same rows are fine for the guarantee when the min grade is R.
            Assert.IsFalse(Has(Run(Banner(0), rows, minGrade: HeroGrade.R), true, "10-pull"));
        }

        [Test]
        public void RowWithUnknownCharacter_IsError()
        {
            List<GachaBannerCharData> rows = GoodRows();
            rows.Add(Row(9, 99, 0f));
            List<DataIssue> issues = Run(Banner(), rows);
            Assert.IsTrue(Has(issues, true, "CharacterId=99 not found"), Dump(issues));
        }

        [Test]
        public void UnparsableCharacterGrade_IsWarning()
        {
            var chars = new List<CharacterData>(Chars) { Char(5, "Legend") };
            List<DataIssue> issues = Run(Banner(), GoodRows(), chars);
            Assert.IsTrue(Has(issues, false, "Grade 'Legend'"), Dump(issues));
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }

        [Test]
        public void ProbabilitySumNot100_IsWarning()
        {
            var rows = new List<GachaBannerCharData> { Row(1, 1, 10f), Row(2, 2, 30f), Row(3, 3, 50f) };
            List<DataIssue> issues = Run(Banner(), rows);
            Assert.IsTrue(Has(issues, false, "Probability sum is 90"), Dump(issues));
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }

        [Test]
        public void DuplicateCharacterInBanner_IsWarning()
        {
            var rows = new List<GachaBannerCharData> { Row(1, 1, 10f), Row(2, 2, 30f), Row(3, 3, 30f), Row(4, 3, 30f) };
            List<DataIssue> issues = Run(Banner(), rows);
            Assert.IsTrue(Has(issues, false, "CharacterId=3 appears in more than one row"), Dump(issues));
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }

        [Test]
        public void ToWeight_MatchesRuntimeRule()
        {
            Assert.AreEqual(2000, GachaDataValidator.ToWeight(2f));
            Assert.AreEqual(1, GachaDataValidator.ToWeight(0.001f));
            Assert.AreEqual(0, GachaDataValidator.ToWeight(0.0004f));
            Assert.AreEqual(0, GachaDataValidator.ToWeight(0f));
            Assert.AreEqual(0, GachaDataValidator.ToWeight(-1f));
        }

        // ── Shipped-data gate ("verify before service") ──────────────────

        [Test]
        public void ShippedGachaData_HasZeroErrors()
        {
            var data = new BundledJsonProvider(); // real StreamingAssets/GameData (run the CSV→JSON import first)
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");

            IReadOnlyList<GachaBannerData> banners = data.GetRows<GachaBannerData>();
            Assert.IsNotEmpty(banners, "no shipped gacha banners");

            var minGrade = (HeroGrade)data.GetConstant("Gacha_TenPull_MinGrade", (int)HeroGrade.SR);
            List<DataIssue> issues = GachaDataValidator.Validate(banners, data.GetRows<GachaBannerCharData>(),
                data.GetRows<CharacterData>(), minGrade);

            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }
    }
}
