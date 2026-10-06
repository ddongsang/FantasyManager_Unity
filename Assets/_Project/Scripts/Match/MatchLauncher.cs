using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// In-Scene debug match entry point (match-flow spec §11) — stands in
    /// for the Lobby -> Match handoff that lands in 8단계. This is the only
    /// call site in the Match asmdef that touches GameServices directly; the
    /// sim/assembler/view types stay locator-free (spec §14.3).
    /// </summary>
    public class MatchLauncher : MonoBehaviour
    {
        [SerializeField] private int _debugSeed = 12345;
        [SerializeField] private bool _randomizeSeed; // seed SOURCE only — sim stays deterministic given the seed

        [SerializeField] private MatchController _controller;
        [SerializeField] private SpectatorCameraRig _cameraRig;
        [SerializeField] private HeroView _heroViewPrefab;
        [SerializeField] private HpBarView _hpBarPrefab;
        [SerializeField] private Transform _heroViewParent;
        [SerializeField] private Transform _hpBarParent;

        private static readonly Color Team0Color = new Color(0.25f, 0.55f, 1f);
        private static readonly Color Team1Color = new Color(1f, 0.3f, 0.3f);

        private void Start()
        {
            if (!GameServices.IsReady)
            {
                Log.Error("MatchLauncher: GameServices not ready — GameBootstrap must run before Match Scene loads.");
                return;
            }

            DebugStarterTeam.EnsureTeam(); // spec §3.2 B — first-run-only grant so an empty save can still match

            int seed = _randomizeSeed ? Environment.TickCount : _debugSeed;
            MatchConfig cfg = LoadConfig(GameServices.Data);
            // Player stance is a MatchController debug field (spec §6.3, B-1);
            // read it here since Build resolves Team0's attack multiplier.
            MatchSetup setup = MatchAssembler.Build(GameServices.Data, GameServices.Heroes, seed, cfg, _controller.PlayerStance);

            var viewObserver = new MatchViewObserver();
            SpawnTeam(setup.Team0, viewObserver);
            SpawnTeam(setup.Team1, viewObserver);

            _controller.Begin(setup, viewObserver);
        }

        private void SpawnTeam(List<HeroCombatant> team, MatchViewObserver viewObserver)
        {
            float scale = _controller.SimToWorldScale;
            float turnSpeed = GameServices.Data.GetConstant("Hero_TurnSpeed_DegPerSec", 360f);

            foreach (HeroCombatant combatant in team)
            {
                HeroView view = Instantiate(_heroViewPrefab, _heroViewParent);
                HpBarView hpBar = _hpBarPrefab != null ? Instantiate(_hpBarPrefab, _hpBarParent) : null;

                view.Bind(combatant, hpBar, scale, turnSpeed);
                ApplyColors(combatant, view, hpBar);

                viewObserver.Register(combatant, view);
                if (_cameraRig != null) _cameraRig.AddTarget(view.transform);
            }
        }

        private static void ApplyColors(HeroCombatant combatant, HeroView view, HpBarView hpBar)
        {
            Color teamColor = combatant.TeamId == 0 ? Team0Color : Team1Color;
            view.SetBodyColor(teamColor);
            if (hpBar == null) return;

            hpBar.SetTeamColor(teamColor);

            HeroClassData cls = GameServices.Data.GetByKey<HeroClassData>(combatant.ClassId);
            if (cls != null && !string.IsNullOrEmpty(cls.ClassColorHex) &&
                ColorUtility.TryParseHtmlString(cls.ClassColorHex, out Color classColor))
            {
                hpBar.SetClassColor(classColor);
            }
        }

        private static MatchConfig LoadConfig(IGameDataProvider data)
        {
            return new MatchConfig
            {
                MaxRounds = data.GetConstant("Match_MaxRounds", 3),
                RoundLengthSeconds = data.GetConstant("Match_RoundLength_Seconds", 60f),
                TickRateHz = data.GetConstant("Combat_SimTickRate_Hz", 30f),
            };
        }
    }
}
