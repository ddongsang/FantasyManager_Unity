using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>Everything RecruitStartPopup needs, injected by RecruitScreen (args bag precedent: GachaScreenArgs).</summary>
    public sealed class RecruitStartPopupArgs
    {
        public VisualTreeAsset Tree;                       // RecruitStartPopup.uxml
        public IRecruitService Recruit;
        public IPlayerWallet Wallet;
        public IGameDataProvider Data;
        public int SlotIndex;
        public IReadOnlyList<string> InitialTags;          // the screen's remembered selection (pre-fill)
        public Action<IReadOnlyList<string>> OnTagsChanged; // every toggle (kept even if the popup is cancelled)
        public Action<IReadOnlyList<string>> OnStarted;     // Start succeeded, called just before the popup closes
        public Action RequestBack;                         // ✕ / backdrop → UiRoot.HandleBack (cancel)
        public Action Close;                               // success → ScreenStack.Pop
        public ToastLayer Toast;                           // shared toast (spec §19); null = warn + no-op
    }

    /// <summary>
    /// Recruit start popup (acquisition spec §10.5, mockup 10 right side). Overlay dialog like
    /// HeroDetailScreen: ✕ / backdrop click / Esc = cancel. Content: title "모집 · 슬롯 {n}", 4-column tag grid
    /// (Class then Personality, RecruitTagTable file order; at MaxTags the unselected buttons disable), info box,
    /// "모집 시작 · Gold {cost}" (dimmed with .btn--blocked but still clickable when gold is short or the slot
    /// is not startable; a blocked click toasts the reason). Start → <c>recruit.Start(slot, tags)</c>:
    /// success → <c>OnStarted</c> then <c>Close</c>; failure → failure toast, popup stays. Re-evaluates on wallet.Changed. Ctor-injected deps only; every
    /// binding goes through the base helpers (ctor ↔ Dispose).
    /// </summary>
    public sealed class RecruitStartPopup : ScreenController
    {
        private const string TagButtonClass = "tag-btn";
        private const string TagButtonOnClass = "tag-btn--on";
        private const string BlockedClass = "btn--blocked";

        private sealed class TagButton
        {
            public string Token;
            public Button Button;
        }

        private readonly RecruitStartPopupArgs _args;
        private readonly List<TagButton> _tagButtons = new();
        private readonly List<string> _selected;
        private readonly Dictionary<string, string> _names = new();

        private readonly VisualElement _backdrop;
        private readonly Label _tagSummary;
        private readonly Button _startButton;

        private bool _pressStartedOnBackdrop;

        public RecruitStartPopup(RecruitStartPopupArgs args)
            : base(args?.Tree)
        {
            _args = args ?? new RecruitStartPopupArgs();

            _tagSummary = Require<Label>("tag-summary");
            _startButton = Require<Button>("btn-start");
            SetText(Require<Label>("popup-title"), $"모집 · 슬롯 {_args.SlotIndex + 1}");

            if (_args.Recruit == null) Log.Error("RecruitStartPopup: IRecruitService is null — recruiting disabled.");

            var tokens = new List<string>();
            BuildTagButtons(Require<VisualElement>("tag-class-grid"), Require<VisualElement>("tag-personality-grid"), tokens);
            _selected = RecruitUiRules.Prefill(_args.InitialTags, tokens, _args.Recruit?.MaxTags ?? 0);

            RegisterClick(Require<Button>("btn-close"), OnCancelClicked);
            RegisterClick(_startButton, OnStartClicked);
            _backdrop = Require<VisualElement>("backdrop");
            RegisterCallback<PointerDownEvent>(_backdrop, OnBackdropPointerDown);
            RegisterCallback<ClickEvent>(_backdrop, OnBackdropClicked);
            if (_args.Wallet != null)
            {
                Subscribe(() => _args.Wallet.Changed += OnWalletChanged, () => _args.Wallet.Changed -= OnWalletChanged);
            }

            Refresh();
        }

        // ── Build ────────────────────────────────────────────────────────

        // Class tags first, then everything else (Personality) — each in RecruitTagTable file order.
        private void BuildTagButtons(VisualElement classGrid, VisualElement personalityGrid, List<string> tokens)
        {
            IReadOnlyList<RecruitTagData> tags = _args.Data != null
                ? _args.Data.GetRows<RecruitTagData>()
                : Array.Empty<RecruitTagData>();

            for (int i = 0; i < tags.Count; i++)
            {
                RecruitTagData tag = tags[i];
                if (tag == null || string.IsNullOrEmpty(tag.TagToken)) continue;
                if (tag.Category == RecruitDataValidator.CategoryClass) AddTagButton(classGrid, tag, tokens);
            }
            for (int i = 0; i < tags.Count; i++)
            {
                RecruitTagData tag = tags[i];
                if (tag == null || string.IsNullOrEmpty(tag.TagToken)) continue;
                if (tag.Category != RecruitDataValidator.CategoryClass) AddTagButton(personalityGrid, tag, tokens);
            }
        }

        private void AddTagButton(VisualElement grid, RecruitTagData tag, List<string> tokens)
        {
            if (grid == null) return;

            string token = tag.TagToken;
            string display = string.IsNullOrEmpty(tag.DisplayName) ? token : tag.DisplayName;
            var button = new Button { text = display };
            button.AddToClassList("btn");
            button.AddToClassList("btn--secondary");
            button.AddToClassList(TagButtonClass);
            grid.Add(button);

            tokens.Add(token);
            _names[token] = display;
            _tagButtons.Add(new TagButton { Token = token, Button = button });
            RegisterClick(button, () => ToggleTag(token)); // one closure per tag, created once in the ctor
        }

        // ── State → view ─────────────────────────────────────────────────

        private void Refresh()
        {
            if (IsDisposed) return;
            IRecruitService recruit = _args.Recruit;
            if (recruit == null) return;

            bool full = RecruitUiRules.IsFull(_selected.Count, recruit.MaxTags);
            for (int i = 0; i < _tagButtons.Count; i++)
            {
                TagButton tag = _tagButtons[i];
                bool on = _selected.Contains(tag.Token);
                if (on) tag.Button.AddToClassList(TagButtonOnClass);
                else tag.Button.RemoveFromClassList(TagButtonOnClass);
                tag.Button.SetEnabled(on || !full); // at MaxTags only the selected ones stay clickable
            }

            SetText(_tagSummary, _selected.Count == 0
                ? $"선택 태그 없음 — 편향 없는 무작위 모집 (최대 {recruit.MaxTags}개)"
                : $"선택 태그: {RecruitUiRules.JoinNames(_selected, _names)} — 해당 태그 영웅 등장 확률↑ (유일 조건 아님)");

            SetText(_startButton, $"모집 시작 · Gold {recruit.GoldCost:N0}");
            AcquisitionFailReason reason = StartBlocker(recruit);
            // Never SetEnabled(false): a blocked button stays clickable and toasts the reason (spec §19.5.1).
            _startButton?.EnableInClassList(BlockedClass, reason != AcquisitionFailReason.None);
        }

        // Why the start button is disabled (None = startable). The service re-validates the slot itself.
        private AcquisitionFailReason StartBlocker(IRecruitService recruit)
        {
            if (_args.SlotIndex < 0 || _args.SlotIndex >= recruit.ConfiguredSlotCount) return AcquisitionFailReason.InvalidSlot;
            if (_args.Wallet != null && !_args.Wallet.CanAfford(CurrencyId.Gold, recruit.GoldCost)) return AcquisitionFailReason.InsufficientGold;
            return AcquisitionFailReason.None;
        }

        private static void SetText(TextElement element, string text)
        {
            if (element != null && element.text != text) element.text = text;
        }

        // ── Input ────────────────────────────────────────────────────────

        private void OnWalletChanged(CurrencyId _) => Refresh();

        private void ToggleTag(string token)
        {
            if (IsDisposed || _args.Recruit == null) return;

            if (RecruitUiRules.ToggleTag(_selected, token, _args.Recruit.MaxTags))
            {
                _args.OnTagsChanged?.Invoke(_selected.ToArray());
            }
            Refresh();
        }

        private void ShowFailureToast(string text)
        {
            if (_args.Toast == null)
            {
                Log.Warn($"RecruitStartPopup: ToastLayer missing — '{text}' not shown.");
                return;
            }
            _args.Toast.Show(text, ToastKind.Failure);
        }

        private void OnStartClicked()
        {
            if (IsDisposed || _args.Recruit == null) return;

            // Recompute now — the Refresh-time value may be stale (spec §19.5.1).
            AcquisitionFailReason blocker = StartBlocker(_args.Recruit);
            if (blocker != AcquisitionFailReason.None)
            {
                ShowFailureToast(AcquisitionText.Of(blocker));
                return;
            }

            RecruitStartOutcome outcome = _args.Recruit.Start(_args.SlotIndex, _selected);
            if (!outcome.Success)
            {
                ShowFailureToast(AcquisitionText.Of(outcome.Reason));
                Refresh();
                return;
            }

            _args.OnStarted?.Invoke(_selected.ToArray());
            _args.Close?.Invoke();
        }

        private void OnCancelClicked() => _args.RequestBack?.Invoke();

        // Only a click that both STARTS and ends on the dim backdrop cancels (same rule as HeroDetailScreen).
        private void OnBackdropPointerDown(PointerDownEvent evt) => _pressStartedOnBackdrop = evt.target == _backdrop;

        private void OnBackdropClicked(ClickEvent evt)
        {
            bool close = _pressStartedOnBackdrop && evt.target == _backdrop;
            _pressStartedOnBackdrop = false;
            if (close) _args.RequestBack?.Invoke();
        }
    }
}
