using System;
using System.Collections.Generic;
using FantasyManager.Core;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Push/pop stack of screens inside one container element (meta-ui spec
    /// §2.1). Plain C#, panel-free: it only touches ScreenController.Root and
    /// the container, so EditMode tests drive it with plain VisualElements.
    /// Only the top screen is visible; covered screens are display:none and
    /// stay alive (state/scroll kept) until popped.
    /// </summary>
    public sealed class ScreenStack
    {
        private readonly VisualElement _container;
        private readonly List<ScreenController> _screens = new();

        public ScreenStack(VisualElement container)
        {
            _container = container;
        }

        public int Count => _screens.Count;
        public ScreenController Top => _screens.Count > 0 ? _screens[_screens.Count - 1] : null;

        public void Push(ScreenController screen)
        {
            if (screen == null) return;
            if (screen.IsDisposed)
            {
                Log.Warn($"ScreenStack.Push: {screen.GetType().Name} is already disposed; ignored.");
                return;
            }
            if (_screens.Contains(screen))
            {
                Log.Warn($"ScreenStack.Push: {screen.GetType().Name} is already on the stack; ignored.");
                return;
            }

            ScreenController previous = Top;
            if (previous != null)
            {
                previous.OnHide();
                previous.Root.style.display = DisplayStyle.None;
            }

            _screens.Add(screen);
            _container.Add(screen.Root);
            screen.Root.style.display = DisplayStyle.Flex;
            screen.OnShow();
        }

        /// <summary>
        /// Pops and disposes the top screen. The root screen (index 0) can
        /// never be popped — returns false in that case.
        /// </summary>
        public bool Pop()
        {
            if (_screens.Count <= 1) return false;

            ScreenController top = _screens[_screens.Count - 1];
            _screens.RemoveAt(_screens.Count - 1);

            try { top.OnHide(); }
            catch (Exception e) { Log.Error($"ScreenStack.Pop: {top.GetType().Name}.OnHide threw: {e}"); }
            top.Dispose(); // exactly once; unbinds + removes Root

            ScreenController revealed = Top;
            revealed.Root.style.display = DisplayStyle.Flex;
            revealed.OnShow();
            return true;
        }

        /// <summary>Scene-unload safety net (spec §10): dispose everything, top first.</summary>
        public void DisposeAll()
        {
            for (int i = _screens.Count - 1; i >= 0; i--)
            {
                _screens[i].Dispose();
            }
            _screens.Clear();
        }
    }
}
