namespace FantasyManager.Combat
{
    // Skill-domain enums (skills spec §3.1 / §4.1 / §9.1). Data-layer SkillData keeps these columns as
    // string (Data cannot reference Combat — ADR 2026-09-11); SkillCatalog parses them ONCE at assembly via
    // AiEnums.ParseEnum (typo → Warn + fallback) — never inside the sim tick. Grouped one-file-per-domain
    // (CLAUDE.md). SkillDataValidator (Data) mirrors these names for import-time checks — a test keeps the
    // two lists identical, so rename/append here AND there.

    public enum SkillTargetSide { None, Enemy, Ally, Self }      // Ally includes the caster

    public enum SkillDelivery { Instant, Projectile }

    public enum RadiusCenter { Target, Caster }                  // area centre: primary target / caster position

    // TargetBeyond / EnemyWithin appended last (hero-roster §4.2/§4.5 — movement skills).
    public enum SkillAutoRule
    {
        None, TargetInRange, AllyHpBelow, AllyRecentlyAttacked, HasTarget, EnemiesInRadius,
        TargetBeyond, EnemyWithin,
    }

    // hero-roster §4.1/§4.2 — a skill's own movement (a property of the skill, not an effect part, S1).
    // None = no movement (every pre-R2b skill). Leap = fly to the target (effects on landing), Blink = instant
    // teleport behind the target (effects at once), Vault = effects at once, then fly away from the target.
    public enum SkillMoveKind { None, Leap, Blink, Vault }

    public enum SkillEffectType { None, Damage, Heal, Shield, StatMod, DoT, Taunt, LifeSteal }  // LifeSteal appended last (hero-roster S5)

    public enum EffectScope { Target, Caster }                   // the skill's target set / the caster once

    public enum StatKind { None, MoveSpeed, AttackCooldown, Defense }

    // hero-roster §10.2.1 — skill family tags (leader effect M2). None = no tag (an empty table cell).
    public enum SkillTag { None, Strike, Shot, Fire, Dark, Poison, Heal, Protect, Buff, Debuff, Movement }

    // Which of the two fixed skill slots (spec §4.1, S6). Index order = priority (Genetic first).
    public enum SkillSlotKind { Genetic, Class }

    // View display unit for status events (spec §9.1). StatMod maps by (Stat, Mul > 1?) — see
    // SkillExecutor.StatusKindOf. DefenseDown is appended beyond the spec list: 202 약점 사격 lowers
    // Defense (Mul 0.7) and none of the spec's six kinds fits it (reported as a spec deviation, K1).
    public enum StatusKind { Shield, Taunt, Haste, Slow, DefenseUp, Poison, DefenseDown }
}
