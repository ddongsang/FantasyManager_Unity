using System;
using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// acquisition spec §10.6 (A3.2) — TimedSlotRowView is a display card; only an Empty card reacts to a click
    /// (onEmptyClicked), the inner buttons delegate to the owner and stop their ClickEvent.
    /// </summary>
    public class TimedSlotRowViewTests
    {
        private const string EmptyAction = "모집 시작 ▸";

        // Same element names as TimedSlotRow.uxml, built by hand (no panel / asset needed in EditMode).
        private static VisualElement BuildRoot(out Button skip, out Button claim)
        {
            var root = new VisualElement();
            var row = new VisualElement { name = "slot-row" };
            row.Add(new Label { name = "slot-index" });
            row.Add(new Label { name = "slot-plus" });
            row.Add(new Label { name = "slot-status" });
            row.Add(new Label { name = "slot-time" });
            row.Add(new Label { name = "slot-sub" });
            skip = new Button { name = "btn-skip" };
            claim = new Button { name = "btn-claim" };
            row.Add(skip);
            row.Add(claim);
            root.Add(row);
            return root;
        }

        private static TimedSlotRowView NewView(VisualElement root, int index = 0, Action<int> onClaim = null,
            Action<int> onSkip = null, Action<int> onEmpty = null) =>
            new TimedSlotRowView(root, index, "모집 중", EmptyAction, onClaim ?? (_ => { }), onSkip ?? (_ => { }),
                onEmpty ?? (_ => { }));

        // No panel in EditMode, so UITK event dispatch (SendEvent) is unavailable. Button.clicked is a
        // field-like event on Clickable; invoke its backing delegate exactly as Clickable would on a click.
        // If a future Unity version renames the backing field the test is ignored (not silently green).
        private static void Click(Button button)
        {
            System.Reflection.FieldInfo field = typeof(Clickable).GetField("clicked",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field == null) Assert.Ignore("Clickable.clicked backing field not found in this Unity version.");
            (field.GetValue(button.clickable) as Action)?.Invoke();
        }

        [Test]
        public void ClickingButtons_DelegatesToTheOwnerWithTheRowIndex_AndDisposeUnbinds()
        {
            VisualElement root = BuildRoot(out Button skip, out Button claim);
            var claimed = new List<int>();
            var skipped = new List<int>();
            var view = NewView(root, 2, claimed.Add, skipped.Add);

            Click(claim);
            Click(skip);
            CollectionAssert.AreEqual(new[] { 2 }, claimed);
            CollectionAssert.AreEqual(new[] { 2 }, skipped);

            view.Dispose();
            Click(claim);
            Click(skip);
            Assert.AreEqual(1, claimed.Count, "no handler left after Dispose");
            Assert.AreEqual(1, skipped.Count, "no handler left after Dispose");
        }

        // No panel in EditMode → a real pointer ClickEvent cannot be dispatched through the tree. So the card
        // click path is exercised through the same internal handler the ClickEvent callback calls.
        [Test]
        public void EmptyCardClick_CallsOnEmptyClickedWithTheRowIndex_AndStopsAfterDispose()
        {
            VisualElement root = BuildRoot(out _, out _);
            var clicked = new List<int>();
            var view = NewView(root, 1, onEmpty: clicked.Add);

            view.CardClicked(); // a fresh card is Empty
            CollectionAssert.AreEqual(new[] { 1 }, clicked);

            view.Dispose();
            view.CardClicked();
            Assert.AreEqual(1, clicked.Count, "no click after Dispose");
        }

        [Test]
        public void RunningAndReadyCardClick_DoNothing_AndEmptyReactsAgainAfterTheSlotEmpties()
        {
            VisualElement root = BuildRoot(out _, out _);
            var clicked = new List<int>();
            using var view = NewView(root, 0, onEmpty: clicked.Add);

            view.Bind(new TimedSlotDisplay(SlotState.Running, TimeSpan.FromSeconds(60), 5, true));
            view.CardClicked();
            view.Bind(new TimedSlotDisplay(SlotState.Ready, TimeSpan.Zero, 0, false));
            view.CardClicked();
            CollectionAssert.IsEmpty(clicked, "running / ready card bodies are inert");

            view.Bind(new TimedSlotDisplay(SlotState.Empty, TimeSpan.Zero, 0, false));
            view.CardClicked();
            CollectionAssert.AreEqual(new[] { 0 }, clicked);
        }

        [Test]
        public void InnerButtonClick_FiresOnlyItsOwnCallback_AndItsClickEventStopsPropagating()
        {
            VisualElement root = BuildRoot(out Button skip, out Button claim);
            var emptyClicks = new List<int>();
            var claimed = new List<int>();
            var skipped = new List<int>();
            using var view = NewView(root, 0, claimed.Add, skipped.Add, emptyClicks.Add);
            view.Bind(new TimedSlotDisplay(SlotState.Running, TimeSpan.FromSeconds(60), 5, true));

            Click(claim);
            Click(skip);
            CollectionAssert.AreEqual(new[] { 0 }, claimed);
            CollectionAssert.AreEqual(new[] { 0 }, skipped);
            CollectionAssert.IsEmpty(emptyClicks, "button clicks never reach the card");

            using (ClickEvent evt = ClickEvent.GetPooled())
            {
                TimedSlotRowView.OnButtonClickEvent(evt);
                Assert.IsTrue(evt.isPropagationStopped, "the card must not see the button's ClickEvent");
            }
        }

        [Test]
        public void Dispose_RemovesTheCardFromItsParent_AndIsIdempotent()
        {
            VisualElement root = BuildRoot(out _, out _);
            var parent = new VisualElement();
            parent.Add(root);
            var view = NewView(root);

            view.Dispose();
            view.Dispose();

            Assert.AreEqual(0, parent.childCount);
        }

        [TestCase(0, "00:00:00")]
        [TestCase(1, "00:00:01")]
        [TestCase(3599, "00:59:59")]
        [TestCase(3600, "01:00:00")]
        [TestCase(86399, "23:59:59")]
        [TestCase(86400, "24:00:00")]
        public void FormatRemaining_HhMmSs_HoursDoNotWrap(int seconds, string expected)
        {
            Assert.AreEqual(expected, TimedSlotRowView.FormatRemaining(TimeSpan.FromSeconds(seconds)));
        }

        [Test]
        public void FormatRemaining_RoundsPartialSecondsUp()
        {
            Assert.AreEqual("00:00:01", TimedSlotRowView.FormatRemaining(TimeSpan.FromMilliseconds(100)));
        }

        [Test]
        public void Bind_Running_ShowsTimeSubLineAndSkip_DisabledWhenGemsShort()
        {
            VisualElement root = BuildRoot(out Button skip, out Button claim);
            using var view = NewView(root);

            view.Bind(new TimedSlotDisplay(SlotState.Running, TimeSpan.FromSeconds(3661), 20, canAffordSkip: false, subText: "전사 · 용감"));

            Assert.AreEqual("● 모집 중", root.Q<Label>("slot-status").text);
            Assert.AreEqual("01:01:01", root.Q<Label>("slot-time").text);
            Assert.AreEqual("전사 · 용감", root.Q<Label>("slot-sub").text);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<Label>("slot-sub").style.display.value);
            Assert.AreEqual(DisplayStyle.None, root.Q<Label>("slot-plus").style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, skip.style.display.value);
            Assert.IsFalse(skip.enabledSelf);
            StringAssert.Contains("20", skip.text);
            StringAssert.Contains("즉시 완료", skip.text);
            Assert.AreEqual(DisplayStyle.None, claim.style.display.value);

            view.Bind(new TimedSlotDisplay(SlotState.Running, TimeSpan.FromSeconds(10), 10, canAffordSkip: true));
            Assert.IsTrue(skip.enabledSelf);
            Assert.AreEqual(DisplayStyle.None, root.Q<Label>("slot-sub").style.display.value, "no sub text, no sub line");
        }

        [Test]
        public void Bind_Ready_ShowsClaimAndSubLine_AndEmpty_ShowsPlusAndOwnerActionText()
        {
            VisualElement root = BuildRoot(out Button skip, out Button claim);
            using var view = NewView(root, 2);
            Assert.AreEqual("슬롯 3", root.Q<Label>("slot-index").text);
            Assert.AreEqual(TimedSlotRowView.PlusText, root.Q<Label>("slot-plus").text);

            view.Bind(new TimedSlotDisplay(SlotState.Ready, TimeSpan.Zero, 0, false, "태그 없음"));
            Assert.AreEqual(DisplayStyle.Flex, claim.style.display.value);
            Assert.AreEqual(DisplayStyle.None, skip.style.display.value);
            Assert.AreEqual(TimedSlotRowView.ReadyText, root.Q<Label>("slot-status").text);
            Assert.AreEqual("태그 없음", root.Q<Label>("slot-sub").text);
            Assert.IsTrue(root.Q("slot-row").ClassListContains(TimedSlotRowView.ReadyClass));

            view.Bind(new TimedSlotDisplay(SlotState.Empty, TimeSpan.Zero, 0, false));
            Assert.AreEqual(DisplayStyle.None, claim.style.display.value);
            Assert.AreEqual(DisplayStyle.None, skip.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<Label>("slot-plus").style.display.value);
            Assert.AreEqual(DisplayStyle.None, root.Q<Label>("slot-sub").style.display.value);
            Assert.AreEqual(EmptyAction, root.Q<Label>("slot-status").text);
            Assert.IsTrue(root.Q("slot-row").ClassListContains(TimedSlotRowView.EmptyClass));
            Assert.IsFalse(root.Q("slot-row").ClassListContains(TimedSlotRowView.ReadyClass));
        }
    }
}
