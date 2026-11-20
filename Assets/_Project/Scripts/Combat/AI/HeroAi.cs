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
    /// </summary>
    public static class HeroAi
    {
        public static void ApplyMovement(HeroCombatant c, HeroCombatant engaged, ICombatContext ctx, float dt)
        {
            c.IsBackpedaling = false; // view-only flag (combat-baseline §3): only the Retreat back-off branch raises it
            float step = c.EffectiveMoveSpeed * dt; // skills §4.3: = Stats.MoveSpeed exactly when no MoveSpeed StatMod
            float holdDist = c.Stats.AttackRange * ctx.HoldMulOf(c.TeamId); // engagement distance (team-tactics §6)
            float hysteresis = ctx.Tuning.HoldHysteresis;

            switch (c.Role.Position)
            {
                case PositionBehavior.Advance:
                    // Charge — ignores holdDist (the aggressive identity); may
                    // overlap the target (no v1 physics).
                    c.Position = SimVec2.MoveTowards(c.Position, engaged.Position, step);
                    break;
                case PositionBehavior.Flank:
                    FlankMove(c, engaged, ctx, holdDist, step);
                    break;
                case PositionBehavior.Retreat:
                    // Only role allowed to back off (ranged kiting) — at the backpedal speed (combat-baseline §3);
                    // a Skirmish ranged hero backpedals faster (per-hero override, team-tactics §3.2).
                    HoldAtDistance(c, engaged.Position, holdDist, step, hysteresis, backoff: true,
                        backpedalMul: c.ResolveBackpedalMul(ctx.Tuning.BackpedalSpeedMul));
                    break;
                case PositionBehavior.HoldLine:
                    HoldLineMove(c, engaged, ctx, holdDist, step, hysteresis);
                    break;
                // Roam + None/default: approach-and-hold, never back off (melee
                // never steps backward; also the role-less fallback -> holdDist
                // = AttackRange, so it engages at max range like the old chase).
                case PositionBehavior.Roam:
                default:
                    HoldAtDistance(c, engaged.Position, holdDist, step, hysteresis, backoff: false);
                    break;
            }
        }

        // Shared: keep holdDist from targetPos (spec §10.2). holdDist <= range
        // (HoldMul <= 1.0) so the hold band is always inside attack range -> a
        // holding hero always attacks -> no deadlock. Squared distance (I2).
        // Back-off = backpedal (combat-baseline §3): step × backpedalMul, and the
        // view-only IsBackpedaling flag is raised (ApplyMovement cleared it first).
        private static void HoldAtDistance(HeroCombatant c, SimVec2 targetPos, float holdDist, float step,
            float hysteresis, bool backoff, float backpedalMul = 1f)
        {
            float sqrDist = SimVec2.SqrDistance(c.Position, targetPos);
            float holdSqr = holdDist * holdDist;

            if (sqrDist > holdSqr)
            {
                c.Position = SimVec2.MoveTowards(c.Position, targetPos, step);       // too far -> close in
            }
            else if (backoff)
            {
                float lower = holdDist * hysteresis;
                if (sqrDist < lower * lower)
                {
                    // too close -> back off facing the target (Retreat only)
                    c.Position = SimVec2.MoveAwayFrom(c.Position, targetPos, step * backpedalMul);
                    c.IsBackpedaling = true;
                }
            }
            // else hold band -> no move (in range, sim attacks).
        }

        // §10.3 — approach a point offset to the engaged target's side, but only
        // while outside holdDist; inside, hold and let the sim attack. The side is
        // the one the flanker already stands on (relative to the own-team centroid →
        // target axis), latched per round. A fixed RightPerp side was rotation-
        // symmetric while lineups are X-mirrored, which favoured one team (2026-11-09).
        private static void FlankMove(HeroCombatant c, HeroCombatant engaged, ICombatContext ctx, float holdDist, float step)
        {
            float sqrDist = SimVec2.SqrDistance(c.Position, engaged.Position);
            if (sqrDist > holdDist * holdDist)
            {
                if (c.FlankSide == 0) c.FlankSide = ResolveFlankSide(c, engaged, ctx);
                SimVec2 dir = Normalize(engaged.Position - c.Position);
                SimVec2 flankPos = engaged.Position + SimVec2.RightPerp(dir) * (ctx.Tuning.FlankOffset * c.FlankSide);
                c.Position = SimVec2.MoveTowards(c.Position, flankPos, step);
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
        private static void HoldLineMove(HeroCombatant c, HeroCombatant engaged, ICombatContext ctx, float holdDist, float step, float hysteresis)
        {
            HeroCombatant protectAlly = FindFrontmostAttackedAllyAhead(c, engaged, ctx);
            if (protectAlly != null && protectAlly.LastAttackedBy != null && protectAlly.LastAttackedBy.IsAlive)
            {
                HeroCombatant enemyOfAlly = protectAlly.LastAttackedBy;
                SimVec2 dir = Normalize(enemyOfAlly.Position - protectAlly.Position);
                SimVec2 protectPos = protectAlly.Position + dir * ctx.Tuning.HoldLineOffset; // in front of the ally
                c.Position = SimVec2.MoveTowards(c.Position, protectPos, step);
                return;
            }

            HoldAtDistance(c, engaged.Position, holdDist, step, hysteresis, backoff: false);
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
