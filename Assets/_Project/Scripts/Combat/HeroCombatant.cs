using System;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Runtime combat entity for the duration of one round (combat-sim-core
    /// spec §4). Deliberately decoupled from HeroInfo (persistent data) — the
    /// sim only ever holds the assembled CombatStats, never the source
    /// HeroInfo. CurrentHp starts at Stats.MaxHp at assembly time; carrying HP
    /// across rounds is match-flow's (5단계) responsibility — this type just
    /// plays out a round with whatever CurrentHp it's handed.
    /// </summary>
    public class HeroCombatant
    {
        // Identity — set at assembly, read-only for the lifetime of the sim.
        public string HeroId;
        public int TeamId; // 0 / 1
        public string ClassId; // three-tier AI targeting (HighestThreat class match) + view coloring
        public string DisplayName;
        public int CharacterId; // view only — never read by the sim (hero-visuals §2/§5.1: model catalog lookup)
        public CombatStats Stats;

        // ── AI assembly data (combat-ai spec §3.1) — set at assembly, immutable
        //    across rounds. TacticSlots is SlotIndex-ascending (may be empty).
        public TacticSlot[] TacticSlots;
        public HeroRoleAssignment Role;

        // Runtime state — mutated by CombatSimulation each tick.
        public float CurrentHp;
        public SimVec2 Position;
        public float AttackCooldownRemaining;

        // ── AI runtime state (combat-ai spec §3.1) — countdown timers, never an
        //    absolute clock (improvement I4). Reference fields are direct POCO
        //    references; "still alive?" is checked at the use site via IsAlive.
        public HeroCombatant CurrentTarget;         // committed decision target (spec I1); invalid once it dies
        public bool RedecideBehavior = true;        // next canAct tick re-draws the behavior target (spec I1)
        public HeroCombatant ReactionLockedTarget;  // anti-jitter Reaction lock (§8.3)
        public float ReactionLockRemaining;         // seconds left on the lock; > 0 holds
        public HeroCombatant LastAttackedBy;        // last attacker (set even on evade — decision E2)
        public float AttackedRecency;               // seconds left of "recently attacked"; > 0 = recent
        public HeroCombatant LastKilledBy;          // killer (kept after death — Avenger)
        public float KilledRecency;                 // seconds left of "recently killed"; decays even while dead (§11.2)

        public bool IsAlive => CurrentHp > 0f;

        public void ApplyDamage(float damage) => CurrentHp = Math.Max(0f, CurrentHp - damage);

        // Decrements all four countdown timers by dt (floor 0). Called every
        // tick for EVERY combatant BEFORE the IsAlive gate (spec §11.2) so a
        // dead teammate's KilledRecency still expires (improvement I6).
        public void TickTimers(float dt)
        {
            AttackCooldownRemaining = Math.Max(0f, AttackCooldownRemaining - dt);
            AttackedRecency = Math.Max(0f, AttackedRecency - dt);
            KilledRecency = Math.Max(0f, KilledRecency - dt);
            ReactionLockRemaining = Math.Max(0f, ReactionLockRemaining - dt);
        }

        // Resets ONLY the AI runtime state at round start (spec §11.4, decision
        // D). HP / Position / Stats / Role / TacticSlots / identity carry over
        // (match-flow contract). Because recency is a countdown (improvement I4)
        // this reset is hygiene ("clean start"), not correctness-critical.
        public void ResetRoundAiState()
        {
            CurrentTarget = null;
            RedecideBehavior = true;
            ReactionLockedTarget = null;
            ReactionLockRemaining = 0f;
            LastAttackedBy = null;
            AttackedRecency = 0f;
            LastKilledBy = null;
            KilledRecency = 0f;
            AttackCooldownRemaining = 0f;   // everyone can act on round-start tick
        }
    }
}
