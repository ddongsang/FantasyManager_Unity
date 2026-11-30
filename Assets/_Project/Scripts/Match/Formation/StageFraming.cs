using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Fixed whole-arena formation camera (map-terrain §7.1 ✅M1) — pure math, no scene objects, so it is unit-tested.
    /// The camera sits behind the arena (−Z side of the stage), looks at the arena centre from <c>pitch</c> degrees above
    /// the ground and is pulled back just far enough that the four arena corners project inside the viewport (shrunk by
    /// <c>margin</c>) for the given aspect. Everything is in the STAGE's local space (x = sim X, z = sim Y, y = up); the
    /// caller transforms the result by the stage root. Screen-right = +X, so the ally half (sim X &lt; 0) is on the left.
    /// </summary>
    public static class StageFraming
    {
        public const float MinPitchDeg = 5f;
        public const float MaxPitchDeg = 89f;
        public const float MinFovDeg = 1f;
        public const float MaxFovDeg = 170f;
        public const float MaxMargin = 0.9f;
        public const float FallbackAspect = 16f / 9f;

        public readonly struct Result
        {
            public readonly Vector3 Position;   // stage-local
            public readonly Quaternion Rotation; // stage-local
            public readonly float Distance;      // camera → arena centre

            public Result(Vector3 position, Quaternion rotation, float distance)
            {
                Position = position;
                Rotation = rotation;
                Distance = distance;
            }
        }

        /// <param name="halfWidthM">Arena half extent along X in world metres (sim half X × sim→world scale).</param>
        /// <param name="halfDepthM">Arena half extent along Z in world metres (sim half Y × scale).</param>
        /// <param name="aspect">Viewport width / height (≤ 0 or NaN = 16:9).</param>
        /// <param name="pitchDeg">Camera pitch below the horizon.</param>
        /// <param name="verticalFovDeg">Camera vertical field of view.</param>
        /// <param name="margin">Free border as a fraction of the half viewport (0.1 = corners reach 91% of the way to the edge).</param>
        /// <param name="bottomInset">Fraction of the viewport HEIGHT covered by UI at the bottom (owned strip + tactic bar);
        ///   the arena is fitted into the uncovered band. 0 with <paramref name="topInset"/> 0 = the centred fit below.</param>
        /// <param name="topInset">Fraction of the viewport height covered by UI at the top.</param>
        public static Result Compute(float halfWidthM, float halfDepthM, float aspect, float pitchDeg, float verticalFovDeg,
            float margin, float bottomInset, float topInset)
        {
            float bottom = Sanitize01(bottomInset);
            float top = Sanitize01(topInset);
            if (bottom <= 0f && top <= 0f || bottom + top >= MaxInsetSum)
                return Compute(halfWidthM, halfDepthM, aspect, pitchDeg, verticalFovDeg, margin);

            float w = Mathf.Max(halfWidthM, 0.01f);
            float h = Mathf.Max(halfDepthM, 0.01f);
            if (float.IsNaN(aspect) || aspect <= 0f) aspect = FallbackAspect;
            float pitch = Mathf.Clamp(float.IsNaN(pitchDeg) ? 50f : pitchDeg, MinPitchDeg, MaxPitchDeg) * Mathf.Deg2Rad;
            float fov = Mathf.Clamp(float.IsNaN(verticalFovDeg) ? 60f : verticalFovDeg, MinFovDeg, MaxFovDeg) * Mathf.Deg2Rad;
            float m = Mathf.Clamp(float.IsNaN(margin) ? 0f : margin, 0f, MaxMargin);
            float k = 1f / (1f + m);
            float tanV = Mathf.Tan(fov * 0.5f);
            float tanH = tanV * aspect;
            float sin = Mathf.Sin(pitch);
            float cos = Mathf.Cos(pitch);

            // Uncovered vertical band in normalized view space (−1 bottom … +1 top), shrunk around its centre by the margin.
            float lo = -1f + 2f * bottom;
            float hi = 1f - 2f * top;
            float mid = (lo + hi) * 0.5f;
            float half = (hi - lo) * 0.5f * k;
            float loT = (mid - half) * tanV; // y_cam / z_cam bounds
            float hiT = (mid + half) * tanV;
            float xT = k * tanH;

            // Same orientation as the centred fit; the camera may also slide along its own UP axis (u) so the arena lands in
            // the band. Corner (x, 0, z): y_cam = z·sin − u, z_cam = z·cos + d, x_cam = x. Constraints per corner:
            //   loT·z_cam ≤ y_cam ≤ hiT·z_cam,  |x| ≤ xT·z_cam.  Minimise d (closest camera) → closed form over corner pairs.
            float d = 0f;
            for (int i = 0; i < 2; i++)
            {
                float zi = i == 0 ? -h : h;
                d = Mathf.Max(d, w / xT - zi * cos);
                for (int j = 0; j < 2; j++)
                {
                    float zj = j == 0 ? -h : h;
                    // u ≥ zi·sin − hiT(zi·cos + d)  and  u ≤ zj·sin − loT(zj·cos + d)  must overlap.
                    float need = (zi * sin - hiT * zi * cos - zj * sin + loT * zj * cos) / (hiT - loT);
                    d = Mathf.Max(d, need);
                }
            }

            // Centre the arena inside the feasible u range (equal slack above and below).
            float uMin = float.NegativeInfinity, uMax = float.PositiveInfinity;
            for (int i = 0; i < 2; i++)
            {
                float z = i == 0 ? -h : h;
                uMin = Mathf.Max(uMin, z * sin - hiT * (z * cos + d));
                uMax = Mathf.Min(uMax, z * sin - loT * (z * cos + d));
            }
            float u = (uMin + uMax) * 0.5f;

            var forward = new Vector3(0f, -sin, cos);
            var up = new Vector3(0f, cos, sin);
            return new Result(-forward * d + up * u, Quaternion.LookRotation(forward, Vector3.up), d);
        }

        /// <summary>Insets summing to this or more leave no band → the centred fit is used instead.</summary>
        public const float MaxInsetSum = 0.9f;

        private static float Sanitize01(float v) => float.IsNaN(v) ? 0f : Mathf.Clamp01(v);

        public static Result Compute(float halfWidthM, float halfDepthM, float aspect, float pitchDeg, float verticalFovDeg,
            float margin)
        {
            float w = Mathf.Max(halfWidthM, 0.01f);
            float h = Mathf.Max(halfDepthM, 0.01f);
            if (float.IsNaN(aspect) || aspect <= 0f) aspect = FallbackAspect;
            float pitch = Mathf.Clamp(float.IsNaN(pitchDeg) ? 50f : pitchDeg, MinPitchDeg, MaxPitchDeg) * Mathf.Deg2Rad;
            float fov = Mathf.Clamp(float.IsNaN(verticalFovDeg) ? 60f : verticalFovDeg, MinFovDeg, MaxFovDeg) * Mathf.Deg2Rad;
            float m = Mathf.Clamp(float.IsNaN(margin) ? 0f : margin, 0f, MaxMargin);

            float k = 1f / (1f + m);                       // allowed fraction of the half viewport
            float tanV = Mathf.Tan(fov * 0.5f);
            float tanH = tanV * aspect;
            float sin = Mathf.Sin(pitch);
            float cos = Mathf.Cos(pitch);

            // Looking at the arena centre, the NEAR corners (z = −h) are the binding ones:
            //   horizontal: w ≤ k·tanH·(d − h·cos)      vertical: h·sin ≤ k·tanV·(d − h·cos)
            float d = Mathf.Max(w / (k * tanH), h * sin / (k * tanV)) + h * cos;

            var forward = new Vector3(0f, -sin, cos);
            return new Result(-forward * d, Quaternion.LookRotation(forward, Vector3.up), d);
        }
    }
}
