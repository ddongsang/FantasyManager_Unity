using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>Everything GachaScreen needs, injected by LobbyEntry (args bag precedent: FormationScreenArgs).</summary>
    public sealed class GachaScreenArgs
    {
        public VisualTreeAsset Tree;          // Gacha.uxml
        public VisualTreeAsset ResultTree;    // AcquireResult.uxml
        public VisualTreeAsset CardTree;      // CollectionCard.uxml

        public IGachaService Gacha;
        public IPlayerWallet Wallet;
        public IGameDataProvider Data;
        public IHeroCollection Heroes;

        public Action<ScreenController> PushOverlay;  // result overlay push (ScreenStack overlay:true)
        public Action PopTop;                         // result close (ScreenStack.Pop)
        public Action RequestBack;                    // ← button → UiRoot.HandleBack
        public Action<string> OpenHero;               // result card → HeroDetail overlay
    }

    /// <summary>
    /// Gacha screen (acquisition spec §10.3, mockup 05). Banner tabs from
    /// <see cref="IGachaService.GetBanners"/> (selection transient, first selected),
    /// selected-banner panel with the shared pity counters, 1/10 pull buttons enabled
    /// by <see cref="IPlayerWallet.CanAfford(CurrencyId,long)"/> and re-evaluated on
    /// wallet.Changed. Pull success → AcquireResultScreen overlay; failure → status
    /// label. Counters refresh on OnShow (i.e. after the result closes) — they have
    /// no change event (spec §13). Bindings: ctor ↔ Dispose via the base helpers.
    /// </summary>
    public sealed class GachaScreen : ScreenController
    {
        private const string TabClass = "banner-tab";
        private const string TabActiveClass = "banner-tab--active";
        private const string ResultTitle = "소환 결과";

        private readonly GachaScreenArgs _args;
        private readonly CurrencyBar _currencyBar;
        private readonly IReadOnlyList<GachaBannerView> _banners;
        private readonly List<Button> _tabs = new();

        private readonly Label _bannerName;
        private readonly Label _bannerRateUp;
        private readonly Label _pityLabel;
        private readonly Label _rateUpLabel;
        private readonly Label _status;
        private readonly Button _pull1;
        private readonly Button _pull10;

        private int _selected = -1;

        public GachaScreen(GachaScreenArgs args)
            : base(args?.Tree)
        {
            _args = args ?? new GachaScreenArgs();
            _banners = _args.Gacha != null ? _args.Gacha.GetBanners() : Array.Empty<GachaBannerView>();

            _bannerName = Require<Label>("banner-name");
            _bannerRateUp = Require<Label>("banner-rateup");
            _pityLabel = Require<Label>("pity-label");
            _rateUpLabel = Require<Label>("rateup-label");
            _status = Require<Label>("status-label");
            _pull1 = Require<Button>("btn-pull-1");
            _pull10 = Require<Button>("btn-pull-10");

            VisualElement currencyContainer = Require<VisualElement>("currency-bar");
            if (currencyContainer != null && _args.Wallet != null)
            {
                _currencyBar = new CurrencyBar(currencyContainer, _args.Wallet, _args.Data,
                    new[] { CurrencyId.Gem, CurrencyId.Ticket });
            }

            BuildTabs(Require<VisualElement>("banner-tabs"));

            RegisterClick(Require<Button>("btn-back"), OnBackClicked);
            RegisterClick(_pull1, OnPull1Clicked);
            RegisterClick(_pull10, OnPull10Clicked);
            if (_args.Wallet != null)
            {
                Subscribe(() => _args.Wallet.Changed += OnWalletChanged, () => _args.Wallet.Changed -= OnWalletChanged);
            }

            if (_args.Gacha == null) Log.Error("GachaScreen: IGachaService is null — pulls disabled.");
            SetPullLabels();
            Select(_banners.Count > 0 ? 0 : -1);
        }

        protected override void OnDispose() => _currencyBar?.Dispose();

        public override void OnShow()
        {
            SetStatus(null);
            RefreshPanel();
        }

        // ── Build ────────────────────────────────────────────────────────

        private void BuildTabs(VisualElement container)
        {
            if (container == null) return;
            for (int i = 0; i < _banners.Count; i++)
            {
                int index = i; // one closure per tab, created once in the ctor (unbound in Dispose)
                var tab = new Button { text = string.IsNullOrEmpty(_banners[i].DisplayName) ? "배너 " + _banners[i].BannerId : _banners[i].DisplayName };
                tab.AddToClassList("btn");
                tab.AddToClassList("btn--secondary");
                tab.AddToClassList(TabClass);
                container.Add(tab);
                _tabs.Add(tab);
                RegisterClick(tab, () => Select(index));
            }
        }

        private void SetPullLabels()
        {
            if (_pull1 != null) _pull1.text = PullLabel(1);
            if (_pull10 != null) _pull10.text = PullLabel(10);
        }

        private string PullLabel(int count)
        {
            long cost = _args.Gacha != null ? _args.Gacha.GetTicketCost(count) : -1;
            return cost >= 0 ? $"{count}회 소환 · 티켓 {cost}" : $"{count}회 소환";
        }

        // ── State → view ─────────────────────────────────────────────────

        private void Select(int index)
        {
            _selected = index >= 0 && index < _banners.Count ? index : -1;
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (i == _selected) _tabs[i].AddToClassList(TabActiveClass);
                else _tabs[i].RemoveFromClassList(TabActiveClass);
            }
            SetStatus(null);
            RefreshPanel();
        }

        private void RefreshPanel()
        {
            if (_selected < 0)
            {
                if (_bannerName != null) _bannerName.text = "진행 중인 배너가 없습니다";
                SetVisible(_bannerRateUp, false);
            }
            else
            {
                GachaBannerView banner = _banners[_selected];
                if (_bannerName != null) _bannerName.text = string.IsNullOrEmpty(banner.DisplayName) ? "배너 " + banner.BannerId : banner.DisplayName;

                bool hasRateUp = banner.RateUpCharacterId != 0;
                SetVisible(_bannerRateUp, hasRateUp);
                if (hasRateUp && _bannerRateUp != null)
                {
                    string name = _args.Data?.GetById<CharacterData>(banner.RateUpCharacterId)?.DisplayName;
                    _bannerRateUp.text = $"{(string.IsNullOrEmpty(name) ? "?" : name)} 등장 확률 UP";
                }
            }

            if (_args.Gacha != null)
            {
                GachaStatus s = _args.Gacha.GetStatus();
                if (_pityLabel != null) _pityLabel.text = $"천장 {s.PityCount} / {s.PityThreshold} · SSR 확정";
                if (_rateUpLabel != null) _rateUpLabel.text = $"픽업 확정 {s.RateUpCount} / {s.RateUpThreshold}";
            }

            RefreshButtons();
        }

        private void RefreshButtons()
        {
            _pull1?.SetEnabled(CanPull(1));
            _pull10?.SetEnabled(CanPull(10));
        }

        private bool CanPull(int count)
        {
            if (_args.Gacha == null || _selected < 0) return false;
            long cost = _args.Gacha.GetTicketCost(count);
            return cost >= 0 && (_args.Wallet == null || _args.Wallet.CanAfford(CurrencyId.Ticket, cost));
        }

        private void SetStatus(string text)
        {
            if (_status == null) return;
            _status.text = text ?? string.Empty;
            _status.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private static void SetVisible(VisualElement element, bool visible)
        {
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ── Input ────────────────────────────────────────────────────────

        private void OnWalletChanged(CurrencyId _) => RefreshButtons();

        private void OnPull1Clicked() => DoPull(1);
        private void OnPull10Clicked() => DoPull(10);

        // Also the result screen's "again" action — invoked after that result was popped,
        // so this screen is the top again (never disposed while the result is alive).
        private void DoPull(int count)
        {
            if (IsDisposed || _args.Gacha == null || _selected < 0) return;

            GachaPullOutcome outcome = _args.Gacha.Pull(_banners[_selected].BannerId, count);
            RefreshPanel();
            if (!outcome.Success)
            {
                SetStatus(AcquisitionText.Of(outcome.Reason));
                return;
            }

            SetStatus(null);
            if (_args.PushOverlay == null || _args.ResultTree == null)
            {
                Log.Error("GachaScreen: AcquireResult UXML / push delegate missing — result not shown (heroes were added).");
                return;
            }

            GachaStatus s = _args.Gacha.GetStatus();
            _args.PushOverlay(new AcquireResultScreen(new AcquireResultArgs
            {
                Tree = _args.ResultTree,
                CardTree = _args.CardTree,
                Results = outcome.Results,
                Title = ResultTitle,
                Footer = $"천장 {s.PityCount} / {s.PityThreshold}",
                Again = () => DoPull(count),
                AgainLabel = $"{count}회 더",
                AgainEnabled = () => CanPull(count),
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
