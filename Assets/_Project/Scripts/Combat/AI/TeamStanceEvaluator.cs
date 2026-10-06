using FantasyManager.Data;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Resolves a CombatStance to its engagement-distance multiplier (HoldMul)
    /// from TeamInstructionTable (combat-ai spec §6.3, team instruction v1).
    /// Stance is an engagement-distance lever, NOT a target-utility multiplier
    /// (design correction 2026-09-18): each hero (except Advance) engages at
    /// holdDist = AttackRange * HoldMul (§10). Assembly-time only (improvement
    /// I5): the result is stored in MatchSetup.Team{0,1}HoldMul and the sim only
    /// ever sees the float — zero table lookups per tick. Missing table/row ->
    /// 1.0 (graceful Balanced, e.g. project not re-imported yet).
    /// </summary>
    public static class TeamStanceEvaluator
    {
        public static float ResolveHoldMul(IGameDataProvider data, CombatStance stance)
        {
            string stanceName = stance.ToString();
            System.Collections.Generic.IReadOnlyList<TeamInstructionData> rows = data.GetRows<TeamInstructionData>(); // file order
            for (int i = 0; i < rows.Count; i++)
            {
                TeamInstructionData row = rows[i];
                if (row.Category == "CombatStance" && row.Value == stanceName)
                    return row.HoldMul;
            }

            return 1f;
        }
    }
}
