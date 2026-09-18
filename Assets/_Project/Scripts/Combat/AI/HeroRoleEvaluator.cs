using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Role tier: priority Reaction override (combat-ai spec §8) + default
    /// action target (§9). Reads per-combatant countdown timers only
    /// (AttackedRecency/KilledRecency &gt; 0, improvement I4) — never an
    /// absolute clock. Iterates ctx.Combatants in place (no allocation).
    /// </summary>
    public static class HeroRoleEvaluator
    {
        // ── §8 Reaction (priority override) ──────────────────────────────
        public static HeroCombatant GetReactionTarget(HeroCombatant c, ICombatContext ctx)
        {
            if (c.Role.Reaction == ReactionPattern.None || c.Role.Reaction == ReactionPattern.Independent)
                return null;

            // Lock still held (anti-jitter, spec §8.3) — countdown, no wall clock.
            if (c.ReactionLockedTarget != null && c.ReactionLockedTarget.IsAlive && c.ReactionLockRemaining > 0f)
                return c.ReactionLockedTarget;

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
            c.ReactionLockRemaining = ctx.Tuning.ReactionLockDurationSeconds;  // TickTimers counts this down (§11.2)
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
                if (!IsRecentlyAttacked(a) || !a.LastAttackedBy.IsAlive) continue;

                float ratio = HpRatio(a);
                if (ratio < lowestRatio || (ratio == lowestRatio && IsHeroIdLess(a, bestAlly)))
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
                if (a.CurrentTarget == null || !a.CurrentTarget.IsAlive) continue;

                float sqr = SimVec2.SqrDistance(c.Position, a.Position);
                if (nearestAlly == null || sqr < nearestSqr || (sqr == nearestSqr && IsHeroIdLess(a, nearestAlly)))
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
                if (!IsRecentlyKilled(a) || !a.LastKilledBy.IsAlive) continue;

                if (a.KilledRecency > highestRecency ||
                    (a.KilledRecency == highestRecency && IsHeroIdLess(a, bestAlly)))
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
                if (e.TeamId == c.TeamId || !e.IsAlive) continue;

                float ratio = HpRatio(e);
                if (ratio >= 0.3f) continue;
                if (ratio < lowestRatio || (ratio == lowestRatio && IsHeroIdLess(e, weakest)))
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
        // Ties within a class broken by nearest (then HeroId).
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
                if (e.TeamId == c.TeamId || !e.IsAlive || e.ClassId != classId) continue;

                float sqr = SimVec2.SqrDistance(c.Position, e.Position);
                if (nearest == null || sqr < nearestSqr || (sqr == nearestSqr && IsHeroIdLess(e, nearest)))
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

        // Deterministic tie-break: HeroId ascending (ordinal). A null incumbent
        // always loses so the first candidate wins.
        private static bool IsHeroIdLess(HeroCombatant candidate, HeroCombatant incumbent) =>
            incumbent == null || string.CompareOrdinal(candidate.HeroId, incumbent.HeroId) < 0;
    }
}
