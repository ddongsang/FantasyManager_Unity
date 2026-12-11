namespace FantasyManager.Combat
{
    /// <summary>
    /// Pure-observation side-channel for skill moments (skills spec §9, S3). A separate interface so the
    /// existing ISimObserver implementations stay untouched: CombatSimulation casts its observer ONCE in
    /// the ctor (<c>observer as ISkillObserver</c>) and every call site is null-conditional — server
    /// re-simulation (observer null) pays nothing. Same contract as ISimObserver: an observer must NEVER
    /// mutate combatants / rng / sim state. Deaths are still reported only through ISimObserver.OnHeroDied
    /// (once, whatever the cause — basic attack, skill damage or DoT).
    /// </summary>
    public interface ISkillObserver
    {
        // Every cast, auto and tactic-slot paths alike (SkillExecutor.Cast is the single site). kind = which
        // slot (the view picks the Animator state); primaryTarget = the caster for Self skills;
        // flightSeconds = SIM seconds (flightTicks × dt) for a projectile skill, 0 for an instant one.
        void OnSkillCast(HeroCombatant caster, SkillSlotKind kind, SkillDef skill, HeroCombatant primaryTarget,
            float flightSeconds);

        // Projectile skill arrival — ALWAYS once per arrival, before any effect, whatever the primary target's
        // state (✅Q5: it detonates at the primary's position, even a dead one). Not fired for instant skills
        // nor for projectiles discarded at round end.
        void OnSkillDetonated(HeroCombatant caster, SkillDef skill, SimVec2 center);

        // Each Damage part on a living target — evades included (result.Evaded) so a view can show a miss.
        void OnSkillHit(HeroCombatant caster, HeroCombatant target, SkillDef skill, in AttackResult result);

        // Each Heal part — amount = actual HP restored (0 possible).
        void OnHealed(HeroCombatant caster, HeroCombatant target, SkillDef skill, float amount);

        // Each Shield / StatMod / DoT / Taunt application, refreshes included (fires every time).
        void OnStatusApplied(HeroCombatant target, StatusKind kind, SkillDef skill, int ticks);

        // Natural expiry only (step ①b). NOT fired on death or round reset — the view clears its status
        // visuals itself on PlayDeath / round start (§9.2).
        void OnStatusEnded(HeroCombatant target, StatusKind kind);

        // Each DoT damage tick (raw damage before shield absorption). source may be dead.
        void OnDotTick(HeroCombatant source, HeroCombatant target, float damage);

        // EVERY damage application — basic attack (melee or projectile impact), skill Damage part, DoT tick —
        // right after HeroCombatant.ApplyDamage: hpLost = actual HP removed (its return value), absorbed =
        // shield absorption. hpLost + absorbed = the raw damage except where HP floors at 0 (overkill).
        // Fires BEFORE the matching OnAttackResolved / OnSkillHit / OnDotTick and before any death event.
        // Not fired for an evade (nothing applied). View numbers use this; stats keep using the raw damage.
        void OnDamageTaken(HeroCombatant target, float hpLost, float absorbed);

        // hero-roster §4.9 — a movement skill's cast (Blink / Vault / Leap), ONCE per cast, right after OnSkillCast
        // (auto and tactic-slot paths alike; an in-place leap with from == to fires too). seconds = the skill's MoveSeconds
        // (data value — the sim flies MoveTicks; the view should poll HeroCombatant.AirborneProgress) for Leap / Vault,
        // 0 for Blink. The Leap landing is reported by OnSkillDetonated
        // (not fired when the caster dies in flight or the round ends first); damage by OnSkillHit.
        void OnSkillMoved(HeroCombatant caster, SkillDef skill, SkillMoveKind kind, SimVec2 from, SimVec2 to, float seconds);
    }
}
