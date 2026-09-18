namespace FantasyManager.Combat
{
    /// <summary>
    /// Pure-observation side-channel for discrete combat moments (match-flow
    /// spec §6). CombatSimulation calls this on every attack resolution and
    /// on the tick a hero dies — never the reverse. Injected once at
    /// CombatSimulation construction (round-scoped lifetime) — there is no
    /// subscribe/unsubscribe lifecycle to manage here (ctor injection, not a
    /// C# event; spec §6.0/§14.2). Server re-simulation passes observer:null,
    /// which costs nothing (null-conditional call site in CombatSimulation).
    ///
    /// Contract: an observer must NEVER mutate combatants/rng/sim state —
    /// doing so would break determinism (spec §6.1). AttackResult is a
    /// struct passed by `in` so observation never allocates.
    /// </summary>
    public interface ISimObserver
    {
        // Fires after EVERY attack resolution (hit/crit/evade alike) — the
        // evade case still fires so a view can show a "miss" (spec §6.1/§14.2).
        void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result);

        // Fires exactly once, at the tick where target's IsAlive transitions
        // true -> false (spec §6.1/§14.2, transition-guarded — no repeat fire
        // on later ticks while the hero remains dead).
        void OnHeroDied(HeroCombatant hero);
    }
}
