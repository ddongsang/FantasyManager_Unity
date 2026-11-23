using System;
using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui §19.5 / §19.5.1 / §19.8 — acquisition screens report failures through the shared ToastLayer.
    /// Real UXML (no panel), fake services; clicks are driven through Clickable.clicked (the same reflection
    /// seam RecruitResultScreenTests uses — it bypasses enabledSelf, which is the point: a blocked button
    /// is dimmed with .btn--blocked but stays clickable).
    /// </summary>
    public class AcquisitionToastTests
    {
        private const string ScreensDir = "Assets/_Project/UI/Screens/";
        private const string ComponentsDir = "Assets/_Project/UI/Components/";
        private const string BlockedClass = "btn--blocked";

        private ToastLayer _toast;

        [SetUp]
        public void SetUp() => _toast = new ToastLayer(new VisualElement());

        [TearDown]
        public void TearDown() => _toast.DisposeAll();

        // ── helpers ──────────────────────────────────────────────────────

        private static VisualTreeAsset Tree(string path)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            Assert.IsNotNull(tree, path + " missing");
            return tree;
        }

        private static void Click(Button button)
        {
            Assert.IsNotNull(button, "button not found in UXML");
            System.Reflection.FieldInfo field = typeof(Clickable).GetField("clicked",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field == null) Assert.Ignore("Clickable.clicked backing field not found in this Unity version.");
            (field.GetValue(button.clickable) as Action)?.Invoke();
        }

        private sealed class FakeWallet : IPlayerWallet
        {
            public long Gold;
            public event Action<CurrencyId> Changed;

            public IReadOnlyList<string> EssenceKeys => Array.Empty<string>();
            public long Get(CurrencyId id) => id.Equals(CurrencyId.Gold) ? Gold : 1_000_000;
            public bool CanAfford(CurrencyId id, long amount) => Get(id) >= amount;
            public bool CanAfford(IReadOnlyList<CurrencyCost> costs) => true;
            public bool TrySpend(IReadOnlyList<CurrencyCost> costs) => true;
            public bool TrySpend(CurrencyId id, long amount) => true;
            public void Add(CurrencyId id, long amount)
            {
                if (id.Equals(CurrencyId.Gold)) Gold += amount;
                Changed?.Invoke(id);
            }
        }

        private sealed class FakeRecruit : IRecruitService
        {
            public int Configured = 1;
            public long Cost = 100;
            public RecruitStartOutcome StartResult = RecruitStartOutcome.Ok(0);
            public AcquireOutcome ClaimResult = AcquireOutcome.Fail(AcquisitionFailReason.SlotNotReady);
            public int StartCalls;

            public int SlotCount => Configured;
            public int ConfiguredSlotCount => Configured;
            public int MaxTags => 3;
            public long GoldCost => Cost;
            public RecruitSlotView GetSlot(int index) => default;
            public int FindEmptySlot() => 0;
            public RecruitStartOutcome Start(int slotIndex, IReadOnlyList<string> tagTokens)
            {
                StartCalls++;
                return StartResult;
            }
            public AcquireOutcome Claim(int slot) => ClaimResult;
            public AcquireOutcome SkipAndClaim(int slot) => ClaimResult;
        }

        private sealed class FakeBreeding : IBreedingSlots
        {
            public int Configured = 1;
            public AcquireOutcome ClaimResult = AcquireOutcome.Fail(AcquisitionFailReason.SlotNotReady);
            public int StartCalls;

            public int SlotCount => Configured;
            public int ConfiguredSlotCount => Configured;
            public BreedingCostView GetCost() => new BreedingCostView(1000, "General", 3);
            public BreedingSlotView GetSlot(int index) => default;
            public int FindEmptySlot() => 0;
            public ParentEligibility EvaluateParent(HeroInfo hero) => ParentEligibility.Ok;
            public BreedStartOutcome Start(int slotIndex, string parent1Id, string parent2Id)
            {
                StartCalls++;
                return BreedStartOutcome.Fail(AcquisitionFailReason.DataError);
            }
            public AcquireOutcome Claim(int slot) => ClaimResult;
            public AcquireOutcome SkipAndClaim(int slot) => ClaimResult;
        }

        private sealed class FakeGacha : IGachaService
        {
            public int PullCalls;
            public IReadOnlyList<GachaBannerView> GetBanners() => new[] { new GachaBannerView(1, "일반", 0) };
            public GachaStatus GetStatus() => new GachaStatus(0, 60, 0, 120);
            public long GetTicketCost(int count) => count == 1 ? 1 : count == 10 ? 10 : -1;
            public GachaPullOutcome Pull(int bannerId, int count)
            {
                PullCalls++;
                return GachaPullOutcome.Fail(AcquisitionFailReason.InsufficientTicket);
            }
        }

        // ── RecruitStartPopup ────────────────────────────────────────────

        private int _closes;

        private RecruitStartPopup RecruitPopup(FakeRecruit recruit, FakeWallet wallet)
        {
            _closes = 0;
            return new RecruitStartPopup(new RecruitStartPopupArgs
            {
                Tree = Tree(ScreensDir + "RecruitStartPopup.uxml"),
                Recruit = recruit,
                Wallet = wallet,
                SlotIndex = 0,
                InitialTags = Array.Empty<string>(),
                Close = () => _closes++,
                Toast = _toast,
            });
        }

        [Test]
        public void RecruitPopup_Unaffordable_StartIsBlockedButClickable_ClickToastsGold_NoStart()
        {
            var recruit = new FakeRecruit { Cost = 100 };
            var wallet = new FakeWallet { Gold = 0 };
            using RecruitStartPopup popup = RecruitPopup(recruit, wallet);
            Button start = popup.Root.Q<Button>("btn-start");

            Assert.IsTrue(start.enabledSelf, "blocked button is never SetEnabled(false)");
            Assert.IsTrue(start.ClassListContains(BlockedClass));

            Click(start);

            Assert.AreEqual(0, recruit.StartCalls);
            Assert.AreEqual(AcquisitionText.Of(AcquisitionFailReason.InsufficientGold), _toast.LastAcceptedText);
            Assert.AreEqual(0, _closes);
        }

        [Test]
        public void RecruitPopup_WalletGainsFunds_BlockedClassRemoved()
        {
            var recruit = new FakeRecruit { Cost = 100 };
            var wallet = new FakeWallet { Gold = 0 };
            using RecruitStartPopup popup = RecruitPopup(recruit, wallet);
            Button start = popup.Root.Q<Button>("btn-start");
            Assert.IsTrue(start.ClassListContains(BlockedClass));

            wallet.Add(CurrencyId.Gold, 500); // fires Changed

            Assert.IsFalse(start.ClassListContains(BlockedClass));
            Assert.IsTrue(start.enabledSelf);
        }

        [Test]
        public void RecruitPopup_ServiceFailure_ShowsFailureToast_PopupStaysOpen()
        {
            var recruit = new FakeRecruit { StartResult = RecruitStartOutcome.Fail(AcquisitionFailReason.SlotBusy) };
            var wallet = new FakeWallet { Gold = 1000 };
            using RecruitStartPopup popup = RecruitPopup(recruit, wallet);
            Button start = popup.Root.Q<Button>("btn-start");
            Assert.IsFalse(start.ClassListContains(BlockedClass));

            Click(start);

            Assert.AreEqual(1, recruit.StartCalls);
            Assert.IsNotNull(_toast.LastAcceptedText);
            Assert.AreEqual(AcquisitionText.Of(AcquisitionFailReason.SlotBusy), _toast.LastAcceptedText);
            Assert.AreEqual(ToastKind.Failure, _toast.CurrentKind);
            Assert.AreEqual(0, _closes);
        }

        [Test]
        public void RecruitPopup_Success_Closes_NoToast()
        {
            var recruit = new FakeRecruit { StartResult = RecruitStartOutcome.Ok(0) };
            var wallet = new FakeWallet { Gold = 1000 };
            using RecruitStartPopup popup = RecruitPopup(recruit, wallet);

            Click(popup.Root.Q<Button>("btn-start"));

            Assert.AreEqual(1, recruit.StartCalls);
            Assert.AreEqual(1, _closes);
            Assert.IsNull(_toast.LastAcceptedText);
        }

        // ── BreedingStartPopup ───────────────────────────────────────────

        [Test]
        public void BreedingPopup_NoParents_StartBlocked_ClickToastsBlockText_NoStart()
        {
            var breeding = new FakeBreeding();
            var wallet = new FakeWallet { Gold = 100000 };
            int closes = 0;
            using var popup = new BreedingStartPopup(new BreedingStartPopupArgs
            {
                Tree = Tree(ScreensDir + "BreedingStartPopup.uxml"),
                Breeding = breeding,
                Wallet = wallet,
                SlotIndex = 0,
                Selection = new BreedingParentSelection(),
                Close = () => closes++,
                Toast = _toast,
            });
            Button start = popup.Root.Q<Button>("btn-start");

            Assert.IsTrue(start.enabledSelf);
            Assert.IsTrue(start.ClassListContains(BlockedClass));

            Click(start);

            string expected = BreedingUiRules.StartBlockText(breeding, wallet, null, 0, null, null);
            Assert.AreEqual(BreedingUiRules.NeedParentsText, expected, "precondition: no parents → need-parents text");
            Assert.AreEqual(expected, _toast.LastAcceptedText);
            Assert.AreEqual(0, breeding.StartCalls);
            Assert.AreEqual(0, closes);
        }

        // ── GachaScreen / RecruitScreen / BreedingScreen ─────────────────

        [Test]
        public void GachaScreen_PullFailure_ShowsOneFailureToast()
        {
            var gacha = new FakeGacha();
            using var screen = new GachaScreen(new GachaScreenArgs
            {
                Tree = Tree(ScreensDir + "Gacha.uxml"),
                Gacha = gacha,
                Toast = _toast,
            });

            Click(screen.Root.Q<Button>("btn-pull-1"));

            Assert.AreEqual(1, gacha.PullCalls);
            Assert.AreEqual(AcquisitionText.Of(AcquisitionFailReason.InsufficientTicket), _toast.CurrentText);
            Assert.AreEqual(ToastKind.Failure, _toast.CurrentKind);
            Assert.AreEqual(0, _toast.PendingCount, "exactly one toast");
        }

        [Test]
        public void RecruitScreen_ClaimFailure_ShowsOneFailureToast()
        {
            var recruit = new FakeRecruit();
            using var screen = new RecruitScreen(new RecruitScreenArgs
            {
                Tree = Tree(ScreensDir + "Recruit.uxml"),
                SlotRowTree = Tree(ComponentsDir + "RecruitSlotCard.uxml"),
                Recruit = recruit,
                Toast = _toast,
            });

            Click(screen.Root.Q<Button>("btn-claim"));

            Assert.AreEqual(AcquisitionText.Of(AcquisitionFailReason.SlotNotReady), _toast.CurrentText);
            Assert.AreEqual(ToastKind.Failure, _toast.CurrentKind);
            Assert.AreEqual(0, _toast.PendingCount, "exactly one toast");
        }

        [Test]
        public void BreedingScreen_ClaimFailure_ShowsOneFailureToast()
        {
            var breeding = new FakeBreeding();
            using var screen = new BreedingScreen(new BreedingScreenArgs
            {
                Tree = Tree(ScreensDir + "Breeding.uxml"),
                SlotCardTree = Tree(ComponentsDir + "BreedingSlotCard.uxml"),
                Breeding = breeding,
                Toast = _toast,
            });

            Click(screen.Root.Q<Button>("btn-claim"));

            Assert.AreEqual(AcquisitionText.Of(AcquisitionFailReason.SlotNotReady), _toast.CurrentText);
            Assert.AreEqual(ToastKind.Failure, _toast.CurrentKind);
            Assert.AreEqual(0, _toast.PendingCount, "exactly one toast");
        }
    }
}
