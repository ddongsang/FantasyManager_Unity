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
    }
}
