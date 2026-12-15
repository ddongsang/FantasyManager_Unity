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
    ///
    /// ISkillObserver (skills spec §9/§13.6): every skill event is routed to a HeroView method (cast motion,
    /// floating text, VFX, status auras). The observer never mutates sim state.
    ///
    /// One damage event = one number (§13.2): the sim fires OnDamageTaken(hpLost, absorbed) first and then
    /// the event that names the source (OnAttackResolved / OnSkillHit / OnDotTick). OnDamageTaken only records
    /// into the <see cref="DamageNumberGate"/>; the source event takes it and shows the number with the right
    /// style. An evade has no OnDamageTaken, so it shows MISS (from HeroView.ShowHit) and no number.
    /// </summary>
    public class MatchViewObserver : ISimObserver, ISkillObserver, ILeaderObserver
    {
        private readonly Dictionary<HeroCombatant, HeroView> _views = new();
        private readonly DamageNumberGate _damageGate = new();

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
            bool hasNumber = TakeNumber(target, in result, DamageSource.Basic, out FloatingTextKind kind, out float shown);
            if (_views.TryGetValue(target, out HeroView targetView) && targetView != null)
            {
                targetView.ShowHit(in result, kind == FloatingTextKind.Absorb);
                if (hasNumber) targetView.ShowDamageNumber(kind, shown, result.BonusDamage, result.Damage);
            }
        }

        public void OnHeroDied(HeroCombatant hero)
        {
            if (_views.TryGetValue(hero, out HeroView view) && view != null)
            {
                view.PlayDeath();
            }
        }

        // ── ISkillObserver (skills §9.1 / §13.6) ─────────────────────────

        public void OnSkillCast(HeroCombatant caster, SkillSlotKind kind, SkillDef skill, HeroCombatant primaryTarget,
            float flightSeconds)
        {
            if (!_views.TryGetValue(caster, out HeroView casterView) || casterView == null) return;
            HeroView targetView = null;
            if (primaryTarget != null) _views.TryGetValue(primaryTarget, out targetView); // may be null/destroyed — ShowSkillCast Unity-null checks it
            casterView.ShowSkillCast(kind, skill, targetView, flightSeconds);
        }

        // The impact VFX at the sim's center. Drawn through the caster's view (it only needs the pools + scale);
        // a dead caster's view still exists (corpse stays), so a caster killed mid-flight does not lose it.
        public void OnSkillDetonated(HeroCombatant caster, SkillDef skill, SimVec2 center)
        {
            if (_views.TryGetValue(caster, out HeroView view) && view != null)
            {
                view.ShowDetonation(skill, center);
            }
        }

        public void OnSkillHit(HeroCombatant caster, HeroCombatant target, SkillDef skill, in AttackResult result)
        {
            bool hasNumber = TakeNumber(target, in result, DamageSource.Skill, out FloatingTextKind kind, out float shown);
            if (_views.TryGetValue(target, out HeroView targetView) && targetView != null)
            {
                targetView.ShowHit(in result, kind == FloatingTextKind.Absorb); // flash / dodge motion, MISS on an evade (Hit motion = stun serial)
                if (hasNumber) targetView.ShowDamageNumber(kind, shown, result.BonusDamage, result.Damage);
            }
        }

        // ── ILeaderObserver (deck-leader §8.3.1 / §8.6) — both teams; view only ──

        // Contribution amounts are the result screen's business (MatchStatsCollector). The view only shows the heal
        // effects here (FloatingTextRules.LeaderEffectShowsHeal): a heal "+N" over the subject (same style / skip rule
        // as a skill heal).
        public void OnLeaderEffect(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type, float amount)
        {
            if (!FloatingTextRules.LeaderEffectShowsHeal(type) || subject == null) return;
            if (_views.TryGetValue(subject, out HeroView view) && view != null)
            {
                view.ShowHeal(amount);
            }
        }

        // The trigger moment: "수호" / "쿨다운↓" over the subject. Other types show nothing here.
        public void OnLeaderProc(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type)
        {
            if (subject == null || FloatingTextRules.DecideLeaderProc(type) == FloatingTextKind.None) return;
            if (_views.TryGetValue(subject, out HeroView view) && view != null)
            {
                view.ShowLeaderProc(type);
            }
        }

        public void OnHealed(HeroCombatant caster, HeroCombatant target, SkillDef skill, float amount)
        {
            if (_views.TryGetValue(target, out HeroView view) && view != null)
            {
                view.ShowHeal(amount);
            }
        }

        // Status auras are NOT driven by these two events: HeroView reconciles them every LateUpdate from the
        // combatant's read-only status state (an aura stays while any status of its kind remains; death and round
        // resets fire no end event). One path only, so the two can never disagree (§9.2 / §13.5).
        public void OnStatusApplied(HeroCombatant target, StatusKind kind, SkillDef skill, int ticks)
        {
        }

        public void OnStatusEnded(HeroCombatant target, StatusKind kind)
        {
        }

        public void OnDotTick(HeroCombatant source, HeroCombatant target, float damage)
        {
            // DoT has no evade and no crit: the pending OnDamageTaken always belongs to this tick.
            bool hasNumber = _damageGate.TryTake(target, out float hpLost, out float absorbed);
            if (!hasNumber) return;
            FloatingTextKind kind = FloatingTextRules.DecideDamage(hpLost, absorbed, DamageSource.Dot, false);
            if (_views.TryGetValue(target, out HeroView view) && view != null)
            {
                view.ShowDamageNumber(kind, FloatingTextRules.DisplayDamage(damage, absorbed)); // S = damage − absorbed, no split
            }
        }

        // Records only (see the class summary): the number is shown by the source event that follows.
        public void OnDamageTaken(HeroCombatant target, float hpLost, float absorbed)
        {
            _damageGate.Record(target, hpLost, absorbed);
        }

        // hero-roster §4.9/§4.10 — Blink: vanish/appear VFX + face the target (discrete). Leap / Vault: HeroView polls
        // HeroCombatant.AirborneProgress every LateUpdate for the arc height, so nothing to do here.
        public void OnSkillMoved(HeroCombatant caster, SkillDef skill, SkillMoveKind kind, SimVec2 from, SimVec2 to,
            float seconds)
        {
            if (kind != SkillMoveKind.Blink) return;
            if (_views.TryGetValue(caster, out HeroView view) && view != null)
            {
                view.ShowMoved(kind, from, to, caster.CurrentTarget);
            }
        }

        // Pairs the source event with the pending OnDamageTaken. An evade (no OnDamageTaken) takes nothing; any
        // stale record is dropped so it can never leak into a later event.
        private bool TakeNumber(HeroCombatant target, in AttackResult result, DamageSource source,
            out FloatingTextKind kind, out float shown)
        {
            kind = FloatingTextKind.None;
            shown = 0f;
            if (result.Evaded)
            {
                _damageGate.Discard();
                return false;
            }
            if (!_damageGate.TryTake(target, out float hpLost, out float absorbed)) return false;

            // The kind (incl. 흡수 / none) is still decided on hpLost / absorbed; the NUMBER is S = applied damage − absorbed.
            kind = FloatingTextRules.DecideDamage(hpLost, absorbed, source, result.Critical);
            shown = FloatingTextRules.DisplayDamage(result.Damage, absorbed);
            return kind != FloatingTextKind.None;
        }
    }
}
