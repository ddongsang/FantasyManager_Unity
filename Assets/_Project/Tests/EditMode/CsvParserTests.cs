using FantasyManager.Editor;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class CsvParserTests
    {
        [Test]
        public void Csv_Quotes_CommaInsideField()
        {
            string csv = "---,ClassColor\n1,\"(R=0.8,G=0.1)\"\n";

            var rows = CsvParser.Parse(csv);

            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual("(R=0.8,G=0.1)", rows[1][1]);
        }

        [Test]
        public void Csv_SkipsCommentAndBlank()
        {
            string csv = "---,DisplayName\n# comment line\n\n1,Foo\n";

            var rows = CsvParser.Parse(csv);

            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual("1", rows[1][0]);
            Assert.AreEqual("Foo", rows[1][1]);
        }
    }
}
