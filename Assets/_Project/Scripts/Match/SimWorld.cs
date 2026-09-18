using FantasyManager.Combat;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Sim-space (ground XY, combat-sim-core spec §2.1) -> Unity world-space
    /// (ground XZ, Y up) coordinate mapping (match-flow spec §7.1). Scale is
    /// a view-only concern that never feeds back into sim math — sim keeps
    /// computing in sim units regardless of this value (determinism-neutral).
    /// </summary>
    public static class SimWorld
    {
        public static Vector3 ToWorld(SimVec2 p, float scale) => new Vector3(p.X, 0f, p.Y) * scale;
    }
}
