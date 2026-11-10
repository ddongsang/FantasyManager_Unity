using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Owns one 3D hero model (hero-visuals §4/§6/§7). Shared by HeroView (match) and, in V2, FormationPawn.
    /// Request() resolves the catalog entry and loads model + animator override + hand props through
    /// IAssetService; until everything arrives (or if it fails) the fallback capsule stays visible. Commands
    /// issued before the model exists (moving / dead / time scale / tint) are remembered and applied right
    /// after it appears (§7.2). Purely cosmetic: reads nothing from the sim, uses no random (§2 P2 — attack and
    /// dodge variants alternate deterministically).
    /// Created by HeroView.Awake (AddComponent) — keeps the prefab wiring unchanged.
    /// </summary>
    public class HeroModel : MonoBehaviour
    {
        // Animator contract of AC_Hero (§6.1). Names mirror HeroAnimatorBuilder (Editor asmdef cannot be
        // referenced from here); HeroAnimatorBuilderTests asserts both sides agree.
        public const string ParamMoving = "Moving";
        public const string ParamAttack = "Attack";
        public const string ParamAttack2 = "Attack2";
        public const string ParamHit = "Hit";
        public const string ParamDodgeL = "DodgeL";
        public const string ParamDodgeR = "DodgeR";
        public const string ParamDead = "Dead";
        public const string StateDeath = "Death";
        public const string TagAttack = "Attack";
        public const string TagReact = "React";
        // State names of AC_Hero used by the hit-stun cut (combat-baseline §12.2). They mirror the literal state
        // names HeroAnimatorBuilder.BuildController creates ("Hit", "Move").
        public const string StateHit = "Hit";
        public const string StateMove = "Move";
        // combat-baseline §13: basic-attack state names (skill states share TagAttack, so identity is by name) and
        // the float speed parameters + Hit clip name, mirroring HeroAnimatorBuilder.
        public const string StateAttack = "Attack";
        public const string StateAttack2 = "Attack2";
        public const string ParamAttackSpeed = "AttackSpeed";
        public const string ParamHitSpeed = "HitSpeed";
        public const string HitClipName = "Hit_A";

        // Skills §13.1 — the two skill trigger/state pairs and the placeholder clip each state holds in the base
        // controller (an AOC overrides by ORIGINAL clip, so each placeholder must be used by exactly one state).
        public const string ParamSkillGenetic = "SkillGenetic";
        public const string ParamSkillClass = "SkillClass";
        public const string GeneticSkillBaseClipName = "Melee_Unarmed_Attack_Kick";
        public const string ClassSkillBaseClipName = "Melee_Unarmed_Attack_Punch_A";

        private static readonly int SkillGeneticHash = Animator.StringToHash(ParamSkillGenetic);
        private static readonly int SkillClassHash = Animator.StringToHash(ParamSkillClass);
        private static readonly int MovingHash = Animator.StringToHash(ParamMoving);
        private static readonly int AttackHash = Animator.StringToHash(ParamAttack);
        private static readonly int Attack2Hash = Animator.StringToHash(ParamAttack2);
        private static readonly int HitHash = Animator.StringToHash(ParamHit);
        private static readonly int DodgeLHash = Animator.StringToHash(ParamDodgeL);
        private static readonly int DodgeRHash = Animator.StringToHash(ParamDodgeR);
        private static readonly int DeadHash = Animator.StringToHash(ParamDead);
        private static readonly int DeathStateHash = Animator.StringToHash(StateDeath);
        private static readonly int HitStateHash = Animator.StringToHash(StateHit);
        private static readonly int MoveStateHash = Animator.StringToHash(StateMove);
        private static readonly int AttackStateHash = Animator.StringToHash(StateAttack);
        private static readonly int Attack2StateHash = Animator.StringToHash(StateAttack2);
        private static readonly int AttackSpeedHash = Animator.StringToHash(ParamAttackSpeed);
        private static readonly int HitSpeedHash = Animator.StringToHash(ParamHitSpeed);
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private const string RightHandName = "handslot.r";
        private const string LeftHandName = "handslot.l";

        [Tooltip("Min visual seconds between two Hit/Dodge reactions (hero-visuals §6.7). TODO tune.")]
        [SerializeField] private float _hitReactMinInterval = 0.3f;
        [Tooltip("Visual seconds after an Attack trigger during which Hit/Dodge are skipped — covers the frames before " +
                 "the Animator has actually entered the Attack state (V1 review H1). TODO tune.")]
        [SerializeField] private float _attackReactGuard = 0.2f;
        [Tooltip("Blend into Move when a stun-driven Hit is cut short because the hero walks again (combat-baseline §12.2). TODO tune.")]
        [SerializeField] private float _stunCutBlendSeconds = 0.1f;

        // Request state
        private IAssetService _assets;
        private Transform _anchor;
        private GameObject _fallback;
        private int _characterId;
        private int _requestToken;     // stale-callback guard for repeated Request calls
        private bool _warned;          // Warn once per HeroModel
        private int _pending;
        private GameObject _modelAsset;
        private AnimatorOverrideController _controllerAsset;
        private GameObject _rightPropAsset;
        private GameObject _leftPropAsset;
        private int _geneticSkillBaseId;   // 0 = no skill override (formation stage / empty slot)
        private int _classSkillBaseId;
        private AnimatorOverrideController _skillAoc; // runtime clone, owned here (Destroy on re-spawn / OnDestroy)
        private bool _hasSkillTriggers;    // the spawned Animator really has the two skill triggers
        private bool _warnedSkillParams;
        private float _scale = 1f;
        private Vector3 _rightPropEuler;
        private Vector3 _leftPropEuler;

        // Spawned model
        private GameObject _instance;
        private MuzzleHand _muzzleHand;
        private Transform _muzzle; // hand slot of the spawned model, cached in Spawn (null = body fallback)
        private Animator _animator;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;

        // Remembered state (applied on spawn)
        private bool _moving;
        private bool _dead;
        private float _timeScale = 1f;
        private Color _tint = Color.white;     // runtime tint (hit flash, formation dim) — SetTint
        private bool _hasTint;
        private Color _baseTint = Color.white; // catalog tint (skills §11.3) — multiplied under every runtime tint

        // Visual clock: advances by deltaTime x animation speed so the Hit throttle follows the match speed (§6.7).
        private float _visualClock;
        private float _lastReactTime = float.NegativeInfinity;
        private float _attackGuardUntil = float.NegativeInfinity;
        private bool _nextAttackIsSecond;
        private bool _nextDodgeIsRight;

        // Stun-driven Hit (combat-baseline §12.2, ⏸Q5 → "cut to locomotion"): after a stun Hit fired, once the stun
        // window is over (visual clock) and the hero walks again while the Animator is still in Hit, blend to Move.
        private bool _stunCutPending;
        private float _stunEndsAt;
        private bool _stunStatesChecked;
        private bool _hasStunStates; // the spawned controller really has the Hit / Move states (test fixtures may not)

        // Basic-attack cut (combat-baseline §13.3 C): set when an Attack/Attack2 fires; Update blends a still-running
        // basic attack to Move once the hero walks again (mode permitting). Cleared when the attack state is left.
        private bool _attackCutPending;

        // Speed parameters (§13.3 B / §13.5), resolved once per spawn. Missing params (animators not rebuilt) = ignored.
        private bool _hasAttackSpeed;
        private bool _hasHitSpeed;
        private float _hitClipLength; // 0 = unknown -> no Hit speed scaling

        // EditMode seam: the Animator cannot be observed without a player loop.
        internal int LastTriggerHash { get; private set; }
        internal int TriggerCount { get; private set; }
        internal bool HasAttackSpeedParam => _hasAttackSpeed;
        internal bool HasHitSpeedParam => _hasHitSpeed;
        internal float HitClipLength => _hitClipLength;
        internal float LastAttackSpeedSet { get; private set; } = float.NaN; // NaN = never set
        internal float LastHitSpeedSet { get; private set; } = float.NaN;

        /// <summary>The per-hero runtime AOC clone, or null when this hero uses the class AOC as is (EditMode seam).</summary>
        internal AnimatorOverrideController SkillOverrideController => _skillAoc;

        /// <summary>True once the model is instantiated (capsule hidden).</summary>
        public bool HasModel => _instance != null;
        public GameObject ModelInstance => _instance;

        /// <summary>
        /// World position of the catalog's muzzle hand slot (hero-visuals §9) — false when the entry has
        /// MuzzleHand None, there is no model yet, or the slot is missing; the caller then uses its body fallback.
        /// </summary>
        public bool TryGetMuzzle(out Vector3 position)
        {
            if (_muzzle != null)
            {
                position = _muzzle.position;
                return true;
            }
            position = default;
            return false;
        }
        public bool IsDead => _dead;

        /// <summary>
        /// Catalog route (§7.2): catalog (cached after boot preload) → entry for <paramref name="characterId"/> →
        /// <see cref="RequestKeys"/>. Missing catalog / entry: Warn once, capsule stays.
        /// </summary>
        public void Request(IAssetService assets, int characterId, Transform anchor, GameObject fallbackCapsule,
            int geneticSkillBaseId = 0, int classSkillBaseId = 0)
        {
            _geneticSkillBaseId = geneticSkillBaseId;
            _classSkillBaseId = classSkillBaseId;
            _characterId = characterId;
            _assets = assets;
            _anchor = anchor;
            _fallback = fallbackCapsule;
            int token = ++_requestToken;

            if (assets == null)
            {
                WarnOnce("no asset service");
                return;
            }

            assets.Load<HeroVisualCatalog>(HeroVisualCatalog.Address, catalog =>
            {
                if (this == null || token != _requestToken) return; // destroyed / superseded while loading
                HeroVisualEntry entry = catalog != null ? catalog.Find(characterId) : null;
                if (entry == null)
                {
                    WarnOnce(catalog == null ? "catalog not loaded" : "no catalog entry");
                    return;
                }
                BeginLoad(entry.ToKeys(), token);
            });
        }

        /// <summary>Key route (internal: EditMode tests drive it with string keys and a fake IAssetService).</summary>
        internal void RequestKeys(IAssetService assets, HeroVisualKeys keys, Transform anchor, GameObject fallbackCapsule,
            int characterId = 0, int geneticSkillBaseId = 0, int classSkillBaseId = 0)
        {
            _geneticSkillBaseId = geneticSkillBaseId;
            _classSkillBaseId = classSkillBaseId;
            _characterId = characterId;
            _assets = assets;
            _anchor = anchor;
            _fallback = fallbackCapsule;
            int token = ++_requestToken;

            if (assets == null)
            {
                WarnOnce("no asset service");
                return;
            }
            BeginLoad(keys, token);
        }

        private void BeginLoad(HeroVisualKeys keys, int token)
        {
            if (!keys.IsUsable)
            {
                WarnOnce("entry has no model or animator");
                return;
            }

            _scale = keys.Scale > 0f ? keys.Scale : 1f;
            _rightPropEuler = keys.RightPropEuler;
            _leftPropEuler = keys.LeftPropEuler;
            _muzzleHand = keys.Muzzle;
            _baseTint = keys.Tint;
            _modelAsset = null;
            _controllerAsset = null;
            _rightPropAsset = null;
            _leftPropAsset = null;
            // Count first: a cached key invokes its callback synchronously inside Load.
            _pending = 2 + (keys.RightProp != null ? 1 : 0) + (keys.LeftProp != null ? 1 : 0);

            _assets.Load<GameObject>(keys.Model, g => OnLoaded(token, () => _modelAsset = g));
            _assets.Load<AnimatorOverrideController>(keys.Animator, c => OnLoaded(token, () => _controllerAsset = c));
            if (keys.RightProp != null) _assets.Load<GameObject>(keys.RightProp, g => OnLoaded(token, () => _rightPropAsset = g));
            if (keys.LeftProp != null) _assets.Load<GameObject>(keys.LeftProp, g => OnLoaded(token, () => _leftPropAsset = g));
        }

        private void OnLoaded(int token, System.Action store)
        {
            if (this == null || token != _requestToken) return; // Unity-null guard (hero-visuals §4.1)
            store();
            if (--_pending > 0) return;

            if (_modelAsset == null || _controllerAsset == null)
            {
                WarnOnce("model or animator failed to load");
                return;
            }

            // Cosmetic only: a failure here must never propagate into HeroView.Bind / MatchLauncher.SpawnTeam
            // (cached loads call back synchronously) and abort the battle start (V1 review M2).
            try
            {
                Spawn();
            }
            catch (System.Exception e)
            {
                Log.Error($"HeroModel: spawning the model for characterId={_characterId} failed — keeping capsule. {e}");
                if (_instance != null) DestroyObject(_instance);
                _instance = null;
                _animator = null;
                _renderers = null;
                DestroySkillController();
                if (_fallback != null) _fallback.SetActive(true);
            }
        }

        private void Spawn()
        {
            if (_instance != null)
            {
                _instance.SetActive(false); // re-Request: hide now (Destroy is end-of-frame) — no double render (M4)
                DestroyObject(_instance); // Destroy in play, DestroyImmediate in EditMode (tests)
            }

            Transform parent = _anchor != null ? _anchor : transform;
            _instance = Instantiate(_modelAsset, parent);
            Transform t = _instance.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one * _scale;

            if (!_instance.TryGetComponent(out _animator)) _animator = _instance.AddComponent<Animator>();
            // Previous clone (re-Request) goes first: its old instance is already hidden/destroyed above.
            DestroySkillController();
            _skillAoc = BuildSkillController(_controllerAsset);
            _animator.runtimeAnimatorController = _skillAoc != null ? _skillAoc : _controllerAsset;
            _animator.applyRootMotion = false; // the view moves the transform (sim position), never the clip
            _hasSkillTriggers = HasParameter(_animator, SkillGeneticHash) && HasParameter(_animator, SkillClassHash);
            _stunStatesChecked = false; // resolved lazily on the first cut check (HasState needs an initialised Animator)
            _stunCutPending = false;
            _attackCutPending = false;
            ResolveSpeedSupport();

            AttachProp(_rightPropAsset, RightHandName, _rightPropEuler);
            AttachProp(_leftPropAsset, LeftHandName, _leftPropEuler);
            _muzzle = _muzzleHand == MuzzleHand.Right ? FindDeep(t, RightHandName)
                : _muzzleHand == MuzzleHand.Left ? FindDeep(t, LeftHandName)
                : null;

            _renderers = _instance.GetComponentsInChildren<Renderer>(true); // after props, once (not a hot path)
            if (_fallback != null) _fallback.SetActive(false);

            ApplyRememberedState();
        }

        private void AttachProp(GameObject propAsset, string handName, Vector3 localEuler)
        {
            if (propAsset == null) return;
            Transform hand = FindDeep(_instance.transform, handName);
            if (hand == null)
            {
                WarnOnce($"hand slot '{handName}' not found");
                return;
            }
            GameObject prop = Instantiate(propAsset, hand);
            prop.transform.localPosition = Vector3.zero;
            prop.transform.localRotation = Quaternion.Euler(localEuler); // catalog per-entry fix (e.g. bow string side)
        }

        private static Transform FindDeep(Transform root, string name)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child.name == name) return child;
                Transform nested = FindDeep(child, name);
                if (nested != null) return nested;
            }
            return null;
        }

        private void ApplyRememberedState()
        {
            _animator.speed = _timeScale;
            _animator.SetBool(MovingHash, _moving);
            if (_dead)
            {
                _animator.SetBool(DeadHash, true);
                _animator.Play(DeathStateHash, 0, 1f); // already dead when the model arrived: jump to the last frame (§7.2)
            }
            if (_hasTint || _baseTint != Color.white) ApplyTint(_tint);
        }

        // Once per spawn (allocation here is fine): which speed params the controller has, and the Hit clip length.
        private void ResolveSpeedSupport()
        {
            _hasAttackSpeed = HasParameter(_animator, AttackSpeedHash);
            _hasHitSpeed = HasParameter(_animator, HitSpeedHash);
            _hitClipLength = 0f;
            LastAttackSpeedSet = float.NaN;
            LastHitSpeedSet = float.NaN;
            RuntimeAnimatorController rac = _animator.runtimeAnimatorController;
            if (rac == null) return;
            AnimationClip[] clips = rac.animationClips; // AOC returns the effective (overridden) clips; Hit is not overridden
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null && clips[i].name == HitClipName)
                {
                    _hitClipLength = clips[i].length;
                    break;
                }
            }
        }

        private void EnsureStunStates()
        {
            if (_stunStatesChecked) return;
            _stunStatesChecked = true;
            _hasStunStates = _animator.HasState(0, HitStateHash) && _animator.HasState(0, MoveStateHash);
        }

        private void Update()
        {
            _visualClock += Time.deltaTime * _timeScale;
            if (_stunCutPending) UpdateStunCut();
            if (_attackCutPending) UpdateAttackCut();
        }

        // combat-baseline §13.3 C: a basic attack motion is longer than the sim move lock. Once the hero walks again
        // (_moving, i.e. the lock is over) while the Animator still plays Attack/Attack2, blend to Move so it does not
        // slide. Standing heroes finish the swing. Not inside the attack-trigger guard window (the AnyState -> Attack
        // transition must take over first). One state query per frame only while pending and moving; no allocation.
        private void UpdateAttackCut()
        {
            if (_animator == null || _dead)
            {
                _attackCutPending = false;
                return;
            }
            if (!_moving) return;
            if (_visualClock < _attackGuardUntil) return;
            if (!AttackMotionSettings.UsesCut(AttackMotionSettings.Mode)) return; // mode may be switched back on in Play

            EnsureStunStates();
            if (!_hasStunStates)
            {
                _attackCutPending = false;
                return;
            }

            // In a transition the NEXT state decides: Attack → Hit/Dodge/skill (the §13.4 tail interrupt) must not be
            // overridden by a crossfade to Move — the current state still reads Attack during that 0.05 s blend
            // (review 2026-11-10 MED-1). Only an incoming basic attack (self re-entry) keeps the cut pending.
            bool inAttack = _animator.IsInTransition(0)
                ? IsBasicAttack(_animator.GetNextAnimatorStateInfo(0))
                : IsBasicAttack(_animator.GetCurrentAnimatorStateInfo(0));
            if (!inAttack)
            {
                _attackCutPending = false; // attack over / replaced (skill, hit, dodge, death)
                return;
            }

            _attackCutPending = false;
            _animator.CrossFadeInFixedTime(MoveStateHash, AttackMotionSettings.CutBlendSeconds, 0);
        }

        private static bool IsBasicAttack(AnimatorStateInfo info) =>
            info.shortNameHash == AttackStateHash || info.shortNameHash == Attack2StateHash;

        // combat-baseline §12.2 (⏸Q5 → cut): AC_Hero has no Hit speed parameter, so the Hit clip keeps its natural
        // length. Once the stun window is over, a hero that walks again must not keep playing Hit (it would slide):
        // blend straight to Move. A hero that stays put finishes the clip (no slide). Ends when Hit is left.
        // No allocation; one state query per frame only while a stun Hit is pending.
        private void UpdateStunCut()
        {
            if (_animator == null || _dead)
            {
                _stunCutPending = false;
                return;
            }
            if (_visualClock < _stunEndsAt) return; // still stunned — the Hit motion is correct

            EnsureStunStates();
            if (!_hasStunStates)
            {
                _stunCutPending = false;
                return;
            }

            bool inHit = _animator.GetCurrentAnimatorStateInfo(0).shortNameHash == HitStateHash
                || (_animator.IsInTransition(0) && _animator.GetNextAnimatorStateInfo(0).shortNameHash == HitStateHash);
            if (!inHit)
            {
                _stunCutPending = false; // Hit already over / replaced (attack, dodge, death)
                return;
            }
            if (!_moving) return; // standing still: let the clip finish; re-checked if the hero starts walking
            // An Attack trigger fired this frame/guard window: let the AnyState → Attack transition take over instead
            // of crossfading to Move (a crossfade would delay the attack motion up to the blend time — review 2026-11-10).
            if (_visualClock < _attackGuardUntil) return;

            _stunCutPending = false;
            _animator.ResetTrigger(HitHash);
            _animator.CrossFadeInFixedTime(MoveStateHash, _stunCutBlendSeconds, 0);
        }

        // ── Commands (cosmetic; before the model exists they only record state) ──

        public void SetMoving(bool moving)
        {
            if (_moving == moving) return;
            _moving = moving;
            if (_animator != null) _animator.SetBool(MovingHash, moving);
        }

        public void SetTimeScale(float scale)
        {
            if (_timeScale == scale) return;
            _timeScale = scale;
            if (_animator != null) _animator.speed = scale;
        }

        /// <summary>Attack trigger; alternates Attack / Attack2 deterministically (§6.4). No-op before the model exists.</summary>
        public void PlayAttack()
        {
            if (_animator == null || _dead) return;
            // A reaction queued earlier this frame must not cut the attack once the Animator evaluates (H1).
            _animator.ResetTrigger(HitHash);
            _animator.ResetTrigger(DodgeLHash);
            _animator.ResetTrigger(DodgeRHash);
            _attackGuardUntil = _visualClock + _attackReactGuard;
            if (_hasAttackSpeed)
            {
                // §13.3 B: set before the trigger so the state starts at this speed (1 when SpeedUp is not in the mode).
                float speed = AttackMotionSettings.AttackSpeedFor(AttackMotionSettings.Mode, AttackMotionSettings.AttackSpeedMul);
                LastAttackSpeedSet = speed;
                _animator.SetFloat(AttackSpeedHash, speed);
            }
            _attackCutPending = true;
            Fire(_nextAttackIsSecond ? Attack2Hash : AttackHash);
            _nextAttackIsSecond = !_nextAttackIsSecond;
        }

        /// <summary>
        /// Throttled Hit reaction with the §6.7 guards. Returns true when the trigger fired. The match no longer
        /// calls this (Hit's single source is the stun serial → <see cref="PlayStunHit(float)"/>, combat-baseline §12.2);
        /// kept for non-sim callers / tests.
        /// </summary>
        public bool PlayHit() => PlayHit(_visualClock);

        internal bool PlayHit(float now)
        {
            if (!CanReact(now)) return false;
            _lastReactTime = now;
            SetHitSpeed(1f); // non-stun Hit plays at its natural speed
            Fire(HitHash);
            return true;
        }

        /// <summary>
        /// Stun-driven Hit (combat-baseline §12.2) — the ONLY Hit motion source in a match (HeroView, on a
        /// HitStunSerial change). Skipped when dead or attacking (same guards as §6.7) but NOT throttled by
        /// HitReactMinInterval: every stun (re)start plays Hit again from the start (the Any State → Hit transition
        /// re-enters itself, so the trigger restarts it even mid-Hit). The clip is not shortened; once
        /// <paramref name="stunSeconds"/> of visual time pass, Update cuts a still-running Hit to Move as soon as
        /// the hero walks (⏸Q5). Returns true when the trigger fired.
        /// </summary>
        public bool PlayStunHit(float stunSeconds) => PlayStunHit(stunSeconds, _visualClock);

        internal bool PlayStunHit(float stunSeconds, float now)
        {
            if (!CanReactIgnoringInterval()) return false;
            _lastReactTime = now; // a Dodge right after still respects the shared throttle
            _stunEndsAt = now + (stunSeconds > 0f ? stunSeconds : 0f);
            _stunCutPending = true;
            // §13.5: play Hit faster so the motion fits the stun window (clip length / stun, 1..HitSpeedMax).
            if (_hasHitSpeed && _hitClipLength > 0f)
                SetHitSpeed(AttackMotionSettings.HitSpeedFor(_hitClipLength, stunSeconds, AttackMotionSettings.HitSpeedMax));
            Fire(HitHash);
            return true;
        }

        private void SetHitSpeed(float speed)
        {
            if (!_hasHitSpeed) return;
            LastHitSpeedSet = speed;
            _animator.SetFloat(HitSpeedHash, speed);
        }

        /// <summary>Dodge reaction (DodgeL / DodgeR alternate) with the same guards as Hit. Returns true when fired.</summary>
        public bool PlayDodge() => PlayDodge(_visualClock);

        internal bool PlayDodge(float now)
        {
            if (!CanReact(now)) return false;
            _lastReactTime = now;
            Fire(_nextDodgeIsRight ? DodgeRHash : DodgeLHash);
            _nextDodgeIsRight = !_nextDodgeIsRight;
            return true;
        }

        // §6.7: skip when dead, while attacking, or within HitReactMinInterval of the last reaction. "Attacking" =
        // an Attack trigger fired within _attackReactGuard (the Animator has not evaluated it yet — same-frame
        // mutual attacks, review H1), the current state is Attack-tagged, or a transition INTO Attack is blending.
        private bool CanReact(float now) => CanReactIgnoringInterval() && now - _lastReactTime >= _hitReactMinInterval;

        // Dead / attacking guards only (the stun Hit skips the interval, combat-baseline §12.2).
        private bool CanReactIgnoringInterval()
        {
            if (_animator == null || _dead) return false;
            if (_visualClock < _attackGuardUntil) return false;
            if (BlocksReaction(_animator.GetCurrentAnimatorStateInfo(0))) return false;
            if (_animator.IsInTransition(0) && BlocksReaction(_animator.GetNextAnimatorStateInfo(0))) return false;
            return true;
        }

        // Attack-tagged states shield against Hit/Dodge. Skill states always do; a basic Attack/Attack2 only until
        // its normalized time reaches AttackProtectFraction (combat-baseline §13.4) — the finishing tail can be cut.
        private static bool BlocksReaction(AnimatorStateInfo info)
        {
            if (!info.IsTag(TagAttack)) return false;
            if (!IsBasicAttack(info)) return true;
            return AttackMotionSettings.IsAttackProtected(info.normalizedTime, AttackMotionSettings.AttackProtectFraction);
        }

        /// <summary>Idempotent. Corpse stays (Q4): Death plays and holds its last frame.</summary>
        public void SetDead()
        {
            if (_dead) return;
            _dead = true;
            if (_animator != null) _animator.SetBool(DeadHash, true);
        }

        /// <summary>
        /// Multiplies the base color of every renderer via MaterialPropertyBlock (§7.3); white = original (or the
        /// catalog tint when the entry has one — the runtime tint is composed on top of it).
        /// </summary>
        public void SetTint(Color color)
        {
            _tint = color;
            _hasTint = true;
            if (_renderers != null) ApplyTint(color);
        }

        /// <summary>Effective _BaseColor = runtime tint x catalog tint (component-wise). Pure — EditMode-testable.</summary>
        internal static Color ComposeTint(Color runtime, Color catalogTint) => runtime * catalogTint;

        private void ApplyTint(Color runtimeColor)
        {
            Color color = ComposeTint(runtimeColor, _baseTint);
            _block ??= new MaterialPropertyBlock();
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor(BaseColorId, color);
                r.SetPropertyBlock(_block);
            }
        }

        /// <summary>
        /// Skill cast motion (skills §13.1): the SkillGenetic / SkillClass trigger by the slot the sim reports
        /// (OnSkillCast.kind). Same guards as an attack — pending reactions are cancelled so a Hit queued this
        /// frame cannot cut the cast, and reactions are skipped for a moment (H1). No-op before the model exists,
        /// when dead, or when the base controller was not rebuilt yet (Warn once).
        /// </summary>
        public void PlaySkill(SkillSlotKind kind)
        {
            if (_animator == null || _dead) return;
            if (!_hasSkillTriggers)
            {
                if (!_warnedSkillParams)
                {
                    _warnedSkillParams = true;
                    Log.Warn("HeroModel: the animator has no SkillGenetic/SkillClass triggers — run " +
                        "FantasyManager/Art/Build Hero Animators. Skill casts play no motion.");
                }
                return;
            }
            _animator.ResetTrigger(HitHash);
            _animator.ResetTrigger(DodgeLHash);
            _animator.ResetTrigger(DodgeRHash);
            _attackGuardUntil = _visualClock + _attackReactGuard;
            Fire(SkillTriggerHashFor(kind));
        }

        // ── Per-hero skill clips (skills §13.1) ──────────────────────────

        /// <summary>Trigger parameter name of a skill slot — pure, EditMode-testable.</summary>
        internal static string SkillParamFor(SkillSlotKind kind) =>
            kind == SkillSlotKind.Genetic ? ParamSkillGenetic : ParamSkillClass;

        internal static int SkillTriggerHashFor(SkillSlotKind kind) =>
            kind == SkillSlotKind.Genetic ? SkillGeneticHash : SkillClassHash;

        /// <summary>
        /// Applies the two skill clips to an overrides list (from AnimatorOverrideController.GetOverrides): the
        /// entry whose ORIGINAL clip is the genetic / class placeholder gets that slot's clip. A null clip
        /// leaves the placeholder as it is. Returns true when anything changed. Pure — EditMode-testable.
        /// </summary>
        internal static bool ApplySkillClips(List<KeyValuePair<AnimationClip, AnimationClip>> overrides,
            AnimationClip geneticClip, AnimationClip classClip)
        {
            if (overrides == null) return false;
            bool changed = false;
            for (int i = 0; i < overrides.Count; i++)
            {
                AnimationClip original = overrides[i].Key;
                if (original == null) continue;

                AnimationClip replacement = null;
                if (geneticClip != null && original.name == GeneticSkillBaseClipName) replacement = geneticClip;
                else if (classClip != null && original.name == ClassSkillBaseClipName) replacement = classClip;
                if (replacement == null) continue;

                overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(original, replacement);
                changed = true;
            }
            return changed;
        }

        // Clone of the class AOC with this hero's skill clips, or null (= keep the class AOC as is): formation
        // stage (no skill ids), no catalog yet, or neither slot has a clip. Built from the class AOC's BASE
        // controller with the class overrides copied in, so no AOC-of-AOC nesting is relied on.
        private AnimatorOverrideController BuildSkillController(AnimatorOverrideController classAoc)
        {
            if (classAoc == null || (_geneticSkillBaseId == 0 && _classSkillBaseId == 0)) return null;
            if (_assets == null || !_assets.TryGet(SkillVisualCatalog.Address, out SkillVisualCatalog catalog) || catalog == null)
                return null;

            AnimationClip geneticClip = ClipOf(catalog, _geneticSkillBaseId);
            AnimationClip classClip = ClipOf(catalog, _classSkillBaseId);
            if (geneticClip == null && classClip == null) return null;
            if (classAoc.runtimeAnimatorController == null) return null;

            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>(classAoc.overridesCount); // spawn-time, once per hero
            classAoc.GetOverrides(overrides);
            if (!ApplySkillClips(overrides, geneticClip, classClip)) return null;

            var clone = new AnimatorOverrideController(classAoc.runtimeAnimatorController)
            {
                name = classAoc.name + "_Skills(runtime)",
            };
            clone.ApplyOverrides(overrides);
            return clone;
        }

        private static AnimationClip ClipOf(SkillVisualCatalog catalog, int baseSkillId)
        {
            if (baseSkillId == 0) return null;
            SkillVisualEntry entry = catalog.Find(baseSkillId); // enhanced ids resolve to their base entry
            return entry != null ? entry.SkillClip : null;
        }

        private void DestroySkillController()
        {
            if (_skillAoc == null) return;
            DestroyObject(_skillAoc);
            _skillAoc = null;
        }

        private static bool HasParameter(Animator animator, int hash)
        {
            for (int i = 0; i < animator.parameterCount; i++)
            {
                if (animator.GetParameter(i).nameHash == hash) return true;
            }
            return false;
        }

        // The clone is a UnityEngine.Object that nothing else owns -> destroy it with the model (no leak).
        private void OnDestroy() => DestroySkillController();

        private static void DestroyObject(Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        private void Fire(int triggerHash)
        {
            LastTriggerHash = triggerHash;
            TriggerCount++;
            _animator.SetTrigger(triggerHash);
        }

        private void WarnOnce(string reason)
        {
            if (_warned) return;
            _warned = true;
            Log.Warn($"HeroModel: keeping capsule for characterId={_characterId} — {reason}.");
        }

        internal static int AttackTriggerHash => AttackHash;
        internal static int Attack2TriggerHash => Attack2Hash;
        internal static int HitTriggerHash => HitHash;
        internal static int DodgeLTriggerHash => DodgeLHash;
        internal static int DodgeRTriggerHash => DodgeRHash;
    }
}
