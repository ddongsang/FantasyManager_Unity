using System;
using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Fixed-dt tick loop for a single round (combat-sim-core §6 + combat-ai
    /// §11). Pure C#, headless — no Scene dependency. The v1 nearest-target
    /// placeholder is replaced by the three-tier AI (tactic slots + role +
    /// team stance) via ICombatContext, which this type implements. Owns a
    /// value-copy CombatRng stream (the ONLY new AI draw is BehaviorEvaluator's
    /// WeightedPick) and mutates the combatant list directly (shared-reference
    /// communication, spec §15.3). Ranged attacks are sim projectiles
    /// (combat-projectile §3): rolled at launch, damage applied at an integer
    /// impact tick — round-scoped, discarded with the instance at round end.
    /// </summary>
    public class CombatSimulation : ICombatContext
    {
        // Processing order = Speed descending, tie-break HeroId ascending —
        // immutable per match, sorted once at construction.
        private readonly List<HeroCombatant> _processOrder;
        private CombatRng _rng;
        private readonly float _tickInterval;
        private readonly float _roundLength;
        private readonly ISimObserver _observer; // side-channel only, never mutates sim state

        // Assembly-resolved AI inputs (combat-ai §6.3/§13, improvement I5) —
        // no per-tick data lookup. HoldMul = stance engagement-distance factor.
        private readonly float _team0HoldMul;
        private readonly float _team1HoldMul;
        private readonly CombatTuning _tuning;

        private int _tickCount;
        private RoundEndReason _endReason;
        private bool _ended;

        // combat-projectile §3.1 — in-flight ranged attacks (round lifetime: a new
        // CombatSimulation per round, so nothing carries over; at round end they are
        // simply abandoned, §3.5). Appended in Seq order; ResolveImpacts compacts in
        // place, so the list stays Seq-ascending and no tick allocates.
        private const int InFlightInitialCapacity = 16;
        private readonly List<SimProjectile> _inFlight = new List<SimProjectile>(InFlightInitialCapacity);
        private int _seq;

        // Upper bound for a single flight (degenerate data, e.g. a near-zero speed) so
        // _tickCount + flightTicks can never overflow. Unreachable with real data.
        private const int MaxFlightTicks = int.MaxValue / 2;

        public float Elapsed { get; private set; }

        public RoundResult Result { get; private set; }

        // Read-only: projectiles launched but not yet resolved (tests / view diagnostics).
        // After the round ends this is the count that was discarded (§3.5).
        public int InFlightCount => _inFlight.Count;

        // Back-compat ctor: hold multipliers default to 1.0 (Balanced) and
        // tuning to the spec §13 defaults. Keeps existing headless callers/tests
        // unchanged.
        public CombatSimulation(IReadOnlyList<HeroCombatant> combatants, CombatRng rng, float tickInterval,
            float roundLength, ISimObserver observer = null, float team0HoldMul = 1f, float team1HoldMul = 1f)
            : this(combatants, rng, tickInterval, roundLength, observer, team0HoldMul, team1HoldMul, CombatTuning.Default)
        {
        }

        // Full ctor — MatchController path (carries the assembly-resolved tuning).
        public CombatSimulation(IReadOnlyList<HeroCombatant> combatants, CombatRng rng, float tickInterval,
            float roundLength, ISimObserver observer, float team0HoldMul, float team1HoldMul, CombatTuning tuning)
        {
            _processOrder = new List<HeroCombatant>(combatants);
            _processOrder.Sort(CompareProcessOrder);
            _rng = rng;
            _tickInterval = tickInterval;
            _roundLength = roundLength;
            _observer = observer;
            _team0HoldMul = team0HoldMul;
            _team1HoldMul = team1HoldMul;
            _tuning = tuning;

            // Round start: reset AI runtime state only (spec §11.4, decision D).
            // HP/Position/Stats/Role/TacticSlots carry over (match-flow contract).
            for (int i = 0; i < _processOrder.Count; i++)
            {
                _processOrder[i].ResetRoundAiState();
            }
        }

        private static int CompareProcessOrder(HeroCombatant a, HeroCombatant b)
        {
            int bySpeedDesc = b.Stats.MoveSpeed.CompareTo(a.Stats.MoveSpeed);
            return bySpeedDesc != 0 ? bySpeedDesc : string.CompareOrdinal(a.HeroId, b.HeroId);
        }

        // One tick. Returns true when the round has ended this tick (spec §11.2).
        public bool Tick()
        {
            Elapsed += _tickInterval;
            _tickCount++;

            // ① Projectile impacts BEFORE any hero acts (combat-projectile §3.2): a hero
            //    killed by an arrival this tick does not act this tick. No-op when nothing
            //    is in flight (melee-only matches).
            ResolveImpacts(_tickCount);

            // ② Heroes (unchanged).
            foreach (HeroCombatant c in _processOrder)
            {
                // BEFORE the IsAlive gate: a dead teammate's KilledRecency must
                // keep decaying so an Avenger eventually expires (improvement I6).
                c.TickTimers(_tickInterval);
                if (!c.IsAlive) continue;

                bool canAct = c.AttackCooldownRemaining <= 0f;

                // 1) Decide (only when able to act). Reaction is checked every
                //    canAct tick (self-locking, §8.3); the behavior target is
                //    committed and only re-drawn on RedecideBehavior (I1).
                if (canAct)
                {
                    HeroCombatant reaction = HeroRoleEvaluator.GetReactionTarget(c, this);
                    if (reaction != null)
                    {
                        c.CurrentTarget = reaction; // override (no RNG draw)
                    }
                    else if (c.CurrentTarget == null || !c.CurrentTarget.IsAlive || c.RedecideBehavior)
                    {
                        HeroCombatant behaviorT = BehaviorEvaluator.EvaluateTarget(c, this, ref _rng);
                        if (behaviorT != null) c.CurrentTarget = behaviorT;
                        c.RedecideBehavior = false; // commit (I1)
                    }
                }

                // 2) Engaged target: committed CurrentTarget if alive, else
                //    nearest (movement fallback). Re-stamp so Assistant/HoldLine
                //    read a fresh CurrentTarget.
                HeroCombatant engaged = (c.CurrentTarget != null && c.CurrentTarget.IsAlive)
                    ? c.CurrentTarget
                    : NearestEnemy(c);
                if (engaged == null) continue;
                c.CurrentTarget = engaged;

                bool inRange = SimVec2.SqrDistance(c.Position, engaged.Position)
                    <= c.Stats.AttackRange * c.Stats.AttackRange;

                if (inRange && canAct)
                {
                    Attack(c, engaged);
                }

                // Movement runs EVERY tick (§11.2): stance engagement distance
                // (holdDist) governs every role, so position may need adjusting
                // even while in range. ApplyMovement no-ops inside the hold band.
                // Position-only -> no RNG/damage -> determinism intact; attack and
                // move run in the same tick (a resolved attack is unaffected by
                // the subsequent position change).
                HeroAi.ApplyMovement(c, engaged, this, _tickInterval);
            }

            // ③ End checks (unchanged). Ending abandons _inFlight (combat-projectile §3.5).
            if (IsTeamWiped(0) || IsTeamWiped(1))
            {
                _endReason = RoundEndReason.TeamWiped;
                Result = BuildResult();
                _ended = true;
                return true;
            }

            if (Elapsed >= _roundLength)
            {
                _endReason = RoundEndReason.TimeExpired;
                Result = BuildResult();
                _ended = true;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Ends the round now with the current HP (Reason = Forced). Dev tooling only
        /// (DebugMatch, first-playable §8) — called between ticks and draws no RNG, so it never
        /// alters a tick; a forced round simply has no server-reproducible end point.
        /// False when the round has already ended.
        /// </summary>
        public bool ForceEnd()
        {
            if (_ended) return false;
            _endReason = RoundEndReason.Forced;
            Result = BuildResult();
            _ended = true;
            return true;
        }

        // Drives Tick() to completion — headless test/tooling convenience.
        public RoundResult RunToEnd()
        {
            while (!Tick())
            {
            }

            return Result;
        }

        /// <summary>
        /// combat-projectile §3.3 — fixed flight time at launch:
        /// max(1, ceil(distance / (projectileSpeed × tickInterval))). Pure and public so tests
        /// share the exact arithmetic. One division, no accumulation (§5). The explicit (float)
        /// casts pin single-precision rounding of each step; Math.Ceiling then runs on the
        /// widened (exact) double. Callers pass projectileSpeed &gt; 0 and tickInterval &gt; 0.
        /// </summary>
        public static int ComputeFlightTicks(float distance, float projectileSpeed, float tickInterval)
        {
            float perTick = (float)(projectileSpeed * tickInterval); // sim units travelled per tick
            float ticks = (float)(distance / perTick);
            double ceil = Math.Ceiling((double)ticks);

            if (!(ceil >= 1.0)) return 1;                  // min 1 (also 0 distance / NaN): never lands on the launch tick
            if (ceil >= MaxFlightTicks) return MaxFlightTicks; // degenerate-data guard (overflow-safe ImpactTick)
            return (int)ceil;
        }

        // Attack launch (combat-projectile §3.3, spec §11.3). The roll and the
        // attacker-side state (cooldown, RedecideBehavior) happen at LAUNCH for melee
        // and ranged alike — same RNG draw point and order as before projectiles (Q1).
        // Melee (ProjectileSpeed <= 0) resolves in the same call via ApplyHit, writing
        // exactly the same values as the pre-projectile Attack: the attacker and the
        // target are always different objects (enemy target), so moving the attacker
        // writes ahead of the target writes changes no state, and Started is
        // observer-only → melee-only matches stay bit-identical (§9).
        private void Attack(HeroCombatant c, HeroCombatant target)
        {
            AttackResult result = CombatMath.ComputeAttackResult(c.Stats, target.Stats, ref _rng);
            c.AttackCooldownRemaining = c.Stats.AttackCooldown;
            c.RedecideBehavior = true; // re-draw the behavior target next canAct (I1)

            float speed = c.Stats.ProjectileSpeed;
            if (!(speed > 0f)) // <= 0 (or NaN) = melee: zero flight, damage now
            {
                _observer?.OnAttackStarted(c, target, 0f);
                ApplyHit(c, target, in result);
                return;
            }

            // Ranged: flight time fixed from the LAUNCH distance (Q4 — homing, target
            // movement during flight ignored). Distance is a magnitude feeding the tick
            // count, not a range comparison (§7.4); Math.Sqrt is IEEE correctly rounded.
            int flightTicks = ComputeFlightTicks(SimVec2.Distance(c.Position, target.Position), speed, _tickInterval);
            _inFlight.Add(new SimProjectile
            {
                Seq = _seq++,
                Attacker = c,
                Target = target,
                Result = result,
                ImpactTick = _tickCount + flightTicks, // >= launch tick + 1 (§3.2)
            });
            _observer?.OnAttackStarted(c, target, flightTicks * _tickInterval);
        }

        // combat-projectile §3.2 ① — resolves every projectile whose ImpactTick has come,
        // in Seq (launch) order, then compacts the survivors in place (no allocation).
        // _inFlight is appended in Seq order and compaction is order-preserving, so a
        // single forward scan IS Seq-ascending. ImpactTick >= launch + 1 and this runs
        // every tick, so "<= tick" only ever matches "== tick" (the <= is a safety net
        // against a projectile ever lingering). ApplyHit never appends to _inFlight, so
        // the scan cannot observe its own additions.
        private void ResolveImpacts(int tick)
        {
            int count = _inFlight.Count;
            if (count == 0) return;

            int write = 0;
            for (int read = 0; read < count; read++)
            {
                SimProjectile p = _inFlight[read];
                if (p.ImpactTick <= tick)
                {
                    ApplyHit(p.Attacker, p.Target, in p.Result);
                    continue; // consumed (applied or fizzled)
                }

                if (write != read) _inFlight[write] = p;
                write++;
            }

            if (write < count) _inFlight.RemoveRange(write, count - write);
        }

        // Damage application + target-side hit/kill tracking (combat-projectile §3.4,
        // extracted from the pre-projectile Attack — same writes, same order).
        // LastAttackedBy is set even on an evaded hit (decision E2) so Protector/HoldLine
        // react to a dodging ally too. The attacker may already be dead (ranged): the hit
        // still lands and LastKilledBy may point at a dead hero (Avenger skips dead
        // killers via its IsAlive check, combat-ai §8).
        private void ApplyHit(HeroCombatant attacker, HeroCombatant target, in AttackResult result)
        {
            // Fizzle: target died while the projectile was in flight → no damage, no AI
            // state, no events (§3.4/§7). Melee never takes this branch — its target is
            // alive at action time — so wasAlive is always true past this point.
            if (!target.IsAlive) return;

            if (!result.Evaded)
            {
                target.ApplyDamage(result.Damage);
            }

            target.LastAttackedBy = attacker;
            target.AttackedRecency = _tuning.ReactionTimeoutSeconds; // countdown set (I4), evade-inclusive (E2)

            _observer?.OnAttackResolved(attacker, target, in result);
            if (!target.IsAlive) // alive -> dead transition (guarded above)
            {
                target.LastKilledBy = attacker;
                target.KilledRecency = _tuning.ReactionTimeoutSeconds; // Avenger trigger (decays even while dead, §11.2)
                _observer?.OnHeroDied(target);
            }
        }

        private bool IsTeamWiped(int teamId)
        {
            foreach (HeroCombatant c in _processOrder)
            {
                if (c.TeamId == teamId && c.IsAlive) return false;
            }
            return true;
        }

        private RoundResult BuildResult()
        {
            float team0Hp = 0f, team1Hp = 0f;
            foreach (HeroCombatant c in _processOrder)
            {
                if (c.TeamId == 0) team0Hp += c.CurrentHp;
                else if (c.TeamId == 1) team1Hp += c.CurrentHp;
            }

            int winningTeam = team0Hp > team1Hp ? 0 : (team1Hp > team0Hp ? 1 : -1);

            return new RoundResult
            {
                Reason = _endReason,
                ElapsedSeconds = Elapsed,
                TickCount = _tickCount,
                Team0SurvivingHp = team0Hp,
                Team1SurvivingHp = team1Hp,
                WinningTeam = winningTeam,
            };
        }

        // ── ICombatContext (combat-ai §5.1) ──────────────────────────────
        // Queries iterate _processOrder in place — no List allocation, tie-break
        // HeroId ascending (deterministic).

        public IReadOnlyList<HeroCombatant> Combatants => _processOrder;

        public float HoldMulOf(int teamId) => teamId == 0 ? _team0HoldMul : _team1HoldMul;

        public CombatTuning Tuning => _tuning;

        public HeroCombatant NearestEnemy(HeroCombatant self)
        {
            HeroCombatant nearest = null;
            float nearestSqr = 0f;

            foreach (HeroCombatant other in _processOrder)
            {
                if (other.TeamId == self.TeamId || !other.IsAlive) continue;

                float sqr = SimVec2.SqrDistance(self.Position, other.Position);
                if (nearest == null || sqr < nearestSqr ||
                    (sqr == nearestSqr && string.CompareOrdinal(other.HeroId, nearest.HeroId) < 0))
                {
                    nearest = other;
                    nearestSqr = sqr;
                }
            }

            return nearest;
        }

        public HeroCombatant NearestAliveAlly(HeroCombatant self)
        {
            HeroCombatant nearest = null;
            float nearestSqr = 0f;

            foreach (HeroCombatant other in _processOrder)
            {
                if (other.TeamId != self.TeamId || ReferenceEquals(other, self) || !other.IsAlive) continue;

                float sqr = SimVec2.SqrDistance(self.Position, other.Position);
                if (nearest == null || sqr < nearestSqr ||
                    (sqr == nearestSqr && string.CompareOrdinal(other.HeroId, nearest.HeroId) < 0))
                {
                    nearest = other;
                    nearestSqr = sqr;
                }
            }

            return nearest;
        }

        public HeroCombatant SelectEnemy(HeroCombatant self, TargetSelector sel)
        {
            switch (sel)
            {
                case TargetSelector.Nearest: return NearestEnemy(self);
                case TargetSelector.LowestHP: return SelectEnemyByHp(self, lowest: true);
                case TargetSelector.HighestHP: return SelectEnemyByHp(self, lowest: false);
                default: return null; // None
            }
        }

        // LowestHP/HighestHP by absolute CurrentHp (focus-fire finishing), ties
        // broken by HeroId ascending.
        private HeroCombatant SelectEnemyByHp(HeroCombatant self, bool lowest)
        {
            HeroCombatant best = null;
            float bestHp = 0f;

            foreach (HeroCombatant other in _processOrder)
            {
                if (other.TeamId == self.TeamId || !other.IsAlive) continue;

                float hp = other.CurrentHp;
                bool better = best == null
                    || (lowest ? hp < bestHp : hp > bestHp)
                    || (hp == bestHp && string.CompareOrdinal(other.HeroId, best.HeroId) < 0);

                if (better)
                {
                    best = other;
                    bestHp = hp;
                }
            }

            return best;
        }
    }
}
