namespace FantasyManager.Combat
{
    /// <summary>
    /// Pure-observation side channel for leader-effect moments (deck-leader spec §8.6 / §9.2). Same contract as
    /// ISkillObserver: CombatSimulation casts its observer ONCE in the ctor (<c>observer as ILeaderObserver</c>),
    /// every call site is null-conditional (server re-sim: null), and an observer must NEVER mutate combatants /
    /// rng / sim state. Fired for BOTH teams — consumers filter (MatchStatsCollector counts Team0 leaders only).
    /// <c>leader</c> = the effect's leader (the round's LeaderSide.Leader); <c>subject</c> = the hero the effect
    /// happened to: GuardOath = the ally it triggered on / the hit ally; KillHeal = the killer; SkillKillRefund /
    /// SkillCastRefund = the caster; HealReceivedUp = the healed ally; given-damage effects = the attacker; taken-damage effects = the hit ally.
    /// </summary>
    public interface ILeaderObserver
    {
        /// <summary>
        /// A contribution amount (result screen, §8.6 table; r = rolled damage, G = given sum, T = taken product):
        /// MeleeDamageUp / OpeningRush / ExecuteDamageUp = r × leader given term × T (each damage application);
        /// LeaderAuraTakenDown / GuardOath = damage the leader factor removed = r × max(0, 1 + G) × T_except_leader ×
        /// (1 − leader factor) (each damage application); KillHeal = HP actually restored (every kill);
        /// HealReceivedUp = boosted heal − unboosted heal (both after the MaxHp cap); SkillKillRefund / SkillCastRefund =
        /// cooldown seconds removed (SkillCastRefund: successful rolls only).
        /// </summary>
        void OnLeaderEffect(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type, float amount);

        /// <summary>
        /// The trigger MOMENT, once (floating text, §8.3.1): GuardOath trigger (subject = the ally), KillHeal (subject =
        /// the killer), SkillKillRefund / SkillCastRefund (subject = the caster). The damage-multiplier effects have no proc.
        /// </summary>
        void OnLeaderProc(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type);
    }
}
