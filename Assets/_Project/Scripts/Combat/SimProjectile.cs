namespace FantasyManager.Combat
{
    /// <summary>
    /// One in-flight ranged attack (combat-projectile §3.1). Pure sim data — no
    /// position, no world time: it is resolved purely by the integer ImpactTick
    /// and ordered by the launch sequence number, so it is speed/frame/view
    /// independent (§5). Homing: it always reaches Target; target movement
    /// during flight is ignored (fixed flight time at launch, Q4).
    /// Owned by CombatSimulation (round lifetime) — never escapes it.
    /// </summary>
    internal struct SimProjectile
    {
        public int Seq;                 // per-round launch order (from 0) — impact ordering key
        public HeroCombatant Attacker;  // may be dead at impact — the hit still applies (§1)
        public HeroCombatant Target;
        public AttackResult Result;     // rolled at launch (Q1) — RNG draw order unchanged
        public int ImpactTick;          // resolved at the START of this tick, before hero actions (§3.2)
    }
}
