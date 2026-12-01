using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Meta;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// One token projected to screen space for picking (meta-ui spec §7.1).
    /// Pickable = false for non-selectable tokens and tokens behind the camera.
    /// </summary>
    public struct PickCandidate
    {
        public Vector2 Screen;
        public bool Pickable;

        public PickCandidate(Vector2 screen, bool pickable)
        {
            Screen = screen;
            Pickable = pickable;
        }
    }

    /// <summary>
    /// Pure math behind FormationField (meta-ui spec §7.1/§7.4) — no scene
    /// access, so EditMode tests cover it directly. The field works in the
    /// stage root's LOCAL space: sim XY &lt;-&gt; root-local XZ via SimWorld, then
    /// root local &lt;-&gt; world via the root's matrices (Lobby stage sits away
    /// from the origin; the Match scene uses identity).
    /// </summary>
    public static class FormationMath
    {
        private const float ParallelEpsilon = 1e-6f;

        /// <summary>
        /// Index of the pickable candidate nearest to <paramref name="pointer"/>
        /// within <paramref name="radiusPx"/> (inclusive), or -1. Ties keep the
        /// lower index (registration order) — deterministic. No allocation.
        /// </summary>
        public static int PickNearest(IReadOnlyList<PickCandidate> candidates, Vector2 pointer, float radiusPx)
        {
            if (candidates == null || radiusPx < 0f) return -1;

            int best = -1;
            float bestSqr = radiusPx * radiusPx;
            for (int i = 0; i < candidates.Count; i++)
            {
                PickCandidate c = candidates[i];
                if (!c.Pickable) continue;
                float sqr = (c.Screen - pointer).sqrMagnitude;
                if (sqr <= bestSqr && (best < 0 || sqr < bestSqr))
                {
                    best = i;
                    bestSqr = sqr;
                }
            }
            return best;
        }

        /// <summary>
        /// Ray–plane intersection. false when the ray is parallel to the plane
        /// or the plane is behind the ray origin.
        /// </summary>
        public static bool TryIntersectPlane(Vector3 rayOrigin, Vector3 rayDirection, Vector3 planePoint,
            Vector3 planeNormal, out Vector3 hit)
        {
            float denom = Vector3.Dot(planeNormal, rayDirection);
            if (Mathf.Abs(denom) < ParallelEpsilon)
            {
                hit = default;
                return false;
            }

            float t = Vector3.Dot(planePoint - rayOrigin, planeNormal) / denom;
            if (t < 0f)
            {
                hit = default;
                return false;
            }

            hit = rayOrigin + rayDirection * t;
            return true;
        }

        /// <summary>
        /// Sim XY -&gt; world: root-local XZ (+ ground height sampled in root-local
        /// coordinates — v1 flat) transformed by the root's local-to-world matrix.
        /// </summary>
        public static Vector3 SimToWorld(Matrix4x4 rootLocalToWorld, SimVec2 sim, float scale, IGroundHeightSampler ground)
        {
            return rootLocalToWorld.MultiplyPoint3x4(SimWorld.ToWorld(sim, scale, ground));
        }

        /// <summary>World -&gt; sim XY (height dropped) via the root's world-to-local matrix.</summary>
        public static SimVec2 WorldToSim(Matrix4x4 rootWorldToLocal, Vector3 world, float scale)
        {
            return SimWorld.FromWorld(rootWorldToLocal.MultiplyPoint3x4(world), scale);
        }

        /// <summary>
        /// Pointer ray ∩ the stage ground plane, returned in ROOT-LOCAL space.
        /// The plane is the root's local XZ plane lifted to
        /// <paramref name="groundHeightLocal"/>; its world normal is the
        /// inverse-transpose of local up (correct under any root rotation/scale).
        /// false = ray parallel to / pointing away from the ground.
        /// </summary>
        public static bool TryRayToRootLocal(Vector3 rayOrigin, Vector3 rayDirection, Matrix4x4 rootLocalToWorld,
            Matrix4x4 rootWorldToLocal, float groundHeightLocal, out Vector3 hitLocal)
        {
            Vector3 planePoint = rootLocalToWorld.MultiplyPoint3x4(new Vector3(0f, groundHeightLocal, 0f));
            Vector3 planeNormal = rootWorldToLocal.transpose.MultiplyVector(Vector3.up).normalized;

            if (!TryIntersectPlane(rayOrigin, rayDirection, planePoint, planeNormal, out Vector3 hitWorld))
            {
                hitLocal = default;
                return false;
            }
            hitLocal = rootWorldToLocal.MultiplyPoint3x4(hitWorld);
            return true;
        }

        /// <summary>
        /// The whole drag path (meta-ui spec §7.1): pointer ray -&gt; ground plane
        /// in root space -&gt; + grab offset (root-local XZ) -&gt; sim XY -&gt; zone
        /// clamp (when <paramref name="zone"/> has a value). Allocation-free.
        /// </summary>
        public static bool TryRayToSim(Vector3 rayOrigin, Vector3 rayDirection, Matrix4x4 rootLocalToWorld,
            Matrix4x4 rootWorldToLocal, float groundHeightLocal, Vector3 grabOffsetLocal, float scale,
            PlayerZone? zone, out SimVec2 sim)
        {
            if (!TryRayToRootLocal(rayOrigin, rayDirection, rootLocalToWorld, rootWorldToLocal, groundHeightLocal,
                    out Vector3 hitLocal))
            {
                sim = default;
                return false;
            }

            Vector3 local = hitLocal + new Vector3(grabOffsetLocal.x, 0f, grabOffsetLocal.z);
            sim = SimWorld.FromWorld(local, scale);
            if (zone.HasValue) sim = ClampToZone(sim, zone.Value);
            return true;
        }

        /// <summary>Grab offset at press: token root-local XZ minus the pointer's plane hit (no snap to the finger).</summary>
        public static Vector3 GrabOffsetLocal(Matrix4x4 rootWorldToLocal, Vector3 tokenWorld, Vector3 hitLocal)
        {
            Vector3 tokenLocal = rootWorldToLocal.MultiplyPoint3x4(tokenWorld);
            return new Vector3(tokenLocal.x - hitLocal.x, 0f, tokenLocal.z - hitLocal.z);
        }

        /// <summary>Inside the player zone, edges inclusive (meta-ui §8.3: outside = drop removes / is rejected).</summary>
        public static bool IsInZone(SimVec2 sim, PlayerZone zone)
        {
            return sim.X >= Mathf.Min(zone.XMin, zone.XMax) && sim.X <= Mathf.Max(zone.XMin, zone.XMax)
                && sim.Y >= Mathf.Min(zone.YMin, zone.YMax) && sim.Y <= Mathf.Max(zone.YMin, zone.YMax);
        }

        private const int MaxRingSamples = 256;

        /// <summary>
        /// Overlap avoidance on drop (meta-ui §8.3, Formation_MinSpacing). If no
        /// point in <paramref name="others"/> is closer than <paramref name="minSpacing"/>
        /// → <paramref name="drop"/> as is. Otherwise search rings around the drop at
        /// increasing radius (step = minSpacing / 4; angular samples ≈ one per step of
        /// arc, fixed order from +X counter-clockwise → deterministic) and take the
        /// first point that is inside the zone and ≥ minSpacing from every other —
        /// i.e. the nearest valid point to step accuracy. None → drop (returns false).
        /// Allocation-free. Callers exclude the moving hero from <paramref name="others"/>.
        /// </summary>
        public static bool ResolveNonOverlapping(SimVec2 drop, IReadOnlyList<SimVec2> others, float minSpacing,
            PlayerZone zone, out SimVec2 result) =>
            ResolveNonOverlapping(drop, others, minSpacing, zone, null, out result);

        /// <summary>
        /// Map-aware overlap avoidance (map-terrain §6.4 ✅N8 rule 3): the same search, and every candidate — the drop
        /// itself included — must also not be on a blocked cell (team 0, <see cref="PlacementRules.IsBlocked"/>).
        /// Callers move a blocked drop first (<see cref="PlacementRules.RelocateIfBlocked"/>), so the drop is normally
        /// free here. <paramref name="map"/> null (or no obstacles) = exactly the map-less overload (Lobby DeckEdit).
        /// Not found → the drop (returns false). <paramref name="minSpacing"/> ≤ 0 → the drop unchanged (no search).
        /// </summary>
        public static bool ResolveNonOverlapping(SimVec2 drop, IReadOnlyList<SimVec2> others, float minSpacing,
            PlayerZone zone, SimMap map, out SimVec2 result)
        {
            result = drop;
            if (minSpacing <= 0f) return true;

            bool hasOthers = others != null && others.Count > 0;
            float minSqr = minSpacing * minSpacing;
            if ((!hasOthers || IsClear(drop, others, minSqr)) && !PlacementRules.IsBlocked(map, drop, 0)) return true;

            float step = minSpacing * 0.25f;
            float width = Mathf.Abs(zone.XMax - zone.XMin);
            float height = Mathf.Abs(zone.YMax - zone.YMin);
            float maxRadius = Mathf.Sqrt(width * width + height * height);

            for (float r = step; r <= maxRadius + step; r += step)
            {
                int samples = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI * r / step), 8, MaxRingSamples);
                for (int i = 0; i < samples; i++)
                {
                    float angle = 2f * Mathf.PI * i / samples;
                    var p = new SimVec2(drop.X + Mathf.Cos(angle) * r, drop.Y + Mathf.Sin(angle) * r);
                    if (!IsInZone(p, zone) || (hasOthers && !IsClear(p, others, minSqr)) ||
                        PlacementRules.IsBlocked(map, p, 0)) continue;
                    result = p;
                    return true;
                }
            }
            return false; // crowded: keep the drop point
        }

        private static bool IsClear(SimVec2 p, IReadOnlyList<SimVec2> others, float minSqr)
        {
            for (int i = 0; i < others.Count; i++)
            {
                if (SimVec2.SqrDistance(p, others[i]) < minSqr) return false;
            }
            return true;
        }

        /// <summary>Clamp into the player placement zone (meta-ui spec §3.1).</summary>
        public static SimVec2 ClampToZone(SimVec2 sim, PlayerZone zone)
        {
            return new SimVec2(zone.ClampX(sim.X), zone.ClampY(sim.Y));
        }
    }
}
