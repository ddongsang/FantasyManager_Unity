using System;
using System.Collections.Generic;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Fixed-dt tick loop for a single round (combat-sim-core §6 + combat-ai
    /// §11). Pure C#, headless — no Scene dependency. The v1 nearest-target
    /// placeholder is replaced by the three-tier AI (tactic slots + role +
    /// engagement distance) via ICombatContext, which this type implements. Owns a
    /// value-copy CombatRng stream (the ONLY new AI draw is BehaviorEvaluator's
    /// WeightedPick) and mutates the combatant list directly (shared-reference
    /// communication, spec §15.3). Ranged attacks are sim projectiles
    /// (combat-projectile §3): rolled at launch, damage applied at an integer
    /// impact tick — round-scoped, discarded with the instance at round end.
    /// Skills (skills spec §7): status tick ①b, a per-hero skill decision over the two slots (genetic
    /// first), Cast, ally-skill approach movement and skill projectiles — all skipped/no-op for a hero with
    /// no skill and no status, so a skill-less match stays bit-identical (§7.2).
    /// Team tactics (team-tactics spec §3–§5): round-start multipliers, OpeningBurst phases, Preserve retreat,
    /// enemy-pick exclusion of retreating heroes and one damage multiplier at the three damage sites — all
    /// inert for TeamTactics.None (bit-identical), and none of it draws RNG.
    /// Deck leader (deck-leader spec §7): the round's LeaderSide per team, leader terms in the SAME damage multiplier at
    /// the three damage sites, the OpeningRush move factor at tick start, the kill hook (KillHeal / SkillKillRefund),
    /// the cast hook (SkillCastRefund), the received-heal factor and GuardOath — every branch skipped for a team with no
    /// leader effect (no leader, null trait, the legacy ctors). The only leader RNG draw is SkillCastRefund's one roll
    /// per cast by a team whose living leader has it (§7.4.1); every other team / path draws nothing extra.
    /// R3 leader effects (hero-roster §10.4/§10.5): ctor steps 8–11 (mark, amplified burst, tick-0 factors, shared
    /// cooldown), the tick-start refresh (BloodScent / SamePersonalityHaste / SlowEnemyRanged), projectile / mark terms in
    /// the damage multiplier, the amplified Preserve threshold, the dead-side hook (mark re-pick, SacrificeHeal), the cast
    /// hook (SharedSkillCooldownDown) and HealShare — none draws RNG, every branch gated off without the effect.
    /// Personality (hero-roster §12.3): HeroCombatant.Personality's m scales the tactic factors at the existing sites
    /// (round start, burst-phase refresh, Preserve threshold, damage terms) — no RNG, no new state; no profile / m = 1
    /// keeps every original expression (bit-identical).
    /// </summary>
    public class CombatSimulation : ICombatContext
    {
        // Processing order = Speed descending; equal speed → cross-team: the _tieFirstTeam team first, same team:
        // TeamSlot ascending (combat-sim-core §6.8 rule 3 — HeroId is NOT used). Immutable per round, sorted once at
        // construction. Base MoveSpeed, never the effective one (a haste must not reshuffle the order — skills §4.3).
        private readonly List<HeroCombatant> _processOrder;

        // §6.8 rule 2 — the team that goes first on equal-speed cross-team pairs and wins cross-team target ties.
        // Fixed for the whole round (MatchController: CombatRng.TieFirstTeam(matchSeed, roundIndex)).
        private readonly int _tieFirstTeam;
        private CombatRng _rng;
        private readonly float _tickInterval;
        private readonly float _roundLength;
        private readonly ISimObserver _observer; // side-channel only, never mutates sim state
        private readonly ISkillObserver _skillObserver; // = observer as ISkillObserver, cast once (skills §9.1, S3)
        private readonly SkillExecutor _skills;  // skill cast / effects / status tick (round lifetime)

        // Assembly-resolved AI inputs (combat-ai §6.3/§13, improvement I5) —
        // no per-tick data lookup. HoldMul = engagement-distance factor (game path: CombatTuning.EngageHoldMul for
        // both teams, team-tactics §6; per-team values remain a test seam).
        private readonly float _team0HoldMul;
        private readonly float _team1HoldMul;
        private readonly CombatTuning _tuning;

        // Team tactics (team-tactics §3–§5) — assembly data + this round's resolved sides (FocusFire leader checked
        // alive at round start, §7.3). All flags false for TeamTactics.None → every tactic branch is skipped.
        private readonly TeamTactics _team0Tactics;
        private readonly TeamTactics _team1Tactics;
        private readonly TeamTacticTuning _tacticTuning;
        private readonly TacticSide _side0;
        private readonly TacticSide _side1;
        private readonly bool _anyTacticDamage;   // any side (tactic OR leader effect) adds a damage term → DamageMul consulted
        private readonly bool _anyBurst;          // OpeningBurst phase refresh at tick start
        private readonly bool _preserve0;         // Preserve retreat rules active per team
        private readonly bool _preserve1;

        // Deck leader (deck-leader §7.1/§7.7) — the round's leader per team (alive at round start, else empty) and the
        // per-effect gates. All false / empty without a leader effect → every leader branch is skipped (§7.0).
        private readonly ILeaderObserver _leaderObserver; // = observer as ILeaderObserver, cast once (§8.6)
        private readonly LeaderSide _lead0;
        private readonly LeaderSide _lead1;
        private readonly bool _anyRush;           // OpeningRush move factor refresh at tick start (§7.3)
        private readonly bool _anyGuardOath;      // GuardOath trigger check after damage (§7.6)
        private readonly bool _anyKillHook;       // KillHeal / SkillKillRefund after a kill (§7.4)
        private readonly bool _anyCastRefund;     // SkillCastRefund roll at a skill cast (§7.4.1 — the ONLY leader RNG draw)

        // hero-roster §10.4 — R3 leader effects (none draws RNG). Gates false → every new branch skipped (bit-identical).
        private readonly bool _anyAmplify;        // OpTacticAmplify: amplified OpeningBurst phase / Preserve threshold
        private readonly bool _anyMark;           // MarkHighestHp: mark pick + re-pick on the mark's death
        private readonly bool _anyBloodScent;     // BloodScent: tick-start attack-interval factor
        private readonly bool _anySamePersonality; // SamePersonalityHaste: tick-start attack-interval factor
        private readonly bool _anySlowRanged;     // SlowEnemyRanged: tick-start enemy move factor
        private readonly bool _anySharedCd;       // SharedSkillCooldownDown: genetic-slot cooldown at cast + round start
        private readonly bool _anyHealShare;      // HealShare: share at the end of ApplySkillHeal
        private readonly bool _anySacrifice;      // SacrificeHeal: heal on an ally's death
        private readonly bool _anyLeaderTick;     // any of BloodScent / SamePersonalityHaste / SlowEnemyRanged
        private HeroCombatant _mark0;             // MarkHighestHp — team 0 leader's mark (a team-1 hero), round-scoped
        private HeroCombatant _mark1;             // team 1 leader's mark (a team-0 hero)
        private int _sacrificeCount0;             // SacrificeHeal — this round's triggers per team
        private int _sacrificeCount1;

        private float _tickStartElapsed;         // Elapsed before this tick's advance — OpeningRush judgement (§7.2/§7.3)

        // Arena half extents (combat-baseline §4), resolved once from the tuning. A non-positive value
        // (degenerate tuning, e.g. default(CombatTuning)) falls back to the spec default rather than
        // collapsing every hero onto the origin — the bounds are always on.
        private readonly float _arenaHalfX;
        private readonly float _arenaHalfY;

        // hero-roster §4.4/§4.11 — movement-skill offsets, resolved once with the same defensive fallback as the arena
        // (a non-positive / NaN value → the CombatTuning default).
        private readonly float _leapLandOffset;
        private readonly float _blinkBehindOffset;

        // map-terrain §3.1 — the round's terrain ONLY when it has obstacles; null for no map / an open map, so every
        // path / push-out branch below is skipped and the round is bit-identical to the pre-terrain sim.
        private readonly SimMap _navMap;

        // map-terrain §4.2 — RouteArriveRadius², resolved once (arrival = SqrDistance <= this, boundary inclusive).
        private readonly float _routeArriveSqr;

        private int _tickCount;
        private RoundEndReason _endReason;
        private bool _ended;

        // combat-projectile §3.1 — in-flight ranged attacks (round lifetime: a new
        // CombatSimulation per round, so nothing carries over; at round end they are
        // simply abandoned, §3.5). Appended in Seq order; ResolveImpacts compacts in
        // place, so the list stays Seq-ascending and no tick allocates.
        private const int InFlightInitialCapacity = 16;
        private readonly List<SimProjectile> _inFlight = new List<SimProjectile>(InFlightInitialCapacity);
        private int _seq;

        // Upper bound for a single flight (degenerate data, e.g. a near-zero speed) so
        // _tickCount + flightTicks can never overflow. Unreachable with real data.
        private const int MaxFlightTicks = int.MaxValue / 2;

        public float Elapsed { get; private set; }

        public RoundResult Result { get; private set; }

        // Read-only: projectiles launched but not yet resolved (tests / view diagnostics).
        // After the round ends this is the count that was discarded (§3.5).
        public int InFlightCount => _inFlight.Count;

        // Back-compat ctor: hold multipliers default to 1.0 (Balanced) and
        // tuning to the spec §13 defaults. Keeps existing headless callers/tests
        // unchanged.
        public CombatSimulation(IReadOnlyList<HeroCombatant> combatants, CombatRng rng, float tickInterval,
            float roundLength, ISimObserver observer = null, float team0HoldMul = 1f, float team1HoldMul = 1f)
            : this(combatants, rng, tickInterval, roundLength, observer, team0HoldMul, team1HoldMul, CombatTuning.Default)
        {
        }

        // Tuning ctor (no team tactics) — existing headless callers/tests; TeamTactics.None → bit-identical to the
        // pre-tactics sim (team-tactics §11.1).
        public CombatSimulation(IReadOnlyList<HeroCombatant> combatants, CombatRng rng, float tickInterval,
            float roundLength, ISimObserver observer, float team0HoldMul, float team1HoldMul, CombatTuning tuning)
            : this(combatants, rng, tickInterval, roundLength, observer, team0HoldMul, team1HoldMul, tuning,
                TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default)
        {
        }

        // Full ctor — MatchController path (assembly-resolved tuning + both teams' tactics, team-tactics §7).
        // tieFirstTeam (combat-sim-core §6.8 rule 2): 0 or 1, else ArgumentOutOfRangeException. Default 0 for
        // tests / experiments / tools; the match passes CombatRng.TieFirstTeam(matchSeed, roundIndex).
        // map (map-terrain §3.1): the match's immutable SimMap, the same instance every round; null or no obstacles =
        // open map (no path code at all). The map's half extents must equal the tuning's arena (built by MapFactory from
        // the same tuning) — otherwise ArgumentException.
        public CombatSimulation(IReadOnlyList<HeroCombatant> combatants, CombatRng rng, float tickInterval,
            float roundLength, ISimObserver observer, float team0HoldMul, float team1HoldMul, CombatTuning tuning,
            TeamTactics team0Tactics, TeamTactics team1Tactics, TeamTacticTuning tacticTuning, int tieFirstTeam = 0,
            SimMap map = null)
        {
            if (tieFirstTeam != 0 && tieFirstTeam != 1)
                throw new ArgumentOutOfRangeException(nameof(tieFirstTeam), tieFirstTeam, "tieFirstTeam must be 0 or 1.");
            _tieFirstTeam = tieFirstTeam;

            // §6.8 rule 1 — TeamSlot = order of appearance inside the hero's own team in the INPUT list (counted per
            // team, so interleaved input gives the same slots). Rewritten every round with the same values.
            for (int i = 0; i < combatants.Count; i++)
            {
                HeroCombatant c = combatants[i];
                int slot = 0;
                for (int j = 0; j < i; j++)
                {
                    if (combatants[j].TeamId == c.TeamId) slot++;
                }
                c.TeamSlot = slot;
            }

            _processOrder = new List<HeroCombatant>(combatants);
            _processOrder.Sort(CompareProcessOrder); // one delegate for the one sort — ctor only, never per tick
            _rng = rng;
            _tickInterval = tickInterval;
            _roundLength = roundLength;
            _observer = observer;
            _team0HoldMul = team0HoldMul;
            _team1HoldMul = team1HoldMul;
            _tuning = tuning;
            _arenaHalfX = tuning.ArenaHalfX > 0f ? tuning.ArenaHalfX : CombatTuning.DefaultArenaHalfX;
            _arenaHalfY = tuning.ArenaHalfY > 0f ? tuning.ArenaHalfY : CombatTuning.DefaultArenaHalfY;
            _leapLandOffset = tuning.LeapLandOffset > 0f ? tuning.LeapLandOffset : CombatTuning.DefaultLeapLandOffset;
            _blinkBehindOffset = tuning.BlinkBehindOffset > 0f ? tuning.BlinkBehindOffset : CombatTuning.DefaultBlinkBehindOffset;
            // map-terrain §4.2 — waypoint arrival radius². §2.2 (J2): a non-positive (or NaN) arrive radius falls back to
            // the default (ArenaHalfX pattern; NaN fails the > 0 test).
            float arrive = tuning.RouteArriveRadius > 0f ? tuning.RouteArriveRadius : CombatTuning.DefaultRouteArriveRadius;
            _routeArriveSqr = arrive * arrive;
            _skillObserver = observer as ISkillObserver;
            _skills = new SkillExecutor(this, _processOrder, _skillObserver, tuning, tickInterval);

            // map-terrain §3.1 — the map's grid must cover exactly this sim's arena (PathFollower's goal clamp and the
            // grid both use the map's half extents, ClampToArena uses the tuning's). A mismatch is a code error (a map
            // not built from the same tuning) → ArgumentException. Checked for any non-null map, open or not.
            if (map != null && (map.HalfX != _arenaHalfX || map.HalfY != _arenaHalfY))
            {
                throw new ArgumentException(
                    $"SimMap '{map.MapId}' half extents ({map.HalfX}, {map.HalfY}) differ from the sim arena " +
                    $"({_arenaHalfX}, {_arenaHalfY}) — build the map with MapFactory from the same CombatTuning.",
                    nameof(map));
            }

            // map-terrain §3.1/§3.5 — bind every hero's PathFollower to this map up front (allocates only when the
            // hero has none for this map — once per match), so no tick ever allocates. Reset by ResetRoundAiState.
            _navMap = map != null && map.HasObstacles ? map : null;
            if (_navMap != null)
            {
                for (int i = 0; i < _processOrder.Count; i++) HeroAi.EnsurePath(_processOrder[i], _navMap);
            }

            // Round start: reset AI runtime state only (spec §11.4, decision D).
            // HP/Position/Stats/Role/TacticSlots carry over (match-flow contract).
            // Skills (§4.2): slot cooldowns = Cooldown × ratio, statuses/shield/taunt cleared (no events —
            // the view resets its own status visuals at round start, §9.2). Skill Defs carry over.
            for (int i = 0; i < _processOrder.Count; i++)
            {
                _processOrder[i].ResetRoundAiState();       // also clears the Preserve retreat state (team-tactics §5.1)
                _processOrder[i].BeginRoundRoute();         // map-terrain §4.1 — right after step 1: Pending → route, Pending cleared
                _processOrder[i].ResetRoundSkillState(tuning.SkillInitialCooldownRatio);
            }

            // Team tactics — round start, team-tactics §7.3 order (steps 2–5; no RNG anywhere).
            _team0Tactics = team0Tactics;
            _team1Tactics = team1Tactics;
            _tacticTuning = tacticTuning;
            _anyBurst = team0Tactics.Op == OpTactic.OpeningBurst || team1Tactics.Op == OpTactic.OpeningBurst;
            _preserve0 = team0Tactics.Op == OpTactic.Preserve;
            _preserve1 = team1Tactics.Op == OpTactic.Preserve;
            ApplyRoundTactics();

            // 5) FocusFire leader: dead at round start → no effect / cost for that team this round.
            _side0 = new TacticSide(team0Tactics.Move, team0Tactics.Op,
                TeamTacticRules.ResolveLeader(_processOrder, 0, in team0Tactics));
            _side1 = new TacticSide(team1Tactics.Move, team1Tactics.Op,
                TeamTacticRules.ResolveLeader(_processOrder, 1, in team1Tactics));

            // deck-leader §7.7 step 6 — the round's leader side: LeaderHeroId's hero if alive now, with its trait.
            _leaderObserver = observer as ILeaderObserver;
            _lead0 = LeaderRules.ResolveSide(_processOrder, 0, team0Tactics.LeaderHeroId);
            _lead1 = LeaderRules.ResolveSide(_processOrder, 1, team1Tactics.LeaderHeroId);
            _anyRush = _lead0.Effect == LeaderEffectType.OpeningRush || _lead1.Effect == LeaderEffectType.OpeningRush;
            _anyGuardOath = _lead0.Effect == LeaderEffectType.GuardOath || _lead1.Effect == LeaderEffectType.GuardOath;
            _anyKillHook = IsKillHookEffect(_lead0.Effect) || IsKillHookEffect(_lead1.Effect);
            _anyCastRefund = _lead0.Effect == LeaderEffectType.SkillCastRefund || _lead1.Effect == LeaderEffectType.SkillCastRefund;

            // §7.2 — the damage multiplier is consulted when a tactic OR a leader effect can add a term.
            _anyTacticDamage = _side0.AffectsDamage || _side1.AffectsDamage || _lead0.AffectsDamage || _lead1.AffectsDamage;

            // §7.7 step 7 — OpeningRush first-tick value (round time 0); the tick-start refresh keeps it from tick 1 on.
            if (_anyRush) RefreshRushMove(0f);

            // hero-roster §10.4 — R3 gates (no RNG anywhere below).
            _anyAmplify = AnyLead(LeaderEffectType.OpTacticAmplify);
            _anyMark = AnyLead(LeaderEffectType.MarkHighestHp);
            _anyBloodScent = AnyLead(LeaderEffectType.BloodScent);
            _anySamePersonality = AnyLead(LeaderEffectType.SamePersonalityHaste);
            _anySlowRanged = AnyLead(LeaderEffectType.SlowEnemyRanged);
            _anySharedCd = AnyLead(LeaderEffectType.SharedSkillCooldownDown);
            _anyHealShare = AnyLead(LeaderEffectType.HealShare);
            _anySacrifice = AnyLead(LeaderEffectType.SacrificeHeal);
            _anyLeaderTick = _anyBloodScent || _anySamePersonality || _anySlowRanged;
            // _mark0/1 = null, _sacrificeCount0/1 = 0 (a new sim per round — field defaults).

            // step 8 — MarkHighestHp first mark (a side exists only when its leader was alive at round start).
            if (_anyMark)
            {
                if (_lead0.Effect == LeaderEffectType.MarkHighestHp) _mark0 = LeaderRules.PickMark(_processOrder, 1);
                if (_lead1.Effect == LeaderEffectType.MarkHighestHp) _mark1 = LeaderRules.PickMark(_processOrder, 0);
            }

            // step 9 — OpTacticAmplify on OpeningBurst: the first burst phase rewritten (over team-tactics §7.3 step 2).
            // Non-amplified OpeningBurst teams are rewritten with the same BurstPhase(0) values (unchanged).
            if (_anyAmplify && _anyBurst) RefreshBurstPhase(0f);

            // step 10 — the tick-0 values of BloodScent / SamePersonalityHaste / SlowEnemyRanged.
            if (_anyLeaderTick) RefreshLeaderTickState();

            // step 11 — SharedSkillCooldownDown on the round-start genetic cooldown (after ForcedMarch, step 3).
            if (_anySharedCd) ApplySharedCooldownRoundStart();
        }

        private bool AnyLead(LeaderEffectType e) => _lead0.Effect == e || _lead1.Effect == e;

        private static bool IsKillHookEffect(LeaderEffectType e) =>
            e == LeaderEffectType.KillHeal || e == LeaderEffectType.SkillKillRefund;

        // hero-roster §10.5.10 point 2 — a matching hero's genetic slot round-start cooldown × (1 − P1) (pinned). Living
        // heroes only (a fallen hero never casts). OnLeaderEffect(seconds removed) per hero.
        private void ApplySharedCooldownRoundStart()
        {
            for (int i = 0; i < _processOrder.Count; i++)
            {
                HeroCombatant c = _processOrder[i];
                if (!c.IsAlive) continue;
                LeaderSide lead = LeadOf(c.TeamId);
                if (lead.Effect != LeaderEffectType.SharedSkillCooldownDown || !lead.IsActive) continue;
                if (!LeaderRules.SharesGeneticSkillTag(c, lead.Leader)) continue;
                ReduceSharedCooldown(c, c.Skills[HeroCombatant.GeneticSkillIndex], in lead);
            }
        }

        // The SharedSkillCooldownDown cut on one genetic slot: cd = (float)(cd × (float)(1 − P1)), then the tally event.
        private void ReduceSharedCooldown(HeroCombatant c, SkillState slot, in LeaderSide lead)
        {
            float before = slot.CooldownRemaining;
            float keep = (float)(1f - lead.Trait.P1); // pinned single precision
            slot.CooldownRemaining = (float)(before * keep);
            if (_leaderObserver != null)
            {
                float reduced = (float)(before - slot.CooldownRemaining);
                _leaderObserver.OnLeaderEffect(lead.Leader, c, LeaderEffectType.SharedSkillCooldownDown, reduced);
            }
        }

        // hero-roster §10.4 tick-start refresh (after RefreshBurstPhase → RefreshRushMove) and ctor step 10:
        // BloodScent (§10.5.4) / SamePersonalityHaste (§10.5.8) → LeaderAttackCdMul of the leader's team,
        // SlowEnemyRanged (§10.5.5) → LeaderEnemyMoveMul of the OPPOSING team. Leader life and enemy HP are judged here, at
        // the tick start — a change during the tick shows from the next tick. Heroes of a team without such an effect are
        // never written (they stay at the ResetRoundAiState 1).
        private void RefreshLeaderTickState()
        {
            float blood0 = _lead0.Effect == LeaderEffectType.BloodScent ? LeaderRules.BloodScentCdMul(_processOrder, 1, in _lead0) : 1f;
            float blood1 = _lead1.Effect == LeaderEffectType.BloodScent ? LeaderRules.BloodScentCdMul(_processOrder, 0, in _lead1) : 1f;

            for (int i = 0; i < _processOrder.Count; i++)
            {
                HeroCombatant c = _processOrder[i];
                LeaderSide own = LeadOf(c.TeamId);
                switch (own.Effect)
                {
                    case LeaderEffectType.BloodScent:
                        c.LeaderAttackCdMul = c.TeamId == 0 ? blood0 : blood1;
                        break;
                    case LeaderEffectType.SamePersonalityHaste:
                        c.LeaderAttackCdMul = LeaderRules.SamePersonalityCdMul(c, in own);
                        break;
                }

                if (_anySlowRanged)
                {
                    LeaderSide enemy = LeadOf(c.TeamId == 0 ? 1 : 0);
                    if (enemy.Effect == LeaderEffectType.SlowEnemyRanged)
                        c.LeaderEnemyMoveMul = LeaderRules.SlowEnemyMoveMul(c, in enemy);
                }
            }
        }

        // team-tactics §7.3 steps 2–4. 2) every hero back to neutral, then the 기동 slot's fixed factors (ForcedMarch
        // target = this round's living fastest teammate) and the OpeningBurst first phase; 3) ForcedMarch skill
        // cooldown on the round-start cooldown (Def.Cooldown × ratio × mul — must follow 2); 4) AllIn HP payment
        // (not damage: no event, stun or reaction record). TeamTactics.None leaves every hero neutral.
        private void ApplyRoundTactics()
        {
            float max0 = _team0Tactics.Move == MoveTactic.ForcedMarch ? TeamTacticRules.TeamMaxMoveSpeed(_processOrder, 0) : 0f;
            float max1 = _team1Tactics.Move == MoveTactic.ForcedMarch ? TeamTacticRules.TeamMaxMoveSpeed(_processOrder, 1) : 0f;

            for (int i = 0; i < _processOrder.Count; i++)
            {
                HeroCombatant c = _processOrder[i];
                c.ResetTacticRoundState();

                TeamTactics t = TacticsOf(c.TeamId);
                // hero-roster §12.1.4 — personality m inside; the Skirmish differences start from the CombatTuning values.
                TeamTacticRules.ApplyMoveSlot(c, t.Move, c.TeamId == 0 ? max0 : max1, in _tacticTuning,
                    _tuning.ActionMoveLockSeconds, _tuning.BackpedalSpeedMul);

                if (t.Op == OpTactic.OpeningBurst)
                {
                    TeamTacticRules.BurstPhase(0f, in _tacticTuning, out float moveMul, out float cdMul);
                    TeamTacticRules.ScaleBurstPhase(c, ref moveMul, ref cdMul); // §12.1.4 — no-op at m = 1
                    c.TacticPhaseMoveMul = moveMul;
                    c.TacticPhaseAttackCdMul = cdMul;
                }

                if (c.TacticSkillCdMul != 1f)
                {
                    SkillState[] skills = c.Skills;
                    for (int s = 0; s < skills.Length; s++)
                    {
                        if (skills[s].Def != null) skills[s].CooldownRemaining *= c.TacticSkillCdMul;
                    }
                }

                if (t.Op == OpTactic.AllIn && c.IsAlive)
                {
                    // hero-roster §12.1.4 — the payment fraction × the hero's m (m = 1 → the tuning value itself).
                    c.CurrentHp = TeamTacticRules.AllInPaidHp(c.CurrentHp, c.Stats.MaxHp,
                        TeamTacticRules.AllInPaymentFrac(c, in _tacticTuning));
                }
            }
        }

        // §3.5 — phase boundaries judged at TICK START (round time before this tick's advance), so every hero of
        // the tick shares one phase. Only called when some team is on OpeningBurst.
        // hero-roster §10.5.1 — a team whose OpTacticAmplify leader is alive at this tick start gets the amplified factors
        // during the BURST phase only (the tired phase and after stay as is); everyone else gets the plain phase values.
        // hero-roster §12.1.4 — a hero with a personality m ≠ 1 gets its own factors: the plain phase value scaled by m
        // FIRST, then (burst phase, amplify leader alive) the amplification on that result. m = 1 heroes keep the shared
        // per-team values exactly as before.
        private void RefreshBurstPhase(float elapsed)
        {
            TeamTacticRules.BurstPhase(elapsed, in _tacticTuning, out float moveMul, out float cdMul);
            float move0 = moveMul, cd0 = cdMul, move1 = moveMul, cd1 = cdMul;
            bool amplifyPhase = _anyAmplify && elapsed < _tacticTuning.BurstSeconds;
            if (amplifyPhase)
            {
                AmplifyBurst(in _lead0, ref move0, ref cd0);
                AmplifyBurst(in _lead1, ref move1, ref cd1);
            }

            for (int i = 0; i < _processOrder.Count; i++)
            {
                HeroCombatant c = _processOrder[i];
                if (TacticsOf(c.TeamId).Op != OpTactic.OpeningBurst) continue;
                if (TeamTacticRules.OpSlotMul(c, OpTactic.OpeningBurst) != 1f)
                {
                    float mv = moveMul, cd = cdMul;
                    TeamTacticRules.ScaleBurstPhase(c, ref mv, ref cd);
                    if (amplifyPhase) AmplifyBurst(LeadOf(c.TeamId), ref mv, ref cd);
                    c.TacticPhaseMoveMul = mv;
                    c.TacticPhaseAttackCdMul = cd;
                    continue;
                }
                c.TacticPhaseMoveMul = c.TeamId == 0 ? move0 : move1;
                c.TacticPhaseAttackCdMul = c.TeamId == 0 ? cd0 : cd1;
            }
        }

        private static void AmplifyBurst(in LeaderSide lead, ref float moveMul, ref float cdMul)
        {
            if (lead.Effect != LeaderEffectType.OpTacticAmplify || !lead.IsActive) return;
            moveMul = LeaderRules.AmplifiedPhaseMul(moveMul, lead.Trait.P1);
            cdMul = LeaderRules.AmplifiedPhaseMul(cdMul, lead.Trait.P1);
        }

        // deck-leader §7.3 — OpeningRush move factor of the rush team(s) for a tick starting at tickStartElapsed: 1 + P2
        // while the leader lives and the round time is under P1, else 1. Judged at TICK START (after RefreshBurstPhase),
        // so a leader falling mid-tick switches the speed off from the NEXT tick (damage terms stop at once, §7.2).
        private void RefreshRushMove(float tickStartElapsed)
        {
            for (int i = 0; i < _processOrder.Count; i++)
            {
                HeroCombatant c = _processOrder[i];
                LeaderSide lead = LeadOf(c.TeamId);
                if (lead.Effect != LeaderEffectType.OpeningRush) continue;
                c.LeaderMoveMul = LeaderRules.RushMoveMul(in lead, tickStartElapsed);
            }
        }

        // §6.8 rule 3 — ① base MoveSpeed descending → ② different teams: the _tieFirstTeam team first →
        // ③ same team: TeamSlot ascending. A total order over distinct heroes (TeamSlot unique per team), so the
        // unstable List.Sort is still deterministic.
        private int CompareProcessOrder(HeroCombatant a, HeroCombatant b)
        {
            int bySpeedDesc = b.Stats.MoveSpeed.CompareTo(a.Stats.MoveSpeed);
            if (bySpeedDesc != 0) return bySpeedDesc;
            if (a.TeamId != b.TeamId)
            {
                if (a.TeamId == _tieFirstTeam) return -1;
                if (b.TeamId == _tieFirstTeam) return 1;
                return a.TeamId.CompareTo(b.TeamId); // neither team is 0/1 (degenerate input) — still total
            }
            return a.TeamSlot.CompareTo(b.TeamSlot);
        }

        /// <summary>
        /// combat-sim-core §6.8 rule 4 — the shared tie-break for every "pick one hero" query when the primary key
        /// (distance, HP, ratio, recency) is equal: true when <paramref name="candidate"/> beats
        /// <paramref name="incumbent"/>. Different teams → the <paramref name="tieFirstTeam"/> team wins; same team →
        /// lower TeamSlot wins. HeroId is not consulted. A null incumbent always loses (the first candidate wins).
        /// Allocation-free; used by the sim's queries, HeroRoleEvaluator and SkillTargeting (via ICombatContext.TieFirstTeam).
        /// </summary>
        public static bool IsTieBreakLess(HeroCombatant candidate, HeroCombatant incumbent, int tieFirstTeam)
        {
            if (incumbent == null) return true;
            if (candidate.TeamId != incumbent.TeamId) return candidate.TeamId == tieFirstTeam;
            return candidate.TeamSlot < incumbent.TeamSlot;
        }

        // Instance shorthand with this round's tieFirstTeam.
        private bool IsTieBreakLess(HeroCombatant candidate, HeroCombatant incumbent) =>
            IsTieBreakLess(candidate, incumbent, _tieFirstTeam);

        // One tick. Returns true when the round has ended this tick (spec §11.2).
        public bool Tick()
        {
            _tickStartElapsed = Elapsed;                // deck-leader §7.2/§7.3 — this tick's start time
            if (_anyBurst) RefreshBurstPhase(Elapsed); // team-tactics §3.5 — by the round time at tick start
            if (_anyRush) RefreshRushMove(Elapsed);    // deck-leader §7.3 — same point, after the burst phase
            if (_anyLeaderTick) RefreshLeaderTickState(); // hero-roster §10.4 — B4 / M1 / G4, same point
            Elapsed += _tickInterval;
            _tickCount++;

            // ① Projectile impacts BEFORE any hero acts (combat-projectile §3.2): a hero
            //    killed by an arrival this tick does not act this tick. No-op when nothing
            //    is in flight (melee-only matches).
            ResolveImpacts(_tickCount);

            // ①b Status effects (skills §7.1): DoT hits, countdowns, natural expiry — processing order,
            //    living heroes only. No-op for heroes without statuses (skill-less matches).
            _skills.TickStatuses();

            // ② Heroes.
            foreach (HeroCombatant c in _processOrder)
            {
                // BEFORE the IsAlive gate: a dead teammate's KilledRecency must
                // keep decaying so an Avenger eventually expires (improvement I6).
                // Also the two skill-slot cooldowns (skills §4.2).
                c.TickTimers(_tickInterval);
                c.SkillApproachTarget = null; // re-decided every tick — only step 4) below sets it (§8.4)
                c.IsBackpedaling = false;     // view-only; only a Retreat back-off this tick raises it (combat-baseline §3)
                if (!c.IsAlive) continue;

                // hero-roster §4.7 — a hero in a skill flight only flies (and lands); BEFORE the Preserve check, so the
                // retreat threshold is judged from the tick after landing. False for every hero without a movement skill.
                if (c.IsAirborne)
                {
                    AirborneTurn(c);
                    continue;
                }

                // Preserve (team-tactics §5.1): retreat start at this hero's turn start; while retreating the whole
                // decide / skill / attack sequence is skipped and the hero only moves away (no RNG either way).
                if (c.TeamId == 0 ? _preserve0 : _preserve1)
                {
                    // hero-roster §10.5.1 — OpTacticAmplify (leader alive now): threshold P2 instead of the tuning value.
                    // hero-roster §12.1.4 — a ◎/△ Preserve personality shifts the threshold (the tuning value, or the
                    // leader's P2 under OpTacticAmplify) by the tier's PreserveShift, clamped 0~1. Normal / no profile →
                    // the original expressions below (bit-identical).
                    PersonalityProfile personality = c.Personality;
                    bool shifted = personality != null && personality.ShiftsPreserve;
                    bool startRetreat;
                    bool amplifiedOnly = false; // started only because of the amplified threshold (observer tally)
                    LeaderSide amplifyLead = default;
                    if (_anyAmplify && LeaderRules.TryAmplifiedPreserveFrac(LeadOf(c.TeamId), out float ampFrac))
                    {
                        amplifyLead = LeadOf(c.TeamId);
                        if (shifted)
                        {
                            startRetreat = TeamTacticRules.ShouldStartRetreat(c, personality.PreserveThreshold(ampFrac));
                            // F1 tally with a personality (hero-roster §10.5.1): the "usual threshold" is the
                            // personality-shifted tuning threshold (would the hero have retreated without the leader?).
                            amplifiedOnly = startRetreat && !TeamTacticRules.ShouldStartRetreat(c,
                                personality.PreserveThreshold(_tacticTuning.PreserveHpFrac));
                        }
                        else
                        {
                            startRetreat = TeamTacticRules.ShouldStartRetreat(c, ampFrac);
                            amplifiedOnly = startRetreat && !TeamTacticRules.ShouldStartRetreat(c, in _tacticTuning);
                        }
                    }
                    else
                    {
                        startRetreat = shifted
                            ? TeamTacticRules.ShouldStartRetreat(c, personality.PreserveThreshold(_tacticTuning.PreserveHpFrac))
                            : TeamTacticRules.ShouldStartRetreat(c, in _tacticTuning);
                    }

                    if (startRetreat &&
                        TeamTacticRules.RetreatCapAllows(c, _processOrder, _tacticTuning.PreserveMinEngaged))
                    {
                        c.RetreatRemaining = _tacticTuning.PreserveSeconds;
                        c.CancelRoute(); // map-terrain §4.2 ✅QB — forced action ends the route for this round
                        c.RetreatUsed = true;
                        if (amplifiedOnly)
                            _leaderObserver?.OnLeaderProc(amplifyLead.Leader, c, LeaderEffectType.OpTacticAmplify); // count only, never an amount
                    }
                    if (c.RetreatRemaining > 0f)
                    {
                        RetreatTurn(c);
                        continue;
                    }
                }

                bool canAct = c.AttackCooldownRemaining <= 0f;

                // Taunt (skills §5/§7.1): valid while ticks remain AND the taunter lives (use-time check) and is not
                // retreating (team-tactics §5.2 — paused, not cleared).
                bool taunted = c.IsTaunted;

                // 1) Decide (only when able to act). Reaction is checked every
                //    canAct tick (self-locking, §8.3); the behavior target is
                //    committed and only re-drawn on RedecideBehavior (I1).
                //    Taunted → the taunter, skipping Reaction and the behavior draw (no RNG consumed).
                if (canAct)
                {
                    if (taunted)
                    {
                        c.CurrentTarget = c.TauntedBy;
                    }
                    else
                    {
                        HeroCombatant reaction = HeroRoleEvaluator.GetReactionTarget(c, this);
                        if (reaction != null)
                        {
                            c.CurrentTarget = reaction; // override (no RNG draw)
                        }
                        // A retreating committed target counts as gone (team-tactics §5.2) → re-draw.
                        else if (c.CurrentTarget == null || !c.CurrentTarget.IsTargetable || c.RedecideBehavior)
                        {
                            HeroCombatant behaviorT = BehaviorEvaluator.EvaluateTarget(c, this, ref _rng);
                            if (behaviorT != null) c.CurrentTarget = behaviorT;
                            c.RedecideBehavior = false; // commit (I1)
                        }
                    }
                }

                // 2) Engaged target: committed CurrentTarget if targetable (alive, not retreating — team-tactics
                //    §5.2), else nearest (movement fallback). Re-stamp so Assistant/HoldLine read a fresh CurrentTarget.
                HeroCombatant engaged = (c.CurrentTarget != null && c.CurrentTarget.IsTargetable)
                    ? c.CurrentTarget
                    : NearestEnemy(c);
                if (engaged == null)
                {
                    ClampToArena(c); // bounds hold every tick for every living hero (combat-baseline §4)
                    if (_navMap != null) PushOutOfObstacles(c); // map-terrain §3.7 — right after every arena clamp
                    c.TickHitStun(_tickInterval); // after the (skipped) movement step, §12.1
                    continue;
                }
                c.CurrentTarget = engaged;

                bool inRange = SimVec2.SqrDistance(c.Position, engaged.Position)
                    <= c.Stats.AttackRange * c.Stats.AttackRange;

                // 3)–4) Skills (skills §7.1). One skill per action; skipped entirely for skill-less heroes.
                bool cast = c.HasAnySkill && TryUseSkill(c, canAct, taunted);

                // 5) Basic attack — only when no skill used this action.
                if (!cast && inRange && canAct)
                {
                    Attack(c, engaged);
                }

                // 6) Movement runs EVERY tick (§11.2): the engagement distance
                // (holdDist) governs every role, so position may need adjusting
                // even while in range. ApplyMovement no-ops inside the hold band.
                // Position-only -> no RNG/damage -> determinism intact; attack and
                // move run in the same tick (a resolved attack is unaffected by
                // the subsequent position change).
                // An ally-skill approach (§8.4) replaces the role movement for this tick.
                // Move lock (combat-baseline §2): an attack/cast (steps 3–5 above, so the lock already
                // covers this tick) skips the WHOLE movement step while it runs; targeting and attack
                // decisions above are unaffected. Hit stun (§12.1) gates the same step the same way (OR).
                // Then the arena clamp (§4), moved or not.
                // Terrain (map-terrain §3.8): with obstacles the approach moves go through the hero's PathFollower
                // (straight when the grid line is clear) and every living hero is pushed out of obstacles right after
                // the clamp; _navMap == null → exactly the open-map statements.
                // Waypoint route (map-terrain §4.2) outranks the skill approach and the role movement; a move lock / hit
                // stun pauses it like any movement. RouteActive is false for every hero without waypoints → the
                // branches below are exactly the pre-route code.
                // hero-roster §4.7 (2026-12-11) — a Leap / Vault cast this tick skips the movement step regardless of
                // the move lock value (clamp / push-out below still run). False for every hero without a movement skill.
                bool moveLocked = c.MoveLockRemaining > 0f || c.HitStunRemaining > 0f || c.IsAirborne;
                if (!moveLocked && c.RouteActive)
                {
                    RouteStep(c);
                }
                else if (!moveLocked && c.SkillApproachTarget != null)
                {
                    if (_navMap == null)
                    {
                        c.Position = SimVec2.MoveTowards(c.Position, c.SkillApproachTarget.Position,
                            c.EffectiveMoveSpeed * _tickInterval);
                    }
                    else
                    {
                        c.Path.Step(c, c.SkillApproachTarget.Position, c.EffectiveMoveSpeed * _tickInterval);
                    }
                }
                else if (!moveLocked)
                {
                    HeroAi.ApplyMovement(c, engaged, this, _tickInterval, _navMap);
                }

                ClampToArena(c);
                if (_navMap != null) PushOutOfObstacles(c); // §3.7 — moved or not
                c.TickHitStun(_tickInterval); // after the movement step, so the hit tick is always blocked (§12.1)
            }

            // ③ End checks (unchanged). Ending abandons _inFlight (combat-projectile §3.5).
            if (IsTeamWiped(0) || IsTeamWiped(1))
            {
                _endReason = RoundEndReason.TeamWiped;
                Result = BuildResult();
                _ended = true;
                return true;
            }

            if (Elapsed >= _roundLength)
            {
                _endReason = RoundEndReason.TimeExpired;
                Result = BuildResult();
                _ended = true;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Ends the round now with the current HP (Reason = Forced). Dev tooling only
        /// (DebugMatch, first-playable §8) — called between ticks and draws no RNG, so it never
        /// alters a tick; a forced round simply has no server-reproducible end point.
        /// False when the round has already ended.
        /// </summary>
        public bool ForceEnd()
        {
            if (_ended) return false;
            _endReason = RoundEndReason.Forced;
            Result = BuildResult();
            _ended = true;
            return true;
        }

        // Drives Tick() to completion — headless test/tooling convenience.
        public RoundResult RunToEnd()
        {
            while (!Tick())
            {
            }

            return Result;
        }

        /// <summary>
        /// combat-projectile §3.3 — fixed flight time at launch:
        /// max(1, ceil(distance / (projectileSpeed × tickInterval))). Pure and public so tests
        /// share the exact arithmetic. One division, no accumulation (§5). The explicit (float)
        /// casts pin single-precision rounding of each step; Math.Ceiling then runs on the
        /// widened (exact) double. Callers pass projectileSpeed &gt; 0 and tickInterval &gt; 0.
        /// </summary>
        public static int ComputeFlightTicks(float distance, float projectileSpeed, float tickInterval)
        {
            float perTick = (float)(projectileSpeed * tickInterval); // sim units travelled per tick
            float ticks = (float)(distance / perTick);
            double ceil = Math.Ceiling((double)ticks);

            if (!(ceil >= 1.0)) return 1;                  // min 1 (also 0 distance / NaN): never lands on the launch tick
            if (ceil >= MaxFlightTicks) return MaxFlightTicks; // degenerate-data guard (overflow-safe ImpactTick)
            return (int)ceil;
        }

        // Attack launch (combat-projectile §3.3, spec §11.3). The roll and the
        // attacker-side state (cooldown, RedecideBehavior) happen at LAUNCH for melee
        // and ranged alike — same RNG draw point and order as before projectiles (Q1).
        // Melee (ProjectileSpeed <= 0) resolves in the same call via ApplyHit, writing
        // exactly the same values as the pre-projectile Attack: the attacker and the
        // target are always different objects (enemy target), so moving the attacker
        // writes ahead of the target writes changes no state, and Started is
        // observer-only → melee-only matches stay bit-identical (§9).
        // Skills (§4.3): the target side rolls with RollStats (Defense StatMod) and the cooldown is set from
        // EffectiveAttackCooldown — both return the plain Stats values when no StatMod is active, so a
        // skill-less attack is bit-identical.
        private void Attack(HeroCombatant c, HeroCombatant target)
        {
            AttackResult result = CombatMath.ComputeAttackResult(c.Stats, target.RollStats, ref _rng);
            c.AttackCooldownRemaining = c.EffectiveAttackCooldown;
            c.RedecideBehavior = true; // re-draw the behavior target next canAct (I1)
            // No movement while swinging/shooting (combat-baseline §2); Skirmish ranged heroes use their own lock (§3.2).
            c.MoveLockRemaining = c.ResolveMoveLockSeconds(_tuning.ActionMoveLockSeconds);

            float speed = c.Stats.ProjectileSpeed;
            if (!(speed > 0f)) // <= 0 (or NaN) = melee: zero flight, damage now
            {
                _observer?.OnAttackStarted(c, target, 0f);
                ApplyHit(c, target, in result, projectile: false);
                return;
            }

            // Ranged: flight time fixed from the LAUNCH distance (Q4 — homing, target
            // movement during flight ignored). Distance is a magnitude feeding the tick
            // count, not a range comparison (§7.4); Math.Sqrt is IEEE correctly rounded.
            int flightTicks = ComputeFlightTicks(SimVec2.Distance(c.Position, target.Position), speed, _tickInterval);
            _inFlight.Add(new SimProjectile
            {
                Seq = _seq++,
                Attacker = c,
                Target = target,
                Result = result,
                ImpactTick = _tickCount + flightTicks, // >= launch tick + 1 (§3.2)
            });
            _observer?.OnAttackStarted(c, target, flightTicks * _tickInterval);
        }

        // combat-projectile §3.2 ① — resolves every projectile whose ImpactTick has come,
        // in Seq (launch) order, then compacts the survivors in place (no allocation).
        // _inFlight is appended in Seq order and compaction is order-preserving, so a
        // single forward scan IS Seq-ascending. ImpactTick >= launch + 1 and this runs
        // every tick, so "<= tick" only ever matches "== tick" (the <= is a safety net
        // against a projectile ever lingering). ApplyHit never appends to _inFlight, so
        // the scan cannot observe its own additions.
        private void ResolveImpacts(int tick)
        {
            int count = _inFlight.Count;
            if (count == 0) return;

            int write = 0;
            for (int read = 0; read < count; read++)
            {
                SimProjectile p = _inFlight[read];
                if (p.ImpactTick <= tick)
                {
                    if (p.Skill != null)
                    {
                        // Skill projectile (skills §6.4): always detonates at the primary's position — even a
                        // dead primary's — and rolls per living target NOW (S4). Never appends to _inFlight.
                        _skills.ApplyAt(p.Attacker, p.Target, p.Skill, detonation: true, ref _rng);
                    }
                    else
                    {
                        ApplyHit(p.Attacker, p.Target, in p.Result, projectile: true); // hero-roster §10.5.6
                    }
                    continue; // consumed (applied, detonated or fizzled)
                }

                if (write != read) _inFlight[write] = p;
                write++;
            }

            if (write < count) _inFlight.RemoveRange(write, count - write);
        }

        // Damage application + target-side hit/kill tracking (combat-projectile §3.4,
        // extracted from the pre-projectile Attack — same writes, same order).
        // LastAttackedBy is set even on an evaded hit (decision E2) so Protector/HoldLine
        // react to a dodging ally too. The attacker may already be dead (ranged): the hit
        // still lands and LastKilledBy may point at a dead hero (Avenger skips dead
        // killers via its IsAlive check, combat-ai §8).
        // projectile (hero-roster §10.4): true only for a ranged attack's impact (ResolveImpacts) — ProjectileDamageUp.
        private void ApplyHit(HeroCombatant attacker, HeroCombatant target, in AttackResult result, bool projectile)
        {
            // Fizzle: target died while the projectile was in flight → no damage, no AI
            // state, no events (§3.4/§7). Melee never takes this branch — its target is
            // alive at action time — so wasAlive is always true past this point.
            if (!target.IsAlive) return;

            // Team-tactic damage multiplier (team-tactics §4, site 1): after the roll (made at launch), before
            // ApplyDamage, judged NOW (a projectile's FocusFire check uses the leader's target at arrival). The final
            // value is written back so OnAttackResolved / damage numbers see the applied damage. Mul 1 → untouched.
            // Given terms add, taken terms multiply (§4, ADR 2026-11-25); the leader terms join the same multiplier
            // (deck-leader §7.2). BonusDamage is observer-only (§8.3.2).
            AttackResult r = result;
            if (!r.Evaded)
            {
                r.Damage = ScaleDamage(attacker, target, TacticDamageKind.BasicAttack, r.Damage, projectile,
                    out r.BonusDamage);

                // ApplyDamage arithmetic unchanged; the shield read + event are observer-only (skills §9 MED-1).
                float shieldBefore = target.ShieldHp;
                float hpLost = target.ApplyDamage(r.Damage);
                float absorbed = shieldBefore - target.ShieldHp;
                _skillObserver?.OnDamageTaken(target, hpLost, absorbed);
                ApplyHitStunIfLanded(target, attacker, hpLost, absorbed); // combat-baseline §12.1
                AfterDamageApplied(target, hpLost);                       // deck-leader §7.6 GuardOath trigger
            }

            target.LastAttackedBy = attacker;
            target.AttackedRecency = _tuning.ReactionTimeoutSeconds; // countdown set (I4), evade-inclusive (E2)

            _observer?.OnAttackResolved(attacker, target, in r);
            if (!target.IsAlive) // alive -> dead transition (guarded above)
            {
                HandleKill(target, attacker, TacticDamageKind.BasicAttack);
            }
        }

        /// <summary>
        /// combat-baseline §12.1 — hit stun for a hit whose damage was actually applied (callers: basic-attack
        /// ApplyHit, melee instant and projectile arrival alike; the skill Damage part — never DoT, heal, shield or
        /// a status). Callers have already excluded an evade and a dead-on-arrival target. Skipped here: a hit the
        /// shield took whole (no HP lost but something absorbed — the same test the view uses for its "흡수"
        /// popup, FloatingTextRules.DecideDamage) and a killing hit (a corpse doesn't move; no motion request).
        /// Timers only, no RNG → determinism intact.
        /// </summary>
        internal void ApplyHitStunIfLanded(HeroCombatant target, HeroCombatant attacker, float hpLost, float absorbed)
        {
            if (hpLost <= 0f && absorbed > 0f) return; // fully absorbed by the shield
            if (!target.IsAlive) return;               // killing hit
            ApplyHitStun(target, attacker);
        }

        /// <summary>
        /// The §12.1 rule: length by the ATTACKER's kind (ProjectileSpeed &gt; 0 → ranged, else melee — basic attack
        /// and skill alike); restarts only when longer than what remains (a shorter stun neither shortens nor
        /// stacks), and each restart bumps HitStunSerial + records HitStunDuration for the view.
        /// </summary>
        internal void ApplyHitStun(HeroCombatant target, HeroCombatant attacker)
        {
            float dur = attacker.Stats.ProjectileSpeed > 0f ? _tuning.HitStunRangedSeconds : _tuning.HitStunMeleeSeconds;
            if (!(dur > target.HitStunRemaining)) return;

            target.HitStunRemaining = dur;
            target.HitStunDuration = dur;
            target.HitStunSerial++;
        }

        /// <summary>
        /// Shared alive → dead handling for every damage path — basic attack, skill Damage part, DoT hit
        /// (skills §9.2: one helper, same writes in the same order). Callers guarantee the transition happened
        /// on this call (the target was alive before the damage). The killer may already be dead (ranged /
        /// projectile skill / DoT source) — Avenger skips dead killers via its IsAlive check.
        /// Deck leader (§7.4): then the leader kill hook — <paramref name="kind"/> = the damage that killed (basic /
        /// skill Damage part / DoT).
        /// </summary>
        internal void HandleKill(HeroCombatant target, HeroCombatant killer, TacticDamageKind kind)
        {
            bool unused = false;
            HandleKill(target, killer, kind, null, ref unused);
        }

        /// <summary>
        /// The skill Damage-part form: <paramref name="skill"/> = the killing SkillDef; <paramref name="refundUsed"/> =
        /// the caller's once-per-ApplyAt SkillKillRefund flag (§7.4 — an area skill killing several refunds once).
        /// </summary>
        internal void HandleKill(HeroCombatant target, HeroCombatant killer, TacticDamageKind kind, SkillDef skill,
            ref bool refundUsed)
        {
            target.LastKilledBy = killer;
            target.KilledRecency = _tuning.ReactionTimeoutSeconds; // Avenger trigger (decays even while dead, §11.2)
            target.ClearStatusesOnDeath();                         // skills §4.2 — no event (view clears on death)
            _observer?.OnHeroDied(target);

            if (_anyKillHook) LeaderOnKill(killer, kind, skill, ref refundUsed); // deck-leader §7.4 — after the kill handling
            if (_anyMark || _anySacrifice) LeaderOnDeath(target);                 // hero-roster §10.4 — the dead side's hook
        }

        // hero-roster §10.4 dead-side hook — ① MarkHighestHp re-pick (the OPPOSING team's effect) → ② SacrificeHeal (the
        // dead hero's team's effect). Independent of each other; no RNG.
        private void LeaderOnDeath(HeroCombatant dead)
        {
            if (_anyMark)
            {
                // §10.5.3 — the dead hero was the opposing leader's mark and that leader is alive now → re-pick at once.
                // A dead marking leader keeps the stale mark (its term is 0 anyway; no re-pick).
                int markTeam = dead.TeamId == 0 ? 1 : 0;
                LeaderSide markLead = LeadOf(markTeam);
                if (markLead.Effect == LeaderEffectType.MarkHighestHp && markLead.IsActive &&
                    ReferenceEquals(dead, MarkOf(markTeam)))
                {
                    HeroCombatant next = LeaderRules.PickMark(_processOrder, dead.TeamId);
                    if (markTeam == 0) _mark0 = next;
                    else _mark1 = next;
                }
            }

            if (_anySacrifice)
            {
                // §10.5.12 — a non-leader ally fell while the leader lives, under this round's cap.
                LeaderSide lead = LeadOf(dead.TeamId);
                if (lead.Effect != LeaderEffectType.SacrificeHeal || !lead.IsActive) return;
                if (ReferenceEquals(dead, lead.Leader)) return;
                int used = dead.TeamId == 0 ? _sacrificeCount0 : _sacrificeCount1;
                if (!(used < lead.Trait.P2)) return;
                if (dead.TeamId == 0) _sacrificeCount0 = used + 1;
                else _sacrificeCount1 = used + 1;

                for (int i = 0; i < _processOrder.Count; i++)
                {
                    HeroCombatant a = _processOrder[i];
                    if (a.TeamId != dead.TeamId || !a.IsAlive) continue; // the living team (leader / retreating / airborne incl.)
                    float healed = a.Heal((float)(a.Stats.MaxHp * lead.Trait.P1)); // pinned single precision
                    _leaderObserver?.OnLeaderEffect(lead.Leader, a, LeaderEffectType.SacrificeHeal, healed);
                }
            }
        }

        // deck-leader §7.4 — KillHeal (any damage kind) / SkillKillRefund (skill Damage part only, once per ApplyAt).
        // Both need the killer ALIVE and its team's leader alive now. A heal is not damage: no hit stun, no reaction record.
        private void LeaderOnKill(HeroCombatant killer, TacticDamageKind kind, SkillDef skill, ref bool refundUsed)
        {
            if (killer == null || !killer.IsAlive) return;
            LeaderSide lead = LeadOf(killer.TeamId);
            if (!lead.IsActive) return;

            switch (lead.Effect)
            {
                case LeaderEffectType.KillHeal:
                {
                    // Every kill heals (an area skill killing 3 heals 3 times, §7.4). Not boosted by HealReceivedUp
                    // (§7.4/§7.5) — a team has one leader effect anyway.
                    float healed = killer.Heal((float)(killer.Stats.MaxHp * lead.Trait.P1)); // pinned single precision
                    if (_leaderObserver != null)
                    {
                        _leaderObserver.OnLeaderEffect(lead.Leader, killer, LeaderEffectType.KillHeal, healed);
                        // No proc when nothing was restored (full HP) — no floating text for a zero (§8.6, user 2026-11-25).
                        if (healed > 0f) _leaderObserver.OnLeaderProc(lead.Leader, killer, LeaderEffectType.KillHeal);
                    }
                    break;
                }
                case LeaderEffectType.SkillKillRefund:
                {
                    if (kind != TacticDamageKind.Skill || skill == null || refundUsed) return;
                    SkillState[] slots = killer.Skills;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (!ReferenceEquals(slots[i].Def, skill)) continue;
                        float before = slots[i].CooldownRemaining;
                        float keep = (float)(1f - lead.Trait.P1);                        // pinned single precision
                        slots[i].CooldownRemaining = (float)(before * keep);
                        refundUsed = true;
                        if (_leaderObserver != null)
                        {
                            float refunded = (float)(before - slots[i].CooldownRemaining);
                            _leaderObserver.OnLeaderEffect(lead.Leader, killer, LeaderEffectType.SkillKillRefund, refunded);
                            // No proc when the cooldown was already 0 — nothing to show (§8.6, user 2026-11-25).
                            if (refunded > 0f) _leaderObserver.OnLeaderProc(lead.Leader, killer, LeaderEffectType.SkillKillRefund);
                        }
                        return; // the slot holding that SkillDef — first match
                    }
                    break;
                }
            }
        }

        /// <summary>
        /// deck-leader §7.4.1 — SkillCastRefund, called by SkillExecutor.Cast right AFTER the slot's cooldown was set
        /// (ForcedMarch factor included) and BEFORE OnSkillCast / ApplyAt / the projectile launch. Only when the caster's
        /// team leader has this effect AND is alive now: ONE draw from the sim's stream, success = draw &lt; P1 → that
        /// slot's CooldownRemaining ×(1 − P2) (pinned single precision). Any other caster draws nothing, so its stream
        /// is untouched (bit-identical). On success: OnLeaderEffect(seconds removed), and OnLeaderProc only when that
        /// is &gt; 0 (§8.6 — nothing shown for a zero). A failed roll sends no event.
        /// </summary>
        internal void LeaderOnCast(HeroCombatant caster, SkillState slot, ref CombatRng rng)
        {
            // hero-roster §10.5.10 point 1 — SharedSkillCooldownDown: the GENETIC slot's just-set cooldown × (1 − P1) when
            // the caster's genetic skill shares a tag with the living leader's. No RNG. A team has one leader effect, so
            // this never combines with the SkillCastRefund roll below.
            if (_anySharedCd && slot.Kind == SkillSlotKind.Genetic)
            {
                LeaderSide shared = LeadOf(caster.TeamId);
                if (shared.Effect == LeaderEffectType.SharedSkillCooldownDown && shared.IsActive &&
                    LeaderRules.SharesGeneticSkillTag(caster, shared.Leader))
                    ReduceSharedCooldown(caster, slot, in shared);
            }

            if (!_anyCastRefund) return;
            LeaderSide lead = LeadOf(caster.TeamId);
            if (lead.Effect != LeaderEffectType.SkillCastRefund || !lead.IsActive) return;

            float roll = rng.NextFloat01(); // [0,1): P1 = 0 never, P1 = 1 always
            if (!(roll < lead.Trait.P1)) return;

            float before = slot.CooldownRemaining;
            float keep = (float)(1f - lead.Trait.P2);   // pinned single precision
            slot.CooldownRemaining = (float)(before * keep);
            if (_leaderObserver != null)
            {
                float reduced = (float)(before - slot.CooldownRemaining);
                _leaderObserver.OnLeaderEffect(lead.Leader, caster, LeaderEffectType.SkillCastRefund, reduced);
                if (reduced > 0f) _leaderObserver.OnLeaderProc(lead.Leader, caster, LeaderEffectType.SkillCastRefund);
            }
        }

        // deck-leader §7.6 — GuardOath trigger, right after damage ACTUALLY reduced the target's HP (all three damage
        // sites). Does not reduce the triggering hit; the countdown runs from the next tick's ①b.
        internal void AfterDamageApplied(HeroCombatant target, float hpLost)
        {
            if (!_anyGuardOath || !(hpLost > 0f) || !target.IsAlive) return;
            LeaderSide lead = LeadOf(target.TeamId);
            if (!LeaderRules.ShouldTriggerGuardOath(target, in lead)) return;

            target.GuardOathUsed = true;
            target.GuardOathTicks = LeaderRules.GuardOathTicks(lead.Trait.P2, _tickInterval);
            target.GuardOathStartTick = _tickCount;
            _leaderObserver?.OnLeaderProc(lead.Leader, target, LeaderEffectType.GuardOath); // trigger moment (§8.6/§9.2)
        }

        /// <summary>
        /// deck-leader §7.5 — a skill Heal part on <paramref name="target"/>: the target team's received-heal factor
        /// (HealReceivedUp, leader alive now) or the plain heal. Returns the HP actually restored. Without the effect
        /// it is exactly <c>target.Heal(amount)</c> (bit-identical).
        /// </summary>
        internal float ApplySkillHeal(HeroCombatant target, float amount)
        {
            LeaderSide lead = LeadOf(target.TeamId);
            float mul = LeaderRules.HealReceivedMul(in lead);
            float healed;
            if (mul == 1f)
            {
                healed = target.Heal(amount);
            }
            else
            {
                // Leader path only — every intermediate pinned to single precision (the plain path above stays exactly the
                // pre-leader expression shape; SkillGolden covers it).
                float before = target.CurrentHp;
                float plain = (float)(Math.Min(target.Stats.MaxHp, (float)(before + amount)) - before); // cap-applied unboosted heal
                healed = target.Heal((float)(amount * mul));
                _leaderObserver?.OnLeaderEffect(lead.Leader, target, LeaderEffectType.HealReceivedUp, (float)(healed - plain));
            }

            if (_anyHealShare) ShareHeal(target, healed, in lead);
            return healed;
        }

        // hero-roster §10.5.11 — HealShare at the end of ApplySkillHeal (skill Heal part + LifeSteal): the target team's
        // living leader has it and something was restored → (float)(healed × P1) to the lowest-HP-ratio OTHER living ally,
        // through Heal directly (never re-shared). The event goes out BEFORE the caller's OnHealed (intended).
        private void ShareHeal(HeroCombatant target, float healed, in LeaderSide lead)
        {
            if (lead.Effect != LeaderEffectType.HealShare || !lead.IsActive || !(healed > 0f)) return;
            HeroCombatant recipient = LeaderRules.PickHealShareRecipient(_processOrder, target);
            if (recipient == null) return;
            float got = recipient.Heal((float)(healed * lead.Trait.P1)); // pinned single precision
            _leaderObserver?.OnLeaderEffect(lead.Leader, recipient, LeaderEffectType.HealShare, got);
        }

        // ── Skills (skills §7.1 steps 3–4) ───────────────────────────────
        // Scans the two slots in priority order (0 genetic → 1 class). The first slot whose skill is ready,
        // decided (SkillTargeting.Decide — no RNG) and in range wins; if it can't act yet the hero waits for
        // the next beat and does NOT approach. With no castable slot, the highest-priority ally skill whose
        // target is out of range sets the approach target (not while taunted). Returns true when a skill was
        // cast (= this action is used — no basic attack this tick).
        private bool TryUseSkill(HeroCombatant c, bool canAct, bool taunted)
        {
            SkillState[] skills = c.Skills;
            HeroCombatant approach = null;

            for (int i = 0; i < skills.Length; i++)
            {
                SkillState s = skills[i];
                if (s.Def == null || s.CooldownRemaining > 0f) continue;

                HeroCombatant intent = SkillTargeting.Decide(c, s, this);
                if (intent == null) continue;

                if (SkillTargeting.InSkillRange(c, s.Def, intent))
                {
                    // Earlier (higher-priority) castable slot wins; later slots no longer matter (no approach
                    // when a skill is already in range — §7.1 4)).
                    if (!canAct) return false; // wait for the next beat
                    _skills.Cast(c, s, intent, ref _rng);
                    return true;
                }

                if (approach == null && s.Def.TargetSide == SkillTargetSide.Ally && !taunted)
                {
                    approach = intent;
                }
            }

            if (approach != null) c.SkillApproachTarget = approach; // §8.4
            return false;
        }

        // Skill projectile launch (skills §6.4): same Seq ordering / ImpactTick arithmetic as a basic-attack
        // projectile, but NO roll at launch (S4) — Result stays default; ApplyAt rolls at impact.
        internal void LaunchSkillProjectile(HeroCombatant caster, HeroCombatant primary, SkillDef skill, int flightTicks)
        {
            _inFlight.Add(new SimProjectile
            {
                Seq = _seq++,
                Attacker = caster,
                Target = primary,
                ImpactTick = _tickCount + flightTicks, // >= launch tick + 1
                Skill = skill,
            });
        }

        // ── Skill movement (hero-roster §4.4/§4.7) ─────────────────────────

        /// <summary>§4.4 — the movement destination for this sim (arena = the tuning's, obstacle map or null, offsets).</summary>
        internal SimVec2 SkillMoveDestination(HeroCombatant c, SkillDef def, HeroCombatant primary) =>
            SkillMove.Destination(def.MoveKind, c.Position, primary.Position, c.TeamId, def.MoveDistance,
                _leapLandOffset, _blinkBehindOffset, _arenaHalfX, _arenaHalfY, _navMap);

        /// <summary>§4.7 Blink ③ — obstacle map only: the hero's path re-searches on its next path move.</summary>
        internal void MarkPathDirty(HeroCombatant c)
        {
            if (_navMap != null) HeroAi.EnsurePath(c, _navMap).Dirty = true;
        }

        // §4.7 AirborneTurn — one flight tick: countdown, linear position (exactly To on the last tick), path Dirty on a
        // cell change, NO arena clamp / obstacle push-out (the flight passes over walls; To is already a free in-arena
        // point), hit stun keeps running without stopping the flight. Landing tick: a Leap applies its skill (rolls in
        // this hero's processing-order turn), then the flight state is cleared. Nothing else this tick.
        private void AirborneTurn(HeroCombatant c)
        {
            SimVec2 before = c.Position;
            c.AirborneTicksLeft--;
            int left = c.AirborneTicksLeft;
            if (left > 0)
            {
                int total = c.AirborneTicksTotal;
                float t = (float)((float)(total - left) / (float)total);
                SimVec2 from = c.AirborneFrom;
                SimVec2 to = c.AirborneTo;
                c.Position = new SimVec2(
                    (float)(from.X + (float)((float)(to.X - from.X) * t)),
                    (float)(from.Y + (float)((float)(to.Y - from.Y) * t)));
            }
            else
            {
                c.Position = c.AirborneTo; // exactly the destination
            }

            if (_navMap != null) HeroAi.MarkDirtyIfCellChanged(c, before, _navMap);
            c.TickHitStun(_tickInterval);

            if (left > 0) return;

            SkillDef land = c.AirborneLandSkill;
            if (land != null) _skills.Land(c, c.AirbornePrimary, land, ref _rng);
            c.ClearAirborne();
        }

        // map-terrain §4.2 — one route step: approach the current waypoint (open map = straight MoveTowards; obstacle
        // map = the hero's PathFollower), then arrival = SqrDistance <= ArriveRadius² (judged after the move, before the
        // arena clamp / push-out) → next point, or the route ends and normal AI takes over from the NEXT tick. The
        // step left over on the arrival tick is discarded. Position-only, no RNG.
        private void RouteStep(HeroCombatant c)
        {
            SimVec2 goal = c.RoutePoint(c.RouteIndex);
            HeroAi.MoveToward(c, goal, c.EffectiveMoveSpeed * _tickInterval, _navMap);
            if (SimVec2.SqrDistance(c.Position, goal) <= _routeArriveSqr) c.AdvanceRoute();
        }

        // combat-baseline §4 — symmetric arena bounds, applied to every living hero right after its
        // movement step, every tick (moved or not). Position-only, no RNG → determinism intact.
        // Projectiles are not clamped (they home on a target that is itself inside the bounds).
        private void ClampToArena(HeroCombatant c)
        {
            SimVec2 p = c.Position;
            float x = Math.Min(Math.Max(p.X, -_arenaHalfX), _arenaHalfX);
            float y = Math.Min(Math.Max(p.Y, -_arenaHalfY), _arenaHalfY);
            if (x != p.X || y != p.Y) c.Position = new SimVec2(x, y);
        }

        // map-terrain §3.7 — called right after every ClampToArena (only when the map has obstacles): out of every
        // inflated obstacle (list order, ≤ 2 passes), then the arena clamp again; a cell change marks the hero's path
        // Dirty (§3.5 ③). Position-only, no RNG, no allocation.
        private void PushOutOfObstacles(HeroCombatant c)
        {
            NavGrid grid = _navMap.Grid;
            SimVec2 before = c.Position;
            SimVec2 p = before;
            if (!ObstaclePush.PushOut(_navMap, ref p, c.TeamId)) return; // team → §3.7 ✅S3 mirrored tie

            c.Position = p;
            ClampToArena(c);
            if (grid.CellOf(before, c.TeamId) != grid.CellOf(c.Position, c.TeamId)) c.Path.Dirty = true; // team cell convention (§3.3)
        }

        // ── Team tactics (team-tactics §4/§5) ─────────────────────────────

        /// <summary>A team's assembly tactics for this round (unchanged inside the round, §7.2).</summary>
        public TeamTactics TacticsOf(int teamId) => teamId == 0 ? _team0Tactics : _team1Tactics;

        /// <summary>This round's FocusFire leader of a team (null = not FocusFire, or the leader was dead at round start).</summary>
        public HeroCombatant FocusLeaderOf(int teamId) => teamId == 0 ? _side0.Leader : _side1.Leader;

        /// <summary>
        /// This round's leader side of a team (deck-leader §6.2/§7.1): the current leader if it was alive at round
        /// start, with its trait; empty otherwise. Read-only (view status icons, stats leader registration).
        /// </summary>
        public LeaderSide LeaderSideOf(int teamId) => LeadOf(teamId);

        /// <summary>Round time at the start of the current (last-run) tick — the OpeningRush clock (deck-leader §7.2).</summary>
        public float TickStartElapsed => _tickStartElapsed;

        /// <summary>Ticks run so far this round (the tick being run, while inside Tick).</summary>
        public int TickCount => _tickCount;

        /// <summary>
        /// §4 + deck-leader §7.2 — the ONE damage scaling for all three damage sites (basic-attack ApplyHit, the skill
        /// Damage part, a DoT hit): rolled × max(0, 1 + given sum) × Π max(0, 1 + taken term), judged now (given terms
        /// add, taken terms multiply — ADR 2026-11-25). Returns <paramref name="rolled"/> untouched when no side can add
        /// a term or no term applies (bit-identical).
        /// Observer-only outputs (§8.3.2 / §8.6, T = the taken product): <paramref name="bonusDamage"/> =
        /// rolled × (FocusFire bonus + ExecuteDamageUp term) × T, clamped to [0, returned damage], 0 for DoT;
        /// OnLeaderEffect given = rolled × leader given term × T (subject = attacker), taken = the damage the leader
        /// factor removed = rolled × max(0, 1 + G) × T_except_leader × (1 − leader factor) (subject = target).
        /// Neither feeds back into the sim.
        /// </summary>
        internal float ScaleDamage(HeroCombatant attacker, HeroCombatant target, TacticDamageKind kind, float rolled,
            bool projectile, out float bonusDamage)
        {
            bonusDamage = 0f;
            if (!_anyTacticDamage || target == null) return rolled;

            TacticSide attackerSide = attacker != null ? SideOf(attacker.TeamId) : default;
            TacticSide targetSide = SideOf(target.TeamId);
            LeaderSide attackerLead = attacker != null ? LeadOf(attacker.TeamId) : default;
            LeaderSide targetLead = LeadOf(target.TeamId);
            // hero-roster §10.4 — the target's OPPOSING team's mark (MarkHighestHp), whoever the attacker is (DoT source incl.).
            LeaderSide markLead = default;
            HeroCombatant mark = null;
            if (_anyMark)
            {
                int markTeam = target.TeamId == 0 ? 1 : 0;
                markLead = LeadOf(markTeam);
                mark = MarkOf(markTeam);
            }
            float mul = TeamTacticRules.DamageMul(attacker, target, kind, projectile, in attackerSide, in targetSide,
                in attackerLead, in targetLead, in markLead, mark, _tickStartElapsed, _processOrder, in _tacticTuning,
                out DamageTerms terms);
            // rolled × mul is exact in any wider format (24-bit × 24-bit mantissas), so the pinned value is the single
            // rounding of the exact product — identical to the pre-leader `r.Damage *= mul` / `damage *= mul` stores.
            float damage = mul != 1f ? (float)(rolled * mul) : rolled;

            // Observer-only values below — pinned step by step so every runtime reports the same numbers.
            if (kind != TacticDamageKind.DoT)
            {
                float targeted = (float)(terms.FocusBonus + terms.LeaderExecute);
                if (terms.LeaderFocus != 0f) targeted = (float)(targeted + terms.LeaderFocus); // §10.4 — F1's FocusFire share
                if (targeted != 0f)
                {
                    // The taken product scales the bonus share too, so it can't exceed the final damage; the clamp
                    // to [0, damage] only guards bad data (a negative term).
                    float bonus = (float)((float)(rolled * targeted) * terms.TakenProduct);
                    if (!(bonus > 0f)) bonus = 0f;
                    bonusDamage = bonus < damage ? bonus : damage;
                }
            }

            if (_leaderObserver != null)
            {
                if (terms.LeaderGiven != 0f)
                {
                    float added = (float)((float)(rolled * terms.LeaderGiven) * terms.TakenProduct);
                    _leaderObserver.OnLeaderEffect(attackerLead.Leader, attacker, attackerLead.Effect, added);
                }
                if (terms.LeaderTaken != 0f)
                {
                    float cut = (float)(1f - TeamTacticRules.TakenFactor(terms.LeaderTaken));
                    float without = (float)((float)(rolled * terms.GivenFactor) * terms.TakenProductExceptLeader);
                    float prevented = (float)(without * cut);
                    _leaderObserver.OnLeaderEffect(targetLead.Leader, target, targetLead.Effect, prevented);
                }
                if (terms.LeaderMark != 0f)
                {
                    // hero-roster §10.5.3 — the extra damage the mark factor added: rolled × max(0, 1 + G) × T_except_mark × P1.
                    float baseDamage = (float)((float)(rolled * terms.GivenFactor) * terms.TakenProductExceptMark);
                    float added = (float)(baseDamage * terms.LeaderMark);
                    _leaderObserver.OnLeaderEffect(markLead.Leader, target, LeaderEffectType.MarkHighestHp, added);
                }
            }

            return damage;
        }

        /// <summary>
        /// hero-roster §10.5.3 — the current mark of the team <paramref name="leaderTeamId"/>'s MarkHighestHp leader (a hero of
        /// the other team); null when that team has no such effect this round. After the marking leader falls it may still
        /// point at the last mark (no re-pick; its term is 0 — check <see cref="LeaderSideOf"/>.IsActive). Read-only.
        /// </summary>
        public HeroCombatant LeaderMarkOf(int leaderTeamId) => MarkOf(leaderTeamId);

        private HeroCombatant MarkOf(int teamId) => teamId == 0 ? _mark0 : _mark1;

        private TacticSide SideOf(int teamId) => teamId == 0 ? _side0 : _side1; // struct copy, no allocation

        private LeaderSide LeadOf(int teamId) => teamId == 0 ? _lead0 : _lead1;   // struct copy, no allocation

        // §5.1 — one retreating turn: no target decision, skill or attack; move straight away from the nearest
        // living enemy at EffectiveMoveSpeed unless move-locked or hit-stunned (baseline rule kept); arena clamp; then the
        // countdown — the retreat ends only when it runs out (no healed early return, 2026-11-17); the hero becomes
        // targetable AND starts taking the return cost (RetreatReturned) at that same moment, and acts normally from
        // its NEXT turn. Position-only, no RNG.
        private void RetreatTurn(HeroCombatant c)
        {
            // Same movement gate as the normal step 6 (combat-baseline §2/§12.1): a leftover attack/cast move lock
            // OR a hit stun skips this tick's retreat step (review 2026-11-13).
            if (c.MoveLockRemaining <= 0f && c.HitStunRemaining <= 0f)
            {
                HeroCombatant threat = NearestLivingEnemy(c);
                if (threat != null)
                {
                    SimVec2 before = c.Position;
                    c.Position = SimVec2.MoveAwayFrom(c.Position, threat.Position, c.EffectiveMoveSpeed * _tickInterval);
                    // map-terrain §3.8 — retreat stays a straight back-off (the push-out slides it along walls);
                    // a cell change marks the path Dirty.
                    if (_navMap != null) HeroAi.MarkDirtyIfCellChanged(c, before, _navMap);
                }
            }

            ClampToArena(c);
            if (_navMap != null) PushOutOfObstacles(c); // §3.7
            c.TickHitStun(_tickInterval); // after the (skipped or retreat) movement step, §12.1

            c.RetreatRemaining -= _tickInterval;
            if (c.RetreatRemaining <= 0f) // same boundary as IsTargetable (§5.1/§5.2): landing on exactly 0 still returns
            {
                c.RetreatRemaining = 0f;
                c.RetreatReturned = true;
            }
        }

        // Retreat direction source: the nearest LIVING enemy, retreating or not (§5.1). Ties: §6.8 rule 4 key.
        private HeroCombatant NearestLivingEnemy(HeroCombatant self)
        {
            HeroCombatant nearest = null;
            float nearestSqr = 0f;

            foreach (HeroCombatant other in _processOrder)
            {
                if (other.TeamId == self.TeamId || !other.IsAlive) continue;

                float sqr = SimVec2.SqrDistance(self.Position, other.Position);
                if (nearest == null || sqr < nearestSqr ||
                    (sqr == nearestSqr && IsTieBreakLess(other, nearest)))
                {
                    nearest = other;
                    nearestSqr = sqr;
                }
            }

            return nearest;
        }

        private bool IsTeamWiped(int teamId)
        {
            foreach (HeroCombatant c in _processOrder)
            {
                if (c.TeamId == teamId && c.IsAlive) return false;
            }
            return true;
        }

        private RoundResult BuildResult()
        {
            float team0Hp = 0f, team1Hp = 0f;
            foreach (HeroCombatant c in _processOrder)
            {
                if (c.TeamId == 0) team0Hp += c.CurrentHp;
                else if (c.TeamId == 1) team1Hp += c.CurrentHp;
            }

            int winningTeam = team0Hp > team1Hp ? 0 : (team1Hp > team0Hp ? 1 : -1);

            return new RoundResult
            {
                Reason = _endReason,
                ElapsedSeconds = Elapsed,
                TickCount = _tickCount,
                Team0SurvivingHp = team0Hp,
                Team1SurvivingHp = team1Hp,
                WinningTeam = winningTeam,
            };
        }

        // ── ICombatContext (combat-ai §5.1) ──────────────────────────────
        // Queries iterate _processOrder in place — no List allocation, tie-break
        // = §6.8 rule 4 key (TeamSlot ascending; cross-team → TieFirstTeam) — deterministic, HeroId-independent.

        public IReadOnlyList<HeroCombatant> Combatants => _processOrder;

        public int TieFirstTeam => _tieFirstTeam;

        public float HoldMulOf(int teamId) => teamId == 0 ? _team0HoldMul : _team1HoldMul;

        public CombatTuning Tuning => _tuning;

        // Enemy-side picks skip retreating heroes (IsTargetable, team-tactics §5.2); ally-side picks keep IsAlive.
        public HeroCombatant NearestEnemy(HeroCombatant self)
        {
            HeroCombatant nearest = null;
            float nearestSqr = 0f;

            foreach (HeroCombatant other in _processOrder)
            {
                if (other.TeamId == self.TeamId || !other.IsTargetable) continue;

                float sqr = SimVec2.SqrDistance(self.Position, other.Position);
                if (nearest == null || sqr < nearestSqr ||
                    (sqr == nearestSqr && IsTieBreakLess(other, nearest)))
                {
                    nearest = other;
                    nearestSqr = sqr;
                }
            }

            return nearest;
        }

        public HeroCombatant NearestAliveAlly(HeroCombatant self)
        {
            HeroCombatant nearest = null;
            float nearestSqr = 0f;

            foreach (HeroCombatant other in _processOrder)
            {
                if (other.TeamId != self.TeamId || ReferenceEquals(other, self) || !other.IsAlive) continue;

                float sqr = SimVec2.SqrDistance(self.Position, other.Position);
                if (nearest == null || sqr < nearestSqr ||
                    (sqr == nearestSqr && IsTieBreakLess(other, nearest)))
                {
                    nearest = other;
                    nearestSqr = sqr;
                }
            }

            return nearest;
        }

        public HeroCombatant SelectEnemy(HeroCombatant self, TargetSelector sel)
        {
            switch (sel)
            {
                case TargetSelector.Nearest: return NearestEnemy(self);
                case TargetSelector.LowestHP: return SelectEnemyByHp(self, lowest: true);
                case TargetSelector.HighestHP: return SelectEnemyByHp(self, lowest: false);
                default: return null; // None
            }
        }

        // LowestHP/HighestHP by absolute CurrentHp (focus-fire finishing), ties
        // broken by the §6.8 rule 4 key (TeamSlot ascending).
        private HeroCombatant SelectEnemyByHp(HeroCombatant self, bool lowest)
        {
            HeroCombatant best = null;
            float bestHp = 0f;

            foreach (HeroCombatant other in _processOrder)
            {
                if (other.TeamId == self.TeamId || !other.IsTargetable) continue; // §5.2

                float hp = other.CurrentHp;
                bool better = best == null
                    || (lowest ? hp < bestHp : hp > bestHp)
                    || (hp == bestHp && IsTieBreakLess(other, best));

                if (better)
                {
                    best = other;
                    bestHp = hp;
                }
            }

            return best;
        }
    }
}
