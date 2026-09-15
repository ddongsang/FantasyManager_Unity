using FantasyManager.Editor;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class CsvTableValidatorTests
    {
        [Test]
        public void Validate_MissingColumn_Fails()
        {
            string[] header = { "---", "DisplayName", "BaseHP" };
            string[] expected = { "---", "DisplayName", "BaseHP", "BaseAttack" };

            Assert.IsFalse(CsvTableValidator.HeaderMatches(header, expected));
        }

        [Test]
        public void Validate_DuplicateId_Fails()
        {
            var ids = new[] { "1", "2", "3", "2" };

            bool found = CsvTableValidator.TryFindDuplicate(ids, out string duplicate);

            Assert.IsTrue(found);
            Assert.AreEqual("2", duplicate);
        }
    }
}
