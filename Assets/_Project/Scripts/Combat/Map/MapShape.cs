using System;
using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>Obstacle footprint kind (map-terrain §3.2). Tightly coupled to <see cref="MapShape"/>, so inlined here.</summary>
    public enum MapShapeKind
    {
        Circle = 0,
        Polygon = 1,
    }

    /// <summary>
    /// One immutable obstacle footprint in sim coordinates (map-terrain §3.2): a circle, or a convex
    /// counter-clockwise polygon of 3~8 points. Every test is against the INFLATED shape (shape + hero radius R):
    /// circle <c>dist² ≤ (r + R)²</c>; polygon = point inside, or squared distance to some edge ≤ R².
    /// Only + − × ÷ and comparisons in the tests (§3.6); <c>Math.Sqrt</c> appears only in the push-out distance
    /// (movement finalization) and in the one-time edge normal at construction.
    /// Pure C#, no UnityEngine; allocation-free after construction.
    /// </summary>
    public sealed class MapShape
    {
        public const int MinPolygonPoints = 3;
        public const int MaxPolygonPoints = 8;

        public MapShapeKind Kind { get; }

        // Circle
        public float CenterX { get; }
        public float CenterY { get; }
        public float Radius { get; }

        // Polygon — vertices CCW; edge k = (k → k+1 mod n). Precomputed edge vectors, squared lengths, unit outward
        // normals (right-hand side of a CCW edge) and edge MIDPOINTS.
        // Mirror exactness (re-review MED-1): the X mirror of a CCW polygon is CCW with the vertex order reversed, so
        // a mirrored edge runs from the mirror of b to the mirror of a. Every per-edge test is anchored on the edge
        // midpoint m = (a + b)·0.5 (symmetric in a, b) with the projection parameter in [−0.5, 0.5]: then the mirrored
        // edge has e' = (ex, −ey), n' = (−nx, ny), m' = (−mx, my) bit-for-bit, and the signed distance, the inside
        // cross test and the closest point all come out exactly mirrored (IEEE + − × ÷ are sign-symmetric).
        private readonly float[] _xs;
        private readonly float[] _ys;
        private readonly float[] _ex;
        private readonly float[] _ey;
        private readonly float[] _len2;
        private readonly float[] _nx;
        private readonly float[] _ny;
        private readonly float[] _mx;
        private readonly float[] _my;

        // Un-inflated bounding box (both kinds) — cheap reject before the exact test.
        public float MinX { get; }
        public float MinY { get; }
        public float MaxX { get; }
        public float MaxY { get; }

        public int PointCount => _xs != null ? _xs.Length : 0;
        public float PointX(int k) => _xs[k];
        public float PointY(int k) => _ys[k];

        private MapShape(float cx, float cy, float r)
        {
            Kind = MapShapeKind.Circle;
            CenterX = cx;
            CenterY = cy;
            Radius = r;
            MinX = cx - r;
            MinY = cy - r;
            MaxX = cx + r;
            MaxY = cy + r;
        }

        private MapShape(float[] xs, float[] ys)
        {
            Kind = MapShapeKind.Polygon;
            int n = xs.Length;
            _xs = xs;
            _ys = ys;
            _ex = new float[n];
            _ey = new float[n];
            _len2 = new float[n];
            _nx = new float[n];
            _ny = new float[n];
            _mx = new float[n];
            _my = new float[n];

            float minX = xs[0], minY = ys[0], maxX = xs[0], maxY = ys[0];
            for (int k = 0; k < n; k++)
            {
                int k1 = k + 1 == n ? 0 : k + 1;
                float ex = (float)(xs[k1] - xs[k]);
                float ey = (float)(ys[k1] - ys[k]);
                float len2 = (float)(ex * ex + ey * ey);
                float len = (float)Math.Sqrt(len2);
                _ex[k] = ex;
                _ey[k] = ey;
                _len2[k] = len2;
                _nx[k] = (float)(ey / len);   // CCW → outward = right-hand normal (ey, −ex)
                _ny[k] = (float)(-ex / len);
                _mx[k] = (float)((float)(xs[k] + xs[k1]) * 0.5f);
                _my[k] = (float)((float)(ys[k] + ys[k1]) * 0.5f);

                if (xs[k] < minX) minX = xs[k];
                if (xs[k] > maxX) maxX = xs[k];
                if (ys[k] < minY) minY = ys[k];
                if (ys[k] > maxY) maxY = ys[k];
            }
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }

        /// <summary>
        /// Circle (finite centre, finite radius &gt; 0). False + reason otherwise. §3.1 ✅S5: this and
        /// <see cref="TryCreatePolygon"/> are THE shape check — the runtime (MapFactory) and the M2 MapValidator both
        /// call them, so "passes at export, rejected at run time" cannot happen.
        /// </summary>
        public static bool TryCreateCircle(float cx, float cy, float radius, out MapShape shape, out string error)
        {
            shape = null;
            if (!IsFinite(cx) || !IsFinite(cy) || !IsFinite(radius))
            {
                error = "circle has a non-finite value";
                return false;
            }
            if (!(radius > 0f))
            {
                error = $"circle radius {radius} <= 0";
                return false;
            }
            shape = new MapShape(cx, cy, radius);
            error = null;
            return true;
        }

        /// <summary>
        /// Polygon from interleaved x0,y0,x1,y1,… : 3~8 finite points, strictly convex (no collinear or repeated
        /// vertex) and counter-clockwise. False + reason otherwise (null / odd-length list, count outside 3~8, NaN or
        /// infinite coordinate, not strictly convex CCW). The array is copied. Shared with the M2 MapValidator (§8.1).
        /// </summary>
        public static bool TryCreatePolygon(float[] xy, out MapShape shape, out string error)
        {
            shape = null;
            if (xy == null || xy.Length % 2 != 0)
            {
                error = "polygon points must be x,y pairs";
                return false;
            }
            int n = xy.Length / 2;
            if (n < MinPolygonPoints || n > MaxPolygonPoints)
            {
                error = $"polygon has {n} points (needs {MinPolygonPoints}~{MaxPolygonPoints})";
                return false;
            }

            var xs = new float[n];
            var ys = new float[n];
            for (int k = 0; k < n; k++)
            {
                xs[k] = xy[2 * k];
                ys[k] = xy[2 * k + 1];
                if (!IsFinite(xs[k]) || !IsFinite(ys[k]))
                {
                    error = "polygon has a non-finite point";
                    return false;
                }
            }

            // Strictly convex + CCW: every consecutive edge pair turns left (cross > 0) AND the edge direction winds
            // exactly once (an all-left-turn pentagram winds twice).
            int windings = 0;
            for (int k = 0; k < n; k++)
            {
                int k1 = (k + 1) % n;
                int k2 = (k + 2) % n;
                float ax = (float)(xs[k1] - xs[k]), ay = (float)(ys[k1] - ys[k]);
                float bx = (float)(xs[k2] - xs[k1]), by = (float)(ys[k2] - ys[k1]);
                if (!((float)((float)(ax * by) - (float)(ay * bx)) > 0f))
                {
                    error = "polygon is not strictly convex counter-clockwise";
                    return false;
                }
                // Each left turn is < 180°, so a lower-half → upper-half direction change can only pass through
                // angle 0 (+X): counting those counts the windings, without trigonometry (§3.6).
                if (!IsUpperHalf(ax, ay) && IsUpperHalf(bx, by)) windings++;
            }
            if (windings != 1)
            {
                error = "polygon is not strictly convex counter-clockwise";
                return false;
            }

            shape = new MapShape(xs, ys);
            error = null;
            return true;
        }

        /// <summary>§3.7 / §8.1 mirror-pair tolerance: vertices / centre / radius within 1 sim unit after the X flip.</summary>
        public const float MirrorTolerance = 1f;

        /// <summary>
        /// §3.7 / §8.1 (re-review MED-2) — true when <paramref name="b"/> is the X mirror of <paramref name="a"/>:
        /// same kind; circle centre (−a.x, a.y) and radius within <paramref name="tolerance"/> per value; polygon same
        /// point count and every mirrored vertex (−x, y) of a matched one-to-one to a vertex of b within the tolerance
        /// per coordinate, IGNORING vertex order and start vertex (a mirrored CCW polygon has its order reversed).
        /// <c>IsMirrorPair(s, s)</c> = s is self-symmetric about X = 0. The ONE pairing rule shared by SimMap
        /// (push order) and the M2 MapValidator (symmetry check). Allocation-free.
        /// </summary>
        public static bool IsMirrorPair(MapShape a, MapShape b, float tolerance)
        {
            if (a == null || b == null || a.Kind != b.Kind) return false;

            if (a.Kind == MapShapeKind.Circle)
            {
                return Math.Abs(-a.CenterX - b.CenterX) <= tolerance
                    && Math.Abs(a.CenterY - b.CenterY) <= tolerance
                    && Math.Abs(a.Radius - b.Radius) <= tolerance;
            }

            int n = a._xs.Length;
            if (n != b._xs.Length) return false;
            int used = 0; // bitmask over b's vertices (n ≤ MaxPolygonPoints = 8)
            for (int k = 0; k < n; k++)
            {
                float mx = -a._xs[k], my = a._ys[k];
                int match = -1;
                for (int q = 0; q < n; q++)
                {
                    if ((used & (1 << q)) != 0) continue;
                    if (Math.Abs(mx - b._xs[q]) <= tolerance && Math.Abs(my - b._ys[q]) <= tolerance)
                    {
                        match = q;
                        break;
                    }
                }
                if (match < 0) return false;
                used |= 1 << match;
            }
            return true;
        }

        /// <summary>
        /// §3.7 (re-review MED-2) — mirror partner of every shape, as an involution over indices: a self-symmetric
        /// shape (e.g. one straddling X = 0) is its own partner; otherwise the first not-yet-paired later shape that
        /// <see cref="IsMirrorPair"/> accepts; no match → itself (the M2 symmetry check rejects such maps). Team 1
        /// pushes in the order partner[0], partner[1], … — the exact mirror of team 0's list order. Build-time only
        /// (allocates the result array).
        /// </summary>
        public static int[] FindMirrorPartners(IReadOnlyList<MapShape> shapes, float tolerance)
        {
            int count = shapes != null ? shapes.Count : 0;
            var partner = new int[count];
            for (int k = 0; k < count; k++) partner[k] = -1;

            for (int i = 0; i < count; i++)
            {
                if (partner[i] >= 0) continue;
                partner[i] = i; // default: self (self-symmetric, or unpaired)
                if (IsMirrorPair(shapes[i], shapes[i], tolerance)) continue;
                for (int j = i + 1; j < count; j++)
                {
                    if (partner[j] >= 0 || !IsMirrorPair(shapes[i], shapes[j], tolerance)) continue;
                    partner[i] = j;
                    partner[j] = i;
                    break;
                }
            }
            return partner;
        }

        // Direction angle in [0°, 180°): y > 0, or y == 0 pointing +X.
        private static bool IsUpperHalf(float dx, float dy) => dy > 0f || (dy == 0f && dx > 0f);

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>
        /// Inflated-shape containment (§3.2), boundary inclusive: circle <c>dist² ≤ (r + R)²</c>; polygon inside, or
        /// squared distance to an edge ≤ R².
        /// </summary>
        public bool ContainsInflated(float px, float py, float heroRadius)
        {
            if (px < MinX - heroRadius || px > MaxX + heroRadius || py < MinY - heroRadius || py > MaxY + heroRadius)
                return false;

            if (Kind == MapShapeKind.Circle)
            {
                float dx = (float)(px - CenterX);
                float dy = (float)(py - CenterY);
                float rr = (float)(Radius + heroRadius);
                return (float)(dx * dx + dy * dy) <= (float)(rr * rr);
            }

            if (IsInsidePolygon(px, py)) return true;

            float r2 = (float)(heroRadius * heroRadius);
            int n = _xs.Length;
            for (int k = 0; k < n; k++)
            {
                if (SegmentDistSqr(k, px, py, out _, out _) <= r2) return true;
            }
            return false;
        }

        /// <summary>
        /// §3.7 — when (px, py) is inside the inflated shape, moves it to the nearest point outside it and returns
        /// true (the result lies ON the inflated boundary, which the boundary-inclusive test still counts as inside —
        /// a second push leaves it in place). Circle: radially from the centre; exactly AT the centre → +Y (✅S6).
        /// Polygon, point inside the polygon: along the outward normal of the nearest edge to R beyond it. Polygon,
        /// point outside the polygon but within R: radially from the nearest boundary point (= the edge normal on an
        /// edge interior, the rounded corner at a vertex). Equal-distance edges (✅S3) → <see cref="PreferEdge"/>
        /// (|normal Y| larger → normal toward <paramref name="team"/>'s own side → +Y normal), NEVER the edge index (index order
        /// is not X-mirror symmetric). False (unchanged) when outside.
        /// </summary>
        public bool PushOut(ref float px, ref float py, float heroRadius, int team)
        {
            if (!ContainsInflated(px, py, heroRadius)) return false;

            if (Kind == MapShapeKind.Circle)
            {
                float dx = (float)(px - CenterX);
                float dy = (float)(py - CenterY);
                float rr = (float)(Radius + heroRadius);
                float d2 = (float)(dx * dx + dy * dy);
                if (d2 > 0f)
                {
                    float s = (float)(rr / (float)Math.Sqrt(d2));
                    px = (float)(CenterX + (float)(dx * s));
                    py = (float)(CenterY + (float)(dy * s));
                }
                else
                {
                    // §3.7 ✅S6 — exactly at the centre there is no radial direction: push +Y. +Y is unchanged by the
                    // X mirror, so two mirrored heroes stay mirrored (team-agnostic).
                    px = CenterX;
                    py = (float)(CenterY + rr);
                }
                return true;
            }

            int n = _xs.Length;
            if (IsInsidePolygon(px, py))
            {
                // Convex: distance to the boundary = min over edges of the distance to the edge LINE, and the
                // projection onto that line lies on its edge. Signed distance s = n·(p − a) ≤ 0 inside; nearest = max s.
                int best = -1;
                float bestS = float.NegativeInfinity;
                for (int k = 0; k < n; k++)
                {
                    // Midpoint-anchored (MED-1): any point on the edge line gives the same s mathematically.
                    float s = (float)((float)(_nx[k] * (float)(px - _mx[k])) + (float)(_ny[k] * (float)(py - _my[k])));
                    if (best < 0 || s > bestS || (s == bestS && PreferEdge(k, best, team)))
                    {
                        bestS = s;
                        best = k;
                    }
                }
                float move = (float)(heroRadius - bestS); // to the line (−s) then R beyond it
                px = (float)(px + (float)(_nx[best] * move));
                py = (float)(py + (float)(_ny[best] * move));
                return true;
            }

            // Outside the polygon, within R of it: nearest boundary point over all edges. (The nearest point of a convex
            // set is unique, so an equal-distance tie only matters for the d2 == 0 normal below — same rule anyway.)
            int bestEdge = -1;
            float bestD2 = float.PositiveInfinity, qx = 0f, qy = 0f;
            for (int k = 0; k < n; k++)
            {
                float d2 = SegmentDistSqr(k, px, py, out float cx, out float cy);
                if (bestEdge < 0 || d2 < bestD2 || (d2 == bestD2 && PreferEdge(k, bestEdge, team)))
                {
                    bestD2 = d2;
                    bestEdge = k;
                    qx = cx;
                    qy = cy;
                }
            }

            if (bestD2 > 0f)
            {
                float s = (float)(heroRadius / (float)Math.Sqrt(bestD2));
                px = (float)(qx + (float)((float)(px - qx) * s));
                py = (float)(qy + (float)((float)(py - qy) * s));
            }
            else
            {
                // On the boundary to float precision but not "inside" by the cross test — use the edge normal.
                px = (float)(qx + (float)(_nx[bestEdge] * heroRadius));
                py = (float)(qy + (float)(_ny[bestEdge] * heroRadius));
            }
            return true;
        }

        /// <summary>
        /// §3.7 ✅S3 equal-distance tie between edges <paramref name="candidate"/> and <paramref name="current"/>: true
        /// when the candidate wins. ① larger |outward normal Y| (top / bottom faces first); ② still equal → the normal
        /// pointing more toward the hero's OWN side (team 0 = −X → smaller nx; team 1 = +X → larger nx); ③ still equal
        /// → the +Y normal. All three are X-mirror symmetric (a mirrored edge has the same ny and the negated nx), the
        /// edge index is never used.
        /// </summary>
        private bool PreferEdge(int candidate, int current, int team)
        {
            float ayC = Math.Abs(_ny[candidate]), ayB = Math.Abs(_ny[current]);
            if (ayC != ayB) return ayC > ayB;

            float nxC = _nx[candidate], nxB = _nx[current];
            if (nxC != nxB) return team == 1 ? nxC > nxB : nxC < nxB;

            // ③ (§3.7 ✅S3 supplement) still equal — same nx, opposite ny (e.g. the top and bottom faces with the hero
            // exactly at a square rock's centre): the +Y normal, the same direction as the circle-centre rule (✅S6) and
            // unchanged by the X mirror.
            return _ny[candidate] > _ny[current];
        }

        // Convex CCW: inside (boundary inclusive) iff the point is left of or on every edge (cross ≥ 0).
        // Midpoint-anchored (MED-1) so the mirrored polygon gives the bit-identical cross.
        private bool IsInsidePolygon(float px, float py)
        {
            int n = _xs.Length;
            for (int k = 0; k < n; k++)
            {
                float cross = (float)((float)(_ex[k] * (float)(py - _my[k])) - (float)(_ey[k] * (float)(px - _mx[k])));
                if (cross < 0f) return false;
            }
            return true;
        }

        // Squared distance from p to edge k (segment), with the closest point. Midpoint-anchored (MED-1): u is the
        // projection parameter from the midpoint, clamped to [−0.5, 0.5] (= the segment), so it negates exactly on
        // the mirrored edge.
        private float SegmentDistSqr(int k, float px, float py, out float qx, out float qy)
        {
            float wx = (float)(px - _mx[k]);
            float wy = (float)(py - _my[k]);
            float u = (float)((float)((float)(wx * _ex[k]) + (float)(wy * _ey[k])) / _len2[k]);
            if (u < -0.5f) u = -0.5f;
            else if (u > 0.5f) u = 0.5f;
            qx = (float)(_mx[k] + (float)(u * _ex[k]));
            qy = (float)(_my[k] + (float)(u * _ey[k]));
            float dx = (float)(px - qx);
            float dy = (float)(py - qy);
            return (float)((float)(dx * dx) + (float)(dy * dy));
        }
    }
}
