using System;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Season + rank point (rewards-season spec §4). Operates directly on <c>SaveData.Season</c>
    /// (in-memory) and NEVER saves — match settlement / debug save once at their end.
    /// Server-authoritative tier: pure .NET (Core logger + IClock only), every dependency injected.
    ///
    /// Initialization (ctor, spec §4.2):
    ///  - !Initialized (new / pre-10단계 save) → SeasonId 1, RP = StartingValue, start = clock now.
    ///  - SeasonId ≠ V1SeasonId → same reset + Info log.
    ///  - otherwise restore; RP &lt; 0 (corrupt) → 0 + Warn; unreadable start → now + Warn.
    /// Like the wallet's initial grant, the ctor only touches the in-memory section; it reports
    /// <see cref="ModifiedOnLoad"/> so the bootstrap persists the pinned start time once
    /// (otherwise a session with no other save would re-pin it on the next boot).
    /// </summary>
    public sealed class SeasonService : ISeason
    {
        /// <summary>v1 season id (TODO v2: from the server response).</summary>
        public const int V1SeasonId = 1;

        // DateTimeOffset.FromUnixTimeSeconds valid range (0001-01-01 .. 9999-12-31).
        private const long MinUnixSeconds = -62135596800L;
        private const long MaxUnixSeconds = 253402300799L;

        private readonly SaveService _save;
        private readonly IClock _clock;
        private readonly RewardTuning _tuning;

        public event Action<int> RankPointChanged;

        private SeasonSaveData Section => _save.Data.Season;

        /// <summary>True when the ctor initialized / reset / repaired the section (caller should save once).</summary>
        public bool ModifiedOnLoad { get; }

        public SeasonService(IGameDataProvider data, SaveService save, IClock clock, RewardTuning tuning)
        {
            if (data == null) throw new ArgumentNullException(nameof(data)); // kept for the spec'd signature / v2 server data
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));

            _save.Data.Season ??= new SeasonSaveData();
            SeasonSaveData s = Section;

            if (!s.Initialized)
            {
                StartNewSeason(s);
                ModifiedOnLoad = true;
                Log.Info($"SeasonService: season {V1SeasonId} initialized (RP {s.RankPoint}, start {SeasonStartUtc:u}).");
            }
            else if (s.SeasonId != V1SeasonId)
            {
                int oldId = s.SeasonId;
                StartNewSeason(s);
                ModifiedOnLoad = true;
                Log.Info($"SeasonService: saved season {oldId} != current {V1SeasonId} — reset (RP {s.RankPoint}).");
            }
            else
            {
                if (s.RankPoint < 0)
                {
                    Log.Warn($"SeasonService: saved RankPoint {s.RankPoint} is negative (corrupt save) — set to 0.");
                    s.RankPoint = 0;
                    ModifiedOnLoad = true;
                }
                if (s.SeasonStartUnixSeconds < MinUnixSeconds || s.SeasonStartUnixSeconds > MaxUnixSeconds)
                {
                    Log.Warn($"SeasonService: saved season start {s.SeasonStartUnixSeconds} is out of range (corrupt save) — re-pinned to now.");
                    s.SeasonStartUnixSeconds = ToUnixSeconds(_clock.UtcNow);
                    ModifiedOnLoad = true;
                }
            }

            if (IsExpired)
            {
                // v1: display only, RP keeps accumulating (spec §4.3). Boot-time info, once.
                Log.Info($"SeasonService: season {SeasonId} ended at {SeasonEndUtc:u} — awaiting settlement (v2).");
            }
        }

        // ── ISeason ──────────────────────────────────────────────────────
        public int SeasonId => Section.SeasonId;
        public int RankPoint => Section.RankPoint;

        public DateTime SeasonStartUtc => DateTimeOffset.FromUnixTimeSeconds(Section.SeasonStartUnixSeconds).UtcDateTime;

        public DateTime SeasonEndUtc
        {
            get
            {
                DateTime start = SeasonStartUtc;
                TimeSpan length = TimeSpan.FromDays(7d * _tuning.SeasonLengthWeeks);
                return DateTime.MaxValue - start < length ? DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc) : start + length;
            }
        }

        public TimeSpan Remaining
        {
            get
            {
                TimeSpan left = SeasonEndUtc - ToUtc(_clock.UtcNow);
                return left > TimeSpan.Zero ? left : TimeSpan.Zero;
            }
        }

        public bool IsExpired => Remaining == TimeSpan.Zero;

        public RankPointChange ApplyDelta(int delta)
        {
            int before = Section.RankPoint;
            long next = (long)before + delta;
            int after = next < 0 ? 0 : next > int.MaxValue ? int.MaxValue : (int)next;
            return Set(before, after, delta);
        }

        // ── Debug (App DebugAcquisition via InternalsVisibleTo — spec §10) ──
        /// <summary>RP back to Match_RankPoint_StartingValue. Fires on change; does not save.</summary>
        internal RankPointChange DebugResetToStart()
        {
            int before = Section.RankPoint;
            return Set(before, _tuning.StartingRankPoint, _tuning.StartingRankPoint - before);
        }

        // ── Internals ────────────────────────────────────────────────────
        private RankPointChange Set(int before, int after, int requested)
        {
            if (after != before)
            {
                Section.RankPoint = after;
                RankPointChanged?.Invoke(after);
            }
            return new RankPointChange(before, after, requested);
        }

        private void StartNewSeason(SeasonSaveData s)
        {
            s.SeasonId = V1SeasonId;
            s.RankPoint = _tuning.StartingRankPoint;
            s.SeasonStartUnixSeconds = ToUnixSeconds(_clock.UtcNow);
            s.Initialized = true;
        }

        // Kind-safe: a Local-kind clock value is converted, Unspecified is treated as UTC.
        private static DateTime ToUtc(DateTime t) =>
            t.Kind == DateTimeKind.Local ? t.ToUniversalTime() : DateTime.SpecifyKind(t, DateTimeKind.Utc);

        private static long ToUnixSeconds(DateTime t) => new DateTimeOffset(ToUtc(t)).ToUnixTimeSeconds();
    }
}
