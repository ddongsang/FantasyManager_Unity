using System;
using FantasyManager.Combat;
using UnityEngine;

namespace FantasyManager.Match
{
    public enum FloatingTextKind
    {
        None = 0,        // nothing to show
        SkillName,
        Heal,
        SkillDamage,
        SkillCrit,
        Dot,
        BasicDamage,
        BasicCrit,
        Miss,
        Absorb,
        LeaderProc,      // deck-leader §8.3.1: "수호" / "쿨다운↓" at the proc moment (text passed in)
    }

    /// <summary>Which damage event a pending number belongs to (decides the style).</summary>
    public enum DamageSource { Basic, Skill, Dot }

    /// <summary>
    /// Pure rules of the floating text (skills spec §13.2): what a damage event shows, the text format and the
    /// per-kind style. Engine-light (UnityEngine.Color only) so EditMode tests cover it without a scene.
    /// </summary>
    public static class FloatingTextRules
    {
        public const string AbsorbText = "흡수";
        public const string MissText = "MISS";

        /// <summary>
        /// One damage event -> one number. hpLost = actual HP removed (OnDamageTaken), absorbed = shield
        /// absorption. Everything absorbed (hpLost 0, absorbed > 0) = "흡수"; nothing at all = None.
        /// A crit enlarges Basic / Skill numbers; DoT never crits.
        /// </summary>
        public static FloatingTextKind DecideDamage(float hpLost, float absorbed, DamageSource source, bool critical)
        {
            if (hpLost <= 0f) return absorbed > 0f ? FloatingTextKind.Absorb : FloatingTextKind.None;

            switch (source)
            {
                case DamageSource.Dot: return FloatingTextKind.Dot;
                case DamageSource.Skill: return critical ? FloatingTextKind.SkillCrit : FloatingTextKind.SkillDamage;
                default: return critical ? FloatingTextKind.BasicCrit : FloatingTextKind.BasicDamage;
            }
        }

        /// <summary>Display text of a number kind. Damage: rounded, at least 1 (a real loss never reads "0"). Heal: "+N".</summary>
        public static string Format(FloatingTextKind kind, float amount)
        {
            switch (kind)
            {
                case FloatingTextKind.Absorb: return AbsorbText;
                case FloatingTextKind.Miss: return MissText;
                case FloatingTextKind.Heal: return "+" + Mathf.Max(1, Mathf.RoundToInt(amount)).ToString();
                case FloatingTextKind.None:
                case FloatingTextKind.SkillName:
                case FloatingTextKind.LeaderProc:
                    return string.Empty; // skill names / leader proc texts are passed as text
                default: return Mathf.Max(1, Mathf.RoundToInt(amount)).ToString();
            }
        }

        /// <summary>Heal popups with nothing restored (full HP) are skipped.</summary>
        public static bool ShouldShowHeal(float amount) => amount >= 0.5f;

        public readonly struct Style
        {
            public readonly Color Color;
            public readonly float FontSize; // TMP 3D font size (world: ~0.1 unit per point) — TODO tune
            public Style(Color color, float fontSize) { Color = color; FontSize = fontSize; }
        }

        /// <summary>Spec §13.2 colors: name white/big, heal green, skill orange, DoT purple, basic white (crit bigger), MISS grey, 흡수 sky blue.</summary>
        public static Style StyleOf(FloatingTextKind kind)
        {
            switch (kind)
            {
                case FloatingTextKind.SkillName: return new Style(Color.white, 4.2f);
                case FloatingTextKind.Heal: return new Style(new Color(0.35f, 1f, 0.45f), 3.5f);
                case FloatingTextKind.SkillDamage: return new Style(new Color(1f, 0.6f, 0.15f), 3.5f);
                case FloatingTextKind.SkillCrit: return new Style(new Color(1f, 0.6f, 0.15f), 5.2f);
                case FloatingTextKind.Dot: return new Style(new Color(0.75f, 0.4f, 1f), 2.8f);
                case FloatingTextKind.BasicDamage: return new Style(Color.white, 2.8f);
                case FloatingTextKind.BasicCrit: return new Style(new Color(1f, 0.92f, 0.3f), 4.5f);
                case FloatingTextKind.Miss: return new Style(new Color(0.75f, 0.75f, 0.75f), 2.8f);
                case FloatingTextKind.Absorb: return new Style(new Color(0.5f, 0.85f, 1f), 3.2f);
                case FloatingTextKind.LeaderProc: return new Style(Color.white, 3.5f); // = heal size, TODO provisional (deck-leader §8.3.1)
                default: return new Style(Color.white, 2.8f);
            }
        }

        // ── Deck leader (deck-leader §8.3.1 / §8.3.2) ────────────────────

        public const string GuardOathProcText = "수호";
        public const string SkillKillRefundProcText = "쿨다운↓"; // also SkillCastRefund (same text, §8.3.1)

        /// <summary>Bonus "+N" colour (deck-leader §8.3.2): orange #FF9A3C.</summary>
        public static readonly Color BonusColor = new Color(1f, 154f / 255f, 60f / 255f, 1f);
        public const float BonusSizeScale = 0.75f;

        /// <summary>
        /// OnLeaderProc → the floating text kind: GuardOath / SkillCastRefund / SkillKillRefund = LeaderProc; everything
        /// else = None (heal effects show through OnLeaderEffect as a heal number; the damage-multiplier effects have no
        /// proc; the OpTacticAmplify retreat proc is tally-only — no text).
        /// </summary>
        public static FloatingTextKind DecideLeaderProc(LeaderEffectType type) =>
            type == LeaderEffectType.GuardOath || type == LeaderEffectType.SkillCastRefund ||
            type == LeaderEffectType.SkillKillRefund
                ? FloatingTextKind.LeaderProc
                : FloatingTextKind.None;

