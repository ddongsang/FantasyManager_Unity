using System;
using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Runtime combat entity for the duration of one round (combat-sim-core
    /// spec §4). Deliberately decoupled from HeroInfo (persistent data) — the
    /// sim only ever holds the assembled CombatStats, never the source
    /// HeroInfo. CurrentHp starts at Stats.MaxHp at assembly time; carrying HP
    /// across rounds is match-flow's (5단계) responsibility — this type just
    /// plays out a round with whatever CurrentHp it's handed.
    ///
    /// Skills (skills spec §4): two fixed skill slots + status state. Status application rules live in
    /// Skills/StatusEffect.cs (partial). A hero with both slots empty and no status behaves bit-identically
    /// to the pre-skill sim (§7.2): every skill-aware member below falls through to the old arithmetic.
    /// </summary>
    public partial class HeroCombatant
    {
        // Identity — set at assembly, read-only for the lifetime of the sim.
        public string HeroId;
        public int TeamId; // 0 / 1

        /// <summary>
        /// Order of appearance inside its own team in the sim's input combatants list (0-based). Written by the
        /// CombatSimulation ctor (combat-sim-core §6.8 rule 1) — every round rewrites the same value from the same
        /// list. -1 before any sim. Equal-speed processing order and target tie-breaks use it instead of HeroId.
        /// </summary>
        public int TeamSlot = -1;

        public string ClassId; // three-tier AI targeting (HighestThreat class match) + view coloring
        public string DisplayName;
        public int CharacterId; // view only — never read by the sim (hero-visuals §2/§5.1: model catalog lookup)
        public CombatStats Stats;

        /// <summary>
        /// hero-roster §10.4 — the hero's expressed personality id (assembly, match-scoped): player / enemy deck =
        /// HeroInfo.Genetic.ExpressedPersonality, mirror = CharacterData.InitialPersonalityId. 0 = unknown (never matches).
        /// Read by SamePersonalityHaste (§10.5.8); R5 personality effects use it too.
        /// </summary>
        public int PersonalityId;

        /// <summary>
        /// hero-roster §12.3 — the hero's personality profile from the per-match PersonalityCatalog (assembly, match-scoped):
        /// stat multipliers (already in Stats) + the per-tactic m read at the tactic sites. null = no catalog / unknown
        /// personality → every tactic m is 1 → bit-identical to the pre-personality sim.
        /// </summary>
        public PersonalityProfile Personality;

        // ── AI assembly data (combat-ai spec §3.1) — set at assembly, immutable
        //    across rounds. TacticSlots is SlotIndex-ascending (may be empty).
        //    Replacing it (TacticEdit) must be followed by RecomputeSkillAuto (skills §8.3).
        public TacticSlot[] TacticSlots;
        public HeroRoleAssignment Role;

        // ── Skill slots (skills §4.1, S6) — always length 2, index = priority (Genetic first).
        //    Created here so every construction path (factory, tests' object initializers) has them;
        //    an empty slot has Def == null. Defs are set at assembly and immutable for the match.
        public const int GeneticSkillIndex = 0;
        public const int ClassSkillIndex = 1;
        public readonly SkillState[] Skills =
        {
            new SkillState(SkillSlotKind.Genetic),
            new SkillState(SkillSlotKind.Class),
        };

        // Runtime state — mutated by CombatSimulation each tick.
        public float CurrentHp;
        public SimVec2 Position;
        public float AttackCooldownRemaining;

        // ── AI runtime state (combat-ai spec §3.1) — countdown timers, never an
        //    absolute clock (improvement I4). Reference fields are direct POCO
        //    references; "still alive?" is checked at the use site via IsAlive.
        public HeroCombatant CurrentTarget;         // committed decision target (spec I1); invalid once it dies
        public bool RedecideBehavior = true;        // next canAct tick re-draws the behavior target (spec I1)
        public HeroCombatant ReactionLockedTarget;  // Reaction lock (§8.3): held until this target dies or round reset (combat-baseline §5)
        public HeroCombatant LastAttackedBy;       // last attacker (set even on evade — decision E2)
        public float AttackedRecency;               // seconds left of "recently attacked"; > 0 = recent
        public HeroCombatant LastKilledBy;          // killer (kept after death — Avenger)
        public float KilledRecency;                 // seconds left of "recently killed"; decays even while dead (§11.2)
        public int FlankSide;                       // Flank detour side (§10.3): 0 = undecided, +1 = right, -1 = left; latched per round

        // ── Movement state (combat-baseline §2/§3) — round-scoped (ResetRoundAiState).
        public float MoveLockRemaining;             // seconds; > 0 skips this tick's whole movement step (set by attack/cast)
        public bool IsBackpedaling;                 // VIEW-ONLY: true only on a tick the Retreat back-off branch moved; never read by the sim

        // ── Path state (map-terrain §3.5) — bound by the CombatSimulation ctor when the round's map has obstacles
        //    (one allocation per hero per map, never in the tick); its round-scoped state resets in ResetRoundAiState.
        //    Null / unused on an open map (no map or 0 obstacles) → every path branch is skipped.
        public PathFollower Path;

        // ── Waypoint route (map-terrain §4.1). PendingWaypoints is filled by the controller/assembler BEFORE the round's
        //    sim ctor (already WaypointRules-normalized); the ctor moves it into the round's route and clears it
        //    (BeginRoundRoute), so an unfilled next round has no route (✅design Q2). Fixed two slots — no allocation.
        //    RouteActive / RouteIndex / RouteCount / RoutePoint are read-only for views (§7.4, polled per frame).
        public RoutePoints PendingWaypoints;
        private RoutePoints _route;

        /// <summary>§4.2 — walking the route this round (priority over role / skill-approach movement).</summary>
        public bool RouteActive { get; private set; }

        /// <summary>§4.1 — the waypoint currently headed for (0 = ①). Remaining = RoutePoint(RouteIndex..RouteCount-1).</summary>
        public int RouteIndex { get; private set; }

        /// <summary>Points in this round's route (0 after CancelRoute).</summary>
        public int RouteCount => _route.Count;

        public SimVec2 RoutePoint(int index) => _route[index];

        /// <summary>§4.1 — round start, right after ResetRoundAiState: Pending → route, Pending cleared.</summary>
        public void BeginRoundRoute()
        {
            _route = PendingWaypoints;
            RouteActive = _route.Count > 0;
            RouteIndex = 0;
            PendingWaypoints.Clear();
        }

        /// <summary>§4.2 — arrived at the current point: next one, or route finished (normal AI from the next tick).</summary>
        internal void AdvanceRoute()
        {
            RouteIndex++;
            if (RouteIndex >= _route.Count) RouteActive = false;
        }

        /// <summary>
        /// §4.2 (✅QB) — a forced action (Preserve retreat start) ends the route; the remaining points are dropped and the
        /// route never resumes this round.
        /// </summary>
        public void CancelRoute()
        {
            RouteActive = false;
            RouteIndex = 0;
            _route.Clear();
        }

        // ── Hit stun (combat-baseline §12.1) — set only by CombatSimulation.ApplyHitStun.
        public float HitStunRemaining;              // seconds; > 0 skips the whole movement step (OR'd with MoveLockRemaining). Round-scoped
        public int HitStunSerial;                   // VIEW-ONLY: +1 every time a stun starts/restarts; never reset (view compares it)
        public float HitStunDuration;               // VIEW-ONLY: length of the last (re)started stun; never reset

        // ── Team tactics (team-tactics §3.0). Round-scoped values are recomputed by every CombatSimulation ctor
        //    (ResetTacticRoundState + TeamTacticRules.ApplyMoveSlot / BurstPhase); a neutral value (1, or < 0 for the two "use the tuning default"
        //    fields) leaves the pre-tactics arithmetic untouched → TeamTactics.None stays bit-identical.
        public float TacticMoveMul = 1f;            // 기동 slot fixed move-speed factor (ForcedMarch ratio / Phalanx), after StatMods
        public float TacticAttackCdMul = 1f;        // 기동 slot fixed attack-interval factor (Skirmish, ranged only)
        public float TacticSkillCdMul = 1f;         // ForcedMarch skill-cooldown factor (cast + round-start cooldown, §3.1)
        public float TacticPhaseMoveMul = 1f;       // OpeningBurst phase factor, refreshed at each tick start (§3.5)
        public float TacticPhaseAttackCdMul = 1f;   // OpeningBurst phase factor
        // hero-roster §12.1.4: every factor above/below is written already personality-scaled (ApplyMoveSlot / burst phase).
        public float TacticMoveLockSeconds = -1f;   // post-attack/cast move lock; < 0 = Tuning.ActionMoveLockSeconds (Skirmish: 0.4)
        public float TacticBackpedalMul = -1f;      // Retreat back-off speed factor; < 0 = Tuning.BackpedalSpeedMul (Skirmish: 0.9)
        public float RetreatRemaining;              // Preserve (§5): seconds of retreat left; > 0 = retreating (untargetable by enemies)
        public bool RetreatUsed;                    // Preserve: this round's one retreat is spent
        public bool RetreatReturned;                // Preserve (§5.1): came back from this round's retreat → takes +ReturnTaken (view reads it, §9.2)
        public bool IsTacticLeader;                 // FocusFire leader — MATCH-scoped, set by MatchAssembler (view reads it, §9)

        // ── Deck leader (deck-leader §7.1). LeaderTrait = this hero's effect IF it leads (match-scoped, resolved once at
        //    assembly for EVERY hero — anyone may become the leader in a 30 s window; null = none → no leader branch runs).
        //    The rest is round-scoped (ResetRoundAiState) and stays neutral (1 / false / 0) on a team whose leader has
        //    no such effect → the pre-leader arithmetic is untouched (bit-identical, §7.0).
        public LeaderTraitDef LeaderTrait;
        public float LeaderMoveMul = 1f;            // OpeningRush move factor, refreshed at each tick start (§7.3)
        // hero-roster §10.4 — refreshed at each tick start (CombatSimulation.RefreshLeaderTickState), 1 = neutral.
        public float LeaderAttackCdMul = 1f;        // BloodScent / SamePersonalityHaste — own team's leader (one effect per team)
        public float LeaderEnemyMoveMul = 1f;       // SlowEnemyRanged — the OPPOSING team's leader (separate from LeaderMoveMul)
        public bool GuardOathUsed;                 // GuardOath: this round's one trigger is spent (§7.6)
        public int GuardOathTicks;                  // GuardOath: ticks left of the taken-damage reduction (> 0 = on)
        public int GuardOathStartTick = -1;         // sim tick count of the trigger — the ①b countdown skips that tick (§7.6 "from the next tick")

        // ── Skill flight (hero-roster §4.7) — Leap / Vault. Round-scoped: cleared on landing, on death
        //    (ClearStatusesOnDeath) and at round start (ResetRoundAiState). All zero/null for every hero that never
        //    casts a movement skill → IsTargetable equals the pre-R2b predicate.
        public int AirborneTicksLeft;               // > 0 = in flight
        public int AirborneTicksTotal;
        public SimVec2 AirborneFrom;
        public SimVec2 AirborneTo;                  // destination (already clamped + free cell)
        public SkillDef AirborneLandSkill;          // Leap = the skill applied on landing; Vault = null
        public HeroCombatant AirbornePrimary;       // the cast's primary (landing ApplyAt / view)

        public bool IsAirborne => AirborneTicksLeft > 0;

        /// <summary>VIEW-ONLY: (Total − Left) / Total while in flight, else 0. Never read by the sim.</summary>
        public float AirborneProgress =>
            AirborneTicksLeft > 0 && AirborneTicksTotal > 0
                ? (float)(AirborneTicksTotal - AirborneTicksLeft) / AirborneTicksTotal
                : 0f;

        /// <summary>§4.7 flight start: Total = Left = ticks (≥ 1), From = the current position.</summary>
        public void StartAirborne(SimVec2 to, int ticks, SkillDef landSkill, HeroCombatant primary)
        {
            int n = ticks >= 1 ? ticks : 1;
            AirborneTicksTotal = n;
            AirborneTicksLeft = n;
            AirborneFrom = Position;
            AirborneTo = to;
            AirborneLandSkill = landSkill;
            AirbornePrimary = primary;
        }

        /// <summary>§4.7/§4.8 — flight state back to none (landing, death, round reset). No event.</summary>
        public void ClearAirborne()
        {
            AirborneTicksLeft = 0;
            AirborneTicksTotal = 0;
            AirborneFrom = default;
            AirborneTo = default;
            AirborneLandSkill = null;
            AirbornePrimary = null;
        }

        /// <summary>
        /// Enemy-side pick predicate (team-tactics §5.2, hero-roster §4.7): alive, not retreating and not in a skill
        /// flight. Every enemy-target selection uses this instead of IsAlive; ally-side picks (heal / shield) keep
        /// IsAlive. Equals IsAlive when no Preserve and no movement skill.
        /// </summary>
        public bool IsTargetable => IsAlive && RetreatRemaining <= 0f && !IsAirborne;

        /// <summary>Move lock after an attack/cast (combat-baseline §2) — the Skirmish override or the tuning value.</summary>
        public float ResolveMoveLockSeconds(float tuningDefault) =>
            TacticMoveLockSeconds >= 0f ? TacticMoveLockSeconds : tuningDefault;

        /// <summary>Retreat-role back-off speed factor (combat-baseline §3) — the Skirmish override or the tuning value.</summary>
        public float ResolveBackpedalMul(float tuningDefault) =>
            TacticBackpedalMul >= 0f ? TacticBackpedalMul : tuningDefault;

        /// <summary>Round-scoped tactic multipliers back to neutral (called before the round's tactics are applied).</summary>
        public void ResetTacticRoundState()
        {
            TacticMoveMul = 1f;
            TacticAttackCdMul = 1f;
            TacticSkillCdMul = 1f;
            TacticPhaseMoveMul = 1f;
            TacticPhaseAttackCdMul = 1f;
            TacticMoveLockSeconds = -1f;
            TacticBackpedalMul = -1f;
        }

        // ── Skill runtime state (skills §4.1) — round-scoped (ResetRoundSkillState).
        public HeroCombatant SkillApproachTarget;   // ally-skill approach target (§8.4); re-decided every tick (debug/view only)
        private const int StatusInitialCapacity = 8;
        public readonly List<StatusEffect> Statuses = new List<StatusEffect>(StatusInitialCapacity); // no cap (✅Q6); application order
        public float ShieldHp;                      // remaining absorption (0 = none) — "only one" rule, dedicated field
        public int ShieldTicks;                     // ticks left
        public HeroCombatant TauntedBy;             // valid while TauntTicks > 0 && TauntedBy.IsAlive (checked at use)
        public int TauntTicks;

        public bool IsAlive => CurrentHp > 0f;

        public bool HasAnySkill => Skills[GeneticSkillIndex].Def != null || Skills[ClassSkillIndex].Def != null;

        // A retreating taunter pauses the taunt (team-tactics §5.2) — it resumes if the taunter returns in time.
        public bool IsTaunted => TauntTicks > 0 && TauntedBy != null && TauntedBy.IsTargetable;

        /// <summary>
        /// Shield first (skills §4.2): absorbed = min(ShieldHp, damage), the rest comes off HP. Returns the
        /// ACTUAL HP lost (view numbers; existing callers ignore it). With no shield the HP arithmetic is
        /// exactly the pre-skill <c>CurrentHp = Math.Max(0f, CurrentHp - damage)</c> (bit-identical, §7.2).
        /// </summary>
        public float ApplyDamage(float damage)
        {
            if (ShieldHp > 0f)
            {
                float absorbed = Math.Min(ShieldHp, damage);
                ShieldHp -= absorbed;
                damage -= absorbed;
            }

            float before = CurrentHp;
            CurrentHp = Math.Max(0f, CurrentHp - damage);
            return before - CurrentHp;
        }

        /// <summary>Heal capped at MaxHp (skills §4.2). Returns the actual HP restored (0 possible).</summary>
        public float Heal(float amount)
        {
            float before = CurrentHp;
            CurrentHp = Math.Min(Stats.MaxHp, CurrentHp + amount);
            return CurrentHp - before;
        }

        // ── Effective stats (skills §4.3). StatMod multipliers of the same kind multiply in application
        //    order; with no active StatMod the base Stats value is returned UNTOUCHED (no multiply → the
        //    skill-less path stays bit-identical). Read at set time only — never retroactive.
        //    Team-tactic factors (team-tactics §3.0) multiply AFTER the StatMods, each skipped when it is 1.
        public float EffectiveMoveSpeed
        {
            get
            {
                float v = ApplyStatMods(StatKind.MoveSpeed, Stats.MoveSpeed);
                if (TacticMoveMul != 1f) v *= TacticMoveMul;
                if (TacticPhaseMoveMul != 1f) v *= TacticPhaseMoveMul;
                if (LeaderMoveMul != 1f) v *= LeaderMoveMul; // deck-leader §7.1 — after the tactic factors
                if (LeaderEnemyMoveMul != 1f) v *= LeaderEnemyMoveMul; // hero-roster §10.4 — SlowEnemyRanged
                return v;
            }
        }

        public float EffectiveAttackCooldown
        {
            get
            {
                float v = ApplyStatMods(StatKind.AttackCooldown, Stats.AttackCooldown);
                if (TacticAttackCdMul != 1f) v *= TacticAttackCdMul;
                if (TacticPhaseAttackCdMul != 1f) v *= TacticPhaseAttackCdMul;
                if (LeaderAttackCdMul != 1f) v *= LeaderAttackCdMul; // hero-roster §10.4 — BloodScent / SamePersonalityHaste
                return v;
            }
        }

        /// <summary>A skill slot's cooldown at cast (team-tactics §3.1): Def.Cooldown, × the ForcedMarch factor when ≠ 1.</summary>
        public float SkillCooldownOf(SkillDef def) =>
            TacticSkillCdMul != 1f ? def.Cooldown * TacticSkillCdMul : def.Cooldown;

        /// <summary>
        /// Target-side stats for a damage roll (skills §4.3): Defense multiplied when a Defense StatMod is
        /// active (a struct copy — no allocation), otherwise Stats itself. The attacker side always passes
        /// Stats (no attack buffs in v1).
        /// </summary>
        public CombatStats RollStats
        {
            get
            {
                if (!HasStatMod(StatKind.Defense)) return Stats;
                CombatStats s = Stats;
                return new CombatStats(s.MaxHp, s.Attack, ApplyStatMods(StatKind.Defense, s.Defense), s.MoveSpeed,
                    s.AttackRange, s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown, s.ProjectileSpeed);
            }
        }

        // Decrements all countdown timers by dt (floor 0). Called every
        // tick for EVERY combatant BEFORE the IsAlive gate (spec §11.2) so a
        // dead teammate's KilledRecency still expires (improvement I6).
        // Skill cooldowns tick here too, per slot and independently (skills §4.2); status effects do NOT
        // (they can deal DoT damage — CombatSimulation step ①b).
        public void TickTimers(float dt)
        {
            AttackCooldownRemaining = Math.Max(0f, AttackCooldownRemaining - dt);
            AttackedRecency = Math.Max(0f, AttackedRecency - dt);
            KilledRecency = Math.Max(0f, KilledRecency - dt);
            MoveLockRemaining = Math.Max(0f, MoveLockRemaining - dt);

            SkillState[] skills = Skills;
            for (int i = 0; i < skills.Length; i++)
            {
                skills[i].CooldownRemaining = Math.Max(0f, skills[i].CooldownRemaining - dt);
            }
        }

        // Hit stun counts down AFTER this hero's movement step (combat-baseline §12.1), not in TickTimers: a stun
        // set earlier in the tick (projectile arrival in step ①, or an attacker processed before this hero) must
        // block this tick's movement too, so a stun of d seconds always blocks round-up(d / dt) movement steps
        // (0.25 → 8, 0.1 → 3 at 30 Hz) regardless of processing order. In TickTimers it lost one tick (review 2026-11-10).
        public void TickHitStun(float dt)
        {
            HitStunRemaining = Math.Max(0f, HitStunRemaining - dt);
        }

        // Resets ONLY the AI runtime state at round start (spec §11.4, decision
        // D). HP / Position / Stats / Role / TacticSlots / identity carry over
        // (match-flow contract). Because recency is a countdown (improvement I4)
        // this reset is hygiene ("clean start"), not correctness-critical.
        public void ResetRoundAiState()
        {
            CurrentTarget = null;
            RedecideBehavior = true;
            ReactionLockedTarget = null;
            LastAttackedBy = null;
            AttackedRecency = 0f;
            LastKilledBy = null;
            KilledRecency = 0f;
            FlankSide = 0;                  // re-resolved from this round's positions (§10.3)
            AttackCooldownRemaining = 0f;   // everyone can act on round-start tick
            MoveLockRemaining = 0f;         // combat-baseline §2
            IsBackpedaling = false;         // combat-baseline §3
            HitStunRemaining = 0f;          // combat-baseline §12.1 — Serial/Duration are view comparison values, kept
            RetreatRemaining = 0f;          // team-tactics §5.1 — one Preserve retreat per hero per round
            RetreatUsed = false;
            RetreatReturned = false;        // the return cost never carries into the next round
            LeaderMoveMul = 1f;             // deck-leader §7.1 — round-scoped leader state
            LeaderAttackCdMul = 1f;         // hero-roster §10.4
            LeaderEnemyMoveMul = 1f;
            GuardOathUsed = false;
            GuardOathTicks = 0;
            GuardOathStartTick = -1;
            // hero-roster §4.8 (2026-12-11) — a flight never carries into the next round: finish the move at the
            // destination (already a free in-arena point; Position carries over between rounds), no landing effect.
            if (IsAirborne) Position = AirborneTo;
            ClearAirborne();
            Path?.ResetRound();             // map-terrain §3.5 ② — the round's first path move searches afresh
        }

        /// <summary>
        /// Round start (skills §4.2, called by the CombatSimulation ctor after ResetRoundAiState): each slot's
        /// cooldown = Def.Cooldown × initialRatio (0 for an empty slot), all statuses / shield / taunt cleared,
        /// no approach target. Skill Defs and AutoEnabled carry over (assembly data).
        /// </summary>
        public void ResetRoundSkillState(float initialRatio)
        {
            SkillState[] skills = Skills;
            for (int i = 0; i < skills.Length; i++)
            {
                SkillState s = skills[i];
                s.CooldownRemaining = s.Def != null ? s.Def.Cooldown * initialRatio : 0f;
            }

            Statuses.Clear();
            ShieldHp = 0f;
            ShieldTicks = 0;
            TauntedBy = null;
            TauntTicks = 0;
            SkillApproachTarget = null;
        }

        /// <summary>
        /// Per-slot auto-use flag (skills §8.3, ✅Q1): a slot auto-casts unless the tactic slots contain an
        /// action of its category — Enabled or not (a disabled skill slot still means "the manager controls
        /// this skill"). Call after assembly and after every TacticSlots replacement (TacticEdit). Silent —
        /// the "skill slot with no skill equipped" Info is emitted once at assembly by CombatantFactory.
        /// </summary>
        public void RecomputeSkillAuto()
        {
            SkillState[] skills = Skills;
            for (int i = 0; i < skills.Length; i++)
            {
                SkillState s = skills[i];
                s.AutoEnabled = s.Def != null && !HasTacticSlotOf(s.Category);
            }
        }

        public bool HasTacticSlotOf(ActionCategory category)
        {
            TacticSlot[] slots = TacticSlots;
            if (slots == null) return false;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].ActionCategory == category) return true;
            }
            return false;
        }

        /// <summary>
        /// Alive → dead transition (skills §4.2, shared death helper): statuses, shield and taunt cleared.
        /// No observer event — the view turns status visuals off in its death handling (§9.2).
        /// </summary>
        public void ClearStatusesOnDeath()
        {
            Statuses.Clear();
            ShieldHp = 0f;
            ShieldTicks = 0;
            TauntedBy = null;
            TauntTicks = 0;
            SkillApproachTarget = null;
            RetreatRemaining = 0f; // team-tactics §5.1 — a corpse is not "retreating" (view icon, review 2026-11-13)
            GuardOathTicks = 0;    // deck-leader §7.6 — the reduction ends with its hero
            ClearAirborne();       // hero-roster §4.8 — falls where it is (interpolated spot), no landing effect
        }
    }
}
