using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Skill trigger decision (skills spec §8): per slot, either the skill's auto rule (§8.2) or — when the
    /// tactic slots hold an action of that slot's category — the first satisfied such tactic slot (§8.3).
    /// Returns the intended primary target (the caster for Self skills) or null (= do not use now).
    /// Pure queries over ctx.Combatants (processing order, in place — no allocation), NO RNG draw on any
    /// path, so adding skills never shifts BehaviorEvaluator's WeightedPick stream (S2). Ties: the
    /// combat-sim-core §6.8 key (TeamSlot ascending, cross-team → TieFirstTeam — the sim's selector rule). Range branches use squared distance (spec §7.4 / I2).
    /// </summary>
    public static class SkillTargeting
    {
        public static HeroCombatant Decide(HeroCombatant c, SkillState s, ICombatContext ctx)
        {
            if (s == null || s.Def == null) return null;
            return s.AutoEnabled ? AutoTarget(c, s.Def, ctx) : SlotTarget(c, s, ctx);
        }

        /// <summary>
        /// §7.1 — Self skills are always "in range"; otherwise range = Def.Range, or the caster's basic
        /// AttackRange when 0, compared squared.
        /// </summary>
        public static bool InSkillRange(HeroCombatant c, SkillDef def, HeroCombatant target)
        {
            if (def.TargetSide == SkillTargetSide.Self) return true;
            if (target == null) return false;
            float range = def.Range > 0f ? def.Range : c.Stats.AttackRange;
            return SimVec2.SqrDistance(c.Position, target.Position) <= range * range;
        }

        // ── §8.2 Auto rules ──────────────────────────────────────────────
        public static HeroCombatant AutoTarget(HeroCombatant c, SkillDef def, ICombatContext ctx)
        {
            switch (def.AutoRule)
            {
                case SkillAutoRule.TargetInRange:
                {
                    // The only rule with range in its condition — enemy skills never approach (§8.2).
                    // Enemy-side pick: a retreating target is skipped (team-tactics §5.2).
                    HeroCombatant t = c.CurrentTarget;
                    if (t == null || !t.IsTargetable || !InSkillRange(c, def, t)) return null;
                    return PassesHealFilter(def, t) ? t : null;
                }
                case SkillAutoRule.AllyHpBelow:
                {
                    HeroCombatant t = LowestRatioAlly(c, ctx, def.HasHeal, recentlyAttackedOnly: false);
                    return t != null && HpRatio(t) * 100f < def.AutoParam ? t : null;
                }
                case SkillAutoRule.AllyRecentlyAttacked:
                    return LowestRatioAlly(c, ctx, def.HasHeal, recentlyAttackedOnly: true);
                case SkillAutoRule.HasTarget:
                    return c.CurrentTarget != null && c.CurrentTarget.IsTargetable ? c : null; // §5.2
                case SkillAutoRule.EnemiesInRadius:
                    return CountEnemiesInRadius(c, def.Radius, ctx) >= def.AutoParam ? c : null;
                case SkillAutoRule.TargetBeyond:
                {
                    // hero-roster §4.5 — the engaged target, STRICTLY farther than AutoParam and in skill range
                    // (squared comparison; exactly AutoParam does not fire).
                    HeroCombatant t = c.CurrentTarget;
                    if (t == null || !t.IsTargetable || !InSkillRange(c, def, t)) return null;
                    if (def.AutoParam >= 0f && !(SimVec2.SqrDistance(c.Position, t.Position) > def.AutoParam * def.AutoParam))
                        return null; // a negative AutoParam is always exceeded (bad data; squaring would flip it)
                    return PassesHealFilter(def, t) ? t : null;
                }
                case SkillAutoRule.EnemyWithin:
                {
                    // hero-roster §4.5 — the nearest targetable enemy (existing tie rule), STRICTLY closer than AutoParam
                    // and in skill range (exactly AutoParam does not fire).
                    HeroCombatant t = ctx.NearestEnemy(c);
                    if (t == null || !InSkillRange(c, def, t)) return null;
                    if (!(def.AutoParam > 0f) || !(SimVec2.SqrDistance(c.Position, t.Position) < def.AutoParam * def.AutoParam))
                        return null; // AutoParam <= 0 never fires (validator Error)
                    return PassesHealFilter(def, t) ? t : null;
                }
                default:
                    return null; // None — never auto-cast
            }
        }

        // ── §8.3 Tactic-slot path ────────────────────────────────────────
        /// <summary>
        /// First (SlotIndex order) Enabled tactic slot of this skill slot's category whose condition holds
        /// AND whose selector yields a target; a null target falls through to the next slot. Other slots'
        /// skill actions are ignored. No RNG.
        /// </summary>
        public static HeroCombatant SlotTarget(HeroCombatant c, SkillState s, ICombatContext ctx)
        {
            TacticSlot[] slots = c.TacticSlots;
            if (slots == null || s.Def == null) return null;

            ActionCategory category = s.Category;
            for (int i = 0; i < slots.Length; i++)
            {
                ref TacticSlot slot = ref slots[i];
                if (!slot.Enabled || slot.ActionCategory != category) continue;
                if (!ConditionEvaluator.Eval(in slot, c, ctx)) continue;

                HeroCombatant t = ResolveSelector(c, s.Def, slot.ActionSelector, ctx);
                if (t != null) return t;
            }
            return null;
        }

        /// <summary>
        /// Selector table (§8.3), resolved on the SKILL's side. Enemy picks out of range → null (enemy skills
        /// never approach); Ally picks may be out of range (→ approach, §8.4). Selectors outside the table
        /// (None / HighestHP) → null.
        /// </summary>
        public static HeroCombatant ResolveSelector(HeroCombatant c, SkillDef def, TargetSelector sel, ICombatContext ctx)
        {
            bool known = sel == TargetSelector.Default || sel == TargetSelector.LowestHP || sel == TargetSelector.Nearest;
            if (!known) return null;

            switch (def.TargetSide)
            {
                case SkillTargetSide.Self:
                    // An EnemiesInRadius skill (taunt) used from a slot still needs >= 1 enemy in radius
                    // (no empty casts, §8.3).
                    if (def.AutoRule == SkillAutoRule.EnemiesInRadius && CountEnemiesInRadius(c, def.Radius, ctx) < 1)
                        return null;
                    return c;

                case SkillTargetSide.Enemy:
                {
                    HeroCombatant t;
                    switch (sel)
                    {
                        case TargetSelector.Default: t = c.CurrentTarget; break; // engaged
                        case TargetSelector.LowestHP: t = ctx.SelectEnemy(c, TargetSelector.LowestHP); break;
                        default: t = ctx.NearestEnemy(c); break;                 // Nearest
                    }
                    // Enemy single target: retreating heroes excluded (team-tactics §5.2; NearestEnemy/SelectEnemy
                    // already filter, the Default = engaged target is checked here).
                    if (t == null || !t.IsTargetable || !InSkillRange(c, def, t)) return null;
                    return PassesHealFilter(def, t) ? t : null;
                }

                case SkillTargetSide.Ally:
                    switch (sel)
                    {
                        case TargetSelector.Default:
                            // The auto rule's target-selection part, without its threshold (the slot
                            // condition plays that role).
                            return LowestRatioAlly(c, ctx, def.HasHeal,
                                recentlyAttackedOnly: def.AutoRule == SkillAutoRule.AllyRecentlyAttacked);
                        case TargetSelector.LowestHP:
                            return LowestRatioAlly(c, ctx, def.HasHeal, recentlyAttackedOnly: false);
                        default:
                            return NearestAllyOrSelf(c, ctx, def.HasHeal);
                    }

                default:
                    return null; // TargetSide None (bad data)
            }
        }

        // ── Queries ──────────────────────────────────────────────────────

        // Living ally (self included) with the lowest HP ratio; optionally only recently attacked ones
        // (AttackedRecency > 0); full-HP heroes skipped for heal skills. Tie → §6.8 key.
        private static HeroCombatant LowestRatioAlly(HeroCombatant c, ICombatContext ctx, bool healFilter,
            bool recentlyAttackedOnly)
        {
            IReadOnlyList<HeroCombatant> all = ctx.Combatants;
            HeroCombatant best = null;
            float bestRatio = 0f;

            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant a = all[i];
                if (a.TeamId != c.TeamId || !a.IsAlive) continue;
                if (recentlyAttackedOnly && !(a.AttackedRecency > 0f)) continue;
                if (healFilter && IsFullHp(a)) continue;

                float ratio = HpRatio(a);
                if (best == null || ratio < bestRatio || (ratio == bestRatio && IsTieBreakLess(a, best, ctx)))
                {
                    best = a;
                    bestRatio = ratio;
                }
            }
            return best;
        }

        // Nearest living ally excluding self; none → self (§8.3 Ally Nearest). Heal filter applies to both.
        private static HeroCombatant NearestAllyOrSelf(HeroCombatant c, ICombatContext ctx, bool healFilter)
        {
            IReadOnlyList<HeroCombatant> all = ctx.Combatants;
            HeroCombatant best = null;
            float bestSqr = 0f;

            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant a = all[i];
                if (a.TeamId != c.TeamId || ReferenceEquals(a, c) || !a.IsAlive) continue;
                if (healFilter && IsFullHp(a)) continue;

                float sqr = SimVec2.SqrDistance(c.Position, a.Position);
                if (best == null || sqr < bestSqr || (sqr == bestSqr && IsTieBreakLess(a, best, ctx)))
                {
                    best = a;
                    bestSqr = sqr;
                }
            }

            if (best != null) return best;
            return healFilter && IsFullHp(c) ? null : c;
        }

        public static int CountEnemiesInRadius(HeroCombatant c, float radius, ICombatContext ctx)
        {
            if (!(radius > 0f)) return 0;
            float sqrRadius = radius * radius;
            IReadOnlyList<HeroCombatant> all = ctx.Combatants;
            int n = 0;
            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant e = all[i];
                if (e.TeamId == c.TeamId || !e.IsAlive) continue;
                if (SimVec2.SqrDistance(c.Position, e.Position) <= sqrRadius) n++;
            }
            return n;
        }

        // §8.2 common filter — a Heal skill never picks a full-HP target (no wasted cast).
        private static bool PassesHealFilter(SkillDef def, HeroCombatant t) => !def.HasHeal || !IsFullHp(t);

        private static bool IsFullHp(HeroCombatant x) => x.CurrentHp >= x.Stats.MaxHp;

        private static float HpRatio(HeroCombatant x) => x.Stats.MaxHp > 0f ? x.CurrentHp / x.Stats.MaxHp : 0f;

        // combat-sim-core §6.8 rule 4 key (TeamSlot ascending; cross-team → the round's TieFirstTeam). A null
        // incumbent always loses so the first candidate wins.
        private static bool IsTieBreakLess(HeroCombatant candidate, HeroCombatant incumbent, ICombatContext ctx) =>
            CombatSimulation.IsTieBreakLess(candidate, incumbent, ctx.TieFirstTeam);
    }
}
