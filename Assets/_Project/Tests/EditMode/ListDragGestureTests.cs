using FantasyManager.UI;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui S4 — owned-strip → field drag gesture state machine (pure). The strip
    /// is at the BOTTOM (2026-10-07), so a drag starts on mostly-UPWARD movement
    /// (panel y decreases); horizontal = strip scroll; downward = cancel. Includes
    /// the "missed up" case: a Pending arm must never survive a released button.
    /// </summary>
    public class ListDragGestureTests
    {
        private const int P = 7;
        private static readonly Vector2 Origin = new(300f, 1000f);
        private static readonly Vector2 Up = new(0f, -1f);

        private static ListDragGesture Armed()
        {
            var g = new ListDragGesture(12f);
            g.Arm(P, "h1", Origin);
            Assert.AreEqual(ListDragPhase.Pending, g.Phase);
            return g;
        }

        private static ListDragGesture Dragging()
        {
            ListDragGesture g = Armed();
            Assert.AreEqual(ListDragMove.StartDrag, g.Move(P, Origin + new Vector2(2f, -20f), true));
            g.ConfirmDrag();
            Assert.AreEqual(ListDragPhase.Dragging, g.Phase);
            return g;
        }

        [Test]
        public void Arm_ThenUpPastThreshold_StartsDrag()
        {
            ListDragGesture g = Armed();
            Assert.AreEqual(ListDragMove.Waiting, g.Move(P, Origin + Up * 8f, true));
            Assert.AreEqual(ListDragMove.StartDrag, g.Move(P, Origin + new Vector2(3f, -13f), true));
            Assert.AreEqual(ListDragPhase.Pending, g.Phase, "caller still has to confirm");
            g.ConfirmDrag();
            Assert.AreEqual(ListDragPhase.Dragging, g.Phase);
            Assert.AreEqual(ListDragMove.Dragging, g.Move(P, Origin + new Vector2(-300f, -500f), true));
        }

        [Test]
        public void HorizontalMove_PastThreshold_StartsScrolling_WithPerMoveDelta()
        {
            ListDragGesture g = Armed();
            Assert.AreEqual(ListDragMove.Waiting, g.Move(P, Origin + new Vector2(8f, 0f), true));
            Assert.AreEqual(ListDragMove.StartScroll, g.Move(P, Origin + new Vector2(20f, -5f), true));
            Assert.AreEqual(ListDragPhase.Scrolling, g.Phase);
            Assert.AreEqual(20f, g.ScrollDelta, 1e-4f, "first delta = whole displacement since the press");

            Assert.AreEqual(ListDragMove.Scrolling, g.Move(P, Origin + new Vector2(35f, 40f), true));
            Assert.AreEqual(15f, g.ScrollDelta, 1e-4f, "then dx since the previous move (y ignored)");
            Assert.AreEqual(ListDragMove.Scrolling, g.Move(P, Origin + new Vector2(5f, 0f), true));
            Assert.AreEqual(-30f, g.ScrollDelta, 1e-4f);

            Assert.AreEqual(ListDragMove.Ignored, g.Leave(P, Origin + new Vector2(5f, -200f), true), "captured");
            Assert.IsFalse(g.Up(P, out _), "a scroll release is not a drop");
            Assert.AreEqual(ListDragPhase.Idle, g.Phase);

            g = Armed();
            Assert.AreEqual(ListDragMove.StartScroll, g.Move(P, Origin + new Vector2(-20f, 0f), true), "left too");
            Assert.AreEqual(-20f, g.ScrollDelta, 1e-4f);
        }

        [Test]
        public void Scrolling_ButtonReleasedMove_Ends()
        {
            ListDragGesture g = Armed();
            g.Move(P, Origin + new Vector2(30f, 0f), true);
            Assert.AreEqual(ListDragMove.Cancelled, g.Move(P, Origin + new Vector2(40f, 0f), false));
            Assert.AreEqual(ListDragPhase.Idle, g.Phase);
        }

        [Test]
        public void ClampScroll_FollowsPointer_WithinContent()
        {
            // content 1000 wide in a 400 viewport → offset range [0, 600]; content follows the pointer.
            Assert.AreEqual(150f, ListDragGesture.ClampScroll(200f, 50f, 1000f, 400f), 1e-4f);
            Assert.AreEqual(0f, ListDragGesture.ClampScroll(20f, 50f, 1000f, 400f), 1e-4f, "left edge");
            Assert.AreEqual(600f, ListDragGesture.ClampScroll(580f, -50f, 1000f, 400f), 1e-4f, "right edge");
            Assert.AreEqual(0f, ListDragGesture.ClampScroll(0f, -50f, 300f, 400f), "content fits → no scroll");
            Assert.AreEqual(0f, ListDragGesture.ClampScroll(0f, -50f, float.NaN, 400f), "no layout yet");
        }

        [Test]
        public void ExactDiagonal_IsNotUpward_Scrolls()
        {
            // |dy| == |dx| is the boundary: "mostly upward" requires |dy| > |dx| strictly; a tie reads as
            // horizontal (scrolling — the harmless interpretation).
            ListDragGesture g = Armed();
            Assert.AreEqual(ListDragMove.StartScroll, g.Move(P, Origin + new Vector2(15f, -15f), true));

            g = Armed();
            Assert.AreEqual(ListDragMove.StartDrag, g.Move(P, Origin + new Vector2(15f, -15.01f), true));

            g = Armed();
            Assert.AreEqual(ListDragMove.Cancelled, g.Leave(P, Origin + new Vector2(-6f, -6f), true), "leave too");
        }

        [Test]
        public void DownwardMove_Cancels()
        {
            ListDragGesture g = Armed();
            Assert.AreEqual(ListDragMove.Cancelled, g.Move(P, Origin + new Vector2(0f, 20f), true));
            Assert.AreEqual(ListDragPhase.Idle, g.Phase);
        }

        [Test]
        public void MoveWithButtonReleased_WhilePending_Ends()
        {
            // Up happened outside the strip (not captured yet) and was missed:
            // a later hover-move with no button must NOT start a drag.
            ListDragGesture g = Armed();
            Assert.AreEqual(ListDragMove.Cancelled, g.Move(P, Origin + Up * 40f, false));
            Assert.AreEqual(ListDragPhase.Idle, g.Phase);
            Assert.AreEqual(ListDragMove.Ignored, g.Move(P, Origin + Up * 80f, true));
        }

        [Test]
        public void MoveWithButtonReleased_WhileDragging_Ends()
        {
            ListDragGesture g = Dragging();
            Assert.AreEqual(ListDragMove.Cancelled, g.Move(P, Origin + Up * 50f, false));
            Assert.AreEqual(ListDragPhase.Idle, g.Phase);
        }

        [Test]
        public void Leave_UpwardWithButton_WhilePending_StartsDrag_EvenBelowThreshold()
        {
            ListDragGesture g = Armed();
            Assert.AreEqual(ListDragMove.StartDrag, g.Leave(P, Origin + new Vector2(1f, -5f), true));
            Assert.AreEqual(ListDragPhase.Pending, g.Phase, "caller confirms");
        }

        [Test]
        public void Leave_Otherwise_WhilePending_Ends()
        {
            ListDragGesture sideways = Armed();
            Assert.AreEqual(ListDragMove.Cancelled, sideways.Leave(P, Origin + new Vector2(30f, 0f), true));
            Assert.AreEqual(ListDragPhase.Idle, sideways.Phase);

            ListDragGesture released = Armed();
            Assert.AreEqual(ListDragMove.Cancelled, released.Leave(P, Origin + Up * 30f, false));
            Assert.AreEqual(ListDragPhase.Idle, released.Phase);
        }

        [Test]
        public void Leave_WhileDragging_Ignored()
        {
            ListDragGesture dragging = Dragging();
            Assert.AreEqual(ListDragMove.Ignored, dragging.Leave(P, Origin + Up * 200f, true)); // captured
            Assert.AreEqual(ListDragPhase.Dragging, dragging.Phase);
        }

        [Test]
        public void Up_WhileDragging_IsDrop()
        {
            ListDragGesture g = Dragging();
            Assert.IsTrue(g.Up(P, out string heroId));
            Assert.AreEqual("h1", heroId);
            Assert.AreEqual(ListDragPhase.Idle, g.Phase);
        }

        [Test]
        public void Up_WhilePending_IsTap_NotDrop()
        {
            ListDragGesture g = Armed();
            Assert.IsFalse(g.Up(P, out _));
            Assert.AreEqual(ListDragPhase.Idle, g.Phase);
        }

        [Test]
        public void OtherPointer_Ignored()
        {
            ListDragGesture g = Dragging();
            Assert.AreEqual(ListDragMove.Ignored, g.Move(P + 1, Origin, false));
            Assert.IsFalse(g.Up(P + 1, out _));
            Assert.AreEqual(ListDragMove.Ignored, g.Leave(P + 1, Origin, false));
            Assert.AreEqual(ListDragPhase.Dragging, g.Phase);
        }

        [Test]
        public void End_FromAnyPhase_IsIdle_AndIdempotent()
        {
            // cancel / capture-out / Esc / dispose all call End().
            ListDragGesture pending = Armed();
            pending.End();
            Assert.AreEqual(ListDragPhase.Idle, pending.Phase);

            ListDragGesture dragging = Dragging();
            dragging.End();
            dragging.End();
            Assert.AreEqual(ListDragPhase.Idle, dragging.Phase);
            Assert.AreEqual(-1, dragging.PointerId);
            Assert.IsNull(dragging.HeroId);
            Assert.AreEqual(ListDragMove.Ignored, dragging.Move(P, Origin + Up * 50f, true));
        }

        [Test]
        public void ReArm_AfterEnd_Works()
        {
            ListDragGesture g = Dragging();
            g.End();
            g.Arm(P, "h2", Origin);
            Assert.AreEqual(ListDragPhase.Pending, g.Phase);
            Assert.AreEqual("h2", g.HeroId);
            Assert.AreEqual(ListDragMove.StartDrag, g.Move(P, Origin + Up * 30f, true));
        }

        [Test]
        public void ConfirmDrag_OnlyFromPending()
        {
            var g = new ListDragGesture();
            g.ConfirmDrag();
            Assert.AreEqual(ListDragPhase.Idle, g.Phase);
        }

        [Test]
        public void PreviewVisible_OnlyOverFieldNotUiAndRayHit()
        {
            Assert.IsTrue(ListDragGesture.PreviewVisible(true, false, true));
            Assert.IsFalse(ListDragGesture.PreviewVisible(false, false, true), "outside #field-area");
            Assert.IsFalse(ListDragGesture.PreviewVisible(true, true, true), "over real UI");
            Assert.IsFalse(ListDragGesture.PreviewVisible(true, false, false), "ray missed the ground");
        }

        [Test]
        public void PanelToScreen_InvertsScaleOffsetAndFlip()
        {
            // Panel scale 0.5 (1920-wide reference on a 960-px screen), no offset, screen height 540.
            Vector2 origin = Vector2.zero;
            Vector2 unit = new(2f, 2f); // ScreenToPanel(1,1) = (2,2)
            Vector2 screen = PanelCoords.PanelToScreen(new Vector2(400f, 100f), origin, unit, 540f);
            Assert.AreEqual(200f, screen.x, 1e-4f);
            Assert.AreEqual(540f - 50f, screen.y, 1e-4f); // top-left panel → bottom-left screen
        }

        // ── Context popup placement (spec §8.4) ──────────────────────────

        private static readonly Rect Area = new(0f, 60f, 1920f, 860f); // between top bar and bottom strip
        private static readonly Vector2 PopupSize = new(520f, 400f);

        [Test]
        public void Popup_RightOfPawn_CentredVertically()
        {
            Vector2 p = PopupPlacement.Place(new Vector2(600f, 500f), PopupSize, Area);
            Assert.AreEqual(660f, p.x, 1e-3f);           // pawn x + 60
            Assert.AreEqual(300f, p.y, 1e-3f);           // 500 − 400/2
        }

        [Test]
        public void Popup_FlipsLeft_WhenRightOverflows()
        {
            Vector2 p = PopupPlacement.Place(new Vector2(1700f, 500f), PopupSize, Area);
            Assert.AreEqual(1700f - 60f - 520f, p.x, 1e-3f);
        }

        [Test]
        public void Popup_ClampsHorizontally_WhenBothSidesOverflow()
        {
            var narrow = new Rect(0f, 60f, 700f, 860f);
            Vector2 p = PopupPlacement.Place(new Vector2(350f, 500f), PopupSize, narrow);
            Assert.GreaterOrEqual(p.x, 0f);
            Assert.LessOrEqual(p.x + PopupSize.x, 700f + 1e-3f);
        }

        [Test]
        public void Popup_ClampsVertically_InsideArea()
        {
            Vector2 top = PopupPlacement.Place(new Vector2(600f, 80f), PopupSize, Area);
            Assert.AreEqual(60f, top.y, 1e-3f);                          // not over the top bar
            Vector2 bottom = PopupPlacement.Place(new Vector2(600f, 900f), PopupSize, Area);
            Assert.AreEqual(60f + 860f - 400f, bottom.y, 1e-3f);         // not over the bottom strip
        }

        [Test]
        public void Popup_LargerThanArea_PinsToStart()
        {
            var small = new Rect(10f, 20f, 300f, 200f);
            Vector2 p = PopupPlacement.Place(new Vector2(100f, 100f), PopupSize, small);
            Assert.AreEqual(10f, p.x, 1e-3f);
            Assert.AreEqual(20f, p.y, 1e-3f);
        }
    }
}
