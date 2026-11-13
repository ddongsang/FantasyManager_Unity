namespace FantasyManager.Combat
{
    /// <summary>
    /// One team's two tactic slots (team-tactics spec §1/§7) — assembly data, resolved once by MatchAssembler and
    /// handed to every round's CombatSimulation (MatchSetup.Team0Tactics / Team1Tactics). The round ctor derives
    /// the per-hero round multipliers from it; nothing here changes inside a round.
    /// LeaderHeroId = the FocusFire leader (v1: the team's first assembled hero, §7.1) — filled for every team so
    /// a between-rounds switch to FocusFire has a leader; only read when Op == FocusFire.
    /// </summary>
    public readonly struct TeamTactics
    {
        // Default tactics (team-tactics §10, ✅ Q-A): new preset, old save, collection path, invalid value.
        public const MoveTactic DefaultMove = MoveTactic.ForcedMarch;
        public const OpTactic DefaultOp = OpTactic.FocusFire;

        public readonly MoveTactic Move;
        public readonly OpTactic Op;
        public readonly string LeaderHeroId;

        public TeamTactics(MoveTactic move, OpTactic op, string leaderHeroId = null)
        {
            Move = move;
            Op = op;
            LeaderHeroId = leaderHeroId;
        }

        /// <summary>No tactic at all — tests/experiments and the legacy sim ctors (bit-identical to pre-tactics).</summary>
        public static TeamTactics None => default;

        /// <summary>The default tactics with the given leader (§10).</summary>
        public static TeamTactics Default(string leaderHeroId = null) => new TeamTactics(DefaultMove, DefaultOp, leaderHeroId);

        /// <summary>Same leader, new slots (between-rounds apply, §7.2).</summary>
        public TeamTactics WithSlots(MoveTactic move, OpTactic op) => new TeamTactics(move, op, LeaderHeroId);

        public override string ToString() => $"{Move}/{Op} (leader {LeaderHeroId ?? "-"})";
    }
}
