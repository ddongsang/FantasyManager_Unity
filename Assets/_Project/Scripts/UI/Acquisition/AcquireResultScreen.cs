using System;
using System.Collections.Generic;
using System.Text;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>Everything AcquireResultScreen needs (args bag, FormationScreenArgs precedent).</summary>
    public sealed class AcquireResultArgs
    {
        public VisualTreeAsset Tree;                 // AcquireResult.uxml
        public VisualTreeAsset CardTree;             // CollectionCard.uxml

        public IReadOnlyList<AcquiredHero> Results;  // draw order
        public string Title;                         // "소환 결과" / "영입 결과"
        public string Footer;                        // gacha = "천장 p / 60"; null = hidden

        public Action Again;                         // null = "다시" hidden (recruit)
        public string AgainLabel;                    // e.g. "10회 더"; null = "다시"
        public Func<bool> AgainEnabled;              // null = always enabled
        public IPlayerWallet Wallet;                 // optional — AgainEnabled re-evaluated on Changed

        public IGameDataProvider Data;
        public IHeroCollection Heroes;
        public Action<string> OpenHero;              // card tap → HeroDetail overlay
        public Action Close;                         // pop this screen (확인 / backdrop / before Again)
    }

    /// <summary>
    /// Acquisition result overlay (acquisition spec §10.4, mockup 05b) — generic for
    /// gacha and recruit. Summary line (highest grade first, zero grades omitted) +
    /// CollectionCard grid with a NEW badge and grade tint. "다시" pops this result
    /// FIRST and then runs Again, so consecutive results never pile up on the stack.
    /// Bindings go through the base helpers (ctor ↔ Dispose); one ClickEvent on the
    /// grid handles every card (target walk-up), like CollectionScreen.
    /// </summary>
    public sealed class AcquireResultScreen : ScreenController
    {
        public const string NewBadgeClass = "new-badge";
        private const string DefaultTitle = "획득 결과";
        private const string DefaultAgainLabel = "다시";

        private static readonly HeroGrade[] SummaryOrder = { HeroGrade.SSR, HeroGrade.SR, HeroGrade.R, HeroGrade.N };

        private readonly AcquireResultArgs _args;
        private readonly VisualElement _grid;
        private readonly VisualElement _backdrop;
        private readonly Button _againButton;
        private bool _pressStartedOnBackdrop;

        public AcquireResultScreen(AcquireResultArgs args)
            : base(args?.Tree)
        {
            _args = args ?? new AcquireResultArgs();
            IReadOnlyList<AcquiredHero> results = _args.Results ?? Array.Empty<AcquiredHero>();

            Label title = Require<Label>("result-title");
            if (title != null) title.text = string.IsNullOrEmpty(_args.Title) ? DefaultTitle : _args.Title;

            Label summary = Require<Label>("result-summary");
            if (summary != null) summary.text = Summary(results);

            Label footer = Require<Label>("result-footer");
            if (footer != null)
            {
                footer.text = _args.Footer ?? string.Empty;
                footer.style.display = string.IsNullOrEmpty(_args.Footer) ? DisplayStyle.None : DisplayStyle.Flex;
            }

            _grid = Require<VisualElement>("result-grid");
            BuildCards(results);

            _againButton = Require<Button>("btn-again");
            if (_againButton != null)
            {
                if (_args.Again == null)
                {
                    _againButton.style.display = DisplayStyle.None;
                }
                else
                {
                    _againButton.text = string.IsNullOrEmpty(_args.AgainLabel) ? DefaultAgainLabel : _args.AgainLabel;
                    RegisterClick(_againButton, OnAgainClicked);
                    if (_args.Wallet != null)
                    {
                        Subscribe(() => _args.Wallet.Changed += OnWalletChanged, () => _args.Wallet.Changed -= OnWalletChanged);
                    }
                }
            }

            RegisterClick(Require<Button>("btn-confirm"), OnConfirmClicked);
            _backdrop = Require<VisualElement>("backdrop");
            RegisterCallback<PointerDownEvent>(_backdrop, OnBackdropPointerDown);
            RegisterCallback<ClickEvent>(_backdrop, OnBackdropClicked);
            if (_grid != null) RegisterCallback<ClickEvent>(_grid, OnGridClicked);

            RefreshAgain();
        }

        // Re-evaluate when revealed again (e.g. a HeroDetail opened from a card was closed).
        public override void OnShow() => RefreshAgain();

        /// <summary>"SSR ×a · SR ×b · R ×c · N ×d", highest first, zero counts omitted.</summary>
        public static string Summary(IReadOnlyList<AcquiredHero> results)
        {
            if (results == null || results.Count == 0) return string.Empty;

            var counts = new int[SummaryOrder.Length];
            for (int i = 0; i < results.Count; i++)
            {
                int slot = Array.IndexOf(SummaryOrder, results[i].Grade);
                if (slot >= 0) counts[slot]++;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < SummaryOrder.Length; i++)
            {
                if (counts[i] == 0) continue;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(AcquisitionText.Of(SummaryOrder[i])).Append(" ×").Append(counts[i]);
            }
            return sb.ToString();
        }

        private void BuildCards(IReadOnlyList<AcquiredHero> results)
        {
            if (_grid == null) return;

            for (int i = 0; i < results.Count; i++)
            {
                AcquiredHero result = results[i];
                VisualElement card = CollectionCardBinder.Create(_args.CardTree, nameof(AcquireResultScreen));
                card.AddToClassList("result-card");

                HeroInfo hero = _args.Heroes?.Get(result.HeroId);
                if (hero != null)
                {
                    CollectionCardBinder.Bind(card, hero, _args.Data);
                }
                else
                {
                    // Should not happen (the hero was just added) — show the character, keep the id for the tap.
                    card.userData = result.HeroId;
                    Label name = card.Q<Label>("card-name");
                    if (name != null) name.text = _args.Data?.GetById<CharacterData>(result.CharacterId)?.DisplayName ?? "?";
                }

                // Grade tint on the icon box (spec §10.4) — the single source is the result's grade.
                UiStyleClasses.SetExclusive(card.Q("card-icon"), UiStyleClasses.AllGradeClasses,
                    UiStyleClasses.GradeClass(AcquisitionText.Of(result.Grade)));

                if (result.IsNew)
                {
                    var badge = new Label("NEW") { pickingMode = PickingMode.Ignore };
                    badge.AddToClassList(NewBadgeClass);
                    card.Add(badge);
                }

                _grid.Add(card);
            }
        }

        private void RefreshAgain()
        {
            if (_againButton == null || _args.Again == null) return;
            _againButton.SetEnabled(_args.AgainEnabled == null || _args.AgainEnabled());
        }

        private void OnWalletChanged(CurrencyId _) => RefreshAgain();

        private void OnAgainClicked()
        {
            if (_args.AgainEnabled != null && !_args.AgainEnabled()) return; // double guard (click-vs-refresh race)
            Action again = _args.Again;
            _args.Close?.Invoke(); // pop (disposes this screen) FIRST — results never stack
            again?.Invoke();
        }

        private void OnConfirmClicked() => _args.Close?.Invoke();

        private void OnGridClicked(ClickEvent evt)
        {
            for (var e = evt.target as VisualElement; e != null && e != _grid; e = e.parent)
            {
                if (!e.ClassListContains(CollectionCardBinder.CardClassName)) continue;
                if (e.userData is string heroId && heroId.Length > 0) _args.OpenHero?.Invoke(heroId);
                return;
            }
        }

        // Same rule as HeroDetailScreen: only a click that both starts and ends on the dim closes.
        private void OnBackdropPointerDown(PointerDownEvent evt) => _pressStartedOnBackdrop = evt.target == _backdrop;

        private void OnBackdropClicked(ClickEvent evt)
        {
            bool close = _pressStartedOnBackdrop && evt.target == _backdrop;
            _pressStartedOnBackdrop = false;
            if (close) _args.Close?.Invoke();
        }
    }
}
