using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Match;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui S4 — FormationMath (the pure part of FormationField): screen-space
    /// nearest pick, ray–plane intersection, root-local &lt;-&gt; sim round trip with
    /// a non-identity root (lobby stage away from the origin), zone clamp.
    /// </summary>
    public class FormationMathTests
    {
        private const float Eps = 1e-3f;

        [Test]
        public void PickNearest_PicksClosestWithinRadius()
        {
            var c = new List<PickCandidate>
            {
                new(new Vector2(100, 100), true),
                new(new Vector2(130, 100), true),
                new(new Vector2(500, 500), true),
            };
            Assert.AreEqual(1, FormationMath.PickNearest(c, new Vector2(125, 100), 60f));
        }

        [Test]
        public void PickNearest_RadiusCutOff_ReturnsMinusOne()
        {
            var c = new List<PickCandidate> { new(new Vector2(100, 100), true) };
            Assert.AreEqual(-1, FormationMath.PickNearest(c, new Vector2(161, 100), 60f));
            Assert.AreEqual(0, FormationMath.PickNearest(c, new Vector2(160, 100), 60f)); // inclusive edge
        }

        [Test]
        public void PickNearest_SkipsNonPickable()
        {
            var c = new List<PickCandidate>
            {
                new(new Vector2(100, 100), false), // enemy preview / behind camera
                new(new Vector2(140, 100), true),
            };
            Assert.AreEqual(1, FormationMath.PickNearest(c, new Vector2(100, 100), 60f));
        }

        [Test]
        public void PickNearest_TieKeepsLowerIndex()
        {
            var c = new List<PickCandidate>
            {
                new(new Vector2(90, 100), true),
                new(new Vector2(110, 100), true),
            };
            Assert.AreEqual(0, FormationMath.PickNearest(c, new Vector2(100, 100), 60f));
        }

        [Test]
        public void PickNearest_EmptyOrNull_MinusOne()
        {
            Assert.AreEqual(-1, FormationMath.PickNearest(new List<PickCandidate>(), Vector2.zero, 60f));
            Assert.AreEqual(-1, FormationMath.PickNearest(null, Vector2.zero, 60f));
        }

        [Test]
        public void TryIntersectPlane_HitsGround()
        {
            bool ok = FormationMath.TryIntersectPlane(new Vector3(1, 10, 2), Vector3.down, Vector3.zero, Vector3.up,
                out Vector3 hit);
            Assert.IsTrue(ok);
            Assert.AreEqual(1f, hit.x, Eps);
            Assert.AreEqual(0f, hit.y, Eps);
            Assert.AreEqual(2f, hit.z, Eps);
        }

        [Test]
        public void TryIntersectPlane_ParallelOrBehind_False()
        {
            Assert.IsFalse(FormationMath.TryIntersectPlane(new Vector3(0, 5, 0), Vector3.forward, Vector3.zero,
                Vector3.up, out _));
            Assert.IsFalse(FormationMath.TryIntersectPlane(new Vector3(0, 5, 0), Vector3.up, Vector3.zero,
                Vector3.up, out _));
        }

        [Test]
        public void SimWorld_RoundTrip_NonIdentityRoot()
        {
            // Lobby stage: root at world X=+100, rotated 30° around Y.
            Matrix4x4 localToWorld = Matrix4x4.TRS(new Vector3(100f, 0f, 0f), Quaternion.Euler(0f, 30f, 0f), Vector3.one);
            Matrix4x4 worldToLocal = localToWorld.inverse;
            var sim = new SimVec2(-600f, 350f);

            Vector3 world = FormationMath.SimToWorld(localToWorld, sim, 0.01f, new FlatGround());
            SimVec2 back = FormationMath.WorldToSim(worldToLocal, world, 0.01f);

            Assert.AreEqual(sim.X, back.X, 0.05f);
            Assert.AreEqual(sim.Y, back.Y, 0.05f);
            Assert.AreNotEqual(-6f, world.x, "world position must include the root transform");
        }

        [Test]
        public void SimToWorld_IdentityRoot_MatchesSimWorld()
        {
            var sim = new SimVec2(-200f, 700f);
            Vector3 world = FormationMath.SimToWorld(Matrix4x4.identity, sim, 0.01f, new FlatGround(0.5f));
            Assert.AreEqual(-2f, world.x, Eps);
            Assert.AreEqual(0.5f, world.y, Eps); // ground height seam
            Assert.AreEqual(7f, world.z, Eps);
        }

        // ── Drag path (TryRayToSim) with the lobby-stage root: X=+100, rotated 30° around Y ──

        private static readonly Matrix4x4 StageL2W =
            Matrix4x4.TRS(new Vector3(100f, 0f, 0f), Quaternion.Euler(0f, 30f, 0f), Vector3.one);
        private static readonly Matrix4x4 StageW2L = StageL2W.inverse;
        private static readonly PlayerZone Zone = new(-1000f, -200f, -700f, 700f);

        // A ray from an arbitrary camera point through the world position of `target`.
        private static (Vector3 origin, Vector3 dir) RayThrough(SimVec2 target, float groundY = 0f)
        {
            Vector3 world = FormationMath.SimToWorld(StageL2W, target, 0.01f, new FlatGround(groundY));
            Vector3 origin = world + new Vector3(-7f, 12f, 4f);
            return (origin, (world - origin).normalized);
        }

        [Test]
        public void TryRayToSim_NonIdentityRoot_RecoversSimPoint()
        {
            var target = new SimVec2(-600f, 350f);
            (Vector3 o, Vector3 d) = RayThrough(target);

            Assert.IsTrue(FormationMath.TryRayToSim(o, d, StageL2W, StageW2L, 0f, Vector3.zero, 0.01f, Zone,
                out SimVec2 sim));
            Assert.AreEqual(target.X, sim.X, 0.05f);
            Assert.AreEqual(target.Y, sim.Y, 0.05f);
        }

        [Test]
        public void TryRayToSim_GroundHeightOffset_StillRecovers()
        {
            var target = new SimVec2(-400f, -100f);
            (Vector3 o, Vector3 d) = RayThrough(target, groundY: 0.5f);

            Assert.IsTrue(FormationMath.TryRayToSim(o, d, StageL2W, StageW2L, 0.5f, Vector3.zero, 0.01f, null,
                out SimVec2 sim));
            Assert.AreEqual(target.X, sim.X, 0.05f);
            Assert.AreEqual(target.Y, sim.Y, 0.05f);
        }

        [Test]
        public void TryRayToSim_GrabOffset_AppliedInRootLocal()
        {
            var target = new SimVec2(-600f, 0f);
            (Vector3 o, Vector3 d) = RayThrough(target);

            // +0.5 m local X = +50 sim X (scale 0.01), regardless of the root's rotation.
            Assert.IsTrue(FormationMath.TryRayToSim(o, d, StageL2W, StageW2L, 0f, new Vector3(0.5f, 9f, 0f), 0.01f,
                Zone, out SimVec2 sim));
            Assert.AreEqual(-550f, sim.X, 0.05f);
            Assert.AreEqual(0f, sim.Y, 0.05f);
        }

        [Test]
        public void TryRayToSim_ClampsToZone()
        {
            (Vector3 o, Vector3 d) = RayThrough(new SimVec2(300f, 900f)); // enemy side, beyond Y max

            Assert.IsTrue(FormationMath.TryRayToSim(o, d, StageL2W, StageW2L, 0f, Vector3.zero, 0.01f, Zone,
                out SimVec2 sim));
            Assert.AreEqual(-200f, sim.X, 0.05f);
            Assert.AreEqual(700f, sim.Y, 0.05f);
        }

        [Test]
        public void TryRayToSim_RayAwayFromGround_False()
        {
            Assert.IsFalse(FormationMath.TryRayToSim(new Vector3(100f, 5f, 0f), Vector3.up, StageL2W, StageW2L, 0f,
                Vector3.zero, 0.01f, Zone, out _));
        }

        [Test]
        public void GrabOffset_ThenDrag_KeepsTokenUnderFinger()
        {
            // Press 0.3 m (local) beside the token, then drag with the same ray: the token stays put.
            var token = new SimVec2(-500f, 200f);
            Vector3 tokenWorld = FormationMath.SimToWorld(StageL2W, token, 0.01f, null);
            var pressSim = new SimVec2(-470f, 200f);
            (Vector3 o, Vector3 d) = RayThrough(pressSim);

            Assert.IsTrue(FormationMath.TryRayToRootLocal(o, d, StageL2W, StageW2L, 0f, out Vector3 hitLocal));
            Vector3 offset = FormationMath.GrabOffsetLocal(StageW2L, tokenWorld, hitLocal);

            Assert.IsTrue(FormationMath.TryRayToSim(o, d, StageL2W, StageW2L, 0f, offset, 0.01f, Zone, out SimVec2 sim));
            Assert.AreEqual(token.X, sim.X, 0.05f);
            Assert.AreEqual(token.Y, sim.Y, 0.05f);
        }

        // ── FormationField screen/ray → sim (list → field drop path) ──────

        [Test]
        public void Field_TryRayToSim_NonIdentityRoot_RecoversAndClamps()
        {
            var rootGo = new GameObject("StageRoot");
            var fieldGo = new GameObject("Field");
            try
            {
                rootGo.transform.SetPositionAndRotation(new Vector3(100f, 0f, 0f), Quaternion.Euler(0f, 30f, 0f));
                FormationField field = fieldGo.AddComponent<FormationField>();
                field.Configure(rootGo.transform, 0.01f, new FlatGround());
                field.SetZone(Zone);

                var target = new SimVec2(-700f, -250f);
                (Vector3 o, Vector3 d) = RayThrough(target);
                Assert.IsTrue(field.TryRayToSim(new Ray(o, d), out SimVec2 sim));
                Assert.AreEqual(target.X, sim.X, 0.05f);
                Assert.AreEqual(target.Y, sim.Y, 0.05f);

                // Outside the zone: NOT clamped (§8.3 — the screen removes / rejects instead).
                (o, d) = RayThrough(new SimVec2(500f, -1200f));
                Assert.IsTrue(field.TryRayToSim(new Ray(o, d), out sim));
                Assert.AreEqual(500f, sim.X, 0.05f);
                Assert.AreEqual(-1200f, sim.Y, 0.05f);
                Assert.IsFalse(field.IsInZone(sim));
                Assert.IsTrue(field.IsInZone(target));

                Assert.IsFalse(field.TryScreenToSim(Vector2.zero, out _), "no camera → false");
            }
            finally
            {
                Object.DestroyImmediate(fieldGo);
                Object.DestroyImmediate(rootGo);
            }
        }

        // ── Zone membership + overlap avoidance (meta-ui §8.3) ───────────

        [Test]
        public void IsInZone_EdgesInclusive()
        {
            Assert.IsTrue(FormationMath.IsInZone(new SimVec2(-600f, 0f), Zone));
            Assert.IsTrue(FormationMath.IsInZone(new SimVec2(-200f, 700f), Zone), "corner counts as inside");
            Assert.IsTrue(FormationMath.IsInZone(new SimVec2(-1000f, -700f), Zone));
            Assert.IsFalse(FormationMath.IsInZone(new SimVec2(-199.9f, 0f), Zone));
            Assert.IsFalse(FormationMath.IsInZone(new SimVec2(-600f, 700.1f), Zone));
            Assert.IsFalse(FormationMath.IsInZone(new SimVec2(300f, 0f), Zone));
        }

        [Test]
        public void Resolve_NoConflict_ReturnsDrop()
        {
            var others = new List<SimVec2> { new(-800f, 0f) };
            var drop = new SimVec2(-500f, 0f);
            Assert.IsTrue(FormationMath.ResolveNonOverlapping(drop, others, 80f, Zone, out SimVec2 r));
            Assert.AreEqual(drop.X, r.X);
            Assert.AreEqual(drop.Y, r.Y);

            Assert.IsTrue(FormationMath.ResolveNonOverlapping(drop, new List<SimVec2>(), 80f, Zone, out r));
            Assert.AreEqual(drop.X, r.X);
        }

        [Test]
        public void Resolve_Conflict_NearestValid_SpacedAndInZone()
        {
            var others = new List<SimVec2> { new(-500f, 0f), new(-500f, 150f) };
            var drop = new SimVec2(-490f, 10f); // 14 from the first other

            Assert.IsTrue(FormationMath.ResolveNonOverlapping(drop, others, 80f, Zone, out SimVec2 r));
            Assert.IsTrue(FormationMath.IsInZone(r, Zone));
            foreach (SimVec2 o in others)
            {
                Assert.GreaterOrEqual(SimVec2.Distance(r, o), 80f - 1e-3f, "keeps min spacing");
            }
            // Nearest valid point is ≈ 66 away (80 − 14); ring search is accurate to one step (20).
            Assert.LessOrEqual(SimVec2.Distance(r, drop), 66f + 20f + 1e-3f);
        }

        [Test]
        public void Resolve_NearZoneEdge_StaysInside()
        {
            var others = new List<SimVec2> { new(-210f, 0f) };
            var drop = new SimVec2(-205f, 0f); // conflict right at the front edge
            Assert.IsTrue(FormationMath.ResolveNonOverlapping(drop, others, 80f, Zone, out SimVec2 r));
            Assert.IsTrue(FormationMath.IsInZone(r, Zone));
            Assert.GreaterOrEqual(SimVec2.Distance(r, others[0]), 80f - 1e-3f);
        }

        [Test]
        public void Resolve_Crowded_ReturnsDrop()
        {
            var tiny = new PlayerZone(-210f, -200f, -5f, 5f);
            var others = new List<SimVec2> { new(-205f, 0f) };
            var drop = new SimVec2(-204f, 1f);
            Assert.IsFalse(FormationMath.ResolveNonOverlapping(drop, others, 80f, tiny, out SimVec2 r));
            Assert.AreEqual(drop.X, r.X);
            Assert.AreEqual(drop.Y, r.Y);
        }

        [Test]
        public void Resolve_IsDeterministic()
        {
            var others = new List<SimVec2> { new(-500f, 0f), new(-420f, 40f), new(-560f, -60f) };
            var drop = new SimVec2(-495f, 5f);
            FormationMath.ResolveNonOverlapping(drop, others, 80f, Zone, out SimVec2 a);
            FormationMath.ResolveNonOverlapping(drop, others, 80f, Zone, out SimVec2 b);
            Assert.AreEqual(a.X, b.X);
            Assert.AreEqual(a.Y, b.Y);
        }

        // Esc / hide / dispose during a relocation = back to the pre-drag spot (user 2026-10-07).
        [Test]
        public void Field_CancelDrag_RestoresPreDragPosition()
        {
            var fieldGo = new GameObject("Field");
            var tokenGo = new GameObject("Token");
            try
            {
                FormationField field = fieldGo.AddComponent<FormationField>();
                var start = new Vector3(-5f, 0f, 2f);
                tokenGo.transform.position = start;
                field.AddToken("h1", tokenGo.transform, draggable: true);

                Assert.IsTrue(field.BeginRelocationForTest("h1", new Vector3(3f, 0f, -4f)));
                Assert.IsTrue(field.IsRelocating);
                Assert.AreEqual("h1", field.RelocatingHeroId);

                field.CancelDrag(restorePosition: true);
                Assert.IsFalse(field.IsRelocating);
                Assert.AreEqual(start, tokenGo.transform.position, "pawn back where the drag started");

                // restorePosition: false leaves it where it was dragged.
                Assert.IsTrue(field.BeginRelocationForTest("h1", new Vector3(1f, 0f, 1f)));
                field.CancelDrag(restorePosition: false);
                Assert.AreEqual(new Vector3(1f, 0f, 1f), tokenGo.transform.position);
            }
            finally
            {
                Object.DestroyImmediate(tokenGo);
                Object.DestroyImmediate(fieldGo);
            }
        }

        [Test]
        public void Field_NonDraggableToken_CannotRelocate()
        {
            var fieldGo = new GameObject("Field");
            var tokenGo = new GameObject("Token");
            try
            {
                FormationField field = fieldGo.AddComponent<FormationField>();
                field.AddToken("h1", tokenGo.transform, draggable: false); // TacticEdit HeroView token
                Assert.IsFalse(field.BeginRelocationForTest("h1", Vector3.one));
                Assert.IsFalse(field.IsRelocating);
            }
            finally
            {
                Object.DestroyImmediate(tokenGo);
                Object.DestroyImmediate(fieldGo);
            }
        }

        [Test]
        public void ClampToZone_ClampsBothAxes()
        {
            var zone = new PlayerZone(-1000f, -200f, -700f, 700f);
            SimVec2 c = FormationMath.ClampToZone(new SimVec2(50f, -900f), zone);
            Assert.AreEqual(-200f, c.X, Eps);
            Assert.AreEqual(-700f, c.Y, Eps);

            SimVec2 inside = FormationMath.ClampToZone(new SimVec2(-500f, 100f), zone);
            Assert.AreEqual(-500f, inside.X, Eps);
            Assert.AreEqual(100f, inside.Y, Eps);
        }
    }
}
