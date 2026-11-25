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
        /// §6.3 — the automatic interim leader: the HeroId of the first LIVING hero of <paramref name="team"/> in list
        /// order (assembly order = TeamSlot order). null when nobody is alive (a wipe ends the match — no window).
        /// </summary>
        public static string AutoInterim(IReadOnlyList<HeroCombatant> team)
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
        public static float GivenTerm(HeroCombatant attacker, HeroCombatant target, in LeaderSide side, float tickStartElapsed)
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
                default:
                    return 0f;
            }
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
                default:
                    return 0f;
            }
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
