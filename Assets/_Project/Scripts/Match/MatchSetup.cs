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

        // Assembly-resolved AI inputs (combat-ai spec §4.3 / §13, improvement I5)
        // — tuning constants and the two teams' tactics are read from static data
        // ONCE here and forwarded into every round's CombatSimulation, so the sim
        // tick never touches IGameDataProvider. The engagement distance is the
        // shared Tuning.EngageHoldMul (team-tactics §6 — no per-team stance).
        public CombatTuning Tuning = CombatTuning.Default;

        // team-tactics §7: Team0 = the battle draft's two slots (replaced between rounds by ApplyTactics, leader
        // kept), Team1 = the enemy preset's (fixed in v1). LeaderHeroId = each team's CURRENT leader (deck-leader §6):
        // the deck leader / the preset's LeaderSlot hero at assembly, a leader change in the 30 s window.
        public TeamTactics Team0Tactics = TeamTactics.None;
        public TeamTactics Team1Tactics = TeamTactics.None;
        public TeamTacticTuning TacticTuning = TeamTacticTuning.Default;

        // map-terrain §3.1/§4.5 — the match's immutable SimMap, handed to every round's CombatSimulation and to the
        // waypoint Normalize calls. = Build's map argument (MatchLauncher.Map, §6.2 ✅N7); null = open map.
        public SimMap Map;
    }
}
