using System;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// What a timed slot card displays (acquisition spec §10.6). Deliberately a small
    /// service-agnostic struct so recruit and breeding feed the same card: the owner
    /// builds it from its own slot view plus its own "can afford the skip" decision and
    /// its own sub-line (recruit = chosen tag names). No result (hero / child) is ever
    /// part of it — running slots stay a surprise.
    /// </summary>
    public readonly struct TimedSlotDisplay
    {
        public readonly SlotState State;
        public readonly TimeSpan Remaining;      // Running only
        public readonly long SkipGemCost;        // Running only
        public readonly bool CanAffordSkip;
        public readonly string SubText;          // Running / Ready small line under the timer; null/empty = hidden

        public TimedSlotDisplay(SlotState state, TimeSpan remaining, long skipGemCost, bool canAffordSkip, string subText = null)
        {
            State = state;
            Remaining = remaining;
            SkipGemCost = skipGemCost;
            CanAffordSkip = canAffordSkip;
            SubText = subText;
        }

        public static TimedSlotDisplay From(RecruitSlotView view, bool canAffordSkip, string subText = null) =>
            new TimedSlotDisplay(view.State, view.Remaining, view.SkipGemCost, canAffordSkip, subText);
    }

    /// <summary>
    /// Shared timed-slot card (recruit + breeding, acquisition spec §10.6, mockup 06): a tall fixed-width
    /// card. Empty = "＋" + owner-supplied action text (clicking the card calls <c>onEmptyClicked(index)</c>) /
    /// Running = progress label + HH:MM:SS + sub-line + skip button (disabled when gems are short) /
    /// Ready = "완료" + sub-line + "수령" button. Running / Ready card bodies do nothing on click; only their
    /// inner buttons act (<c>onClaim</c> / <c>onSkip</c>) and those stop their ClickEvent from reaching the
    /// card. The owner calls <see cref="Bind"/> from its 0.5s poll. Plain C# IDisposable: callbacks are
    /// bound in the ctor (-= then +=) and unbound in <see cref="Dispose"/>, which the owner calls from its
    /// OnDispose.
    /// </summary>
    public sealed class TimedSlotRowView : IDisposable
    {
        public const string EmptyClass = "slot-row--empty";
        public const string RunningClass = "slot-row--running";
        public const string ReadyClass = "slot-row--ready";
        public const string PlusText = "＋";
        public const string ReadyText = "완료";
        public const string ClaimText = "수령";
        public const string DefaultEmptyActionText = "시작 ▸";

        private static readonly string[] StateClasses = { EmptyClass, RunningClass, ReadyClass };

        private readonly int _index;
        private readonly string _runningLabel;
        private readonly string _emptyActionText;
        private readonly Action<int> _onClaim;
        private readonly Action<int> _onSkip;
        private readonly Action<int> _onEmptyClicked;

        private readonly VisualElement _row;
        private readonly Label _plus;
        private readonly Label _status;
        private readonly Label _time;
        private readonly Label _sub;
        private readonly Button _skipButton;
        private readonly Button _claimButton;
        private SlotState _state = SlotState.Empty;
        private bool _disposed;

        /// <summary>Element to add to the owner's card row.</summary>
        public VisualElement Root { get; }

        public TimedSlotRowView(VisualTreeAsset tree, int index, string runningLabel, string emptyActionText,
            Action<int> onClaim, Action<int> onSkip, Action<int> onEmptyClicked)
            : this(tree != null ? tree.Instantiate() : CreateMissingTreeRoot(), index, runningLabel, emptyActionText,
                onClaim, onSkip, onEmptyClicked)
        {
        }

        // Ready-made root: the EditMode test seam (a plain VisualElement tree works without a panel).
        internal TimedSlotRowView(VisualElement root, int index, string runningLabel, string emptyActionText,
            Action<int> onClaim, Action<int> onSkip, Action<int> onEmptyClicked)
        {
            Root = root ?? new VisualElement();
            // tree.Instantiate() wraps .slot-row in an unstyled TemplateContainer. Cards sit side by side with a
            // fixed width (set on .slot-row), so the wrapper must neither grow nor shrink in the owner's row.
            Root.style.flexGrow = 0;
            Root.style.flexShrink = 0;
            _index = index;
            _runningLabel = string.IsNullOrEmpty(runningLabel) ? "진행 중" : runningLabel;
            _emptyActionText = string.IsNullOrEmpty(emptyActionText) ? DefaultEmptyActionText : emptyActionText;
            _onClaim = onClaim;
            _onSkip = onSkip;
            _onEmptyClicked = onEmptyClicked;

            _row = Query<VisualElement>("slot-row");
            _plus = Query<Label>("slot-plus");
            _status = Query<Label>("slot-status");
            _time = Query<Label>("slot-time");
            _sub = Query<Label>("slot-sub");
            _skipButton = Query<Button>("btn-skip");
            _claimButton = Query<Button>("btn-claim");

            Label indexLabel = Query<Label>("slot-index");
            if (indexLabel != null) indexLabel.text = $"슬롯 {index + 1}";
            if (_plus != null) _plus.text = PlusText;

            // The card click only matters in the Empty state (see CardClicked). Inner buttons stop their
            // ClickEvent so it never reaches the card.
            if (_row != null)
            {
                _row.UnregisterCallback<ClickEvent>(OnRowClicked); // -= then +=
                _row.RegisterCallback<ClickEvent>(OnRowClicked);
            }
            if (_skipButton != null)
            {
                _skipButton.clicked -= OnSkipClicked;
                _skipButton.clicked += OnSkipClicked;
                _skipButton.UnregisterCallback<ClickEvent>(OnButtonClickEvent);
                _skipButton.RegisterCallback<ClickEvent>(OnButtonClickEvent);
            }
            if (_claimButton != null)
            {
                _claimButton.clicked -= OnClaimClicked;
                _claimButton.clicked += OnClaimClicked;
                _claimButton.UnregisterCallback<ClickEvent>(OnButtonClickEvent);
                _claimButton.RegisterCallback<ClickEvent>(OnButtonClickEvent);
            }

            Bind(new TimedSlotDisplay(SlotState.Empty, TimeSpan.Zero, 0, false));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _row?.UnregisterCallback<ClickEvent>(OnRowClicked);
            if (_skipButton != null)
            {
                _skipButton.clicked -= OnSkipClicked;
                _skipButton.UnregisterCallback<ClickEvent>(OnButtonClickEvent);
            }
            if (_claimButton != null)
            {
                _claimButton.clicked -= OnClaimClicked;
                _claimButton.UnregisterCallback<ClickEvent>(OnButtonClickEvent);
            }
            Root.RemoveFromHierarchy();
        }

        /// <summary>Applies the slot state to the card (idempotent, cheap — called every poll).</summary>
        public void Bind(in TimedSlotDisplay display)
        {
            _state = display.State;
            string stateClass = display.State switch
            {
                SlotState.Running => RunningClass,
                SlotState.Ready => ReadyClass,
                _ => EmptyClass,
            };
            UiStyleClasses.SetExclusive(_row, StateClasses, stateClass);

            switch (display.State)
            {
                case SlotState.Running:
                    SetVisible(_plus, false);
                    SetText(_status, "● " + _runningLabel);
                    SetText(_time, FormatRemaining(display.Remaining));
                    SetVisible(_time, true);
                    BindSub(display.SubText);
                    SetText(_skipButton, $"보석 {display.SkipGemCost:N0} 즉시 완료");
                    SetVisible(_skipButton, true);
                    _skipButton?.SetEnabled(display.CanAffordSkip);
                    SetVisible(_claimButton, false);
                    break;

                case SlotState.Ready:
                    SetVisible(_plus, false);
                    SetText(_status, ReadyText);
                    SetVisible(_time, false);
                    BindSub(display.SubText);
                    SetVisible(_skipButton, false);
                    SetText(_claimButton, ClaimText);
                    SetVisible(_claimButton, true);
                    break;

                default:
                    SetVisible(_plus, true);
                    SetText(_status, _emptyActionText);
                    SetVisible(_time, false);
                    BindSub(null);
                    SetVisible(_skipButton, false);
                    SetVisible(_claimButton, false);
                    break;
            }
        }

        /// <summary>HH:MM:SS with hours not wrapped at 24 (a 24h timer reads 24:00:00). Rounds partial seconds up.</summary>
        public static string FormatRemaining(TimeSpan remaining)
        {
            if (remaining <= TimeSpan.Zero) return "00:00:00";
            long total = (long)Math.Ceiling(remaining.TotalSeconds);
            return $"{total / 3600:00}:{total % 3600 / 60:00}:{total % 60:00}";
        }

        private void BindSub(string text)
        {
            bool has = !string.IsNullOrEmpty(text);
            if (has) SetText(_sub, text);
            SetVisible(_sub, has);
        }

        // Card tap. Test seam: EditMode has no panel to dispatch a real ClickEvent.
        private void OnRowClicked(ClickEvent evt) => CardClicked();

        // Only an Empty card reacts (opens the owner's start popup); Running / Ready bodies are inert.
        internal void CardClicked()
        {
            if (_disposed || _state != SlotState.Empty) return;
            _onEmptyClicked?.Invoke(_index);
        }

        // Inner button clicks must not also reach the card (spec §10.6).
        internal static void OnButtonClickEvent(ClickEvent evt) => evt.StopPropagation();

        private void OnSkipClicked() => _onSkip?.Invoke(_index);

        private void OnClaimClicked() => _onClaim?.Invoke(_index);

        private T Query<T>(string name) where T : VisualElement
        {
            T element = Root.Q<T>(name);
            if (element == null) Log.Error($"TimedSlotRowView: element '{name}' ({typeof(T).Name}) not found in UXML.");
            return element;
        }

        private static void SetText(TextElement element, string text)
        {
            if (element != null && element.text != text) element.text = text;
        }

        private static void SetVisible(VisualElement element, bool visible)
        {
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static VisualElement CreateMissingTreeRoot()
        {
            Log.Error("TimedSlotRowView: VisualTreeAsset is null — check UiScreenCatalog wiring.");
            return new VisualElement();
        }
    }
}
