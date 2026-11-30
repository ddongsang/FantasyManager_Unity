using System.Collections.Generic;
using FantasyManager.Combat;

namespace FantasyManager.Match
{
    /// <summary>
    /// Battle route line shape (map-terrain §7.4, ✅K5): the polyline computed once per RouteIndex (hero position at
    /// that moment → remaining points) is kept; every frame the line is rewritten as
    /// [hero's current position, the corners not yet passed, …]. "Passed" = the hero has moved on to a later segment of
    /// the cached polyline (monotonic — a segment is never re-entered). Display only, no sim state. Allocation-free after
    /// the first fill (reused list).
    /// </summary>
    public sealed class RouteTrail
    {
        private readonly List<SimVec2> _path = new(8);
        private int _segment; // the hero is on segment (_path[_segment], _path[_segment + 1])

        public int PathCount => _path.Count;

        /// <summary>Starts a new polyline (copied). The hero is assumed to be at its first vertex.</summary>
        public void Reset(IReadOnlyList<SimVec2> path)
        {
            _path.Clear();
            for (int i = 0; i < path.Count; i++) _path.Add(path[i]);
            _segment = 0;
        }

        /// <summary>
        /// <paramref name="output"/> (cleared first) = [<paramref name="position"/>, every vertex after the hero's
        /// segment]. Before any Reset = just [position].
        /// </summary>
        public void Write(SimVec2 position, List<SimVec2> output)
        {
            output.Clear();
            output.Add(position);
            if (_path.Count < 2) return;

            // Advance while the next segment is at least as close as the current one (= the corner between them is behind).
            while (_segment < _path.Count - 2 &&
                   SqrDistToSegment(position, _segment + 1) <= SqrDistToSegment(position, _segment))
            {
                _segment++;
            }
            for (int i = _segment + 1; i < _path.Count; i++) output.Add(_path[i]);
        }

        private float SqrDistToSegment(SimVec2 p, int segment)
        {
            SimVec2 a = _path[segment];
            SimVec2 b = _path[segment + 1];
            SimVec2 ab = b - a;
            float lenSqr = ab.SqrMagnitude();
            float t = lenSqr > 0f ? ((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / lenSqr : 0f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return SimVec2.SqrDistance(p, a + ab * t);
        }
    }
}
