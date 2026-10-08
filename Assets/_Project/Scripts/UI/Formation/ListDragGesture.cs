using System;
using UnityEngine;

namespace FantasyManager.UI
{
    public enum ListDragPhase { Idle, Pending, Dragging, Scrolling }

    public enum ListDragMove
    {
        Ignored,     // idle / other pointer
        Waiting,     // pending, below the threshold
        Cancelled,   // gesture ended (downward, or the button is no longer held)
        StartDrag,   // threshold + mostly-upward met: caller confirms (ConfirmDrag) or refuses (End)
        Dragging,    // already dragging: follow the pointer
        StartScroll, // threshold + mostly-horizontal met: now Scrolling — caller captures + applies ScrollDelta
        Scrolling,   // already scrolling: apply ScrollDelta (dx since the previous move)
    }

    /// <summary>
    /// Owned-strip gesture (meta-ui spec §8.3), pure state machine so the tricky
    /// transitions are unit-tested without a UITK panel. The owned list is a
    /// BOTTOM horizontal strip (2026-10-07), so "toward the field" = UP (panel y
    /// decreases).
    /// Idle → Arm → Pending → past the threshold:
    ///   mostly UP (dy &lt; 0, |dy| &gt; |dx|)          → StartDrag → ConfirmDrag → Dragging → Up = drop;
    ///   mostly HORIZONTAL (|dx| ≥ |dy|)             → StartScroll → Scrolling (we scroll the strip
    ///     ourselves — UITK ScrollView only drag-scrolls touch, never mouse; 2026-10-08) → Up = end;
    ///   mostly DOWN                                  → Cancelled.
    /// Every other path returns to Idle: a move with the primary button no longer held (a missed up —
    /// Pending must never survive it), leaving the strip while Pending unless it leaves UPWARD with the
    /// button held (= start the drag early; the strip is short), cancel/capture-out/Esc/dispose (End).
    /// Allocation-free.
    /// </summary>
    public sealed class ListDragGesture
    {
        public const float DefaultThresholdPx = 12f;

        private readonly float _thresholdSqr;
        private float _lastX;

        public ListDragGesture(float thresholdPx = DefaultThresholdPx)
        {
            _thresholdSqr = thresholdPx * thresholdPx;
        }

        public ListDragPhase Phase { get; private set; }
        public int PointerId { get; private set; } = -1;
        public string HeroId { get; private set; }
        public Vector2 Start { get; private set; }

        /// <summary>
        /// Horizontal pointer delta to scroll by for the last StartScroll/Scrolling move (panel px).
        /// StartScroll = the whole displacement since the press (content follows the finger from the
        /// press point); Scrolling = dx since the previous move.
        /// </summary>
        public float ScrollDelta { get; private set; }

        /// <summary>Pointer down on a list item. Any previous gesture is discarded.</summary>
        public void Arm(int pointerId, string heroId, Vector2 position)
        {
            End();
            if (string.IsNullOrEmpty(heroId)) return;
            Phase = ListDragPhase.Pending;
            PointerId = pointerId;
            HeroId = heroId;
            Start = position;
            _lastX = position.x;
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

            if (Phase == ListDragPhase.Scrolling)
            {
                ScrollDelta = position.x - _lastX;
                _lastX = position.x;
                return ListDragMove.Scrolling;
            }

            Vector2 d = position - Start;
            if (d.sqrMagnitude < _thresholdSqr) return ListDragMove.Waiting;

            if (IsUpward(d)) return ListDragMove.StartDrag;
            if (IsHorizontal(d))
            {
                Phase = ListDragPhase.Scrolling;
                ScrollDelta = d.x;
                _lastX = position.x;
                return ListDragMove.StartScroll;
            }

            End(); // mostly downward = away from the field
            return ListDragMove.Cancelled;
        }

        // Panel space is y-down: toward the field (above the strip) = negative y, mostly vertical.
        private static bool IsUpward(Vector2 d) => d.y < 0f && Math.Abs(d.y) > Math.Abs(d.x);

        // Ties (|dx| == |dy|) are horizontal: scrolling is the harmless reading of an ambiguous move.
        private static bool IsHorizontal(Vector2 d) => Math.Abs(d.x) >= Math.Abs(d.y);

        /// <summary>Caller accepted StartDrag (pointer captured, preview pawn spawned).</summary>
        public void ConfirmDrag()
        {
            if (Phase == ListDragPhase.Pending) Phase = ListDragPhase.Dragging;
        }

        /// <summary>
        /// Pointer up. true = it ended a placement DRAG (caller decides drop vs cancel by
        /// position); heroId is the dragged hero. A scroll or a tap returns false. Ends the
        /// gesture either way. Other pointers are ignored (false, no change).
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
        /// arm (Cancelled), so a missed up can't keep it alive. Dragging / Scrolling (captured) /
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

        /// <summary>
        /// New horizontal scroll offset for a pointer delta: content follows the pointer
        /// (offset -= dx), clamped to [0, contentWidth - viewportWidth]. Pure; also used by the
        /// mouse wheel.
        /// </summary>
        public static float ClampScroll(float currentOffset, float pointerDx, float contentWidth, float viewportWidth)
        {
            float max = contentWidth - viewportWidth;
            if (float.IsNaN(max) || max < 0f) max = 0f;
            float next = currentOffset - pointerDx;
            return next < 0f ? 0f : next > max ? max : next;
        }

        /// <summary>Back to Idle (cancel / capture lost / Esc / dispose). Idempotent.</summary>
        public void End()
        {
            Phase = ListDragPhase.Idle;
            PointerId = -1;
            HeroId = null;
            Start = default;
            ScrollDelta = 0f;
            _lastX = 0f;
        }
    }
}
