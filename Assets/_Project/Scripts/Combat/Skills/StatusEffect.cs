using System;

namespace FantasyManager.Combat
{
    /// <summary>
    /// One active StatMod / DoT on a hero (skills spec §5). Shield and Taunt are NOT stored here — they
    /// follow "only one" rules and live in dedicated HeroCombatant fields. All durations are integer tick
    /// countdowns (S1): seconds are converted once at application, so expiry / DoT counts are exact and
    /// independent of float accumulation, platform or match speed (4 s / 0.5 s at 30 Hz = exactly 8 DoT hits).
    /// Value type stored in HeroCombatant.Statuses (no per-tick allocation). Every entry in the list is
    /// active — expired entries are compacted out in step ①b, so there is no Active flag.
    /// </summary>
    public struct StatusEffect
    {
        public int FamilyId;              // = SkillDef.BaseSkillId — stacking key (enhanced + base = same family)
        public SkillEffectType Type;      // StatMod / DoT
        public StatKind Stat;             // StatMod only
        public float Value;               // StatMod = multiplier; DoT = damage per hit (fixed at application)
        public int TicksRemaining;
        public int IntervalTicks;         // DoT only
        public int IntervalRemaining;     // DoT only — first hit IntervalTicks ticks after application
        public HeroCombatant Source;      // DoT kill credit (LastKilledBy) + OnDotTick source
    }

    /// <summary>Seconds → integer ticks (skills §5, S1).</summary>
    public static class StatusTicks
    {
        // Degenerate-data cap (e.g. a huge Duration) so a countdown can never overflow. Unreachable with real data.
        private const int MaxTicks = int.MaxValue / 2;

        /// <summary>
        /// max(1, round(seconds / dt)) with MidpointRounding.AwayFromZero. The explicit (float) pins the
        /// single-precision quotient before rounding (same discipline as ComputeFlightTicks). dt and seconds
        /// are fixed values, so the result is deterministic. dt &lt;= 0 / NaN / negative seconds → 1.
        /// </summary>
        public static int FromSeconds(float seconds, float dt)
        {
            if (!(dt > 0f)) return 1;
            float quotient = (float)(seconds / dt);
            double rounded = Math.Round((double)quotient, MidpointRounding.AwayFromZero);
            if (!(rounded >= 1.0)) return 1;
            if (rounded >= MaxTicks) return MaxTicks;
            return (int)rounded;
        }
    }

    // Status-slot management half of HeroCombatant (skills §5). Application rules only — the per-tick
    // countdown / DoT damage / expiry events run in SkillExecutor.TickStatuses (sim step ①b).
    public partial class HeroCombatant
    {
        /// <summary>
        /// StatMod application (§5). Same key (FamilyId, StatMod, Stat) → refresh: ticks = max, value = the
        /// multiplier FARTHER from 1 (1.4 vs 1.3 → 1.4; 0.7 vs 0.8 → 0.7; a tie keeps the existing value).
        /// Otherwise appended at the end (application order = processing order, no cap — ✅Q6).
        /// </summary>
        public void ApplyStatMod(int familyId, StatKind stat, float mul, int ticks)
        {
            int i = IndexOfStatus(familyId, SkillEffectType.StatMod, stat);
            if (i >= 0)
            {
                StatusEffect s = Statuses[i];
                s.TicksRemaining = Math.Max(s.TicksRemaining, ticks);
                if (Math.Abs(mul - 1f) > Math.Abs(s.Value - 1f)) s.Value = mul;
                Statuses[i] = s;
                return;
            }

            Statuses.Add(new StatusEffect
            {
                FamilyId = familyId,
                Type = SkillEffectType.StatMod,
                Stat = stat,
                Value = mul,
                TicksRemaining = ticks,
            });
        }

        /// <summary>
        /// DoT application (§5). Same key (FamilyId, DoT) → refresh: ticks = max, damage = max; the interval
        /// phase (IntervalRemaining) and Source are KEPT so re-application never pushes the beat back.
        /// Otherwise appended; first hit after <paramref name="intervalTicks"/> ticks.
        /// </summary>
        public void ApplyDot(int familyId, float damagePerHit, int ticks, int intervalTicks, HeroCombatant source)
        {
            int i = IndexOfStatus(familyId, SkillEffectType.DoT, StatKind.None);
            if (i >= 0)
            {
                StatusEffect s = Statuses[i];
                s.TicksRemaining = Math.Max(s.TicksRemaining, ticks);
                s.Value = Math.Max(s.Value, damagePerHit);
                Statuses[i] = s;
                return;
            }

            Statuses.Add(new StatusEffect
            {
                FamilyId = familyId,
                Type = SkillEffectType.DoT,
                Stat = StatKind.None,
                Value = damagePerHit,
                TicksRemaining = ticks,
                IntervalTicks = intervalTicks,
                IntervalRemaining = intervalTicks,
                Source = source,
            });
        }

        /// <summary>
        /// Shield (§5): only one — absorption = max(current, new), ticks = max(current, new). Ends at step ①b
        /// when the ticks run out or damage drained it to 0.
        /// </summary>
        public void ApplyShield(float amount, int ticks)
        {
            ShieldHp = Math.Max(ShieldHp, amount);
            ShieldTicks = Math.Max(ShieldTicks, ticks);
        }

        /// <summary>
        /// Taunt (§5): the LAST caster wins (TauntedBy = caster, TauntTicks = ticks); the same caster again
        /// keeps the longer countdown (max).
        /// </summary>
        public void ApplyTaunt(HeroCombatant caster, int ticks)
        {
            if (ReferenceEquals(TauntedBy, caster) && TauntTicks > 0)
            {
                TauntTicks = Math.Max(TauntTicks, ticks);
                return;
            }

            TauntedBy = caster;
            TauntTicks = ticks;
        }

        private int IndexOfStatus(int familyId, SkillEffectType type, StatKind stat)
        {
            for (int i = 0; i < Statuses.Count; i++)
            {
                StatusEffect s = Statuses[i];
                if (s.FamilyId == familyId && s.Type == type && s.Stat == stat) return i;
            }
            return -1;
        }

        private bool HasStatMod(StatKind stat)
        {
            for (int i = 0; i < Statuses.Count; i++)
            {
                StatusEffect s = Statuses[i];
                if (s.Type == SkillEffectType.StatMod && s.Stat == stat) return true;
            }
            return false;
        }

        // baseValue × every active multiplier of this kind, in list (application) order. No match → baseValue
        // returned as-is (no multiply at all — bit-identical skill-less path, §4.3).
        private float ApplyStatMods(StatKind stat, float baseValue)
        {
            float value = baseValue;
            for (int i = 0; i < Statuses.Count; i++)
            {
                StatusEffect s = Statuses[i];
                if (s.Type == SkillEffectType.StatMod && s.Stat == stat) value *= s.Value;
            }
            return value;
        }
    }
}
