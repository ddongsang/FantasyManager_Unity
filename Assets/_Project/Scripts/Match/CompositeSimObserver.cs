using FantasyManager.Combat;

namespace FantasyManager.Match
{
    /// <summary>
    /// Fans one ISimObserver slot out to two observers (view + stats, rewards-season spec §6.1).
    /// Ctor injection, no subscription lifecycle. A null member is skipped. Calls are forwarded in
    /// order (first, second); neither may mutate sim state.
    /// Skills (skills spec §13.6): also an ISkillObserver — skill events go to whichever children implement
    /// ISkillObserver (cast once here, like CombatSimulation does), in the same (first, second) order.
    /// Deck leader (deck-leader §8.6): also an ILeaderObserver, forwarded the same way.
    /// </summary>
    public sealed class CompositeSimObserver : ISimObserver, ISkillObserver, ILeaderObserver
    {
        private readonly ISimObserver _first;
        private readonly ISimObserver _second;
        private readonly ISkillObserver _firstSkill;
        private readonly ISkillObserver _secondSkill;
        private readonly ILeaderObserver _firstLeader;
        private readonly ILeaderObserver _secondLeader;

        public CompositeSimObserver(ISimObserver first, ISimObserver second)
        {
            _first = first;
            _second = second;
            _firstSkill = first as ISkillObserver;
            _secondSkill = second as ISkillObserver;
            _firstLeader = first as ILeaderObserver;
            _secondLeader = second as ILeaderObserver;
        }

        // ── ILeaderObserver (deck-leader §8.6) ───────────────────────────

        public void OnLeaderEffect(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type, float amount)
        {
            _firstLeader?.OnLeaderEffect(leader, subject, type, amount);
            _secondLeader?.OnLeaderEffect(leader, subject, type, amount);
        }

        public void OnLeaderProc(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type)
        {
            _firstLeader?.OnLeaderProc(leader, subject, type);
            _secondLeader?.OnLeaderProc(leader, subject, type);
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

        // ── ISkillObserver (skills §9.1) ─────────────────────────────────

        public void OnSkillCast(HeroCombatant caster, SkillSlotKind kind, SkillDef skill, HeroCombatant primaryTarget,
            float flightSeconds)
        {
            _firstSkill?.OnSkillCast(caster, kind, skill, primaryTarget, flightSeconds);
            _secondSkill?.OnSkillCast(caster, kind, skill, primaryTarget, flightSeconds);
        }

        public void OnSkillDetonated(HeroCombatant caster, SkillDef skill, SimVec2 center)
        {
            _firstSkill?.OnSkillDetonated(caster, skill, center);
            _secondSkill?.OnSkillDetonated(caster, skill, center);
        }

        public void OnSkillHit(HeroCombatant caster, HeroCombatant target, SkillDef skill, in AttackResult result)
        {
            _firstSkill?.OnSkillHit(caster, target, skill, in result);
            _secondSkill?.OnSkillHit(caster, target, skill, in result);
        }

        public void OnHealed(HeroCombatant caster, HeroCombatant target, SkillDef skill, float amount)
        {
            _firstSkill?.OnHealed(caster, target, skill, amount);
            _secondSkill?.OnHealed(caster, target, skill, amount);
        }

        public void OnStatusApplied(HeroCombatant target, StatusKind kind, SkillDef skill, int ticks)
        {
            _firstSkill?.OnStatusApplied(target, kind, skill, ticks);
            _secondSkill?.OnStatusApplied(target, kind, skill, ticks);
        }

        public void OnStatusEnded(HeroCombatant target, StatusKind kind)
        {
            _firstSkill?.OnStatusEnded(target, kind);
            _secondSkill?.OnStatusEnded(target, kind);
        }

        public void OnDotTick(HeroCombatant source, HeroCombatant target, float damage)
        {
            _firstSkill?.OnDotTick(source, target, damage);
            _secondSkill?.OnDotTick(source, target, damage);
        }

        public void OnDamageTaken(HeroCombatant target, float hpLost, float absorbed)
        {
            _firstSkill?.OnDamageTaken(target, hpLost, absorbed);
            _secondSkill?.OnDamageTaken(target, hpLost, absorbed);
        }

        public void OnSkillMoved(HeroCombatant caster, SkillDef skill, SkillMoveKind kind, SimVec2 from, SimVec2 to,
            float seconds)
        {
            _firstSkill?.OnSkillMoved(caster, skill, kind, from, to, seconds);
            _secondSkill?.OnSkillMoved(caster, skill, kind, from, to, seconds);
        }
    }
}
