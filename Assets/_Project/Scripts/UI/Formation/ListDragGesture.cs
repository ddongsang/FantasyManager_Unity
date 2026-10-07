using System;
using UnityEngine;

namespace FantasyManager.UI
{
    public enum ListDragPhase { Idle, Pending, Dragging }

    public enum ListDragMove
    {
        Ignored,    // idle / other pointer
        Waiting,    // pending, below the threshold
        Cancelled,  // gesture ended (horizontal = strip scroll, downward, or the button is no longer held)
        StartDrag,  // threshold + mostly-upward met: caller confirms (ConfirmDrag) or refuses (End)
        Dragging,   // already dragging: follow the pointer
    }

    /// <summary>
    /// Owned-list → field drag gesture (meta-ui spec §8.3), pure state machine
    /// so the tricky transitions are unit-tested without a UITK panel.
    /// The owned list is a BOTTOM horizontal strip (2026-10-07, UE match-ui §12–§14),
    /// so "toward the field" = UP (panel y decreases).
    /// Idle → Arm → Pending → (≥ threshold, dy &lt; 0, |dy| &gt; |dx|) StartDrag →
    /// ConfirmDrag → Dragging → Up = drop. Every other path returns to Idle:
    /// horizontal movement (the strip keeps scrolling), downward movement, a
    /// move with the primary button no longer held (a missed up — Pending must
    /// never survive it), leaving the strip while Pending unless it leaves
    /// UPWARD with the button held (= start the drag early; the strip is short),
    /// cancel/capture-out/Esc/dispose (End). Allocation-free.
    /// </summary>
    public sealed class ListDragGesture
    {
        public const float DefaultThresholdPx = 12f;

        private readonly float _thresholdSqr;

        public ListDragGesture(float thresholdPx = DefaultThresholdPx)
        {
            _thresholdSqr = thresholdPx * thresholdPx;
        }

        public ListDragPhase Phase { get; private set; }
        public int PointerId { get; private set; } = -1;
        public string HeroId { get; private set; }
        public Vector2 Start { get; private set; }

        /// <summary>Pointer down on a list item. Any previous gesture is discarded.</summary>
        public void Arm(int pointerId, string heroId, Vector2 position)
        {
            End();
            if (string.IsNullOrEmpty(heroId)) return;
            Phase = ListDragPhase.Pending;
            PointerId = pointerId;
            HeroId = heroId;
            Start = position;
        }

        public ListDragMove Move(int pointerId, Vector2 position, bool primaryPressed)
        {
            if (Phase == ListDragPhase.Idle || pointerId != PointerId) return ListDragMove.Ignored;

            if (!primaryPressed)
            {
                End(); // the up was missed (released outside the list before capture)
                return ListDragMove.Cancelled;
            }

            if (Phase == ListDragPhase.Dragging) return ListDragMove.Dragging;

            Vector2 d = position - Start;
            if (d.sqrMagnitude < _thresholdSqr) return ListDragMove.Waiting;

            if (!IsUpward(d))
            {
                End(); // horizontal = strip scrolling, downward = away from the field
                return ListDragMove.Cancelled;
            }
            return ListDragMove.StartDrag;
        }

        // Panel space is y-down: toward the field (above the strip) = negative y, mostly vertical.
        private static bool IsUpward(Vector2 d) => d.y < 0f && Math.Abs(d.y) > Math.Abs(d.x);

        /// <summary>Caller accepted StartDrag (pointer captured, ghost shown).</summary>
        public void ConfirmDrag()
        {
            if (Phase == ListDragPhase.Pending) Phase = ListDragPhase.Dragging;
        }

        /// <summary>
        /// Pointer up. true = it ended a drag (caller decides drop vs cancel by
        /// position); heroId is the dragged hero. Ends the gesture either way.
        /// Other pointers are ignored (false, no change).
        /// </summary>
        public bool Up(int pointerId, out string heroId)
        {
            heroId = null;
            if (Phase == ListDragPhase.Idle || pointerId != PointerId) return false;

            bool wasDragging = Phase == ListDragPhase.Dragging;
            heroId = HeroId;
            End();
            return wasDragging;
        }

        /// <summary>
        /// Pointer left the strip. Pending: leaving UPWARD with the button held = StartDrag
        /// (even below the threshold — the strip is only ~76 px tall); anything else ends the
        /// arm (Cancelled), so a missed up can't keep it alive. Dragging (captured) /
        /// idle / other pointer = Ignored.
        /// </summary>
        public ListDragMove Leave(int pointerId, Vector2 position, bool primaryPressed)
        {
            if (Phase != ListDragPhase.Pending || pointerId != PointerId) return ListDragMove.Ignored;

            if (primaryPressed && IsUpward(position - Start)) return ListDragMove.StartDrag;
            End();
            return ListDragMove.Cancelled;
        }

        /// <summary>
        /// Drag preview pawn visibility / drop validity: the pointer is inside the
        /// transparent field area, not over real UI, and its ray hits the ground.
        /// </summary>
        public static bool PreviewVisible(bool overFieldArea, bool pointerOverUi, bool rayHitGround) =>
            overFieldArea && !pointerOverUi && rayHitGround;

        /// <summary>Back to Idle (cancel / capture lost / Esc / dispose). Idempotent.</summary>
        public void End()
        {
            Phase = ListDragPhase.Idle;
            PointerId = -1;
            HeroId = null;
            Start = default;
        }
    }
}
