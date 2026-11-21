using FantasyManager.Data;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Team-tactic numbers (team-tactics spec §2.3) resolved ONCE at assembly — same pattern as CombatTuning
    /// (improvement I5: the sim never reads IGameDataProvider). Every key falls back to its §6.9 default, so an
    /// un-reimported ConstantTable still assembles. The shared engagement-distance factor (Combat_EngageHoldMul)
    /// lives on CombatTuning, not here (§6).
    /// TODO: all values provisional (design §6.9, re-measured in §12).
    /// </summary>
    public readonly struct TeamTacticTuning
    {
        // T1 강행군 (ForcedMarch) — §3.1
        public readonly float ForcedMarchMaxRatio;          // Tactic_ForcedMarch_MaxRatio (speed-up cap, 2026-11-20)

        // T2 유격 (Skirmish) — ranged heroes only (§3.2)
        public readonly float SkirmishMoveLockSeconds;      // Tactic_Skirmish_MoveLock_Seconds
        public readonly float SkirmishBackpedalSpeedMul;    // Tactic_Skirmish_Backpedal_SpeedMul
        public readonly float SkirmishAttackCooldownMul;    // Tactic_Skirmish_AttackCooldownMul

        // T5 방진 (Phalanx) — §3.3
        public readonly float PhalanxRadius;                // Tactic_Phalanx_Radius
        public readonly float PhalanxReduceOne;             // Tactic_Phalanx_Reduce_One (1 ally in radius)
        public readonly float PhalanxReduceTwo;             // Tactic_Phalanx_Reduce_Two (2+ allies)
        public readonly float PhalanxIsolatedPenalty;       // Tactic_Phalanx_Isolated_Penalty (alone)
        public readonly float PhalanxMoveSpeedMul;          // Tactic_Phalanx_MoveSpeedMul

        // T8 일점사 (FocusFire) — §3.4
        public readonly float FocusFireBonus;               // Tactic_FocusFire_Bonus
        public readonly float FocusFireLeaderTaken;         // Tactic_FocusFire_LeaderTaken

        // T11 초반 폭발 (OpeningBurst) — §3.5
        public readonly float BurstSeconds;                 // Tactic_Burst_Seconds
        public readonly float BurstAttackCooldownMul;       // Tactic_Burst_AttackCooldownMul
        public readonly float BurstMoveSpeedMul;            // Tactic_Burst_MoveSpeedMul
        public readonly float TiredSeconds;                 // Tactic_Tired_Seconds (right after the burst)
        public readonly float TiredAttackCooldownMul;       // Tactic_Tired_AttackCooldownMul
        public readonly float TiredMoveSpeedMul;            // Tactic_Tired_MoveSpeedMul

        // T13 보존 (Preserve) — §5
        public readonly float PreserveHpFrac;               // Tactic_Preserve_HpFrac (retreat start)
        public readonly float PreserveSeconds;              // Tactic_Preserve_Seconds (fixed length — no early return, 2026-11-17)
        public readonly float PreserveReturnTaken;          // Tactic_Preserve_ReturnTaken — cost: returned hero takes +x this round
        public readonly int PreserveMinEngaged;             // Tactic_Preserve_MinEngaged (IntValue) — simultaneous-retreat cap K (§5.1)

        // T14 전력 투구 (AllIn) — §3.7
        public readonly float AllInDamageBonus;             // Tactic_AllIn_DamageBonus
        public readonly float AllInUpfrontHpFrac;           // Tactic_AllIn_Upfront_HpFrac

        // T16 결사 항전 (LastStand) — §3.8
        public readonly float LastStandPerDeath;            // Tactic_LastStand_PerDeath
        public readonly int LastStandMaxStacks;             // Tactic_LastStand_MaxStacks (IntValue)
        public readonly float LastStandTaken;               // Tactic_LastStand_Taken

        // §2.3 fallback values (shared by Default and Resolve).
        public const float DefaultSkirmishMoveLockSeconds = 0.4f;
        public const float DefaultSkirmishBackpedalSpeedMul = 0.9f;
        public const float DefaultSkirmishAttackCooldownMul = 1.1f;
        public const float DefaultPhalanxRadius = 300f;
        public const float DefaultPhalanxReduceOne = 0.02f;
        public const float DefaultPhalanxReduceTwo = 0.08f;
        public const float DefaultPhalanxIsolatedPenalty = 0.07f;
        public const float DefaultPhalanxMoveSpeedMul = 0.85f;
        public const float DefaultFocusFireBonus = 0.2f;
        public const float DefaultFocusFireLeaderTaken = 0.2f;
        public const float DefaultBurstSeconds = 15f;
        public const float DefaultBurstAttackCooldownMul = 0.8f;
        public const float DefaultBurstMoveSpeedMul = 1.2f;
        public const float DefaultTiredSeconds = 15f;
        public const float DefaultTiredAttackCooldownMul = 1.15f;
        public const float DefaultTiredMoveSpeedMul = 0.9f;
        public const float DefaultPreserveHpFrac = 0.4f;
        public const float DefaultPreserveSeconds = 6f;
        public const float DefaultPreserveReturnTaken = 0.1f; // §12 measured 2026-11-17 (+5/10/15/20%)
        public const int DefaultPreserveMinEngaged = 1;       // K = 1 confirmed in §12 (2026-11-17)
        public const float DefaultAllInDamageBonus = 0.15f;
        public const float DefaultAllInUpfrontHpFrac = 0.1f;
        public const float DefaultLastStandPerDeath = 0.07f;
        public const int DefaultLastStandMaxStacks = 4;
        public const float DefaultLastStandTaken = 0.08f;
        public const float DefaultForcedMarchMaxRatio = 1.25f; // §12 measured 2026-11-20 (×1.2/1.25/1.3)

        public TeamTacticTuning(
            float skirmishMoveLockSeconds, float skirmishBackpedalSpeedMul, float skirmishAttackCooldownMul,
            float phalanxRadius, float phalanxReduceOne, float phalanxReduceTwo, float phalanxIsolatedPenalty,
            float phalanxMoveSpeedMul,
            float focusFireBonus, float focusFireLeaderTaken,
            float burstSeconds, float burstAttackCooldownMul, float burstMoveSpeedMul,
            float tiredSeconds, float tiredAttackCooldownMul, float tiredMoveSpeedMul,
            float preserveHpFrac, float preserveSeconds, float preserveReturnTaken,
            float allInDamageBonus, float allInUpfrontHpFrac,
            float lastStandPerDeath, int lastStandMaxStacks, float lastStandTaken,
            int preserveMinEngaged = DefaultPreserveMinEngaged,
            float forcedMarchMaxRatio = DefaultForcedMarchMaxRatio)
        {
            ForcedMarchMaxRatio = forcedMarchMaxRatio;
            SkirmishMoveLockSeconds = skirmishMoveLockSeconds;
            SkirmishBackpedalSpeedMul = skirmishBackpedalSpeedMul;
            SkirmishAttackCooldownMul = skirmishAttackCooldownMul;
            PhalanxRadius = phalanxRadius;
            PhalanxReduceOne = phalanxReduceOne;
            PhalanxReduceTwo = phalanxReduceTwo;
            PhalanxIsolatedPenalty = phalanxIsolatedPenalty;
            PhalanxMoveSpeedMul = phalanxMoveSpeedMul;
            FocusFireBonus = focusFireBonus;
            FocusFireLeaderTaken = focusFireLeaderTaken;
            BurstSeconds = burstSeconds;
            BurstAttackCooldownMul = burstAttackCooldownMul;
            BurstMoveSpeedMul = burstMoveSpeedMul;
            TiredSeconds = tiredSeconds;
            TiredAttackCooldownMul = tiredAttackCooldownMul;
            TiredMoveSpeedMul = tiredMoveSpeedMul;
            PreserveHpFrac = preserveHpFrac;
            PreserveSeconds = preserveSeconds;
            PreserveReturnTaken = preserveReturnTaken;
            AllInDamageBonus = allInDamageBonus;
            AllInUpfrontHpFrac = allInUpfrontHpFrac;
            LastStandPerDeath = lastStandPerDeath;
            LastStandMaxStacks = lastStandMaxStacks;
            LastStandTaken = lastStandTaken;
            PreserveMinEngaged = preserveMinEngaged;
        }

        /// <summary>§2.3 / §6.9 values — direct-construction sim callers (tests) and the per-key Resolve fallback.</summary>
        public static TeamTacticTuning Default => new TeamTacticTuning(
            skirmishMoveLockSeconds: DefaultSkirmishMoveLockSeconds,
            skirmishBackpedalSpeedMul: DefaultSkirmishBackpedalSpeedMul,
            skirmishAttackCooldownMul: DefaultSkirmishAttackCooldownMul,
            phalanxRadius: DefaultPhalanxRadius,
            phalanxReduceOne: DefaultPhalanxReduceOne,
            phalanxReduceTwo: DefaultPhalanxReduceTwo,
            phalanxIsolatedPenalty: DefaultPhalanxIsolatedPenalty,
            phalanxMoveSpeedMul: DefaultPhalanxMoveSpeedMul,
            focusFireBonus: DefaultFocusFireBonus,
            focusFireLeaderTaken: DefaultFocusFireLeaderTaken,
            burstSeconds: DefaultBurstSeconds,
            burstAttackCooldownMul: DefaultBurstAttackCooldownMul,
            burstMoveSpeedMul: DefaultBurstMoveSpeedMul,
            tiredSeconds: DefaultTiredSeconds,
            tiredAttackCooldownMul: DefaultTiredAttackCooldownMul,
            tiredMoveSpeedMul: DefaultTiredMoveSpeedMul,
            preserveHpFrac: DefaultPreserveHpFrac,
            preserveSeconds: DefaultPreserveSeconds,
            preserveReturnTaken: DefaultPreserveReturnTaken,
            allInDamageBonus: DefaultAllInDamageBonus,
            allInUpfrontHpFrac: DefaultAllInUpfrontHpFrac,
            lastStandPerDeath: DefaultLastStandPerDeath,
            lastStandMaxStacks: DefaultLastStandMaxStacks,
            lastStandTaken: DefaultLastStandTaken,
            preserveMinEngaged: DefaultPreserveMinEngaged,
            forcedMarchMaxRatio: DefaultForcedMarchMaxRatio);

        /// <summary>Assembly-time resolve from ConstantTable (§2.3). Missing key → its Default value.</summary>
        public static TeamTacticTuning Resolve(IGameDataProvider data)
        {
            TeamTacticTuning d = Default;
            return new TeamTacticTuning(
                skirmishMoveLockSeconds: data.GetConstant("Tactic_Skirmish_MoveLock_Seconds", d.SkirmishMoveLockSeconds),
                skirmishBackpedalSpeedMul: data.GetConstant("Tactic_Skirmish_Backpedal_SpeedMul", d.SkirmishBackpedalSpeedMul),
                skirmishAttackCooldownMul: data.GetConstant("Tactic_Skirmish_AttackCooldownMul", d.SkirmishAttackCooldownMul),
                phalanxRadius: data.GetConstant("Tactic_Phalanx_Radius", d.PhalanxRadius),
                phalanxReduceOne: data.GetConstant("Tactic_Phalanx_Reduce_One", d.PhalanxReduceOne),
                phalanxReduceTwo: data.GetConstant("Tactic_Phalanx_Reduce_Two", d.PhalanxReduceTwo),
                phalanxIsolatedPenalty: data.GetConstant("Tactic_Phalanx_Isolated_Penalty", d.PhalanxIsolatedPenalty),
                phalanxMoveSpeedMul: data.GetConstant("Tactic_Phalanx_MoveSpeedMul", d.PhalanxMoveSpeedMul),
                focusFireBonus: data.GetConstant("Tactic_FocusFire_Bonus", d.FocusFireBonus),
                focusFireLeaderTaken: data.GetConstant("Tactic_FocusFire_LeaderTaken", d.FocusFireLeaderTaken),
                burstSeconds: data.GetConstant("Tactic_Burst_Seconds", d.BurstSeconds),
                burstAttackCooldownMul: data.GetConstant("Tactic_Burst_AttackCooldownMul", d.BurstAttackCooldownMul),
                burstMoveSpeedMul: data.GetConstant("Tactic_Burst_MoveSpeedMul", d.BurstMoveSpeedMul),
                tiredSeconds: data.GetConstant("Tactic_Tired_Seconds", d.TiredSeconds),
                tiredAttackCooldownMul: data.GetConstant("Tactic_Tired_AttackCooldownMul", d.TiredAttackCooldownMul),
                tiredMoveSpeedMul: data.GetConstant("Tactic_Tired_MoveSpeedMul", d.TiredMoveSpeedMul),
                preserveHpFrac: data.GetConstant("Tactic_Preserve_HpFrac", d.PreserveHpFrac),
                preserveSeconds: data.GetConstant("Tactic_Preserve_Seconds", d.PreserveSeconds),
                preserveReturnTaken: data.GetConstant("Tactic_Preserve_ReturnTaken", d.PreserveReturnTaken),
                allInDamageBonus: data.GetConstant("Tactic_AllIn_DamageBonus", d.AllInDamageBonus),
                allInUpfrontHpFrac: data.GetConstant("Tactic_AllIn_Upfront_HpFrac", d.AllInUpfrontHpFrac),
                lastStandPerDeath: data.GetConstant("Tactic_LastStand_PerDeath", d.LastStandPerDeath),
                lastStandMaxStacks: data.GetConstant("Tactic_LastStand_MaxStacks", d.LastStandMaxStacks),
                lastStandTaken: data.GetConstant("Tactic_LastStand_Taken", d.LastStandTaken),
                preserveMinEngaged: data.GetConstant("Tactic_Preserve_MinEngaged", d.PreserveMinEngaged),
                forcedMarchMaxRatio: data.GetConstant("Tactic_ForcedMarch_MaxRatio", d.ForcedMarchMaxRatio));
        }
    }
}
