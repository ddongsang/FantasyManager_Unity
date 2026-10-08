namespace FantasyManager.Match
{
    /// <summary>
    /// MatchLauncher.StartBattle guard (meta-ui spec §8.6), pure so it is tested: a battle
    /// starts at most once, and only from the Formation (Setup) phase — or from Booting on
    /// the _debugAutoStart path, which skips Setup.
    /// </summary>
    public sealed class BattleStartGate
    {
        public bool Started { get; private set; }

        public bool CanStart(MatchState state, bool debugAutoStart) =>
            !Started && (state == MatchState.Formation || (debugAutoStart && state == MatchState.Booting));

        public void MarkStarted() => Started = true;
    }
}
