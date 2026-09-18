namespace FantasyManager.Combat
{
    /// <summary>
    /// One assembled tactic slot (combat-ai spec §3.2). Improvement I3: the
    /// condition/action enum columns are resolved ONCE at assembly (see
    /// CombatantFactory.LoadAiData) and baked in here, so the per-tick
    /// evaluators read cached enums only — no IGameDataProvider lookup, no
    /// reflection in the sim. Value type (struct) — passed by <c>in</c> to the
    /// evaluators, no per-tick allocation.
    /// </summary>
    public struct TacticSlot
    {
        public int SlotIndex;

        // Condition (resolved at assembly)
        public int ConditionId;                 // 0 = always satisfied
        public ConditionCategory ConditionCategory;
        public Comparator ConditionComparator;
        public TacticTarget ConditionTarget;
        public int ConditionParam;              // HP = percent (0..100); Distance = meters (spec §7.3, x100 to sim units)

        // Action (resolved at assembly)
        public int ActionId;
        public ActionCategory ActionCategory;
        public TargetSelector ActionSelector;

        // Meta
        public bool Enabled;
        public float UtilityScore;              // v1 CSV value
    }

    /// <summary>
    /// Assembled 3-axis role assignment (combat-ai spec §3.2). Set at assembly
    /// from DefaultHeroRoleTable (player) or the enemy preset slot (override);
    /// immutable across rounds (spec §11.4). Value type.
    /// </summary>
    public struct HeroRoleAssignment
    {
        public PositionBehavior Position;
        public TargetPriority Target;
        public ReactionPattern Reaction;

        public HeroRoleAssignment(PositionBehavior position, TargetPriority target, ReactionPattern reaction)
        {
            Position = position;
            Target = target;
            Reaction = reaction;
        }
    }
}
