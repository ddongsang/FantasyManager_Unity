namespace FantasyManager.Combat
{
    /// <summary>
    /// Resolves a tactic slot's action into a target (combat-ai spec §7.4).
    /// v1 action = Attack only, via one of three target selectors
    /// (Nearest/LowestHP/HighestHP). No range filter (archive behavior): an
    /// out-of-range enemy is still a valid target — the hero moves in, then
    /// attacks.
    /// </summary>
    public static class ActionExecutor
    {
        public static HeroCombatant ResolveTarget(in TacticSlot slot, HeroCombatant self, ICombatContext ctx)
        {
            if (slot.ActionCategory != ActionCategory.Attack) return null;   // v1: Attack only
            return ctx.SelectEnemy(self, slot.ActionSelector);
        }
    }
}
