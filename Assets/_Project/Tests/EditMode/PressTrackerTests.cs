using FantasyManager.Match;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui S4 — FormationField's pure press decision: click vs drag vs empty
    /// click, the drag-start-once signal, and that every abandoned press resets
    /// (no stale empty press after disable / clear / edit lock).
    /// </summary>
    public class PressTrackerTests
    {
        private static readonly Vector2 P = new(500f, 400f);

        [Test]
        public void TokenPress_ReleaseWithinThreshold_IsClick()
        {
            var t = new PressTracker(8f);
            t.BeginToken(P);
            Assert.AreEqual(PressRelease.Click, t.Release(P + new Vector2(5f, 0f)));
            Assert.AreEqual(PressKind.None, t.Kind);
        }

        [Test]
        public void TokenPress_Moved_IsDragEnd_AndDragStartsOnce()
        {
            var t = new PressTracker(8f);
            t.BeginToken(P);
            Assert.IsFalse(t.ExceedsThreshold(P + new Vector2(7f, 0f)));
            Assert.IsTrue(t.ExceedsThreshold(P + new Vector2(8f, 0f)), "threshold inclusive = drag");
            Assert.IsTrue(t.MarkMoved(), "first move = TokenDragStarted");
            Assert.IsFalse(t.MarkMoved(), "only once");
            Assert.AreEqual(PressRelease.DragEnd, t.Release(P), "moved → drag end even if released at the start");
        }

        [Test]
        public void TokenPress_FarReleaseWithoutDrag_IsNothing()
        {
            // e.g. a non-draggable token (TacticEdit) pressed then released far away: not a click.
            var t = new PressTracker(8f);
            t.BeginToken(P);
            Assert.AreEqual(PressRelease.None, t.Release(P + new Vector2(0f, 50f)));
        }

        [Test]
        public void EmptyPress_ClickOrNothing()
        {
            var t = new PressTracker(8f);
            t.BeginEmpty(P);
            Assert.IsFalse(t.MarkMoved(), "empty presses never drag");
            Assert.AreEqual(PressRelease.EmptyClick, t.Release(P + new Vector2(2f, 2f)));

            t.BeginEmpty(P);
            Assert.AreEqual(PressRelease.None, t.Release(P + new Vector2(30f, 0f)));
        }

        [Test]
        public void Cancel_ClearsStaleEmptyPress()
        {
            var t = new PressTracker(8f);
            t.BeginEmpty(P);
            t.Cancel(); // disable / Clear / SetEditable(false)
            Assert.AreEqual(PressKind.None, t.Kind);
            Assert.AreEqual(PressRelease.None, t.Release(P), "no EmptyFieldClicked after a cancel");
        }

        [Test]
        public void Release_WithoutPress_IsNothing()
        {
            var t = new PressTracker(8f);
            Assert.AreEqual(PressRelease.None, t.Release(P));
        }

        [Test]
        public void NewPress_ResetsMoved()
        {
            var t = new PressTracker(8f);
            t.BeginToken(P);
            t.MarkMoved();
            t.BeginToken(P);
            Assert.IsFalse(t.Moved);
            Assert.AreEqual(PressRelease.Click, t.Release(P));
        }
    }
}
