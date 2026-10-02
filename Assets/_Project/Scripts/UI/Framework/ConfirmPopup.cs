using System;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Common OK/Cancel popup (meta-ui spec §2.1, style-guide §9). A
    /// ScreenController so it unbinds on Dispose like any screen; owned and
    /// disposed by ModalLayer. Back/Esc = Cancel.
    /// </summary>
    public sealed class ConfirmPopup : ScreenController
    {
        private readonly Action _onOk;
        private readonly Action _onCancel;
        private readonly Action<ConfirmPopup> _onClosed;
        private bool _resolved;

        // root: instantiated ConfirmPopup.uxml (or a hand-built tree in tests).
        public ConfirmPopup(VisualElement root, string title, string body, string okLabel, string cancelLabel,
            Action onOk, Action onCancel, Action<ConfirmPopup> onClosed)
            : base(root)
        {
            _onOk = onOk;
            _onCancel = onCancel;
            _onClosed = onClosed;

            Label titleLabel = Require<Label>("confirm-title");
            Label bodyLabel = Require<Label>("confirm-body");
            Button okButton = Require<Button>("confirm-ok");
            Button cancelButton = Require<Button>("confirm-cancel");

            if (titleLabel != null) titleLabel.text = title;
            if (bodyLabel != null) bodyLabel.text = body;
            if (okButton != null) okButton.text = okLabel;
            if (cancelButton != null) cancelButton.text = cancelLabel;

            RegisterClick(okButton, Confirm);
            RegisterClick(cancelButton, Cancel);
        }

        public void Confirm() => Resolve(_onOk);

        public void Cancel() => Resolve(_onCancel);

        public override bool OnBackRequested()
        {
            Cancel();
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
