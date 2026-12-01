using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Meta;
using Unity.Cinemachine;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Formation stage root (meta-ui spec §7.3) — the Lobby's temporary flat
    /// stage and the Match map's pawn manager (S5: ally lineup pawns + Setup
    /// enemy-preview pawns, ownership tracked by PawnRoster). Owns the pawns and
    /// configures its FormationField to work in THIS transform's local space.
    /// Activate/Deactivate swap the stage camera priority (Cinemachine blend,
    /// spec §5.1) and toggle the stage visuals; Deactivate also despawns every
    /// pawn and clears the field.
    /// </summary>
    public sealed class FormationStage : MonoBehaviour
    {
        private static readonly Color FallbackClassColor = Color.grey;

        [SerializeField] private FormationField _field;
        [SerializeField] private CinemachineCamera _stageCam;
        [SerializeField] private FormationPawn _pawnPrefab;
        [SerializeField] private Transform _pawnRoot;
        [SerializeField] private GameObject _stageVisuals;   // ground + zone indicator root; hidden while inactive
        [SerializeField] private float _simToWorldScale = 0.01f; // same as MatchController (spec §7.1)
        [SerializeField] private int _activePriority = 20;
        [SerializeField] private int _inactivePriority = 0;
        [SerializeField] private Color _enemyPreviewColor = new Color(1f, 0.3f, 0.3f); // = MatchLauncher Team1Color
        [Tooltip("Zone indicator Quad — placed and sized from the PlayerZone data in SetZone (hero-visuals V2 smoke: " +
                 "a hand-set indicator under a scaled parent drifted from the real zone). Null = leave it as authored.")]
        [SerializeField] private Transform _zoneIndicator;
        [SerializeField] private float _zoneIndicatorLift = 0.01f; // above the ground (z-fight)
        // map-terrain §7.1 (✅K1): edit-time route lines + waypoint markers. Drag Art/Materials/M_RouteLine.mat here
        // (Shader.Find is not used — the shader could be stripped from a Player build). Empty = one Warn, nothing drawn
        // (waypoint editing through the popup still works, it just has no markers to grab).
        [Tooltip("M_RouteLine.mat (URP Unlit transparent) — edit-time route lines and waypoint markers (map-terrain §7.1). Empty = not drawn.")]
        [SerializeField] private Material _routeMaterial;
        // map-terrain §7.1 (✅M1): the Lobby ground is resized to the arena in code (SetArena). Drag the 'Ground' object under
        // Stage Visuals here. Empty = left as authored (the Match scene's ground comes from the map prefab).
        [Tooltip("Lobby stage ground (the 'Ground' object under Stage Visuals) — resized + centred to the arena in code. Empty = left as authored.")]
        [SerializeField] private Transform _ground;

        // Fixed whole-arena formation camera (map-terrain §7.1 ✅M1) — StageFraming computes position / rotation from the arena.
        // TODO(Play Mode tuning): provisional pitch / margin (the battle wide view is similar); the FOV is the vcam's authored lens.
        private const float FramingPitchDeg = 50f;
        private const float FramingMargin = 0.08f;
        private float _insetBottom; // viewport-height fractions covered by the formation UI (SetViewportInsets)
        private float _insetTop;

        private readonly Dictionary<string, FormationPawn> _pawns = new();
        private float _arenaHalfX = CombatTuning.DefaultArenaHalfX;
        private float _arenaHalfY = CombatTuning.DefaultArenaHalfY;
        private bool _cameraActive;             // the stage camera holds the active priority (full stage OR camera-only)
        private float _framedAspect;            // aspect the camera was last framed for
        private PlayerZone _zone;
        private bool _hasZone;
        private bool _warnedGround;
        private readonly Dictionary<string, EditLine> _editLines = new(); // heroId → its line slot in the current draw pass

        private readonly struct EditLine
        {
            public readonly int Slot;
            public readonly Color Color;
            public readonly float Width;

            public EditLine(int slot, Color color, float width)
            {
                Slot = slot;
                Color = color;
                Width = width;
            }
        }
        private RouteOverlay _routeOverlay;     // runtime-created on first use (no scene placement)
        private bool _warnedNoRouteMaterial;
        private bool _editRoutesOpen;          // BeginEditRoutes returned true, EndEditRoutes not yet called
        private readonly PawnRoster _roster = new();                // ally lineup pawns vs enemy previews (S5)
        private readonly List<string> _idsBuffer = new();
        private readonly List<EnemyPreviewSlot> _enemySlots = new();
        private bool _destroyed;

        public FormationField Field => _field;
        public bool IsActive { get; private set; }

        private void Awake()
        {
            if (_field == null)
            {
                Log.Error($"{name}: FormationStage has no FormationField assigned.");
            }
            else
            {
                _field.Configure(transform, _simToWorldScale, new FlatGround()); // v1 flat (spec §7.5)
                // first-playable I-2: the field must stay active while the stage is off (TacticEdit
                // tokens) — on/under _stageVisuals, SetActive(false) kills its Update (clicks dead).
                if (_stageVisuals != null && _field.transform.IsChildOf(_stageVisuals.transform))
                {
                    Log.Error($"{name}: FormationField is on/under Stage Visuals '{_stageVisuals.name}' — it is " +
                              "deactivated with the visuals, so TacticEdit clicks are dead. Move it to the stage object (meta-ui §15).");
                }
            }
            ApplyActive(false);
        }

        // Scene teardown: a screen disposed AFTER this (UiRoot.OnDestroy → DisposeAll →
        // FormationScreen.OnDispose → Deactivate) must not touch destroyed objects.
        private void OnDestroy()
        {
            _destroyed = true;
            IsActive = false;
            _cameraActive = false;
            _editLines.Clear();
            _routeOverlay = null; // scene-root object, destroyed with the scene
            _editRoutesOpen = false;
            _pawns.Clear(); // pawn GameObjects are children — destroyed with the scene
            _roster.Clear();
            _preview = null;
            _previewHeroId = null;
        }

        // Re-frames when the viewport aspect changes (window resize / device rotation). One float compare per frame, only while
        // the stage camera is up; no allocation.
        private void Update()
        {
            if (!_cameraActive) return;
            float aspect = CurrentAspect();
            if (!Mathf.Approximately(aspect, _framedAspect)) ApplyCameraFraming(aspect);
        }

        public void Activate()
        {
            if (_destroyed) return;
            ApplyActive(true);
        }

        /// <summary>
        /// TacticEdit (map-terrain §7.1 ✅M1): switch to the fixed whole-arena formation view WITHOUT the stage visuals, pawns
        /// or <see cref="IsActive"/> (tokens stay the battle HeroViews). Pair with <see cref="DeactivateCameraOnly"/> (the
        /// screen's Dispose — the next round start / match end / scene unload). No-op after OnDestroy.
        /// </summary>
        public void ActivateCameraOnly()
        {
            if (_destroyed) return;
            SetCameraActive(true);
        }

        /// <summary>Back to the battle camera. Does nothing while the full stage is active (it owns the camera). Idempotent.</summary>
        public void DeactivateCameraOnly()
        {
            if (_destroyed || IsActive) return;
            SetCameraActive(false);
        }

        /// <summary>
        /// Arena half extents in sim units (CombatTuning.ArenaHalfX/Y). Re-frames the stage camera, resizes + centres the
        /// Lobby ground and re-places the zone indicator (map-terrain §7.1 ✅M1). Non-positive values are ignored.
        /// </summary>
        public void SetArena(float halfX, float halfY)
        {
            if (_destroyed || !(halfX > 0f) || !(halfY > 0f)) return;
            _arenaHalfX = halfX;
            _arenaHalfY = halfY;
            ApplyGroundSize();
            if (_hasZone) PlaceZoneIndicator(_zone); // the ground's scale moved: derive the indicator again
            if (_cameraActive) ApplyCameraFraming(CurrentAspect());
        }

        /// <summary>
        /// Fractions of the viewport height covered by the formation UI (bottom strip / top bar) — the arena is fitted into
        /// the uncovered band (map-terrain §7.1 M1 smoke: the near edge sat under the bottom strip). The screen reports them
        /// on layout change; re-frames only when they actually change.
        /// </summary>
        public void SetViewportInsets(float bottom, float top)
        {
            if (_destroyed) return;
            if (Mathf.Approximately(bottom, _insetBottom) && Mathf.Approximately(top, _insetTop)) return;
            _insetBottom = bottom;
            _insetTop = top;
            if (_cameraActive) ApplyCameraFraming(CurrentAspect());
        }

        private static float CurrentAspect() =>
            Screen.height > 0 ? (float)Screen.width / Screen.height : StageFraming.FallbackAspect;

        private void SetCameraActive(bool active)
        {
            _cameraActive = active;
            if (_stageCam != null) _stageCam.Priority = active ? _activePriority : _inactivePriority; // CM3 PrioritySettings (implicit int)
            if (active) ApplyCameraFraming(CurrentAspect());
        }

        // Position / rotation from the arena (StageFraming), FOV = the vcam's authored lens. Stage-local → world via the root.
        private void ApplyCameraFraming(float aspect)
        {
            _framedAspect = aspect;
            if (_stageCam == null) return;
            float s = _simToWorldScale;
            StageFraming.Result r = StageFraming.Compute(_arenaHalfX * s, _arenaHalfY * s, aspect, FramingPitchDeg,
                _stageCam.Lens.FieldOfView, FramingMargin, _insetBottom, _insetTop);
            _stageCam.transform.SetPositionAndRotation(transform.TransformPoint(r.Position), transform.rotation * r.Rotation);
        }

        // Ground = arena size, centred on the sim origin (keeps its own height). Each local axis that points along the stage's X / Z
        // gets its scale from the mesh's own size and the parent's scale, so Cube / Plane / Quad all land on the right size.
        private void ApplyGroundSize()
        {
            if (_ground == null) return;
            MeshFilter filter = _ground.GetComponent<MeshFilter>(); // arena change only (screen open), never per frame
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
            {
                if (!_warnedGround)
                {
                    _warnedGround = true;
                    Log.Warn($"{name}: Ground '{_ground.name}' has no mesh — not resized to the arena.");
                }
                return;
            }

            float targetX = 2f * _arenaHalfX * _simToWorldScale;
            float targetZ = 2f * _arenaHalfY * _simToWorldScale;
            Vector3 meshSize = mesh.bounds.size;
            Vector3 parentScale = _ground.parent != null ? _ground.parent.lossyScale : Vector3.one;
            Quaternion rel = Quaternion.Inverse(transform.rotation) * _ground.rotation; // ground axes in stage space
            Vector3 scale = _ground.localScale;
            for (int axis = 0; axis < 3; axis++)
            {
                Vector3 dir = rel * (axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward);
                float target = Mathf.Abs(dir.x) > 0.5f ? targetX : Mathf.Abs(dir.z) > 0.5f ? targetZ : 0f;
                float denom = meshSize[axis] * Mathf.Abs(parentScale[axis]);
                if (target > 0f && denom > 1e-4f) scale[axis] = target / denom;
            }
            _ground.localScale = scale;
            Vector3 center = transform.position;
            _ground.position = new Vector3(center.x, _ground.position.y, center.z);
        }

        /// <summary>No-op after OnDestroy (scene teardown safety).</summary>
        public void Deactivate()
        {
            if (_destroyed) return;
            DespawnAll();
            ClearEditRoutes();
            if (_field != null) _field.Clear();
            ApplyActive(false);
        }

        /// <summary>
        /// TacticEdit (meta-ui §8.8, S6): the live battle HeroViews become the field's tokens —
        /// select only (draggable false), no pawns. Field input is switched on WITHOUT
        /// activating the stage: camera priority, stage visuals and IsActive are untouched
        /// (the spectator camera stays). Pair with DetachLiveTokens. No-op after OnDestroy.
        /// </summary>
        public void AttachLiveTokens(IReadOnlyList<(string heroId, Transform t)> tokens)
        {
            if (_destroyed || _field == null) return;
            _field.Clear();
            if (tokens != null)
            {
                for (int i = 0; i < tokens.Count; i++)
                {
                    (string heroId, Transform t) = tokens[i];
                    if (string.IsNullOrEmpty(heroId) || t == null) continue; // Unity null: destroyed view
                    _field.AddToken(heroId, t, draggable: false, selectable: true);
                }
            }
            _field.SetEditable(false);
            _field.enabled = true;
        }

        /// <summary>Ends TacticEdit token mode: tokens cleared + field input off. No-op after OnDestroy.</summary>
        public void DetachLiveTokens()
        {
            if (_destroyed || _field == null) return;
            ClearEditRoutes();
            _field.Clear();
            _field.enabled = false;
        }

        // ── Edit-time route display (map-terrain §7.1, FormationScreen drives it) ──
        // Pass = BeginEditRoutes → DrawEditRoute per hero → EndEditRoutes. Marker views become field tokens (priority
        // marker > pawn > ground, §7.2); every pass replaces the previous markers.

        /// <summary>
        /// Starts a draw pass: previous marker tokens removed, the overlay reset. false = nothing can be drawn (no
        /// material → one Warn; destroyed; no field) — the caller then skips the pass.
        /// </summary>
        public bool BeginEditRoutes()
        {
            _editRoutesOpen = false;
            _editLines.Clear();
            if (_destroyed || _field == null) return false;
            _field.RemoveMarkerTokens();

            RouteOverlay overlay = EnsureRouteOverlay();
            if (overlay == null) return false;
            overlay.BeginDraw();
            _editRoutesOpen = true;
            return true;
        }

        /// <summary>
        /// One hero's line (<paramref name="path"/> = start → corners → last point) and its markers
        /// (<paramref name="points"/> = the waypoints in order; number = index + 1). Thick = the selected hero.
        /// </summary>
        public void DrawEditRoute(string heroId, Color color, bool thick, IReadOnlyList<SimVec2> path,
            IReadOnlyList<SimVec2> points)
        {
            if (!_editRoutesOpen || _routeOverlay == null) return;

            Color c = RouteStyle.WithAlpha(color, RouteStyle.EditAlpha);
            float width = thick ? RouteStyle.EditThickWidth : RouteStyle.EditThinWidth;
            int slot = _routeOverlay.DrawLine(path, c, width);
            if (slot >= 0) _editLines[heroId] = new EditLine(slot, c, width);
            for (int i = 0; i < points.Count; i++)
            {
                WaypointMarkerView marker = _routeOverlay.DrawMarker(points[i], i + 1, c);
                _field.AddMarkerToken(WaypointTokenId.Make(heroId, i), marker.transform, RouteStyle.MarkerPickLiftM);
            }
        }

        public void EndEditRoutes()
        {
            if (_editRoutesOpen && _routeOverlay != null) _routeOverlay.EndDraw();
            _editRoutesOpen = false;
        }

        /// <summary>
        /// Live drag (map-terrain §7.3 ✅M2): re-shapes ONE hero's already drawn line (<paramref name="path"/> = start → … → last
        /// point) in place — markers and field tokens are left alone (a full pass would drop the dragged marker's press). false
        /// = that hero has no drawn line in the last pass. Allocation-free.
        /// </summary>
        public bool UpdateEditRouteLine(string heroId, IReadOnlyList<SimVec2> path)
        {
            if (_destroyed || _routeOverlay == null || heroId == null || !_editLines.TryGetValue(heroId, out EditLine line)) return false;
            return _routeOverlay.RedrawLine(line.Slot, path, line.Color, line.Width);
        }

        /// <summary>Hides every edit line / marker and drops the marker tokens (screen hide / dispose, stage off). Idempotent.</summary>
        public void ClearEditRoutes()
        {
            _editRoutesOpen = false;
            _editLines.Clear();
            if (_destroyed) return;
            if (_field != null) _field.RemoveMarkerTokens();
            if (_routeOverlay != null) _routeOverlay.Clear();
        }

        private RouteOverlay EnsureRouteOverlay()
        {
            if (_routeOverlay != null) return _routeOverlay;
            if (_routeMaterial == null)
            {
                if (!_warnedNoRouteMaterial)
                {
                    _warnedNoRouteMaterial = true;
                    Log.Warn($"{name}: FormationStage has no route material (_routeMaterial = M_RouteLine) — route lines and " +
                             "waypoint markers are not drawn (map-terrain §7.1).");
                }
                return null;
            }
            _routeOverlay = RouteOverlay.Create("EditRouteOverlay", _routeMaterial, _field.SimToWorld); // delegate once
            return _routeOverlay;
        }

        public void SetZone(PlayerZone zone)
        {
            _zone = zone;
            _hasZone = true;
            if (_field != null) _field.SetZone(zone);
            PlaceZoneIndicator(zone);
        }

        // The indicator is derived from the same zone + field mapping the drag check uses, so the drawn area can
        // never drift from the real one (parent scale, ConstantTable edits). Quad lies flat: local X = sim X,
        // local Y = sim Y (rotated 90° on X). Parent scale is divided out, so it may sit under a scaled Ground.
        private void PlaceZoneIndicator(PlayerZone zone)
        {
            if (_zoneIndicator == null || _field == null) return;

            float xMin = Mathf.Min(zone.XMin, zone.XMax), xMax = Mathf.Max(zone.XMin, zone.XMax);
            float yMin = Mathf.Min(zone.YMin, zone.YMax), yMax = Mathf.Max(zone.YMin, zone.YMax);
            Vector3 center = _field.SimToWorld(new SimVec2((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f));
            Vector3 alongX = _field.SimToWorld(new SimVec2(xMax, yMin)) - _field.SimToWorld(new SimVec2(xMin, yMin));
            Vector3 alongY = _field.SimToWorld(new SimVec2(xMin, yMax)) - _field.SimToWorld(new SimVec2(xMin, yMin));

            _zoneIndicator.position = center + transform.up * _zoneIndicatorLift;
            _zoneIndicator.rotation = transform.rotation * Quaternion.Euler(90f, 0f, 0f);
            Vector3 parentScale = _zoneIndicator.parent != null ? _zoneIndicator.parent.lossyScale : Vector3.one;
            _zoneIndicator.localScale = new Vector3(
                alongX.magnitude / Mathf.Max(Mathf.Abs(parentScale.x), 1e-4f),
                alongY.magnitude / Mathf.Max(Mathf.Abs(parentScale.z), 1e-4f),
                1f);
        }

        // hero-visuals V2 smoke: models face the other side (allies → sim +X, enemy previews → sim −X) in the
        // field's frame, so the formation reads as two lines facing each other. Spawn-time only (drag moves).
        private void FaceOpponents(FormationPawn pawn, bool enemy)
        {
            if (pawn == null || _field == null) return;
            Vector3 dir = _field.SimToWorld(new SimVec2(enemy ? -1f : 1f, 0f)) - _field.SimToWorld(default);
            dir.y = 0f;
            if (dir.sqrMagnitude > 1e-8f) pawn.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        }

        /// <summary>
        /// Spawns a pawn for a lineup entry and registers it as a field token.
        /// Hero missing from the collection (deleted after the preset was saved)
        /// = skip + Warn (spec §3.2). Re-spawning an existing heroId replaces it.
        /// </summary>
        public FormationPawn SpawnPawn(LineupEntryData entry, IGameDataProvider data, IHeroCollection heroes,
            bool draggable = true, bool selectable = true)
        {
            if (entry == null || string.IsNullOrEmpty(entry.HeroId)) return null;
            if (_pawnPrefab == null || _field == null)
            {
                Log.Error($"{name}: FormationStage pawn prefab / field not assigned.");
                return null;
            }

            HeroInfo hero = heroes?.Get(entry.HeroId);
            if (hero == null)
            {
                Log.Warn($"FormationStage: hero '{entry.HeroId}' not in collection; pawn skipped.");
                return null;
            }

            DespawnPawn(entry.HeroId);

            Transform parent = _pawnRoot != null ? _pawnRoot : transform;
            FormationPawn pawn = Instantiate(_pawnPrefab, parent);
            pawn.Init(entry.HeroId, hero.Genetic.CharacterId, ClassColorOf(data, hero), GameServices.Assets, enemy: false);
            FaceOpponents(pawn, enemy: false);
            _pawns[entry.HeroId] = pawn;
            _roster.Set(entry.HeroId, PawnRoster.AllyTeam);

            _field.AddToken(entry.HeroId, pawn.transform, draggable, selectable);
            _field.PlaceToken(entry.HeroId, entry.PosX, entry.PosY);
            return pawn;
        }

        /// <summary>
        /// Setup enemy preview (meta-ui spec §8.6 step 4): one pawn per non-empty slot of the
        /// picked preset, at the preset position, in the enemy team colour. Registered as a
        /// field token that is NEITHER selectable NOR draggable (picking ignores it). Ids =
        /// the assembled combatant ids (EnemyPreviewSlot.Collect), so preview = actual.
        /// Replaces any previous enemy preview. Returns the spawned slots.
        /// </summary>
        public IReadOnlyList<EnemyPreviewSlot> SpawnEnemyPreviews(EnemyPresetData preset, SimMap map,
            PlayerZone playerZone)
        {
            DespawnTeam(PawnRoster.EnemyTeam);
            // map-terrain §6.4 / M5a-Q1: blocked enemy positions are relocated exactly like the battle assembly.
            EnemyPreviewSlot.Collect(preset, _enemySlots, map, playerZone);
            if (_enemySlots.Count == 0) return _enemySlots;
            if (_pawnPrefab == null || _field == null)
            {
                Log.Error($"{name}: FormationStage pawn prefab / field not assigned.");
                _enemySlots.Clear();
                return _enemySlots;
            }

            Transform parent = _pawnRoot != null ? _pawnRoot : transform;
            for (int i = 0; i < _enemySlots.Count; i++)
            {
                EnemyPreviewSlot s = _enemySlots[i];
                FormationPawn pawn = Instantiate(_pawnPrefab, parent);
                pawn.Init(s.Id, s.CharacterId, _enemyPreviewColor, GameServices.Assets, enemy: true);
                FaceOpponents(pawn, enemy: true);
                _pawns[s.Id] = pawn;
                _roster.Set(s.Id, PawnRoster.EnemyTeam);
                _field.AddToken(s.Id, pawn.transform, draggable: false, selectable: false);
                _field.PlaceToken(s.Id, s.PosX, s.PosY);
            }
            return _enemySlots;
        }

        public bool IsEnemyPreview(string heroId) =>
            _roster.TryGetTeam(heroId, out int team) && team == PawnRoster.EnemyTeam;

        /// <summary>Ally lineup pawns only (preset tab reload keeps the enemy preview, spec §8.6).</summary>
        public void DespawnAllies()
        {
            CancelPreview();
            DespawnTeam(PawnRoster.AllyTeam);
        }

        private void DespawnTeam(int team)
        {
            _roster.IdsOfTeam(team, _idsBuffer);
            for (int i = 0; i < _idsBuffer.Count; i++) DespawnPawn(_idsBuffer[i]);
        }

        public void SpawnPawns(IReadOnlyList<LineupEntryData> entries, IGameDataProvider data, IHeroCollection heroes)
        {
            if (entries == null) return;
            for (int i = 0; i < entries.Count; i++) SpawnPawn(entries[i], data, heroes);
        }

        public void DespawnPawn(string heroId)
        {
            if (heroId == null || !_pawns.TryGetValue(heroId, out FormationPawn pawn)) return;
            _pawns.Remove(heroId);
            _roster.Remove(heroId);
            if (_field != null) _field.RemoveToken(heroId);
            if (pawn != null) Destroy(pawn.gameObject);
        }

        public void MovePawn(string heroId, float x, float y)
        {
            if (_field != null) _field.PlaceToken(heroId, x, y);
        }

        public void DespawnAll()
        {
            CancelPreview();
            foreach (KeyValuePair<string, FormationPawn> pair in _pawns)
            {
                if (_field != null) _field.RemoveToken(pair.Key);
                if (pair.Value != null) Destroy(pair.Value.gameObject);
            }
            _pawns.Clear();
            _roster.Clear(); // allies + enemy previews
        }

        // ── List → field drag preview (match-ui §13.14: the real pawn, no ghost) ──
        // One preview at a time. It is NOT a field token while previewing, so field
        // picking can never grab it mid-drag. Commit turns the same GameObject into
        // the lineup pawn (no despawn/respawn pop); every other end path = CancelPreview.

        private FormationPawn _preview;
        private string _previewHeroId;

        public bool HasPreview(string heroId) => _preview != null && _previewHeroId == heroId;

        /// <summary>Hero id of the current drag preview pawn (null = none).</summary>
        public string PreviewHeroId => _preview != null ? _previewHeroId : null;

        /// <summary>
        /// World position of a hero's visible pawn — lineup pawn or the drag preview
        /// (head name labels, context-popup anchor). false = no pawn / hidden preview.
        /// </summary>
        public bool TryGetPawnWorld(string heroId, out Vector3 world)
        {
            world = default;
            if (heroId == null) return false;

            if (_preview != null && _previewHeroId == heroId)
            {
                if (!_preview.gameObject.activeSelf) return false;
                world = _preview.transform.position;
                return true;
            }
            if (_pawns.TryGetValue(heroId, out FormationPawn pawn) && pawn != null && pawn.gameObject.activeSelf)
            {
                world = pawn.transform.position;
                return true;
            }
            return false;
        }

        /// <summary>Spawns the preview pawn (hidden until the first valid MovePreview). Replaces any previous preview.</summary>
        public bool SpawnPreviewPawn(string heroId, IGameDataProvider data, IHeroCollection heroes)
        {
            CancelPreview();
            if (_destroyed || string.IsNullOrEmpty(heroId) || _pawnPrefab == null || _field == null) return false;

            HeroInfo hero = heroes?.Get(heroId);
            if (hero == null) return false;

            Transform parent = _pawnRoot != null ? _pawnRoot : transform;
            _preview = Instantiate(_pawnPrefab, parent);
            _preview.Init(heroId, hero.Genetic.CharacterId, ClassColorOf(data, hero), GameServices.Assets, enemy: false);
            FaceOpponents(_preview, enemy: false);
            _preview.gameObject.SetActive(false);
            _previewHeroId = heroId;
            return true;
        }

        /// <summary>
        /// Places the preview at sim (x, y) and shows it; dropInvalid = outside the zone
        /// (semi-transparent + red ring, meta-ui §8.3). Per-move; allocation-free.
        /// </summary>
        public void MovePreview(float x, float y, bool dropInvalid = false)
        {
            if (_preview == null || _field == null) return;
            _preview.transform.position = _field.SimToWorld(new SimVec2(x, y));
            _preview.SetDropInvalid(dropInvalid);
            if (!_preview.gameObject.activeSelf) _preview.gameObject.SetActive(true);
        }

        /// <summary>Hide while the pointer is over UI / off the ground; MovePreview shows it again.</summary>
        public void SetPreviewVisible(bool visible)
        {
            if (_preview != null && _preview.gameObject.activeSelf != visible) _preview.gameObject.SetActive(visible);
        }

        /// <summary>
        /// Drop committed (entry already in the draft): the preview GameObject becomes
        /// the lineup pawn — registered as a draggable/selectable token at the entry's
        /// position. null = no matching preview (caller spawns normally).
        /// </summary>
        public FormationPawn CommitPreview(LineupEntryData entry)
        {
            if (entry == null || !HasPreview(entry.HeroId)) return null;

            FormationPawn pawn = _preview;
            _preview = null;
            _previewHeroId = null;

            DespawnPawn(entry.HeroId); // defensive: never two pawns for one hero
            _pawns[entry.HeroId] = pawn;
            _roster.Set(entry.HeroId, PawnRoster.AllyTeam);
            pawn.SetDropInvalid(false);
            pawn.gameObject.SetActive(true);
            _field.AddToken(entry.HeroId, pawn.transform, draggable: true, selectable: true);
            _field.PlaceToken(entry.HeroId, entry.PosX, entry.PosY);
            return pawn;
        }

        /// <summary>Destroys the preview (drop elsewhere / Esc / cancel / dispose). Idempotent.</summary>
        public void CancelPreview()
        {
            FormationPawn preview = _preview;
            _preview = null;
            _previewHeroId = null;
            if (preview != null) Destroy(preview.gameObject);
        }

        private void ApplyActive(bool active)
        {
            IsActive = active;
            SetCameraActive(active);
            if (_stageVisuals != null) _stageVisuals.SetActive(active);
            if (_field != null) _field.enabled = active; // no pointer polling while the stage is off
        }

        // 3D exception to the "no hex in C#" UI rule (spec §2.3): HeroClassData.ClassColorHex.
        // Public: the route display (FormationScreen) uses the same class colour as the pawn.
        public static Color ClassColorOf(IGameDataProvider data, HeroInfo hero)
        {
            CharacterData ch = data?.GetById<CharacterData>(hero.Genetic.CharacterId);
            HeroClassData cls = ch != null && !string.IsNullOrEmpty(ch.ClassId)
                ? data.GetByKey<HeroClassData>(ch.ClassId)
                : null;
            if (cls != null && !string.IsNullOrEmpty(cls.ClassColorHex) &&
                ColorUtility.TryParseHtmlString(cls.ClassColorHex, out Color color))
            {
                return color;
            }
            return FallbackClassColor;
        }
    }
}
