using FantasyManager.UI;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>meta-ui §19 — ToastLayer timing / queue / de-dup. Tick (unclamped) / Advance (clamped) are the clock; no panel needed.</summary>
    public class ToastLayerTests
    {
        private VisualElement _layer;
        private ToastLayer _toast;

        [SetUp]
        public void SetUp()
        {
            _layer = new VisualElement();
            _toast = new ToastLayer(_layer);
        }

        [TearDown]
        public void TearDown() => _toast.DisposeAll();

        private VisualElement Pill => _layer[0];

        // One full toast = hold tick then fade tick.
        private void Finish()
        {
            _toast.Tick(1.8f);
            _toast.Tick(0.3f);
        }

        [Test]
        public void Constructor_BuildsPill_WithIgnoredPicking()
        {
            Assert.AreEqual(1, _layer.childCount);
            Assert.IsTrue(Pill.ClassListContains("toast"));
            Assert.AreEqual(PickingMode.Ignore, Pill.pickingMode);
            Assert.AreEqual(2, Pill.childCount);
            Assert.AreEqual(PickingMode.Ignore, Pill[0].pickingMode);
            Assert.AreEqual(PickingMode.Ignore, Pill[1].pickingMode);
            Assert.IsNull(_toast.CurrentText);
            Assert.IsFalse(_toast.IsVisible);
        }

        [Test]
        public void FirstShow_DisplaysImmediately()
        {
            _toast.Show("A", ToastKind.Success);
            Assert.AreEqual("A", _toast.CurrentText);
            Assert.IsTrue(_toast.IsVisible);
            Assert.AreEqual(0, _toast.PendingCount);
            Assert.AreEqual("A", _toast.LastAcceptedText);
        }

        [Test]
        public void Hold_Then_Fade_Then_Gone()
        {
            _toast.Show("A", ToastKind.Success);
            _toast.Tick(1.7f);
            Assert.IsTrue(_toast.IsVisible);

            _toast.Tick(0.2f);
            Assert.IsFalse(_toast.IsVisible, "hold over, fade started");
            Assert.AreEqual("A", _toast.CurrentText, "still fading");

            _toast.Tick(0.3f);
            Assert.IsNull(_toast.CurrentText);
        }

        [Test]
        public void Queue_ShowsInOrder_NextStartsInSameTick()
        {
            _toast.Show("A", ToastKind.Failure);
            _toast.Show("B", ToastKind.Failure);
            _toast.Show("C", ToastKind.Failure);
            Assert.AreEqual(2, _toast.PendingCount);

            Finish();
            Assert.AreEqual("B", _toast.CurrentText);
            Assert.IsTrue(_toast.IsVisible);
            Finish();
            Assert.AreEqual("C", _toast.CurrentText);
            Finish();
            Assert.IsNull(_toast.CurrentText);
        }

        [Test]
        public void SameTextAndKind_AsCurrent_ResetsHold_NoQueue()
        {
            _toast.Show("A", ToastKind.Failure);
            _toast.Tick(1.5f);
            _toast.Show("A", ToastKind.Failure);
            Assert.AreEqual(0, _toast.PendingCount);

            _toast.Tick(1.7f); // would have ended without the reset
            Assert.IsTrue(_toast.IsVisible);
        }

        [Test]
        public void SameAsCurrent_DuringFade_ShowsAgain()
        {
            _toast.Show("A", ToastKind.Failure);
            _toast.Tick(1.8f);
            Assert.IsFalse(_toast.IsVisible);

            _toast.Show("A", ToastKind.Failure);
            Assert.IsTrue(_toast.IsVisible);
            Assert.AreEqual(0, _toast.PendingCount);
        }

        [Test]
        public void ReShow_OfQueuedText_IsIgnored_OrderUnchanged()
        {
            _toast.Show("A", ToastKind.Failure);
            _toast.Show("B", ToastKind.Failure);
            _toast.Show("C", ToastKind.Failure);
            _toast.Show("B", ToastKind.Failure);
            Assert.AreEqual(2, _toast.PendingCount);

            Finish();
            Assert.AreEqual("B", _toast.CurrentText);
            Finish();
            Assert.AreEqual("C", _toast.CurrentText);
        }

        [Test]
        public void AlternatingAB_TenTimes_LeavesOnePending()
        {
            for (int i = 0; i < 10; i++)
            {
                _toast.Show("A", ToastKind.Failure);
                _toast.Show("B", ToastKind.Failure);
            }
            Assert.AreEqual("A", _toast.CurrentText);
            Assert.AreEqual(1, _toast.PendingCount);
        }

        [Test]
        public void SameText_DifferentKind_IsSeparate()
        {
            _toast.Show("A", ToastKind.Failure);
            _toast.Show("A", ToastKind.Success);
            Assert.AreEqual(1, _toast.PendingCount);

            Finish();
            Assert.AreEqual("A", _toast.CurrentText);
            Assert.AreEqual(ToastKind.Success, _toast.CurrentKind);
        }

        [Test]
        public void TextAfterItFinished_ShowsAgain()
        {
            _toast.Show("A", ToastKind.Failure);
            Finish();
            Assert.IsNull(_toast.CurrentText);

            _toast.Show("A", ToastKind.Failure);
            Assert.AreEqual("A", _toast.CurrentText);
            Assert.IsTrue(_toast.IsVisible);
        }

        [Test]
        public void TwentyDistinctTexts_AllShown_InOrder()
        {
            for (int i = 0; i < 20; i++) _toast.Show("T" + i, ToastKind.Success);
            Assert.AreEqual(19, _toast.PendingCount);

            for (int i = 0; i < 20; i++)
            {
                Assert.AreEqual("T" + i, _toast.CurrentText);
                Finish();
            }
            Assert.IsNull(_toast.CurrentText);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void EmptyOrWhitespace_Ignored(string text)
        {
            _toast.Show(text, ToastKind.Failure);
            Assert.IsNull(_toast.CurrentText);
            Assert.IsNull(_toast.LastAcceptedText);
            Assert.AreEqual(0, _toast.PendingCount);
        }

        [Test]
        public void LongDelta_AdvancesOnlyOnePhase()
        {
            _toast.Show("A", ToastKind.Failure);
            _toast.Show("B", ToastKind.Failure);

            _toast.Tick(100f); // hold -> fade only
            Assert.AreEqual("A", _toast.CurrentText);
            Assert.IsFalse(_toast.IsVisible);

            _toast.Tick(100f); // fade -> B starts
            Assert.AreEqual("B", _toast.CurrentText);
            Assert.IsTrue(_toast.IsVisible);
        }

        [Test]
        public void DisposeAll_ClearsEverything_Idempotent_ThenShowWorks()
        {
            _toast.Show("A", ToastKind.Failure);
            _toast.Show("B", ToastKind.Failure);

            _toast.DisposeAll();
            _toast.DisposeAll();
            Assert.IsNull(_toast.CurrentText);
            Assert.AreEqual(0, _toast.PendingCount);
            Assert.IsFalse(_toast.IsVisible);

            _toast.Show("C", ToastKind.Success);
            Assert.AreEqual("C", _toast.CurrentText);
            Assert.IsTrue(_toast.IsVisible);
        }

        // ---- Advance: the real-time clock entry, dt clamped to MaxFrameSeconds (spec §19.4) ----

        [Test]
        public void Advance_HugeDelta_IsClamped_HoldSurvives()
        {
            _toast.Show("A", ToastKind.Failure);

            _toast.Advance(5f); // only 0.25s consumed

            Assert.IsTrue(_toast.IsVisible);
            Assert.AreEqual("A", _toast.CurrentText);
        }

        [Test]
        public void Advance_RepeatedMaxFrames_EndsHoldAtAbout1_8Seconds()
        {
            _toast.Show("A", ToastKind.Failure);

            // 7 x 0.25 = 1.75s < 1.8s: still holding.
            for (int i = 0; i < 7; i++) _toast.Advance(ToastLayer.MaxFrameSeconds);
            Assert.IsTrue(_toast.IsVisible, "1.75s consumed, hold not over yet");

            _toast.Advance(ToastLayer.MaxFrameSeconds); // 2.0s total
            Assert.IsFalse(_toast.IsVisible, "hold over, fade started");
            Assert.AreEqual("A", _toast.CurrentText, "still fading");
        }

        [Test]
        public void Advance_ThroughFade_EndsToast()
        {
            _toast.Show("A", ToastKind.Failure);
            for (int i = 0; i < 8; i++) _toast.Advance(0.25f); // hold over
            _toast.Advance(0.25f); // 0.3s fade not done
            Assert.AreEqual("A", _toast.CurrentText);
            _toast.Advance(0.25f);
            Assert.IsNull(_toast.CurrentText);
        }

        [Test]
        public void Advance_NoToast_IsNoOp()
        {
            Assert.DoesNotThrow(() => _toast.Advance(0.1f));
            Assert.IsNull(_toast.CurrentText);
            Assert.IsFalse(_toast.IsVisible);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        public void Advance_NonPositiveDelta_IsNoOp(float dt)
        {
            _toast.Show("A", ToastKind.Failure);
            for (int i = 0; i < 20; i++) _toast.Advance(dt);

            Assert.IsTrue(_toast.IsVisible);
            Assert.AreEqual("A", _toast.CurrentText);
        }

        [Test]
        public void KindClasses_Toggle()
        {
            _toast.Show("A", ToastKind.Success);
            Assert.IsTrue(Pill.ClassListContains("toast--success"));
            Assert.IsFalse(Pill.ClassListContains("toast--failure"));

            Finish();
            _toast.Show("B", ToastKind.Failure);
            Assert.IsFalse(Pill.ClassListContains("toast--success"));
            Assert.IsTrue(Pill.ClassListContains("toast--failure"));
        }
    }
}
