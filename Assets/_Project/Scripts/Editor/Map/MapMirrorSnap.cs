using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// Export-time normalization of a map's obstacle list (map-terrain §5.2, ✅G5). Pure function over the DTOs:
    /// 1. every polygon is reordered counter-clockwise with a fixed start vertex (smallest y, then smallest x) →
    ///    the same input always gives the same JSON (diff-stable);
    /// 2. mirror partners are found with <see cref="MapShape.FindMirrorPartners"/> (tolerance 1 sim unit) and made
    ///    EXACT: the partner whose centre X is smaller (left side) is the source and the other becomes its exact X
    ///    flip (vertex (−x, y), circle (−CX, CY, same Radius)); a self-paired shape (straddling X = 0) is symmetrized
    ///    (circle CX = 0; polygon: each mirrored vertex pair gets the mean |x| and mean y, a vertex at X≈0 gets x = 0);
    /// 3. shapes without a partner are left as they are (the validator rejects the map).
    /// Invalid shapes (rejected by MapShape.TryCreate*) are never touched by the pairing — the validator reports them.
    /// </summary>
    public static class MapMirrorSnap
    {
        public static void Apply(List<MapObstacleData> obstacles)
        {
            if (obstacles == null || obstacles.Count == 0) return;

            for (int i = 0; i < obstacles.Count; i++)
            {
                if (obstacles[i] != null && obstacles[i].Shape == MapObstacleData.ShapePolygon) NormalizePolygon(obstacles[i]);
            }

            var shapes = new List<MapShape>(obstacles.Count);
            var indexOf = new List<int>(obstacles.Count);
            for (int i = 0; i < obstacles.Count; i++)
            {
                if (TryBuild(obstacles[i], out MapShape shape))
                {
                    shapes.Add(shape);
                    indexOf.Add(i);
                }
            }

            int[] partner = MapShape.FindMirrorPartners(shapes, MapShape.MirrorTolerance);
            var done = new bool[shapes.Count];
            for (int a = 0; a < shapes.Count; a++)
            {
                if (done[a]) continue;
                int b = partner[a];
                done[a] = true;
                if (b == a)
                {
                    if (MapShape.IsMirrorPair(shapes[a], shapes[a], MapShape.MirrorTolerance))
                        SymmetrizeSelf(obstacles[indexOf[a]]);
                    continue;
                }

                done[b] = true;
                MapObstacleData da = obstacles[indexOf[a]];
                MapObstacleData db = obstacles[indexOf[b]];
                // Source = the left one (smaller centre X); an exact tie keeps the earlier list entry (a < b here).
                if (CentreX(db) < CentreX(da)) MirrorInto(db, da);
                else MirrorInto(da, db);
            }

            for (int i = 0; i < obstacles.Count; i++) CleanZeros(obstacles[i]);
        }

        /// <summary>Counter-clockwise order, start vertex = smallest y (then smallest x). Degenerate (zero area / &lt;3 points) lists are left alone.</summary>
        public static void NormalizePolygon(MapObstacleData o)
        {
            if (o == null || o.Points == null || o.Points.Count < 6 || o.Points.Count % 2 != 0) return;

            int n = o.Points.Count / 2;
            var xs = new float[n];
            var ys = new float[n];
            for (int k = 0; k < n; k++)
            {
                xs[k] = o.Points[2 * k];
                ys[k] = o.Points[2 * k + 1];
            }

            double area2 = 0.0;
            for (int k = 0; k < n; k++)
            {
                int k1 = (k + 1) % n;
                area2 += (double)xs[k] * ys[k1] - (double)xs[k1] * ys[k];
            }
            if (area2 < 0.0)
            {
                Array.Reverse(xs);
                Array.Reverse(ys);
            }

            int start = 0;
            for (int k = 1; k < n; k++)
            {
                if (ys[k] < ys[start] || (ys[k] == ys[start] && xs[k] < xs[start])) start = k;
            }

            o.Points.Clear();
            for (int s = 0; s < n; s++)
            {
                int k = (start + s) % n;
                o.Points.Add(xs[k]);
                o.Points.Add(ys[k]);
            }
        }

        private static bool TryBuild(MapObstacleData o, out MapShape shape)
        {
            shape = null;
            if (o == null) return false;
            if (o.Shape == MapObstacleData.ShapeCircle)
                return MapShape.TryCreateCircle(o.CX, o.CY, o.Radius, out shape, out _);
            if (o.Shape == MapObstacleData.ShapePolygon)
                return MapShape.TryCreatePolygon(o.Points != null ? o.Points.ToArray() : null, out shape, out _);
            return false;
        }

        private static float CentreX(MapObstacleData o)
        {
            if (o.Shape == MapObstacleData.ShapeCircle) return o.CX;
            int n = o.Points.Count / 2;
            double sum = 0.0;
            for (int k = 0; k < n; k++) sum += o.Points[2 * k];
            return (float)(sum / n);
        }

        // dst becomes the exact X flip of src.
        private static void MirrorInto(MapObstacleData src, MapObstacleData dst)
        {
            if (src.Shape == MapObstacleData.ShapeCircle)
            {
                dst.CX = -src.CX;
                dst.CY = src.CY;
                dst.Radius = src.Radius;
                return;
            }

            int n = src.Points.Count / 2;
            var points = new List<float>(src.Points.Count);
            for (int k = n - 1; k >= 0; k--)   // reversing keeps the flipped polygon counter-clockwise
            {
                points.Add(-src.Points[2 * k]);
                points.Add(src.Points[2 * k + 1]);
            }
            dst.Points = points;
            NormalizePolygon(dst);
        }

        private static void SymmetrizeSelf(MapObstacleData o)
        {
            if (o.Shape == MapObstacleData.ShapeCircle)
            {
                o.CX = 0f;
                return;
            }

            int n = o.Points.Count / 2;
            var xs = new float[n];
            var ys = new float[n];
            for (int k = 0; k < n; k++)
            {
                xs[k] = o.Points[2 * k];
                ys[k] = o.Points[2 * k + 1];
            }

            var nx = (float[])xs.Clone();
            var ny = (float[])ys.Clone();
            var used = new bool[n];
            float tol = MapShape.MirrorTolerance;
            for (int k = 0; k < n; k++)
            {
                if (used[k]) continue;
                int best = -1;
                float bestD = float.PositiveInfinity;
                for (int q = 0; q < n; q++)
                {
                    if (used[q]) continue;
                    float dx = -xs[k] - xs[q], dy = ys[k] - ys[q];
                    if (Math.Abs(dx) > tol || Math.Abs(dy) > tol) continue;
                    float d = dx * dx + dy * dy;
                    if (d < bestD)
                    {
                        bestD = d;
                        best = q;
                    }
                }
                if (best < 0) continue; // cannot happen for an IsMirrorPair(s, s) shape; leave as is

                used[k] = true;
                used[best] = true;
                if (best == k)
                {
                    nx[k] = 0f;   // vertex on the X = 0 axis
                    continue;
                }

                float m = (Math.Abs(xs[k]) + Math.Abs(xs[best])) * 0.5f;
                float y = (ys[k] + ys[best]) * 0.5f;
                bool kIsLeft = xs[k] < xs[best];
                nx[k] = kIsLeft ? -m : m;
                nx[best] = kIsLeft ? m : -m;
                ny[k] = y;
                ny[best] = y;
            }

            o.Points.Clear();
            for (int k = 0; k < n; k++)
            {
                o.Points.Add(nx[k]);
                o.Points.Add(ny[k]);
            }
            NormalizePolygon(o);
        }

        // −0 → +0 everywhere (negation of 0 gives −0, which JsonUtility would print as "-0").
        private static void CleanZeros(MapObstacleData o)
        {
            if (o == null) return;
            if (o.CX == 0f) o.CX = 0f;
            if (o.CY == 0f) o.CY = 0f;
            if (o.Radius == 0f) o.Radius = 0f;
            if (o.Points == null) return;
            for (int k = 0; k < o.Points.Count; k++)
            {
                if (o.Points[k] == 0f) o.Points[k] = 0f;
            }
        }
    }
}
