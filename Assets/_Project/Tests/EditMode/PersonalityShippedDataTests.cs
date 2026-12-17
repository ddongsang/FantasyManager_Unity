using System.Collections.Generic;
using System.Linq;
using FantasyManager.Core;
using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// hero-roster §12.1 / §12.5 — shipped data gate. Reads the real StreamingAssets JSON (run the CSV→JSON import first).
    /// </summary>
    public class PersonalityShippedDataTests
    {
        // Index = InitialPersonalityId - 1.
        private static readonly string[] Tags =
        {
            "Pers_Aggressive", "Pers_Careful", "Pers_Calm", "Pers_Defensive",
            "Pers_Balanced", "Pers_Impulsive", "Pers_Coward",
        };

        private BundledJsonProvider _data;

        [SetUp]
        public void SetUp()
        {
            _data = new BundledJsonProvider();
            _data.LoadAll();
            Assert.IsTrue(_data.IsLoaded, "bundled game data failed to load");
        }

        // §12.1.1 (HP, attack, defense, speed) and §12.1.2 (◎ / △).
        [TestCase(1, 1f, 1.08f, 0.92f, 1f, "OpeningBurst|AllIn", "Phalanx|Preserve")]
        [TestCase(2, 1f, 0.92f, 1.08f, 1f, "Skirmish|FocusFire|Preserve", "ForcedMarch")]
        [TestCase(3, 1f, 1.08f, 1f, 0.92f, "FocusFire|LastStand", "OpeningBurst")]
        [TestCase(4, 1.08f, 1f, 1f, 0.92f, "Phalanx|LastStand", "ForcedMarch")]
        [TestCase(5, 1f, 1f, 1f, 1f, "", "")]
        [TestCase(6, 0.92f, 1f, 1f, 1.08f, "ForcedMarch|OpeningBurst", "Phalanx|FocusFire")]
        [TestCase(7, 1f, 0.92f, 1f, 1.08f, "Skirmish|Preserve", "AllIn|LastStand")]
        public void Personality_StatsAndTactics(int id, float hp, float attack, float defense, float speed,
            string boost, string reduced)
        {
            PersonalityAlleleData row = _data.GetById<PersonalityAlleleData>(id);
            Assert.IsNotNull(row);
            Assert.AreEqual(hp, row.HpMul);
            Assert.AreEqual(attack, row.AttackMul);
            Assert.AreEqual(defense, row.DefenseMul);
            Assert.AreEqual(speed, row.SpeedMul);
            CollectionAssert.AreEquivalent(Split(boost), row.BoostTactics);
            CollectionAssert.AreEquivalent(Split(reduced), row.ReducedTactics);
            Assert.IsNotEmpty(row.Description);
        }

        [Test]
        public void Tiers_MatchSpec()
        {
            IReadOnlyList<PersonalityTierData> tiers = _data.GetRows<PersonalityTierData>();
            CollectionAssert.AreEqual(new[] { "옅음", "뚜렷함", "아주 뚜렷함" }, tiers.Select(r => r.Name).ToArray());
            CollectionAssert.AreEqual(new[] { 1, 4, 8 }, tiers.Select(r => r.MinCount).ToArray());
            CollectionAssert.AreEqual(new[] { 1.3f, 1.5f, 1.7f }, tiers.Select(r => r.BoostMul).ToArray());
            CollectionAssert.AreEqual(new[] { 0.7f, 0.5f, 0.3f }, tiers.Select(r => r.ReduceMul).ToArray());
            CollectionAssert.AreEqual(new[] { 0.12f, 0.15f, 0.18f }, tiers.Select(r => r.PreserveShift).ToArray());
        }

        [Test]
        public void RecruitTags_SevenPersonalities()
        {
            var personality = _data.GetRows<RecruitTagData>()
                .Where(r => r.Category == RecruitDataValidator.CategoryPersonality)
                .Select(r => r.TagToken).ToArray();
            CollectionAssert.AreEqual(Tags, personality);
        }

        // §12.5 — tag tokens are append-only: saved recruit slots keep tokens, so a shipped one must never disappear.
        // Add new tokens to this list when they ship; never remove one.
        [Test]
        public void RecruitTags_ShippedTokensAreNeverRemoved()
        {
            string[] shipped = new[] { "Class_Warrior", "Class_Archer", "Class_Mage", "Class_Rogue", "Class_Healer" }
                .Concat(Tags).ToArray();
            string[] current = _data.GetRows<RecruitTagData>().Select(r => r.TagToken).ToArray();
            CollectionAssert.IsSubsetOf(shipped, current);
        }

        [Test]
        public void RecruitPool_PersonalityTagMatchesCharacter()
        {
            foreach (RecruitPoolData row in _data.GetRows<RecruitPoolData>())
            {
                CharacterData character = _data.GetById<CharacterData>(row.CharacterId);
                Assert.IsNotNull(character, $"hero {row.CharacterId}");

                string[] personality = row.Tags.Where(t => t.StartsWith("Pers_")).ToArray();
                CollectionAssert.AreEqual(new[] { Tags[character.InitialPersonalityId - 1] }, personality, $"hero {row.CharacterId}");
            }
        }

        private static string[] Split(string list) => list.Length == 0 ? new string[0] : list.Split('|');
    }
}