        /// <summary>The proc text: "수호" (GuardOath), "쿨다운↓" (SkillCastRefund / SkillKillRefund), empty otherwise.</summary>
        public static string LeaderProcText(LeaderEffectType type)
        {
            switch (type)
            {
                case LeaderEffectType.GuardOath: return GuardOathProcText;
                case LeaderEffectType.SkillCastRefund:
                case LeaderEffectType.SkillKillRefund: return SkillKillRefundProcText;
                default: return string.Empty;
            }
        }

        /// <summary>
        /// OnLeaderEffect → a heal number on the subject: KillHeal, HealShare and SacrificeHeal (hero-roster §10.6); the
        /// amount then follows <see cref="ShouldShowHeal"/>.
        /// </summary>
        public static bool LeaderEffectShowsHeal(LeaderEffectType type) =>
            type == LeaderEffectType.KillHeal || type == LeaderEffectType.HealShare ||
            type == LeaderEffectType.SacrificeHeal;

        /// <summary>Only basic / skill damage numbers split off a bonus (DoT never does — §8.3.2).</summary>
        public static bool SplitsBonus(FloatingTextKind kind) =>
            kind == FloatingTextKind.BasicDamage || kind == FloatingTextKind.BasicCrit ||
            kind == FloatingTextKind.SkillDamage || kind == FloatingTextKind.SkillCrit;

        /// <summary>
        /// Displayed damage S (skills §13.2, 2026-11-25): applied damage (the paired event's final damage, overkill
        /// included) − shield absorbed, never below 0.
        /// </summary>
        public static float DisplayDamage(float finalDamage, float absorbed)
        {
            float s = finalDamage - (absorbed > 0f ? absorbed : 0f);
            return s > 0f ? s : 0f; // NaN → 0
        }

        /// <summary>
        /// §8.3.2 split of the displayed damage <paramref name="shown"/> (S): B = BonusDamage × S / finalDamage (final ≤ 0
        /// → 0), clamped to [0, S]; main = S − B. When round(B) &lt; 1 there is no bonus popup and main = S (nothing is
        /// subtracted).
        /// </summary>
        public static void SplitDamage(float shown, float bonusDamage, float finalDamage, out float main, out float bonus)
        {
            bonus = 0f;
            if (shown > 0f && finalDamage > 0f && bonusDamage > 0f)
            {
                float b = bonusDamage * shown / finalDamage;
                bonus = b < shown ? b : shown;
            }
            if (!ShouldShowBonus(bonus)) bonus = 0f;
            main = shown - bonus;
        }

        /// <summary>A bonus is shown only when its rounded value is at least 1 (§8.3.2).</summary>
        public static bool ShouldShowBonus(float bonus) => Mathf.RoundToInt(bonus) >= 1;

        /// <summary>Bonus text "+N" (rounded).</summary>
        public static string FormatBonus(float bonus) => "+" + Mathf.RoundToInt(bonus).ToString();

        /// <summary>Bonus style: orange, 0.75 x the main number's size (§8.3.2).</summary>
        public static Style BonusStyle(FloatingTextKind mainKind) =>
            new Style(BonusColor, StyleOf(mainKind).FontSize * BonusSizeScale);

        /// <summary>
        /// Horizontal world offset of the bonus popup's centre from the main number's centre, so it sits to the right:
        /// half of each text's width plus a small gap. Width ~ chars x 0.6 em, em = fontSize x 0.1 world units (the pool's
        /// "~0.1 unit per point"). TODO tune at the Play Mode smoke.
        /// </summary>
        public static float BonusOffsetX(string mainText, float mainFontSize, string bonusText, float bonusFontSize)
        {
            const float emPerPoint = 0.1f, glyphWidthEm = 0.6f, gap = 0.08f;
            float mainWidth = (mainText?.Length ?? 0) * glyphWidthEm * mainFontSize * emPerPoint;
            float bonusWidth = (bonusText?.Length ?? 0) * glyphWidthEm * bonusFontSize * emPerPoint;
            return (mainWidth + bonusWidth) * 0.5f + gap;
        }

        // ── Animation curve (pure) ───────────────────────────────────────

        /// <summary>Normalized age 0..1 (clamped); lifetime &lt;= 0 = already done.</summary>
        public static float Progress(float elapsed, float lifetime) =>
            lifetime <= 0f ? 1f : Mathf.Clamp01(elapsed / lifetime);

        /// <summary>Alpha over life: fully opaque for the first 30 %, then a linear fade to 0 at the end.</summary>
        public static float AlphaAt(float progress)
        {
            const float holdUntil = 0.3f;
            if (progress <= holdUntil) return 1f;
            return Mathf.Clamp01(1f - (progress - holdUntil) / (1f - holdUntil));
        }

        /// <summary>Rise offset (ease-out): fast at first, slowing toward the top.</summary>
        public static float RiseAt(float progress, float riseHeight)
        {
            float inv = 1f - Mathf.Clamp01(progress);
            return riseHeight * (1f - inv * inv);
        }

        /// <summary>
        /// Deterministic horizontal stagger so simultaneous numbers on one hero do not stack exactly
        /// (view-only, no random). counter cycles -1, 0, +1 times spacing.
        /// </summary>
        public static float StaggerX(int counter, float spacing)
        {
            int slot = ((counter % 3) + 3) % 3 - 1;
            return slot * spacing;
        }

        // Compile-time guard that every kind has a style branch is not possible with a switch default; the test enumerates.
        internal static FloatingTextKind[] AllKinds => (FloatingTextKind[])Enum.GetValues(typeof(FloatingTextKind));
    }
}
