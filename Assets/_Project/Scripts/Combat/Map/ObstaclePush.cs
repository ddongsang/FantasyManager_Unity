namespace FantasyManager.Combat
{
    /// <summary>
    /// §3.7 obstacle push-out. Each shape once per pass — team 0 in list order, team 1 in mirror-partner order; a second pass only when the first one moved
    /// the point (at most 2 passes — overlapping shapes may need the second). Every push moves to the nearest point
    /// outside that inflated shape (<see cref="MapShape.PushOut"/>). The arena re-clamp afterwards and the
    /// PathFollower.Dirty mark are the caller's (CombatSimulation.PushOutOfObstacles). Projectiles are never pushed
    /// (design D5). Equal-distance ties inside a polygon use the hero's team (§3.7 ✅S3); a circle centre pushes +Y
    /// (✅S6). No RNG, no allocation.
    /// </summary>
    public static class ObstaclePush
    {
        public const int MaxPasses = 2;

        /// <summary>
        /// True when <paramref name="p"/> was inside some inflated shape (and has been moved). <paramref name="team"/> =
        /// the pushed hero's team (0 / 1; team-less callers pass 0) — only the polygon equal-distance tie reads it.
        /// </summary>
        public static bool PushOut(SimMap map, ref SimVec2 p, int team)
        {
            var shapes = map.Shapes;
            float r = map.HeroRadius;
            float x = p.X, y = p.Y;
            bool any = false;

            for (int pass = 0; pass < MaxPasses; pass++)
            {
                bool moved = false;
                for (int s = 0; s < shapes.Count; s++)
                {
                    // §3.7 (re-review MED-2): team 0 = list order; team 1 = the mirror partner of each list entry, so
                    // two mirrored heroes resolve overlapping shapes in mirrored order.
                    int idx = team == 1 ? map.MirrorPartnerOf(s) : s;
                    if (shapes[idx].PushOut(ref x, ref y, r, team)) moved = true;
                }
                if (!moved) break;
                any = true;
            }

            if (any) p = new SimVec2(x, y);
            return any;
        }

        /// <summary>True when <paramref name="p"/> is inside (boundary inclusive) any inflated shape of the map.</summary>
        public static bool IsInsideAny(SimMap map, SimVec2 p)
        {
            var shapes = map.Shapes;
            for (int s = 0; s < shapes.Count; s++)
            {
                if (shapes[s].ContainsInflated(p.X, p.Y, map.HeroRadius)) return true;
            }
            return false;
        }
    }
}
