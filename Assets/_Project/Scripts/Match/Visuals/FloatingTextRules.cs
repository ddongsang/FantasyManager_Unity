using System;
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
                    return string.Empty; // skill names are passed as text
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
                default: return new Style(Color.white, 2.8f);
            }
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
