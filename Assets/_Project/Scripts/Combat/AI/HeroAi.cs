using System;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Movement facade for the sim tick (combat-ai spec §5.2 / §10). Targeting
    /// (Reaction + behavior commit) lives inline in CombatSimulation.Tick; this
    /// type owns only the five Position movement patterns. Every role except
    /// Advance holds at holdDist = AttackRange * HoldMul — on the game path the
    /// shared constant CombatTuning.EngageHoldMul (team-tactics §6; the old
    /// combat stance lever is gone, per-team HoldMul is a test seam).
    /// Called EVERY tick (§11.2) — in the hold band it is a no-op.
    /// Branch comparisons use squared distance (improvement I2); sqrt appears
    /// only in movement-vector finalization, never in a branch.
    ///
    /// Terrain (map-terrain §3.8): with a map that has obstacles, every "approach a point" move goes through the
    /// hero's PathFollower (goal clamped into the arena, then straight MoveTowards when the grid line is clear, else
    /// the smoothed A* path; the hero's team picks the mirrored tie order); a Flank / HoldLine point is clamped into
    /// the arena and, in a blocked cell, snapped to the team's NearestFree cell centre; the Retreat
    /// back-off stays MoveAwayFrom and only marks the path Dirty when it changed the hero's cell (the sim's
    /// push-out then slides it along the wall). Distance judgements stay straight-line (design D5).
    /// map == null or no obstacles → exactly the open-map code path (bit-identical).
    /// </summary>
    public static class HeroAi
    {
        public static void ApplyMovement(HeroCombatant c, HeroCombatant engaged, ICombatContext ctx, float dt,
            SimMap map = null)
        {
            if (map != null && !map.HasObstacles) map = null; // open map → the v1 path, untouched
            c.IsBackpedaling = false; // view-only flag (combat-baseline §3): only the Retreat back-off branch raises it
            float step = c.EffectiveMoveSpeed * dt; // skills §4.3: = Stats.MoveSpeed exactly when no MoveSpeed StatMod
            float holdDist = c.Stats.AttackRange * ctx.HoldMulOf(c.TeamId); // engagement distance (team-tactics §6)
            float hysteresis = ctx.Tuning.HoldHysteresis;

            switch (c.Role.Position)
            {
                case PositionBehavior.Advance:
                    // Charge — ignores holdDist (the aggressive identity); may
                    // overlap the target (no v1 physics).
                    MoveToward(c, engaged.Position, step, map);
                    break;
                case PositionBehavior.Flank:
                    FlankMove(c, engaged, ctx, holdDist, step, map);
                    break;
                case PositionBehavior.Retreat:
                    // Only role allowed to back off (ranged kiting) — at the backpedal speed (combat-baseline §3);
                    // a Skirmish ranged hero backpedals faster (per-hero override, team-tactics §3.2).
                    HoldAtDistance(c, engaged.Position, holdDist, step, hysteresis, backoff: true, map: map,
                        backpedalMul: c.ResolveBackpedalMul(ctx.Tuning.BackpedalSpeedMul));
                    break;
                case PositionBehavior.HoldLine:
                    HoldLineMove(c, engaged, ctx, holdDist, step, hysteresis, map);
                    break;
                // Roam + None/default: approach-and-hold, never back off (melee
                // never steps backward; also the role-less fallback -> holdDist
                // = AttackRange, so it engages at max range like the old chase).
                case PositionBehavior.Roam:
                default:
                    HoldAtDistance(c, engaged.Position, holdDist, step, hysteresis, backoff: false, map: map);
                    break;
            }
        }

        /// <summary>
        /// map-terrain §3.8 — "approach this point": open map (null) → SimVec2.MoveTowards exactly as before;
        /// otherwise the hero's PathFollower (bound by the sim ctor; a direct caller without one gets it created here).
        /// </summary>
        internal static void MoveToward(HeroCombatant c, SimVec2 goal, float step, SimMap map)
        {
            if (map == null)
            {
                c.Position = SimVec2.MoveTowards(c.Position, goal, step);
                return;
            }
            EnsurePath(c, map).Step(c, goal, step);
        }

        /// <summary>The hero's follower for <paramref name="map"/> — (re)created only when missing or bound elsewhere.</summary>
        internal static PathFollower EnsurePath(HeroCombatant c, SimMap map)
        {
            if (c.Path == null || !ReferenceEquals(c.Path.Map, map)) c.Path = new PathFollower(map);
            return c.Path;
        }

        /// <summary>
        /// §3.8 Flank / HoldLine point on an obstacle map: clamped into the arena first (§3.5 ✅S4), then, when its cell
        /// is blocked, snapped to the NearestFree centre with the hero's team order (§3.3 ✅S2).
        /// </summary>
        private static SimVec2 ClampAndSnap(SimVec2 p, HeroCombatant c, SimMap map) =>
            map.Grid.SnapToFree(map.ClampToArena(p), c.TeamId);

        /// <summary>§3.5 ③ — a non-path move from <paramref name="before"/> changed the hero's cell → re-search next time.</summary>
        internal static void MarkDirtyIfCellChanged(HeroCombatant c, SimVec2 before, SimMap map)
        {
            NavGrid grid = map.Grid;
            if (grid.CellOf(before, c.TeamId) != grid.CellOf(c.Position, c.TeamId)) EnsurePath(c, map).Dirty = true; // team cell convention (§3.3)
        }

        // Shared: keep holdDist from targetPos (spec §10.2). holdDist <= range
        // (HoldMul <= 1.0) so the hold band is always inside attack range -> a
        // holding hero always attacks -> no deadlock. Squared distance (I2).
        // Back-off = backpedal (combat-baseline §3): step × backpedalMul, and the
        // view-only IsBackpedaling flag is raised (ApplyMovement cleared it first).
        private static void HoldAtDistance(HeroCombatant c, SimVec2 targetPos, float holdDist, float step,
            float hysteresis, bool backoff, SimMap map, float backpedalMul = 1f)
        {
            float sqrDist = SimVec2.SqrDistance(c.Position, targetPos);
            float holdSqr = holdDist * holdDist;

            if (sqrDist > holdSqr)
            {
                MoveToward(c, targetPos, step, map);                                  // too far -> close in
            }
            else if (backoff)
            {
                float lower = holdDist * hysteresis;
                if (sqrDist < lower * lower)
                {
                    // too close -> back off facing the target (Retreat only). Terrain: no path search — the
                    // sim's push-out makes it slide along a wall; a cell change marks the path Dirty (§3.8).
                    SimVec2 before = c.Position;
                    c.Position = SimVec2.MoveAwayFrom(c.Position, targetPos, step * backpedalMul);
                    c.IsBackpedaling = true;
                    if (map != null) MarkDirtyIfCellChanged(c, before, map);
                }
            }
            // else hold band -> no move (in range, sim attacks).
        }

        // §10.3 — approach a point offset to the engaged target's side, but only
        // while outside holdDist; inside, hold and let the sim attack. The side is
        // the one the flanker already stands on (relative to the own-team centroid →
        // target axis), latched per round. A fixed RightPerp side was rotation-
        // symmetric while lineups are X-mirrored, which favoured one team (2026-11-09).
        private static void FlankMove(HeroCombatant c, HeroCombatant engaged, ICombatContext ctx, float holdDist, float step,
            SimMap map)
        {
            float sqrDist = SimVec2.SqrDistance(c.Position, engaged.Position);
            if (sqrDist > holdDist * holdDist)
            {
                if (c.FlankSide == 0) c.FlankSide = ResolveFlankSide(c, engaged, ctx);
                SimVec2 dir = Normalize(engaged.Position - c.Position);
                SimVec2 flankPos = engaged.Position + SimVec2.RightPerp(dir) * (ctx.Tuning.FlankOffset * c.FlankSide);
                if (map != null) flankPos = ClampAndSnap(flankPos, c, map); // §3.8 — into the arena, then off blocked cells
                MoveToward(c, flankPos, step, map);
            }
        }

        // +1 = right of the (own living-team centroid → target) axis, -1 = left.
        // Exactly on the axis (e.g. a lone flanker: centroid == self) -> per team: team0 +1, team1 -1,
        // i.e. the same screen side for both teams (side-swap mirror, combat-sim-core §6.8; 2026-11-20).
        // In-place iteration, no allocation; position math only (no RNG).
        internal static int ResolveFlankSide(HeroCombatant c, HeroCombatant engaged, ICombatContext ctx)
        {
            float sumX = 0f, sumY = 0f;
            int n = 0;
            var all = ctx.Combatants;
            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant a = all[i];
                if (a.TeamId != c.TeamId || !a.IsAlive) continue;
                sumX += a.Position.X;
                sumY += a.Position.Y;
                n++;
            }
            if (n == 0) return OnAxisSide(c);

            float cx = sumX / n, cy = sumY / n;
            float axX = engaged.Position.X - cx, axY = engaged.Position.Y - cy;
            float relX = c.Position.X - cx, relY = c.Position.Y - cy;
            float cross = axX * relY - axY * relX;
            if (cross < 0f) return 1;
            if (cross > 0f) return -1;
            return OnAxisSide(c);
        }

        // §10.3 axis tie: teams face opposite ways, so "right" must flip per team to stay mirror-symmetric.
        private static int OnAxisSide(HeroCombatant c) => c.TeamId == 0 ? 1 : -1;

        // §10.5 — screen a frontmost recently-attacked ally (protection outranks
        // stance), else hold at the stance engagement distance.
        private static void HoldLineMove(HeroCombatant c, HeroCombatant engaged, ICombatContext ctx, float holdDist, float step,
            float hysteresis, SimMap map)
        {
            HeroCombatant protectAlly = FindFrontmostAttackedAllyAhead(c, engaged, ctx);
            if (protectAlly != null && protectAlly.LastAttackedBy != null && protectAlly.LastAttackedBy.IsAlive)
            {
                HeroCombatant enemyOfAlly = protectAlly.LastAttackedBy;
                SimVec2 dir = Normalize(enemyOfAlly.Position - protectAlly.Position);
                SimVec2 protectPos = protectAlly.Position + dir * ctx.Tuning.HoldLineOffset; // in front of the ally
                if (map != null) protectPos = ClampAndSnap(protectPos, c, map); // §3.8 — same handling as Flank
                MoveToward(c, protectPos, step, map);
                return;
            }

            HoldAtDistance(c, engaged.Position, holdDist, step, hysteresis, backoff: false, map: map);
        }

        // Recently-attacked living ally closer to the engaged enemy than self
        // (v1 limitation: only screens allies AHEAD — spec §10.5 note).
        private static HeroCombatant FindFrontmostAttackedAllyAhead(HeroCombatant c, HeroCombatant engaged, ICombatContext ctx)
        {
            System.Collections.Generic.IReadOnlyList<HeroCombatant> all = ctx.Combatants;
            float ownSqr = SimVec2.SqrDistance(c.Position, engaged.Position);
            HeroCombatant best = null;
            float minSqr = ownSqr;

            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant a = all[i];
                if (a.TeamId != c.TeamId || ReferenceEquals(a, c) || !a.IsAlive) continue;
                if (!HeroRoleEvaluator.IsRecentlyAttacked(a) || !a.LastAttackedBy.IsAlive) continue;

                // Strict improvement only (spec §10.5): "closer to the enemy
                // than self". Ties resolve by processing order (deterministic).
                float d = SimVec2.SqrDistance(a.Position, engaged.Position);
                if (d < minSqr)
                {
                    minSqr = d;
                    best = a;
                }
            }

            return best;
        }

        // Unit vector — movement finalization only (never a branch). Degenerate
        // zero input -> zero (caller falls back to approach/no-op).
        private static SimVec2 Normalize(SimVec2 v)
        {
            float sqr = v.SqrMagnitude();
            if (sqr <= 0f) return new SimVec2(0f, 0f);
            float len = (float)Math.Sqrt(sqr);
            return new SimVec2(v.X / len, v.Y / len);
        }
    }
}
