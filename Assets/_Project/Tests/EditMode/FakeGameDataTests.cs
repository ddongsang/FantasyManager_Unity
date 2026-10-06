using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui S4-0 — the shared FakeGameData test provider honours the
    /// IGameDataProvider generic-lookup contract (order, hit/miss, empty).
    /// </summary>
    public class FakeGameDataTests
    {
        [Test]
        public void GetRows_InsertionOrder()
        {
            var data = new FakeGameData().Add(
                new CharacterData { Id = 3 },
                new CharacterData { Id = 1 },
                new CharacterData { Id = 2 });

            var rows = data.GetRows<CharacterData>();
            Assert.AreEqual(3, rows.Count);
            Assert.AreEqual(3, rows[0].Id);
            Assert.AreEqual(1, rows[1].Id);
            Assert.AreEqual(2, rows[2].Id);
        }

        [Test]
        public void GetById_HitAndMiss()
        {
            var data = new FakeGameData().Add(new TacticActionData { Id = 4, DisplayName = "a" });

            Assert.AreEqual("a", data.GetById<TacticActionData>(4).DisplayName);
            Assert.IsNull(data.GetById<TacticActionData>(5));
        }

        [Test]
        public void GetByKey_HitMissAndNull()
        {
            var data = new FakeGameData().Add(new HeroClassData { Id = 1, ClassId = "Mage" });

            Assert.IsNotNull(data.GetByKey<HeroClassData>("Mage"));
            Assert.IsNull(data.GetByKey<HeroClassData>("mage")); // ordinal, case-sensitive
            Assert.IsNull(data.GetByKey<HeroClassData>(null));
        }

        [Test]
        public void UnseededType_Empty()
        {
            var data = new FakeGameData();
            Assert.AreEqual(0, data.GetRows<RecruitPoolData>().Count);
            Assert.IsNull(data.GetById<RecruitPoolData>(1));
        }

        [Test]
        public void Add_SameKey_ReplacesInPlace()
        {
            var data = new FakeGameData().Add(
                new CharacterData { Id = 1, DisplayName = "old" },
                new CharacterData { Id = 2, DisplayName = "two" },
                new CharacterData { Id = 1, DisplayName = "new" });

            var rows = data.GetRows<CharacterData>();
            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual("new", rows[0].DisplayName); // original position kept
        }
    }
}
