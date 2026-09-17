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
        public string ClassId; // for 6단계 three-tier AI targeting; unused by v1 nearest-target
        public string DisplayName;
        public CombatStats Stats;

        // Runtime state — mutated by CombatSimulation each tick.
        public float CurrentHp;
        public SimVec2 Position;
        public float AttackCooldownRemaining;

        public bool IsAlive => CurrentHp > 0f;

        public void ApplyDamage(float damage) => CurrentHp = Math.Max(0f, CurrentHp - damage);

        public void TickCooldown(float dt) => AttackCooldownRemaining = Math.Max(0f, AttackCooldownRemaining - dt);
    }
}
