using System;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Pure damage/evade resolution (combat-sim-core spec §3). Ported from the
    /// UE archive's ComputeAttackResultRaw (docs/specs/_archive/combat-§1-§9-
    /// implemented.md §7). The roll order below IS the determinism contract —
    /// do not reorder (spec §7.2/§7.7).
    /// </summary>
    public static class CombatMath
    {
        public static AttackResult ComputeAttackResult(in CombatStats attacker, in CombatStats target, ref CombatRng rng)
        {
            // 1) Evade — target-side roll. Early return: no further draws consumed.
            if (rng.RollPercent(target.EvadeChance))
            {
                return new AttackResult { Evaded = true, Critical = false, Damage = 0f };
            }

            // 2) Crit — instigator-side roll.
            bool crit = rng.RollPercent(attacker.CritChance);

            // 3) Variance ±10%.
            float variance = rng.Range(0.9f, 1.1f);

            // 4) Damage — min 1 before variance.
            float baseDamage = Math.Max(attacker.Attack - target.Defense * 0.5f, 1f);
            float damage = baseDamage * (crit ? attacker.CritMultiplier : 1f) * variance;

            return new AttackResult { Evaded = false, Critical = crit, Damage = damage };
        }

        /// <summary>
        /// Skill Damage part (skills spec §6.1) — SAME roll order as ComputeAttackResult (evade → crit →
        /// variance; an evade returns early with no further draws). Only the base differs:
        /// max(Attack × power − Defense × 0.5, 1). <paramref name="power"/> is chosen by the caller BEFORE the
        /// roll via SkillEffectDef.PowerAgainst (conditional power — draws no RNG). <paramref name="target"/>
        /// is the target's RollStats (Defense StatMod applied).
        /// </summary>
        public static AttackResult ComputeSkillDamage(in CombatStats attacker, in CombatStats target, float power,
            ref CombatRng rng)
        {
            // 1) Evade — target-side roll. Early return: no further draws consumed.
            if (rng.RollPercent(target.EvadeChance))
            {
                return new AttackResult { Evaded = true, Critical = false, Damage = 0f };
            }

            // 2) Crit — instigator-side roll.
            bool crit = rng.RollPercent(attacker.CritChance);

            // 3) Variance ±10%.
            float variance = rng.Range(0.9f, 1.1f);

            // 4) Damage — min 1 before variance.
            float baseDamage = Math.Max(attacker.Attack * power - target.Defense * 0.5f, 1f);
            float damage = baseDamage * (crit ? attacker.CritMultiplier : 1f) * variance;

            return new AttackResult { Evaded = false, Critical = crit, Damage = damage };
        }
    }
}
