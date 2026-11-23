using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    public enum ToastKind
    {
        Success,
        Failure,
    }

    /// <summary>
    /// Shared toast pill (meta-ui spec §19). Plain C#, testable without a panel
    /// (Tick is the clock seam). UiRoot.Update feeds real time via Advance
    /// (Time.unscaledDeltaTime, clamped), so it is independent of Time.timeScale.
    /// Queue is unbounded; identical (text, kind) pairs never stack.
    /// </summary>
    public sealed class ToastLayer
    {
        private const float HoldSeconds = 1.8f;  // includes the 0.15s fade-in
        private const float FadeSeconds = 0.3f;
        internal const float MaxFrameSeconds = 0.25f; // a hitch never ends the hold in one frame (§19.4)

        private const string ToastClass = "toast";
        private const string IconClass = "toast-icon";
        private const string TextClass = "toast-text";
        private const string VisibleClass = "toast--visible";
        private const string SuccessClass = "toast--success";
        private const string FailureClass = "toast--failure";

        private struct Entry
        {
            public string Text;
            public ToastKind Kind;
        }

        private enum Phase
        {
            None,
            Hold,
            Fade,
        }

        private readonly VisualElement _layer;
        private readonly VisualElement _pill;
        private readonly Label _icon;
        private readonly Label _text;
        private readonly List<Entry> _queue = new List<Entry>();

        private Phase _phase = Phase.None;
        private float _remaining;
        private Entry _current;

        public ToastLayer(VisualElement layer)
        {
            _layer = layer;

            _pill = new VisualElement { pickingMode = PickingMode.Ignore };
            _pill.AddToClassList(ToastClass);

            _icon = new Label { pickingMode = PickingMode.Ignore };
            _icon.AddToClassList(IconClass);

            _text = new Label { pickingMode = PickingMode.Ignore };
            _text.AddToClassList(TextClass);

            _pill.Add(_icon);
            _pill.Add(_text);
            _layer.Add(_pill);
        }

        // ---- test seams ----
        internal string CurrentText => _phase == Phase.None ? null : _current.Text;
        internal ToastKind CurrentKind => _current.Kind;
        internal bool IsVisible => _pill.ClassListContains(VisibleClass);
        internal int PendingCount => _queue.Count;
        internal string LastAcceptedText { get; private set; }

        public void Show(string text, ToastKind kind)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            var entry = new Entry { Text = text, Kind = kind };

            if (_phase == Phase.None)
            {
                LastAcceptedText = text;
                Begin(entry);
                return;
            }

            if (Matches(_current, entry))
            {
                LastAcceptedText = text;
                Begin(entry); // reset hold / re-show during fade
                return;
            }

            for (int i = 0; i < _queue.Count; i++)
            {
                if (Matches(_queue[i], entry)) return; // keep position
            }

            LastAcceptedText = text;
            _queue.Add(entry);
        }

        public void DisposeAll()
        {
            _queue.Clear();
            _phase = Phase.None;
            _remaining = 0f;
            _current = default;
            _pill.RemoveFromClassList(VisibleClass);
            _pill.RemoveFromClassList(SuccessClass);
            _pill.RemoveFromClassList(FailureClass);
        }

        /// <summary>Per-frame real-time input from UiRoot.Update; dt is clamped to MaxFrameSeconds.</summary>
        public void Advance(float frameSeconds)
        {
            if (_phase == Phase.None || frameSeconds <= 0f) return;
            Tick(Math.Min(frameSeconds, MaxFrameSeconds));
        }

        /// <summary>Unclamped test seam. Advances at most one phase (hold -> fade -> next toast). Excess dt is dropped.</summary>
        internal void Tick(float seconds)
        {
            switch (_phase)
            {
                case Phase.Hold:
                    _remaining -= seconds;
                    if (_remaining <= 0f)
                    {
                        _pill.RemoveFromClassList(VisibleClass);
                        _phase = Phase.Fade;
                        _remaining = FadeSeconds;
                    }
                    break;

                case Phase.Fade:
                    _remaining -= seconds;
                    if (_remaining <= 0f)
                    {
                        _phase = Phase.None;
                        _current = default;
                        if (_queue.Count > 0)
                        {
                            Entry next = _queue[0];
                            _queue.RemoveAt(0);
                            Begin(next);
                        }
                    }
                    break;
            }
        }

        private static bool Matches(Entry a, Entry b) =>
            a.Kind == b.Kind && string.Equals(a.Text, b.Text, StringComparison.Ordinal);

        private void Begin(Entry entry)
        {
            _current = entry;
            _phase = Phase.Hold;
            _remaining = HoldSeconds;

            _text.text = entry.Text;
            _icon.text = entry.Kind == ToastKind.Success ? "✔" : "!";
            _pill.EnableInClassList(SuccessClass, entry.Kind == ToastKind.Success);
            _pill.EnableInClassList(FailureClass, entry.Kind == ToastKind.Failure);
            _pill.AddToClassList(VisibleClass);
        }
    }
}
