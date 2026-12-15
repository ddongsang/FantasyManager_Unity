using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Skill cast + effect application + status ticking (skills spec §5–§7). Owned by one CombatSimulation
    /// (round lifetime) and driven only from its Tick: Cast from the hero loop, ApplyAt for instant skills
    /// and projectile arrivals (step ①), TickStatuses as step ①b. Every random draw goes through the
    /// sim's CombatRng passed by ref (Damage parts only — Heal/Shield/StatMod/DoT/Taunt never roll).
    /// Deaths go through the sim's shared kill helper (same writes/order as a basic-attack kill).
    /// Deck-leader hooks (deck-leader §7): damage scaling + GuardOath trigger at the Damage part and DoT hit, the
    /// received-heal factor at the Heal part, the GuardOath countdown in ①b — all through the sim, none draws RNG —
    /// and the SkillCastRefund roll in Cast (§7.4.1, the one leader draw — only for a team whose living leader has it).
    /// No per-tick allocation: the target buffer is sized once to the combatant count; status lists are
    /// compacted in place.
    /// </summary>
    internal sealed class SkillExecutor
    {
        private readonly CombatSimulation _sim;
        private readonly List<HeroCombatant> _processOrder;
        private readonly ISkillObserver _observer;   // null-conditional everywhere (server re-sim: null)
        private readonly CombatTuning _tuning;
        private readonly float _dt;
        private readonly int _dotIntervalTicks;
        private readonly HeroCombatant[] _targets;   // reused per ApplyAt (single-threaded, never re-entered)
        private bool _refundUsed;                    // deck-leader §7.4 — "ApplyAt-local" SkillKillRefund flag, reset at each ApplyAt

        internal SkillExecutor(CombatSimulation sim, List<HeroCombatant> processOrder, ISkillObserver observer,
            CombatTuning tuning, float tickInterval)
        {
            _sim = sim;
            _processOrder = processOrder;
            _observer = observer;
            _tuning = tuning;
            _dt = tickInterval;

            // Degenerate tuning (e.g. default(CombatTuning)) → the spec §2.3 interval rather than a DoT every tick.
            float interval = tuning.DotIntervalSeconds > 0f ? tuning.DotIntervalSeconds : CombatTuning.DefaultDotIntervalSeconds;
            _dotIntervalTicks = StatusTicks.FromSeconds(interval, tickInterval);

            _targets = new HeroCombatant[processOrder.Count > 0 ? processOrder.Count : 1];
        }

        // ── §7.1 Cast — the single site for auto and tactic-slot casts ───────────
        /// <summary>
        /// Common cast handling (§7.1): this slot's cooldown = Def.Cooldown (× the ForcedMarch factor, team-tactics
        /// §3.1; the other slot untouched), the
        /// skill uses this action (AttackCooldownRemaining = EffectiveAttackCooldown), the behavior target is
        /// re-drawn next canAct, OnSkillCast fires, then Instant → applied now (§6.3), Projectile → launched
        /// (§6.4, no roll at launch — S4). Self skills always target the caster and resolve instantly.
        /// </summary>
        public void Cast(HeroCombatant c, SkillState s, HeroCombatant intent, ref CombatRng rng)
        {
            SkillDef def = s.Def;
            HeroCombatant primary = def.TargetSide == SkillTargetSide.Self ? c : intent;

            s.CooldownRemaining = c.SkillCooldownOf(def); // × ForcedMarch factor when ≠ 1 (team-tactics §3.1)
            // deck-leader §7.4.1 — SkillCastRefund: one roll on the just-set cooldown, before OnSkillCast / ApplyAt /
            // launch. Draws only for a team whose living leader has the effect (no-op otherwise — bit-identical).
            _sim.LeaderOnCast(c, s, ref rng);
            c.AttackCooldownRemaining = c.EffectiveAttackCooldown;
            c.RedecideBehavior = true;
            // Move lock (combat-baseline §2) — set before OnSkillCast on BOTH branches below (Instant and
            // Projectile); the sim skips this tick's movement step and the next ones while it runs.
            // Skirmish ranged heroes use their own (shorter) lock (team-tactics §3.2).
            c.MoveLockRemaining = c.ResolveMoveLockSeconds(_tuning.ActionMoveLockSeconds);

            if (def.Delivery == SkillDelivery.Projectile && !ReferenceEquals(primary, c))
            {
                // Flight time fixed from the LAUNCH distance, same arithmetic as a basic-attack projectile.
                // Distance is a magnitude feeding the tick count, not a branch comparison (§7.4).
                float speed = ResolveProjectileSpeed(c, def);
                int flightTicks = CombatSimulation.ComputeFlightTicks(
                    SimVec2.Distance(c.Position, primary.Position), speed, _dt);
                _observer?.OnSkillCast(c, s.Kind, def, primary, flightTicks * _dt);
                _sim.LaunchSkillProjectile(c, primary, def, flightTicks);
                return;
            }

            _observer?.OnSkillCast(c, s.Kind, def, primary, 0f);

            // hero-roster §4.7 — movement skills (Instant only, validator §4.3). None → exactly the pre-R2b path.
            switch (def.MoveKind)
            {
                case SkillMoveKind.Blink:
                {
                    // ① destination from the primary's position NOW ② teleport ③ path re-search ④ event ⑤ effects
                    // (no range re-check after the move — the cast condition already passed).
                    SimVec2 from = c.Position;
                    SimVec2 to = _sim.SkillMoveDestination(c, def, primary);
                    c.Position = to;
                    _sim.MarkPathDirty(c);
                    _observer?.OnSkillMoved(c, def, SkillMoveKind.Blink, from, to, 0f);
                    ApplyAt(c, primary, def, detonation: false, ref rng);
                    return;
                }
                case SkillMoveKind.Vault:
                {
                    // ① effects on the primary ② destination ③ flight (no landing effect) ④ event.
                    ApplyAt(c, primary, def, detonation: false, ref rng);
                    SimVec2 from = c.Position;
                    SimVec2 to = _sim.SkillMoveDestination(c, def, primary);
                    c.StartAirborne(to, def.MoveTicks(_dt), null, primary);
                    _observer?.OnSkillMoved(c, def, SkillMoveKind.Vault, from, to, def.MoveSeconds);
                    return;
                }
                case SkillMoveKind.Leap:
                {
                    // ① destination ② flight, effects on LANDING (CombatSimulation.AirborneTurn → Land) ③ event.
                    SimVec2 from = c.Position;
                    SimVec2 to = _sim.SkillMoveDestination(c, def, primary);
                    c.StartAirborne(to, def.MoveTicks(_dt), def, primary);
                    _observer?.OnSkillMoved(c, def, SkillMoveKind.Leap, from, to, def.MoveSeconds);
                    return;
                }
                default:
                    ApplyAt(c, primary, def, detonation: false, ref rng);
                    return;
            }
        }

        /// <summary>
        /// hero-roster §4.7 step 6 — a Leap landing: OnSkillDetonated at the caster's (landing) position, then the
        /// skill's effects by the normal §6.2/§6.3 rules (a Caster-centred radius = the landing point; processing
        /// order; rolls included). Called by the sim on the landing tick, BEFORE the flight state is cleared.
        /// </summary>
        public void Land(HeroCombatant caster, HeroCombatant primary, SkillDef skill, ref CombatRng rng)
        {
            _observer?.OnSkillDetonated(caster, skill, caster.Position);
            ApplyAt(caster, primary, skill, detonation: false, ref rng);
        }

        // §2.1: skill speed → caster class speed → Skill_DefaultProjectileSpeed (→ spec default if bad tuning).
        private float ResolveProjectileSpeed(HeroCombatant c, SkillDef def)
        {
            if (def.ProjectileSpeed > 0f) return def.ProjectileSpeed;
            if (c.Stats.ProjectileSpeed > 0f) return c.Stats.ProjectileSpeed;
            if (_tuning.SkillDefaultProjectileSpeed > 0f) return _tuning.SkillDefaultProjectileSpeed;
            return CombatTuning.DefaultSkillProjectileSpeed;
        }

        // ── §6.2/§6.3/§6.4 Effect application ──────────────────────────────
        /// <summary>
        /// Applies a skill at its resolution moment — instantly at cast, or at a projectile's impact tick
        /// (<paramref name="detonation"/> = true). A detonation ALWAYS fires OnSkillDetonated first, centred
        /// on the primary target's current position (its death spot if it died in flight, ✅Q5). Targets are
        /// the LIVING heroes of the target set (§6.2) in processing order; each gets the Target-scope parts in
        /// E1 → E2 order (an evaded Damage skips that target's remaining parts; a dead target gets nothing
        /// more). Caster-scope parts then apply once — only if the caster is alive (it may have died while a
        /// projectile flew; the Target parts still land, like a basic attack).
        /// </summary>
        public void ApplyAt(HeroCombatant caster, HeroCombatant primary, SkillDef skill, bool detonation, ref CombatRng rng)
        {
            bool area = skill.Radius > 0f;
            SimVec2 center = area && skill.RadiusCenter == RadiusCenter.Caster ? caster.Position : primary.Position;
            if (detonation) _observer?.OnSkillDetonated(caster, skill, center);

            int n = CollectTargets(caster, primary, skill, area, center);
            _refundUsed = false; // deck-leader §7.4 — SkillKillRefund at most once per ApplyAt call
            float stolen = 0f;   // hero-roster §3.4 — HP actually removed by this cast's Damage parts (LifeSteal basis), per cast
            for (int i = 0; i < n; i++)
            {
                HeroCombatant t = _targets[i];
                _targets[i] = null; // don't pin references past the call
                ApplyEffects(caster, t, skill, EffectScope.Target, detonation, ref rng, ref stolen);
            }

            if (caster.IsAlive) ApplyEffects(caster, caster, skill, EffectScope.Caster, detonation, ref rng, ref stolen);
        }

        // §6.2 — single target: the primary (if alive). Area: every living hero of the radius side within
        // SqrDistance <= Radius² of the centre (boundary inclusive), in processing order. Radius side:
        // Enemy, or Self + radius → enemies (Self only means "centred on me"; the parts decide who is hit);
        // Ally → allies including the caster.
        private int CollectTargets(HeroCombatant caster, HeroCombatant primary, SkillDef skill, bool area, SimVec2 center)
        {
            if (!area)
            {
                if (primary == null || !primary.IsAlive) return 0;
                _targets[0] = primary;
                return 1;
            }

            bool allySide;
            switch (skill.TargetSide)
            {
                case SkillTargetSide.Enemy:
                case SkillTargetSide.Self:
                    allySide = false;
                    break;
                case SkillTargetSide.Ally:
                    allySide = true;
                    break;
                default:
                    return 0; // TargetSide None (bad data) — nobody
            }

            float sqrRadius = skill.Radius * skill.Radius;
            int n = 0;
            for (int i = 0; i < _processOrder.Count && n < _targets.Length; i++)
            {
                HeroCombatant h = _processOrder[i];
                if (!h.IsAlive || (h.TeamId == caster.TeamId) != allySide) continue;
                if (SimVec2.SqrDistance(center, h.Position) <= sqrRadius) _targets[n++] = h;
            }
            return n;
        }

        private void ApplyEffects(HeroCombatant caster, HeroCombatant t, SkillDef skill, EffectScope scope, bool detonation,
            ref CombatRng rng, ref float stolen)
        {
            SkillEffectDef[] fx = skill.Effects;
            for (int e = 0; e < fx.Length; e++)
            {
                if (fx[e].Scope != scope) continue;
                if (!ApplyEffect(caster, t, skill, in fx[e], detonation, ref rng, ref stolen)) return; // evaded → remaining parts skipped (design §3)
                if (!t.IsAlive) return;                                        // never apply parts to a dead target
            }
        }

        // One part on one target. false = the Damage roll was evaded. detonation = applied at a skill projectile's impact
        // (hero-roster §10.5.6 ProjectileDamageUp: the Damage part counts as a projectile hit only then).
        private bool ApplyEffect(HeroCombatant caster, HeroCombatant t, SkillDef skill, in SkillEffectDef ef, bool detonation,
            ref CombatRng rng, ref float stolen)
        {
            switch (ef.Type)
            {
                case SkillEffectType.Damage:
                {
                    // Conditional power from the target's HP right before the roll (no RNG), then the
                    // basic-attack roll order (§6.1). Target side = RollStats (Defense StatMod).
                    float power = ef.PowerAgainst(t);
                    AttackResult r = CombatMath.ComputeSkillDamage(caster.Stats, t.RollStats, power, ref rng);
                    if (!r.Evaded)
                    {
                        // Team-tactic + leader multiplier (team-tactics §4 site 2, deck-leader §7.2): after the roll,
                        // before ApplyDamage (given add, taken multiply); the final value goes to OnSkillHit too.
                        // No term → untouched (bit-identical).
                        // BonusDamage is observer-only (deck-leader §8.3.2).
                        r.Damage = _sim.ScaleDamage(caster, t, TacticDamageKind.Skill, r.Damage, detonation,
                            out r.BonusDamage);
                        float hpLost = ApplyDamageObserved(t, r.Damage, out float absorbed);
                        stolen += hpLost; // LifeSteal basis: evade never gets here (0); shield-absorbed and overkill excluded
                        _sim.ApplyHitStunIfLanded(t, caster, hpLost, absorbed); // combat-baseline §12.1 — caster's kind
                        _sim.AfterDamageApplied(t, hpLost);                     // deck-leader §7.6 GuardOath trigger
                    }

                    // Same target-side AI writes as a basic attack, evade included (decision E2).
                    t.LastAttackedBy = caster;
                    t.AttackedRecency = _tuning.ReactionTimeoutSeconds;

                    _observer?.OnSkillHit(caster, t, skill, in r);
                    if (!t.IsAlive) // alive → dead (targets are alive on entry); skill kill → SkillKillRefund (§7.4)
                    {
                        _sim.HandleKill(t, caster, TacticDamageKind.Skill, skill, ref _refundUsed);
                    }
                    return !r.Evaded;
                }

                case SkillEffectType.Heal:
                {
                    // deck-leader §7.5 — the target team's HealReceivedUp factor (exactly t.Heal(...) without it).
                    float amount = _sim.ApplySkillHeal(t, caster.Stats.Attack * ef.Power);
                    _observer?.OnHealed(caster, t, skill, amount);
                    return true;
                }

                case SkillEffectType.Shield:
                {
                    int ticks = StatusTicks.FromSeconds(ef.Duration, _dt);
                    t.ApplyShield(caster.Stats.Attack * ef.Power, ticks);
                    _observer?.OnStatusApplied(t, StatusKind.Shield, skill, ticks);
                    return true;
                }

                case SkillEffectType.StatMod:
                {
                    if (ef.Stat == StatKind.None) return true; // no stat to modify (bad data) — nothing applied
                    int ticks = StatusTicks.FromSeconds(ef.Duration, _dt);
                    t.ApplyStatMod(skill.BaseSkillId, ef.Stat, ef.Mul, ticks);
                    _observer?.OnStatusApplied(t, StatusKindOf(ef.Stat, ef.Mul), skill, ticks);
                    return true;
                }

                case SkillEffectType.DoT:
                {
                    // Damage per hit fixed now: caster Attack × Power, defense ignored, no roll (§5).
                    int ticks = StatusTicks.FromSeconds(ef.Duration, _dt);
                    t.ApplyDot(skill.BaseSkillId, caster.Stats.Attack * ef.Power, ticks, _dotIntervalTicks, caster);
                    _observer?.OnStatusApplied(t, StatusKind.Poison, skill, ticks);
                    return true;
                }

                case SkillEffectType.Taunt:
                {
                    // A hero can't taunt itself (would make it target itself) — only reachable with bad data.
                    if (ReferenceEquals(t, caster)) return true;
                    int ticks = StatusTicks.FromSeconds(ef.Duration, _dt);
                    t.ApplyTaunt(caster, ticks);
                    _observer?.OnStatusApplied(t, StatusKind.Taunt, skill, ticks);
                    return true;
                }

                case SkillEffectType.LifeSteal:
                {
                    // hero-roster §3.4/S10: Caster-scope, after the whole target loop. No RNG. Goes through the sim's
                    // received-heal path (deck-leader §7.5 HealReceivedUp; plain caster.Heal when no leader factor).
                    if (stolen > 0f && caster.IsAlive)
                    {
                        float healed = _sim.ApplySkillHeal(caster, (float)(stolen * ef.Power));
                        _observer?.OnHealed(caster, caster, skill, healed);
                    }
                    return true;
                }

                default:
                    return true; // None (already dropped at resolve)
            }
        }

        // ── §7.1 ①b Status tick ──────────────────────────────────────────
        /// <summary>
        /// Step ①b (after projectile impacts, before the hero loop): processing order, living heroes only.
        /// Per hero, statuses in list (application) order: DoT interval countdown → hit (Source credited,
        /// shield absorbs, OnDamageTaken, OnDotTick, shared kill helper) → every status' TicksRemaining
        /// countdown → expiry (OnStatusEnded, removed with order-preserving in-place compaction). Then the
        /// shield ends (expired or drained) and the taunt ends (expired or taunter dead).
        /// DoT hits do NOT touch LastAttackedBy / AttackedRecency (poison must not keep Protector reacting).
        /// No-op for a hero with no status (skill-less matches: nothing happens here, §7.2).
        /// </summary>
        public void TickStatuses()
        {
            for (int h = 0; h < _processOrder.Count; h++)
            {
                HeroCombatant c = _processOrder[h];
                if (!c.IsAlive) continue;

                // deck-leader §7.6 — GuardOath countdown for living heroes, from the tick AFTER the trigger (a trigger
                // in this tick's step ① must not lose a tick here); before this hero's DoT so a DoT-triggered oath
                // also starts counting next tick. 0 for every hero without a running oath → skipped.
                if (c.GuardOathTicks > 0 && c.GuardOathStartTick != _sim.TickCount) c.GuardOathTicks--;

                if (c.Statuses.Count > 0 && !TickStatusList(c)) continue; // died from a DoT hit — all cleared

                // Shield ends when its ticks run out OR it was drained to 0 by damage (MED-4).
                if (c.ShieldTicks > 0 && (c.ShieldHp <= 0f || --c.ShieldTicks == 0))
                {
                    c.ShieldTicks = 0;
                    c.ShieldHp = 0f; // expired → leftover absorption gone (§5)
                    _observer?.OnStatusEnded(c, StatusKind.Shield);
                }

                // Taunt ends on expiry OR as soon as the taunter is dead (MED-2) — the hero re-draws its
                // behavior target on its next beat (LOW-4).
                if (c.TauntTicks > 0 && (c.TauntedBy == null || !c.TauntedBy.IsAlive || --c.TauntTicks == 0))
                {
                    c.TauntTicks = 0;
                    c.TauntedBy = null;
                    c.RedecideBehavior = true;
                    _observer?.OnStatusEnded(c, StatusKind.Taunt);
                }
            }
        }

        // Damage application + the observer-only OnDamageTaken (actual HP lost / shield absorbed, MED-1).
        // ApplyDamage arithmetic is untouched; the shield read changes no state.
        private float ApplyDamageObserved(HeroCombatant t, float damage) => ApplyDamageObserved(t, damage, out _);

        // Same, also reporting the shield absorption (the skill Damage part's hit-stun test, combat-baseline §12.1).
        private float ApplyDamageObserved(HeroCombatant t, float damage, out float absorbed)
        {
            float shieldBefore = t.ShieldHp;
            float hpLost = t.ApplyDamage(damage);
            absorbed = shieldBefore - t.ShieldHp;
            _observer?.OnDamageTaken(t, hpLost, absorbed);
            return hpLost;
        }

        // false = the hero died from a DoT hit this tick (the kill helper already cleared every status).
        private bool TickStatusList(HeroCombatant c)
        {
            List<StatusEffect> list = c.Statuses;
            int count = list.Count;
            int write = 0;

            for (int read = 0; read < count; read++)
            {
                StatusEffect s = list[read];

                if (s.Type == SkillEffectType.DoT && --s.IntervalRemaining <= 0)
                {
                    // Per-hit value fixed at application; the team-tactic + leader multiplier (team-tactics §4 site 3 —
                    // no FocusFire bonus for DoT; deck-leader §7.2) is applied per hit, judged now. No term → untouched.
                    float damage = _sim.ScaleDamage(s.Source, c, TacticDamageKind.DoT, s.Value, false, out _); // DoT never a projectile (§10.5.6)
                    float hpLost = ApplyDamageObserved(c, damage);
                    _sim.AfterDamageApplied(c, hpLost); // deck-leader §7.6 GuardOath trigger
                    _observer?.OnDotTick(s.Source, c, damage);
                    if (!c.IsAlive)
                    {
                        _sim.HandleKill(c, s.Source, TacticDamageKind.DoT); // clears the list — stop touching it
                        return false;
                    }
                    s.IntervalRemaining = s.IntervalTicks;
                }

                if (--s.TicksRemaining <= 0)
                {
                    _observer?.OnStatusEnded(c, KindOf(in s));
                    continue; // dropped by the compaction
                }

                list[write++] = s;
            }

            if (write < count) list.RemoveRange(write, count - write);
            return true;
        }

        private static StatusKind KindOf(in StatusEffect s) =>
            s.Type == SkillEffectType.DoT ? StatusKind.Poison : StatusKindOf(s.Stat, s.Value);

        /// <summary>
        /// StatMod → view display kind (§9.1 "(Stat, Mul &gt; 1?)"), by gameplay meaning: MoveSpeed up = Haste /
        /// down = Slow; AttackCooldown DOWN (faster attacks) = Haste / up = Slow; Defense up = DefenseUp /
        /// down = DefenseDown.
        /// </summary>
        public static StatusKind StatusKindOf(StatKind stat, float mul)
        {
            switch (stat)
            {
                case StatKind.MoveSpeed: return mul > 1f ? StatusKind.Haste : StatusKind.Slow;
                case StatKind.AttackCooldown: return mul < 1f ? StatusKind.Haste : StatusKind.Slow;
                case StatKind.Defense: return mul > 1f ? StatusKind.DefenseUp : StatusKind.DefenseDown;
                default: return StatusKind.Haste; // unreachable — StatMod without a stat is never applied
            }
        }
    }
}
