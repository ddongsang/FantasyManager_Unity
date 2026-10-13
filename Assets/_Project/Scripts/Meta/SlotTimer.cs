using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Shared timed-slot arithmetic for recruit / breeding slots (acquisition
    /// spec §5.4/§5.5). Stateless; times are UTC ticks inside <see cref="TimedSlotData"/>.
    /// </summary>
    public static class SlotTimer
    {
        public static SlotState State(TimedSlotData slot, DateTime now)
        {
            if (slot == null || !slot.InUse) return SlotState.Empty;
            return now.Ticks >= slot.FinishTicks ? SlotState.Ready : SlotState.Running;
        }

        /// <summary>Time left; never negative. Empty slot → zero.</summary>
        public static TimeSpan Remaining(TimedSlotData slot, DateTime now)
        {
            if (slot == null || !slot.InUse) return TimeSpan.Zero;
            long left = slot.FinishTicks - now.Ticks;
            return left > 0 ? TimeSpan.FromTicks(left) : TimeSpan.Zero;
        }

        public static void Start(TimedSlotData slot, DateTime now, int durationSeconds)
        {
            long duration = Math.Max(0, durationSeconds) * TimeSpan.TicksPerSecond;
            slot.InUse = true;
            slot.StartTicks = now.Ticks;
            slot.FinishTicks = now.Ticks + duration;
        }

        public static void FinishNow(TimedSlotData slot, DateTime now)
        {
            slot.FinishTicks = now.Ticks;
        }

        public static void Clear(TimedSlotData slot)
        {
            slot.InUse = false;
            slot.StartTicks = 0;
            slot.FinishTicks = 0;
        }

        /// <summary>
        /// Skip price (spec §5.5): remaining ≤ 0 → 0, else ceil(hours) × gemPerHour.
        /// Integer math (no floating-point edge at exact hour boundaries).
        /// </summary>
        public static long SkipGemCost(TimeSpan remaining, int gemPerHour)
        {
            if (remaining <= TimeSpan.Zero) return 0;
            long ticks = remaining.Ticks;
            long hours = (ticks + TimeSpan.TicksPerHour - 1) / TimeSpan.TicksPerHour;
            return hours * Math.Max(0, gemPerHour);
        }

        /// <summary>
        /// Size-normalizes a slot list to <paramref name="count"/> (spec §5.4): pads
        /// with new empty slots (and replaces null entries); extra slots are trimmed
        /// ONLY when empty — in-use extras are kept with a warning so a running
        /// result is never lost. Not persisted here; the next Save writes it.
        /// </summary>
        public static void NormalizeCount<T>(List<T> slots, int count, Func<T> createEmpty, Func<T, bool> isInUse, string label)
            where T : class
        {
            for (int i = 0; i < slots.Count; i++)
            {
                slots[i] ??= createEmpty();
            }
            while (slots.Count < count)
            {
                slots.Add(createEmpty());
            }
            for (int i = slots.Count - 1; i >= count; i--)
            {
                if (isInUse(slots[i]))
                {
                    Log.Warn($"{label}: slot {i} is in use beyond the configured count {count} — kept.");
                    continue;
                }
                slots.RemoveAt(i);
            }
        }
    }
}
