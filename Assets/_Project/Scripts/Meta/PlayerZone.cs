using System;
using FantasyManager.Data;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Player placement zone in sim coordinates (ConstantTable
    /// Match_PlayerZone_*, meta-ui spec §3.1). Engine-free value type — Meta
    /// stays UnityEngine-free, so this stands in for a Vector2/Rect. Shared by
    /// LineupDefaults (auto placement), MatchAssembler (clamp) and the S4
    /// formation field (drag clamp).
    /// </summary>
    public readonly struct PlayerZone
    {
        // Fallbacks = the CSV values (data-error defense, same as the
        // pre-8단계 MatchAssembler.ReadPlayerZone).
        public const float DefaultXMin = -1000f;
        public const float DefaultXMax = -200f;
        public const float DefaultYMin = -700f;
        public const float DefaultYMax = 700f;

        public readonly float XMin;
        public readonly float XMax;
        public readonly float YMin;
        public readonly float YMax;

        public PlayerZone(float xMin, float xMax, float yMin, float yMax)
        {
            XMin = xMin;
            XMax = xMax;
            YMin = yMin;
            YMax = yMax;
        }

        public static PlayerZone FromData(IGameDataProvider data) => new PlayerZone(
            data.GetConstant("Match_PlayerZone_XMin", DefaultXMin),
            data.GetConstant("Match_PlayerZone_XMax", DefaultXMax),
            data.GetConstant("Match_PlayerZone_YMin", DefaultYMin),
            data.GetConstant("Match_PlayerZone_YMax", DefaultYMax));

        public float ClampX(float x) => Math.Clamp(x, Math.Min(XMin, XMax), Math.Max(XMin, XMax));
        public float ClampY(float y) => Math.Clamp(y, Math.Min(YMin, YMax), Math.Max(YMin, YMax));

        /// <summary>
        /// Evenly spaced Y along the zone height (the pre-8단계 code placement,
        /// match-flow §3.2): count &lt;= 1 -> center, otherwise YMin..YMax inclusive.
        /// </summary>
        public float EvenlySpacedY(int index, int count)
        {
            if (count <= 1) return (YMin + YMax) * 0.5f;
            return YMin + (YMax - YMin) * index / (count - 1);
        }
    }
}
