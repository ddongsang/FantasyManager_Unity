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

        // combat-baseline §7 — trailing optional ctor params as well.
        public readonly float ActionMoveLockSeconds;        // Combat_Action_MoveLock_Seconds (no movement after an attack/cast, §2)
        public readonly float BackpedalSpeedMul;            // Combat_Backpedal_SpeedMul (Retreat back-off speed factor, §3)
        public readonly float ArenaHalfX;                   // Combat_Arena_HalfX (sim bound |X| <= this, §4)
        public readonly float ArenaHalfY;                   // Combat_Arena_HalfY (sim bound |Y| <= this, §4)

        // combat-baseline §12.4 — hit stun (trailing optional ctor params as well).
        public readonly float HitStunMeleeSeconds;          // Combat_HitStun_Melee_Seconds (stun from a melee attacker's hit)
        public readonly float HitStunRangedSeconds;         // Combat_HitStun_Ranged_Seconds (stun from a ranged attacker's hit)

        // team-tactics §6 (✅ Q15) — the engagement-distance factor (holdDist = AttackRange × this) is a constant
        // shared by both teams now that the combat stance is gone. The game path (MatchController) passes it as both
        // CombatSimulation hold args; the per-team hold ctor args stay as a test seam. Trailing optional ctor param.
        public readonly float EngageHoldMul;                // Combat_EngageHoldMul

        // map-terrain §2.2 — terrain / path finding (trailing optional ctor params as well). Consumers apply the same
        // defensive default as ArenaHalfX (a non-positive cell size / a negative radius → the default), see MapFactory.
        public readonly float NavCellSize;                  // Combat_Nav_CellSize (nav grid cell size, sim units)
        public readonly float HeroRadius;                   // Combat_Hero_Radius (shared hero radius — obstacle inflation / push-out)
        public readonly float RouteArriveRadius;            // Combat_Route_ArriveRadius (waypoint arrival distance, M4)

        // hero-roster §4.4/§4.11 — movement-skill destinations (trailing optional ctor params as well).
        // Consumers apply the ArenaHalfX defensive default (<= 0 / NaN → the Default* value) — CombatSimulation ctor.
        public readonly float LeapLandOffset;               // Skill_Leap_LandOffset (Leap lands this far short of the target)
        public readonly float BlinkBehindOffset;            // Skill_Blink_BehindOffset (Blink lands this far beyond the target)

        // Spec §2.3 fallback values (shared by the ctor defaults, Default and Resolve).
        public const float DefaultSkillInitialCooldownRatio = 0.5f;
        public const float DefaultDotIntervalSeconds = 0.5f;
        public const float DefaultSkillProjectileSpeed = 1000f;

        // combat-baseline §7 fallback values. TODO: provisional (combat-baseline Q3 — re-tune after the
        // team-tactics lever prototype).
        public const float DefaultActionMoveLockSeconds = 0.6f; // 0.4 -> 0.6 (combat-baseline §13.2, 2026-11-10)
        public const float DefaultBackpedalSpeedMul = 0.6f;
        public const float DefaultArenaHalfX = 1100f;
        public const float DefaultArenaHalfY = 700f;

        // combat-baseline §12.4 fallback values. TODO: provisional (measured in §12.3 — re-tune after the
        // team-tactics lever prototype / Play Mode feel check, ⏸ Q6).
        public const float DefaultHitStunMeleeSeconds = 0.25f;
        public const float DefaultHitStunRangedSeconds = 0.1f;

        // team-tactics §2.3 — the old Balanced stance value, the measurement baseline (TODO: provisional).
        public const float DefaultEngageHoldMul = 0.85f;

        // map-terrain §2.2 fallback values. TODO: provisional (re-tune after the M3 grey-box measurement).
        public const float DefaultNavCellSize = 50f;        // 2200 × 1400 arena → 44 × 28 cells
        public const float DefaultHeroRadius = 40f;         // design Q10 — one radius for every hero
        public const float DefaultRouteArriveRadius = 10f;

        // hero-roster §4.11 fallback values. TODO: provisional (⏸Q5 — R6 measurement).
        public const float DefaultLeapLandOffset = 100f;
        public const float DefaultBlinkBehindOffset = 100f;

        public CombatTuning(float reactionTimeoutSeconds,
            float slotWeightBase, float slotWeightStep, float slotWeightMin, float roleWeight,
            float holdLineOffset, float flankOffset, float holdHysteresis,
            float skillInitialCooldownRatio = DefaultSkillInitialCooldownRatio,
            float dotIntervalSeconds = DefaultDotIntervalSeconds,
            float skillDefaultProjectileSpeed = DefaultSkillProjectileSpeed,
            float actionMoveLockSeconds = DefaultActionMoveLockSeconds,
            float backpedalSpeedMul = DefaultBackpedalSpeedMul,
            float arenaHalfX = DefaultArenaHalfX,
            float arenaHalfY = DefaultArenaHalfY,
            float hitStunMeleeSeconds = DefaultHitStunMeleeSeconds,
            float hitStunRangedSeconds = DefaultHitStunRangedSeconds,
            float engageHoldMul = DefaultEngageHoldMul,
            float navCellSize = DefaultNavCellSize,
            float heroRadius = DefaultHeroRadius,
            float routeArriveRadius = DefaultRouteArriveRadius,
            float leapLandOffset = DefaultLeapLandOffset,
            float blinkBehindOffset = DefaultBlinkBehindOffset)
        {
            LeapLandOffset = leapLandOffset;
            BlinkBehindOffset = blinkBehindOffset;
            ReactionTimeoutSeconds = reactionTimeoutSeconds;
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
            ActionMoveLockSeconds = actionMoveLockSeconds;
            BackpedalSpeedMul = backpedalSpeedMul;
            ArenaHalfX = arenaHalfX;
            ArenaHalfY = arenaHalfY;
            HitStunMeleeSeconds = hitStunMeleeSeconds;
            HitStunRangedSeconds = hitStunRangedSeconds;
            EngageHoldMul = engageHoldMul;
            NavCellSize = navCellSize;
            HeroRadius = heroRadius;
            RouteArriveRadius = routeArriveRadius;
        }

        // Spec §13 defaults — used by direct-construction sim callers (tests,
        // role-less scenarios) and as the per-key fallback in Resolve().
        public static CombatTuning Default => new CombatTuning(
            reactionTimeoutSeconds: 5f,
            slotWeightBase: 1.5f,
            slotWeightStep: -0.1f,
            slotWeightMin: 0.1f,
            roleWeight: 1f,
            holdLineOffset: 200f,
            flankOffset: 300f,
            holdHysteresis: 0.9f,
            skillInitialCooldownRatio: DefaultSkillInitialCooldownRatio,
            dotIntervalSeconds: DefaultDotIntervalSeconds,
            skillDefaultProjectileSpeed: DefaultSkillProjectileSpeed,
            actionMoveLockSeconds: DefaultActionMoveLockSeconds,
            backpedalSpeedMul: DefaultBackpedalSpeedMul,
            arenaHalfX: DefaultArenaHalfX,
            arenaHalfY: DefaultArenaHalfY,
            hitStunMeleeSeconds: DefaultHitStunMeleeSeconds,
            hitStunRangedSeconds: DefaultHitStunRangedSeconds,
            engageHoldMul: DefaultEngageHoldMul,
            navCellSize: DefaultNavCellSize,
            heroRadius: DefaultHeroRadius,
            routeArriveRadius: DefaultRouteArriveRadius,
            leapLandOffset: DefaultLeapLandOffset,
            blinkBehindOffset: DefaultBlinkBehindOffset);

        // Assembly-time resolve from static data (spec §13). Every key falls
        // back to its Default value, so a project that hasn't re-imported the
        // new ConstantTable rows still assembles cleanly.
        public static CombatTuning Resolve(IGameDataProvider data)
        {
            CombatTuning d = Default;
            return new CombatTuning(
                reactionTimeoutSeconds: data.GetConstant("Combat_Reaction_Timeout_Seconds", d.ReactionTimeoutSeconds),
                slotWeightBase: data.GetConstant("Tactic_Slot_Weight_Base", d.SlotWeightBase),
                slotWeightStep: data.GetConstant("Tactic_Slot_Weight_Step", d.SlotWeightStep),
                slotWeightMin: data.GetConstant("Tactic_Slot_Weight_Min", d.SlotWeightMin),
                roleWeight: data.GetConstant("Combat_RoleWeight", d.RoleWeight),
                holdLineOffset: data.GetConstant("Combat_HoldLine_Offset", d.HoldLineOffset),
                flankOffset: data.GetConstant("Combat_Flank_Offset", d.FlankOffset),
                holdHysteresis: data.GetConstant("Combat_Hold_Hysteresis", d.HoldHysteresis),
                skillInitialCooldownRatio: data.GetConstant("Skill_InitialCooldown_Ratio", d.SkillInitialCooldownRatio),
                dotIntervalSeconds: data.GetConstant("Combat_DotInterval_Seconds", d.DotIntervalSeconds),
                skillDefaultProjectileSpeed: data.GetConstant("Skill_DefaultProjectileSpeed", d.SkillDefaultProjectileSpeed),
                actionMoveLockSeconds: data.GetConstant("Combat_Action_MoveLock_Seconds", d.ActionMoveLockSeconds),
                backpedalSpeedMul: data.GetConstant("Combat_Backpedal_SpeedMul", d.BackpedalSpeedMul),
                arenaHalfX: data.GetConstant("Combat_Arena_HalfX", d.ArenaHalfX),
                arenaHalfY: data.GetConstant("Combat_Arena_HalfY", d.ArenaHalfY),
                hitStunMeleeSeconds: data.GetConstant("Combat_HitStun_Melee_Seconds", d.HitStunMeleeSeconds),
                hitStunRangedSeconds: data.GetConstant("Combat_HitStun_Ranged_Seconds", d.HitStunRangedSeconds),
                engageHoldMul: data.GetConstant("Combat_EngageHoldMul", d.EngageHoldMul),
                navCellSize: data.GetConstant("Combat_Nav_CellSize", d.NavCellSize),
                heroRadius: data.GetConstant("Combat_Hero_Radius", d.HeroRadius),
                routeArriveRadius: data.GetConstant("Combat_Route_ArriveRadius", d.RouteArriveRadius),
                leapLandOffset: data.GetConstant("Skill_Leap_LandOffset", d.LeapLandOffset),
                blinkBehindOffset: data.GetConstant("Skill_Blink_BehindOffset", d.BlinkBehindOffset));
        }
    }
}
