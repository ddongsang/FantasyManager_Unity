namespace FantasyManager.Combat
{
    /// <summary>
    /// One team's two tactic slots + its current leader (team-tactics spec §1/§7, deck-leader §6) — assembly data,
    /// resolved once by MatchAssembler and handed to every round's CombatSimulation (MatchSetup.Team0Tactics /
    /// Team1Tactics). The round ctor derives the per-hero round multipliers and the round's LeaderSide from it;
    /// nothing here changes inside a round.
    /// LeaderHeroId = the team's CURRENT leader (deck-leader §6.2): at assembly the deck leader (player) / the preset's
    /// LeaderSlot hero (enemy); after the leader falls, the interim leader chosen in the 30 s window (§6.3,
    /// LeaderIsInterim = true). Filled for every team — it drives the leader effects AND, when Op == FocusFire, the
    /// FocusFire leader (team-tactics §3.4).
    /// </summary>
    public readonly struct TeamTactics
    {
        // Default tactics (team-tactics §10, ✅ Q-A): new preset, old save, collection path, invalid value.
        public const MoveTactic DefaultMove = MoveTactic.ForcedMarch;
        public const OpTactic DefaultOp = OpTactic.FocusFire;

        public readonly MoveTactic Move;
        public readonly OpTactic Op;
        public readonly string LeaderHeroId;
        public readonly bool LeaderIsInterim;   // deck-leader §6.3 — the leader was set in a 30 s window (view: silver crown)

        public TeamTactics(MoveTactic move, OpTactic op, string leaderHeroId = null, bool leaderIsInterim = false)
        {
            Move = move;
            Op = op;
            LeaderHeroId = leaderHeroId;
            LeaderIsInterim = leaderIsInterim;
        }

        /// <summary>No tactic at all — tests/experiments and the legacy sim ctors (bit-identical to pre-tactics).</summary>
        public static TeamTactics None => default;

        /// <summary>The default tactics with the given leader (§10).</summary>
        public static TeamTactics Default(string leaderHeroId = null) => new TeamTactics(DefaultMove, DefaultOp, leaderHeroId);

        /// <summary>Same leader (id AND interim flag), new slots (between-rounds apply, team-tactics §7.2).</summary>
        public TeamTactics WithSlots(MoveTactic move, OpTactic op) => new TeamTactics(move, op, LeaderHeroId, LeaderIsInterim);

        /// <summary>Same slots, new leader (deck-leader §6.3 interim leader).</summary>
        public TeamTactics WithLeader(string leaderHeroId, bool interim) => new TeamTactics(Move, Op, leaderHeroId, interim);

        public override string ToString() =>
            $"{Move}/{Op} (leader {LeaderHeroId ?? "-"}{(LeaderIsInterim ? ", interim" : string.Empty)})";
    }
}
