using System;
using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// One team's leader as the sim sees it for the CURRENT round (deck-leader spec §6.2 / §7.1): the hero named by
    /// TeamTactics.LeaderHeroId if it was alive at round start, plus its trait. Empty (Leader null) when the leader
    /// was dead at round start or the team has none. Built by the CombatSimulation ctor; "the leader is alive" is
    /// re-checked at every use (<see cref="IsActive"/>, spec §7.0).
    /// </summary>
    public readonly struct LeaderSide
    {
        public readonly HeroCombatant Leader;
        public readonly LeaderTraitDef Trait;

        public LeaderSide(HeroCombatant leader, LeaderTraitDef trait)
        {
            Leader = leader;
            Trait = trait;
        }

        /// <summary>This round's effect kind (None when there is no leader or its trait is null). Not alive-checked.</summary>
        public LeaderEffectType Effect => Leader != null && Trait != null ? Trait.EffectType : LeaderEffectType.None;

        /// <summary>An effect exists AND the leader is alive right now (the use-time condition, spec §7.0).</summary>
        public bool IsActive => Leader != null && Trait != null && Leader.IsAlive;

        /// <summary>true when this side's effect can add a damage term (given or taken) — widens the sim's damage gate (§7.2).</summary>
        public bool AffectsDamage
        {
            get
            {
                switch (Effect)
                {
                    case LeaderEffectType.MeleeDamageUp:
                    case LeaderEffectType.OpeningRush:
                    case LeaderEffectType.LeaderAuraTakenDown:
                    case LeaderEffectType.ExecuteDamageUp:
                    case LeaderEffectType.GuardOath:
                    // hero-roster §10.4 — new given / taken / mark terms (each term is 0 → DamageMul still returns exactly 1).
                    case LeaderEffectType.OpTacticAmplify:
                    case LeaderEffectType.LeaderTakenDown:
                    case LeaderEffectType.MarkHighestHp:
                    case LeaderEffectType.ProjectileDamageUp:
                    case LeaderEffectType.RangedTakenDown:
                    case LeaderEffectType.SkillDamageUp:
                        return true;
                    default:
                        return false;
                }
            }
        }
    }

    /// <summary>
    /// Pure leader-effect rules (deck-leader spec §6–§7) shared by the sim, the status-icon row and the tests.
    /// No RNG, no allocation, never touches IGameDataProvider (numbers come from the assembly-resolved
    /// LeaderTraitDef). Every term is 0 unless the side's leader is alive at the moment of the call.
    /// </summary>
    public static class LeaderRules
    {
        // ── §6.2 / §7.7 round start ─────────────────────────────────────
        /// <summary>
        /// The round's leader side (§7.7 step 6): the team's hero whose HeroId = <paramref name="leaderHeroId"/>, only
        /// when alive at round start; otherwise empty (no leader effect this round).
        /// </summary>
        public static LeaderSide ResolveSide(IReadOnlyList<HeroCombatant> combatants, int teamId, string leaderHeroId)
        {
            if (combatants == null || string.IsNullOrEmpty(leaderHeroId)) return default;
            for (int i = 0; i < combatants.Count; i++)
            {
                HeroCombatant c = combatants[i];
                if (c != null && c.TeamId == teamId && c.HeroId == leaderHeroId)
                    return c.IsAlive ? new LeaderSide(c, c.LeaderTrait) : default;
            }
            return default;
        }

        /// <summary>
        /// §6.3 — the automatic leader: the HeroId of the first LIVING hero of <paramref name="team"/> in list
        /// order (assembly order = TeamSlot order). null when nobody is alive (a wipe ends the match — no window).
        /// </summary>
        public static string AutoLeader(IReadOnlyList<HeroCombatant> team)
        {
            if (team == null) return null;
            for (int i = 0; i < team.Count; i++)
            {
                HeroCombatant c = team[i];
                if (c != null && c.IsAlive && !string.IsNullOrEmpty(c.HeroId)) return c.HeroId;
            }
            return null;
        }

        // ── §7.2 damage terms ───────────────────────────────────────────
        /// <summary>
        /// The leader GIVEN term of one damage application (§7.2 table), judged now. <paramref name="side"/> = the
        /// ATTACKER's team side (the attacker may already be dead — only the leader's life is checked).
        /// MeleeDamageUp +P1 for a melee attacker; OpeningRush +P3 while <paramref name="tickStartElapsed"/> &lt; P1;
        /// ExecuteDamageUp +P2 when the target's HP right before this damage &lt; its MaxHp × P1. All three damage
        /// kinds. 0 otherwise.
        /// </summary>
        public static float GivenTerm(HeroCombatant attacker, HeroCombatant target, in LeaderSide side, float tickStartElapsed) =>
            GivenTerm(attacker, target, in side, tickStartElapsed, TacticDamageKind.BasicAttack, false, 0f);

        /// <summary>
        /// The full leader GIVEN term (deck-leader §7.2 + hero-roster §10.5), judged now. On top of the 4-argument form:
        /// OpTacticAmplify = (float)(<paramref name="opTerm"/> × (P1 − 1)) where opTerm = the 운영 slot's given term that
        /// actually applied to this damage (FocusFire bonus — never DoT —, AllIn bonus, LastStand perDeath × stacks; 0
        /// otherwise); ProjectileDamageUp +P1 when <paramref name="projectile"/>; SkillDamageUp +P1 for
        /// <see cref="TacticDamageKind.Skill"/> only (DoT and basic attacks excluded).
        /// </summary>
        public static float GivenTerm(HeroCombatant attacker, HeroCombatant target, in LeaderSide side, float tickStartElapsed,
            TacticDamageKind kind, bool projectile, float opTerm)
        {
            if (attacker == null || !side.IsActive) return 0f;
            LeaderTraitDef d = side.Trait;
            switch (d.EffectType)
            {
                case LeaderEffectType.MeleeDamageUp:
                case LeaderEffectType.OpeningRush:
                    return GivenTeamTerm(attacker, in side, tickStartElapsed);
                case LeaderEffectType.ExecuteDamageUp:
                    return target != null && IsExecuteHp(target, d.P1) ? d.P2 : 0f;
                case LeaderEffectType.OpTacticAmplify:
                    return OpAmplifyTerm(opTerm, d.P1);
                case LeaderEffectType.ProjectileDamageUp:
                    return projectile ? d.P1 : 0f;
                case LeaderEffectType.SkillDamageUp:
                    return kind == TacticDamageKind.Skill ? d.P1 : 0f;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// hero-roster §10.5.1 — the OpTacticAmplify share of a 운영 given term: (float)(opTerm × (float)(P1 − 1)); 0 when
        /// the term is 0. Added to the given sum as the leader given term → sum = term + term × (P1 − 1) (fixed shape).
        /// </summary>
        public static float OpAmplifyTerm(float opTerm, float p1)
        {
            if (opTerm == 0f) return 0f;
            float k = (float)(p1 - 1f);
            return (float)(opTerm * k);
        }

        /// <summary>
        /// The target-INDEPENDENT part of the given term (MeleeDamageUp, OpeningRush) — what the status-icon row
        /// shows (§8.3.1). ExecuteDamageUp (target-dependent) is never here.
        /// </summary>
        public static float GivenTeamTerm(HeroCombatant attacker, in LeaderSide side, float tickStartElapsed)
        {
            if (attacker == null || !side.IsActive) return 0f;
            LeaderTraitDef d = side.Trait;
            switch (d.EffectType)
            {
                case LeaderEffectType.MeleeDamageUp:
                    return !TeamTacticRules.IsRanged(attacker) ? d.P1 : 0f;
                case LeaderEffectType.OpeningRush:
                    return IsRushTime(d, tickStartElapsed) ? d.P3 : 0f;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// The leader TAKEN term (§7.2 table), judged now. <paramref name="side"/> = the TARGET's team side.
        /// LeaderAuraTakenDown −P2 when the target is within P1 of the leader (squared, boundary inclusive — the leader
        /// itself is at distance 0); GuardOath −P3 while the target's GuardOathTicks &gt; 0. 0 otherwise.
        /// </summary>
        public static float TakenTerm(HeroCombatant target, in LeaderSide side)
        {
            if (target == null || !side.IsActive) return 0f;
            LeaderTraitDef d = side.Trait;
            switch (d.EffectType)
            {
                case LeaderEffectType.LeaderAuraTakenDown:
                    return IsInAura(target, side.Leader, d.P1) ? -d.P2 : 0f;
                case LeaderEffectType.GuardOath:
                    return target.GuardOathTicks > 0 ? -d.P3 : 0f;
                case LeaderEffectType.LeaderTakenDown:      // hero-roster §10.5.2 — the leader itself only
                    return ReferenceEquals(target, side.Leader) ? -d.P1 : 0f;
                case LeaderEffectType.RangedTakenDown:      // hero-roster §10.5.7 — ranged allies (✅Q16)
                    return TeamTacticRules.IsRanged(target) ? -d.P1 : 0f;
                default:
                    return 0f;
            }
        }

        // ── hero-roster §10.5.3 MarkHighestHp ───────────────────────────
        /// <summary>
        /// The mark TAKEN term: +P1 when <paramref name="markSide"/> (the target's OPPOSING team side) is MarkHighestHp,
        /// its leader is alive now and <paramref name="target"/> is that side's current mark. 0 otherwise.
        /// </summary>
        public static float MarkTerm(HeroCombatant target, in LeaderSide markSide, HeroCombatant mark)
        {
            if (target == null || mark == null || markSide.Effect != LeaderEffectType.MarkHighestHp || !markSide.IsActive)
                return 0f;
            return ReferenceEquals(target, mark) ? markSide.Trait.P1 : 0f;
        }

        /// <summary>
        /// The mark pick: the LIVING hero of <paramref name="enemyTeam"/> with the highest Stats.MaxHp (float &gt;); equal →
        /// CombatSimulation.IsTieBreakLess (same team → lower TeamSlot). null when nobody of that team is alive.
        /// </summary>
        public static HeroCombatant PickMark(IReadOnlyList<HeroCombatant> combatants, int enemyTeam)
        {
            if (combatants == null) return null;
            HeroCombatant best = null;
            float bestHp = 0f;
            for (int i = 0; i < combatants.Count; i++)
            {
                HeroCombatant c = combatants[i];
                if (c == null || c.TeamId != enemyTeam || !c.IsAlive) continue;
                float hp = c.Stats.MaxHp;
                if (best == null || hp > bestHp || (hp == bestHp && CombatSimulation.IsTieBreakLess(c, best, enemyTeam)))
                {
                    best = c;
                    bestHp = hp;
                }
            }
            return best;
        }

        // ── hero-roster §10.5.4 BloodScent ──────────────────────────────
        /// <summary>
        /// BloodScent judgement at a tick start: the side is BloodScent, its leader lives, and some LIVING hero of
        /// <paramref name="enemyTeam"/> (retreating / airborne included) has CurrentHp ≤ (float)(MaxHp × P2) (inclusive).
        /// </summary>
        public static bool IsBloodScentOn(IReadOnlyList<HeroCombatant> combatants, int enemyTeam, in LeaderSide side)
        {
            if (combatants == null || side.Effect != LeaderEffectType.BloodScent || !side.IsActive) return false;
            float frac = side.Trait.P2;
            for (int i = 0; i < combatants.Count; i++)
            {
                HeroCombatant c = combatants[i];
                if (c == null || c.TeamId != enemyTeam || !c.IsAlive) continue;
                float threshold = (float)(c.Stats.MaxHp * frac); // pinned (see IsExecuteHp)
                if (c.CurrentHp <= threshold) return true;
            }
            return false;
        }

        /// <summary>The side's heroes' attack-interval factor from BloodScent: (float)(1 − P1) while on, else 1.</summary>
        public static float BloodScentCdMul(IReadOnlyList<HeroCombatant> combatants, int enemyTeam, in LeaderSide side) =>
            IsBloodScentOn(combatants, enemyTeam, in side) ? (float)(1f - side.Trait.P1) : 1f;

        // ── hero-roster §10.5.8 SamePersonalityHaste ───────────────────
        /// <summary>Personality match: both ids equal and non-zero (the leader matches itself unless its id is 0).</summary>
        public static bool SharesPersonality(HeroCombatant a, HeroCombatant leader) =>
            a != null && leader != null && a.PersonalityId != 0 && a.PersonalityId == leader.PersonalityId;

        /// <summary>An ally's attack-interval factor from SamePersonalityHaste: (float)(1 − P1) when matching and the leader lives, else 1.</summary>
        public static float SamePersonalityCdMul(HeroCombatant a, in LeaderSide side)
        {
            if (side.Effect != LeaderEffectType.SamePersonalityHaste || !side.IsActive) return 1f;
            return SharesPersonality(a, side.Leader) ? (float)(1f - side.Trait.P1) : 1f;
        }

        // ── hero-roster §10.5.5 SlowEnemyRanged ────────────────────────
        /// <summary>
        /// A hero's move factor from the OPPOSING team's SlowEnemyRanged (<paramref name="enemySide"/>): (float)(1 − P1)
        /// for a ranged hero (IsRanged, ✅Q16) while that leader lives, else 1.
        /// </summary>
        public static float SlowEnemyMoveMul(HeroCombatant c, in LeaderSide enemySide)
        {
            if (c == null || enemySide.Effect != LeaderEffectType.SlowEnemyRanged || !enemySide.IsActive) return 1f;
            return TeamTacticRules.IsRanged(c) ? (float)(1f - enemySide.Trait.P1) : 1f;
        }

        // ── hero-roster §10.5.10 SharedSkillCooldownDown ───────────────
        /// <summary>
        /// Tag match: both heroes have a genetic skill and they share at least one non-None tag (SkillDef.SharesTagWith).
        /// The leader matches itself when its genetic skill has a tag; a tagless leader skill matches nobody.
        /// </summary>
        public static bool SharesGeneticSkillTag(HeroCombatant a, HeroCombatant leader)
        {
            if (a == null || leader == null) return false;
            SkillDef mine = a.Skills[HeroCombatant.GeneticSkillIndex].Def;
            SkillDef theirs = leader.Skills[HeroCombatant.GeneticSkillIndex].Def;
            return mine != null && theirs != null && mine.SharesTagWith(theirs);
        }

        // ── hero-roster §10.5.11 HealShare ─────────────────────────────
        /// <summary>
        /// The HealShare recipient: the LIVING ally of <paramref name="target"/> (same team, not the target; retreating /
        /// airborne included) with the lowest (float)(CurrentHp / MaxHp); MaxHp ≤ 0 skipped; equal →
        /// CombatSimulation.IsTieBreakLess (lower TeamSlot). null when there is none.
        /// </summary>
        public static HeroCombatant PickHealShareRecipient(IReadOnlyList<HeroCombatant> combatants, HeroCombatant target)
        {
            if (combatants == null || target == null) return null;
            HeroCombatant best = null;
            float bestRatio = 0f;
            for (int i = 0; i < combatants.Count; i++)
            {
                HeroCombatant c = combatants[i];
                if (c == null || ReferenceEquals(c, target) || c.TeamId != target.TeamId || !c.IsAlive) continue;
                if (!(c.Stats.MaxHp > 0f)) continue;
                float ratio = (float)(c.CurrentHp / c.Stats.MaxHp);
                if (best == null || ratio < bestRatio ||
                    (ratio == bestRatio && CombatSimulation.IsTieBreakLess(c, best, target.TeamId)))
                {
                    best = c;
                    bestRatio = ratio;
                }
            }
            return best;
        }

        // ── hero-roster §10.5.1 OpTacticAmplify (non-damage parts) ─────
        /// <summary>Lower bound of an amplified OpeningBurst phase factor (data-mistake guard).</summary>
        public const float AmplifiedPhaseMulFloor = 0.1f; // TODO(tuning): provisional (§10.5.1)

        /// <summary>
        /// An OpeningBurst burst-phase factor amplified by P1: (float)(1 + (float)((m − 1) × P1)), floored at
        /// <see cref="AmplifiedPhaseMulFloor"/> (0.8 → 0.7, 1.2 → 1.3 at P1 1.5).
        /// </summary>
        public static float AmplifiedPhaseMul(float m, float p1)
        {
            float delta = (float)((float)(m - 1f) * p1);
            float result = (float)(1f + delta);
            return result >= AmplifiedPhaseMulFloor ? result : AmplifiedPhaseMulFloor;
        }

        /// <summary>
        /// The Preserve retreat threshold under OpTacticAmplify: true + P2 when the side is OpTacticAmplify and its leader
        /// is alive now; false otherwise (the caller keeps the tactic threshold).
        /// </summary>
        public static bool TryAmplifiedPreserveFrac(in LeaderSide side, out float hpFrac)
        {
            if (side.Effect == LeaderEffectType.OpTacticAmplify && side.IsActive)
            {
                hpFrac = side.Trait.P2;
                return true;
            }
            hpFrac = 0f;
            return false;
        }

        // Threshold / range products are pinned to single precision with (float) before comparing (ComputeFlightTicks
        // discipline): Mono may keep float arithmetic wider, so 1000 × 0.3f would compare as 300.0000119 instead of the
        // float 300 — a hero at exactly the float threshold must behave per spec (strict < / boundary inclusive).

        /// <summary>Execute threshold (§7.2 #7): current HP strictly below (float)(MaxHp × frac).</summary>
        public static bool IsExecuteHp(HeroCombatant target, float frac)
        {
            float threshold = (float)(target.Stats.MaxHp * frac);
            return target.CurrentHp < threshold;
        }

        /// <summary>Aura range (§7.2 #6): (float) squared distance ≤ (float) radius² (boundary inclusive).</summary>
        public static bool IsInAura(HeroCombatant target, HeroCombatant leader, float radius)
        {
            float sqrDist = (float)SimVec2.SqrDistance(target.Position, leader.Position);
            float sqrRadius = (float)(radius * radius);
            return sqrDist <= sqrRadius;
        }

        private static bool IsRushTime(LeaderTraitDef d, float tickStartElapsed) => tickStartElapsed < d.P1;

        // ── §7.3 OpeningRush move factor ────────────────────────────────
        /// <summary>
        /// The OpeningRush move factor of the side's heroes for a tick starting at <paramref name="tickStartElapsed"/>:
        /// 1 + P2 while the leader lives and tickStartElapsed &lt; P1, else 1. 1 for any other effect.
        /// </summary>
        public static float RushMoveMul(in LeaderSide side, float tickStartElapsed)
        {
            if (side.Effect != LeaderEffectType.OpeningRush || !side.IsActive) return 1f;
            return IsRushTime(side.Trait, tickStartElapsed) ? (float)(1f + side.Trait.P2) : 1f;
        }

        // ── §7.5 HealReceivedUp ─────────────────────────────────────────
        /// <summary>The received-heal factor for a target of this side: 1 + P1 when the side is HealReceivedUp and its leader lives, else 1.</summary>
        public static float HealReceivedMul(in LeaderSide side) =>
            side.Effect == LeaderEffectType.HealReceivedUp && side.IsActive ? (float)(1f + side.Trait.P1) : 1f;

        // ── §7.6 GuardOath ──────────────────────────────────────────────
        /// <summary>
        /// GuardOath trigger test, run right after damage actually reduced <paramref name="target"/>'s HP (caller
        /// guarantees hpLost &gt; 0 and the target alive): GuardOath side, leader alive, not yet used this round, HP now
        /// strictly below MaxHp × P1.
        /// </summary>
        public static bool ShouldTriggerGuardOath(HeroCombatant target, in LeaderSide side)
        {
            if (target == null || side.Effect != LeaderEffectType.GuardOath || !side.IsActive) return false;
            float threshold = (float)(target.Stats.MaxHp * side.Trait.P1); // pinned (see IsExecuteHp)
            return !target.GuardOathUsed && target.CurrentHp < threshold;
        }

        /// <summary>
        /// GuardOath length in ticks = round(seconds / dt) (§7.6: 3 s at 30 Hz = 90). The float quotient is pinned
        /// before rounding (AwayFromZero — StatusTicks discipline); dt ≤ 0 / NaN or a non-positive result → 0.
        /// </summary>
        public static int GuardOathTicks(float seconds, float dt)
        {
            if (!(dt > 0f)) return 0;
            float quotient = (float)(seconds / dt);
            double rounded = Math.Round((double)quotient, MidpointRounding.AwayFromZero);
            if (!(rounded > 0.0)) return 0;
            if (rounded >= int.MaxValue / 2) return int.MaxValue / 2;
            return (int)rounded;
        }
    }
}
