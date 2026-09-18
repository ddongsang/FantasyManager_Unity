using System.Collections.Generic;
using FantasyManager.Combat;

namespace FantasyManager.Match
{
    /// <summary>
    /// Output of MatchAssembler.Build (match-flow spec §3.1) — everything
    /// MatchController needs to run a match. No reset-position snapshot by
    /// design: HeroCombatant.Position IS the live position, carried between
    /// rounds without reset (spec §5.2) — the initial coordinates baked in
    /// here are only ever read once, at round-0 spawn.
    /// </summary>
    public class MatchSetup
    {
        public List<HeroCombatant> Team0; // player
        public List<HeroCombatant> Team1; // enemy
        public int MatchSeed;
        public MatchConfig Config;
    }
}
