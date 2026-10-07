using System;
using System.Collections.Generic;
using FantasyManager.Core;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Base of every UI Toolkit screen/popup (meta-ui spec §2.1). Plain C#,
    /// no MonoBehaviour. Subscription pair = ctor <-> Dispose (CLAUDE.md UI
    /// Conventions): derived classes bind through the Register*/Subscribe
    /// helpers below, which do "-= then +=" and remember the matching
    /// unbind, so Dispose() undoes every binding automatically — a screen can
    /// no longer bind in the ctor but forget (or skip) the teardown.
    /// </summary>
    public abstract class ScreenController : IDisposable
    {
        // Unbind actions in registration order; run in reverse on Dispose.
        private readonly List<Action> _unbinders = new();

        public VisualElement Root { get; }
        public bool IsDisposed { get; private set; }

        /// <summary>Production ctor: instantiates the UXML tree.</summary>
        protected ScreenController(VisualTreeAsset tree)
            : this(tree != null ? tree.Instantiate() : CreateMissingTreeRoot())
        {
        }

        /// <summary>
        /// Ready-made root (also the EditMode test seam — a plain VisualElement
        /// works without any panel/UIDocument).
        /// </summary>
        protected ScreenController(VisualElement root)
        {
            Root = root ?? new VisualElement();

            // Every screen fills the screen layer. Ignore picking on the container
            // itself so transparent areas never swallow pointer input meant for the
            // 3D view (spec §2.2); child elements opt in with the default Position.
            Root.style.position = Position.Absolute;
            Root.style.left = 0;
            Root.style.right = 0;
            Root.style.top = 0;
            Root.style.bottom = 0;
            Root.pickingMode = PickingMode.Ignore;
        }

        /// <summary>Became the visible top of the stack. Refresh data here.</summary>
        public virtual void OnShow() { }

        /// <summary>Left the top (covered by another screen, or about to be popped).</summary>
        public virtual void OnHide() { }

        /// <summary>
        /// Back/cancel intercept. true = handled (stack will not pop), e.g. an
        /// unsaved-changes confirm.
        /// </summary>
        public virtual bool OnBackRequested() => false;

        /// <summary>Derived cleanup that must run before bindings are released.</summary>
        protected virtual void OnDispose() { }

        // Idempotent: second call is a no-op.
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            // One throwing step must never skip the remaining unbinders or the
            // Root removal (leaked subscriptions = ghost handlers).
            try { OnDispose(); }
            catch (Exception e) { Log.Error($"{GetType().Name}.OnDispose threw: {e}"); }

            for (int i = _unbinders.Count - 1; i >= 0; i--)
            {
                try { _unbinders[i](); }
                catch (Exception e) { Log.Error($"{GetType().Name}: unbind threw: {e}"); }
            }
            _unbinders.Clear();

            Root.RemoveFromHierarchy();
        }

        // ── Binding helpers (ctor-time; Dispose reverses them) ───────────

        /// <summary>
        /// useTrickleDown = TrickleDown.TrickleDown runs the callback on the way DOWN,
        /// before children (e.g. ListView's inner ScrollView) can stop propagation.
        /// </summary>
        protected void RegisterCallback<TEvent>(VisualElement target, EventCallback<TEvent> callback,
            TrickleDown useTrickleDown = TrickleDown.NoTrickleDown)
            where TEvent : EventBase<TEvent>, new()
        {
            if (target == null || callback == null) return;
            target.UnregisterCallback(callback, useTrickleDown); // -= then +=
            target.RegisterCallback(callback, useTrickleDown);
            _unbinders.Add(() => target.UnregisterCallback(callback, useTrickleDown));
        }

        protected void RegisterClick(Button button, Action handler)
        {
            if (button == null || handler == null) return;
            button.clicked -= handler; // -= then +=
            button.clicked += handler;
            _unbinders.Add(() => button.clicked -= handler);
        }

        /// <summary>
        /// For service/C# events: pass both halves, e.g.
        /// Subscribe(() => svc.Changed += h, () => svc.Changed -= h).
        /// The helper runs unsubscribe first (idempotent bind), then subscribe.
        /// </summary>
        protected void Subscribe(Action subscribe, Action unsubscribe)
        {
            if (subscribe == null || unsubscribe == null) return;
            unsubscribe();
            subscribe();
            _unbinders.Add(unsubscribe);
        }

        // ── Query helper ─────────────────────────────────────────────────

        /// <summary>Q by name; logs an error (UXML/controller drift) when missing.</summary>
        protected T Require<T>(string name) where T : VisualElement
        {
            T element = Root.Q<T>(name);
            if (element == null)
            {
                Log.Error($"{GetType().Name}: element '{name}' ({typeof(T).Name}) not found in UXML.");
            }
            return element;
        }

        private static VisualElement CreateMissingTreeRoot()
        {
            Log.Error("ScreenController: VisualTreeAsset is null — check UiScreenCatalog wiring.");
            return new VisualElement();
        }
    }
}
