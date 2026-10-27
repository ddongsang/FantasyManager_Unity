namespace FantasyManager.Combat
{
    /// <summary>
    /// Pure-observation side-channel for discrete combat moments (match-flow
    /// spec §6, combat-projectile §4). CombatSimulation calls this when an
    /// attack starts, when its damage actually lands, and on the tick a hero
    /// dies — never the reverse. Injected once at CombatSimulation
    /// construction (round-scoped lifetime) — there is no subscribe/unsubscribe
    /// lifecycle to manage here (ctor injection, not a C# event; spec
    /// §6.0/§14.2). Server re-simulation passes observer:null, which costs
    /// nothing (null-conditional call site in CombatSimulation).
    ///
    /// Contract: an observer must NEVER mutate combatants/rng/sim state —
    /// doing so would break determinism (spec §6.1). AttackResult is a
    /// struct passed by `in` so observation never allocates.
    /// </summary>
    public interface ISimObserver
    {
        // Fires exactly once per attack, at launch (combat-projectile §4/§7) —
        // melee and ranged alike. flightSeconds is SIM time (flightTicks × dt;
        // 0 for melee) — a view divides by its visual time scale. The result is
        // already rolled but not yet applied, so it is deliberately not passed.
        void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds);

        // Fires when the damage actually lands (combat-projectile §4): melee =
        // right after Started in the same tick, ranged = at the impact tick.
        // Hit/crit/evade alike — the evade case still fires so a view can show a
        // "miss" (spec §6.1/§14.2). NOT fired for a fizzle (target already dead
        // at impact) or a projectile discarded at round end.
        void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result);

        // Fires exactly once, at the tick where target's IsAlive transitions
        // true -> false (spec §6.1/§14.2, transition-guarded — no repeat fire
        // on later ticks while the hero remains dead).
        void OnHeroDied(HeroCombatant hero);
    }
}
