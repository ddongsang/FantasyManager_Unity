using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>Everything BreedingScreen needs, injected by LobbyEntry (args bag precedent: RecruitScreenArgs).</summary>
    public sealed class BreedingScreenArgs
    {
        public VisualTreeAsset Tree;             // Breeding.uxml
        public VisualTreeAsset SlotCardTree;     // BreedingSlotCard.uxml (per-screen card template, spec §10.6)
        public VisualTreeAsset StartPopupTree;   // BreedingStartPopup.uxml
        public VisualTreeAsset ResultTree;       // BreedingResult.uxml
        public VisualTreeAsset CardTree;         // CollectionCard.uxml (parent cards in the popup + pick mode)
        public VisualTreeAsset CollectionTree;   // Collection.uxml (pick mode)

        public IBreedingSlots Breeding;
        public IPlayerWallet Wallet;
        public IGameDataProvider Data;
        public IHeroCollection Heroes;

        public Action<ScreenController> PushOverlay;  // popup / result overlay push (ScreenStack overlay:true)
        public Action<ScreenController> PushScreen;   // full-screen push (collection pick mode)
        public Action PopTop;                         // overlay close (ScreenStack.Pop)
        public Action RequestBack;                    // ← button / popup cancel → UiRoot.HandleBack
        public Action<string> OpenHero;               // result "상세 보기" → LobbyEntry.OpenHeroDetail (clears NEW)
    }

    /// <summary>
    /// Breeding screen (acquisition spec §10.7, mockup 06 frame — same frame as RecruitScreen): a centered
    /// horizontal row of wide capsule slot cards (TimedSlotRowView + BreedingSlotCard template). Only the
    /// configured slots plus in-use preserved extras are shown (RecruitUiRules.IsSlotVisible). An empty card
    /// click pushes BreedingStartPopup (overlay); running / ready cards act through their buttons
    /// (skip / claim → BreedingResultScreen). Running / ready cards show the two parent names (inputs, Q-A4-1);
    /// the child stays hidden.
    ///
    /// The parent choices are remembered for the screen's lifetime (<see cref="BreedingParentSelection"/>,
    /// Q-A4-2) and shared with every popup it opens.
    ///
    /// Lifecycle: same as RecruitScreen — 0.5s poll created paused in the ctor, resumed in OnShow, paused in
    /// OnHide / OnDispose; wallet.Changed re-renders; CurrencyBar and card views are disposed in OnDispose.
    /// </summary>
    public sealed class BreedingScreen : ScreenController
    {
        private const string RunningLabel = "배양 중";
        private const string ReadyLabel = "배양 완료";
        private const string EmptyActionText = "교배 시작 ▸";
        private const long PollMilliseconds = 500;

        private readonly BreedingScreenArgs _args;
        private readonly CurrencyBar _currencyBar;
        private readonly List<TimedSlotRowView> _rows = new();
        private readonly BreedingParentSelection _selection = new();

        private readonly Label _slotUsage;
        private readonly Label _status;
        private readonly IVisualElementScheduledItem _poll;

        private string _actionError;      // last failed claim / skip text; cleared on the next user action / OnShow

        public BreedingScreen(BreedingScreenArgs args)
            : base(args?.Tree)
        {
            _args = args ?? new BreedingScreenArgs();

            _slotUsage = Require<Label>("slot-usage");
            _status = Require<Label>("status-label");

            VisualElement currencyContainer = Require<VisualElement>("currency-bar");
            if (currencyContainer != null && _args.Wallet != null && _args.Breeding != null)
            {
                string essenceKey = _args.Breeding.GetCost().EssenceKey; // never hard-coded (spec §10.1)
                _currencyBar = new CurrencyBar(currencyContainer, _args.Wallet, _args.Data,
                    new[] { CurrencyId.Gold, CurrencyId.Essence(essenceKey), CurrencyId.Gem });
            }

            if (_args.Breeding == null) Log.Error("BreedingScreen: IBreedingSlots is null — breeding disabled.");

            BuildSlotRows(Require<VisualElement>("slot-list"));

            RegisterClick(Require<Button>("btn-back"), OnBackClicked);
            if (_args.Wallet != null)
            {
                Subscribe(() => _args.Wallet.Changed += OnWalletChanged, () => _args.Wallet.Changed -= OnWalletChanged);
            }

            // Created paused: OnShow resumes, OnHide / OnDispose pause (spec §10.6).
            _poll = Root.schedule.Execute(Refresh).Every(PollMilliseconds);
            _poll.Pause();

            Refresh();
        }

        public override void OnShow()
        {
            _actionError = null;
            Refresh();
            _poll?.Resume();
        }

        public override void OnHide() => _poll?.Pause();

        protected override void OnDispose()
        {
            _poll?.Pause();
            for (int i = 0; i < _rows.Count; i++) _rows[i].Dispose();
            _rows.Clear();
            _currencyBar?.Dispose();
        }

        // ── Build ────────────────────────────────────────────────────────

        private void BuildSlotRows(VisualElement list)
        {
            if (list == null || _args.Breeding == null) return;
            for (int i = 0; i < _args.Breeding.SlotCount; i++)
            {
                var row = new TimedSlotRowView(_args.SlotCardTree, i, RunningLabel, EmptyActionText,
                    OnClaimClicked, OnSkipClicked, OnEmptyClicked, ReadyLabel);
                list.Add(row.Root);
                _rows.Add(row);
            }
        }

        // ── State → view ─────────────────────────────────────────────────

        // 0.5s poll target + every state change. Cheap: a few labels and buttons.
        internal void Refresh()
        {
            if (IsDisposed) return;

            IBreedingSlots breeding = _args.Breeding;
            if (breeding == null) return;

            int configured = breeding.ConfiguredSlotCount;
            int inUse = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                BreedingSlotView view = breeding.GetSlot(i);
                if (i < configured && view.State != SlotState.Empty) inUse++; // "n / configured" never exceeds 100%

                bool canAffordSkip = view.State == SlotState.Running && CanAffordSkip(view);
                string sub = view.State == SlotState.Empty ? null : ParentsText(view);
                _rows[i].Bind(TimedSlotDisplay.From(view, canAffordSkip, sub));
                SetDisplay(_rows[i].Root, RecruitUiRules.IsSlotVisible(i, configured, view.State));
            }

            SetText(_slotUsage, RecruitUiRules.UsageText(inUse, configured));
            if (_status != null)
            {
                SetText(_status, _actionError ?? string.Empty);
                SetDisplay(_status, !string.IsNullOrEmpty(_actionError));
            }
        }

        private bool CanAffordSkip(in BreedingSlotView view) =>
            _args.Wallet == null || _args.Wallet.CanAfford(CurrencyId.Gem, view.SkipGemCost);

        // Parent names of a running / ready card. A parent that is gone falls back to "?" — the slot view
        // intentionally carries no snapshot (the child stays hidden), v1 has no hero-removal path anyway.
        private string ParentsText(in BreedingSlotView view)
        {
            string a = BreedingUiRules.ParentName(HeroOf(view.Parent1Id), null, _args.Data);
            string b = BreedingUiRules.ParentName(HeroOf(view.Parent2Id), null, _args.Data);
            return BreedingUiRules.ParentsSubText(a, b);
        }

        private HeroInfo HeroOf(string heroId) => string.IsNullOrEmpty(heroId) ? null : _args.Heroes?.Get(heroId);

        private static void SetText(TextElement element, string text)
        {
            if (element != null && element.text != text) element.text = text;
        }

        private static void SetDisplay(VisualElement element, bool visible)
        {
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ── Input ────────────────────────────────────────────────────────

        // A stale failure text must not outlive the wallet change that fixes it.
        private void OnWalletChanged(CurrencyId _)
        {
            _actionError = null;
            Refresh();
        }

        // Empty card → start popup for that slot. Preserved extra slots (>= configured) are claim-only.
        private void OnEmptyClicked(int slot)
        {
            if (IsDisposed || _args.Breeding == null) return;
            if (slot < 0 || slot >= _args.Breeding.ConfiguredSlotCount) return;

            if (_args.PushOverlay == null || _args.StartPopupTree == null)
            {
                Log.Error("BreedingScreen: BreedingStartPopup UXML / push delegate missing — cannot start a breeding.");
                return;
            }

            _actionError = null;
            _args.PushOverlay(new BreedingStartPopup(new BreedingStartPopupArgs
            {
                Tree = _args.StartPopupTree,
                CardTree = _args.CardTree,
                CollectionTree = _args.CollectionTree,
                Breeding = _args.Breeding,
                Wallet = _args.Wallet,
                Data = _args.Data,
                Heroes = _args.Heroes,
                SlotIndex = slot,
                Selection = _selection,
                PushScreen = _args.PushScreen,
                RequestBack = _args.RequestBack,
                Close = _args.PopTop,
            }));
        }

        private void OnClaimClicked(int slot)
        {
            if (IsDisposed || _args.Breeding == null) return;
            ShowResult(_args.Breeding.Claim(slot));
        }

        private void OnSkipClicked(int slot)
        {
            if (IsDisposed || _args.Breeding == null) return;
            ShowResult(_args.Breeding.SkipAndClaim(slot));
        }

        private void ShowResult(AcquireOutcome outcome)
        {
            if (!outcome.Success)
            {
                _actionError = AcquisitionText.Of(outcome.Reason);
                Refresh();
                return;
            }

            _actionError = null;
            Refresh(); // the claimed slot is empty now

            if (_args.PushOverlay == null || _args.ResultTree == null)
            {
                Log.Error("BreedingScreen: BreedingResult UXML / push delegate missing — result not shown (child was added).");
                return;
            }

            // Opening the result is NOT a detail open: NEW stays on the child until "상세 보기" (spec §10.12).
            _args.PushOverlay(new BreedingResultScreen(new BreedingResultArgs
            {
                Tree = _args.ResultTree,
                Data = _args.Data,
                Heroes = _args.Heroes,
                HeroId = outcome.Hero.HeroId,
                Close = _args.PopTop,
                OpenDetail = _args.OpenHero,
            }));
        }

        private void OnBackClicked() => _args.RequestBack?.Invoke();
    }
}
