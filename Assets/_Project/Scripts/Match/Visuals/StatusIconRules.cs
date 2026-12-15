using System.Collections.Generic;
using FantasyManager.Combat;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Status icons of the HP-bar icon row (team-tactics §9.2), effect-based. The numeric order IS the display order
    /// (fixed slots, no shuffling when one turns on/off) and the index into MatchLauncher._statusIconSprites.
    /// </summary>
    public enum StatusIcon
    {
        DamageGivenUp = 0,   // buff
        DamageTakenDown = 1, // buff
        DamageTakenUp = 2,   // debuff
        AttackSpeedUp = 3,   // buff
        AttackSpeedDown = 4, // debuff
        MoveSpeedUp = 5,     // buff
        MoveSpeedDown = 6,   // debuff
        SkillCooldownUp = 7, // debuff
        HealReceivedUp = 8,  // buff — deck-leader §8.3.1 (leader effect HealReceivedUp)
        SkillCooldownDown = 9, // buff — hero-roster §10.6 (leader effect SharedSkillCooldownDown), last slot
    }

    /// <summary>
    /// Pure decisions of the status icon row (team-tactics §9.2), EditMode-tested. Read-only sim state in, a bit mask
    /// (bit = <see cref="StatusIcon"/> value) out. The damage icons use the SAME helpers as the sim's DamageMul
    /// (TeamTacticRules.GivenTeamSum = the given sum, TakenProduct = the taken product) so icons and sim can never
    /// disagree. No allocation.
    /// </summary>
    internal static class StatusIconRules
    {
        internal const int IconCount = 10;
        // Given, taken, attack speed, move speed (one direction each), SkillCooldownUp, and one of HealReceivedUp /
        // SkillCooldownDown (both are leader effects — a team has one).
        internal const int MaxSlots = 6;
        internal const float Epsilon = 0.001f; // "no change" band around 1 (products) / 0 (sums)

        internal static readonly Color DebuffBorder = new Color(0.9f, 0.2f, 0.2f, 1f);
        internal static readonly Color BuffBorder = new Color(0.25f, 0.8f, 0.3f, 1f);

        internal static uint Bit(StatusIcon icon) => 1u << (int)icon;

        /// <summary>Debuff = red border, buff = green (§9.2).</summary>
        internal static bool IsDebuff(StatusIcon icon) =>
            icon == StatusIcon.DamageTakenUp || icon == StatusIcon.AttackSpeedDown ||
            icon == StatusIcon.MoveSpeedDown || icon == StatusIcon.SkillCooldownUp;

        internal static Color BorderColor(StatusIcon icon) => IsDebuff(icon) ? DebuffBorder : BuffBorder;

        /// <summary>
        /// The icon mask of <paramref name="self"/> this frame. 0 outside a running round, for null / dead heroes.
        /// Net direction per stat (never both an up and a down icon); within Epsilon of 1 (0 for sums) = no icon.
        /// <paramref name="side"/> = the hero's own team side (Move, Op, FocusFire leader).
        /// </summary>
        internal static uint ComputeMask(bool running, HeroCombatant self, in TacticSide side,
            IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning tuning) =>
            ComputeMask(running, self, in side, default(LeaderSide), 0f, combatants, in tuning);

        /// <summary>
        /// Leader-aware mask (deck-leader §8.3.1): <paramref name="lead"/> = the hero's team's round LeaderSide
        /// (MatchController.RoundLeaderSide), <paramref name="tickStartElapsed"/> = the sim's tick-start round time. The
        /// leader terms go through the SAME TeamTacticRules overloads as the sim (given SUM / taken PRODUCT), the move
        /// icon multiplies in LeaderMoveMul, and HealReceivedUp lights while the leader lives with that effect.
        /// </summary>
        internal static uint ComputeMask(bool running, HeroCombatant self, in TacticSide side, in LeaderSide lead,
            float tickStartElapsed, IReadOnlyList<HeroCombatant> combatants, in TeamTacticTuning tuning) =>
            ComputeMask(running, self, in side, in lead, default(LeaderSide), null, tickStartElapsed, combatants, in tuning);

        /// <summary>
        /// The full mask (hero-roster §10.6): on top of the leader-aware form, <paramref name="markLead"/> = the OPPOSING
        /// team's round LeaderSide and <paramref name="mark"/> = its MarkHighestHp target (MatchController.RoundLeaderMark),
        /// multiplied into the taken product.
        /// </summary>
        internal static uint ComputeMask(bool running, HeroCombatant self, in TacticSide side, in LeaderSide lead,
            in LeaderSide markLead, HeroCombatant mark, float tickStartElapsed, IReadOnlyList<HeroCombatant> combatants,
            in TeamTacticTuning tuning)
        {
            if (!running || self == null || !self.IsAlive) return 0u;
            uint mask = 0u;

            float given = TeamTacticRules.GivenTeamSum(self, in side, in lead, tickStartElapsed, combatants, in tuning);
            if (given > Epsilon || HasKindDependentGivenTerm(self, in lead)) mask |= Bit(StatusIcon.DamageGivenUp);

            // Taken terms multiply (team-tactics §4/§9.2, 2026-11-25) → the icon judges the taken PRODUCT against 1.
            float taken = TeamTacticRules.TakenProduct(self, in side, in lead, in markLead, mark, combatants, in tuning);
            if (taken > 1f + Epsilon) mask |= Bit(StatusIcon.DamageTakenUp);
            else if (taken < 1f - Epsilon) mask |= Bit(StatusIcon.DamageTakenDown);

            // LeaderAttackCdMul = BloodScent / SamePersonalityHaste (own leader).
            float attackCd = self.TacticAttackCdMul * self.TacticPhaseAttackCdMul * self.LeaderAttackCdMul;
            if (attackCd < 1f - Epsilon) mask |= Bit(StatusIcon.AttackSpeedUp);
            else if (attackCd > 1f + Epsilon) mask |= Bit(StatusIcon.AttackSpeedDown);

            // LeaderMoveMul = OpeningRush (own leader), LeaderEnemyMoveMul = SlowEnemyRanged (opposing leader).
            float move = self.TacticMoveMul * self.TacticPhaseMoveMul * self.LeaderMoveMul * self.LeaderEnemyMoveMul;
            if (move > 1f + Epsilon) mask |= Bit(StatusIcon.MoveSpeedUp);
            else if (move < 1f - Epsilon) mask |= Bit(StatusIcon.MoveSpeedDown);

            // Skill cooldown: ForcedMarch (up) and SharedSkillCooldownDown (down, genetic slot of a tag match) share one
            // stat → one direction only (hero-roster §10.6): the genetic-slot product decides, within Epsilon of 1 = neither.
            float skillCd = self.TacticSkillCdMul;
            bool sharedCut = lead.Effect == LeaderEffectType.SharedSkillCooldownDown && lead.IsActive &&
                             LeaderRules.SharesGeneticSkillTag(self, lead.Leader);
            if (sharedCut) skillCd = (float)(skillCd * (float)(1f - lead.Trait.P1));
            if (skillCd > 1f + Epsilon) mask |= Bit(StatusIcon.SkillCooldownUp);
            else if (sharedCut && skillCd < 1f - Epsilon) mask |= Bit(StatusIcon.SkillCooldownDown); // a tactic alone never shows "down"

            if (lead.Effect == LeaderEffectType.HealReceivedUp && lead.IsActive) mask |= Bit(StatusIcon.HealReceivedUp);

            return mask;
        }

        // hero-roster §10.6 (✅Q17) — ProjectileDamageUp / SkillDamageUp only apply to some damage events, so their icon
        // is an approximation: an intentional exception to "icons equal the sim terms" (team-tactics §9.2).
        private static bool HasKindDependentGivenTerm(HeroCombatant self, in LeaderSide lead)
        {
            if (!lead.IsActive || !(lead.Trait.P1 > Epsilon)) return false;
            switch (lead.Effect)
            {
                case LeaderEffectType.ProjectileDamageUp: return TeamTacticRules.IsRanged(self);
                case LeaderEffectType.SkillDamageUp: return self.HasAnySkill;
                default: return false;
            }
        }
    }
}
