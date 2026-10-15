using System;

namespace FantasyManager.Data
{
    /// <summary>
    /// Season + rank-point state (rewards-season spec §4.1). Implemented by Meta
    /// (SeasonService). Like the wallet it mutates the in-memory SaveData section only —
    /// it NEVER saves; the orchestration (match settlement, debug) saves once.
    /// v1: SeasonId fixed at 1, no rollover / season-end reward (v2 server, spec §18).
    /// </summary>
    public interface ISeason
    {
        int SeasonId { get; }
        int RankPoint { get; }
        DateTime SeasonStartUtc { get; }

        /// <summary>SeasonStartUtc + Season_Length_Weeks × 7 days.</summary>
        DateTime SeasonEndUtc { get; }

        /// <summary>max(0, SeasonEndUtc − clock.UtcNow).</summary>
        TimeSpan Remaining { get; }

        /// <summary>Remaining == 0. v1: display only — RP keeps accumulating (spec §4.3).</summary>
        bool IsExpired { get; }

        /// <summary>
        /// Applies <paramref name="delta"/> with a floor of 0. Fires <see cref="RankPointChanged"/>
        /// only when the value actually changed. Does not save.
        /// </summary>
        RankPointChange ApplyDelta(int delta);

        /// <summary>New rank point. Fires only on an actual change.</summary>
        event Action<int> RankPointChanged;
    }

    /// <summary>Before/after of one rank-point application (floor 0 may clip the request).</summary>
    public readonly struct RankPointChange
    {
        public readonly int Before;
        public readonly int After;
        public readonly int RequestedDelta;

        public RankPointChange(int before, int after, int requestedDelta)
        {
            Before = before;
            After = after;
            RequestedDelta = requestedDelta;
        }

        public int AppliedDelta => After - Before;

        public override string ToString() => $"{Before}->{After} (req {RequestedDelta:+0;-0;0})";
    }
}
