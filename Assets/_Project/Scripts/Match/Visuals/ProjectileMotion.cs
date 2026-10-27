using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Pure progress math of a projectile view (hero-visuals §9): the view moves by PROGRESS (0..1), not by speed,
    /// so its arrival lines up with the sim's impact tick at any match speed.
    /// </summary>
    public static class ProjectileMotion
    {
        /// <summary>
        /// New progress after <paramref name="deltaTime"/> real seconds at <paramref name="timeScale"/>.
        /// flightSeconds &lt;= 0 → 1 (already there). Result is clamped to [0, 1].
        /// </summary>
        public static float Advance(float progress, float deltaTime, float timeScale, float flightSeconds)
        {
            if (flightSeconds <= 0f) return 1f;
            float next = progress + deltaTime * timeScale / flightSeconds;
            return Mathf.Clamp01(next);
        }
    }
}
