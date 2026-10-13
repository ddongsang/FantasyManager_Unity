using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>Everything RecruitScreen needs, injected by LobbyEntry (args bag precedent: GachaScreenArgs).</summary>
    public sealed class RecruitScreenArgs
    {
        public VisualTreeAsset Tree;          // Recruit.uxml
        public VisualTreeAsset SlotRowTree;   // RecruitSlotCard.uxml (per-screen card template, spec §10.6)
        public VisualTreeAsset StartPopupTree; // RecruitStartPopup.uxml
        public VisualTreeAsset ResultTree;    // AcquireResult.uxml
        public VisualTreeAsset CardTree;      // CollectionCard.uxml

        public IRecruitService Recruit;
        public IPlayerWallet Wallet;
        public IGameDataProvider Data;
        public IHeroCollection Heroes;

        public Action<ScreenController> PushOverlay;  // popup / result overlay push (ScreenStack overlay:true)
        public Action PopTop;                         // overlay close (ScreenStack.Pop)
        public Action RequestBack;                    // ← button / popup cancel → UiRoot.HandleBack
        public Action<string> OpenHero;               // result card → HeroDetail overlay
    }

    /// <summary>
    /// Recruit screen (acquisition spec §10.5, mockup 06 frame): a centered horizontal row of tall slot
    /// cards (TimedSlotRowView), no selection concept. Cards exist for slots 0..SlotCount-1 but only the
    /// configured slots plus in-use preserved extras are shown (RecruitUiRules.IsSlotVisible). An empty card
    /// click pushes RecruitStartPopup (overlay) for that slot; running / ready cards act through their
    /// buttons (skip / claim → AcquireResultScreen, 1 hero, no footer, no "again").
    ///
    /// Tag selection is remembered for the screen's lifetime and pre-fills each new popup. Every toggle in
    /// the popup updates it, so the last selection the user made is kept even when the popup is cancelled.
    ///
    /// Lifecycle: the cards refresh from a 0.5s poll (time flow is not an event, spec §10.6) — created
    /// paused in the ctor, resumed in OnShow, paused in OnHide and OnDispose. A popup / result pushed on
    /// top triggers OnHide (pause); popping it triggers OnShow (resume + refresh). Also re-renders on
    /// wallet.Changed. Every binding goes through the base helpers (ctor ↔ Dispose); the CurrencyBar and the
    /// card views are disposed in OnDispose.
    /// </summary>
    public sealed class RecruitScreen : ScreenController
    {
        private const string ResultTitle = "영입 결과";
        private const string RunningLabel = "모집 중";
        private const string ReadyLabel = "모집 완료";
        private const string EmptyActionText = "모집 시작 ▸";
        private const string NoTagsText = "태그 없음";
        private const long PollMilliseconds = 500;

        private readonly RecruitScreenArgs _args;
        private readonly CurrencyBar _currencyBar;
        private readonly List<TimedSlotRowView> _rows = new();
        private readonly List<string> _rememberedTags = new();   // tag tokens in click order; screen lifetime
        private readonly Dictionary<string, string> _tagNames = new();

        private readonly Label _slotUsage;
        private readonly Label _status;
        private readonly IVisualElementScheduledItem _poll;

        private string _actionError;      // last failed claim / skip text; cleared on the next user action / OnShow

        public RecruitScreen(RecruitScreenArgs args)
            : base(args?.Tree)
        {
            _args = args ?? new RecruitScreenArgs();

            _slotUsage = Require<Label>("slot-usage");
            _status = Require<Label>("status-label");

            VisualElement currencyContainer = Require<VisualElement>("currency-bar");
            if (currencyContainer != null && _args.Wallet != null)
            {
                _currencyBar = new CurrencyBar(currencyContainer, _args.Wallet, _args.Data,
                    new[] { CurrencyId.Gold, CurrencyId.Gem });
            }

            if (_args.Recruit == null) Log.Error("RecruitScreen: IRecruitService is null — recruiting disabled.");

            LoadTagNames();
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

        private void LoadTagNames()
        {
            if (_args.Data == null) return;
            IReadOnlyList<RecruitTagData> tags = _args.Data.GetRows<RecruitTagData>();
            for (int i = 0; i < tags.Count; i++)
            {
                RecruitTagData tag = tags[i];
                if (tag == null || string.IsNullOrEmpty(tag.TagToken)) continue;
                _tagNames[tag.TagToken] = string.IsNullOrEmpty(tag.DisplayName) ? tag.TagToken : tag.DisplayName;
            }
        }

        private void BuildSlotRows(VisualElement list)
        {
            if (list == null || _args.Recruit == null) return;
            for (int i = 0; i < _args.Recruit.SlotCount; i++)
            {
                var row = new TimedSlotRowView(_args.SlotRowTree, i, RunningLabel, EmptyActionText,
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

            IRecruitService recruit = _args.Recruit;
            if (recruit == null) return;

            int configured = recruit.ConfiguredSlotCount;
            int inUse = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                RecruitSlotView view = recruit.GetSlot(i);
                if (i < configured && view.State != SlotState.Empty) inUse++; // "n / configured" never exceeds 100% (preserved extras excluded)

                bool canAffordSkip = view.State == SlotState.Running && CanAffordSkip(view);
                string sub = view.State == SlotState.Empty ? null : TagsText(view.TagTokens);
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

        private bool CanAffordSkip(in RecruitSlotView view) =>
            _args.Wallet == null || _args.Wallet.CanAfford(CurrencyId.Gem, view.SkipGemCost);

        private string TagsText(IReadOnlyList<string> tokens) =>
            tokens == null || tokens.Count == 0 ? NoTagsText : RecruitUiRules.JoinNames(tokens, _tagNames);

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
            if (IsDisposed || _args.Recruit == null) return;
            if (slot < 0 || slot >= _args.Recruit.ConfiguredSlotCount) return;

            if (_args.PushOverlay == null || _args.StartPopupTree == null)
            {
                Log.Error("RecruitScreen: RecruitStartPopup UXML / push delegate missing — cannot start a recruit.");
                return;
            }

            _actionError = null;
            _args.PushOverlay(new RecruitStartPopup(new RecruitStartPopupArgs
            {
                Tree = _args.StartPopupTree,
                Recruit = _args.Recruit,
                Wallet = _args.Wallet,
                Data = _args.Data,
                SlotIndex = slot,
                InitialTags = _rememberedTags,
                OnTagsChanged = RememberTags,
                OnStarted = RememberTags,
                RequestBack = _args.RequestBack,
                Close = _args.PopTop,
            }));
        }

        private void RememberTags(IReadOnlyList<string> tags)
        {
            _rememberedTags.Clear();
            if (tags != null) _rememberedTags.AddRange(tags);
        }

        private void OnClaimClicked(int slot)
        {
            if (IsDisposed || _args.Recruit == null) return;
            ShowResult(_args.Recruit.Claim(slot));
        }

        private void OnSkipClicked(int slot)
        {
            if (IsDisposed || _args.Recruit == null) return;
            ShowResult(_args.Recruit.SkipAndClaim(slot));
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
                Log.Error("RecruitScreen: AcquireResult UXML / push delegate missing — result not shown (hero was added).");
                return;
            }

            _args.PushOverlay(new AcquireResultScreen(new AcquireResultArgs
            {
                Tree = _args.ResultTree,
                CardTree = _args.CardTree,
                Results = new[] { outcome.Hero },
                Title = ResultTitle,
                Footer = null,
                Again = null,
                Wallet = _args.Wallet,
                Data = _args.Data,
                Heroes = _args.Heroes,
                OpenHero = _args.OpenHero,
                Close = _args.PopTop,
            }));
        }

        private void OnBackClicked() => _args.RequestBack?.Invoke();
    }
}
