using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Role tier: priority Reaction override (combat-ai spec §8) + default
    /// action target (§9). Reads per-combatant countdown timers only
    /// (AttackedRecency/KilledRecency &gt; 0, improvement I4) — never an
    /// absolute clock. Iterates ctx.Combatants in place (no allocation).
    /// Every ENEMY candidate must be IsTargetable (alive and not retreating, team-tactics §5.2); ally-side
    /// conditions (which ally was attacked / is targeting / was killed) keep IsAlive.
    /// </summary>
    public static class HeroRoleEvaluator
    {
        // ── §8 Reaction (priority override) ──────────────────────────────
        public static HeroCombatant GetReactionTarget(HeroCombatant c, ICombatContext ctx)
        {
            if (c.Role.Reaction == ReactionPattern.None || c.Role.Reaction == ReactionPattern.Independent)
                return null;

            // Lock held until the locked target dies (combat-baseline §5, replaces the 1 s lock of §8.3).
            // No time escape; released only by the target's death or the round reset (ResetRoundAiState).
            // A retreating locked target (team-tactics §5.2) is SKIPPED, not released: no reaction this beat, the
            // lock stays and is valid again when the target returns.
            HeroCombatant locked = c.ReactionLockedTarget;
            if (locked != null && locked.IsAlive)
                return locked.IsTargetable ? locked : null;

            HeroCombatant t;
            switch (c.Role.Reaction)
            {
                case ReactionPattern.Protector: t = FindProtector(c, ctx); break;
                case ReactionPattern.Assistant: t = FindAssistant(c, ctx); break;
                case ReactionPattern.Avenger: t = FindAvenger(c, ctx); break;
                case ReactionPattern.Opportunist: t = FindOpportunist(c, ctx); break;
                default: t = null; break;
            }

            if (t == null) return null;

            c.ReactionLockedTarget = t;
            return t;
        }

        // Ally (Self excluded, alive) with the lowest HP ratio that was recently
        // attacked by a still-alive enemy -> retaliate on that enemy.
        private static HeroCombatant FindProtector(HeroCombatant c, ICombatContext ctx)
        {
            IReadOnlyList<HeroCombatant> all = ctx.Combatants;
            HeroCombatant bestAlly = null;
            float lowestRatio = float.MaxValue;

            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant a = all[i];
                if (a.TeamId != c.TeamId || ReferenceEquals(a, c) || !a.IsAlive) continue;
                if (!IsRecentlyAttacked(a) || !a.LastAttackedBy.IsTargetable) continue;

                float ratio = HpRatio(a);
                if (ratio < lowestRatio || (ratio == lowestRatio && IsTieBreakLess(a, bestAlly, ctx)))
                {
                    lowestRatio = ratio;
                    bestAlly = a;
                }
            }

            return bestAlly?.LastAttackedBy;
        }

        // Nearest ally with a valid current target -> focus-fire that target.
        private static HeroCombatant FindAssistant(HeroCombatant c, ICombatContext ctx)
        {
            IReadOnlyList<HeroCombatant> all = ctx.Combatants;
            HeroCombatant nearestAlly = null;
            float nearestSqr = 0f;

            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant a = all[i];
                if (a.TeamId != c.TeamId || ReferenceEquals(a, c) || !a.IsAlive) continue;
                if (a.CurrentTarget == null || !a.CurrentTarget.IsTargetable) continue;

                float sqr = SimVec2.SqrDistance(c.Position, a.Position);
                if (nearestAlly == null || sqr < nearestSqr || (sqr == nearestSqr && IsTieBreakLess(a, nearestAlly, ctx)))
                {
                    nearestSqr = sqr;
                    nearestAlly = a;
                }
            }

            return nearestAlly?.CurrentTarget;
        }

        // Teammate (dead included) most-recently killed by a still-alive enemy
        // -> avenge on that enemy. Dead allies stay in Combatants; their
        // KilledRecency keeps decaying (improvement I6) so this expires.
        private static HeroCombatant FindAvenger(HeroCombatant c, ICombatContext ctx)
        {
            IReadOnlyList<HeroCombatant> all = ctx.Combatants;
            HeroCombatant bestAlly = null;
            float highestRecency = 0f;

            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant a = all[i];
                if (a.TeamId != c.TeamId || ReferenceEquals(a, c)) continue;   // alive or dead
                if (!IsRecentlyKilled(a) || !a.LastKilledBy.IsTargetable) continue;

                if (a.KilledRecency > highestRecency ||
                    (a.KilledRecency == highestRecency && IsTieBreakLess(a, bestAlly, ctx)))
                {
                    highestRecency = a.KilledRecency;
                    bestAlly = a;
                }
            }

            return bestAlly?.LastKilledBy;
        }

        // Lowest-HP-ratio enemy below 30% -> execute. None qualifying -> null.
        private static HeroCombatant FindOpportunist(HeroCombatant c, ICombatContext ctx)
        {
            IReadOnlyList<HeroCombatant> all = ctx.Combatants;
            HeroCombatant weakest = null;
            float lowestRatio = float.MaxValue;

            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant e = all[i];
                if (e.TeamId == c.TeamId || !e.IsTargetable) continue;

                float ratio = HpRatio(e);
                if (ratio >= 0.3f) continue;
                if (ratio < lowestRatio || (ratio == lowestRatio && IsTieBreakLess(e, weakest, ctx)))
                {
                    lowestRatio = ratio;
                    weakest = e;
                }
            }

            return weakest;
        }

        // ── §9 Default action target ─────────────────────────────────────
        public static HeroCombatant GetDefaultTarget(HeroCombatant c, ICombatContext ctx)
        {
            switch (c.Role.Target)
            {
                case TargetPriority.Nearest: return ctx.SelectEnemy(c, TargetSelector.Nearest);
                case TargetPriority.LowestHP: return ctx.SelectEnemy(c, TargetSelector.LowestHP);
                case TargetPriority.HighestHP: return ctx.SelectEnemy(c, TargetSelector.HighestHP);
                case TargetPriority.HighestThreat: return FindHighestThreat(c, ctx);
                default: return null;                        // None
            }
        }

        // v1 hard-coded threat: Healer first, else Mage, else nearest (spec §9).
        // Ties within a class broken by nearest (then the §6.8 tie-break key).
        private static HeroCombatant FindHighestThreat(HeroCombatant c, ICombatContext ctx)
        {
            HeroCombatant healer = NearestEnemyOfClass(c, ctx, "Healer");
            if (healer != null) return healer;

            HeroCombatant mage = NearestEnemyOfClass(c, ctx, "Mage");
            if (mage != null) return mage;

            return ctx.NearestEnemy(c);
        }

        private static HeroCombatant NearestEnemyOfClass(HeroCombatant c, ICombatContext ctx, string classId)
        {
            IReadOnlyList<HeroCombatant> all = ctx.Combatants;
            HeroCombatant nearest = null;
            float nearestSqr = 0f;

            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant e = all[i];
                if (e.TeamId == c.TeamId || !e.IsTargetable || e.ClassId != classId) continue;

                float sqr = SimVec2.SqrDistance(c.Position, e.Position);
                if (nearest == null || sqr < nearestSqr || (sqr == nearestSqr && IsTieBreakLess(e, nearest, ctx)))
                {
                    nearestSqr = sqr;
                    nearest = e;
                }
            }

            return nearest;
        }

        // ── Recency predicates (countdown, no subtraction — improvement I4) ──
        public static bool IsRecentlyAttacked(HeroCombatant x) => x.LastAttackedBy != null && x.AttackedRecency > 0f;
        public static bool IsRecentlyKilled(HeroCombatant x) => x.LastKilledBy != null && x.KilledRecency > 0f;

        private static float HpRatio(HeroCombatant x) => x.Stats.MaxHp > 0f ? x.CurrentHp / x.Stats.MaxHp : 0f;

        // Deterministic tie-break = combat-sim-core §6.8 rule 4 key (TeamSlot ascending; cross-team → the round's
        // TieFirstTeam), HeroId-independent. A null incumbent always loses so the first candidate wins.
        private static bool IsTieBreakLess(HeroCombatant candidate, HeroCombatant incumbent, ICombatContext ctx) =>
            CombatSimulation.IsTieBreakLess(candidate, incumbent, ctx.TieFirstTeam);
    }
}
