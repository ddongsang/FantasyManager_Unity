using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class AllelePoolTests
    {
        [Test]
        public void AllelePool_AddAllele_Accumulates()
        {
            var pool = new AllelePool();
            pool.AddAllele(1, 2);
            pool.AddAllele(1, 1);

            Assert.AreEqual(3, pool.GetCount(1));
            Assert.AreEqual(1, pool.UniqueCount());
        }

        [Test]
        public void AllelePool_Merge_CombinesCounts()
        {
            var a = new AllelePool();
            a.AddAllele(1, 2);

            var b = new AllelePool();
            b.AddAllele(1, 1);
            b.AddAllele(4, 2);

            var merged = AllelePool.Merge(a, b);

            Assert.AreEqual(3, merged.GetCount(1));
            Assert.AreEqual(2, merged.GetCount(4));
            Assert.AreEqual(5, merged.TotalCount());
        }

        [Test]
        public void AllelePool_Equals_OrderIndependent()
        {
            var a = new AllelePool();
            a.AddAllele(1, 2);
            a.AddAllele(4, 1);

            var b = new AllelePool();
            b.AddAllele(4, 1);
            b.AddAllele(1, 2);

            Assert.IsTrue(a.Equals(b));
        }
    }
}
