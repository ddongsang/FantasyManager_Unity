using System;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Up to <see cref="Capacity"/> (= 2) waypoints in order ①, ② (map-terrain §4.1). Fixed two-slot value type — no
    /// array, no allocation when copied (HeroCombatant.PendingWaypoints → the round's route copy, §4.1). Produced by
    /// <see cref="WaypointRules.Normalize"/>; <c>default</c> = no waypoints. Pure C#.
    /// </summary>
    public struct RoutePoints
    {
        public const int Capacity = 2;

        private SimVec2 _p0;
        private SimVec2 _p1;
        private int _count;

        public int Count => _count;

        public SimVec2 this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count) throw new ArgumentOutOfRangeException(nameof(index));
                return index == 0 ? _p0 : _p1;
            }
        }

        /// <summary>Appends a point; false (ignored) when already full.</summary>
        public bool TryAdd(SimVec2 p)
        {
            if (_count >= Capacity) return false;
            if (_count == 0) _p0 = p;
            else _p1 = p;
            _count++;
            return true;
        }

        public void Clear()
        {
            _p0 = default;
            _p1 = default;
            _count = 0;
        }
    }
}
