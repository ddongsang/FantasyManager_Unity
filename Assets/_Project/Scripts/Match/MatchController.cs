using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Meta;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Match Scene state machine + fixed-dt tick pump (match-flow spec §2,
    /// §4, §5). Speed only changes how much sim-dt gets pumped per frame —
    /// tick dt itself never changes, so 1x/2x/4x produce identical outcomes
    /// (determinism, spec §4.1 / sim-core §7.5-7.6, UE 2026-07-06 "배속
    /// 결정성" bug lesson).
    ///
    /// S6 (meta-ui §8.8): TacticEdit is the real edit window (MatchConfig.
    /// TacticEditSeconds, wall-clock). Edits arrive through ApplyPlayerTactics
    /// (TacticEdit only — rounds stay internally invariant) and the window ends
    /// through EndTacticEdit (준비 완료 or expiry, state-guarded). The battle draft
    /// handed to Begin is owned here (PlayerDraftCopy feeds the TacticEdit screen).
    /// </summary>
    public class MatchController : MonoBehaviour
    {
        // Tuning — view-only, sim-determinism-neutral (spec §12). Play Mode
        // edits are lost on Stop; re-enter the values in Edit mode to keep them.
        [SerializeField] private float _simToWorldScale = 0.01f;
        [SerializeField] private int _maxTicksPerFrame = 120; // ~4s worth at 30Hz — frame-drop death-spiral guard
        [SerializeField] private float _roundEndSettleSeconds = 1.5f;

        // (S6) The _tacticEditStubSeconds field was removed: the edit window now comes from
        // MatchConfig.TacticEditSeconds (ConstantTable Match_TacticEdit_Seconds, meta-ui §8.8).
        // (S5) The player stance debug field was removed; the combat stance itself is gone too
        // (team-tactics §6) — the team tactics come from the battle draft (DeckPresetData.MoveTactic /
        // OpTactic, parsed by MatchAssembler.Build in MatchLauncher.StartBattle — team-tactics §7.1).

        private MatchSetup _setup;
        private ISimObserver _observer;
        private List<HeroCombatant> _allCombatants;
        private float _tickInterval;
        private IGameDataProvider _data;      // TacticEdit re-resolution (ApplyTactics); null = edits refused
        private DeckPresetData _playerDraft;  // last applied battle draft (deep copy, Match-scene lifetime)
        private IMatchSettlement _settlement; // rewards-season §5.3: null = no settlement (test run / service missing)
        private bool _settled;                // once-per-match guard
        private MatchStatsCollector _statsCollector; // rewards-season §6: null = no stats (screen shows "—")
        private float _battleSeconds;         // Σ round sim Elapsed (spec §6.2)
        private int _roundsPlayed;            // rounds that actually ran to their end

        private CombatSimulation _sim;
        private int _roundIndex;
        private int _speed = 1;
        private float _accumulator;
        private float _stateTimer;

        public MatchState State { get; private set; } = MatchState.Booting;
        public int CurrentRound => _roundIndex;
        public int MaxRounds => _setup?.Config.MaxRounds ?? 0;
        public float SimToWorldScale => _simToWorldScale;
        public int Speed => _speed;

        /// <summary>
        /// Animation / projectile playback scale (hero-visuals §6.3): the match speed while the sim runs,
        /// 1x otherwise (TacticEdit / RoundEnd: the sim is paused, idle plays at normal speed).
        /// </summary>
        public float VisualTimeScale => State == MatchState.RoundInProgress ? _speed : 1f;

        public float RoundTimeRemaining =>
            _sim != null ? Mathf.Max(0f, _setup.Config.RoundLengthSeconds - _sim.Elapsed) : 0f;

        /// <summary>Seconds left in the current timed state — TacticEdit only (else 0). HUD polls it.</summary>
        public float StateTimeRemaining => State == MatchState.TacticEdit ? Mathf.Max(0f, _stateTimer) : 0f;

        public float Team0SurvivingHp => SumHp(0);
        public float Team1SurvivingHp => SumHp(1);

        /// <summary>Sum of Stats.MaxHp per team, computed once in Begin (verdict normalization, §8.10).</summary>
        public float Team0MaxHp { get; private set; }
        public float Team1MaxHp { get; private set; }

        /// <summary>Normalized-HP verdict for Team0 (meta-ui §8.10). Meaningful at MatchEnd.</summary>
        public MatchOutcome Outcome => MatchVerdict.Judge(Team0SurvivingHp, Team0MaxHp, Team1SurvivingHp, Team1MaxHp);

        /// <summary>
        /// Settlement result (rewards-season §5.3) — set right BEFORE State becomes MatchEnd, so it is
        /// ready whenever MatchEnd is observed. null = not settled (test run, service missing, or failure).
        /// </summary>
        public MatchSettlementResult Settlement { get; private set; }

        /// <summary>Direct Play of the Match scene (no lobby request) — never settles (Q4 = A). Result-screen reason.</summary>
        public bool IsTestRun { get; private set; }

        /// <summary>
        /// Display statistics (rewards-season §6), built once at MatchEnd right after settlement and
        /// before State becomes MatchEnd. null = no collector was given to Begin (or not at MatchEnd yet).
        /// </summary>
        public MatchStatsSnapshot Stats { get; private set; }

        /// <summary>
        /// Booting → Formation (meta-ui §8.6): the pre-battle Setup phase. MatchEntry polls
        /// State and pushes FormationScreen(Setup); nothing is pumped while in Formation.
        /// Only valid from Booting (returns false otherwise — e.g. a second call).
        /// </summary>
        public bool EnterFormation()
        {
            if (State != MatchState.Booting)
            {
                Log.Warn($"MatchController.EnterFormation ignored in state {State}.");
                return false;
            }
            SetState(MatchState.Formation);
            return true;
        }

        // Called once by MatchLauncher after Team0/Team1 + views are spawned
        // (spec §14.1). observer is forwarded into every round's
        // CombatSimulation unchanged. data + playerDraft (S6, optional) enable
        // TacticEdit: without data, ApplyPlayerTactics refuses (Warn + false).
        // settlement (rewards-season §5.3): called exactly once on the MatchEnd transition; null = no
        // settlement. isTestRun marks a direct-Play run (MatchLauncher passes null settlement then).
        // One match per controller: only valid from Booting / Formation (else Warn + false), and the
        // _settled guard is never re-armed — a second Begin after MatchEnd can never settle again.
        public bool Begin(MatchSetup setup, ISimObserver observer, IGameDataProvider data = null,
            DeckPresetData playerDraft = null, IMatchSettlement settlement = null, bool isTestRun = false,
            MatchStatsCollector statsCollector = null)
        {
            if (State != MatchState.Booting && State != MatchState.Formation)
            {
                Log.Warn($"MatchController.Begin ignored in state {State} (one match per controller).");
                return false;
            }

            _setup = setup;
            _observer = observer;
            _data = data;
            _playerDraft = playerDraft?.DeepCopy();
            _settlement = settlement;
            Settlement = null;
            IsTestRun = isTestRun;
            _statsCollector = statsCollector; // the same collector is also part of the observer handed to every round
            Stats = null;
            _battleSeconds = 0f;
            _roundsPlayed = 0;
            _allCombatants = new List<HeroCombatant>(setup.Team0.Count + setup.Team1.Count);
            _allCombatants.AddRange(setup.Team0);
            _allCombatants.AddRange(setup.Team1);
            _tickInterval = setup.Config.TickInterval;
            Team0MaxHp = SumMaxHp(setup.Team0);
            Team1MaxHp = SumMaxHp(setup.Team1);

            LeaderAutoReplaced = false;
            _roundIndex = 0;
            StartRound(_roundIndex);
            return true;
        }

        public void SetSpeed(int speed) => _speed = Mathf.Max(1, speed);

        /// <summary>Deep copy of the last applied battle draft (null when Begin got none). TacticEdit screen input.</summary>
        public DeckPresetData PlayerDraftCopy() => _playerDraft?.DeepCopy();

        /// <summary>
        /// A team's CURRENT tactics (team-tactics §9): read live from MatchSetup — the TacticEdit window's
        /// ApplyTactics replaces Team0Tactics there. Read-only view input; TeamTactics.None before Begin.
        /// </summary>
        public TeamTactics TacticsOf(int teamId) =>
            _setup == null ? TeamTactics.None : teamId == 0 ? _setup.Team0Tactics : _setup.Team1Tactics;

        /// <summary>The resolved tactic tuning of this match (Default before Begin) — read-only view input (status icons, §9.2).</summary>
        public TeamTacticTuning TacticTuning => _setup == null ? TeamTacticTuning.Default : _setup.TacticTuning;

        /// <summary>Both teams' combatants (null before Begin) — the roster the sim's tactic sums scan (status icons, §9.2).</summary>
        public IReadOnlyList<HeroCombatant> AllCombatants => _allCombatants;

        /// <summary>The match's SimMap (null = open map — map-terrain §4.5/§6.2; also null before Begin). Read-only view input (route lines).</summary>
        public SimMap Map => _setup?.Map;

        /// <summary>A team's combatant list (null before Begin) — read-only view input (leader / dead count, §9).</summary>
        public IReadOnlyList<HeroCombatant> TeamOf(int teamId) =>
            _setup == null ? null : teamId == 0 ? _setup.Team0 : _setup.Team1;

        // ── Deck leader (deck-leader §6.2/§6.3) — read-only view input + the SetLeader command ──

        /// <summary>A team's CURRENT leader id (null before Begin) — deck-leader §6.2.</summary>
        public string LeaderIdOf(int teamId) => TacticsOf(teamId).LeaderHeroId;

        /// <summary>
        /// This round's leader side (leader alive at round start + trait; empty before Begin / between matches) — the
        /// status-icon row's leader input (§8.3.1). Valid during RoundInProgress; afterwards it still describes the
        /// round just played.
        /// </summary>
        public LeaderSide RoundLeaderSide(int teamId) => _sim != null ? _sim.LeaderSideOf(teamId) : default;

        /// <summary>
        /// The hero this round's <paramref name="teamId"/> leader has marked (MarkHighestHp, hero-roster §10.6); null
        /// without a mark or before the first round. Read-only — check <see cref="RoundLeaderSide"/>.IsActive for life.
        /// </summary>
        public HeroCombatant RoundLeaderMark(int teamId) => _sim != null ? _sim.LeaderMarkOf(teamId) : null;

        /// <summary>
        /// The sim's round time at the start of its last-run tick (CombatSimulation.TickStartElapsed) — the OpeningRush
        /// clock the status-icon row feeds the leader-aware rules (§8.3.1). 0 before the first round. Read-only.
        /// </summary>
        public float RoundTickStartElapsed => _sim != null ? _sim.TickStartElapsed : 0f;

        /// <summary>
        /// §6.3 — Team0's leader had fallen when the current 30 s window opened and was replaced automatically
        /// (AutoLeader). Reset to false at every window entry; read-only (the formation screen toasts once).
        /// </summary>
        public bool LeaderAutoReplaced { get; private set; }

        /// <summary>
        /// §6.3 — names Team0's leader. Only in TacticEdit and only for a LIVING Team0 hero (a living leader may be
        /// replaced; any number of times). The current leader again → true, nothing changes. Anything else (outside
        /// the window, dead / enemy / unknown / empty id) → false, nothing changes.
        /// </summary>
        public bool SetLeader(string heroId)
        {
            if (State != MatchState.TacticEdit || string.IsNullOrEmpty(heroId)) return false;
            HeroCombatant hero = FindIn(_setup.Team0, heroId);
            if (hero == null || !hero.IsAlive) return false;
            if (_setup.Team0Tactics.LeaderHeroId == heroId) return true;

            MatchAssembler.SetLeader(_setup, 0, heroId);
            Log.Match($"MatchController: leader set — {heroId}.");
            return true;
        }

        /// <summary>
        /// Applies an edited draft to Team0 (meta-ui §8.8) — TacticEdit only; any other state
        /// is ignored (false), so a round's AI is invariant while it runs. Re-resolution =
        /// MatchAssembler.ApplyTactics (same resolvers as assembly); the next round's sim reads
        /// it. On success the stored draft becomes a deep copy of <paramref name="draft"/>.
        /// </summary>
        public bool ApplyPlayerTactics(DeckPresetData draft)
        {
            if (State != MatchState.TacticEdit || draft == null) return false;
            if (_data == null)
            {
                Log.Warn("MatchController.ApplyPlayerTactics: no IGameDataProvider (Begin got none) — edit ignored.");
                return false;
            }
            if (!MatchAssembler.ApplyTactics(_data, _setup, draft)) return false;
            ApplyPlayerWaypoints(draft);

            _playerDraft = draft.DeepCopy();
            Log.Match($"MatchController: player tactics applied for round {_roundIndex + 2} " +
                $"(draft {draft.MoveTactic}/{draft.OpTactic} -> team tactics {_setup.Team0Tactics}).");
            return true;
        }

        /// <summary>
        /// Ends the TacticEdit window (준비 완료 or expiry — both paths come here) and starts the
        /// next round. Guarded: outside TacticEdit → false silently, so 준비 완료 + expiry in the
        /// same frame can never advance twice (UE match-ui §14.12).
        /// </summary>
        public bool EndTacticEdit()
        {
            if (State != MatchState.TacticEdit) return false;

            // deck-leader §6.3 — nothing leader-related here: the window entry already settled a living leader.
            AdvanceToNextRound();
            return true;
        }

        // map-terrain §4.4 — the window's waypoints → next round: each LIVING Team0 hero matched by HeroId (first entry
        // wins on a duplicate, ApplyTactics parity) gets Pending = Normalize(draft value); a dead hero gets none.
        // _setup.Map = the loaded match map (null = open map, §4.5/§6.2).
        private void ApplyPlayerWaypoints(DeckPresetData draft)
        {
            List<LineupEntryData> entries = draft.Heroes;
            if (entries == null || _setup.Team0 == null) return;

            for (int i = 0; i < entries.Count; i++)
            {
                LineupEntryData entry = entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.HeroId) || IsDuplicateHeroBefore(entries, i)) continue;

                HeroCombatant hero = FindIn(_setup.Team0, entry.HeroId);
                if (hero == null) continue;
                if (!hero.IsAlive)
                {
                    hero.PendingWaypoints.Clear();
                    continue;
                }
                hero.PendingWaypoints = WaypointRules.Normalize(entry.Waypoints, _setup.Map, 0, _setup.Tuning, hero.HeroId);
            }
        }

        private static bool IsDuplicateHeroBefore(List<LineupEntryData> entries, int index)
        {
            string id = entries[index].HeroId;
            for (int j = 0; j < index; j++)
            {
                if (entries[j] != null && entries[j].HeroId == id) return true;
            }
            return false;
        }

        // map-terrain §4.4 — TacticEdit entry: the stored draft's waypoints are all cleared, so the screen starts with no
        // points and a round the player does not route runs without one. The draft is a deep copy — the preset is untouched.
        private void ClearDraftWaypoints()
        {
            List<LineupEntryData> entries = _playerDraft?.Heroes;
            if (entries == null) return;
            for (int i = 0; i < entries.Count; i++)
            {
                LineupEntryData entry = entries[i];
                if (entry == null) continue;
                if (entry.Waypoints == null) entry.Waypoints = new List<WaypointData>();
                else entry.Waypoints.Clear();
            }
        }

        // deck-leader §6.3 — on TacticEdit entry, both teams: leader dead (or no leader id — debug path) → the
        // automatic leader now. Team0 raises LeaderAutoReplaced (reset every entry) for the screen's one toast.
        private void OpenLeaderWindow()
        {
            LeaderAutoReplaced = false;
            for (int teamId = 0; teamId <= 1; teamId++)
            {
                List<HeroCombatant> team = teamId == 0 ? _setup.Team0 : _setup.Team1;
                TeamTactics tactics = teamId == 0 ? _setup.Team0Tactics : _setup.Team1Tactics;
                if (IsLeaderAlive(team, tactics.LeaderHeroId)) continue;

                string auto = LeaderRules.AutoLeader(team);
                if (auto == null) continue;
                MatchAssembler.SetLeader(_setup, teamId, auto);
                if (teamId == 0) LeaderAutoReplaced = true;
                Log.Match($"MatchController: team {teamId} leader down — auto leader {auto}.");
            }
        }

        private static bool IsLeaderAlive(List<HeroCombatant> team, string leaderId)
        {
            HeroCombatant leader = FindIn(team, leaderId);
            return leader != null && leader.IsAlive;
        }

        private static HeroCombatant FindIn(List<HeroCombatant> team, string heroId)
        {
            if (team == null || string.IsNullOrEmpty(heroId)) return null;
            for (int i = 0; i < team.Count; i++)
            {
                if (team[i] != null && team[i].HeroId == heroId) return team[i];
            }
            return null;
        }

        private void Update() => Step(Time.deltaTime);

        // Frame body (internal = EditMode test seam: no player loop in EditMode). dt =
        // wall-clock frame time; the sim itself only ever advances in fixed ticks.
        internal void Step(float dt)
        {
            switch (State)
            {
                case MatchState.RoundInProgress:
                    PumpRound(dt);
                    break;
                case MatchState.RoundEnd:
                    _stateTimer -= dt;
                    if (_stateTimer <= 0f) OnRoundEndSettled();
                    break;
                case MatchState.TacticEdit:
                    _stateTimer -= dt; // wall-clock: speed-independent (UE parity)
                    if (_stateTimer <= 0f) EndTacticEdit(); // expiry = auto-confirm; edits were applied live
                    break;
                // Booting / Formation / MatchEnd: nothing to pump.
            }
        }

        private void StartRound(int roundIndex)
        {
            CombatRng rng = CombatRng.ForRound(_setup.MatchSeed, roundIndex);
            // New CombatSimulation, SAME combatants list every round -> HP/death/
            // position carry over; the ctor resets ONLY AI runtime state
            // (combat-ai §11.4). Tuning + team tactics were resolved at assembly and carried on
            // MatchSetup (spec §13, team-tactics §7); TacticEdit may have replaced Team0's
            // TacticSlots/Role/Team0Tactics between rounds (§8.8). The engagement distance is the
            // shared EngageHoldMul for both teams (team-tactics §6); the ctor computes this round's
            // tactic factors (§7.3).
            // Equal-speed cross-team order / tie winner: a seed coin that flips every round, separate from the
            // round stream (combat-sim-core §6.8 rule 2).
            float hold = _setup.Tuning.EngageHoldMul;
            _sim = new CombatSimulation(_allCombatants, rng, _tickInterval, _setup.Config.RoundLengthSeconds,
                _observer, hold, hold, _setup.Tuning, _setup.Team0Tactics, _setup.Team1Tactics, _setup.TacticTuning,
                CombatRng.TieFirstTeam(_setup.MatchSeed, roundIndex), map: _setup.Map); // map-terrain §4.5 — the same SimMap every round (null = open map)
            // (the ctor moves each hero's PendingWaypoints into its round route and clears them, §4.1)
            // deck-leader §8.6 — the round's Team0 leader (alive at round start) gets a result-screen row.
            _statsCollector?.NoteRoundLeader(_sim.LeaderSideOf(0).Leader);
            _accumulator = 0f;
            SetState(MatchState.RoundInProgress);
            Log.Match($"MatchController: round {roundIndex + 1}/{_setup.Config.MaxRounds} start.");
        }

        // Frame pump (spec §4.1) — dt is fixed; _speed only scales how fast
        // the accumulator fills, i.e. how many Ticks happen this frame.
        private void PumpRound(float frameDt)
        {
            _accumulator += frameDt * _speed;
            int pumped = 0;
            while (_accumulator >= _tickInterval && pumped < _maxTicksPerFrame)
            {
                bool ended = _sim.Tick();
                _accumulator -= _tickInterval;
                pumped++;
                if (ended)
                {
                    OnRoundEnded();
                    break;
                }
            }
            // Excess accumulator carries to next frame -> a frame drop only
            // slows spectating, never changes the outcome (spec §4.1).
        }

