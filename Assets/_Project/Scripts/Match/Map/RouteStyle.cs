using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Route line / marker look (map-terrain §7.1/§7.4). Every value here is a provisional "TODO(Q10)" — tuned at the
    /// M4 Play Mode, then the spec's Q10 closes. World metres (Match/Lobby share the 0.01 sim→world scale).
    /// </summary>
    public static class RouteStyle
    {
        // Edit display (§7.1): the selected hero thick, the other allies thin. Colour = the hero's class colour.
        public const float EditThickWidth = 0.14f;   // TODO(Q10)
        public const float EditThinWidth = 0.05f;    // TODO(Q10)
        public const float EditAlpha = 1f;           // TODO(Q10)

        // Battle display (§7.4): allies only, alive only, 40 % (provisional).
        public const float BattleWidth = 0.08f;      // TODO(Q10)
        public const float BattleAlpha = 0.4f;       // TODO(Q10) — spec §7.4 "40 % (TODO provisional)"

        // Lines lie this far above the ground (z-fight), markers sit on it.
        public const float LineLift = 0.03f;         // TODO(Q10)

        // Marker (§7.1): pole cylinder + flag quad + TMP number, all code-built primitives.
        public const float PoleHeight = 1.0f;        // TODO(Q10)
        public const float PoleWidth = 0.06f;        // TODO(Q10)
        public const float FlagWidth = 0.45f;        // TODO(Q10)
        public const float FlagHeight = 0.28f;       // TODO(Q10)
        public const float NumberFontSize = 3.2f;    // TODO(Q10)
        public const float MarkerPickLiftM = 0.5f;   // field pick point = pole middle (screen projection)

        public static Color WithAlpha(Color c, float alpha)
        {
            c.a = alpha;
            return c;
        }
    }
}
