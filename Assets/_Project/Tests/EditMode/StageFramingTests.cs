using FantasyManager.Match;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>map-terrain §7.1 ✅M1 — the fixed whole-arena formation camera math (pure, no scene).</summary>
    public class StageFramingTests
    {
        private const float HalfXm = 11f;   // 1100 sim × 0.01
        private const float HalfYm = 7f;    // 700 sim × 0.01
        private const float Fov = 60f;
        private const float Pitch = 50f;
        private const float Margin = 0.08f;

        // Projects a stage-local ground point through the computed camera → normalized device coords (−1..1 inside the viewport).
        private static bool TryProject(StageFraming.Result r, Vector3 point, float aspect, float fovDeg, out Vector2 ndc)
        {
            Vector3 rel = Quaternion.Inverse(r.Rotation) * (point - r.Position); // camera space, +Z = forward
            float tanV = Mathf.Tan(fovDeg * 0.5f * Mathf.Deg2Rad);
            if (rel.z <= 0f)
            {
                ndc = default;
                return false;
            }
            ndc = new Vector2(rel.x / (rel.z * tanV * aspect), rel.y / (rel.z * tanV));
            return true;
        }

        private static readonly float[] Aspects = { 4f / 3f, 16f / 9f, 21f / 9f, 9f / 16f, 1f };

        [Test]
        public void AllFourArenaCorners_ProjectInsideTheViewport_ForEveryAspect()
        {
            foreach (float aspect in Aspects)
            {
                StageFraming.Result r = StageFraming.Compute(HalfXm, HalfYm, aspect, Pitch, Fov, Margin);
                foreach (float sx in new[] { -1f, 1f })
                {
                    foreach (float sz in new[] { -1f, 1f })
                    {
                        var corner = new Vector3(sx * HalfXm, 0f, sz * HalfYm);
                        Assert.IsTrue(TryProject(r, corner, aspect, Fov, out Vector2 ndc), $"corner in front of the camera (aspect {aspect})");
                        Assert.LessOrEqual(Mathf.Abs(ndc.x), 1f / (1f + Margin) + 1e-3f, $"x inside, aspect {aspect}, corner ({sx},{sz})");
                        Assert.LessOrEqual(Mathf.Abs(ndc.y), 1f / (1f + Margin) + 1e-3f, $"y inside, aspect {aspect}, corner ({sx},{sz})");
                    }
                }
            }
        }

        [Test]
        public void WithUiInsets_AllCornersLandInTheUncoveredBand_ForEveryAspect()
        {
            // M1 smoke: bottom strip + bar ≈ 30 % of the height, top bar ≈ 8 % — the arena must sit above / below them.
            const float bottom = 0.30f, top = 0.08f;
            float lo = -1f + 2f * bottom, hi = 1f - 2f * top;
            foreach (float aspect in Aspects)
            {
                StageFraming.Result r = StageFraming.Compute(HalfXm, HalfYm, aspect, Pitch, Fov, Margin, bottom, top);
                foreach (float sx in new[] { -1f, 1f })
                {
                    foreach (float sz in new[] { -1f, 1f })
                    {
                        var corner = new Vector3(sx * HalfXm, 0f, sz * HalfYm);
                        Assert.IsTrue(TryProject(r, corner, aspect, Fov, out Vector2 ndc), $"in front (aspect {aspect})");
                        Assert.LessOrEqual(Mathf.Abs(ndc.x), 1f + 1e-3f, $"x inside, aspect {aspect}, corner ({sx},{sz})");
                        Assert.GreaterOrEqual(ndc.y, lo - 1e-3f, $"above the bottom UI, aspect {aspect}, corner ({sx},{sz})");
                        Assert.LessOrEqual(ndc.y, hi + 1e-3f, $"below the top UI, aspect {aspect}, corner ({sx},{sz})");
                    }
                }
                Assert.AreEqual(Pitch, Vector3.Angle(r.Rotation * Vector3.forward, Vector3.ProjectOnPlane(r.Rotation * Vector3.forward, Vector3.up)), 0.01f,
                    "same pitch as the centred fit");
            }
        }

        [Test]
        public void ZeroInsets_EqualTheCentredFit()
        {
            StageFraming.Result a = StageFraming.Compute(HalfXm, HalfYm, 16f / 9f, Pitch, Fov, Margin);
            StageFraming.Result b = StageFraming.Compute(HalfXm, HalfYm, 16f / 9f, Pitch, Fov, Margin, 0f, 0f);
            Assert.AreEqual(a.Position, b.Position);
            Assert.AreEqual(a.Rotation, b.Rotation);
        }

        [Test]
        public void TheBindingEdgeTouchesTheMargin_NotMuchFurtherAway()
        {
            // Tight fit: the corner that decides the distance sits ON the margin line (no wasted zoom-out).
            foreach (float aspect in Aspects)
            {
                StageFraming.Result r = StageFraming.Compute(HalfXm, HalfYm, aspect, Pitch, Fov, Margin);
                float worst = 0f;
                foreach (float sx in new[] { -1f, 1f })
                {
                    foreach (float sz in new[] { -1f, 1f })
                    {
                        TryProject(r, new Vector3(sx * HalfXm, 0f, sz * HalfYm), aspect, Fov, out Vector2 ndc);
                        worst = Mathf.Max(worst, Mathf.Abs(ndc.x), Mathf.Abs(ndc.y));
                    }
                }
                Assert.AreEqual(1f / (1f + Margin), worst, 1e-3f, $"aspect {aspect}");
            }
        }

        [Test]
        public void CameraLooksAtTheArenaCentre_FromBehindTheNearSide_AtTheRequestedPitch()
        {
            StageFraming.Result r = StageFraming.Compute(HalfXm, HalfYm, 16f / 9f, Pitch, Fov, Margin);
            Vector3 forward = r.Rotation * Vector3.forward;

            Assert.Less(r.Position.z, 0f, "camera on the −Z side, looking +Z");
            Assert.Greater(r.Position.y, 0f);
            Assert.AreEqual(0f, r.Position.x, 1e-4f, "centred on X");
            Assert.AreEqual(Pitch, Mathf.Asin(-forward.y) * Mathf.Rad2Deg, 1e-2f);
            // The ray along forward hits the ground plane at the arena centre.
            float t = -r.Position.y / forward.y;
            Vector3 hit = r.Position + forward * t;
            Assert.AreEqual(0f, hit.x, 1e-3f);
            Assert.AreEqual(0f, hit.z, 1e-3f);
            Assert.AreEqual(r.Distance, t, 1e-3f);
        }

        [Test]
        public void NarrowerViewports_PullTheCameraBack()
        {
            float wide = StageFraming.Compute(HalfXm, HalfYm, 21f / 9f, Pitch, Fov, Margin).Distance;
            float normal = StageFraming.Compute(HalfXm, HalfYm, 16f / 9f, Pitch, Fov, Margin).Distance;
            float portrait = StageFraming.Compute(HalfXm, HalfYm, 9f / 16f, Pitch, Fov, Margin).Distance;
            Assert.LessOrEqual(wide, normal);
            Assert.Less(normal, portrait);
        }

        [Test]
        public void BiggerArena_PullsTheCameraBack()
        {
            float small = StageFraming.Compute(HalfXm, HalfYm, 16f / 9f, Pitch, Fov, Margin).Distance;
            float big = StageFraming.Compute(HalfXm * 2f, HalfYm * 2f, 16f / 9f, Pitch, Fov, Margin).Distance;
            Assert.Greater(big, small);
        }

        [Test]
        public void BadInputs_StayFiniteAndInFront()
        {
            StageFraming.Result r = StageFraming.Compute(0f, -3f, float.NaN, float.NaN, 0f, float.NaN);
            Assert.IsFalse(float.IsNaN(r.Distance) || float.IsInfinity(r.Distance));
            Assert.Greater(r.Distance, 0f);

            r = StageFraming.Compute(HalfXm, HalfYm, -1f, 500f, 500f, 5f); // aspect ≤ 0 → 16:9, pitch / fov / margin clamped
            Assert.IsFalse(float.IsNaN(r.Position.x) || float.IsNaN(r.Position.y) || float.IsNaN(r.Position.z));
            Assert.Greater(r.Distance, 0f);
        }
    }
}
