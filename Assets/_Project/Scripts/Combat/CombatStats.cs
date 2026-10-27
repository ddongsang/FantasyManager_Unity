namespace FantasyManager.Combat
{
    /// <summary>
    /// Immutable-for-the-match combat stat block (combat-sim-core spec §2.2).
    /// Assembled once by CombatantFactory at match entry from CharacterData +
    /// HeroClassData + ConstantTable; never mutated afterward. Readonly struct
    /// — value semantics, no accidental in-place edits.
    ///
    /// EvadeChance/CritChance are PERCENT values (5.0 = 5%) consumed directly
    /// by CombatRngRolls.RollPercent — no /100 conversion.
    /// </summary>
    public readonly struct CombatStats
    {
        public readonly float MaxHp;
        public readonly float Attack;
        public readonly float Defense;
        public readonly float MoveSpeed;      // sim units / second
        public readonly float AttackRange;
        public readonly float EvadeChance;    // percent, target-side roll
        public readonly float CritChance;      // percent, instigator-side roll
        public readonly float CritMultiplier;
        public readonly float AttackCooldown;  // seconds
        public readonly float ProjectileSpeed; // sim units / second; <= 0 = melee instant hit (combat-projectile §2)

        // projectileSpeed is the LAST parameter with default 0 (melee) so every pre-projectile
        // call site / test fixture keeps building melee stats unchanged (combat-projectile §5).
        public CombatStats(float maxHp, float attack, float defense, float moveSpeed,
            float attackRange, float evadeChance, float critChance, float critMultiplier,
            float attackCooldown, float projectileSpeed = 0f)
        {
            MaxHp = maxHp;
            Attack = attack;
            Defense = defense;
            MoveSpeed = moveSpeed;
            AttackRange = attackRange;
            EvadeChance = evadeChance;
            CritChance = critChance;
            CritMultiplier = critMultiplier;
            AttackCooldown = attackCooldown;
            ProjectileSpeed = projectileSpeed;
        }
    }
}
