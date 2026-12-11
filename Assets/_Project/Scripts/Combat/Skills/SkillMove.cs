using System;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Movement-skill destination (hero-roster spec §4.4) — a pure function, no RNG, no allocation, no UnityEngine.
    /// d = primary − caster, u = d / |d| (one Math.Sqrt, correctly rounded → deterministic; every intermediate pinned
    /// with (float)). Desired point p:
    /// <list type="bullet">
    /// <item>Leap — |d| &gt; landOffset → primary − u × landOffset; otherwise the caster's own position (in-place leap).</item>
    /// <item>Blink — primary + u × behindOffset (beyond the target).</item>
    /// <item>Vault — caster − u × moveDistance (away from the primary).</item>
    /// </list>
    /// No direction (caster exactly on the primary): u = toward the ENEMY side of the caster's team (team 0 starts on the
    /// left → +X, team 1 → −X, any team other than 1 = team 0 like NavGrid), so Vault jumps toward its own side.
    /// Final point = ClampToArena(p), then — when <paramref name="map"/> is given — NavGrid.SnapToFree with the caster's
    /// team (the same 2-step rule as waypoints / Flank, S2: a blocked cell → the nearest free cell centre, team-mirrored).
    /// Mirror-exact: swapping teams and negating every X yields the X-negated result.
    /// </summary>
    public static class SkillMove
    {
        public static SimVec2 Destination(SkillMoveKind kind, SimVec2 caster, SimVec2 primary, int team,
            float moveDistance, float landOffset, float behindOffset, float halfX, float halfY, SimMap map)
        {
            SimVec2 p = Desired(kind, caster, primary, team, moveDistance, landOffset, behindOffset);
            p = ClampToArena(p, halfX, halfY);
            if (map != null) p = map.Grid.SnapToFree(p, team);
            return p;
        }

        /// <summary>§4.4 desired point before the arena clamp / free-cell snap (None → the caster's position).</summary>
        public static SimVec2 Desired(SkillMoveKind kind, SimVec2 caster, SimVec2 primary, int team,
            float moveDistance, float landOffset, float behindOffset)
        {
            float dx = (float)(primary.X - caster.X);
            float dy = (float)(primary.Y - caster.Y);
            float sqr = (float)((float)(dx * dx) + (float)(dy * dy));

            float ux, uy;
            if (sqr > 0f)
            {
                float dist = (float)Math.Sqrt(sqr);
                ux = (float)(dx / dist);
                uy = (float)(dy / dist);
            }
            else
            {
                ux = team == 1 ? -1f : 1f; // toward the enemy side (no direction)
                uy = 0f;
            }

            switch (kind)
            {
                case SkillMoveKind.Leap:
                {
                    // |d| > landOffset, compared squared (a negative offset is always exceeded).
                    bool far = landOffset < 0f || sqr > (float)(landOffset * landOffset);
                    if (!far) return caster; // in-place leap (also the no-direction case)
                    return new SimVec2((float)(primary.X - (float)(ux * landOffset)), (float)(primary.Y - (float)(uy * landOffset)));
                }
                case SkillMoveKind.Blink:
                    return new SimVec2((float)(primary.X + (float)(ux * behindOffset)), (float)(primary.Y + (float)(uy * behindOffset)));
                case SkillMoveKind.Vault:
                    return new SimVec2((float)(caster.X - (float)(ux * moveDistance)), (float)(caster.Y - (float)(uy * moveDistance)));
                default:
                    return caster;
            }
        }

        // Same arithmetic as CombatSimulation.ClampToArena / SimMap.ClampToArena (Min(Max(v, −half), half)).
        private static SimVec2 ClampToArena(SimVec2 p, float halfX, float halfY)
        {
            float x = Math.Min(Math.Max(p.X, -halfX), halfX);
            float y = Math.Min(Math.Max(p.Y, -halfY), halfY);
            return x != p.X || y != p.Y ? new SimVec2(x, y) : p;
        }
    }
}
