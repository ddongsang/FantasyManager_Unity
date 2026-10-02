using System.Collections.Generic;
using System.Text.RegularExpressions;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui spec §13 — ScreenStack / ModalLayer / ConfirmPopup. Plain
    /// VisualElements, no UIDocument or panel.
    /// </summary>
    public class ScreenStackTests
    {
        private sealed class FakeScreen : ScreenController
        {
            private readonly string _name;
            private readonly List<string> _log;
            public int DisposeCount;
            public bool HandleBack;
            public bool ThrowInDispose;

            public FakeScreen(string name, List<string> log) : base(new VisualElement())
            {
                _name = name;
                _log = log;
            }

            public override void OnShow() => _log.Add(_name + ".Show");
            public override void OnHide() => _log.Add(_name + ".Hide");
            public override bool OnBackRequested() => HandleBack;

            protected override void OnDispose()
            {
                DisposeCount++;
                _log.Add(_name + ".Dispose");
            }
        }

        // Throws in OnDispose and in its first-registered unbinder; a later unbinder must still run.
        private sealed class ThrowingScreen : ScreenController
        {
            public readonly List<string> Calls = new();

            private bool _armed; // Subscribe() calls unsubscribe once during the ctor — don't throw then

            public ThrowingScreen() : base(new VisualElement())
            {
                Subscribe(() => Calls.Add("sub1"), () =>
                {
                    Calls.Add("unsub1");
                    if (_armed) throw new System.InvalidOperationException("boom1");
                });
                _armed = true;
                Subscribe(() => Calls.Add("sub2"), () => Calls.Add("unsub2"));
            }

            protected override void OnDispose() => throw new System.InvalidOperationException("boom-dispose");
        }

        private List<string> _log;
        private VisualElement _container;
        private ScreenStack _stack;

        [SetUp]
        public void SetUp()
        {
            _log = new List<string>();
            _container = new VisualElement();
            _stack = new ScreenStack(_container);
        }

        [Test]
        public void Push_ShowsNewTop_HidesPrevious_InOrder()
        {
            var a = new FakeScreen("A", _log);
            var b = new FakeScreen("B", _log);

            _stack.Push(a);
            _stack.Push(b);

            CollectionAssert.AreEqual(new[] { "A.Show", "A.Hide", "B.Show" }, _log);
            Assert.AreSame(b, _stack.Top);
            Assert.AreEqual(2, _stack.Count);
            Assert.AreEqual(DisplayStyle.None, a.Root.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, b.Root.style.display.value);
        }

        [Test]
        public void Pop_DisposesTopOnce_AndReshowsPrevious()
        {
            var a = new FakeScreen("A", _log);
            var b = new FakeScreen("B", _log);
            _stack.Push(a);
            _stack.Push(b);
            _log.Clear();

            bool popped = _stack.Pop();

            Assert.IsTrue(popped);
            Assert.AreEqual(1, b.DisposeCount);
            Assert.AreSame(a, _stack.Top);
            Assert.AreEqual(DisplayStyle.Flex, a.Root.style.display.value);
            CollectionAssert.AreEqual(new[] { "B.Hide", "B.Dispose", "A.Show" }, _log);
            Assert.IsNull(b.Root.parent);
        }

        [Test]
        public void Pop_RootScreen_IsRejected()
        {
            var a = new FakeScreen("A", _log);
            _stack.Push(a);

            Assert.IsFalse(_stack.Pop());
            Assert.AreEqual(1, _stack.Count);
            Assert.AreEqual(0, a.DisposeCount);
        }

        [Test]
        public void DisposeAll_DisposesEveryScreenOnce_TopFirst()
        {
            var a = new FakeScreen("A", _log);
            var b = new FakeScreen("B", _log);
            _stack.Push(a);
            _stack.Push(b);
            _log.Clear();

            _stack.DisposeAll();
            _stack.DisposeAll(); // second call: nothing left

            Assert.AreEqual(1, a.DisposeCount);
            Assert.AreEqual(1, b.DisposeCount);
            Assert.AreEqual(0, _stack.Count);
            Assert.IsNull(_stack.Top);
            CollectionAssert.AreEqual(new[] { "B.Dispose", "A.Dispose" }, _log);
        }

        [Test]
        public void Dispose_IsIdempotent()
        {
            var a = new FakeScreen("A", _log);

            a.Dispose();
            a.Dispose();

            Assert.AreEqual(1, a.DisposeCount);
            Assert.IsTrue(a.IsDisposed);
        }

        [Test]
        public void Dispose_WhenHandlersThrow_StillRunsRemainingUnbindersAndRemovesRoot()
        {
            var screen = new ThrowingScreen();
            _container.Add(screen.Root);
            LogAssert.Expect(LogType.Error, new Regex("OnDispose threw"));
            LogAssert.Expect(LogType.Error, new Regex("unbind threw"));

            screen.Dispose();

            // Reverse order: unsub2 first, then the throwing unsub1.
            CollectionAssert.AreEqual(new[] { "unsub1", "sub1", "unsub2", "sub2", "unsub2", "unsub1" }, screen.Calls);
            Assert.IsNull(screen.Root.parent);
            Assert.IsTrue(screen.IsDisposed);
        }

        [Test]
        public void Push_SameInstanceTwice_IsIgnored()
        {
            var a = new FakeScreen("A", _log);
            _stack.Push(a);
            _log.Clear();

            _stack.Push(a);

            Assert.AreEqual(1, _stack.Count);
            Assert.IsEmpty(_log); // no extra Hide/Show
        }

        [Test]
        public void Push_DisposedScreen_IsIgnored()
        {
            var a = new FakeScreen("A", _log);
            a.Dispose();

            _stack.Push(a);

            Assert.AreEqual(0, _stack.Count);
        }

        // ── ModalLayer / ConfirmPopup ────────────────────────────────────

        private static VisualElement BuildConfirmRoot()
        {
            var root = new VisualElement();
            root.Add(new Label { name = "confirm-title" });
            root.Add(new Label { name = "confirm-body" });
            root.Add(new Button { name = "confirm-ok" });
            root.Add(new Button { name = "confirm-cancel" });
            return root;
        }

        [Test]
        public void ShowConfirm_SetsTexts_AndBlocksSecondModal()
        {
            var layer = new VisualElement();
            var modals = new ModalLayer(layer, BuildConfirmRoot);

            bool shown = modals.ShowConfirm("제목", "본문", "확인", "취소", () => { });
            bool second = modals.ShowConfirm("x", "y", "z", "w", () => { });

            Assert.IsTrue(shown);
            Assert.IsFalse(second);
            Assert.IsTrue(modals.HasModal);
            Assert.AreEqual(1, layer.childCount);
            Assert.AreEqual("제목", layer.Q<Label>("confirm-title").text);
            Assert.AreEqual("본문", layer.Q<Label>("confirm-body").text);
            Assert.AreEqual("확인", layer.Q<Button>("confirm-ok").text);
            Assert.AreEqual("취소", layer.Q<Button>("confirm-cancel").text);
        }

        [Test]
        public void Back_CancelsOpenModal_ClosesIt_AndFiresCancelOnce()
        {
            var layer = new VisualElement();
            var modals = new ModalLayer(layer, BuildConfirmRoot);
            int ok = 0, cancel = 0;
            bool modalOpenInCallback = true;

            modals.ShowConfirm("t", "b", "ok", "no", () => ok++,
                () => { cancel++; modalOpenInCallback = modals.HasModal; });

            Assert.IsTrue(modals.TryHandleBack());
            Assert.IsFalse(modals.TryHandleBack()); // nothing open any more

            Assert.AreEqual(0, ok);
            Assert.AreEqual(1, cancel);
            Assert.IsFalse(modalOpenInCallback); // popup is closed before its callback runs
            Assert.AreEqual(0, layer.childCount);
        }

        [Test]
        public void ConfirmPopup_Confirm_InvokesOnceAndReportsClosed()
        {
            int ok = 0, closed = 0;
            var popup = new ConfirmPopup(BuildConfirmRoot(), "t", "b", "ok", "no",
                () => ok++, null, _ => closed++);

            popup.Confirm();
            popup.Confirm();
            popup.Cancel();

            Assert.AreEqual(1, ok);
            Assert.AreEqual(1, closed);
            popup.Dispose();
        }

        [Test]
        public void ModalLayer_DisposeAll_ClearsOpenModal()
        {
            var layer = new VisualElement();
            var modals = new ModalLayer(layer, BuildConfirmRoot);
            modals.ShowConfirm("t", "b", "ok", "no", () => { });

            modals.DisposeAll();

            Assert.IsFalse(modals.HasModal);
            Assert.AreEqual(0, layer.childCount);
        }
    }
}
