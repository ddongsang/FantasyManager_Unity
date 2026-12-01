using System;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Common OK/Cancel popup (meta-ui spec §2.1, style-guide §9). A
    /// ScreenController so it unbinds on Dispose like any screen; owned and
    /// disposed by ModalLayer. Back/Esc = Cancel.
    /// One-button mode (map-terrain §6.2): <c>cancelLabel == null</c> → the cancel
    /// button is hidden and Back/Esc = OK (the only way out is the OK action).
    /// </summary>
    public sealed class ConfirmPopup : ScreenController
    {
        private readonly Action _onOk;
        private readonly Action _onCancel;
        private readonly Action<ConfirmPopup> _onClosed;
        private readonly bool _singleButton;
        private bool _resolved;

        // root: instantiated ConfirmPopup.uxml (or a hand-built tree in tests).
        public ConfirmPopup(VisualElement root, string title, string body, string okLabel, string cancelLabel,
            Action onOk, Action onCancel, Action<ConfirmPopup> onClosed)
            : base(root)
        {
            _onOk = onOk;
            _onCancel = onCancel;
            _onClosed = onClosed;
            _singleButton = cancelLabel == null;

            Label titleLabel = Require<Label>("confirm-title");
            Label bodyLabel = Require<Label>("confirm-body");
            Button okButton = Require<Button>("confirm-ok");
            Button cancelButton = Require<Button>("confirm-cancel");

            if (titleLabel != null) titleLabel.text = title;
            if (bodyLabel != null) bodyLabel.text = body;
            if (okButton != null) okButton.text = okLabel;
            if (cancelButton != null)
            {
                cancelButton.text = cancelLabel ?? string.Empty;
                cancelButton.style.display = _singleButton ? DisplayStyle.None : DisplayStyle.Flex;
            }

            RegisterClick(okButton, Confirm);
            if (!_singleButton) RegisterClick(cancelButton, Cancel);
        }

        /// <summary>One-button mode (<c>cancelLabel == null</c>): no cancel button, Back/Esc = OK.</summary>
        public bool IsSingleButton => _singleButton;

        public void Confirm() => Resolve(_onOk);

        public void Cancel() => Resolve(_onCancel);

        public override bool OnBackRequested()
        {
            if (_singleButton) Confirm(); // map-terrain §6.2: back = the only button
            else Cancel();
            return true;
        }

        // Close first (layer disposes us), then run the callback — so the
        // callback may open another confirm. _resolved blocks double-fire
        // (double click / click + Esc in the same frame).
        private void Resolve(Action callback)
        {
            if (_resolved) return;
            _resolved = true;
            _onClosed?.Invoke(this);
            callback?.Invoke();
        }
    }
}
