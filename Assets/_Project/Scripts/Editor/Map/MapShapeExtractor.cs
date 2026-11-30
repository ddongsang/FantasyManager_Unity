using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Match;
using UnityEngine;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// Collider → obstacle footprint (map-terrain §5.1). The shape comes from the ONE collider on the obstacle's
    /// GameObject or a child:
    /// BoxCollider → 4-vertex polygon (ground projection, Y-axis rotation only; a tilt is ignored + Warn);
    /// vertical CapsuleCollider / SphereCollider → circle (radius = collider radius × the larger of |scale.x|, |scale.z|);
    /// lying CapsuleCollider (direction X/Z) → Error (✅G5); any other collider → Error; none → Error.
    /// Coordinates go through <see cref="SimWorld.FromWorld"/> (height dropped), rounded to 3 decimals so the JSON is
    /// stable across machines. Nothing here is used by the sim at run time.
    /// </summary>
    public static class MapShapeExtractor
    {
        /// <summary>Match scene sim → world scale (<c>SimWorld</c> scale, view-only).</summary>
        public const float SimToWorldScale = 0.01f;

        /// <summary>Decimal places kept in the exported coordinates (internal, diff stability).</summary>
        private const int Decimals = 3;

        // |transform.up.y| below this = tilted (not a pure Y rotation).
        private const float UprightDot = 0.99999f;

        /// <summary>True when the GameObject and all its ancestors (up to the hierarchy root) are active (§5.2 — inactive obstacles are skipped).</summary>
        public static bool IsActiveInHierarchyChain(GameObject go)
        {
            for (Transform t = go != null ? go.transform : null; t != null; t = t.parent)
            {
                if (!t.gameObject.activeSelf) return false;
            }
            return go != null;
        }

        /// <summary>
        /// Extracts one obstacle. Returns false (and appends to <paramref name="errors"/>) when no footprint can be taken;
        /// notes that do not block go to <paramref name="warnings"/>. <paramref name="label"/> prefixes every message.
        /// </summary>
        public static bool TryExtract(MapObstacle obstacle, float scale, string label,
            out MapObstacleData data, List<string> errors, List<string> warnings)
        {
            data = null;
            if (obstacle == null)
            {
                errors.Add($"{label}: null obstacle");
                return false;
            }

            // §5.1 R2: count enabled colliders on active GameObjects, excluding those owned by a nested MapObstacle.
            Collider c = null;
            int count = 0;
            foreach (Collider candidate in obstacle.GetComponentsInChildren<Collider>(false))
            {
                if (!candidate.enabled) continue;
                if (candidate.GetComponentInParent<MapObstacle>(true) != obstacle) continue;
                if (count == 0) c = candidate;
                count++;
            }
            if (count == 0)
            {
                errors.Add($"{label}: no collider on the obstacle or its children (enabled ones only; needs exactly one).");
                return false;
            }
            if (count > 1)
            {
                errors.Add($"{label}: {count} enabled colliders found (needs exactly one footprint collider).");
                return false;
            }

            Transform tr = c.transform;
            Vector3 lossy = tr.lossyScale;

            switch (c)
            {
                case BoxCollider box:
                    return TryExtractBox(box, tr, lossy, scale, label, out data, errors, warnings);

                case SphereCollider sphere:
                {
                    float r = sphere.radius * Math.Max(Math.Abs(lossy.x), Math.Abs(lossy.z));
                    SimVec2 centre = SimWorld.FromWorld(tr.TransformPoint(sphere.center), scale);
                    data = Circle(centre.X, centre.Y, r / scale);
                    return true;
                }

                case CapsuleCollider capsule:
                {
                    if (capsule.direction != 1)
                    {
                        errors.Add($"{label}: CapsuleCollider lies on its side (direction {(capsule.direction == 0 ? "X" : "Z")}) — " +
                                   "its ground projection is not a circle (use a vertical capsule, a Box or a Sphere).");
                        return false;
                    }
                    if (Mathf.Abs(tr.up.y) < UprightDot)
                        warnings.Add($"{label}: CapsuleCollider transform is tilted — the tilt is ignored (footprint = vertical capsule circle).");

                    float r = capsule.radius * Math.Max(Math.Abs(lossy.x), Math.Abs(lossy.z));
                    SimVec2 centre = SimWorld.FromWorld(tr.TransformPoint(capsule.center), scale);
                    data = Circle(centre.X, centre.Y, r / scale);
                    return true;
                }

                default:
                    errors.Add($"{label}: unsupported collider type {c.GetType().Name} (Box, Sphere and vertical Capsule only).");
                    return false;
            }
        }

        private static bool TryExtractBox(BoxCollider box, Transform tr, Vector3 lossy, float scale, string label,
            out MapObstacleData data, List<string> errors, List<string> warnings)
        {
            data = null;
            if (tr.up.y < UprightDot)
                warnings.Add($"{label}: BoxCollider is rotated off the Y axis — only the Y rotation is used (ground projection).");

            // Ground axes of a pure Y rotation: right = (cosθ, −sinθ) in (x, z). Taken from the projected right vector.
            Vector3 right = tr.right;
            float rl = (float)Math.Sqrt(right.x * right.x + right.z * right.z);
            if (rl < 1e-4f)
            {
                errors.Add($"{label}: BoxCollider is rotated so far off the Y axis that its X axis is vertical — cannot take a ground footprint.");
                return false;
            }
            float ax = right.x / rl, az = right.z / rl;   // box X axis on the ground (world x, z)
            float fx = -az, fz = ax;                       // box Z axis (forward) for a pure Y rotation

            float hx = Math.Abs(box.size.x * lossy.x) * 0.5f;
            float hz = Math.Abs(box.size.z * lossy.z) * 0.5f;
            Vector3 centre = tr.TransformPoint(box.center);

            // Corners in world XZ (y dropped by FromWorld): centre ± hx·axis ± hz·forward.
            var xy = new float[8];
            int k = 0;
            for (int sz = -1; sz <= 1; sz += 2)
            {
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    var w = new Vector3(
                        centre.x + sx * hx * ax + sz * hz * fx,
                        0f,
                        centre.z + sx * hx * az + sz * hz * fz);
                    SimVec2 p = SimWorld.FromWorld(w, scale);
                    xy[k++] = p.X;
                    xy[k++] = p.Y;
                }
            }
            // Order above: (−,−) (+,−) (−,+) (+,+) → swap the last two so the loop goes around the rectangle.
            (xy[4], xy[6]) = (xy[6], xy[4]);
            (xy[5], xy[7]) = (xy[7], xy[5]);

            data = Polygon(xy);
            return true;
        }

        public static MapObstacleData Circle(float cx, float cy, float radius) => new MapObstacleData
        {
            Shape = MapObstacleData.ShapeCircle,
            Points = new List<float>(),
            CX = Round(cx),
            CY = Round(cy),
            Radius = Round(radius),
        };

        /// <summary>Polygon from interleaved x,y values (any winding — <see cref="MapMirrorSnap"/> normalizes it).</summary>
        public static MapObstacleData Polygon(float[] xy)
        {
            var points = new List<float>(xy.Length);
            for (int i = 0; i < xy.Length; i++) points.Add(Round(xy[i]));
            return new MapObstacleData { Shape = MapObstacleData.ShapePolygon, Points = points };
        }

        /// <summary>Rounds to 3 decimals and folds −0 into +0 (stable JSON text).</summary>
        public static float Round(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return v;
            float r = (float)(Math.Round((double)v, Decimals, MidpointRounding.AwayFromZero));
            return r == 0f ? 0f : r;
        }
    }
}
