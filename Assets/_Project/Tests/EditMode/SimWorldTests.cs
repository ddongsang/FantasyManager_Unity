using FantasyManager.Combat;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui spec §7.4/§7.5/§13 — SimWorld inverse mapping + height seam.
    /// </summary>
    public class SimWorldTests
    {
        [TestCase(-450f, 320f, 0.01f)]
        [TestCase(0f, 0f, 0.01f)]
        [TestCase(-1000f, -700f, 0.01f)]
        [TestCase(123.5f, -77.25f, 1f)]
        public void FromWorld_ToWorld_RoundTrip(float x, float y, float scale)
        {
            var p = new SimVec2(x, y);

            SimVec2 back = SimWorld.FromWorld(SimWorld.ToWorld(p, scale), scale);

            Assert.AreEqual(p.X, back.X, 1e-3f);
            Assert.AreEqual(p.Y, back.Y, 1e-3f);
        }

        [Test]
        public void FromWorld_IgnoresHeight()
        {
            SimVec2 p = SimWorld.FromWorld(new Vector3(-3f, 42f, 2f), 0.01f);

            Assert.AreEqual(-300f, p.X, 1e-3f);
            Assert.AreEqual(200f, p.Y, 1e-3f);
        }

        [Test]
        public void ToWorld_WithGround_SamplesHeight_KeepsXZ()
        {
            var p = new SimVec2(-500f, 250f);

            Vector3 flat = SimWorld.ToWorld(p, 0.01f);
            Vector3 raised = SimWorld.ToWorld(p, 0.01f, new FlatGround(1.5f));
            Vector3 noGround = SimWorld.ToWorld(p, 0.01f, null);

            Assert.AreEqual(flat.x, raised.x);
            Assert.AreEqual(flat.z, raised.z);
            Assert.AreEqual(1.5f, raised.y);
            Assert.AreEqual(0f, noGround.y);

            SimVec2 back = SimWorld.FromWorld(raised, 0.01f);
            Assert.AreEqual(p.X, back.X, 1e-3f);
            Assert.AreEqual(p.Y, back.Y, 1e-3f);
        }

        [Test]
        public void FromWorld_ZeroScale_ReturnsOrigin()
        {
            SimVec2 p = SimWorld.FromWorld(new Vector3(5f, 0f, 5f), 0f);

            Assert.AreEqual(0f, p.X);
            Assert.AreEqual(0f, p.Y);
        }
    }
}
