namespace FantasyManager.Combat
{
    /// <summary>
    /// Why a round ended (combat-sim-core spec §6.4). Small enum, tightly
    /// coupled to RoundResult — kept in the same file rather than a shared
    /// Combat enums file (CLAUDE.md enum-grouping rule allows inlining a
    /// small enum into its owning type when tightly coupled).
    /// </summary>
    public enum RoundEndReason
    {
        TimeExpired,
        TeamWiped,
        Forced, // ForceEnd() — dev tooling only (first-playable §8); never produced by Tick()
    }

    /// <summary>
    /// Outcome of one CombatSimulation.RunToEnd() (combat-sim-core spec §6.4).
    /// WinningTeam/HP sums are test/debug convenience values only — the
    /// authoritative match outcome (score, wipe bonus, normalization) is
    /// 10단계's job.
    /// </summary>
    public struct RoundResult
    {
        public RoundEndReason Reason;
        public float ElapsedSeconds;
        public int TickCount;
        public float Team0SurvivingHp;
        public float Team1SurvivingHp;
        public int WinningTeam; // 0/1, -1 = tie
    }
}
