namespace FantasyManager.Combat
{
    /// <summary>
    /// Result of one attack resolution (combat-sim-core spec §2.3). On evade,
    /// Critical=false and Damage=0 by construction (CombatMath returns early —
    /// no further rolls consumed).
    /// </summary>
    public struct AttackResult
    {
        public bool Evaded;
        public bool Critical;
        public float Damage;

        /// <summary>
        /// OBSERVER-ONLY (deck-leader §8.3.2) — the part of <see cref="Damage"/> owed to the target-dependent given
        /// terms: rolled damage × (FocusFire bonus term + ExecuteDamageUp term) × the taken product (the same factor the
        /// final damage gets, so it never exceeds it), clamped to [0, Damage] as a bad-data guard. Filled for a basic
        /// attack and a skill Damage part; 0 otherwise (evade, no such term, DoT). The sim never reads it back.
        /// </summary>
        public float BonusDamage;
    }
}
