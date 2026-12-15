using System;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Assembled, immutable skill definition (skills spec §3.2). Resolved ONCE per match by SkillCatalog
    /// from a SkillData row (enum columns baked in — no reflection or data lookup in the tick) and shared
    /// by reference across every hero that has it. Carries no genetic/class notion: the slot it is placed
    /// in decides that role (§4.1). DisplayName is view-only — the sim never reads it.
    /// </summary>
    public sealed class SkillDef
    {
        public readonly int Id;
        public readonly int BaseSkillId;          // status-family key, VFX lookup, "enhanced" test
        public readonly string DisplayName;       // view only
        public readonly SkillTargetSide TargetSide;
        public readonly SkillDelivery Delivery;
        public readonly float Range;              // 0 = caster AttackRange (resolved at use — differs per caster)
        public readonly float ProjectileSpeed;    // 0 = caster class speed → Skill_DefaultProjectileSpeed (at cast)
        public readonly float Radius;             // > 0 = area
        public readonly RadiusCenter RadiusCenter;
        public readonly float Cooldown;           // seconds
        public readonly SkillAutoRule AutoRule;
        public readonly float AutoParam;
        public readonly SkillEffectDef[] Effects; // None slots dropped, 0..2 entries, E1 → E2 order

        // hero-roster §4.1 — the skill's own movement (None = every pre-R2b skill → the cast path is unchanged).
        public readonly SkillMoveKind MoveKind;
        public readonly float MoveDistance;       // Vault only — distance away from the primary (sim units)
        public readonly float MoveSeconds;        // Leap / Vault flight time (seconds); Blink ignores it

        // hero-roster §10.2.1 — family tags (None = no tag).
        public readonly SkillTag Tag1;
        public readonly SkillTag Tag2;

        // Assembly-time precomputed flags (no per-tick scan).
        public readonly bool HasHeal;             // §8.2 common filter: never target a full-HP hero — true only when a Heal part has Scope = Target (S4)

        public bool IsEnhanced => Id != BaseSkillId;

        /// <summary>
        /// hero-roster §4.1 — flight ticks for Leap / Vault: StatusTicks.FromSeconds(MoveSeconds, dt) (≥ 1, the same S1
        /// conversion as an effect Duration). Resolved by SkillExecutor with the sim's dt at cast (the catalog has no dt).
        /// </summary>
        public int MoveTicks(float dt) => StatusTicks.FromSeconds(MoveSeconds, dt);

        public SkillDef(int id, int baseSkillId, string displayName, SkillTargetSide targetSide, SkillDelivery delivery,
            float range, float projectileSpeed, float radius, RadiusCenter radiusCenter, float cooldown,
            SkillAutoRule autoRule, float autoParam, SkillEffectDef[] effects,
            SkillMoveKind moveKind = SkillMoveKind.None, float moveDistance = 0f, float moveSeconds = 0f,
            SkillTag tag1 = SkillTag.None, SkillTag tag2 = SkillTag.None)
        {
            Tag1 = tag1;
            Tag2 = tag2;
            MoveKind = moveKind;
            MoveDistance = moveDistance;
            MoveSeconds = moveSeconds;
            Id = id;
            BaseSkillId = baseSkillId;
            DisplayName = displayName ?? string.Empty;
            TargetSide = targetSide;
            Delivery = delivery;
            Range = range;
            ProjectileSpeed = projectileSpeed;
            Radius = radius;
            RadiusCenter = radiusCenter;
            Cooldown = cooldown;
            AutoRule = autoRule;
            AutoParam = autoParam;
            Effects = effects ?? Array.Empty<SkillEffectDef>();

            for (int i = 0; i < Effects.Length; i++)
            {
                // hero-roster S4: only a Heal on the TARGET counts (a self-heal on an enemy-attack skill must not
                // filter out full-HP enemies).
                if (Effects[i].Type == SkillEffectType.Heal && Effects[i].Scope == EffectScope.Target) HasHeal = true;
            }
        }

        /// <summary>
        /// hero-roster §10.2.1 — true when the two skills have at least one non-None tag in common (None never
        /// matches None). A null <paramref name="other"/> shares nothing.
        /// </summary>
        public bool SharesTagWith(SkillDef other)
        {
            if (other == null) return false;
            return (Tag1 != SkillTag.None && (Tag1 == other.Tag1 || Tag1 == other.Tag2))
                || (Tag2 != SkillTag.None && (Tag2 == other.Tag1 || Tag2 == other.Tag2));
        }

        public override string ToString() => $"{DisplayName}#{Id}";
    }

    /// <summary>
    /// One effect part of a skill (skills spec §3.2). Value type, read-only.
    /// Power meaning per Type: Damage = Attack multiplier (CombatMath.ComputeSkillDamage), Heal / Shield /
    /// DoT = caster Attack × Power, StatMod uses Stat + Mul, Taunt uses only Duration.
    /// </summary>
    public readonly struct SkillEffectDef
    {
        public readonly SkillEffectType Type;
        public readonly EffectScope Scope;
        public readonly float Power;
        public readonly float Duration;     // seconds — converted to integer ticks at application (S1)
        public readonly StatKind Stat;      // StatMod only
        public readonly float Mul;          // StatMod multiplier
        public readonly float BonusHpBelow; // Damage only; <= 0 = no conditional power
        public readonly float BonusPower;

        public SkillEffectDef(SkillEffectType type, EffectScope scope, float power, float duration, StatKind stat,
            float mul, float bonusHpBelow = 0f, float bonusPower = 0f)
        {
            Type = type;
            Scope = scope;
            Power = power;
            Duration = duration;
            Stat = stat;
            Mul = mul;
            BonusHpBelow = bonusHpBelow;
            BonusPower = bonusPower;
        }

        /// <summary>
        /// Conditional power (design §5b, spec §3.2/§6.1): BonusPower when the target's HP ratio × 100 is
        /// STRICTLY below BonusHpBelow, else Power. Read right before the damage roll; draws no RNG, so it
        /// never shifts the roll order. Same percent formula as ConditionEvaluator (CurrentHp / MaxHp × 100).
        /// </summary>
        public float PowerAgainst(HeroCombatant target)
        {
            if (BonusHpBelow > 0f && target != null && target.Stats.MaxHp > 0f
                && target.CurrentHp / target.Stats.MaxHp * 100f < BonusHpBelow)
            {
                return BonusPower;
            }
            return Power;
        }
    }

    /// <summary>
    /// One of a hero's two skill slots (skills spec §4.1, S6). Def is fixed at assembly (null = empty
    /// slot); AutoEnabled is recomputed at assembly and after a TacticEdit slot change; CooldownRemaining is
    /// round-scoped runtime state (float countdown like the basic-attack cooldown).
    /// </summary>
    public sealed class SkillState
    {
        public readonly SkillSlotKind Kind;
        public SkillDef Def;                // null = no skill in this slot (assembly-time, immutable for the match)
        public bool AutoEnabled;            // Def != null && no tactic slot of this Kind's category (✅Q1, per slot)
        public float CooldownRemaining;     // seconds; 0 = ready

        public SkillState(SkillSlotKind kind) => Kind = kind;

        // Kind ↔ tactic action category (spec §8.3).
        public ActionCategory Category =>
            Kind == SkillSlotKind.Genetic ? ActionCategory.GeneticSkill : ActionCategory.ClassSkill;
    }
}
