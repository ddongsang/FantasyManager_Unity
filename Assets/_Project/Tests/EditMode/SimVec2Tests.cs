using FantasyManager.Combat;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Group D (combat-sim-core spec §9) — SimVec2 value-type behavior.
    /// </summary>
    public class SimVec2Tests
    {
        [Test]
        public void SimVec2_MoveTowards_SnapsAndClamps()
        {
            var cur = new SimVec2(0f, 0f);
            var tgt = new SimVec2(10f, 0f);

            // remaining (10) < maxDelta (15) -> snap to tgt.
            SimVec2 snapped = SimVec2.MoveTowards(cur, tgt, 15f);
            Assert.AreEqual(tgt.X, snapped.X, 1e-5f);
            Assert.AreEqual(tgt.Y, snapped.Y, 1e-5f);

            // remaining (10) > maxDelta (4) -> advance exactly maxDelta.
            SimVec2 advanced = SimVec2.MoveTowards(cur, tgt, 4f);
            Assert.AreEqual(4f, advanced.X, 1e-4f);
            Assert.AreEqual(0f, advanced.Y, 1e-4f);
            Assert.AreEqual(16f, SimVec2.SqrDistance(cur, advanced), 1e-3f);

            // SqrDistance is symmetric.
            Assert.AreEqual(SimVec2.SqrDistance(cur, tgt), SimVec2.SqrDistance(tgt, cur), 1e-5f);

            // maxDelta <= 0 (e.g. MoveSpeed 0) -> no movement, not a snap.
            SimVec2 stayed = SimVec2.MoveTowards(cur, tgt, 0f);
            Assert.AreEqual(cur.X, stayed.X, 1e-5f);
            Assert.AreEqual(cur.Y, stayed.Y, 1e-5f);
        }
    }
}
