using FantasyManager.Editor;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class CsvFieldReshapeTests
    {
        [Test]
        public void Reshape_LinearColorToHex()
        {
            string hex = CsvFieldReshape.LinearColorToHex("(R=0.8,G=0.15,B=0.15,A=1.0)");

            Assert.AreEqual("#CC2626FF", hex);
        }

        [Test]
        public void Reshape_StripAbilityTag()
        {
            string abilityId = CsvFieldReshape.StripAbilityTag("Combat.Ability.BasicAttack");

            Assert.AreEqual("BasicAttack", abilityId);
        }

        [Test]
        public void Reshape_TagsSplit()
        {
            string[] tags = CsvFieldReshape.SplitTags("A|B");

            CollectionAssert.AreEqual(new[] { "A", "B" }, tags);
        }
    }
}
