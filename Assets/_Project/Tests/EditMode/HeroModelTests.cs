using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// hero-visuals §4/§6/§7 — HeroModel driven through the plain-key seam (RequestKeys) and a fake
    /// IAssetService, so no Addressables types are involved. The override wraps an in-memory AnimatorController
    /// (MakeBaseController); the Animator does not run without a player loop, so the trigger seam
    /// (LastTriggerHash / TriggerCount) is asserted instead of animator state.
    /// </summary>
    public class HeroModelTests
    {
        private sealed class FakeAssets : IAssetService
        {
            private readonly Dictionary<string, UnityEngine.Object> _cache = new Dictionary<string, UnityEngine.Object>();
            private readonly Dictionary<string, List<Action<UnityEngine.Object>>> _inflight =
                new Dictionary<string, List<Action<UnityEngine.Object>>>();
            public bool Deferred;

            public void Put(string key, UnityEngine.Object asset) => _cache[key] = asset;

            public void Load<T>(object key, Action<T> onLoaded) where T : UnityEngine.Object
            {
                string k = key.ToString();
                if (_cache.TryGetValue(k, out UnityEngine.Object cached) && !Deferred)
                {
                    onLoaded(cached as T);
                    return;
                }
                if (!Deferred)
                {
                    onLoaded(null); // sync miss = failure
                    return;
                }
                if (!_inflight.TryGetValue(k, out var list)) _inflight[k] = list = new List<Action<UnityEngine.Object>>();
                list.Add(o => onLoaded(o as T));
            }

            // Completes a deferred key with the registered asset (or null = failure when none registered / forceFail).
            public void Finish(string key, bool fail = false)
            {
                _cache.TryGetValue(key, out UnityEngine.Object asset);
                var list = _inflight[key];
                _inflight.Remove(key);
                foreach (var cb in list) cb(fail ? null : asset);
            }

            public bool TryGet<T>(object key, out T asset) where T : UnityEngine.Object
            {
                asset = _cache.TryGetValue(key.ToString(), out var o) ? o as T : null;
                return asset != null;
            }

            public void Preload(IReadOnlyList<object> keys, Action onComplete) => onComplete?.Invoke();
        }

        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
        private FakeAssets _assets;
        private GameObject _anchor;
        private GameObject _capsule;
        private HeroModel _model;
        private GameObject _modelPrefab;

        [SetUp]
        public void SetUp()
        {
            AttackMotionSettings.ResetToDefaults();
            _assets = new FakeAssets();
            _anchor = Track(new GameObject("Anchor"));
            _capsule = Track(new GameObject("Capsule"));
            _model = Track(new GameObject("Host")).AddComponent<HeroModel>();

            // Fake KayKit model: root -> Armature -> Hips -> handslot.r ; root -> handslot.l ; one renderer.
            _modelPrefab = Track(new GameObject("FakeModel"));
            Transform armature = new GameObject("Armature").transform;
            armature.SetParent(_modelPrefab.transform);
            Transform hips = new GameObject("Hips").transform;
            hips.SetParent(armature);
            new GameObject("handslot.r").transform.SetParent(hips);
            new GameObject("handslot.l").transform.SetParent(_modelPrefab.transform);
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(_modelPrefab.transform);
            _assets.Put("model", _modelPrefab);
            _assets.Put("aoc", Track(new AnimatorOverrideController(Track(MakeBaseController()))));
            _assets.Put("rprop", Track(new GameObject("axe")));
            _assets.Put("lprop", Track(new GameObject("shield")));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object o in _made) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            _made.Clear();
            AttackMotionSettings.ResetToDefaults(); // static settings must not leak into other fixtures
        }

        private T Track<T>(T o) where T : UnityEngine.Object
        {
            _made.Add(o);
            return o;
        }

        // In-memory stand-in for AC_Hero (§6.1 params + a Death state). An override with no base controller makes
        // Unity log an Error on assignment, so the fixture needs a real one.
        private UnityEditor.Animations.AnimatorController MakeBaseController()
        {
            var ac = new UnityEditor.Animations.AnimatorController { name = "AC_HeroTest" };
            ac.AddLayer("Base Layer");
            ac.AddParameter(HeroModel.ParamMoving, AnimatorControllerParameterType.Bool);
            ac.AddParameter(HeroModel.ParamDead, AnimatorControllerParameterType.Bool);
            ac.AddParameter(HeroModel.ParamAttack, AnimatorControllerParameterType.Trigger);
            ac.AddParameter(HeroModel.ParamAttack2, AnimatorControllerParameterType.Trigger);
            ac.AddParameter(HeroModel.ParamHit, AnimatorControllerParameterType.Trigger);
            ac.AddParameter(HeroModel.ParamDodgeL, AnimatorControllerParameterType.Trigger);
            ac.AddParameter(HeroModel.ParamDodgeR, AnimatorControllerParameterType.Trigger);
            UnityEditor.Animations.AnimatorStateMachine sm = ac.layers[0].stateMachine;
            // combat-baseline §13: float speed params + a Hit state holding a 0.67 s clip (HeroModel finds it by name).
            ac.AddParameter(new AnimatorControllerParameter
            {
                name = HeroModel.ParamAttackSpeed, type = AnimatorControllerParameterType.Float, defaultFloat = 1f,
            });
            ac.AddParameter(new AnimatorControllerParameter
            {
                name = HeroModel.ParamHitSpeed, type = AnimatorControllerParameterType.Float, defaultFloat = 1f,
            });
            sm.AddState("Idle");
            sm.AddState(HeroModel.StateDeath);
            var hitClip = Track(new AnimationClip { name = HeroModel.HitClipName });
            hitClip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 0.67f, 1f));
            sm.AddState(HeroModel.StateHit).motion = hitClip;
            return ac;
        }

        private static HeroVisualKeys Keys(bool props = false, float scale = 1f) =>
            new HeroVisualKeys("model", "aoc", props ? "rprop" : null, props ? "lprop" : null, scale);

        private void Request(HeroVisualKeys keys) => _model.RequestKeys(_assets, keys, _anchor.transform, _capsule, 5);

        [Test]
        public void Cached_ModelAppearsImmediately_UnderAnchor_CapsuleHidden()
        {
            Request(Keys(scale: 1.5f));

            Assert.IsTrue(_model.HasModel);
            Assert.AreSame(_anchor.transform, _model.ModelInstance.transform.parent);
            Assert.AreEqual(1.5f, _model.ModelInstance.transform.localScale.x, 1e-5f);
            Assert.IsFalse(_capsule.activeSelf);
            Assert.IsNotNull(_model.ModelInstance.GetComponent<Animator>());
            Assert.IsFalse(_model.ModelInstance.GetComponent<Animator>().applyRootMotion);
        }

        [Test]
        public void Deferred_CapsuleShownUntilEverythingLoaded()
        {
            _assets.Deferred = true;
            Request(Keys());

            Assert.IsFalse(_model.HasModel);
            Assert.IsTrue(_capsule.activeSelf);

            _assets.Finish("model");
            Assert.IsFalse(_model.HasModel, "animator override still missing");
            Assert.IsTrue(_capsule.activeSelf);

            _assets.Finish("aoc");
            Assert.IsTrue(_model.HasModel);
            Assert.IsFalse(_capsule.activeSelf);
        }

        [Test]
        public void ModelLoadFailure_KeepsCapsule_WarnsOnce()
        {
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("HeroModel: keeping capsule for characterId=5"));
            _assets.Deferred = true;
            Request(Keys());
            _assets.Finish("model", fail: true);
            _assets.Finish("aoc");

            Assert.IsFalse(_model.HasModel);
            Assert.IsTrue(_capsule.activeSelf);
        }

        [Test]
        public void KeysWithoutAnimator_KeepCapsule()
        {
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("keeping capsule"));
            _model.RequestKeys(_assets, new HeroVisualKeys("model", null, null, null, 1f), _anchor.transform, _capsule, 9);

            Assert.IsFalse(_model.HasModel);
            Assert.IsTrue(_capsule.activeSelf);
        }

        [Test]
        public void NullAssetService_KeepsCapsule()
        {
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("keeping capsule"));
            _model.Request(null, 1, _anchor.transform, _capsule);

            Assert.IsFalse(_model.HasModel);
            Assert.IsTrue(_capsule.activeSelf);
        }

        [Test]
        public void DestroyedBeforeCallback_DoesNothing_NoException()
        {
            _assets.Deferred = true;
            Request(Keys());
            _assets.Finish("model");
            UnityEngine.Object.DestroyImmediate(_model.gameObject);

            Assert.DoesNotThrow(() => _assets.Finish("aoc"));
            Assert.AreEqual(0, _anchor.transform.childCount, "no model spawned for a destroyed HeroModel");
            Assert.IsTrue(_capsule.activeSelf);
        }

        [Test]
        public void StateSetBeforeLoad_IsAppliedAfterModelAppears()
        {
            _assets.Deferred = true;
            Request(Keys());
            _model.SetMoving(true);
            _model.SetDead();
            _model.SetTimeScale(2f);
            _model.SetTint(new Color(1f, 0.5f, 0.5f));
            Assert.AreEqual(0, _model.TriggerCount);

            _assets.Finish("model");
            _assets.Finish("aoc");

            Assert.IsTrue(_model.HasModel);
            Assert.IsTrue(_model.IsDead);
            Assert.AreEqual(2f, _model.ModelInstance.GetComponent<Animator>().speed, 1e-5f);

            var block = new MaterialPropertyBlock();
            Renderer r = _model.ModelInstance.GetComponentInChildren<Renderer>();
            r.GetPropertyBlock(block);
            Assert.AreEqual(0.5f, block.GetColor("_BaseColor").g, 1e-5f);
        }

        private static float BaseColorOf(HeroModel model, out Color color)
        {
            var block = new MaterialPropertyBlock();
            model.ModelInstance.GetComponentInChildren<Renderer>().GetPropertyBlock(block);
            color = block.GetColor("_BaseColor");
            return color.g;
        }

        [Test]
        public void CatalogTint_AppliedOnSpawn_WithoutRuntimeTint()
        {
            var steel = new Color(0.55f, 0.6f, 0.7f);
            Request(new HeroVisualKeys("model", "aoc", null, null, 1f, tint: steel));

            BaseColorOf(_model, out Color c);
            Assert.AreEqual(steel.r, c.r, 1e-5f);
            Assert.AreEqual(steel.b, c.b, 1e-5f);
        }

        [Test]
        public void CatalogTint_ComposesUnderRuntimeTint_AndSurvivesWhiteRestore()
        {
            var steel = new Color(0.5f, 0.5f, 0.5f);
            Request(new HeroVisualKeys("model", "aoc", null, null, 1f, tint: steel));

            _model.SetTint(new Color(1f, 0.5f, 0.5f)); // hit flash
            BaseColorOf(_model, out Color flash);
            Assert.AreEqual(0.25f, flash.g, 1e-5f);

            _model.SetTint(Color.white); // flash ends — must return to the catalog tint, not pure white
            BaseColorOf(_model, out Color restored);
            Assert.AreEqual(0.5f, restored.g, 1e-5f);
        }

        [Test]
        public void DefaultKeysTint_IsWhite()
        {
            Assert.AreEqual(Color.white, new HeroVisualKeys("m", "a", null, null, 1f).Tint);
        }

        [Test]
        public void ComposeTint_IsComponentWise_AndResolveTint_TreatsUnsetAsWhite()
        {
            Color c = HeroModel.ComposeTint(new Color(1f, 0.5f, 1f), new Color(0.5f, 0.5f, 0.5f));
            Assert.AreEqual(0.5f, c.r, 1e-5f);
            Assert.AreEqual(0.25f, c.g, 1e-5f);

            Assert.AreEqual(Color.white, HeroVisualEntry.ResolveTint(default), "(0,0,0,0) = serialized before the field existed");
            Assert.AreEqual(new Color(0.2f, 0.3f, 0.4f, 1f), HeroVisualEntry.ResolveTint(new Color(0.2f, 0.3f, 0.4f, 1f)));
        }

        [Test]
        public void Props_AreParentedToHandSlotsByName()
        {
            Request(Keys(props: true));

            Transform right = FindByName(_model.ModelInstance.transform, "handslot.r");
            Transform left = FindByName(_model.ModelInstance.transform, "handslot.l");
            Assert.AreEqual(1, right.childCount);
            Assert.AreEqual(1, left.childCount);
            Assert.IsTrue(right.GetChild(0).name.StartsWith("axe"));
            Assert.IsTrue(left.GetChild(0).name.StartsWith("shield"));
        }

        [Test]
        public void PropWithMissingHandSlot_WarnsAndStillShowsModel()
        {
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("hand slot 'handslot.r' not found"));
            UnityEngine.Object.DestroyImmediate(FindByName(_modelPrefab.transform, "handslot.r").gameObject);

            Request(Keys(props: true));

            Assert.IsTrue(_model.HasModel);
        }

        [Test]
        public void Attack_BeforeModel_IsIgnored_AfterModel_Alternates()
        {
            _model.PlayAttack();
            Assert.AreEqual(0, _model.TriggerCount);

            Request(Keys());
            _model.PlayAttack();
            Assert.AreEqual(HeroModel.AttackTriggerHash, _model.LastTriggerHash);
            _model.PlayAttack();
            Assert.AreEqual(HeroModel.Attack2TriggerHash, _model.LastTriggerHash);
            _model.PlayAttack();
            Assert.AreEqual(HeroModel.AttackTriggerHash, _model.LastTriggerHash);
            Assert.AreEqual(3, _model.TriggerCount);
        }

        [Test]
        public void HitAndDodge_ThrottledByMinInterval_AndDodgeAlternates()
        {
            Request(Keys());

            Assert.IsTrue(_model.PlayHit(1f));
            Assert.AreEqual(HeroModel.HitTriggerHash, _model.LastTriggerHash);
            Assert.IsFalse(_model.PlayHit(1.1f), "within 0.3s of the last reaction");
            Assert.IsFalse(_model.PlayDodge(1.2f), "dodge shares the throttle");

            Assert.IsTrue(_model.PlayDodge(2f));
            Assert.AreEqual(HeroModel.DodgeLTriggerHash, _model.LastTriggerHash);
            Assert.IsTrue(_model.PlayDodge(3f));
            Assert.AreEqual(HeroModel.DodgeRTriggerHash, _model.LastTriggerHash);
        }

        // combat-baseline §12.2 — the stun-driven Hit is the match's only Hit motion source: never throttled by
        // HitReactMinInterval (every stun restart replays it), but still skipped when dead / attacking.
        [Test]
        public void StunHit_NotThrottledByMinInterval()
        {
            Request(Keys());

            Assert.IsTrue(_model.PlayHit(1f));
            Assert.IsTrue(_model.PlayStunHit(0.1f, 1.05f), "within 0.3s of the last reaction — still fires");
            Assert.IsTrue(_model.PlayStunHit(0.25f, 1.06f), "a restart fires again");
            Assert.AreEqual(HeroModel.HitTriggerHash, _model.LastTriggerHash);
            Assert.AreEqual(3, _model.TriggerCount);
        }

        [Test]
        public void StunHit_SkippedWhenDeadOrRightAfterAttack_OrBeforeModel()
        {
            Assert.IsFalse(_model.PlayStunHit(0.25f, 1f), "no model yet");

            Request(Keys());
            _model.PlayAttack();
            Assert.IsFalse(_model.PlayStunHit(0.25f, 10f), "does not cut the attack (§6.7 guard kept)");
            Assert.AreEqual(HeroModel.AttackTriggerHash, _model.LastTriggerHash);

            _model.SetDead();
            Assert.IsFalse(_model.PlayStunHit(0.25f, 20f));
            Assert.AreEqual(1, _model.TriggerCount);
        }

        [Test]
        public void HitStunWatcher_RequestsOncePerSerialChange()
        {
            var w = new HitStunWatcher();
            w.Reset(3); // bind: a stun from before the view existed must not fire

            Assert.IsFalse(w.Poll(3), "no change → no request");
            Assert.IsTrue(w.Poll(4), "change → one request");
            Assert.IsFalse(w.Poll(4), "same serial next frame → none");
            Assert.IsTrue(w.Poll(6), "two restarts within one frame → one request");
            Assert.IsFalse(w.Poll(6));
        }

        // ── combat-baseline §13 — attack motion fit ───────────────────────

        [TestCase(AttackMotionMode.None, 1f)]
        [TestCase(AttackMotionMode.CutToMove, 1f)]
        [TestCase(AttackMotionMode.SpeedUp, 1.3f)]
        [TestCase(AttackMotionMode.SpeedUpAndCut, 1.3f)]
        public void AttackSpeedFor_FollowsMode(AttackMotionMode mode, float expected)
        {
            Assert.AreEqual(expected, AttackMotionSettings.AttackSpeedFor(mode, 1.3f), 1e-6f);
        }

        [Test]
        public void AttackMotionSettings_DefaultsAndReset()
        {
            Assert.AreEqual(AttackMotionMode.CutToMove, AttackMotionSettings.Mode);
            Assert.AreEqual(1.3f, AttackMotionSettings.AttackSpeedMul);
            Assert.AreEqual(0.15f, AttackMotionSettings.CutBlendSeconds);
            Assert.AreEqual(0.45f, AttackMotionSettings.AttackProtectFraction);
            Assert.AreEqual(2f, AttackMotionSettings.HitSpeedMax);

            AttackMotionSettings.Mode = AttackMotionMode.SpeedUp;
            AttackMotionSettings.HitSpeedMax = 5f;
            AttackMotionSettings.ResetToDefaults();
            Assert.AreEqual(AttackMotionMode.CutToMove, AttackMotionSettings.Mode);
            Assert.AreEqual(2f, AttackMotionSettings.HitSpeedMax);
        }

        [Test]
        public void ModeFlags_SpeedUpAndCut()
        {
            Assert.IsFalse(AttackMotionSettings.UsesSpeedUp(AttackMotionMode.None));
            Assert.IsFalse(AttackMotionSettings.UsesCut(AttackMotionMode.None));
            Assert.IsTrue(AttackMotionSettings.UsesSpeedUp(AttackMotionMode.SpeedUp));
            Assert.IsFalse(AttackMotionSettings.UsesCut(AttackMotionMode.SpeedUp));
            Assert.IsFalse(AttackMotionSettings.UsesSpeedUp(AttackMotionMode.CutToMove));
            Assert.IsTrue(AttackMotionSettings.UsesCut(AttackMotionMode.CutToMove));
            Assert.IsTrue(AttackMotionSettings.UsesSpeedUp(AttackMotionMode.SpeedUpAndCut));
            Assert.IsTrue(AttackMotionSettings.UsesCut(AttackMotionMode.SpeedUpAndCut));
        }

        [Test]
        public void PlayAttack_SetsAttackSpeedByMode()
        {
            Request(Keys());
            Assert.IsTrue(_model.HasAttackSpeedParam, "fixture controller has the AttackSpeed float");

            AttackMotionSettings.Mode = AttackMotionMode.SpeedUpAndCut;
            _model.PlayAttack();
            Assert.AreEqual(1.3f, _model.LastAttackSpeedSet, 1e-6f);

            AttackMotionSettings.Mode = AttackMotionMode.CutToMove;
            _model.PlayAttack();
            Assert.AreEqual(1f, _model.LastAttackSpeedSet, 1e-6f, "mode without SpeedUp -> natural speed");

            AttackMotionSettings.Mode = AttackMotionMode.SpeedUp;
            AttackMotionSettings.AttackSpeedMul = 1.5f;
            _model.PlayAttack();
            Assert.AreEqual(1.5f, _model.LastAttackSpeedSet, 1e-6f);
        }

        [TestCase(0.67f, 0.25f, 2f, 2f)]    // 2.68 -> clamped to max
        [TestCase(0.67f, 0.5f, 2f, 1.34f)]  // within range
        [TestCase(0.67f, 1.0f, 2f, 1f)]     // stun longer than clip -> never slower than natural
        [TestCase(0.67f, 0.1f, 3f, 3f)]
        [TestCase(0f, 0.25f, 2f, 1f)]       // unknown clip length -> no scaling
        [TestCase(0.67f, 0f, 2f, 1f)]       // no stun window -> no scaling
        [TestCase(0.67f, 0.25f, 0.5f, 1f)]  // max below 1 is treated as 1
        public void HitSpeedFor_ClampsToOneAndMax(float clip, float stun, float max, float expected)
        {
            Assert.AreEqual(expected, AttackMotionSettings.HitSpeedFor(clip, stun, max), 1e-5f);
        }

        [Test]
        public void IsAttackProtected_OnlyBeforeFraction()
        {
            Assert.IsTrue(AttackMotionSettings.IsAttackProtected(0f, 0.45f));
            Assert.IsTrue(AttackMotionSettings.IsAttackProtected(0.44f, 0.45f));
            Assert.IsFalse(AttackMotionSettings.IsAttackProtected(0.45f, 0.45f), "at the fraction the tail can be cut");
            Assert.IsFalse(AttackMotionSettings.IsAttackProtected(0.9f, 0.45f));
            Assert.IsFalse(AttackMotionSettings.IsAttackProtected(0.1f, 0f), "fraction 0 = never protected");
        }

        [Test]
        public void StunHit_FindsHitClipLength_AndSetsHitSpeed()
        {
            Request(Keys());
            Assert.IsTrue(_model.HasHitSpeedParam);
            Assert.AreEqual(0.67f, _model.HitClipLength, 1e-3f, "found by clip name in the controller");

            Assert.IsTrue(_model.PlayStunHit(0.25f, 5f));
            Assert.AreEqual(2f, _model.LastHitSpeedSet, 1e-5f, "0.67 / 0.25 clamped to HitSpeedMax");
            Assert.IsTrue(_model.PlayStunHit(0.5f, 6f));
            Assert.AreEqual(0.67f / 0.5f, _model.LastHitSpeedSet, 1e-4f);

            Assert.IsTrue(_model.PlayHit(10f));
            Assert.AreEqual(1f, _model.LastHitSpeedSet, 1e-6f, "legacy non-stun Hit resets to natural speed");
        }

        [Test]
        public void Reactions_RightAfterAttackTrigger_AreSkipped()
        {
            Request(Keys());
            _model.PlayAttack(); // same frame as the incoming hit: Animator has not entered Attack yet (review H1)

            Assert.IsFalse(_model.PlayHit(10f));
            Assert.IsFalse(_model.PlayDodge(10f));
            Assert.AreEqual(HeroModel.AttackTriggerHash, _model.LastTriggerHash);
        }

        [Test]
        public void Reactions_AreSkippedWhenDead()
        {
            Request(Keys());
            _model.SetDead();
            _model.SetDead(); // idempotent

            Assert.IsFalse(_model.PlayHit(5f));
            Assert.IsFalse(_model.PlayDodge(6f));
            Assert.AreEqual(0, _model.TriggerCount);
        }

        [Test]
        public void Muzzle_RightHand_ReturnsHandSlotPosition()
        {
            Request(new HeroVisualKeys("model", "aoc", null, null, 1f, muzzle: MuzzleHand.Right));

            Transform hand = FindByName(_model.ModelInstance.transform, "handslot.r");
            hand.position = new Vector3(1f, 2f, 3f);
            Assert.IsTrue(_model.TryGetMuzzle(out Vector3 p));
            Assert.AreEqual(hand.position, p);
        }

        [Test]
        public void Muzzle_NoneOrNoModel_FallsBack()
        {
            Assert.IsFalse(_model.TryGetMuzzle(out _)); // nothing requested yet

            Request(Keys());
            Assert.IsFalse(_model.TryGetMuzzle(out _)); // MuzzleHand.None → caller uses the body fallback
        }

        private static Transform FindByName(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }
            return null;
        }
    }
}
