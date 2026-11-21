using System;
using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// One team's tactics as the damage rule sees them for the CURRENT round (team-tactics §4/§7.3): the two slots
    /// plus the resolved FocusFire leader — null when the team isn't on FocusFire or its leader was already dead at
    /// round start (then no FocusFire effect or cost this round). Built by the CombatSimulation ctor.
    /// </summary>
    public readonly struct TacticSide
    {
        public readonly MoveTactic Move;
        public readonly OpTactic Op;
        public readonly HeroCombatant Leader;

        public TacticSide(MoveTactic move, OpTactic op, HeroCombatant leader)
        {
            Move = move;
            Op = op;
            Leader = leader;
        }

        /// <summary>true when any of this side's tactics adds a damage term (given or taken).</summary>
        public bool AffectsDamage =>
            Op == OpTactic.AllIn || Op == OpTactic.LastStand || Op == OpTactic.Preserve || Move == MoveTactic.Phalanx ||
            (Op == OpTactic.FocusFire && Leader != null);
    }

    /// <summary>
    /// Pure team-tactic rules (team-tactics §3–§5) shared by the sim and the tests. No RNG, no allocation —
    /// in-place scans of the combatant list only. Never touches IGameDataProvider (numbers come in as
    /// TeamTacticTuning, resolved at assembly).
    /// </summary>
    public static class TeamTacticRules
    {
        // ── §4 Damage multiplier ────────────────────────────────────────
        /// <summary>
        /// max(0, 1 + given terms + taken terms) — ADDITIVE (§4 table). Given (attacker's team): AllIn +bonus;
        /// LastStand +perDeath × min(maxStacks, dead allies of the attacker); FocusFire +bonus when
        /// <see cref="IsFocusFireHit"/> (never for DoT). Taken (target's team): LastStand +taken; FocusFire
        /// +leaderTaken when the target IS the leader; Preserve +returnTaken when the target came back from its retreat
        /// (§5.1, 2026-11-17); Phalanx isolated +penalty / 1 ally −one / 2+ allies −two.
        /// Returns exactly 1 when no term applies (callers then skip the multiply — bit-identical).
        /// <paramref name="attacker"/> may be null (only the taken terms apply).
        /// </summary>
        public static float DamageMul(HeroCombatant attacker, HeroCombatant target, TacticDamageKind kind,
            in TacticSide attackerSide, in TacticSide targetSide, IReadOnlyList<HeroCombatant> combatants,
            in TeamTacticTuning t)
        {
            if (target == null) return 1f;
            float sum = 0f;

            // Given terms (attacker's team). The Op switch is exclusive, so FocusFire never mixes with the team terms.
            if (attacker != null)
            {
                if (attackerSide.Op == OpTactic.FocusFire)
                {
                    if (kind != TacticDamageKind.DoT && IsFocusFireHit(attacker, target, attackerSide.Leader))
                        sum += t.FocusFireBonus;
                }
                else
                {
                    AddGivenTeamTerms(ref sum, attacker, in attackerSide, combatants, in t);
                }
            }

            AddTakenTerms(ref sum, target, in targetSide, combatants, in t);

            if (sum == 0f) return 1f;
            float mul = 1f + sum;
            return mul > 0f ? mul : 0f;
        }

        /// <summary>
        /// The attacker-only given terms (§4): AllIn +bonus, LastStand +perDeath × stacks. Target-dependent FocusFire
        /// is NOT here. Shared by <see cref="DamageMul"/> and the status-icon row (§9.2) so the two never disagree.
        /// </summary>
        public static float GivenTeamSum(HeroCombatant attacker, in TacticSide attackerSide,
            IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning t)
        {
            float sum = 0f;
            if (attacker != null) AddGivenTeamTerms(ref sum, attacker, in attackerSide, combatants, in t);
            return sum;
        }

        /// <summary>
        /// All taken terms of <paramref name="target"/> (§4) — LastStand, FocusFire leader, Preserve return, Phalanx.
        /// Shared by <see cref="DamageMul"/> and the status-icon row (§9.2).
        /// </summary>
        public static float TakenSum(HeroCombatant target, in TacticSide targetSide,
            IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning t)
        {
            float sum = 0f;
            if (target != null) AddTakenTerms(ref sum, target, in targetSide, combatants, in t);
            return sum;
        }

        // Accumulates into the caller's sum in the original term order (float addition order kept).
        private static void AddGivenTeamTerms(ref float sum, HeroCombatant attacker, in TacticSide attackerSide,
            IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning t)
        {
            switch (attackerSide.Op)
            {
                case OpTactic.AllIn:
                    sum += t.AllInDamageBonus;
                    break;
                case OpTactic.LastStand:
                {
                    int dead = CountDead(combatants, attacker.TeamId);
                    int stacks = Math.Min(Math.Max(0, t.LastStandMaxStacks), dead);
                    if (stacks > 0) sum += t.LastStandPerDeath * stacks;
                    break;
                }
            }
        }

        private static void AddTakenTerms(ref float sum, HeroCombatant target, in TacticSide targetSide,
            IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning t)
        {
            switch (targetSide.Op)
            {
                case OpTactic.LastStand:
                    sum += t.LastStandTaken;
                    break;
                case OpTactic.FocusFire:
                    if (targetSide.Leader != null && ReferenceEquals(target, targetSide.Leader))
                        sum += t.FocusFireLeaderTaken;
                    break;
                case OpTactic.Preserve:
                    if (target.RetreatReturned) sum += t.PreserveReturnTaken;
                    break;
            }

            if (targetSide.Move == MoveTactic.Phalanx) sum += PhalanxTerm(target, combatants, in t);
        }

        /// <summary>
        /// FocusFire effect condition (§3.4) at the moment the damage is applied (a ranged hit is judged on arrival):
        /// the leader lives, the attacker is NOT the leader, and the target is the leader's CurrentTarget right now.
        /// </summary>
        public static bool IsFocusFireHit(HeroCombatant attacker, HeroCombatant target, HeroCombatant leader)
        {
            if (leader == null || !leader.IsAlive || attacker == null || target == null) return false;
            if (ReferenceEquals(attacker, leader)) return false;
            return leader.CurrentTarget != null && ReferenceEquals(target, leader.CurrentTarget);
        }

        /// <summary>
        /// Phalanx taken term (§3.3): n = living allies of the target (target excluded, retreating allies counted)
        /// within Radius (squared, boundary inclusive). n = 0 → +isolated, n = 1 → −one, n ≥ 2 → −two.
        /// </summary>
        public static float PhalanxTerm(HeroCombatant target, IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning t)
        {
            int n = CountAlliesInRadius(target, combatants, t.PhalanxRadius);
            if (n <= 0) return t.PhalanxIsolatedPenalty;
            return n == 1 ? -t.PhalanxReduceOne : -t.PhalanxReduceTwo;
        }

        public static int CountAlliesInRadius(HeroCombatant target, IReadOnlyList<HeroCombatant> combatants, float radius)
        {
            if (target == null || combatants == null || !(radius > 0f)) return 0;
            float sqrRadius = radius * radius;
            int n = 0;
            for (int i = 0; i < combatants.Count; i++)
            {
                HeroCombatant a = combatants[i];
                if (a == null || ReferenceEquals(a, target) || a.TeamId != target.TeamId || !a.IsAlive) continue;
                if (SimVec2.SqrDistance(a.Position, target.Position) <= sqrRadius) n++;
            }
            return n;
        }

        /// <summary>Fallen heroes of a team — match-cumulative because dead heroes stay dead across rounds (§3.8).</summary>
        public static int CountDead(IReadOnlyList<HeroCombatant> combatants, int teamId)
        {
            if (combatants == null) return 0;
            int n = 0;
            for (int i = 0; i < combatants.Count; i++)
            {
                HeroCombatant c = combatants[i];
                if (c != null && c.TeamId == teamId && !c.IsAlive) n++;
            }
            return n;
        }

        // ── §3 Round-start multipliers ─────────────────────────────────
        /// <summary>Simulation "ranged" (§3.2) — the same test as hit stun: ProjectileSpeed &gt; 0.</summary>
        public static bool IsRanged(HeroCombatant c) => c.Stats.ProjectileSpeed > 0f;

        /// <summary>ForcedMarch target speed (§3.1): the fastest base Stats.MoveSpeed among the team's LIVING heroes.</summary>
        public static float TeamMaxMoveSpeed(IReadOnlyList<HeroCombatant> combatants, int teamId)
        {
            float max = 0f;
            for (int i = 0; i < combatants.Count; i++)
            {
                HeroCombatant c = combatants[i];
                if (c.TeamId != teamId || !c.IsAlive) continue;
                if (c.Stats.MoveSpeed > max) max = c.Stats.MoveSpeed;
            }
            return max;
        }

        /// <summary>ForcedMarch ratio (§3.1): min(target / own base speed, maxRatio), only when &gt; 1
        /// (own speed 0 → 1; maxRatio ≤ 1 → 1, no effect).</summary>
        public static float ForcedMarchRatio(float teamMaxSpeed, float ownSpeed, float maxRatio)
        {
            if (!(ownSpeed > 0f)) return 1f;
            float ratio = Math.Min(teamMaxSpeed / ownSpeed, maxRatio);
            return ratio > 1f ? ratio : 1f;
        }

        /// <summary>
        /// The 기동 slot's fixed round factors for one hero (§3.1–§3.3). Call after ResetTacticRoundState.
        /// ForcedMarch: move + skill-cooldown × ratio. Skirmish (ranged only): move lock, backpedal, attack
        /// interval. Phalanx: move × MoveSpeedMul (everyone). None: nothing.
        /// </summary>
        public static void ApplyMoveSlot(HeroCombatant c, MoveTactic move, float teamMaxSpeed, in TeamTacticTuning t)
        {
            switch (move)
            {
                case MoveTactic.ForcedMarch:
                {
                    float ratio = ForcedMarchRatio(teamMaxSpeed, c.Stats.MoveSpeed, t.ForcedMarchMaxRatio);
                    if (ratio != 1f)
                    {
                        c.TacticMoveMul = ratio;
                        c.TacticSkillCdMul = ratio;
                    }
                    break;
                }
                case MoveTactic.Skirmish:
                    if (!IsRanged(c)) break; // melee: no change (✅ Q9)
                    c.TacticMoveLockSeconds = t.SkirmishMoveLockSeconds;
                    c.TacticBackpedalMul = t.SkirmishBackpedalSpeedMul;
                    c.TacticAttackCdMul = t.SkirmishAttackCooldownMul;
                    break;
                case MoveTactic.Phalanx:
                    c.TacticMoveMul = t.PhalanxMoveSpeedMul;
                    break;
            }
        }

        /// <summary>
        /// OpeningBurst phase factors (§3.5) by round time: [0, burst) burst, [burst, burst + tired) tired, after → 1, 1.
        /// </summary>
        public static void BurstPhase(float elapsed, in TeamTacticTuning t, out float moveMul, out float attackCdMul)
        {
            if (elapsed < t.BurstSeconds)
            {
                moveMul = t.BurstMoveSpeedMul;
                attackCdMul = t.BurstAttackCooldownMul;
            }
            else if (elapsed < t.BurstSeconds + t.TiredSeconds)
            {
                moveMul = t.TiredMoveSpeedMul;
                attackCdMul = t.TiredAttackCooldownMul;
            }
            else
            {
                moveMul = 1f;
                attackCdMul = 1f;
            }
        }

        /// <summary>
        /// AllIn round-start payment (§3.7): HP − MaxHp × frac, never below 1 (this payment can't kill) and never
        /// above the current HP (a hero already under 1 HP keeps it — the floor must not heal).
        /// </summary>
        public static float AllInPaidHp(float currentHp, float maxHp, float frac)
        {
            float floor = Math.Min(1f, currentHp);
            return Math.Max(floor, currentHp - maxHp * frac);
        }

        /// <summary>
        /// The round's FocusFire leader (§3.4/§7.3 step 5): the team's hero whose HeroId = LeaderHeroId — only when
        /// Op is FocusFire and that hero is alive at round start; otherwise null (no effect/cost this round).
        /// </summary>
        public static HeroCombatant ResolveLeader(IReadOnlyList<HeroCombatant> combatants, int teamId, in TeamTactics tactics)
        {
            if (tactics.Op != OpTactic.FocusFire || string.IsNullOrEmpty(tactics.LeaderHeroId)) return null;
            for (int i = 0; i < combatants.Count; i++)
            {
                HeroCombatant c = combatants[i];
                if (c.TeamId == teamId && c.HeroId == tactics.LeaderHeroId) return c.IsAlive ? c : null;
            }
            return null;
        }

        // ── §5 Preserve ─────────────────────────────────────────────────
        /// <summary>Retreat start (§5.1): not yet used this round, not retreating, HP ≤ MaxHp × HpFrac.</summary>
        public static bool ShouldStartRetreat(HeroCombatant c, in TeamTacticTuning t) =>
            !c.RetreatUsed && c.RetreatRemaining <= 0f && c.CurrentHp <= c.Stats.MaxHp * t.PreserveHpFrac;

        /// <summary>
        /// Simultaneous-retreat cap (§5.1, user 2026-11-13): <paramref name="c"/> may start a retreat only while
        /// (teammates retreating now + 1) ≤ (living teammates − minEngaged), so at least minEngaged heroes always
        /// stay targetable. A blocked hero keeps its chance (RetreatUsed untouched by the caller). In-place loop,
        /// no allocation; counts include <paramref name="c"/> itself (alive, not yet retreating).
        /// </summary>
        public static bool RetreatCapAllows(HeroCombatant c, IReadOnlyList<HeroCombatant> combatants, int minEngaged)
        {
            int alive = 0, retreating = 0;
            for (int i = 0; i < combatants.Count; i++)
            {
                HeroCombatant o = combatants[i];
                if (o.TeamId != c.TeamId || !o.IsAlive) continue;
                alive++;
                if (o.RetreatRemaining > 0f) retreating++;
            }
            return retreating + 1 <= alive - Math.Max(0, minEngaged);
        }
    }
}
