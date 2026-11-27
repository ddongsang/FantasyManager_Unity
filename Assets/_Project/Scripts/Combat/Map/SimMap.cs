using System;
using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// The match's terrain for the sim (map-terrain §3.1): obstacle shapes, the nav grid built from them and the
    /// shared A* engine. Built once per match (<see cref="MapFactory.Create"/>), handed to every round's
    /// CombatSimulation, discarded with MatchSetup. Observable state is immutable (shapes and blocked cells never
    /// change during a match), so sharing it across rounds is determinism-safe; the pathfinder / smoothing scratch
    /// buffers are reused per search (one sim at a time — the sim is single-threaded).
    /// A map with no obstacles (<see cref="HasObstacles"/> false) is an OPEN map: the sim skips all path code
    /// (bit-identical to no map at all).
    /// Pure C#, no UnityEngine.
    /// </summary>
    public sealed class SimMap
    {
        private readonly MapShape[] _shapes;
        private readonly int[] _mirrorPartner;

        public string MapId { get; }
        public float HalfX { get; }
        public float HalfY { get; }
        public float CellSize { get; }
        public float HeroRadius { get; }

        public IReadOnlyList<MapShape> Shapes => _shapes;
        public bool HasObstacles => _shapes.Length > 0;

        /// <summary>
        /// §3.7 — the X-mirror partner of shape <paramref name="shapeIndex"/> (itself when self-symmetric or unpaired).
        /// Team 1 pushes through shapes in the order MirrorPartnerOf(0), MirrorPartnerOf(1), ….
        /// </summary>
        public int MirrorPartnerOf(int shapeIndex) => _mirrorPartner[shapeIndex];

        public NavGrid Grid { get; }
        public GridPathfinder Pathfinder { get; }

        // Search scratch shared by every PathFollower of this map (used and consumed inside one Step call).
        internal int[] PathScratch { get; }
        internal SimVec2[] CandidateScratch { get; }

        /// <summary>
        /// Arguments must be valid (MapFactory resolves the tuning defaults first): half extents &gt; 0,
        /// cell size &gt; 0, hero radius ≥ 0. <paramref name="shapes"/> may be null/empty (open map).
        /// </summary>
        public SimMap(string mapId, float halfX, float halfY, float cellSize, float heroRadius, IList<MapShape> shapes)
        {
            if (!(heroRadius >= 0f)) throw new ArgumentOutOfRangeException(nameof(heroRadius), heroRadius, "hero radius must be >= 0");

            MapId = mapId;
            HalfX = halfX;
            HalfY = halfY;
            CellSize = cellSize;
            HeroRadius = heroRadius;

            int count = shapes != null ? shapes.Count : 0;
            _shapes = new MapShape[count];
            for (int k = 0; k < count; k++)
            {
                _shapes[k] = shapes[k] ?? throw new ArgumentException("null shape", nameof(shapes));
            }

            // §3.7 (re-review MED-2) — team 1's push order = each shape's mirror partner, found once here with the same
            // pairing rule the M2 MapValidator uses.
            _mirrorPartner = MapShape.FindMirrorPartners(_shapes, MapShape.MirrorTolerance);

            Grid = new NavGrid(halfX, halfY, cellSize, _shapes, heroRadius);
            Pathfinder = new GridPathfinder(Grid);
            PathScratch = new int[Grid.CellCount];
            CandidateScratch = new SimVec2[Grid.CellCount + 1];
        }

        /// <summary>
        /// §3.5 ✅S4 — <paramref name="p"/> clamped into −HalfX..+HalfX × −HalfY..+HalfY with exactly the
        /// CombatSimulation.ClampToArena arithmetic (Min(Max(v, −half), half)); an inside point is returned unchanged.
        /// </summary>
        public SimVec2 ClampToArena(SimVec2 p)
        {
            float x = Math.Min(Math.Max(p.X, -HalfX), HalfX);
            float y = Math.Min(Math.Max(p.Y, -HalfY), HalfY);
            return x != p.X || y != p.Y ? new SimVec2(x, y) : p;
        }
    }
}
