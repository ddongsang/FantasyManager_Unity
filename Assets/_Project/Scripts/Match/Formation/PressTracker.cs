using UnityEngine;

namespace FantasyManager.Match
{
    public enum PressKind { None, Token, Empty }

    public enum PressRelease
    {
        None,       // nothing pressed, or released after moving past the threshold without a drag
        Click,      // token pressed + released within the threshold (no drag) → TokenSelected
        EmptyClick, // empty ground pressed + released within the threshold → EmptyFieldClicked
        DragEnd,    // a token drag actually moved → TokenMoved
    }

    /// <summary>
    /// FormationField's press / click / drag decision (meta-ui spec §8.3), pure so it
    /// is unit-tested: a press on a token or on empty ground; the threshold separates
    /// a click from a drag; MarkMoved reports the first real drag move exactly once
    /// (TokenDragStarted). Every press ends in Release or Cancel → back to None, so
    /// nothing (e.g. a stale empty press) survives a disable / clear / edit lock.
    /// Allocation-free.
    /// </summary>
    public sealed class PressTracker
    {
        private readonly float _thresholdSqr;

        public PressTracker(float thresholdPx)
        {
            _thresholdSqr = thresholdPx * thresholdPx;
        }

        public PressKind Kind { get; private set; }
        public bool Moved { get; private set; }
        public Vector2 PressPos { get; private set; }

        public void BeginToken(Vector2 pos) => Begin(PressKind.Token, pos);

        public void BeginEmpty(Vector2 pos) => Begin(PressKind.Empty, pos);

        /// <summary>Pointer is at least the threshold away from the press point.</summary>
        public bool ExceedsThreshold(Vector2 pos) => (pos - PressPos).sqrMagnitude >= _thresholdSqr;

        /// <summary>A token drag really moved. true only the FIRST time (= drag started).</summary>
        public bool MarkMoved()
        {
            if (Kind != PressKind.Token || Moved) return false;
            Moved = true;
            return true;
        }

        /// <summary>Classify the release, then reset to None.</summary>
        public PressRelease Release(Vector2 pos)
        {
            PressRelease result = PressRelease.None;
            bool withinThreshold = !ExceedsThreshold(pos);
            if (Kind == PressKind.Token)
            {
                if (Moved) result = PressRelease.DragEnd;
                else if (withinThreshold) result = PressRelease.Click;
            }
            else if (Kind == PressKind.Empty && withinThreshold)
            {
                result = PressRelease.EmptyClick;
            }
            Cancel();
            return result;
        }

        /// <summary>Abandon the press (disable / clear / edit lock / Esc). Idempotent.</summary>
        public void Cancel()
        {
            Kind = PressKind.None;
            Moved = false;
            PressPos = default;
        }

        private void Begin(PressKind kind, Vector2 pos)
        {
            Kind = kind;
            Moved = false;
            PressPos = pos;
        }
    }
}
