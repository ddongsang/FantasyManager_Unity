using System;
using FantasyManager.Core;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Popup host above the screen stack (meta-ui spec §2.1). One modal at a
    /// time in v1. The popup's .modal-dim root blocks pointer input behind it.
    /// </summary>
    public sealed class ModalLayer
    {
        private readonly VisualElement _layer;
        private readonly Func<VisualElement> _confirmRootFactory;
        private ConfirmPopup _current;

        // confirmRootFactory instantiates ConfirmPopup.uxml (UiRoot passes the
        // catalog's tree; tests pass a hand-built element tree).
        public ModalLayer(VisualElement layer, Func<VisualElement> confirmRootFactory)
        {
            _layer = layer;
            _confirmRootFactory = confirmRootFactory;
        }

        public bool HasModal => _current != null;

        /// <summary>Test seam: the open popup (Confirm()/Cancel() without a panel to click on).</summary>
        internal ConfirmPopup Current => _current;

        /// <summary>
        /// Shows a confirm popup. Returns false (and warns) if one is already open.
        /// <paramref name="cancelLabel"/> null = one-button popup (no cancel button, Back/Esc = OK — map-terrain §6.2).
        /// </summary>
        public bool ShowConfirm(string title, string body, string okLabel, string cancelLabel,
            Action onOk, Action onCancel = null)
        {
            if (_current != null)
            {
                Log.Warn("ModalLayer: a modal is already open; ShowConfirm ignored.");
                return false;
            }

            VisualElement root = _confirmRootFactory?.Invoke();
            if (root == null)
            {
                Log.Error("ModalLayer: confirm popup tree missing — check UiScreenCatalog.");
                return false;
            }

            var popup = new ConfirmPopup(root, title, body, okLabel, cancelLabel, onOk, onCancel, Dismiss);
            _current = popup;
            _layer.Add(popup.Root);
            popup.OnShow();
            return true;
        }

        /// <summary>Back/Esc: the open modal consumes it (as Cancel). false when no modal.</summary>
        public bool TryHandleBack()
        {
            if (_current == null) return false;
            _current.OnBackRequested();
            return true;
        }

        public void DisposeAll()
        {
            ConfirmPopup popup = _current;
            _current = null;
            popup?.Dispose();
        }

        private void Dismiss(ConfirmPopup popup)
        {
            if (_current != popup) return;
            _current = null;
            popup.OnHide();
            popup.Dispose();
        }
    }
}
