using System.Collections.Generic;
using FantasyManager.Combat;

namespace FantasyManager.Match
{
    /// <summary>
    /// ISimObserver implementation that routes discrete combat moments to the
    /// spawned HeroView instances (match-flow spec §6.3). Constructed once by
    /// MatchLauncher and passed into every round's CombatSimulation as the
    /// observer — no subscribe/unsubscribe lifecycle to manage (ctor
    /// injection, spec §6.0).
    /// </summary>
    public class MatchViewObserver : ISimObserver
    {
        private readonly Dictionary<HeroCombatant, HeroView> _views = new();

        public void Register(HeroCombatant combatant, HeroView view) => _views[combatant] = view;

        // hero-visuals §6.6 / combat-projectile §4 — the attacker side, at launch: attack motion +
        // snap-face the target + (flightSeconds > 0, ranged) launch the projectile view (hero-visuals V3).
        public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds)
        {
            // Unity-null checks: a view may have been destroyed (e.g. Scene
            // teardown mid-round) — skip rather than throw.
            if (_views.TryGetValue(attacker, out HeroView attackerView) && attackerView != null)
            {
                _views.TryGetValue(target, out HeroView targetView);
                attackerView.ShowAttack(targetView, flightSeconds); // may be null/destroyed — ShowAttack Unity-null checks it
            }
        }

        // hero-visuals §6.7 — the target side, when the damage actually lands (melee: same tick as
        // Started; ranged: impact tick). Never fired for a fizzle / round-end discard.
        public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result)
        {
            if (_views.TryGetValue(target, out HeroView targetView) && targetView != null)
            {
                targetView.ShowHit(in result);
            }
        }

        public void OnHeroDied(HeroCombatant hero)
        {
            if (_views.TryGetValue(hero, out HeroView view) && view != null)
            {
                view.PlayDeath();
            }
        }
    }
}
