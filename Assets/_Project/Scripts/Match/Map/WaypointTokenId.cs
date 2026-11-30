using System;
using System.Globalization;

namespace FantasyManager.Match
{
    /// <summary>
    /// FormationField token id of a waypoint marker (map-terrain §6.5: the marker joins the existing token callbacks —
    /// TokenSelected / TokenDragStarted / TokenMoved — instead of new events). Format "wp:{index}:{heroId}"; a hero id
    /// never collides with it in practice, and the parse is tolerant of ':' inside the hero id.
    /// </summary>
    public static class WaypointTokenId
    {
        private const string Prefix = "wp:";

        public static string Make(string heroId, int index) => Prefix + index.ToString(CultureInfo.InvariantCulture) + ":" + heroId;

        public static bool IsMarker(string id) => id != null && id.StartsWith(Prefix, StringComparison.Ordinal);

        /// <summary>false = not a marker id (heroId null, index -1).</summary>
        public static bool TryParse(string id, out string heroId, out int index)
        {
            heroId = null;
            index = -1;
            if (!IsMarker(id)) return false;

            int colon = id.IndexOf(':', Prefix.Length);
            if (colon < 0) return false;
            if (!int.TryParse(id.AsSpan(Prefix.Length, colon - Prefix.Length), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int parsed))
            {
                return false;
            }
            heroId = id.Substring(colon + 1);
            index = parsed;
            return true;
        }
    }
}
