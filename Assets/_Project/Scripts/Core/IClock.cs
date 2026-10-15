using System;

namespace FantasyManager.Core
{
    /// <summary>
    /// Injected time source (acquisition spec §5.1). Recruit/breeding slots,
    /// cooldowns and parent eligibility all read the same clock so the debug
    /// offset applies consistently and tests can use a fake.
    /// </summary>
    public interface IClock
    {
        DateTime UtcNow { get; }
    }

    public sealed class SystemClock : IClock
    {
        public DateTime UtcNow => DateTime.UtcNow;
    }

    /// <summary>
    /// Wraps another clock and adds an accumulated debug offset (spec §5.1/§11).
    /// The offset is NOT persisted — development only.
    /// </summary>
    public sealed class OffsetClock : IClock
    {
        private readonly IClock _inner;

        public TimeSpan Offset { get; private set; }

        public OffsetClock(IClock inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        /// <summary>Accumulates <paramref name="delta"/>; negative values are rejected with a warning.</summary>
        public void Advance(TimeSpan delta)
        {
            if (delta < TimeSpan.Zero)
            {
                Log.Warn($"OffsetClock: negative Advance({delta}) rejected.");
                return;
            }
            Offset += delta;
            OffsetChanged?.Invoke();
        }

        /// <summary>Fires after a successful Advance — lets time-driven UI re-evaluate at once (debug only path).</summary>
        public event Action OffsetChanged;

        public DateTime UtcNow => _inner.UtcNow + Offset;
    }
}
