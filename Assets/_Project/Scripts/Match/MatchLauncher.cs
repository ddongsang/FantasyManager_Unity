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
    /// Match Scene entry (match-flow spec §11, meta-ui spec §8.6). Consumes the
    /// Lobby → Match handoff (SceneFlow.PendingMatch; a direct Play of the Match
    /// scene synthesizes a debug request), loads the match map (map-terrain §6.2 — failure =
    /// MapLoadFailed, MatchEntry's popup → Lobby), then enters the Formation (Setup)
    /// phase — MatchEntry (UI) shows FormationScreen(Setup) and calls StartBattle
    /// with the final draft. One of the few Match-asmdef call sites that touches
    /// GameServices; the sim/assembler/view types stay locator-free (spec §14.3).
    /// </summary>
    public class MatchLauncher : MonoBehaviour
    {
        [SerializeField] private int _debugSeed = 12345;
        [SerializeField] private bool _randomizeSeed; // seed SOURCE only — sim stays deterministic given the seed
        [Tooltip("Skip the Setup screen and start the battle with the debug request's draft (automated checks).")]
        [SerializeField] private bool _debugAutoStart;

        [SerializeField] private MatchController _controller;
        [SerializeField] private SpectatorCameraRig _cameraRig;
        [SerializeField] private HeroView _heroViewPrefab;
        [SerializeField] private HpBarView _hpBarPrefab;
        [SerializeField] private Transform _heroViewParent;
        [SerializeField] private Transform _hpBarParent;
        [SerializeField] private FormationStage _stage; // Match-map formation stage (meta-ui §8.6 / §15-4)
        [SerializeField] private ProjectilePool _projectilePool; // ranged projectile views (hero-visuals §9); null = none
        [Tooltip("Floating combat text (skills §13.2) — place one in the Match scene and assign its font. Null = no popups.")]
        [SerializeField] private FloatingTextPool _floatingText;
        [Tooltip("Optional: a material using URP Particles/Unlit. Keeps the shader in a Player build for the placeholder VFX (skills §13.4).")]
        [SerializeField] private Material _placeholderVfxMaterial;
        // team-tactics §9.1 (✅ G1): the battle icons reach the HP bar only through these slots (Editor wiring:
        // the PNG imported as Sprite (2D and UI), then assigned here). Null = that icon is hidden (one warning).
        [Tooltip("Leader crown icon for the HP bar (team-tactics §9.1). icon_crown.png imported as Sprite (2D and UI).")]
        [SerializeField] private Sprite _leaderCrownSprite;
        [Tooltip("Preserve retreat icon ◀◀ for the HP bar (team-tactics §9.1). icon_retreat.png imported as Sprite (2D and UI).")]
        [SerializeField] private Sprite _retreatSprite;
        [Tooltip("Status icon row under the HP bar (team-tactics §9.2): 10 sprites, index = StatusIcon order " +
            "(0 DamageGivenUp, 1 DamageTakenDown, 2 DamageTakenUp, 3 AttackSpeedUp, 4 AttackSpeedDown, 5 MoveSpeedUp, " +
            "6 MoveSpeedDown, 7 SkillCooldownUp, 8 HealReceivedUp, 9 SkillCooldownDown). icon_status_*.png imported as " +
            "Sprite (2D and UI). Missing entry = that icon hidden.")]
        [SerializeField] private Sprite[] _statusIconSprites;
        // map-terrain §7.1 (✅K1): battle route lines / markers. Drag Art/Materials/M_RouteLine.mat here (Shader.Find is not
        // used — the shader could be stripped from a Player build). Empty = one Warn, no battle route display.
        [Tooltip("M_RouteLine.mat (URP Unlit transparent) — the battle route lines and markers (map-terrain §7.1). Empty = not drawn.")]
        [SerializeField] private Material _routeMaterial;
        // map-terrain §6.2/§6.3 (M5a) — match map load. Both slots are wired by the user (§9.4).
        [Tooltip("Debug: MapId to force (e.g. Forest). Empty = the seeded pick; an unknown id warns and uses the seeded pick.")]
        [SerializeField] private string _debugMapId;
        [Tooltip("The Match scene's open-map Ground. Hidden when a map prefab loads (its own floor replaces it). Empty = one Warn.")]
        [SerializeField] private GameObject _defaultGround;
        [Tooltip("The Match scene's Directional Light — MapLighting.Apply drives it when the map prefab has a MapLighting.")]
        [SerializeField] private Light _mainLight;
        private OcclusionFader _occlusionFader; // runtime-attached on map-load success (map-terrain §9.2)
        private BattleRouteView _routeView;     // runtime-attached in StartBattle (no scene placement)
        private Transform _mapRoot;             // runtime-created parent of the map instance (dies with the scene)
        private bool _mapReady;                 // the map load finished successfully (open map included)
        private MatchState _lastState = MatchState.Booting;
        private PlaceholderVfxPool _vfxPool;    // runtime-created in StartBattle (no scene placement)

        // internal: HeroView draws the FocusFire reticle in the attacking team's colour (team-tactics §9).
        internal static readonly Color Team0Color = new Color(0.25f, 0.55f, 1f);
        internal static readonly Color Team1Color = new Color(1f, 0.3f, 0.3f);

        private MatchConfig _cfg;
        private bool _fromLobby; // rewards-season §5.3 (Q4 = A): only a lobby request (PendingMatch) is settled
        private readonly BattleStartGate _gate = new();
        // Team0 combatant ↔ its HeroView (SpawnTeam) — TacticEdit live tokens (meta-ui §8.8, S6).
        private readonly List<(HeroCombatant combatant, HeroView view)> _team0Views = new(5);
        // Both teams (SpawnTeam) — OcclusionFader targets in combat / TacticEdit (map-terrain §9.2).
        private readonly List<(HeroCombatant combatant, HeroView view)> _allViews = new(10);

        /// <summary>Seed of this match (request or debug) — the Setup enemy preview uses it too.</summary>
        public int MatchSeed { get; private set; }

        /// <summary>Preset index the Setup screen opens with (request or LastUsed).</summary>
        public int PresetIndex { get; private set; }

        public bool BattleStarted => _gate.Started;

        /// <summary>The Match-map formation stage — single wiring point (MatchEntry reads it from here).</summary>
        public FormationStage Stage => _stage;

        /// <summary>
        /// map-terrain §6.2 ✅N7 — the match's SimMap, built ONCE by the map load (null = open map / not loaded yet).
        /// The Setup screen (FormationScreenArgs.Map) and MatchAssembler.Build receive this same instance.
        /// </summary>
        public SimMap Map { get; private set; }

        /// <summary>
        /// map-terrain §6.2 ✅M6-G — why the match could not start: <see cref="MatchStartFailure.EnemyDeck"/> (checked
        /// first, before the map pick) or <see cref="MatchStartFailure.Map"/>. Set once (the first reason wins), never
        /// reset. MatchEntry polls it with State and shows the one-button popup → Lobby; the match never enters Formation.
        /// </summary>
        public MatchStartFailure StartFailure { get; private set; }

        /// <summary>
        /// map-terrain §6.2/§6.5 — true once the match start failed for any reason (= <c>StartFailure != None</c>,
        /// kept for readers of the pre-M6 name). Stays true.
        /// </summary>
        public bool MapLoadFailed => StartFailure != MatchStartFailure.None;

        // First reason wins (§6.2: "한 번 정해지면 그대로").
        private void Fail(MatchStartFailure reason)
        {
            if (StartFailure == MatchStartFailure.None) StartFailure = reason;
        }

        // Round-end cleanup by state pull (no event subscription): leaving RoundInProgress returns in-flight projectiles.
        private void Update()
        {
            if (_controller == null) return;
            MatchState state = _controller.State;
            if (state == _lastState) return;
            if (_lastState == MatchState.RoundInProgress && _projectilePool != null) _projectilePool.ReleaseAll();
            // (Status auras need no clear here: HeroView reconciles them from the combatant state, and only while
            // a round is in progress — skills §13.5.)
            _lastState = state;
        }

        private void Start()
        {
            if (!GameServices.IsReady)
            {
                Log.Error("MatchLauncher: GameServices not ready — GameBootstrap must run before Match Scene loads.");
                return;
            }

            // §8.6 step 1: handoff request, or a synthesized debug request (direct Play of Match).
            MatchRequest req = GameServices.SceneFlow?.ConsumePendingMatch();
            _fromLobby = req != null;
            if (req == null)
            {
                req = new MatchRequest
                {
                    PresetIndex = GameServices.DeckPresets != null ? GameServices.DeckPresets.LastUsedIndex : 0,
                    MatchSeed = _randomizeSeed ? Environment.TickCount : _debugSeed,
                };
                Log.Info($"MatchLauncher: no pending match request — debug request (preset {req.PresetIndex}, seed {req.MatchSeed}).");
            }
            MatchSeed = req.MatchSeed;
            PresetIndex = req.PresetIndex;

            DebugStarterTeam.EnsureTeam(); // first-run-only grant so an empty save can still match (match-flow §3.2)
            _cfg = LoadConfig(GameServices.Data);

            // map-terrain §6.2 (M5a): pick → strict SimMap → prefab load → MapId check, then OnMapLoaded continues
            // (synchronously when the prefab is cached, else on a later frame). Until then State stays Booting, so the
            // Setup screen cannot open before the map is visible.
            // Debug override only in the Editor / development builds (a release build always uses the seeded pick).
            string debugMapId = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            debugMapId = _debugMapId;
#endif

            BeginLoad(GameServices.Data, GameServices.Assets, MatchSeed, debugMapId);
        }

        /// <summary>
        /// §6.2 start sequence after the request (internal = test seam): the enemy deck check FIRST (✅M6-G — a broken
        /// table / a picked deck with 0 heroes = StartFailure.EnemyDeck, no map pick, no load, no EnterFormation), then
        /// the map pick → strict SimMap → prefab load → <see cref="OnMapLoaded"/>.
        /// </summary>
        internal void BeginLoad(IGameDataProvider data, IAssetService assets, int matchSeed, string debugMapId)
        {
            // §6.2 "예외도 로드 실패" applies to the deck check too (reason = EnemyDeck).
            try
            {
                if (!TryCheckEnemyDeck(data, matchSeed)) return;
            }
            catch (Exception e)
            {
                Log.Error($"MatchLauncher: enemy deck check threw — the match cannot start. Returning to the Lobby via the popup. {e}");
                Fail(MatchStartFailure.EnemyDeck);
                return;
            }

            // §6.2 "예외도 로드 실패": an exception in the pick / TryCreate / prefab request = a map-load failure.
            // The callback may run synchronously (cached prefab); its continuation (EnterFormation / StartBattle) must
            // NOT run inside this try, so a synchronous result is parked and handled after the try.
            bool inLoadCall = true;
            MapLoadResult parked = null;
            try
            {
                MapLoader.Load(data, assets, matchSeed, debugMapId, r =>
                {
                    if (inLoadCall) parked = r;
                    else OnMapLoaded(r);
                });
            }
            catch (Exception e)
            {
                inLoadCall = false;
                Log.Error($"MatchLauncher: map load threw — treated as a load failure. Returning to the Lobby via the popup. {e}");
                Fail(MatchStartFailure.Map);
                return;
            }
            inLoadCall = false;
            if (parked != null) OnMapLoaded(parked);
        }

        /// <summary>
        /// map-terrain §10.2 ✅M6-G — false (+ Error log naming the deck Id and the reason, StartFailure = EnemyDeck) when
        /// the provider reports a broken EnemyDeckTable, or the deck <see cref="MatchAssembler.PickEnemyDeck"/> picks for
        /// this seed selects 0 heroes with the SAME lineup selection as the assembly. No decks at all (a valid table with
        /// 0 rows) is NOT a failure — the assembly uses the mirror fallback.
        /// </summary>
        internal bool TryCheckEnemyDeck(IGameDataProvider data, int matchSeed)
        {
            string reason = EnemyDeckStartProblem(data, matchSeed, out int deckId);
            if (reason == null) return true;
            Log.Error($"MatchLauncher: enemy deck {(deckId != 0 ? deckId.ToString() : "-")} — {reason}. " +
                "The match cannot start; returning to the Lobby via the popup.");
            Fail(MatchStartFailure.EnemyDeck);
            return false;
        }

        /// <summary>Pure part of <see cref="TryCheckEnemyDeck"/>: null = OK, else the reason. <paramref name="deckId"/> = 0 when none.</summary>
        internal static string EnemyDeckStartProblem(IGameDataProvider data, int matchSeed, out int deckId)
        {
            deckId = 0;
            if (data is IEnemyDeckTableStatus { EnemyDeckTableBroken: true })
                return "EnemyDeckTable.json is missing / unreadable / has a duplicate Id";

            EnemyDeckData deck = MatchAssembler.PickEnemyDeck(data, matchSeed);
            if (deck == null) return null; // valid table, 0 rows → mirror fallback (§10.2)

            deckId = deck.Id;
            var picks = new List<MatchAssembler.LineupPick>(LineupDefaults.MaxLineupSize);
            MatchAssembler.SelectEnemyLineup(deck, warn: false, picks);
            return picks.Count == 0 ? "its lineup selects 0 heroes (no Deck / empty lineup / no id found in Heroes)" : null;
        }

        // §6.2 load callback (exactly once). The scene may already be gone (back to the Lobby during a slow load) →
        // Unity-null check on this component and ignore. Only the map steps are guarded (TryApplyLoadedMap);
        // EnterFormation / StartBattle exceptions are NOT swallowed here.
        private void OnMapLoaded(MapLoadResult result)
        {
            if (this == null) return;
            if (!TryApplyLoadedMap(result)) return;

            if (_debugAutoStart)
            {
                // Pre-S5 debug flow preserved: no Setup screen, battle with the request's draft (after the map, §6.2).
                StartBattle(DraftFor(GameServices.Data, GameServices.Heroes, GameServices.DeckPresets, PresetIndex));
                return;
            }

            EnterFormationPhase();
        }

        // Map steps of the load callback (failure result, Instantiate, ground off, lighting), guarded: any exception =
        // a load failure (§6.2 "예외도 로드 실패"). true = the map is ready (open map included).
        internal bool TryApplyLoadedMap(MapLoadResult result)
        {
            try
            {
                if (result == null || result.Failed)
                {
                    // ✅QD: no open-map fallback. Nothing was consumed (rewards are applied only on the result screen).
                    MapData row = result?.Row;
                    Log.Error($"MatchLauncher: map load failed — map '{row?.MapId ?? "-"}' (address '{row?.PrefabAddress ?? "-"}'): " +
                        $"{result?.Error ?? "no result"}. Returning to the Lobby via the popup.");
                    Fail(MatchStartFailure.Map); // MatchEntry shows the one-button popup (§6.5)
                    return false;
                }

                Map = result.Map;
                if (result.Prefab != null) PlaceMap(result);
                else Log.Info("MatchLauncher: no map in MapTable — open map.");
                _mapReady = true;
                return true;
            }
            catch (Exception e)
            {
                Map = null;
                _mapReady = false;
                Log.Error($"MatchLauncher: map load threw — treated as a load failure. Returning to the Lobby via the popup. {e}");
                Fail(MatchStartFailure.Map);
                return false;
            }
        }

        // §6.2 success order after the prefab check: Instantiate under the map root → default ground off →
        // MapLighting.Apply (when the prefab root has one; grey-box maps have none → scene lighting kept, no warning).
        // Then (M5b, §9.2) the OcclusionFader is attached (map loaded successfully only — never for the open map).
        private void PlaceMap(MapLoadResult result)
        {
            if (_mapRoot == null) _mapRoot = new GameObject("MapRoot").transform; // scene-scoped, dies with the scene
            GameObject instance = Instantiate(result.Prefab, _mapRoot);
            Log.Match($"MatchLauncher: map '{result.Row.MapId}' loaded ({result.Map.Shapes.Count} obstacles).");

            if (_defaultGround != null) _defaultGround.SetActive(false); // the map prefab's floor replaces it (✅N6)
            else Log.Warn("MatchLauncher: _defaultGround not assigned — the scene Ground stays under the map floor.");

            if (instance.TryGetComponent(out MapLighting lighting)) lighting.Apply(_mainLight);

            // §9.2: occlusion dither driver — builds its collider lookup once, reads state through the callback.
            if (_occlusionFader == null) _occlusionFader = gameObject.AddComponent<OcclusionFader>();
            _occlusionFader.Init(instance.transform, CollectOcclusionTargets);
        }

        // OcclusionFader target points (§9.2): Formation = formation-stage pawns; every other state = living HeroViews
        // (combat / TacticEdit / round end). All lifted to head height. Fills the cleared buffer; no allocation.
        private void CollectOcclusionTargets(List<Vector3> into)
        {
            into.Clear();
            if (_controller == null) return;

            if (_controller.State == MatchState.Formation)
            {
                if (_stage != null) _stage.CollectPawnPositions(into);
            }
            else
            {
                for (int i = 0; i < _allViews.Count; i++)
                {
                    (HeroCombatant combatant, HeroView view) = _allViews[i];
                    if (combatant == null || !combatant.IsAlive || view == null) continue; // Unity null: destroyed view
                    into.Add(view.transform.position);
                }
            }

            for (int i = 0; i < into.Count; i++)
            {
                Vector3 p = into[i];
                p.y += OcclusionFader.TargetHeightMeters;
                into[i] = p;
            }
        }

        // §8.6 step 2: Formation phase. MatchEntry sees State == Formation and pushes the Setup screen
        // (which loads the draft, spawns ally pawns and the enemy preview on this stage).
        private void EnterFormationPhase()
        {
            _controller.EnterFormation();
            if (_stage != null)
            {
                // map-terrain §7.1 ✅M1: the formation camera frames the whole arena (computed from the arena, not hand-placed).
                CombatTuning tuning = CombatTuning.Resolve(GameServices.Data);
                _stage.SetArena(tuning.ArenaHalfX, tuning.ArenaHalfY);
                _stage.Activate();
            }
            else Log.Warn("MatchLauncher: no FormationStage assigned — Setup has no 3D field (check the Match scene).");
        }

        /// <summary>
        /// Setup start draft (§8.6 step 3): the stored preset when valid, else AutoFill (the
        /// collection's first 5 + class defaults). Pure; also used by the auto-start path.
        /// </summary>
        public static DeckPresetData DraftFor(IGameDataProvider data, IHeroCollection heroes, IDeckPresets presets,
            int presetIndex)
        {
            if (presets != null && presets.IsValid(presetIndex)) return presets.Get(presetIndex);
            return new DeckPresetData { InUse = false, Heroes = LineupDefaults.AutoFill(data, heroes) };
        }

        /// <summary>
        /// 전투 시작 (meta-ui §8.6): formation stage off (ally + enemy preview pawns gone,
        /// formation camera → spectator), team tactics parsed from the draft, lineup-driven assembly,
        /// HeroView/HP-bar spawn, round 0. Idempotent (a second call is ignored).
        /// SetLastUsed is done by the Setup screen before calling this (it knows the tab index).
        /// Determinism: MatchSetup = f(draft, seed) — the preview pawns never touch the sim.
        /// </summary>
        public void StartBattle(DeckPresetData draft)
        {
            if (!_gate.CanStart(_controller != null ? _controller.State : MatchState.MatchEnd, _debugAutoStart))
            {
                Log.Warn($"MatchLauncher.StartBattle ignored (started={_gate.Started}, " +
                    $"state={(_controller != null ? _controller.State.ToString() : "no controller")}).");
                return;
            }
            if (draft == null)
            {
                Log.Error("MatchLauncher.StartBattle: null draft.");
                return;
            }
            if (!_mapReady)
            {
                // map-terrain §6.2: the battle needs the loaded map (Setup opens only after it; auto-start runs in the
                // load callback). Defensive — a call before / after a failed load is ignored.
                Log.Warn($"MatchLauncher.StartBattle ignored — the match map is not loaded (failed={MapLoadFailed}).");
                return;
            }
            _cfg ??= LoadConfig(GameServices.Data);

            // 1) Assemble FIRST (pure). A failure here changes nothing: the Setup screen and its
            //    pawns stay, the gate stays open, 전투 시작 can be pressed again.
            MatchSetup setup;
            try
            {
                // team-tactics §7.1 — the draft's two tactic NAMES are parsed inside Build (ParseTactics);
                // deck-leader §6.1 — the draft's leader id is resolved against the assembled Team0 there too.
                // map-terrain §6.2 ✅N7 — the SAME SimMap the Setup screen used (built once by the map load).
                setup = MatchAssembler.Build(GameServices.Data, GameServices.Heroes, draft.Heroes, MatchSeed, _cfg,
                    draft.MoveTactic, draft.OpTactic, draft.LeaderHeroId, Map);
            }
            catch (Exception e)
            {
                Log.Error($"MatchLauncher.StartBattle: assembly failed — staying in Setup. {e}");
                return;
            }

            // 2) Point of no return: views are spawned into the scene, so a retry would duplicate them.
            //    A spawn/Begin failure is logged and the battle stays closed (no second attempt).
            _gate.MarkStarted();
            if (_stage != null) _stage.Deactivate();
            Log.Match($"MatchLauncher: battle start — {setup.Team0.Count} vs {setup.Team1.Count}, " +
                $"tactics {setup.Team0Tactics} vs {setup.Team1Tactics}, seed {MatchSeed}.");

            try
            {
                var viewObserver = new MatchViewObserver();
                if (_projectilePool != null) _projectilePool.Init(GameServices.Assets, _controller);
                else Log.Warn("MatchLauncher: no ProjectilePool assigned — ranged attacks show no projectile.");
                if (_floatingText != null) _floatingText.Init(_controller);
                else Log.Warn("MatchLauncher: no FloatingTextPool assigned — no floating combat text (skills §13.2).");
                if (_vfxPool == null)
                {
                    _vfxPool = new GameObject("PlaceholderVfxPool").AddComponent<PlaceholderVfxPool>(); // scene-scoped, dies with the scene
                    _vfxPool.Init(_controller, _placeholderVfxMaterial);
                }
                if (_routeView == null)
                {
                    float simScale = _controller.SimToWorldScale;
                    _routeView = gameObject.AddComponent<BattleRouteView>();
                    _routeView.Init(_controller, _routeMaterial, sim => SimWorld.ToWorld(sim, simScale)); // once per match
                }
                SpawnTeam(setup.Team0, viewObserver);
                SpawnTeam(setup.Team1, viewObserver);
                // S6: data + the battle draft (deep copy) are kept by the controller for TacticEdit (§8.8).
                // rewards-season §5.3 (Q4 = A): settle only lobby-requested matches — a direct Play
                // (synthesized request) must not touch the save's currencies / RP.
                IMatchSettlement settlement = _fromLobby ? GameServices.Settlement : null;
                if (_fromLobby && settlement == null) Log.Warn("MatchLauncher: GameServices.Settlement missing — this match will not be settled.");
                // rewards-season §6.1: one stats collector per match, composed with the view observer;
                // the same composite is handed to every round's sim (accumulates across rounds).
                var stats = new MatchStatsCollector(setup.Team0);
                var observer = new CompositeSimObserver(viewObserver, stats);
                _controller.Begin(setup, observer, GameServices.Data, draft.DeepCopy(), settlement,
                    isTestRun: !_fromLobby, statsCollector: stats);
            }
            catch (Exception e)
            {
                Log.Error($"MatchLauncher.StartBattle: spawning the battle failed. {e}");
            }
        }

        private void SpawnTeam(List<HeroCombatant> team, MatchViewObserver viewObserver)
        {
            float scale = _controller.SimToWorldScale;
            float turnSpeed = GameServices.Data.GetConstant("Hero_TurnSpeed_DegPerSec", 360f);
            var visualCtx = new HeroVisualContext(GameServices.Assets, _controller, _projectilePool,
                _floatingText, _vfxPool, _leaderCrownSprite, _retreatSprite, _statusIconSprites); // built once per team spawn (hero-visuals §7.2, skills §13)

            foreach (HeroCombatant combatant in team)
            {
                HeroView view = Instantiate(_heroViewPrefab, _heroViewParent);
                HpBarView hpBar = _hpBarPrefab != null ? Instantiate(_hpBarPrefab, _hpBarParent) : null;

                view.Bind(combatant, hpBar, scale, turnSpeed, visualCtx);
                ApplyColors(combatant, view, hpBar);

                viewObserver.Register(combatant, view);
                _allViews.Add((combatant, view));
                if (_cameraRig != null) _cameraRig.AddTarget(view.transform);
                if (combatant.TeamId == 0)
                {
                    _team0Views.Add((combatant, view));
                    if (_routeView != null) _routeView.Register(combatant, RouteColorOf(combatant)); // §7.4: allies only
                }
            }
        }

        // Route line colour = the hero's class colour (map-terrain §7.1); grey when the class colour is missing.
        private static Color RouteColorOf(HeroCombatant combatant)
        {
            HeroClassData cls = GameServices.Data.GetByKey<HeroClassData>(combatant.ClassId);
            if (cls != null && !string.IsNullOrEmpty(cls.ClassColorHex) &&
                ColorUtility.TryParseHtmlString(cls.ClassColorHex, out Color color))
            {
                return color;
            }
            return Color.grey;
        }

        /// <summary>
        /// TacticEdit tokens (meta-ui §8.8): (heroId, HeroView transform) of every LIVING Team0
        /// hero — dead heroes get no token, so they can't be selected (UE §14.1). Fills
        /// <paramref name="into"/> (cleared first; caller-owned buffer, no allocation here).
        /// </summary>
        public void CollectLiveAllies(List<(string heroId, Transform t)> into)
        {
            if (into == null) return;
            into.Clear();
            for (int i = 0; i < _team0Views.Count; i++)
            {
                (HeroCombatant combatant, HeroView view) = _team0Views[i];
                if (combatant == null || !combatant.IsAlive || view == null) continue; // Unity null: destroyed view
                into.Add((combatant.HeroId, view.transform));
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
                TacticEditSeconds = data.GetConstant("Match_TacticEdit_Seconds", MatchConfig.DefaultTacticEditSeconds),
            };
        }
    }
}
