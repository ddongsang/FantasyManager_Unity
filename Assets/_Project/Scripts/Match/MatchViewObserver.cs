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

        public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result)
        {
            // Unity-null checks: a view may have been destroyed (e.g. Scene
            // teardown mid-round) — skip rather than throw.
            if (_views.TryGetValue(target, out HeroView targetView) && targetView != null)
            {
                targetView.ShowHit(in result);
            }
            if (_views.TryGetValue(attacker, out HeroView attackerView) && attackerView != null)
            {
                attackerView.ShowAttackPose();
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
