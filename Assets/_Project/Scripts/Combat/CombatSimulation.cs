using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Fixed-dt tick loop for a single round (combat-sim-core spec §6). Pure
    /// C#, headless — no Scene dependency; the optional ISimObserver
    /// (match-flow spec §6) is the only View hook, and it is UnityEngine-free
    /// too. Owns a value-copy CombatRng stream and mutates the combatants
    /// list directly (shared-reference communication, spec §10.3).
    /// </summary>
    public class CombatSimulation
    {
        // Processing order = Speed descending, tie-break HeroId ascending
        // (spec §6.2/§6.7 — velocity-based sequential immediate-apply).
        // Speed is immutable per match -> sorted once at construction, never
        // re-sorted.
        private readonly List<HeroCombatant> _processOrder;
        private CombatRng _rng;
        private readonly float _tickInterval;
        private readonly float _roundLength;
        private readonly ISimObserver _observer; // side-channel only, never mutates sim state (match-flow spec §6.1)

        private int _tickCount;
        private RoundEndReason _endReason;

        public float Elapsed { get; private set; }

        // Populated at the tick BuildResult() runs (both end branches below,
        // match-flow spec §6.2) — lets a frame-pumping caller read the
        // outcome right after an incremental Tick() returns true, without
        // also calling RunToEnd()/BuildResult() again.
        public RoundResult Result { get; private set; }

        public CombatSimulation(IReadOnlyList<HeroCombatant> combatants, CombatRng rng, float tickInterval, float roundLength, ISimObserver observer = null)
        {
            _processOrder = new List<HeroCombatant>(combatants);
            _processOrder.Sort(CompareProcessOrder);
            _rng = rng;
            _tickInterval = tickInterval;
            _roundLength = roundLength;
            _observer = observer; // default null -> existing headless tests/tooling unaffected
        }

        private static int CompareProcessOrder(HeroCombatant a, HeroCombatant b)
        {
            int bySpeedDesc = b.Stats.MoveSpeed.CompareTo(a.Stats.MoveSpeed);
            return bySpeedDesc != 0 ? bySpeedDesc : string.CompareOrdinal(a.HeroId, b.HeroId);
        }

        // One tick. Returns true when the round has ended this tick.
        public bool Tick()
        {
            Elapsed += _tickInterval;
            _tickCount++;

            foreach (HeroCombatant c in _processOrder)
            {
                if (!c.IsAlive) continue;

                c.TickCooldown(_tickInterval); // sim-tick dt, never a wall-clock timer (spec §7.5)

                HeroCombatant target = SelectTarget(c);
                if (target == null) continue;

                float rangeSqr = c.Stats.AttackRange * c.Stats.AttackRange;
                if (SimVec2.SqrDistance(c.Position, target.Position) <= rangeSqr)
                {
                    if (c.AttackCooldownRemaining <= 0f)
                    {
                        bool wasAlive = target.IsAlive; // captured BEFORE damage (match-flow spec §6.2)
                        AttackResult result = CombatMath.ComputeAttackResult(c.Stats, target.Stats, ref _rng);
                        if (!result.Evaded)
                        {
                            target.ApplyDamage(result.Damage);
                        }
                        c.AttackCooldownRemaining = c.Stats.AttackCooldown;

                        // Side-channel only — does not affect rng draws, processing
                        // order, or damage math (determinism unchanged with/without
                        // an observer, match-flow spec §6.2).
                        _observer?.OnAttackResolved(c, target, result);
                        if (wasAlive && !target.IsAlive)
                        {
                            _observer?.OnHeroDied(target);
                        }
                    }
                }
                else
                {
                    c.Position = SimVec2.MoveTowards(c.Position, target.Position, c.Stats.MoveSpeed * _tickInterval);
                }
            }

            if (IsTeamWiped(0) || IsTeamWiped(1))
            {
                _endReason = RoundEndReason.TeamWiped;
                Result = BuildResult();
                return true;
            }

            if (Elapsed >= _roundLength)
            {
                _endReason = RoundEndReason.TimeExpired;
                Result = BuildResult();
                return true;
            }

            return false;
        }

        // Drives Tick() to completion — headless test/tooling convenience
        // (spec §6.1). The 5단계 MonoBehaviour instead calls Tick() N times
        // per frame at fixed dt and reads Result off the incremental call
        // that returns true (match-flow spec §6.2).
        public RoundResult RunToEnd()
        {
            while (!Tick())
            {
            }

            return Result;
        }

        // v1 placeholder targeting (spec §6.3) — replaced by the three-tier
        // AI (tactic slots + role + team instructions + WeightedPick) in
        // 6단계. This signature is the hook point.
        private HeroCombatant SelectTarget(HeroCombatant c)
        {
            HeroCombatant nearest = null;
            float nearestSqrDist = 0f;

            foreach (HeroCombatant other in _processOrder)
            {
                if (other.TeamId == c.TeamId || !other.IsAlive) continue;

                float sqrDist = SimVec2.SqrDistance(c.Position, other.Position);
                bool isCloser = nearest == null || sqrDist < nearestSqrDist ||
                    (sqrDist == nearestSqrDist && string.CompareOrdinal(other.HeroId, nearest.HeroId) < 0);

                if (isCloser)
                {
                    nearest = other;
                    nearestSqrDist = sqrDist;
                }
            }

            return nearest;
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
    }
}
