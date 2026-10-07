using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Meta;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace FantasyManager.Match
{
    /// <summary>
    /// 3D formation field (meta-ui spec §7.1) — shared by the Lobby stage and
    /// the Match map. Owns tokens (pawn or HeroView transforms) and pointer
    /// input; knows nothing about drafts (FormationScreen updates the data from
    /// the TokenSelected/TokenMoved events, spec §8.3).
    ///
    /// Space: everything is in the ROOT's local space (Configure sets it; the
    /// Lobby stage root sits away from the origin, Match = no root = identity).
    /// token world = root.TransformPoint(SimWorld.ToWorld(sim, scale, ground));
    /// drag plane = through the root (offset by ground height) with normal root.up.
    ///
    /// Input: Input System Pointer.current polled in Update (mouse + touch), no
    /// physics/colliders — tokens are projected to screen space and the nearest
    /// one within _pickRadiusPx is picked. Allocation-free per frame.
    /// </summary>
    public sealed class FormationField : MonoBehaviour
    {
        [SerializeField] private Camera _camera;              // the CinemachineBrain camera
        [SerializeField] private float _simToWorldScale = 0.01f; // overridden by FormationStage.Configure
        [SerializeField] private float _pickRadiusPx = 60f;   // finger-sized
        [SerializeField] private float _dragThresholdPx = 8f; // below = tap (select only, no TokenMoved)

        private sealed class Token
        {
            public string HeroId;
            public Transform Transform;
            public FormationPawn Pawn;   // null for non-pawn tokens (e.g. HeroView in TacticEdit)
            public bool Draggable;
            public bool Selectable;
        }

        private readonly List<Token> _tokens = new();
        private readonly List<PickCandidate> _candidates = new(); // reused every press

        private Transform _root;
        private PlayerZone _zone;
        private bool _hasZone;
        private bool _editable = true;
        private string _selectedId;
        private bool _warnedNoCamera;

        // Press/drag state
        private Token _pressed;             // token under the press (null for an empty-ground press)
        private PressTracker _press;        // click vs drag vs empty click (pure, tested); lazy (threshold is serialized)
        private bool _dragging;             // pressed token is draggable and editable
        private Vector3 _preDragWorld;      // pressed token position at press (restore on a teardown cancel)
        private Vector3 _grabOffsetLocal;   // token local - plane hit local at press (no snap to finger)
        private SimVec2 _currentSim;

        private PressTracker Press => _press ??= new PressTracker(_dragThresholdPx);

        /// <summary>Injected by the scene entry (UiRoot.IsPointerOverUi, spec §2.2). Null = never over UI.</summary>
        public Func<Vector2, bool> IsPointerOverUi { get; set; }

        /// <summary>Height seam (spec §7.5). Null = flat Y 0. Sampled in root-local coordinates.</summary>
        public IGroundHeightSampler Ground { get; set; }

        public float SimToWorldScale => _simToWorldScale;

        /// <summary>
        /// heroId — a SHORT CLICK on a selectable token (press + release without a drag,
        /// draggable or not; spec §8.3 2026-10-07: click = context popup, not on press).
        /// </summary>
        public event Action<string> TokenSelected;

        /// <summary>heroId — a relocation drag actually started (first move past the threshold).</summary>
        public event Action<string> TokenDragStarted;

        /// <summary>
        /// heroId, simX, simY — once on release, only if the token actually moved. NOT
        /// zone-clamped: outside the zone = remove, inside = overlap-resolved (FormationScreen, §8.3).
        /// LastReleaseScreenPos holds the release point (e.g. dropped onto the owned list = remove).
        /// </summary>
        public event Action<string, float, float> TokenMoved;

        /// <summary>A short click on empty field (no token hit, not over UI) — deselect / close popup.</summary>
        public event Action EmptyFieldClicked;

        /// <summary>Screen position (Input System, bottom-left) of the last TokenMoved release.</summary>
        public Vector2 LastReleaseScreenPos { get; private set; }

        /// <summary>A placed token is being relocated right now (moved past the threshold).</summary>
        public bool IsRelocating => _pressed != null && _dragging && Press.Moved;

        public string RelocatingHeroId => IsRelocating ? _pressed.HeroId : null;

        /// <summary>
        /// Abort the current press/drag WITHOUT firing TokenMoved/TokenSelected/EmptyFieldClicked
        /// (the caller decides). restorePosition = put a relocated token back where it was at press
        /// (Esc / hide / dispose cancel, spec §8.3); false = leave it where it is.
        /// </summary>
        public void CancelDrag(bool restorePosition)
        {
            if (restorePosition && _pressed != null && _pressed.Transform != null && Press.Moved)
            {
                _pressed.Transform.position = _preDragWorld;
            }
            CancelPress();
        }

        /// <summary>
        /// Test seam (EditMode has no pointer): press <paramref name="heroId"/>'s token as a draggable
        /// relocation and move it to <paramref name="draggedWorld"/> — the same state a real drag
        /// reaches (IsRelocating true, pre-drag position recorded).
        /// </summary>
        internal bool BeginRelocationForTest(string heroId, Vector3 draggedWorld)
        {
            CancelPress();
            Token token = Find(heroId);
            if (token == null || token.Transform == null || !token.Draggable || !_editable) return false;

            _pressed = token;
            _preDragWorld = token.Transform.position;
            Press.BeginToken(Vector2.zero);
            _dragging = true;
            token.Transform.position = draggedWorld;
            Press.MarkMoved();
            return true;
        }

        /// <summary>World → Input System screen position via the field camera. false = no camera / behind it.</summary>
        public bool TryWorldToScreen(Vector3 world, out Vector2 screen)
        {
            if (_camera == null)
            {
                screen = default;
                return false;
            }
            Vector3 sp = _camera.WorldToScreenPoint(world);
            screen = new Vector2(sp.x, sp.y);
            return sp.z > 0f;
        }

        /// <summary>Current world position of a token (pawn or HeroView). false = unknown/destroyed.</summary>
        public bool TryGetTokenWorld(string heroId, out Vector3 world)
        {
            Token t = Find(heroId);
            if (t == null || t.Transform == null)
            {
                world = default;
                return false;
            }
            world = t.Transform.position;
            return true;
        }

        /// <summary>Stage setup: root space + scale + ground (FormationStage.Awake).</summary>
        public void Configure(Transform root, float simToWorldScale, IGroundHeightSampler ground)
        {
            _root = root;
            if (simToWorldScale > 0f) _simToWorldScale = simToWorldScale;
            Ground = ground;
        }

        public void SetZone(PlayerZone zone)
        {
            _zone = zone;
            _hasZone = true;
        }

        /// <summary>false = select only (TacticEdit). Cancels an in-progress drag (no TokenMoved).</summary>
        public void SetEditable(bool canDrag)
        {
            _editable = canDrag;
            if (!canDrag) CancelPress();
        }

        public void AddToken(string heroId, Transform t, bool draggable, bool selectable = true)
        {
            if (string.IsNullOrEmpty(heroId) || t == null)
            {
                Log.Warn("FormationField.AddToken: empty heroId or null transform; ignored.");
                return;
            }

            Token token = Find(heroId);
            if (token == null)
            {
                token = new Token { HeroId = heroId };
                _tokens.Add(token);
            }
            token.Transform = t;
            token.Pawn = t.GetComponent<FormationPawn>(); // add-time lookup, never in Update
            token.Draggable = draggable;
            token.Selectable = selectable;
            if (token.Pawn != null) token.Pawn.SetSelected(heroId == _selectedId);
        }

        public void RemoveToken(string heroId)
        {
            for (int i = _tokens.Count - 1; i >= 0; i--)
            {
                if (_tokens[i].HeroId != heroId) continue;
                if (_pressed == _tokens[i]) CancelPress();
                _tokens.RemoveAt(i);
            }
            if (_selectedId == heroId) _selectedId = null;
        }

        public void Clear()
        {
            CancelPress();
            _tokens.Clear();
            _selectedId = null;
        }

        /// <summary>Selection ring on pawn tokens; null clears.</summary>
        public void SetSelected(string heroId)
        {
            _selectedId = heroId;
            for (int i = 0; i < _tokens.Count; i++)
            {
                Token t = _tokens[i];
                if (t.Pawn != null) t.Pawn.SetSelected(t.HeroId == heroId);
            }
        }

        /// <summary>Places a token at sim (x, y) — spawn time / programmatic moves.</summary>
        public void PlaceToken(string heroId, float x, float y)
        {
            Token token = Find(heroId);
            if (token == null || token.Transform == null) return;
            token.Transform.position = SimToWorld(new SimVec2(x, y));
        }

        /// <summary>
        /// Screen point (Input System coords, bottom-left origin) → (unclamped)
        /// sim XY on the stage ground — the same ray→plane path as dragging
        /// (used by the owned-list → field drop, spec §8.3). false = no camera
        /// or the ray misses the ground.
        /// </summary>
        public bool TryScreenToSim(Vector2 screen, out SimVec2 sim)
        {
            if (_camera == null)
            {
                sim = default;
                return false;
            }
            return TryRayToSim(PointerRay(screen), out sim);
        }

        /// <summary>
        /// World ray → sim XY in this field's root space, NOT zone-clamped (meta-ui §8.3:
        /// outside-zone drops remove / are rejected by the screen). Camera-free; tested.
        /// </summary>
        public bool TryRayToSim(Ray ray, out SimVec2 sim)
        {
            return FormationMath.TryRayToSim(ray.origin, ray.direction, RootLocalToWorld, RootWorldToLocal,
                GroundHeightLocal, Vector3.zero, _simToWorldScale, null, out sim);
        }

        /// <summary>Inside the configured player zone (no zone set = everywhere is valid).</summary>
        public bool IsInZone(SimVec2 sim) => !_hasZone || FormationMath.IsInZone(sim, _zone);

        public Vector3 SimToWorld(SimVec2 sim) =>
            FormationMath.SimToWorld(RootLocalToWorld, sim, _simToWorldScale, Ground);

        private Matrix4x4 RootLocalToWorld => _root != null ? _root.localToWorldMatrix : Matrix4x4.identity;
        private Matrix4x4 RootWorldToLocal => _root != null ? _root.worldToLocalMatrix : Matrix4x4.identity;

        private void OnDisable() => CancelPress(); // a stage deactivation must not leave a half drag

        private void Update()
        {
            if (_camera == null)
            {
                if (!_warnedNoCamera)
                {
                    _warnedNoCamera = true;
                    Log.Warn($"{name}: FormationField has no Camera assigned — pointer input is ignored.");
                }
                return;
            }

            Pointer pointer = Pointer.current;
            if (pointer == null) return;

            // Primary button only: a mouse uses its LEFT button (right/middle never select or drag);
            // touch / pen keep Pointer.press (primary touch / tip). Type test = no allocation.
            ButtonControl press = pointer is Mouse mouse ? mouse.leftButton : pointer.press;
            Vector2 screen = pointer.position.ReadValue();

            if (press.wasPressedThisFrame) BeginPress(screen);
            if (_pressed != null && press.isPressed) DragTo(screen);
            if (press.wasReleasedThisFrame && Press.Kind != PressKind.None) EndPress(screen);
        }

        private void BeginPress(Vector2 screen)
        {
            CancelPress();
            if (IsPointerOverUi != null && IsPointerOverUi(screen)) return;

            _candidates.Clear();
            for (int i = 0; i < _tokens.Count; i++)
            {
                Token t = _tokens[i];
                bool pickable = t.Selectable && t.Transform != null;
                Vector2 projected = default;
                if (pickable)
                {
                    Vector3 sp = _camera.WorldToScreenPoint(t.Transform.position);
                    pickable = sp.z > 0f; // behind the camera = not visible
                    projected = new Vector2(sp.x, sp.y);
                }
                _candidates.Add(new PickCandidate(projected, pickable));
            }

            int index = FormationMath.PickNearest(_candidates, screen, _pickRadiusPx);
            if (index < 0)
            {
                Press.BeginEmpty(screen); // a click on empty ground (decided on release)
                return;
            }

            Token token = _tokens[index];
            _pressed = token;
            _preDragWorld = token.Transform.position;
            Press.BeginToken(screen);
            _dragging = _editable && token.Draggable && TryGrabOffset(token, screen);
            // No event on press: click (TokenSelected) vs drag (TokenDragStarted) is decided later.
        }

        private bool TryGrabOffset(Token token, Vector2 screen)
        {
            Ray ray = PointerRay(screen);
            if (!FormationMath.TryRayToRootLocal(ray.origin, ray.direction, RootLocalToWorld, RootWorldToLocal,
                    GroundHeightLocal, out Vector3 hitLocal))
            {
                return false;
            }
            _grabOffsetLocal = FormationMath.GrabOffsetLocal(RootWorldToLocal, token.Transform.position, hitLocal);
            return true;
        }

        private void DragTo(Vector2 screen)
        {
            if (!_dragging || !IsPressedTokenAlive()) return;
            if (!Press.Moved && !Press.ExceedsThreshold(screen)) return;

            // Pure path (tested): ray → ground plane in root space → + grab offset → sim. No zone clamp
            // (meta-ui §8.3): the pawn follows the pointer out of the zone; dropping there removes it
            // (FormationScreen). Out of zone = semi-transparent + red ring while dragging.
            Ray ray = PointerRay(screen);
            if (!FormationMath.TryRayToSim(ray.origin, ray.direction, RootLocalToWorld, RootWorldToLocal,
                    GroundHeightLocal, _grabOffsetLocal, _simToWorldScale, null, out SimVec2 sim))
            {
                return;
            }

            _pressed.Transform.position = SimToWorld(sim);
            if (_pressed.Pawn != null) _pressed.Pawn.SetDropInvalid(!IsInZone(sim));
            _currentSim = sim;
            if (Press.MarkMoved()) TokenDragStarted?.Invoke(_pressed.HeroId); // first move only
        }

        private void EndPress(Vector2 releaseScreen)
        {
            bool alive = IsPressedTokenAlive();
            string heroId = _pressed?.HeroId;
            SimVec2 sim = _currentSim;
            PressRelease outcome = Press.Release(releaseScreen);
            CancelPress();

            switch (outcome)
            {
                case PressRelease.DragEnd when alive && heroId != null:
                    LastReleaseScreenPos = releaseScreen;
                    TokenMoved?.Invoke(heroId, sim.X, sim.Y);
                    break;
                case PressRelease.Click when alive && heroId != null:
                    TokenSelected?.Invoke(heroId);
                    break;
                case PressRelease.EmptyClick:
                    EmptyFieldClicked?.Invoke();
                    break;
            }
        }

        // Every abandoned press (disable / clear / remove token / edit lock / Esc / new press)
        // lands here — token AND empty-ground presses reset, nothing stale survives.
        private void CancelPress()
        {
            if (_pressed != null && _pressed.Pawn != null) _pressed.Pawn.SetDropInvalid(false); // normal look again
            _pressed = null;
            _dragging = false;
            Press.Cancel();
        }

        // The pressed token may have been removed (TokenSelected handler) or its
        // GameObject destroyed (Unity null) since the press.
        private bool IsPressedTokenAlive() =>
            _pressed != null && _pressed.Transform != null && _tokens.Contains(_pressed);

        private Ray PointerRay(Vector2 screen) => _camera.ScreenPointToRay(new Vector3(screen.x, screen.y, 0f));

        // v1 flat ground sampled once at the root origin; v3 terrain: per-point (spec §7.5).
        private float GroundHeightLocal => Ground != null ? Ground.SampleHeight(0f, 0f) : 0f;

        private Token Find(string heroId)
        {
            for (int i = 0; i < _tokens.Count; i++)
            {
                if (_tokens[i].HeroId == heroId) return _tokens[i];
            }
            return null;
        }
    }
}
