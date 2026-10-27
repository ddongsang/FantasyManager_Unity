using FantasyManager.Combat;

namespace FantasyManager.Match
{
    /// <summary>
    /// Fans one ISimObserver slot out to two observers (view + stats, rewards-season spec §6.1).
    /// Ctor injection, no subscription lifecycle. A null member is skipped. Calls are forwarded in
    /// order (first, second); neither may mutate sim state.
    /// </summary>
    public sealed class CompositeSimObserver : ISimObserver
    {
        private readonly ISimObserver _first;
        private readonly ISimObserver _second;

        public CompositeSimObserver(ISimObserver first, ISimObserver second)
        {
            _first = first;
            _second = second;
        }

        public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds)
        {
            _first?.OnAttackStarted(attacker, target, flightSeconds);
            _second?.OnAttackStarted(attacker, target, flightSeconds);
        }

        public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result)
        {
            _first?.OnAttackResolved(attacker, target, in result);
            _second?.OnAttackResolved(attacker, target, in result);
        }

        public void OnHeroDied(HeroCombatant hero)
        {
            _first?.OnHeroDied(hero);
            _second?.OnHeroDied(hero);
        }
    }
}
