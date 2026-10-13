using System.Collections.Generic;
using System.Text;
using FantasyManager.Core;
using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// acquisition spec §7.4 — shared RecruitDataValidator (Data layer): one test per rule,
    /// plus the shipped-data gate (real bundled JSON must have zero errors).
    /// </summary>
    public class RecruitDataValidatorTests
    {
        private static CharacterData Char(int id, string grade) => new CharacterData { Id = id, Grade = grade };

        private static RecruitPoolData Pool(int id, int charId, int weight, params string[] tags) =>
            new RecruitPoolData { Id = id, CharacterId = charId, Weight = weight, Tags = tags };

        private static RecruitTagData Tag(int id, string token, string category = "Class") =>
            new RecruitTagData { Id = id, TagToken = token, DisplayName = token, Category = category };

        private static RecruitTimeData Time(int id, string grade, int seconds = 3600, int weight = 1) =>
            new RecruitTimeData { Id = id, Grade = grade, DurationSeconds = seconds, Weight = weight };

        private static readonly List<CharacterData> Chars = new() { Char(1, "SSR"), Char(2, "R") };

        // Valid baseline: two pool rows (SSR + R), both tags used, a time bucket for each grade.
        private static List<RecruitPoolData> GoodPool() => new()
        {
            Pool(1, 1, 5, "Class_Warrior"), Pool(2, 2, 30, "Pers_Calm"),
        };

        private static List<RecruitTagData> GoodTags() => new()
        {
            Tag(1, "Class_Warrior", "Class"), Tag(2, "Pers_Calm", "Personality"),
        };

        private static List<RecruitTimeData> GoodTimes() => new() { Time(1, "SSR"), Time(2, "R") };

        private static List<DataIssue> Run(List<RecruitPoolData> pool = null, List<RecruitTagData> tags = null,
            List<RecruitTimeData> times = null, List<CharacterData> chars = null) =>
            RecruitDataValidator.Validate(pool ?? GoodPool(), tags ?? GoodTags(), times ?? GoodTimes(), chars ?? Chars);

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
        public void NoValidPoolRow_IsError()
        {
            // Unknown character + zero weight → nothing drawable.
            List<DataIssue> issues = Run(pool: new() { Pool(1, 99, 5), Pool(2, 2, 0) });
            Assert.IsTrue(Has(issues, true, "no valid rows"), Dump(issues));
        }

        [Test]
        public void PoolRowWithUnknownCharacter_IsError()
        {
            List<RecruitPoolData> pool = GoodPool();
            pool.Add(Pool(9, 99, 5));
            List<DataIssue> issues = Run(pool: pool);
            Assert.IsTrue(Has(issues, true, "CharacterId=99 not found"), Dump(issues));
        }

        [Test]
        public void GradeInPoolWithoutValidTimeRow_IsError()
        {
            // SSR present in the pool; its only time rows are unusable (duration 0 / weight 0).
            var times = new List<RecruitTimeData> { Time(1, "SSR", seconds: 0), Time(2, "SSR", weight: 0), Time(3, "R") };
            List<DataIssue> issues = Run(times: times);
            Assert.IsTrue(Has(issues, true, "grade SSR"), Dump(issues));
            Assert.IsFalse(Has(issues, true, "grade R"), Dump(issues));
        }

        [Test]
        public void GradeNotInPool_NeedsNoTimeRow()
        {
            List<DataIssue> issues = Run(times: new() { Time(1, "SSR"), Time(2, "R") });
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));

            // SR is not in the pool, so a missing SR bucket is fine.
            Assert.IsFalse(Has(Run(times: new() { Time(1, "SSR"), Time(2, "R") }), true, "SR"));
        }

        [Test]
        public void DuplicateTagToken_IsError()
        {
            var tags = GoodTags();
            tags.Add(Tag(3, "Class_Warrior"));
            List<DataIssue> issues = Run(tags: tags);
            Assert.IsTrue(Has(issues, true, "'Class_Warrior' is duplicated"), Dump(issues));
        }

        [Test]
        public void EmptyTagToken_IsError()
        {
            var tags = GoodTags();
            tags.Add(Tag(3, ""));
            List<DataIssue> issues = Run(tags: tags);
            Assert.IsTrue(Has(issues, true, "empty TagToken"), Dump(issues));
        }

        [Test]
        public void PoolTagNotInTagTable_IsWarning()
        {
            List<RecruitPoolData> pool = GoodPool();
            pool.Add(Pool(3, 2, 10, "Pers_Unknown"));
            List<DataIssue> issues = Run(pool: pool);
            Assert.IsTrue(Has(issues, false, "tag 'Pers_Unknown' is not in RecruitTagTable"), Dump(issues));
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }

        [Test]
        public void TagUsedByNoPoolRow_IsWarning()
        {
            var tags = GoodTags();
            tags.Add(Tag(3, "Class_Mage"));
            List<DataIssue> issues = Run(tags: tags);
            Assert.IsTrue(Has(issues, false, "'Class_Mage' is used by no pool row"), Dump(issues));
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }

        [Test]
        public void UnknownCategory_IsWarning()
        {
            var tags = new List<RecruitTagData> { Tag(1, "Class_Warrior", "Class"), Tag(2, "Pers_Calm", "Mood") };
            List<DataIssue> issues = Run(tags: tags);
            Assert.IsTrue(Has(issues, false, "Category 'Mood'"), Dump(issues));
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }

        [Test]
        public void UnparsableTimeGrade_IsWarning()
        {
            var times = GoodTimes();
            times.Add(Time(3, "Legend"));
            List<DataIssue> issues = Run(times: times);
            Assert.IsTrue(Has(issues, false, "Grade 'Legend'"), Dump(issues));
            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }

        // ── Shipped-data gate ("verify before service") ──────────────────

        [Test]
        public void ShippedRecruitData_HasZeroErrors()
        {
            var data = new BundledJsonProvider(); // real StreamingAssets/GameData (run the CSV→JSON import first)
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");

            IReadOnlyList<RecruitPoolData> pool = data.GetRows<RecruitPoolData>();
            Assert.IsNotEmpty(pool, "no shipped recruit pool");

            List<DataIssue> issues = RecruitDataValidator.Validate(pool, data.GetRows<RecruitTagData>(),
                data.GetRows<RecruitTimeData>(), data.GetRows<CharacterData>());

            Assert.AreEqual(0, GachaDataValidator.CountErrors(issues), Dump(issues));
        }
    }
}
