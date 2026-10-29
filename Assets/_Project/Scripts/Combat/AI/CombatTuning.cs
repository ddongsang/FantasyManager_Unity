using FantasyManager.Data;

namespace FantasyManager.Combat
{
    /// <summary>
    /// AI tuning constants resolved ONCE at assembly (combat-ai spec §13,
    /// improvement I5). The sim/evaluators must not call IGameDataProvider at
    /// tick time (spec §5 / CLAUDE.md hot-path rule), so every ConstantTable
    /// value the tick loop needs is read here up front — with the spec §13
    /// defaults baked in as fallbacks so an un-reimported project still boots.
    /// Readonly struct — value semantics, exposed to evaluators via
    /// ICombatContext.Tuning.
    /// </summary>
    public readonly struct CombatTuning
    {
        public readonly float ReactionTimeoutSeconds;       // Combat_Reaction_Timeout_Seconds (Protector/Avenger recency window)
        public readonly float ReactionLockDurationSeconds;  // Reaction_Lock_Duration_Seconds (Reaction target anti-jitter lock)
        public readonly float SlotWeightBase;               // Tactic_Slot_Weight_Base
        public readonly float SlotWeightStep;               // Tactic_Slot_Weight_Step
        public readonly float SlotWeightMin;                // Tactic_Slot_Weight_Min
        public readonly float RoleWeight;                   // Combat_RoleWeight (role default-action weight)
        public readonly float HoldLineOffset;               // Combat_HoldLine_Offset
        public readonly float FlankOffset;                  // Combat_Flank_Offset
        public readonly float HoldHysteresis;               // Combat_Hold_Hysteresis (x holdDist — Retreat back-off band lower bound)

        // skills §2.3 — appended as trailing optional ctor params so every existing caller compiles unchanged.
        public readonly float SkillInitialCooldownRatio;    // Skill_InitialCooldown_Ratio (round-start cooldown = Cooldown × this)
        public readonly float DotIntervalSeconds;           // Combat_DotInterval_Seconds (DoT hit interval)
        public readonly float SkillDefaultProjectileSpeed;  // Skill_DefaultProjectileSpeed (projectile skill on a melee class)

        // Spec §2.3 fallback values (shared by the ctor defaults, Default and Resolve).
        public const float DefaultSkillInitialCooldownRatio = 0.5f;
        public const float DefaultDotIntervalSeconds = 0.5f;
        public const float DefaultSkillProjectileSpeed = 1000f;

        public CombatTuning(float reactionTimeoutSeconds, float reactionLockDurationSeconds,
            float slotWeightBase, float slotWeightStep, float slotWeightMin, float roleWeight,
            float holdLineOffset, float flankOffset, float holdHysteresis,
            float skillInitialCooldownRatio = DefaultSkillInitialCooldownRatio,
            float dotIntervalSeconds = DefaultDotIntervalSeconds,
            float skillDefaultProjectileSpeed = DefaultSkillProjectileSpeed)
        {
            ReactionTimeoutSeconds = reactionTimeoutSeconds;
            ReactionLockDurationSeconds = reactionLockDurationSeconds;
            SlotWeightBase = slotWeightBase;
            SlotWeightStep = slotWeightStep;
            SlotWeightMin = slotWeightMin;
            RoleWeight = roleWeight;
            HoldLineOffset = holdLineOffset;
            FlankOffset = flankOffset;
            HoldHysteresis = holdHysteresis;
            SkillInitialCooldownRatio = skillInitialCooldownRatio;
            DotIntervalSeconds = dotIntervalSeconds;
            SkillDefaultProjectileSpeed = skillDefaultProjectileSpeed;
        }

        // Spec §13 defaults — used by direct-construction sim callers (tests,
        // role-less scenarios) and as the per-key fallback in Resolve().
        public static CombatTuning Default => new CombatTuning(
            reactionTimeoutSeconds: 5f,
            reactionLockDurationSeconds: 1f,
            slotWeightBase: 1.5f,
            slotWeightStep: -0.1f,
            slotWeightMin: 0.1f,
            roleWeight: 1f,
            holdLineOffset: 200f,
            flankOffset: 300f,
            holdHysteresis: 0.9f,
            skillInitialCooldownRatio: DefaultSkillInitialCooldownRatio,
            dotIntervalSeconds: DefaultDotIntervalSeconds,
            skillDefaultProjectileSpeed: DefaultSkillProjectileSpeed);

        // Assembly-time resolve from static data (spec §13). Every key falls
        // back to its Default value, so a project that hasn't re-imported the
        // new ConstantTable rows still assembles cleanly.
        public static CombatTuning Resolve(IGameDataProvider data)
        {
            CombatTuning d = Default;
            return new CombatTuning(
                reactionTimeoutSeconds: data.GetConstant("Combat_Reaction_Timeout_Seconds", d.ReactionTimeoutSeconds),
                reactionLockDurationSeconds: data.GetConstant("Reaction_Lock_Duration_Seconds", d.ReactionLockDurationSeconds),
                slotWeightBase: data.GetConstant("Tactic_Slot_Weight_Base", d.SlotWeightBase),
                slotWeightStep: data.GetConstant("Tactic_Slot_Weight_Step", d.SlotWeightStep),
                slotWeightMin: data.GetConstant("Tactic_Slot_Weight_Min", d.SlotWeightMin),
                roleWeight: data.GetConstant("Combat_RoleWeight", d.RoleWeight),
                holdLineOffset: data.GetConstant("Combat_HoldLine_Offset", d.HoldLineOffset),
                flankOffset: data.GetConstant("Combat_Flank_Offset", d.FlankOffset),
                holdHysteresis: data.GetConstant("Combat_Hold_Hysteresis", d.HoldHysteresis),
                skillInitialCooldownRatio: data.GetConstant("Skill_InitialCooldown_Ratio", d.SkillInitialCooldownRatio),
                dotIntervalSeconds: data.GetConstant("Combat_DotInterval_Seconds", d.DotIntervalSeconds),
                skillDefaultProjectileSpeed: data.GetConstant("Skill_DefaultProjectileSpeed", d.SkillDefaultProjectileSpeed));
        }
    }
}
