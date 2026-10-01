using FantasyManager.Combat;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Sim-space (ground XY, combat-sim-core spec §2.1) <-> Unity world-space
    /// (ground XZ, Y up) coordinate mapping (match-flow spec §7.1, meta-ui
    /// spec §7.4). Scale is a view-only concern that never feeds back into sim
    /// math — sim keeps computing in sim units regardless of this value
    /// (determinism-neutral). Height is view-only too (meta-ui §7.5).
    /// </summary>
    public static class SimWorld
    {
        public static Vector3 ToWorld(SimVec2 p, float scale) => new Vector3(p.X, 0f, p.Y) * scale;

        /// <summary>
        /// Same XZ mapping, with Y sampled from the ground (meta-ui §7.5 height
        /// seam — v1 FlatGround, v3 terrain). Null ground -> Y = 0.
        /// </summary>
        public static Vector3 ToWorld(SimVec2 p, float scale, IGroundHeightSampler ground)
        {
            Vector3 w = ToWorld(p, scale);
            w.y = ground != null ? ground.SampleHeight(w.x, w.z) : 0f;
            return w;
        }

        /// <summary>
        /// Inverse mapping (meta-ui §7.4): world X,Z -> sim X,Y; world Y
        /// (height) is dropped. scale == 0 has no inverse -> origin.
        /// </summary>
        public static SimVec2 FromWorld(Vector3 w, float scale)
        {
            if (scale == 0f) return default;
            return new SimVec2(w.x / scale, w.z / scale);
        }
    }
}
