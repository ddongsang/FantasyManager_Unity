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
    /// The pieces of one DamageMul (observer-only bookkeeping — the sim never reads them back into state).
    /// FocusBonus = the FocusFire given term actually added (0 for DoT); LeaderGiven = the leader given term added to
    /// the given sum; LeaderExecute = the part of LeaderGiven that is ExecuteDamageUp (target-dependent — the orange
    /// "+N", deck-leader §8.3.2); LeaderTaken = the leader taken term (its factor = max(0, 1 + LeaderTaken));
    /// GivenFactor = max(0, 1 + given sum); TakenProduct = Π max(0, 1 + taken term) over every applied taken term
    /// (1 when none); TakenProductExceptLeader = the same product without the leader factor.
    /// </summary>
    public struct DamageTerms
    {
        public float FocusBonus;
        public float LeaderGiven;
        public float LeaderExecute;
        public float LeaderTaken;
        public float GivenFactor;
        public float TakenProduct;
        public float TakenProductExceptLeader;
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
        /// max(0, 1 + Σ given) × Π max(0, 1 + taken_i) — given terms ADD, taken terms MULTIPLY (§4, 2026-11-25 ADR
        /// "피해 공식"). Given (attacker's team): AllIn +bonus; LastStand +perDeath × min(maxStacks, dead allies of the
        /// attacker); FocusFire +bonus when <see cref="IsFocusFireHit"/> (never for DoT). Taken (target's team, table
        /// order): LastStand +taken; FocusFire +leaderTaken when the target IS the leader; Phalanx isolated +penalty /
        /// 1 ally −one / 2+ allies −two; Preserve +returnTaken when the target came back from its retreat (§5.1).
        /// Returns exactly 1 when no term applies (callers then skip the multiply — bit-identical); a single given term
        /// gives exactly 1 + g and a single taken term exactly 1 + t (the pre-2026-11-25 values).
        /// <paramref name="attacker"/> may be null (only the taken terms apply).
        /// </summary>
        public static float DamageMul(HeroCombatant attacker, HeroCombatant target, TacticDamageKind kind,
            in TacticSide attackerSide, in TacticSide targetSide, IReadOnlyList<HeroCombatant> combatants,
            in TeamTacticTuning t)
        {
            LeaderSide none = default;
            return DamageMul(attacker, target, kind, in attackerSide, in targetSide, in none, in none, 0f, combatants,
                in t, out _);
        }

        /// <summary>
        /// The full §4 multiplier with the deck-leader terms (deck-leader §7.2), fixed float order:
        /// ① G = tactic given terms (table order) + leader given term, by addition → m = 1 + G, floored at 0;
        /// ② for every applied taken term in table order (tactic taken terms, then the leader taken term):
        /// m *= max(0, 1 + t). No taken term → no multiply. Leader terms come from <see cref="LeaderRules.GivenTerm"/>
        /// (attacker's team side) / <see cref="LeaderRules.TakenTerm"/> (target's team side), judged now; a side with no
        /// active leader effect adds nothing (its branch is skipped, so a leader-less call is bit-identical to the
        /// tactic-only overload). <paramref name="tickStartElapsed"/> = the round time at the start of the current tick
        /// (OpeningRush). <paramref name="terms"/> reports the pieces (observer bookkeeping only).
        /// </summary>
        public static float DamageMul(HeroCombatant attacker, HeroCombatant target, TacticDamageKind kind,
            in TacticSide attackerSide, in TacticSide targetSide, in LeaderSide attackerLead, in LeaderSide targetLead,
            float tickStartElapsed, IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning t, out DamageTerms terms)
        {
            terms = default;
            terms.GivenFactor = 1f;
            terms.TakenProduct = 1f;
            terms.TakenProductExceptLeader = 1f;
            if (target == null) return 1f;
            float given = 0f;

            // ① Given terms (attacker's team). The Op switch is exclusive, so FocusFire never mixes with the team terms.
            if (attacker != null)
            {
                if (attackerSide.Op == OpTactic.FocusFire)
                {
                    if (kind != TacticDamageKind.DoT && IsFocusFireHit(attacker, target, attackerSide.Leader))
                    {
                        given += t.FocusFireBonus;
                        terms.FocusBonus = t.FocusFireBonus;
                    }
                }
                else
                {
                    AddGivenTeamTerms(ref given, attacker, in attackerSide, combatants, in t);
                }

                // Leader given term (deck-leader §7.2) — after the tactic given terms, into the same sum.
                if (attackerLead.Trait != null)
                {
                    float lg = LeaderRules.GivenTerm(attacker, target, in attackerLead, tickStartElapsed);
                    if (lg != 0f)
                    {
                        given = (float)(given + lg);
                        terms.LeaderGiven = lg;
                        if (attackerLead.Effect == LeaderEffectType.ExecuteDamageUp) terms.LeaderExecute = lg;
                    }
                }
            }

            // Every intermediate is pinned to single precision with (float) (ComputeFlightTicks discipline): Mono may
            // evaluate float arithmetic wider, and an unpinned value would differ by JIT. 1 + g is exact in any wider
            // format, so the pinned result is round32(1 + g) — the same value the pre-2026-11-25 `float mul = 1f + sum`
            // produced (it was rounded at the latest by the float return).
            float m = (float)(1f + given);
            if (!(m > 0f)) m = 0f;
            terms.GivenFactor = m;

            // ② Taken terms (target's team) — each its own factor, tactic terms then the leader term.
            bool anyTaken = false;
            float product = 1f;
            MulTakenTerms(ref m, ref product, ref anyTaken, target, in targetSide, combatants, in t);
            terms.TakenProductExceptLeader = product;

            if (targetLead.Trait != null)
            {
                float lt = LeaderRules.TakenTerm(target, in targetLead);
                if (lt != 0f)
                {
                    MulFactor(ref m, ref product, ref anyTaken, lt);
                    terms.LeaderTaken = lt;
                }
            }
            terms.TakenProduct = product;

            if (given == 0f && !anyTaken) return 1f; // no term at all → exactly 1 (callers skip the multiply)
            return m;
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
        /// The tactic-only GivenTeamSum plus the target-independent leader given term (MeleeDamageUp / OpeningRush — deck-leader §8.3.1), in the
        /// DamageMul order. The target-dependent terms (FocusFire bonus, ExecuteDamageUp) are never here.
        /// </summary>
        public static float GivenTeamSum(HeroCombatant attacker, in TacticSide attackerSide, in LeaderSide attackerLead,
            float tickStartElapsed, IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning t)
        {
            float sum = GivenTeamSum(attacker, in attackerSide, combatants, in t);
            float lg = LeaderRules.GivenTeamTerm(attacker, in attackerLead, tickStartElapsed);
            if (lg != 0f) sum = (float)(sum + lg);
            return sum;
        }

        /// <summary>
        /// The taken product of <paramref name="target"/> (§4): Π max(0, 1 + t) over its tactic taken terms (LastStand,
        /// FocusFire leader, Phalanx, Preserve return — table order); 1 when none. The SAME helper DamageMul multiplies
        /// with, shared with the status-icon row (§9.2: "taken" icons judge this product against 1).
        /// </summary>
        public static float TakenProduct(HeroCombatant target, in TacticSide targetSide,
            IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning t)
        {
            float m = 1f, product = 1f;
            bool any = false;
            if (target != null) MulTakenTerms(ref m, ref product, ref any, target, in targetSide, combatants, in t);
            return product;
        }

        /// <summary>
        /// The tactic TakenProduct × the leader taken factor (LeaderAuraTakenDown by the hero's own position, GuardOath —
        /// deck-leader §8.3.1), in the DamageMul order.
        /// </summary>
        public static float TakenProduct(HeroCombatant target, in TacticSide targetSide, in LeaderSide targetLead,
            IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning t)
        {
            float m = 1f, product = 1f;
            bool any = false;
            if (target == null) return product;
            MulTakenTerms(ref m, ref product, ref any, target, in targetSide, combatants, in t);
            float lt = LeaderRules.TakenTerm(target, in targetLead);
            if (lt != 0f) MulFactor(ref m, ref product, ref any, lt);
            return product;
        }

        /// <summary>One taken factor (§4): max(0, 1 + term), pinned to single precision (= round32(1 + t), the old
        /// single-taken-term value).</summary>
        public static float TakenFactor(float term)
        {
            float f = (float)(1f + term);
            return f > 0f ? f : 0f;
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

        // Multiplies each applied tactic taken term into m (and the running product) in the §4 TABLE order:
        // LastStand cost → FocusFire leader cost → Phalanx → Preserve return cost (float multiplication order fixed).
        private static void MulTakenTerms(ref float m, ref float product, ref bool any, HeroCombatant target,
            in TacticSide targetSide, IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning t)
        {
            switch (targetSide.Op)
            {
                case OpTactic.LastStand:
                    MulFactor(ref m, ref product, ref any, t.LastStandTaken);
                    break;
                case OpTactic.FocusFire:
                    if (targetSide.Leader != null && ReferenceEquals(target, targetSide.Leader))
                        MulFactor(ref m, ref product, ref any, t.FocusFireLeaderTaken);
                    break;
            }

            if (targetSide.Move == MoveTactic.Phalanx)
                MulFactor(ref m, ref product, ref any, PhalanxTerm(target, combatants, in t));

            if (targetSide.Op == OpTactic.Preserve && target.RetreatReturned)
                MulFactor(ref m, ref product, ref any, t.PreserveReturnTaken);
        }

        // Each step pinned to single precision. With m = 1 and one factor: (float)(1 × f) = f exactly, so a single
        // taken term gives round32(1 + t) — bit-identical to the old additive result.
        private static void MulFactor(ref float m, ref float product, ref bool any, float term)
        {
            float f = TakenFactor(term);
            m = (float)(m * f);
            product = (float)(product * f);
            any = true;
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
        /// LeaderHeroId is the team's CURRENT leader, interim leaders included (deck-leader §6.4) — so once the 30 s
        /// window names an interim leader, FocusFire follows it from the next round (no "no successor" rule).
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