#if UNITY_EDITOR
        /// <summary>
        /// Dev tooling (DebugMatch "End Round Now", first-playable §8): ends the running round
        /// with the current HP and takes the normal round-end path (rounds 1–2 → TacticEdit,
        /// last round → MatchEnd + settlement). False outside RoundInProgress.
        /// </summary>
        internal bool DebugEndRound()
        {
            if (State != MatchState.RoundInProgress || _sim == null || !_sim.ForceEnd()) return false;
            OnRoundEnded();
            return true;
        }
#endif

        private void OnRoundEnded()
        {
            _battleSeconds += _sim.Result.ElapsedSeconds; // spec §6.2: sim seconds, speed independent
            _roundsPlayed++;
            _stateTimer = _roundEndSettleSeconds;
            SetState(MatchState.RoundEnd);
            Log.Match($"MatchController: round {_roundIndex + 1} ended, reason={_sim.Result.Reason}, " +
                $"team0Hp={_sim.Result.Team0SurvivingHp:F0}, team1Hp={_sim.Result.Team1SurvivingHp:F0}.");
        }

        private void OnRoundEndSettled()
        {
            bool teamWiped = _sim.Result.Reason == RoundEndReason.TeamWiped;
            bool lastRound = _roundIndex + 1 >= _setup.Config.MaxRounds;

            if (teamWiped || lastRound)
            {
                SettleOnce(); // rewards-season §5.3: BEFORE the MatchEnd transition
                Stats = _statsCollector?.Snapshot(_battleSeconds, _roundsPlayed, MaxRounds); // §6.3: after settle, before MatchEnd
                SetState(MatchState.MatchEnd);
                Log.Match($"MatchController: match end (teamWiped={teamWiped}, lastRound={lastRound}, " +
                    $"outcome={Outcome}).");
                return;
            }

            _stateTimer = _setup.Config.TacticEditDuration; // <=0 data → default window (MatchConfig guard)
            OpenLeaderWindow(); // deck-leader §6.3 — right before entering TacticEdit
            ClearDraftWaypoints(); // map-terrain §4.4 — the window starts with no waypoints
            SetState(MatchState.TacticEdit);
        }

        // Exactly once per match (_settled guard). A settlement exception is logged and the match
        // still ends (Settlement stays null) — the UI must never be stuck in RoundEnd.
        private void SettleOnce()
        {
            if (_settled) return;
            _settled = true;

            if (_settlement == null)
            {
                Settlement = null;
                Log.Info($"MatchController: no settlement ({(IsTestRun ? "test run — direct Play" : "settlement service missing")}).");
                return;
            }

            var input = new MatchSettlementInput(Team0SurvivingHp, Team0MaxHp, Team1SurvivingHp, Team1MaxHp,
                IsTeamWiped(0), IsTeamWiped(1));
            try
            {
                Settlement = _settlement.Settle(input);
            }
            catch (Exception e)
            {
                Settlement = null;
                Log.Error($"MatchController: settlement failed — match ends without a result. {e}");
            }
        }

        // Every member of the team is dead. An empty team (broken data) is NOT a wipe — no bonus/penalty from absence.
        private bool IsTeamWiped(int teamId)
        {
            if (_allCombatants == null) return false;
            bool any = false;
            for (int i = 0; i < _allCombatants.Count; i++)
            {
                HeroCombatant c = _allCombatants[i];
                if (c.TeamId != teamId) continue;
                if (c.IsAlive) return false;
                any = true;
            }
            return any;
        }

        private void AdvanceToNextRound()
        {
            _roundIndex++;
            StartRound(_roundIndex); // positions/HP/death carry over — no reset (spec §5.2)
        }

        private void SetState(MatchState next)
        {
            Log.Match($"MatchController: {State} -> {next}");
            State = next;
        }

        private float SumHp(int teamId)
        {
            if (_allCombatants == null) return 0f;
            float sum = 0f;
            foreach (HeroCombatant c in _allCombatants)
            {
                if (c.TeamId == teamId) sum += c.CurrentHp;
            }
            return sum;
        }

        private static float SumMaxHp(List<HeroCombatant> team)
        {
            float sum = 0f;
            for (int i = 0; i < team.Count; i++) sum += team[i].Stats.MaxHp;
            return sum;
        }
    }
}
