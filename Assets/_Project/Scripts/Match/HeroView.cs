using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// View bound to one HeroCombatant (match-flow spec §7, hero-visuals §7).
    /// Reads Position/CurrentHp from the shared combatant reference every
    /// LateUpdate (continuous state, spec §6.0) — discrete combat moments
    /// (attack/hit/death) instead arrive via MatchViewObserver's ISimObserver calls
    /// (ShowAttack/ShowHit/PlayDeath), never polled — except the Hit MOTION, which follows the polled
    /// HitStunSerial (combat-baseline §12.2; ShowHit keeps the flash / dodge only). The 3D model + animation are owned
    /// by a HeroModel (added in Awake); the capsule authored in the prefab is the fallback
    /// shown while the model is loading or when the catalog has no entry / load fails.
    /// </summary>
    public class HeroView : MonoBehaviour
    {
        [SerializeField] private GameObject _visualRoot; // fallback capsule root — hidden when the model appears / on death without a model
        [SerializeField] private Renderer _bodyRenderer; // capsule tint (fallback), flashed on hit
        [SerializeField] private Transform _modelAnchor; // HeroModel instantiates the model here (hero-visuals §7.1)
        [SerializeField] private GameObject _teamRing;   // team-colored disc under the feet, hidden on death (Q6)
        [SerializeField] private float _hpBarHeightOffset = 2f;
        // TODO tune. NOTE: serialized prefab values win over this default — a prefab still holding white
        // (the old default) shows no flash on a multiplied tint; set a light red there.
        [SerializeField] private Color _hitFlashColor = new Color(1f, 0.55f, 0.55f);
        [SerializeField] private float _hitFlashSeconds = 0.12f;
        [Tooltip("Keep the Move animation this long after the last position change (anti-flicker, hero-visuals §6.5).")]
        [SerializeField] private float _moveHoldSeconds = 0.15f;
        [Tooltip("Projectile launch height above the feet (hero-visuals §9).")]
        [SerializeField] private float _muzzleHeight = 1.2f;  // TODO tune
        [Tooltip("Projectile aim height above the target's feet (hero-visuals §9).")]
        [SerializeField] private float _impactHeight = 1.0f;  // TODO tune
        [Tooltip("Where floating text spawns above the feet (skills §13.2) — just over the HP bar.")]
        [SerializeField] private float _floatingTextHeight = 2.4f; // TODO tune
        [Tooltip("Extra height of the skill-name popup over the number popups.")]
        [SerializeField] private float _skillNameExtraHeight = 0.5f;
        [Tooltip("Height of the looping status aura above the feet (skills §13.5).")]
        [SerializeField] private float _statusVfxHeight = 0.9f;
        [Tooltip("Peak height of a Leap / Vault arc above the ground (hero-roster §4.10, spec Q4).")]
        [SerializeField] private float _airborneArcHeight = 1.5f; // TODO tune (R2b Play Mode)

        private HeroCombatant _combatant;
        private FloatingTextPool _floatingText;
        private PlaceholderVfxPool _vfx;
        private IAssetService _assets;
        private StatusVfxView _statusVfx;
        private TacticVfxView _tacticVfx;   // team-tactics §9 markers
        private StatusIconRowView _statusIcons; // team-tactics §9.2 status icon row under the HP bar
        private int _tacticDeadSeen = -1;  // own team's fallen count at the last running frame; -1 = first draw (no burst)
        private bool _retreatLook;          // Preserve retreat: the model/capsule is dimmed (rest tint)
        private HpBarView _hpBar;
        private HeroModel _model;
        private MatchController _clock;
        private ProjectilePool _projectiles;
        private Renderer _teamRingRenderer;
        private float _simToWorldScale = 0.01f;
        private float _turnSpeedDegPerSec = 360f;

        private MaterialPropertyBlock _propertyBlock;
        private MaterialPropertyBlock _ringBlock;
        private Color _baseColor = Color.white;
        private float _hitFlashRemaining;
        private float _moveHold;
        private SimVec2 _facingFrom;
        private bool _isDead;
        private HitStunWatcher _hitStun; // combat-baseline §12.2 — Hit motion source = the sim's stun serial

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP Lit/Unlit base color property
        private const float AllyRingHeight = 0.02f;
        private const float EnemyRingHeight = 0.03f;

        private void Awake()
        {
            // Added at runtime when the prefab has none — keeps prefab wiring to the two new slots only.
            if (!TryGetComponent(out _model)) _model = gameObject.AddComponent<HeroModel>();
            if (!TryGetComponent(out _statusVfx)) _statusVfx = gameObject.AddComponent<StatusVfxView>();
            if (!TryGetComponent(out _tacticVfx)) _tacticVfx = gameObject.AddComponent<TacticVfxView>();
            if (!TryGetComponent(out _statusIcons)) _statusIcons = gameObject.AddComponent<StatusIconRowView>();
            if (_teamRing != null) _teamRingRenderer = _teamRing.GetComponentInChildren<Renderer>();
        }

        // Spawn-time bind (match-flow spec §7.3) — called once by MatchLauncher
        // right after Instantiate. simToWorldScale/turnSpeedDegPerSec are read
        // once from MatchController/ConstantTable by the caller so every view
        // shares one tuning source. ctx (hero-visuals §7.2) carries the asset service + match clock.
        public void Bind(HeroCombatant combatant, HpBarView hpBar, float simToWorldScale, float turnSpeedDegPerSec,
            HeroVisualContext ctx)
        {
            _combatant = combatant;
            _hpBar = hpBar;
            _simToWorldScale = simToWorldScale;
            _turnSpeedDegPerSec = turnSpeedDegPerSec;
            _clock = ctx.Clock;
            _projectiles = ctx.Projectiles;
            _floatingText = ctx.FloatingText;
            _vfx = ctx.Vfx;
            _assets = ctx.Assets;
            _facingFrom = combatant.Position;
            _isDead = false;
            _hitFlashRemaining = 0f;
            _moveHold = 0f;
            _hitStun.Reset(combatant.HitStunSerial); // first frame must not replay a stun from before the bind

            if (_visualRoot != null) _visualRoot.SetActive(true);
            if (_teamRing != null) _teamRing.SetActive(true);
            if (_hpBar != null) _hpBar.gameObject.SetActive(true);

            transform.position = SimWorld.ToWorld(combatant.Position, _simToWorldScale);
            // Start facing the other side (team 0 → sim +X, team 1 → sim −X) instead of the prefab's north (V2 smoke).
            transform.rotation = Quaternion.LookRotation(
                SimWorld.ToWorld(new SimVec2(combatant.TeamId == 0 ? 1f : -1f, 0f), 1f), Vector3.up);
            if (_teamRing != null)
            {
                // Per-team disc height: overlapping rings of the two teams z-fought (red/blue flicker).
                Vector3 p = _teamRing.transform.localPosition;
                _teamRing.transform.localPosition = new Vector3(p.x, combatant.TeamId == 0 ? AllyRingHeight : EnemyRingHeight, p.z);
            }

            // Cached assets (boot preload) make this resolve in the same call: model appears, capsule hides.
            if (_model == null) _model = gameObject.AddComponent<HeroModel>(); // Bind before Awake (inactive prefab)
            if (_statusVfx == null) _statusVfx = gameObject.AddComponent<StatusVfxView>();
            _statusVfx.Init(_vfx, SkillCatalogOrNull(), _statusVfxHeight);
            if (_tacticVfx == null) _tacticVfx = gameObject.AddComponent<TacticVfxView>();
            _tacticVfx.Init(_hpBar, ctx.FloatingText != null ? ctx.FloatingText.Font : null, ctx.CrownSprite,
                ctx.RetreatSprite, combatant.TeamId, _teamRing);
            if (_statusIcons == null) _statusIcons = gameObject.AddComponent<StatusIconRowView>();
            _statusIcons.Init(_hpBar != null ? _hpBar.transform as RectTransform : null, ctx.StatusIconSprites);
            _tacticDeadSeen = -1;
            _retreatLook = false;

            // Skills §13.1: the two slots' base skill ids pick this hero's per-skill clips (0 = empty slot).
            _model.Request(ctx.Assets, combatant.CharacterId, _modelAnchor, _visualRoot,
                BaseSkillIdOf(combatant, HeroCombatant.GeneticSkillIndex),
                BaseSkillIdOf(combatant, HeroCombatant.ClassSkillIndex));
        }

        private static int BaseSkillIdOf(HeroCombatant combatant, int slotIndex)
        {
            SkillState[] skills = combatant.Skills;
            SkillDef def = skills != null && slotIndex < skills.Length ? skills[slotIndex].Def : null;
            return def != null ? def.BaseSkillId : 0;
        }

        // Boot-preloaded catalog (cache lookup only — never starts a load, so a missing catalog warns once at boot).
        private SkillVisualCatalog SkillCatalogOrNull()
        {
            if (_assets != null && _assets.TryGet(SkillVisualCatalog.Address, out SkillVisualCatalog catalog)) return catalog;
            return null;
        }

        // Team color: the ring under the feet (hero-visuals Q6) + the fallback capsule tint.
        public void SetBodyColor(Color color)
        {
            _baseColor = color;
            ApplyColor(color);
            ApplyRingColor(color);
            if (_tacticVfx != null) _tacticVfx.SetTeamColor(color); // the LastStand ring look returns to this
        }

        /// <summary>
        /// The HP bar's top-edge world position (null bar = false) — the TacticEdit name label is placed just above it
        /// in screen pixels (team-tactics §8.4). Read-only.
        /// </summary>
        public bool TryGetHpBarTopWorld(out Vector3 world)
        {
            bool has = _hpBar != null;
            world = has ? _hpBar.TopWorldPosition() : default;
            return has;
        }

        private void LateUpdate()
        {
            if (_combatant == null) return;

            float timeScale = _clock != null ? _clock.VisualTimeScale : 1f;
            _model.SetTimeScale(timeScale); // no-op when unchanged

            if (_hitFlashRemaining > 0f)
            {
                _hitFlashRemaining -= Time.deltaTime;
                if (_hitFlashRemaining <= 0f) EndFlash();
            }

            if (_isDead) return;

            // combat-baseline §12.2: every stun (re)start replays the Hit motion from the start, sized to the stun.
            // Polled like Position/HP (read-only sim state, hero-visuals §2 P2); HeroModel applies the dead/attack guards.
            if (_hitStun.Poll(_combatant.HitStunSerial)) _model.PlayStunHit(_combatant.HitStunDuration);

            ReconcileStatusAuras();
            ReconcileTacticMarkers();

            SimVec2 pos = _combatant.Position;
            Vector3 worldPos = SimWorld.ToWorld(pos, _simToWorldScale);
            // hero-roster §4.10: a Leap / Vault arc is view-only height, y += 4·H·p·(1−p) (sim has no height).
            // The HP bar follows worldPos below, so it rises with the hero.
            if (_combatant.IsAirborne)
            {
                float p = _combatant.AirborneProgress;
                worldPos.y += 4f * _airborneArcHeight * p * (1f - p);
            }
            transform.position = worldPos;

            SimVec2 delta = pos - _facingFrom;
            bool movedThisFrame = delta.SqrMagnitude() > 1e-6f;
            HeroCombatant facingTarget = _combatant.CurrentTarget;
            // combat-baseline §3.3: a backpedaling Retreat hero keeps facing its target (walks backward, Move clip
            // kept) instead of turning to the movement direction. Read-only sim flag (hero-visuals §2 P2).
            // A Vault in flight (no landing skill) also keeps facing the target it jumps away from (hero-roster §4.10).
            bool vaultFlight = _combatant.IsAirborne && _combatant.AirborneLandSkill == null;
            bool backpedalFacing = (_combatant.IsBackpedaling || vaultFlight) && facingTarget != null && facingTarget.IsAlive;
            if (movedThisFrame && backpedalFacing)
            {
                RotateTowardTarget(facingTarget, pos);
            }
            else if (movedThisFrame)
            {
                Vector3 worldDir = SimWorld.ToWorld(delta, 1f); // direction only — scale-independent
                worldDir.y = 0f;
                if (worldDir.sqrMagnitude > 1e-6f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(worldDir, Vector3.up);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot,
                        _turnSpeedDegPerSec * Time.deltaTime);
                }
            }
            _facingFrom = pos;

            // hero-visuals §6.5: hold Move briefly after the last step so a kiting hero doesn't flicker Idle<->Move.
            if (movedThisFrame) _moveHold = _moveHoldSeconds;
            else _moveHold -= Time.deltaTime * timeScale;
            _model.SetMoving(_moveHold > 0f);

            // Standing still (hold expired): turn toward the committed target so idle fighters — and the frozen
            // TacticEdit / round-end field — face each other (V2 smoke). Read-only sim state (§2 P2).
            if (_moveHold <= 0f && facingTarget != null && facingTarget.IsAlive)
            {
                RotateTowardTarget(facingTarget, pos);
            }

            if (_hpBar != null)
            {
                float ratio = _combatant.Stats.MaxHp > 0f ? _combatant.CurrentHp / _combatant.Stats.MaxHp : 0f;
                _hpBar.SetFill(ratio);
                _hpBar.transform.position = worldPos + Vector3.up * _hpBarHeightOffset;
            }
        }

        // Smooth turn toward a living target (turn-speed capped) — shared by the standing-still facing and the
        // backpedal facing (combat-baseline §3.3).
        private void RotateTowardTarget(HeroCombatant target, SimVec2 pos)
        {
            Vector3 toTarget = SimWorld.ToWorld(target.Position - pos, 1f);
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 1e-6f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation,
                    Quaternion.LookRotation(toTarget, Vector3.up), _turnSpeedDegPerSec * Time.deltaTime);
            }
        }

        // ISimObserver-driven discrete moment (hero-visuals §6.6) — the attacker side, from OnAttackStarted (launch).
        // Snap-faces the target (a stationary shooter gets no delta-based rotation) and triggers the alternating
        // attack motion, then (ranged: flightSeconds > 0) launches the cosmetic projectile — regardless of hit/evade (§9).
        public void ShowAttack(HeroView target, float flightSeconds)
        {
            if (_isDead) return;

            if (target != null)
            {
                Vector3 dir = target.transform.position - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            }
            _model.PlayAttack();

            if (flightSeconds > 0f && _projectiles != null && target != null)
            {
                // Launch from the weapon hand when the catalog names one (V3 smoke), else body center + height.
                Vector3 muzzle = _model.TryGetMuzzle(out Vector3 hand) ? hand : transform.position + Vector3.up * _muzzleHeight;
                _projectiles.Launch(_combatant.CharacterId, muzzle,
                    target.transform, Vector3.up * _impactHeight, flightSeconds);
            }
        }

        // ISimObserver-driven discrete moment (spec §6.1/§14.2, hero-visuals §6.7) — the target side, from
        // OnAttackResolved: fires on every RESOLVED attack (hit/crit/evade alike) — melee in the launch tick,
        // ranged at the impact tick. A fizzled projectile (target already dead) or one discarded at round end
        // never fires it (combat-projectile §4/§7).
        // combat-baseline §12.2: this path no longer triggers the Hit MOTION — only the tint flash (and Dodge / MISS on
        // an evade). The Hit motion's single source is the stun serial polled in LateUpdate.
        public void ShowHit(in AttackResult result) => ShowHit(in result, false);

        /// <param name="fullyAbsorbed">
        /// A shield took the whole hit (no HP lost, "흡수" shown): no red flash, which would contradict the popup
        /// (the sim gives no stun either, so no Hit motion — combat-baseline §12.1). Ignored for an evade.
        /// </param>
        public void ShowHit(in AttackResult result, bool fullyAbsorbed)
        {
            if (!result.Evaded && fullyAbsorbed) return;

            if (result.Evaded)
            {
                _model.PlayDodge();
                ShowText(FloatingTextKind.Miss, FloatingTextRules.MissText, 0f); // skills §13.2 — basic and skill evades alike
                return;
            }

            _hitFlashRemaining = _hitFlashSeconds;
            _model.SetTint(_hitFlashColor);
            ApplyColor(_hitFlashColor);
            // No _model.PlayHit() here (combat-baseline §12.2) — the motion comes from HitStunSerial.
            // The damage number is NOT shown here: it needs the real HP loss (OnDamageTaken), which
            // MatchViewObserver pairs with this event and passes to ShowDamageNumber (one event = one number).
        }

        // ── Skills (spec §13) — discrete moments from MatchViewObserver's ISkillObserver calls ──

        /// <summary>
        /// OnSkillCast, the caster side: snap-face the primary target, the slot's cast animation, the skill name
        /// above the head, a cast burst, then by delivery — a flying projectile (flightSeconds &gt; 0, to the
        /// target's last position even if it dies on the way) or the instant area ring / impact burst.
        /// Placeholder VFX only (catalog VFX references stay empty until real assets exist, spec §17 Q9).
        /// </summary>
        public void ShowSkillCast(SkillSlotKind kind, SkillDef skill, HeroView primaryTarget, float flightSeconds)
        {
            if (_isDead || skill == null) return;

            if (primaryTarget != null && primaryTarget != this)
            {
                Vector3 dir = primaryTarget.transform.position - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            }
            _model.PlaySkill(kind);
            ShowText(FloatingTextKind.SkillName, skill.DisplayName, _skillNameExtraHeight);

            SkillVisualCatalog catalog = SkillCatalogOrNull();
            Color color = SkillVisualCatalog.ResolveColor(catalog, skill.Id);
            float vfxScale = SkillVisualCatalog.ResolveScale(catalog, skill);
            Vector3 feet = transform.position;
            PlayVfx(PlaceholderVfxKind.Burst, feet + Vector3.up * _muzzleHeight, color, vfxScale);

            bool projectile = flightSeconds > 0f && primaryTarget != null;
            if (projectile)
            {
                if (_projectiles != null)
                {
                    Vector3 muzzle = _model.TryGetMuzzle(out Vector3 hand) ? hand : feet + Vector3.up * _muzzleHeight;
                    _projectiles.LaunchSkill(_combatant.CharacterId, muzzle, primaryTarget.transform,
                        Vector3.up * _impactHeight, flightSeconds);
                }
                return; // area ring + impact burst come with OnSkillDetonated
            }

            if (skill.Radius > 0f)
            {
                // Instant area: centred on the caster or on the primary target (same rule as the sim).
                Vector3 center = skill.RadiusCenter == RadiusCenter.Caster || primaryTarget == null
                    ? feet : primaryTarget.transform.position;
                PlayVfx(PlaceholderVfxKind.Ring, center + Vector3.up * 0.05f, color, skill.Radius * _simToWorldScale);
            }
            else if (primaryTarget != null && primaryTarget != this)
            {
                PlayVfx(PlaceholderVfxKind.Burst, primaryTarget.transform.position + Vector3.up * _impactHeight, color, vfxScale);
            }
        }

        /// <summary>OnSkillDetonated: the impact VFX at the sim's center (always, even for a dead primary target).</summary>
        public void ShowDetonation(SkillDef skill, SimVec2 center)
        {
            if (skill == null) return;
            SkillVisualCatalog catalog = SkillCatalogOrNull();
            Color color = SkillVisualCatalog.ResolveColor(catalog, skill.Id);
            float vfxScale = SkillVisualCatalog.ResolveScale(catalog, skill);
            Vector3 world = SimWorld.ToWorld(center, _simToWorldScale);

            PlayVfx(PlaceholderVfxKind.Burst, world + Vector3.up * _impactHeight, color, vfxScale);
            if (skill.Radius > 0f)
            {
                PlayVfx(PlaceholderVfxKind.Ring, world + Vector3.up * 0.05f, color, skill.Radius * _simToWorldScale);
            }
        }

        /// <summary>The one number of one damage event (kind decided by FloatingTextRules.DecideDamage).</summary>
        public void ShowDamageNumber(FloatingTextKind kind, float shownDamage) => ShowDamageNumber(kind, shownDamage, 0f, 0f);

        /// <summary>
        /// Damage number. <paramref name="shownDamage"/> = S (applied damage − shield absorbed, skills §13.2). The per-target
        /// bonus is split off as an orange "+N" beside it (deck-leader §8.3.2): <paramref name="bonusDamage"/> =
        /// AttackResult.BonusDamage (0 for DoT / no bonus), <paramref name="finalDamage"/> = AttackResult.Damage.
        /// Only basic / skill numbers split.
        /// </summary>
        public void ShowDamageNumber(FloatingTextKind kind, float shownDamage, float bonusDamage, float finalDamage)
        {
            if (kind == FloatingTextKind.None) return;
            if (_floatingText == null) return;
            float main = shownDamage;
            string bonusText = null;
            if (bonusDamage > 0f && FloatingTextRules.SplitsBonus(kind))
            {
                FloatingTextRules.SplitDamage(shownDamage, bonusDamage, finalDamage, out main, out float bonus);
                if (bonus > 0f) bonusText = FloatingTextRules.FormatBonus(bonus);
            }
            _floatingText.ShowDamage(kind, FloatingTextRules.Format(kind, main), bonusText,
                transform.position + Vector3.up * _floatingTextHeight);
        }

        /// <summary>OnLeaderProc: the proc text ("수호" / "쿨다운↓") over this hero (deck-leader §8.3.1). Other types show nothing.</summary>
        public void ShowLeaderProc(LeaderEffectType type)
        {
            FloatingTextKind kind = FloatingTextRules.DecideLeaderProc(type);
            if (kind == FloatingTextKind.None) return;
            ShowText(kind, FloatingTextRules.LeaderProcText(type), 0f);
        }

        /// <summary>OnHealed: green "+N" (skipped when nothing was restored).</summary>
        public void ShowHeal(float amount)
        {
            if (!FloatingTextRules.ShouldShowHeal(amount)) return;
            ShowText(FloatingTextKind.Heal, FloatingTextRules.Format(FloatingTextKind.Heal, amount), 0f);
        }

        // Skills §13.5: auras follow the combatant's read-only status state (an aura stays while ANY status of its
        // kind remains). Only while a round runs — between rounds the sim is frozen, so auras are off, and the next
        // round's reset (no events) is picked up here too. Allocation-free; never writes sim state.
        private void ReconcileStatusAuras()
        {
            if (_statusVfx == null) return;
            bool running = _clock == null || _clock.State == MatchState.RoundInProgress;
            if (running) _statusVfx.SetCatalog(SkillCatalogOrNull());
            _statusVfx.Reconcile(running ? StatusVfxView.ComputeMask(_combatant) : 0u);
        }

        // team-tactics §9: markers follow read-only state, shown ONLY while a round runs (frozen TacticEdit / RoundEnd keep
        // the last round's CurrentTarget). Tactics + leaders are read LIVE from the controller (MatchSetup) every frame —
        // no cached copy, so a TacticEdit change shows from the next round. Allocation-free; never writes sim state.
        // No clock (debug / tests) = off: the markers need the match context.
        private void ReconcileTacticMarkers()
        {
            if (_tacticVfx == null) return;
            bool running = _clock != null && _clock.State == MatchState.RoundInProgress;
            if (!running)
            {
                _tacticDeadSeen = -1; // the next running frame is a first draw (ring only, no burst)
                _tacticVfx.ClearAll(); // §9 running-only: also cuts a burst still flashing at round end (review M3)
                if (_statusIcons != null) _statusIcons.ClearAll();
                SetRetreatLook(false);
                return;
            }

            int team = _combatant.TeamId;
            ReconcileStatusIcons(team);
            int enemy = 1 - team;
            TeamTactics foe = _clock.TacticsOf(enemy);
            HeroCombatant foeLeader = TacticVfxRules.FindLeader(_clock.TeamOf(enemy), in foe);
            bool focus = TacticVfxRules.IsFocusMarked(true, foeLeader, _combatant);
            bool retreat = TacticVfxRules.IsRetreating(true, _combatant);

            int dead = TacticVfxRules.CountDead(_clock.TeamOf(team));
            int level = TacticVfxRules.AuraLevel(true, _clock.TacticsOf(team).Op, _combatant.IsAlive, dead); // LastStand ring level
            bool burst = TacticVfxRules.ShouldBurst(_tacticDeadSeen, dead, level);
            _tacticDeadSeen = dead;

            Color attackerColor = enemy == 0 ? MatchLauncher.Team0Color : MatchLauncher.Team1Color;
            // §9.1: the leader crown shows on BOTH teams' leaders (any Op), running rounds only.
            TeamTactics own = _clock.TacticsOf(team);
            bool crown = TacticVfxRules.ShowsCrown(true, TacticVfxRules.IsTeamLeader(_combatant, in own), _combatant);
            _tacticVfx.Reconcile(new TacticVfxFrame(focus, attackerColor, retreat, level, burst, crown),
                Time.unscaledTime, Time.unscaledDeltaTime);
            SetRetreatLook(retreat);
        }

        // team-tactics §9.2: status icon row. The side is rebuilt from the LIVE tactics (leader resolved from the current
        // roster; the sim's round-start "dead leader = null" differs only for a dead leader, whose own row is hidden
        // anyway). Same helpers as the sim's DamageMul via TeamTacticRules (given SUM, taken PRODUCT — §4/§9.2
        // 2026-11-25); allocation-free, read-only.
        private void ReconcileStatusIcons(int team)
        {
            if (_statusIcons == null) return;
            TeamTactics own = _clock.TacticsOf(team);
            IReadOnlyList<HeroCombatant> roster = _clock.TeamOf(team);
            var side = new TacticSide(own.Move, own.Op, TacticVfxRules.FindLeader(roster, in own));
            TeamTacticTuning tuning = _clock.TacticTuning;
            // deck-leader §8.3.1: the leader terms use the sim's round LeaderSide + tick-start clock (same inputs as the sim).
            LeaderSide lead = _clock.RoundLeaderSide(team);
            // hero-roster §10.6 — the opposing leader's mark raises the marked hero's taken product.
            LeaderSide foeLead = _clock.RoundLeaderSide(1 - team);
            HeroCombatant foeMark = _clock.RoundLeaderMark(1 - team);
            _statusIcons.Reconcile(StatusIconRules.ComputeMask(true, _combatant, in side, in lead, in foeLead, foeMark,
                _clock.RoundTickStartElapsed, _clock.AllCombatants, in tuning));
        }

        // Preserve "translucent" (§9): while retreating the model is dimmed through the rest tint. A running hit flash wins
        // until it ends (EndFlash restores the rest tint).
        private static readonly Color RetreatTint = new Color(0.6f, 0.6f, 0.7f, 0.5f); // TODO: alpha needs a transparent material (art)

        private void SetRetreatLook(bool on)
        {
            if (on == _retreatLook) return;
            _retreatLook = on;
            if (_hitFlashRemaining <= 0f) ApplyRestTint();
        }

        private void ApplyRestTint()
        {
            _model.SetTint(_retreatLook ? RetreatTint : Color.white);
            ApplyColor(_retreatLook ? _baseColor * RetreatTint : _baseColor);
        }

        /// <summary>Death: all auras off. (Live auras are reconciled from the combatant's status state in LateUpdate.)</summary>
        public void ClearStatusVisuals()
        {
            if (_statusVfx != null) _statusVfx.ClearAll();
            if (_tacticVfx != null) _tacticVfx.ClearAll();
            if (_statusIcons != null) _statusIcons.ClearAll();
        }

        private void ShowText(FloatingTextKind kind, string text, float extraHeight)
        {
            if (_floatingText == null) return;
            _floatingText.Show(kind, text, transform.position + Vector3.up * (_floatingTextHeight + extraHeight));
        }

        /// <summary>
        /// OnSkillMoved (hero-roster §4.10), the mover side. Only Blink needs a discrete moment: the sim position
        /// already jumped, so draw a vanish burst at the old spot and an appear burst at the new one (placeholder
        /// purple-black), and snap-face the target — the delta-based turn would face the blink direction instead.
        /// Leap / Vault are drawn by the per-frame arc in LateUpdate.
        /// </summary>
        public void ShowMoved(SkillMoveKind kind, SimVec2 from, SimVec2 to, HeroCombatant faceTarget)
        {
            if (_isDead || kind != SkillMoveKind.Blink) return;

            Color color = new Color(0.35f, 0.1f, 0.5f); // TODO(real VFX, skills Q11)
            PlayVfx(PlaceholderVfxKind.Burst, SimWorld.ToWorld(from, _simToWorldScale) + Vector3.up * _impactHeight, color, 1f);
            PlayVfx(PlaceholderVfxKind.Burst, SimWorld.ToWorld(to, _simToWorldScale) + Vector3.up * _impactHeight, color, 1f);

            _facingFrom = _combatant.Position; // swallow the teleport delta (no turn toward the jump direction)
            if (faceTarget != null && faceTarget != _combatant)
            {
                Vector3 dir = SimWorld.ToWorld(faceTarget.Position - to, 1f);
                dir.y = 0f;
                if (dir.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            }
        }

        private void PlayVfx(PlaceholderVfxKind kind, Vector3 position, Color color, float scale)
        {
            if (_vfx != null) _vfx.PlayAt(kind, position, color, scale);
        }

        // Idempotent (spec §7.2) — safe to call more than once (e.g. it is
        // already dead going into a new round; no revival in v1). The corpse stays (hero-visuals Q4).
        public void PlayDeath()
        {
            _isDead = true;
            _model.SetDead();
            ClearStatusVisuals(); // no OnStatusEnded fires on death (skills §9.2); tactic markers off too
            _retreatLook = false; // a corpse is not dimmed by the retreat look
            if (_hpBar != null) _hpBar.gameObject.SetActive(false);
            if (_teamRing != null) _teamRing.SetActive(false);
            // No model (fallback capsule): old behavior, hide it. With a model the corpse stays on screen.
            if (!_model.HasModel && _visualRoot != null) _visualRoot.SetActive(false);
            EndFlash(); // a killing hit must not leave a red corpse
        }

        // Flash over: model back to its original texture (white), capsule back to the team color.
        private void EndFlash()
        {
            _hitFlashRemaining = 0f;
            ApplyRestTint(); // white / base colour, or the dimmed Preserve look while retreating
        }

        private void ApplyColor(Color color)
        {
            if (_bodyRenderer == null) return;

            _propertyBlock ??= new MaterialPropertyBlock();
            _bodyRenderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(BaseColorId, color);
            _bodyRenderer.SetPropertyBlock(_propertyBlock);
        }

        private void ApplyRingColor(Color color)
        {
            if (_teamRingRenderer == null) return;

            _ringBlock ??= new MaterialPropertyBlock();
            _teamRingRenderer.GetPropertyBlock(_ringBlock);
            _ringBlock.SetColor(BaseColorId, color);
            _teamRingRenderer.SetPropertyBlock(_ringBlock);
        }
    }
}
