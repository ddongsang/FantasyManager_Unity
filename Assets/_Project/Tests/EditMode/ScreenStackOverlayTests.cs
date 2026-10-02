using System.Collections.Generic;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui spec 2.1 — ScreenStack overlay push. Without a panel there is no
    /// resolvedStyle, so visibility is asserted on the inline style.display the
    /// stack sets.
    /// </summary>
    public class ScreenStackOverlayTests
    {
        private sealed class FakeScreen : ScreenController
        {
            private readonly string _name;
            private readonly List<string> _log;
            public int DisposeCount;

            public FakeScreen(string name, List<string> log) : base(new VisualElement())
            {
                _name = name;
                _log = log;
            }

            public override void OnShow() => _log.Add(_name + ".Show");
            public override void OnHide() => _log.Add(_name + ".Hide");

            protected override void OnDispose()
            {
                DisposeCount++;
                _log.Add(_name + ".Dispose");
            }
        }

        private List<string> _log;
        private ScreenStack _stack;

        [SetUp]
        public void SetUp()
        {
            _log = new List<string>();
            _stack = new ScreenStack(new VisualElement());
        }

        private static DisplayStyle Display(ScreenController s) => s.Root.style.display.value;

        [Test]
        public void OverlayPush_KeepsPreviousVisible_ButNotifiesHide()
        {
            var a = new FakeScreen("A", _log);
            var o = new FakeScreen("O", _log);
            _stack.Push(a);
            _stack.Push(o, overlay: true);

            CollectionAssert.AreEqual(new[] { "A.Show", "A.Hide", "O.Show" }, _log);
            Assert.AreEqual(DisplayStyle.Flex, Display(a));
            Assert.AreEqual(DisplayStyle.Flex, Display(o));
            Assert.AreSame(o, _stack.Top);
        }

        [Test]
        public void OverlayPop_RestoresPrevious_AndReshows()
        {
            var a = new FakeScreen("A", _log);
            var o = new FakeScreen("O", _log);
            _stack.Push(a);
            _stack.Push(o, overlay: true);
            _log.Clear();

            Assert.IsTrue(_stack.Pop());

            CollectionAssert.AreEqual(new[] { "O.Hide", "O.Dispose", "A.Show" }, _log);
            Assert.AreEqual(DisplayStyle.Flex, Display(a));
            Assert.AreSame(a, _stack.Top);
            Assert.IsNull(o.Root.parent);
        }

        [Test]
        public void NonOverlayPush_StillHidesPrevious()
        {
            var a = new FakeScreen("A", _log);
            var b = new FakeScreen("B", _log);
            _stack.Push(a);
            _stack.Push(b);

            Assert.AreEqual(DisplayStyle.None, Display(a));
            Assert.AreEqual(DisplayStyle.Flex, Display(b));
        }

        [Test]
        public void NonOverlayPushOverOverlay_HidesWholeVisibleChain()
        {
            var a = new FakeScreen("A", _log);
            var o = new FakeScreen("O", _log);
            var c = new FakeScreen("C", _log);
            _stack.Push(a);
            _stack.Push(o, overlay: true);
            _stack.Push(c);

            Assert.AreEqual(DisplayStyle.None, Display(a));
            Assert.AreEqual(DisplayStyle.None, Display(o));
            Assert.AreEqual(DisplayStyle.Flex, Display(c));
        }

        [Test]
        public void PopNonOverlayAboveOverlay_RevealsOverlayAndScreenBeneath()
        {
            var a = new FakeScreen("A", _log);
            var o = new FakeScreen("O", _log);
            var c = new FakeScreen("C", _log);
            _stack.Push(a);
            _stack.Push(o, overlay: true);
            _stack.Push(c);
            _log.Clear();

            Assert.IsTrue(_stack.Pop());

            CollectionAssert.AreEqual(new[] { "C.Hide", "C.Dispose", "O.Show" }, _log);
            Assert.AreEqual(DisplayStyle.Flex, Display(a));
            Assert.AreEqual(DisplayStyle.Flex, Display(o));
            Assert.AreSame(o, _stack.Top);
        }

        [Test]
        public void PopOverlay_ThenPopNonOverlay_WorksWithMixedSequence()
        {
            var a = new FakeScreen("A", _log);
            var b = new FakeScreen("B", _log);
            var o = new FakeScreen("O", _log);
            _stack.Push(a);
            _stack.Push(b);
            _stack.Push(o, overlay: true);

            Assert.AreEqual(DisplayStyle.None, Display(a));
            Assert.AreEqual(DisplayStyle.Flex, Display(b));

            _stack.Pop(); // overlay
            Assert.AreSame(b, _stack.Top);
            Assert.AreEqual(DisplayStyle.Flex, Display(b));
            Assert.AreEqual(DisplayStyle.None, Display(a));

            _stack.Pop(); // b
            Assert.AreSame(a, _stack.Top);
            Assert.AreEqual(DisplayStyle.Flex, Display(a));
        }

        [Test]
        public void OverlayFlag_DoesNotLeak_AfterPop()
        {
            var a = new FakeScreen("A", _log);
            var o = new FakeScreen("O", _log);
            var b = new FakeScreen("B", _log);
            _stack.Push(a);
            _stack.Push(o, overlay: true);
            _stack.Pop();
            _stack.Push(b); // plain push must hide A (flag of the popped overlay must be gone)

            Assert.AreEqual(DisplayStyle.None, Display(a));
            Assert.AreEqual(DisplayStyle.Flex, Display(b));
        }

        [Test]
        public void DisposeAll_WithOverlay_DisposesEachOnce_AndStackIsReusable()
        {
            var a = new FakeScreen("A", _log);
            var o = new FakeScreen("O", _log);
            _stack.Push(a);
            _stack.Push(o, overlay: true);

            _stack.DisposeAll();

            Assert.AreEqual(1, a.DisposeCount);
            Assert.AreEqual(1, o.DisposeCount);
            Assert.AreEqual(0, _stack.Count);

            var fresh = new FakeScreen("F", _log);
            var next = new FakeScreen("N", _log);
            _stack.Push(fresh);
            _stack.Push(next);
            Assert.AreEqual(DisplayStyle.None, Display(fresh)); // overlay list was cleared in step
        }
    }
}
