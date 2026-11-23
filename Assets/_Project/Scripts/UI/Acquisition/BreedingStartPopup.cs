using System;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>Everything BreedingStartPopup needs, injected by BreedingScreen (args bag precedent: RecruitStartPopupArgs).</summary>
    public sealed class BreedingStartPopupArgs
    {
        public VisualTreeAsset Tree;                 // BreedingStartPopup.uxml
        public VisualTreeAsset CardTree;             // CollectionCard.uxml
        public VisualTreeAsset CollectionTree;       // Collection.uxml (pick mode)
        public IBreedingSlots Breeding;
        public IPlayerWallet Wallet;
        public IGameDataProvider Data;
        public IHeroCollection Heroes;
        public int SlotIndex;
        public BreedingParentSelection Selection;    // remembered parents, owned by BreedingScreen (screen lifetime)
        public Action<ScreenController> PushScreen;  // full-screen push for the collection pick mode
        public Action RequestBack;                   // ✕ / backdrop → UiRoot.HandleBack (cancel)
        public Action Close;                         // success → ScreenStack.Pop
        public ToastLayer Toast;                     // shared toast (spec §19); null = warn + no-op
    }

    /// <summary>
    /// Breeding setup popup (acquisition spec §10.7, mockup 07): overlay dialog like RecruitStartPopup (✕ / backdrop /
    /// Esc = cancel). Three columns: parent 1 slot · center (cost, "교배 시작") · parent 2 slot. A slot shows a
    /// collection card once a parent is picked, else "＋ 부모 선택". Clicking a slot pushes the CollectionScreen in pick
    /// mode on top (excluding the other parent, greying ineligible heroes with their reason); the pick comes back via
    /// <c>OnPicked</c> before that screen pops itself.
    ///
    /// The selection is remembered by the owning screen (Q-A4-2): every pick updates it, a successful start clears
    /// it. On open, a remembered parent that is no longer in the collection is dropped; one that merely lost
    /// eligibility is kept — the slot is greyed with the reason and Start is dimmed (.btn--blocked, still clickable → reason toast).
    /// Re-evaluates on wallet.Changed and OnShow (returning from the pick screen). Ctor-injected deps only;
    /// bindings go through the base helpers (ctor ↔ Dispose).
    /// </summary>
    public sealed class BreedingStartPopup : ScreenController
    {
        private const string BlockedClass = "btn--blocked";

        private sealed class ParentSlot
        {
            public int Which;               // 1 or 2
            public VisualElement Host;      // holds the (lazily created, then reused) collection card
            public Label Empty;             // "＋ 부모 선택"
            public VisualElement Card;
        }

        private readonly BreedingStartPopupArgs _args;
        private readonly BreedingParentSelection _selection;
        private readonly ParentSlot _slot1 = new() { Which = 1 };
        private readonly ParentSlot _slot2 = new() { Which = 2 };

        private readonly VisualElement _backdrop;
        private readonly Label _costLabel;
        private readonly Button _startButton;

        private bool _pressStartedOnBackdrop;

        public BreedingStartPopup(BreedingStartPopupArgs args)
            : base(args?.Tree)
        {
            _args = args ?? new BreedingStartPopupArgs();
            _selection = _args.Selection ?? new BreedingParentSelection();

            _costLabel = Require<Label>("cost-label");
            _startButton = Require<Button>("btn-start");
            SetText(Require<Label>("popup-title"), $"교배 편성 · 슬롯 {_args.SlotIndex + 1}");

            if (_args.Breeding == null) Log.Error("BreedingStartPopup: IBreedingSlots is null — breeding disabled.");

            _slot1.Host = Require<VisualElement>("parent1-card-host");
            _slot1.Empty = Require<Label>("parent1-empty");
            _slot2.Host = Require<VisualElement>("parent2-card-host");
            _slot2.Empty = Require<Label>("parent2-empty");

            // Q-A4-2: a remembered parent that no longer exists is dropped; an ineligible one stays (reason shown).
            _selection.DropMissing(_args.Heroes);

            RegisterClick(Require<Button>("btn-close"), OnCancelClicked);
            RegisterClick(_startButton, OnStartClicked);
            RegisterCallback<ClickEvent>(Require<VisualElement>("parent1-slot"), OnParent1Clicked);
            RegisterCallback<ClickEvent>(Require<VisualElement>("parent2-slot"), OnParent2Clicked);
            _backdrop = Require<VisualElement>("backdrop");
            RegisterCallback<PointerDownEvent>(_backdrop, OnBackdropPointerDown);
            RegisterCallback<ClickEvent>(_backdrop, OnBackdropClicked);
            if (_args.Wallet != null)
            {
                Subscribe(() => _args.Wallet.Changed += OnWalletChanged, () => _args.Wallet.Changed -= OnWalletChanged);
            }

            Refresh();
        }

        // Back from the pick screen (or any overlay above): cooldowns may have changed, re-evaluate.
        public override void OnShow() => Refresh();

        // ── State → view ─────────────────────────────────────────────────

        private void Refresh()
        {
            if (IsDisposed) return;
            IBreedingSlots breeding = _args.Breeding;
            if (breeding == null) return;

            BindParent(_slot1);
            BindParent(_slot2);

            BreedingCostView cost = breeding.GetCost();
            SetText(_costLabel, BreedingUiRules.CostText(cost, BreedingUiRules.EssenceName(_args.Data, cost.EssenceKey)));

            // Never SetEnabled(false): a blocked button stays clickable and toasts the reason (spec §19.5.1).
            _startButton?.EnableInClassList(BlockedClass, CurrentBlocker() != null);
        }

        // Picked → collection card (greyed with the reason when the parent is ineligible); else "＋ 부모 선택".
        private void BindParent(ParentSlot slot)
        {
            string heroId = _selection.Get(slot.Which);
            HeroInfo hero = string.IsNullOrEmpty(heroId) ? null : _args.Heroes?.Get(heroId);

            if (hero == null)
            {
                if (slot.Card != null) slot.Card.style.display = DisplayStyle.None;
                SetDisplay(slot.Empty, true);
                return;
            }

            if (slot.Card == null && slot.Host != null)
            {
                slot.Card = CollectionCardBinder.Create(_args.CardTree, nameof(BreedingStartPopup));
                slot.Host.Add(slot.Card);
            }
            if (slot.Card != null)
            {
                slot.Card.style.display = DisplayStyle.Flex;
                CollectionCardBinder.Bind(slot.Card, hero, _args.Data);
                CollectionCardBinder.ApplyPickState(slot.Card, AcquisitionText.Of(_args.Breeding.EvaluateParent(hero)));
            }
            SetDisplay(slot.Empty, false);
        }

        private static void SetText(TextElement element, string text)
        {
            if (element != null && element.text != text) element.text = text;
        }

        private static void SetDisplay(VisualElement element, bool visible)
        {
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ── Input ────────────────────────────────────────────────────────

        private void OnWalletChanged(CurrencyId _) => Refresh();

        private void OnParent1Clicked(ClickEvent evt) => OpenPick(1);

        private void OnParent2Clicked(ClickEvent evt) => OpenPick(2);

        private void OpenPick(int which)
        {
            if (IsDisposed || _args.Breeding == null) return;
            if (_args.PushScreen == null || _args.CollectionTree == null)
            {
                Log.Error("BreedingStartPopup: Collection UXML / push delegate missing — cannot pick a parent.");
                return;
            }

            IBreedingSlots breeding = _args.Breeding;
            _args.PushScreen(new CollectionScreen(_args.CollectionTree, _args.CardTree, _args.Heroes, _args.Data,
                openHero: null, requestBack: _args.RequestBack, save: null,
                pick: new CollectionPickArgs
                {
                    Title = "부모 선택",
                    ExcludeHeroId = _selection.Get(which == 1 ? 2 : 1),
                    DisabledReason = hero => AcquisitionText.Of(breeding.EvaluateParent(hero)),
                    OnPicked = heroId => OnPicked(which, heroId),
                }));
        }

        // Called by the pick screen right before it pops itself; the popup is revealed again by that pop.
        private void OnPicked(int which, string heroId)
        {
            if (IsDisposed) return;
            _selection.Set(which, heroId);
            Refresh();
        }

        private string CurrentBlocker() =>
            BreedingUiRules.StartBlockText(_args.Breeding, _args.Wallet, _args.Heroes, _args.SlotIndex,
                _selection.Parent1Id, _selection.Parent2Id);

        private void ShowFailureToast(string text)
        {
            if (_args.Toast == null)
            {
                Log.Warn($"BreedingStartPopup: ToastLayer missing — '{text}' not shown.");
                return;
            }
            _args.Toast.Show(text, ToastKind.Failure);
        }

        private void OnStartClicked()
        {
            if (IsDisposed || _args.Breeding == null) return;

            // Recompute now — the Refresh-time value may be stale (spec §19.5.1).
            string blocker = CurrentBlocker();
            if (blocker != null)
            {
                ShowFailureToast(blocker);
                return;
            }

            BreedStartOutcome outcome = _args.Breeding.Start(_args.SlotIndex, _selection.Parent1Id, _selection.Parent2Id);
            if (!outcome.Success)
            {
                ShowFailureToast(AcquisitionText.Of(outcome.Reason));
                Refresh();
                return;
            }

            _selection.Clear(); // the parents are consumed (UE §15.3)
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
