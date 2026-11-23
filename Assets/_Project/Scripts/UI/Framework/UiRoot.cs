using FantasyManager.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Per-scene UI host (meta-ui spec §2.1), a sealed standalone component:
    /// scene entry points (e.g. LobbyEntry) fetch it via GetComponent and use
    /// Stack / Modal. It builds #screen-layer and #modal-layer under the
    /// UIDocument root, applies theme + body font, owns the ScreenStack /
    /// ModalLayer and routes back/cancel input.
    ///
    /// Lazy + idempotent build: Stack/Modal call EnsureBuilt(), so callers never
    /// depend on Start ordering. UIDocument recreates rootVisualElement on
    /// disable/enable or PanelSettings/source changes; EnsureBuilt (and
    /// OnEnable) detect the replacement and re-parent the two existing layer
    /// elements — screens live under them, so the stack survives.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [DefaultExecutionOrder(-50)]
    public sealed class UiRoot : MonoBehaviour
    {
        private const string CancelActionPath = "UI/Cancel";

        [SerializeField] private UiScreenCatalog _catalog;
        [SerializeField] private InputActionReference _cancelAction; // optional; falls back to project-wide UI/Cancel

        private UIDocument _document;
        private VisualElement _builtRoot;
        private VisualElement _screenLayer;
        private VisualElement _modalLayer;
        private ScreenStack _stack;
        private ModalLayer _modal;
        private VisualElement _toastLayer;
        private ToastLayer _toast;
        private InputAction _cancel;
        private bool _fontWarned;

        public UiScreenCatalog Catalog => _catalog;

        public ScreenStack Stack
        {
            get { EnsureBuilt(); return _stack; }
        }

        public ModalLayer Modal
        {
            get { EnsureBuilt(); return _modal; }
        }

        public ToastLayer Toast
        {
            get { EnsureBuilt(); return _toast; }
        }

        // Matched pair with OnDisable (CLAUDE.md Events): -= then +=.
        private void OnEnable()
        {
            EnsureBuilt(); // picks up a replaced root after a disable/enable cycle

            _cancel = ResolveCancelAction();
            if (_cancel == null)
            {
                Log.Warn("UiRoot: UI/Cancel action not found — Esc/back will not work.");
                return;
            }

            _cancel.performed -= OnCancelPerformed;
            _cancel.performed += OnCancelPerformed;
            if (!_cancel.enabled) _cancel.Enable(); // shared asset: we never Disable it
        }

        private void OnDisable()
        {
            if (_cancel != null) _cancel.performed -= OnCancelPerformed;
            _cancel = null;
        }

        // Toast clock (meta-ui §19.4): real time, clamped inside Advance. No-op when no toast.
        private void Update()
        {
            _toast?.Advance(Time.unscaledDeltaTime);
        }

        // Scene-unload safety net (spec §10): persistent-service subscriptions
        // held by scene-scoped controllers must be released.
        private void OnDestroy()
        {
            _toast?.DisposeAll();
            _modal?.DisposeAll();
            _stack?.DisposeAll();
        }

        private InputAction ResolveCancelAction()
        {
            if (_cancelAction != null && _cancelAction.action != null) return _cancelAction.action;
            return InputSystem.actions?.FindAction(CancelActionPath);
        }

        private void OnCancelPerformed(InputAction.CallbackContext _) => HandleBack();

        /// <summary>Back/cancel: modal first, else Top.OnBackRequested(), else Pop.</summary>
        public void HandleBack()
        {
            if (_modal != null && _modal.TryHandleBack()) return;
            if (_stack == null) return;

            ScreenController top = _stack.Top;
            if (top == null) return;
            if (top.OnBackRequested()) return;
            _stack.Pop(); // root screen: returns false, nothing happens
        }

        /// <summary>
        /// Builds layers/styles on first call; on later calls rebuilds styles +
        /// re-parents the existing layers only if the UIDocument root changed.
        /// </summary>
        private void EnsureBuilt()
        {
            if (_document == null) _document = GetComponent<UIDocument>();

            VisualElement root = _document != null ? _document.rootVisualElement : null;
            if (root == null)
            {
                if (_builtRoot == null) Log.Error($"{name}: UIDocument has no rootVisualElement (missing PanelSettings?).");
                return;
            }

            if (root == _builtRoot) return;

            if (_catalog == null)
            {
                Log.Error($"{name}: UiScreenCatalog is not assigned.");
                return;
            }

            ApplyStyles(root);

            if (_screenLayer == null)
            {
                _screenLayer = CreateLayer("screen-layer");
                _modalLayer = CreateLayer("modal-layer");
                _toastLayer = CreateLayer("toast-layer");
                _toast = new ToastLayer(_toastLayer);
                _stack = new ScreenStack(_screenLayer);
                UiScreenCatalog catalog = _catalog;
                _modal = new ModalLayer(_modalLayer,
                    () => catalog.ConfirmPopup != null ? catalog.ConfirmPopup.Instantiate() : null);
            }
            else
            {
                // Root replaced: detach layers from the dead root, keep their contents.
                _screenLayer.RemoveFromHierarchy();
                _modalLayer.RemoveFromHierarchy();
                _toastLayer.RemoveFromHierarchy();
            }

            root.Add(_screenLayer);
            root.Add(_modalLayer); // drawn above the screens
            root.Add(_toastLayer); // added last = drawn above the modal dim
            _builtRoot = root;
        }

        private void ApplyStyles(VisualElement root)
        {
            if (_catalog.Theme != null) root.styleSheets.Add(_catalog.Theme);
            if (_catalog.Components != null) root.styleSheets.Add(_catalog.Components);

            if (_catalog.BodyFont != null)
            {
                root.style.unityFontDefinition = FontDefinition.FromSDFFont(_catalog.BodyFont);
            }
            else if (!_fontWarned)
            {
                _fontWarned = true;
                Log.Warn("UiRoot: UiScreenCatalog.BodyFont is not assigned — Korean text will show as boxes.");
            }
        }

        private static VisualElement CreateLayer(string layerName)
        {
            var layer = new VisualElement { name = layerName };
            layer.style.position = Position.Absolute;
            layer.style.left = 0;
            layer.style.right = 0;
            layer.style.top = 0;
            layer.style.bottom = 0;
            layer.pickingMode = PickingMode.Ignore; // transparent layers never block the 3D view
            return layer;
        }

        /// <summary>
        /// True if a pointer at <paramref name="screenPos"/> (Input System
        /// screen coords, origin bottom-left) is over real UI. The transparent
        /// layers and root are ignored. Injected into FormationField in S4 (spec §2.2).
        /// </summary>
        public bool IsPointerOverUi(Vector2 screenPos)
        {
            IPanel panel = _builtRoot?.panel;
            if (panel == null) return false;

            // Screen coords are bottom-left; panel coords are top-left.
            Vector2 flipped = new Vector2(screenPos.x, Screen.height - screenPos.y);
            Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(panel, flipped);

            VisualElement picked = panel.Pick(panelPos);
            return picked != null && picked != _builtRoot && picked != _screenLayer && picked != _modalLayer
                && picked != _toastLayer;
        }
    }
}
