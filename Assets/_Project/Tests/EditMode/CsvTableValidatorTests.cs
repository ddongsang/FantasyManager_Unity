using System.Collections.Generic;
using FantasyManager.Data;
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

        // combat-projectile §2 — negative ProjectileSpeed → Error + corrected to 0; 0 / positive untouched.
        [Test]
        public void SanitizeProjectileSpeeds_Negative_ErrorAndZero()
        {
            var rows = new List<HeroClassData>
            {
                new HeroClassData { Id = 1, ClassId = "Warrior", ProjectileSpeed = 0f },
                new HeroClassData { Id = 3, ClassId = "Archer", ProjectileSpeed = 1400f },
                new HeroClassData { Id = 9, ClassId = "Broken", ProjectileSpeed = -10f },
                null,
            };

            List<DataIssue> issues = CsvTableValidator.SanitizeProjectileSpeeds(rows);

            Assert.AreEqual(1, issues.Count);
            Assert.IsTrue(issues[0].IsError);
            StringAssert.Contains("Broken", issues[0].Message);
            Assert.AreEqual(0f, rows[0].ProjectileSpeed);
            Assert.AreEqual(1400f, rows[1].ProjectileSpeed);
            Assert.AreEqual(0f, rows[2].ProjectileSpeed, "written as melee");
        }

        [Test]
        public void SanitizeProjectileSpeeds_AllValid_NoIssues()
        {
            var rows = new List<HeroClassData>
            {
                new HeroClassData { Id = 4, ClassId = "Mage", ProjectileSpeed = 1000f },
                new HeroClassData { Id = 2, ClassId = "Rogue", ProjectileSpeed = 0f },
            };

            Assert.AreEqual(0, CsvTableValidator.SanitizeProjectileSpeeds(rows).Count);
            Assert.AreEqual(0, CsvTableValidator.SanitizeProjectileSpeeds(null).Count);
        }
    }
}
