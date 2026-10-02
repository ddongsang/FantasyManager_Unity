using System.Collections.Generic;
using System.Linq;
using FantasyManager.Data;
using FantasyManager.UI;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>meta-ui spec 6.1 / 3.4 — collection filter, sort, tie-break, row chunking; stat tiers.</summary>
    public class CollectionQueryTests
    {
        // Characters: 1 Warrior/N, 2 Archer/R, 3 Mage/SR, 4 Warrior/SSR
        private static FakeLineupDataProvider Provider()
        {
            var p = new FakeLineupDataProvider();
            p.AddCharacter(new CharacterData { Id = 1, DisplayName = "W", ClassId = "Warrior", Grade = "N" });
            p.AddCharacter(new CharacterData { Id = 2, DisplayName = "A", ClassId = "Archer", Grade = "R" });
            p.AddCharacter(new CharacterData { Id = 3, DisplayName = "M", ClassId = "Mage", Grade = "SR" });
            p.AddCharacter(new CharacterData { Id = 4, DisplayName = "W2", ClassId = "Warrior", Grade = "SSR" });
            return p;
        }

        private static HeroInfo Hero(string id, int charId, int generation = 1)
        {
            HeroInfo h = MetaUiTestSupport.MakeHero(id, charId);
            h.Genetic.Generation = generation;
            return h;
        }

        private static string Ids(IEnumerable<HeroInfo> heroes) => string.Join(",", heroes.Select(h => h.HeroId));

        private static List<HeroInfo> Sample() => new List<HeroInfo>
        {
            Hero("h0", 1, 2), Hero("h1", 2, 1), Hero("h2", 3, 3), Hero("h3", 4, 1), Hero("h4", 1, 3), Hero("h5", 2, 2),
        };

        [Test]
        public void ClassFilter_KeepsOnlyThatClass_InAcquisitionOrder()
        {
            var r = CollectionQuery.Apply(Sample(), Provider(), "Warrior", null, CollectionSort.Acquired);
            Assert.AreEqual("h0,h3,h4", Ids(r));
        }

        [Test]
        public void GradeFilter_KeepsOnlyThatGrade()
        {
            var r = CollectionQuery.Apply(Sample(), Provider(), null, "R", CollectionSort.Acquired);
            Assert.AreEqual("h1,h5", Ids(r));
        }

        [Test]
        public void ClassAndGradeFilter_Combine()
        {
            var r = CollectionQuery.Apply(Sample(), Provider(), "Warrior", "SSR", CollectionSort.Acquired);
            Assert.AreEqual("h3", Ids(r));
        }

        [Test]
        public void AcquiredSort_KeepsInputOrder()
        {
            var r = CollectionQuery.Apply(Sample(), Provider(), null, null, CollectionSort.Acquired);
            Assert.AreEqual("h0,h1,h2,h3,h4,h5", Ids(r));
        }

        [Test]
        public void GradeSort_IsDescending_TiesKeepAcquisitionOrder()
        {
            // SSR(h3) > SR(h2) > R(h1,h5) > N(h0,h4)
            var r = CollectionQuery.Apply(Sample(), Provider(), null, null, CollectionSort.Grade);
            Assert.AreEqual("h3,h2,h1,h5,h0,h4", Ids(r));
        }

        [Test]
        public void GenerationSort_IsDescending_TiesKeepAcquisitionOrder()
        {
            // G3(h2,h4) > G2(h0,h5) > G1(h1,h3)
            var r = CollectionQuery.Apply(Sample(), Provider(), null, null, CollectionSort.Generation);
            Assert.AreEqual("h2,h4,h0,h5,h1,h3", Ids(r));
        }

        [Test]
        public void TieBreak_IsStable_ForLargeEqualKeySet()
        {
            // 40 equal-key heroes: List.Sort alone is unstable beyond 16 elements.
            var heroes = new List<HeroInfo>();
            for (int i = 0; i < 40; i++) heroes.Add(Hero("x" + i.ToString("D2"), 1, 1));
            var r = CollectionQuery.Apply(heroes, Provider(), null, null, CollectionSort.Generation);
            CollectionAssert.AreEqual(heroes.Select(h => h.HeroId), r.Select(h => h.HeroId));
        }

        [Test]
        public void UnknownCharacter_OnlyMatchesAllFilter()
        {
            var heroes = new List<HeroInfo> { Hero("a", 999), Hero("b", 1) };
            Assert.AreEqual("a,b", Ids(CollectionQuery.Apply(heroes, Provider(), null, null, CollectionSort.Acquired)));
            Assert.AreEqual("b", Ids(CollectionQuery.Apply(heroes, Provider(), "Warrior", null, CollectionSort.Acquired)));
        }

        [Test]
        public void EmptyAndNullInput_GiveEmptyResult()
        {
            Assert.AreEqual(0, CollectionQuery.Apply(new List<HeroInfo>(), Provider(), null, null, CollectionSort.Grade).Count);
            Assert.AreEqual(0, CollectionQuery.Apply(null, Provider(), "Mage", "N", CollectionSort.Acquired).Count);
        }

        [Test]
        public void FilterMatchingNothing_GivesEmpty()
        {
            Assert.AreEqual(0, CollectionQuery.Apply(Sample(), Provider(), "Healer", null, CollectionSort.Acquired).Count);
        }

        [Test]
        public void GradeRank_OrdersNRSrSsr_UnknownIsN()
        {
            Assert.Less(CollectionQuery.GradeRank("N"), CollectionQuery.GradeRank("R"));
            Assert.Less(CollectionQuery.GradeRank("R"), CollectionQuery.GradeRank("SR"));
            Assert.Less(CollectionQuery.GradeRank("SR"), CollectionQuery.GradeRank("SSR"));
            Assert.AreEqual(0, CollectionQuery.GradeRank(null));
            Assert.AreEqual(0, CollectionQuery.GradeRank("???"));
        }

        // ── Row chunking / columns ───────────────────────────────────────

        [Test]
        public void Chunk_SplitsIntoRows_LastRowShort()
        {
            var rows = CollectionQuery.Chunk(new[] { 1, 2, 3, 4, 5, 6, 7 }, 3);
            Assert.AreEqual(3, rows.Count);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, rows[0]);
            CollectionAssert.AreEqual(new[] { 4, 5, 6 }, rows[1]);
            CollectionAssert.AreEqual(new[] { 7 }, rows[2]);
        }

        [Test]
        public void Chunk_ExactMultiple_NoTrailingEmptyRow()
        {
            Assert.AreEqual(2, CollectionQuery.Chunk(new[] { 1, 2, 3, 4 }, 2).Count);
        }

        [Test]
        public void Chunk_EmptyOrNull_GivesNoRows_AndBadWidthClampsToOne()
        {
            Assert.AreEqual(0, CollectionQuery.Chunk(new int[0], 3).Count);
            Assert.AreEqual(0, CollectionQuery.Chunk<int>(null, 3).Count);
            Assert.AreEqual(3, CollectionQuery.Chunk(new[] { 1, 2, 3 }, 0).Count); // perRow < 1 -> 1
        }

        [Test]
        public void ColumnsFor_FloorsAndNeverBelowOne()
        {
            Assert.AreEqual(4, CollectionQuery.ColumnsFor(800f, 196f));
            Assert.AreEqual(1, CollectionQuery.ColumnsFor(100f, 196f));
            Assert.AreEqual(1, CollectionQuery.ColumnsFor(0f, 196f));
            Assert.AreEqual(1, CollectionQuery.ColumnsFor(800f, 0f));
        }

        // ── Stat tiers (tertile, spec 6.2) ───────────────────────────────

        private static readonly int[] OneToNine = { 1, 2, 3, 4, 5, 6, 7, 8, 9 };

        [Test]
        public void TierOf_Tertiles_OverOneToNine()
        {
            Assert.AreEqual(StatTier.Weak, StatTiering.TierOf(1, OneToNine));
            Assert.AreEqual(StatTier.Weak, StatTiering.TierOf(3, OneToNine));
            Assert.AreEqual(StatTier.Mid, StatTiering.TierOf(4, OneToNine));
            Assert.AreEqual(StatTier.Mid, StatTiering.TierOf(6, OneToNine));
            Assert.AreEqual(StatTier.Strong, StatTiering.TierOf(7, OneToNine));
            Assert.AreEqual(StatTier.Strong, StatTiering.TierOf(9, OneToNine));
        }

        [Test]
        public void TierOf_AllEqual_IsMid_AndEmptyIsMid()
        {
            Assert.AreEqual(StatTier.Mid, StatTiering.TierOf(5, new[] { 5, 5, 5 }));
            Assert.AreEqual(StatTier.Mid, StatTiering.TierOf(5, new int[0]));
            Assert.AreEqual(StatTier.Mid, StatTiering.TierOf(5, null));
        }

        [Test]
        public void TierOf_SingleRow_IsMid()
        {
            Assert.AreEqual(StatTier.Mid, StatTiering.TierOf(100, new[] { 100 }));
        }
    }
}
