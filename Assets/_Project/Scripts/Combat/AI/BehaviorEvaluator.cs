using System;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Two-tier candidate sum + weighted pick (combat-ai spec §6). Candidates =
    /// tactic slots (condition -&gt; action) + one role default action, then
    /// WeightedPick chooses one. No cutoff (design §7.3): a lower-weight
    /// candidate can still be picked, giving AI variety. The ONLY new RNG draw
    /// in the AI is here — and only when there is at least one candidate
    /// (n &gt; 0), so a role-less combatant never perturbs the stream (preserves
    /// the phase-4 determinism tests). No team-level multiplier here: a uniform
    /// multiplier on every candidate is cancelled by WeightedPick's normalization
    /// (design correction 2026-09-18). Retreating enemies (team-tactics §5.2) are
    /// already excluded by the candidate sources (ctx.SelectEnemy / role targets).
    /// </summary>
    public static class BehaviorEvaluator
    {
        // 8 tactic slots + 1 role default. Fixed reusable buffers — the sim is
        // single-threaded and each call fully fills [0..n) before use, so no
        // per-tick allocation (spec §6.1).
        private const int MaxCandidates = 9;
        private static readonly float[] _weights = new float[MaxCandidates];
        private static readonly HeroCombatant[] _targets = new HeroCombatant[MaxCandidates];

        public static HeroCombatant EvaluateTarget(HeroCombatant c, ICombatContext ctx, ref CombatRng rng)
        {
            CombatTuning tuning = ctx.Tuning;
            int n = 0;

            // (1) Tactic slots (SlotIndex order — assembled sorted).
            TacticSlot[] slots = c.TacticSlots;
            if (slots != null)
            {
                for (int i = 0; i < slots.Length && n < MaxCandidates - 1; i++)
                {
                    ref TacticSlot slot = ref slots[i];
                    if (!slot.Enabled) continue;
                    if (!ConditionEvaluator.Eval(in slot, c, ctx)) continue;

                    HeroCombatant t = ActionExecutor.ResolveTarget(in slot, c, ctx);
                    if (t == null) continue;

                    _targets[n] = t;
                    _weights[n] = SlotWeight(slot.SlotIndex, in tuning) * slot.UtilityScore;
                    n++;
                }
            }

            // (2) Role default action.
            HeroCombatant roleT = HeroRoleEvaluator.GetDefaultTarget(c, ctx);
            if (roleT != null && n < MaxCandidates)
            {
                _targets[n] = roleT;
                _weights[n] = tuning.RoleWeight;
                n++;
            }

            // (3) Weighted pick. n == 0 -> return WITHOUT drawing (stream
            // preserved for role-less combatants, spec §5/§14 note).
            if (n == 0) return null;

            int idx = rng.WeightedPick(_weights, n);
            return idx >= 0 ? _targets[idx] : null;
        }

        // Linear slot weight with a floor (spec §6.2): 0 -> 1.5, 7 -> 0.8, clamp 0.1.
        public static float SlotWeight(int slotIndex, in CombatTuning tuning) =>
            Math.Max(tuning.SlotWeightBase + slotIndex * tuning.SlotWeightStep, tuning.SlotWeightMin);
    }
}
