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
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private const string RightHandName = "handslot.r";
        private const string LeftHandName = "handslot.l";

        [Tooltip("Min visual seconds between two Hit/Dodge reactions (hero-visuals §6.7). TODO tune.")]
        [SerializeField] private float _hitReactMinInterval = 0.3f;
        [Tooltip("Visual seconds after an Attack trigger during which Hit/Dodge are skipped — covers the frames before " +
                 "the Animator has actually entered the Attack state (V1 review H1). TODO tune.")]
        [SerializeField] private float _attackReactGuard = 0.2f;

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

        // EditMode seam: the Animator cannot be observed without a player loop.
        internal int LastTriggerHash { get; private set; }
        internal int TriggerCount { get; private set; }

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

        private void Update()
        {
            _visualClock += Time.deltaTime * _timeScale;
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
            Fire(_nextAttackIsSecond ? Attack2Hash : AttackHash);
            _nextAttackIsSecond = !_nextAttackIsSecond;
        }

        /// <summary>Hit reaction with the §6.7 guards. Returns true when the trigger fired.</summary>
        public bool PlayHit() => PlayHit(_visualClock);

        internal bool PlayHit(float now)
        {
            if (!CanReact(now)) return false;
            _lastReactTime = now;
            Fire(HitHash);
            return true;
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
        private bool CanReact(float now)
        {
            if (_animator == null || _dead) return false;
            if (_visualClock < _attackGuardUntil) return false;
            if (_animator.GetCurrentAnimatorStateInfo(0).IsTag(TagAttack)) return false;
            if (_animator.IsInTransition(0) && _animator.GetNextAnimatorStateInfo(0).IsTag(TagAttack)) return false;
            return now - _lastReactTime >= _hitReactMinInterval;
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
