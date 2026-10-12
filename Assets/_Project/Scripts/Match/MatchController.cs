using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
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
        // (S5) The player stance debug field was removed: the stance now comes from the
        // battle draft (DeckPresetData.TeamStance, parsed by MatchAssembler.ParseStance in
        // MatchLauncher.StartBattle — meta-ui §8.6).

        private MatchSetup _setup;
        private ISimObserver _observer;
        private List<HeroCombatant> _allCombatants;
        private float _tickInterval;
        private IGameDataProvider _data;      // TacticEdit re-resolution (ApplyTactics); null = edits refused
        private DeckPresetData _playerDraft;  // last applied battle draft (deep copy, Match-scene lifetime)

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
        public void Begin(MatchSetup setup, ISimObserver observer, IGameDataProvider data = null,
            DeckPresetData playerDraft = null)
        {
            _setup = setup;
            _observer = observer;
            _data = data;
            _playerDraft = playerDraft?.DeepCopy();
            _allCombatants = new List<HeroCombatant>(setup.Team0.Count + setup.Team1.Count);
            _allCombatants.AddRange(setup.Team0);
            _allCombatants.AddRange(setup.Team1);
            _tickInterval = setup.Config.TickInterval;
            Team0MaxHp = SumMaxHp(setup.Team0);
            Team1MaxHp = SumMaxHp(setup.Team1);

            _roundIndex = 0;
            StartRound(_roundIndex);
        }

        public void SetSpeed(int speed) => _speed = Mathf.Max(1, speed);

        /// <summary>Deep copy of the last applied battle draft (null when Begin got none). TacticEdit screen input.</summary>
        public DeckPresetData PlayerDraftCopy() => _playerDraft?.DeepCopy();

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

            _playerDraft = draft.DeepCopy();
            Log.Match($"MatchController: player tactics applied for round {_roundIndex + 2} " +
                $"(stance {draft.TeamStance}, holdMul {_setup.Team0HoldMul}).");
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
            AdvanceToNextRound();
            return true;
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
            // (combat-ai §11.4). Stance multipliers + tuning were resolved at
            // assembly and carried on MatchSetup (spec §6.3/§13); TacticEdit may
            // have replaced Team0's TacticSlots/Role/HoldMul between rounds (§8.8).
            _sim = new CombatSimulation(_allCombatants, rng, _tickInterval, _setup.Config.RoundLengthSeconds,
                _observer, _setup.Team0HoldMul, _setup.Team1HoldMul, _setup.Tuning);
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

        private void OnRoundEnded()
        {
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
                SetState(MatchState.MatchEnd);
                Log.Match($"MatchController: match end (teamWiped={teamWiped}, lastRound={lastRound}, " +
                    $"outcome={Outcome}).");
                return;
            }

            _stateTimer = _setup.Config.TacticEditDuration; // <=0 data → default window (MatchConfig guard)
            SetState(MatchState.TacticEdit);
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
