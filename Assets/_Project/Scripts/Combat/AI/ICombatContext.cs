using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Read-only view of the running sim handed to the static AI evaluators
    /// (combat-ai spec §5.1). Implemented by CombatSimulation. Deliberately
    /// does NOT expose Elapsed / any absolute clock: recency and lock are
    /// per-combatant countdown timers (improvement I4), so the AI never
    /// depends on wall time. Query methods iterate the shared combatant list
    /// in place (no List allocation) to honor the hot-path no-alloc rule.
    /// </summary>
    public interface ICombatContext
    {
        IReadOnlyList<HeroCombatant> Combatants { get; }        // processing-order, both teams

        float HoldMulOf(int teamId);                            // engage-distance mul (§10); game path = Tuning.EngageHoldMul for both (team-tactics §6)
        CombatTuning Tuning { get; }                            // assembly-resolved constants (§13, I5)
        int TieFirstTeam { get; }                               // combat-sim-core §6.8 — cross-team tie winner (0/1), fixed per round;
                                                                //   pass to CombatSimulation.IsTieBreakLess for hero-pick ties

        HeroCombatant NearestEnemy(HeroCombatant self);
        HeroCombatant NearestAliveAlly(HeroCombatant self);     // excludes Self
        HeroCombatant SelectEnemy(HeroCombatant self, TargetSelector sel);  // Nearest/LowestHP/HighestHP
    }
}
