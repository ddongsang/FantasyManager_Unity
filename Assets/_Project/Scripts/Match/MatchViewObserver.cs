using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;

namespace FantasyManager.Match
{
    /// <summary>
    /// ISimObserver implementation that routes discrete combat moments to the
    /// spawned HeroView instances (match-flow spec §6.3). Constructed once by
    /// MatchLauncher and passed into every round's CombatSimulation as the
    /// observer — no subscribe/unsubscribe lifecycle to manage (ctor
    /// injection, spec §6.0).
    ///
    /// ISkillObserver (skills spec §9/§13.6): K1 = verbose Console logging only (Log.Combat — compiled out
    /// of release builds) so the Play Mode smoke can follow casts / effects / status expiry. K3 replaces
    /// these bodies with HeroView routing (animation, floating text, VFX).
    /// </summary>
    public class MatchViewObserver : ISimObserver, ISkillObserver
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

        // ── ISkillObserver — K1 logging only (K3: route to HeroView) ─────

        public void OnSkillCast(HeroCombatant caster, SkillSlotKind kind, SkillDef skill, HeroCombatant primaryTarget,
            float flightSeconds)
        {
            Log.Combat($"skill cast: {caster?.HeroId} [{kind}] {skill} → {primaryTarget?.HeroId}" +
                (flightSeconds > 0f ? $" (flight {flightSeconds:0.00}s)" : string.Empty));
        }

        public void OnSkillDetonated(HeroCombatant caster, SkillDef skill, SimVec2 center)
        {
            Log.Combat($"skill detonated: {caster?.HeroId} {skill} at ({center.X:0},{center.Y:0})");
        }

        public void OnSkillHit(HeroCombatant caster, HeroCombatant target, SkillDef skill, in AttackResult result)
        {
            Log.Combat(result.Evaded
                ? $"skill hit: {caster?.HeroId} {skill} → {target?.HeroId} EVADED"
                : $"skill hit: {caster?.HeroId} {skill} → {target?.HeroId} {result.Damage:0.0}{(result.Critical ? " CRIT" : string.Empty)} " +
                  $"(hp {target?.CurrentHp:0}, shield {target?.ShieldHp:0})");
        }

        public void OnHealed(HeroCombatant caster, HeroCombatant target, SkillDef skill, float amount)
        {
            Log.Combat($"skill heal: {caster?.HeroId} {skill} → {target?.HeroId} +{amount:0.0} (hp {target?.CurrentHp:0})");
        }

        public void OnStatusApplied(HeroCombatant target, StatusKind kind, SkillDef skill, int ticks)
        {
            Log.Combat($"status on: {target?.HeroId} {kind} from {skill} ({ticks} ticks)");
        }

        public void OnStatusEnded(HeroCombatant target, StatusKind kind)
        {
            Log.Combat($"status off: {target?.HeroId} {kind}");
        }

        public void OnDotTick(HeroCombatant source, HeroCombatant target, float damage)
        {
            Log.Combat($"dot tick: {source?.HeroId} → {target?.HeroId} {damage:0.0} (hp {target?.CurrentHp:0})");
        }

        // Fires for every hit incl. basic attacks — logged only when a shield absorbed something, to keep the
        // Console readable. K3: floating damage numbers ("흡수" when hpLost == 0) come from here.
        public void OnDamageTaken(HeroCombatant target, float hpLost, float absorbed)
        {
            if (absorbed > 0f)
            {
                Log.Combat($"shield absorbed: {target?.HeroId} -{hpLost:0.0} hp, {absorbed:0.0} absorbed (shield left {target?.ShieldHp:0})");
            }
        }
    }
}
