using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Match Scene state machine + fixed-dt tick pump (match-flow spec §2,
    /// §4, §5). Speed only changes how much sim-dt gets pumped per frame —
    /// tick dt itself never changes, so 1x/2x/4x produce identical outcomes
    /// (determinism, spec §4.1 / sim-core §7.5-7.6, UE 2026-07-06 "배속
    /// 결정성" bug lesson).
    /// </summary>
    public class MatchController : MonoBehaviour
    {
        // Tuning — view-only, sim-determinism-neutral (spec §12). Play Mode
        // edits are lost on Stop; re-enter the values in Edit mode to keep them.
        [SerializeField] private float _simToWorldScale = 0.01f;
        [SerializeField] private int _maxTicksPerFrame = 120; // ~4s worth at 30Hz — frame-drop death-spiral guard
        [SerializeField] private float _roundEndSettleSeconds = 1.5f;
        [SerializeField] private float _tacticEditStubSeconds = 2f; // v1 stub; real 30s edit window = S6

        // (S5) The player stance debug field was removed: the stance now comes from the
        // battle draft (DeckPresetData.TeamStance, parsed by MatchAssembler.ParseStance in
        // MatchLauncher.StartBattle — meta-ui §8.6).

        private MatchSetup _setup;
        private ISimObserver _observer;
        private List<HeroCombatant> _allCombatants;
        private float _tickInterval;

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

        public float Team0SurvivingHp => SumHp(0);
        public float Team1SurvivingHp => SumHp(1);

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
        // CombatSimulation unchanged.
        public void Begin(MatchSetup setup, ISimObserver observer)
        {
            _setup = setup;
            _observer = observer;
            _allCombatants = new List<HeroCombatant>(setup.Team0.Count + setup.Team1.Count);
            _allCombatants.AddRange(setup.Team0);
            _allCombatants.AddRange(setup.Team1);
            _tickInterval = setup.Config.TickInterval;

            _roundIndex = 0;
            StartRound(_roundIndex);
        }

        public void SetSpeed(int speed) => _speed = Mathf.Max(1, speed);

        private void Update()
        {
            switch (State)
            {
                case MatchState.RoundInProgress:
                    PumpRound();
                    break;
                case MatchState.RoundEnd:
                    _stateTimer -= Time.deltaTime;
                    if (_stateTimer <= 0f) OnRoundEndSettled();
                    break;
                case MatchState.TacticEdit:
                    _stateTimer -= Time.deltaTime;
                    if (_stateTimer <= 0f) AdvanceToNextRound();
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
            // assembly and carried on MatchSetup (spec §6.3/§13).
            _sim = new CombatSimulation(_allCombatants, rng, _tickInterval, _setup.Config.RoundLengthSeconds,
                _observer, _setup.Team0HoldMul, _setup.Team1HoldMul, _setup.Tuning);
            _accumulator = 0f;
            SetState(MatchState.RoundInProgress);
            Log.Match($"MatchController: round {roundIndex + 1}/{_setup.Config.MaxRounds} start.");
        }

        // Frame pump (spec §4.1) — dt is fixed; _speed only scales how fast
        // the accumulator fills, i.e. how many Ticks happen this frame.
        private void PumpRound()
        {
            _accumulator += Time.deltaTime * _speed;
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
                Log.Match($"MatchController: match end (teamWiped={teamWiped}, lastRound={lastRound}).");
                return;
            }

            _stateTimer = _tacticEditStubSeconds;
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
    }
}
