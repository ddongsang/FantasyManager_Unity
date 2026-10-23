using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FantasyManager.Core;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// hero-visuals §8 — FormationPawn color states on the capsule fallback (unchanged behaviour) and on the
    /// 3D model (white / grey multiply / darkened), driven through InitWithKeys + a fake IAssetService.
    /// The pawn is built in code; its [SerializeField] slots are wired through SerializedObject.
    /// </summary>
    public class FormationPawnTests
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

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
                if (!Deferred)
                {
                    onLoaded(_cache.TryGetValue(k, out UnityEngine.Object cached) ? cached as T : null); // miss = null
                    return;
                }
                if (!_inflight.TryGetValue(k, out var list)) _inflight[k] = list = new List<Action<UnityEngine.Object>>();
                list.Add(o => onLoaded(o as T));
            }

            public void Finish(string key)
            {
                _cache.TryGetValue(key, out UnityEngine.Object asset);
                var list = _inflight[key];
                _inflight.Remove(key);
                foreach (var cb in list) cb(asset);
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
        private FormationPawn _pawn;
        private GameObject _capsule;
        private GameObject _teamRing;
        private Transform _anchor;

        [SetUp]
        public void SetUp()
        {
            _assets = new FakeAssets();

            var model = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            model.name = "FakeModel";
            _assets.Put("model", model);
            _assets.Put("aoc", Track(new AnimatorOverrideController(Track(MakeBaseController()))));

            var host = Track(new GameObject("Pawn"));
            _capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            _capsule.transform.SetParent(host.transform);
            _anchor = new GameObject("ModelAnchor").transform;
            _anchor.SetParent(host.transform);
            _teamRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _teamRing.transform.SetParent(host.transform);

            _pawn = host.AddComponent<FormationPawn>();
            var so = new SerializedObject(_pawn);
            so.FindProperty("_body").objectReferenceValue = _capsule.GetComponent<Renderer>();
            so.FindProperty("_modelAnchor").objectReferenceValue = _anchor;
            so.FindProperty("_teamRing").objectReferenceValue = _teamRing;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object o in _made) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            _made.Clear();
        }

        private T Track<T>(T o) where T : UnityEngine.Object
        {
            _made.Add(o);
            return o;
        }

        // An override with no base controller makes Unity log an Error on assignment (see HeroModelTests).
        private static UnityEditor.Animations.AnimatorController MakeBaseController()
        {
            var ac = new UnityEditor.Animations.AnimatorController { name = "AC_PawnTest" };
            ac.AddLayer("Base Layer");
            ac.AddParameter(HeroModel.ParamMoving, AnimatorControllerParameterType.Bool);
            ac.AddParameter(HeroModel.ParamDead, AnimatorControllerParameterType.Bool);
            UnityEditor.Animations.AnimatorStateMachine sm = ac.layers[0].stateMachine;
            sm.AddState("Idle");
            sm.AddState(HeroModel.StateDeath);
            return ac;
        }

        private static HeroVisualKeys Keys() => new HeroVisualKeys("model", "aoc", null, null, 1f);

        private static Color ColorOf(Renderer r)
        {
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            return block.GetColor(BaseColorId);
        }

        private Renderer ModelRenderer() => _anchor.GetComponentInChildren<Renderer>();

        private static void AssertColor(Color expected, Color actual)
        {
            Assert.AreEqual(expected.r, actual.r, 1e-4f);
            Assert.AreEqual(expected.g, actual.g, 1e-4f);
            Assert.AreEqual(expected.b, actual.b, 1e-4f);
            Assert.AreEqual(expected.a, actual.a, 1e-4f);
        }

        // ── Capsule fallback: unchanged behaviour ──

        [Test]
        public void Capsule_NoCatalog_KeepsClassColor_DimAndInvalid()
        {
            LogAssert.Expect(LogType.Warning, new Regex("HeroModel: keeping capsule"));
            Color cls = new Color(0.8f, 0.2f, 0.2f);
            _pawn.Init("h1", 7, cls, _assets, enemy: false); // fake returns null for the catalog

            Renderer body = _capsule.GetComponent<Renderer>();
            Assert.IsTrue(_capsule.activeSelf);
            Assert.IsFalse(_pawn.GetComponent<HeroModel>().HasModel);
            AssertColor(cls, ColorOf(body));

            _pawn.SetDimmed(true);
            AssertColor(Color.Lerp(cls, Color.grey, 0.6f), ColorOf(body));

            _pawn.SetDropInvalid(true);
            Color dim = Color.Lerp(cls, Color.grey, 0.6f);
            Color grey = new Color(dim.grayscale, dim.grayscale, dim.grayscale, 1f);
            Color expected = Color.Lerp(dim, grey, 0.5f) * 0.6f;
            expected.a = 0.4f;
            AssertColor(expected, ColorOf(body));
        }

        [Test]
        public void Capsule_NullAssets_DoesNotThrow_AndHasHeroId()
        {
            LogAssert.Expect(LogType.Warning, new Regex("HeroModel: keeping capsule"));
            _pawn.Init("h2", 1, Color.green, null, enemy: true);
            Assert.AreEqual("h2", _pawn.HeroId);
            Assert.IsTrue(_capsule.activeSelf);
        }

        // ── Model path ──

        [Test]
        public void Model_DefaultTintWhite_CapsuleHidden_ClassColorNotApplied()
        {
            _pawn.InitWithKeys("h3", Keys(), new Color(0.8f, 0.2f, 0.2f), _assets, enemy: false);

            Assert.IsTrue(_pawn.GetComponent<HeroModel>().HasModel);
            Assert.IsFalse(_capsule.activeSelf);
            AssertColor(Color.white, ColorOf(ModelRenderer()));
        }

        [Test]
        public void Model_DimmedIsGreyMultiply_InvalidIsDarker()
        {
            _pawn.InitWithKeys("h4", Keys(), Color.red, _assets, enemy: false);
            Renderer r = ModelRenderer();

            _pawn.SetDimmed(true);
            Color dim = Color.Lerp(Color.white, Color.grey, 0.6f);
            AssertColor(dim, ColorOf(r));

            _pawn.SetDropInvalid(true);
            Color invalid = ColorOf(r);
            Assert.Less(invalid.r, dim.r);
            Assert.AreEqual(1f, invalid.a, 1e-4f);

            _pawn.SetDropInvalid(false);
            _pawn.SetDimmed(false);
            AssertColor(Color.white, ColorOf(r));
        }

        [Test]
        public void Model_ArrivingLate_AppliesCurrentDimState()
        {
            _assets.Deferred = true;
            _pawn.InitWithKeys("h5", Keys(), Color.red, _assets, enemy: false);
            _pawn.SetDimmed(true); // while the capsule is still showing
            Assert.IsTrue(_capsule.activeSelf);

            _assets.Finish("model");
            _assets.Finish("aoc");

            Assert.IsFalse(_capsule.activeSelf);
            AssertColor(Color.Lerp(Color.white, Color.grey, 0.6f), ColorOf(ModelRenderer()));
        }

        // ── Team ring ──

        [Test]
        public void TeamRing_AllyBlue_EnemyRed()
        {
            LogAssert.Expect(LogType.Warning, new Regex("HeroModel: keeping capsule"));
            Renderer ring = _teamRing.GetComponent<Renderer>();

            _pawn.Init("h6", 1, Color.grey, _assets, enemy: false);
            AssertColor(new Color(0.25f, 0.55f, 1f), ColorOf(ring));

            _pawn.Init("h6", 1, Color.grey, _assets, enemy: true);
            AssertColor(new Color(1f, 0.3f, 0.3f), ColorOf(ring));
        }

        [Test]
        public void NoTeamRingOrAnchor_DoesNotThrow()
        {
            var so = new SerializedObject(_pawn);
            so.FindProperty("_teamRing").objectReferenceValue = null;
            so.FindProperty("_modelAnchor").objectReferenceValue = null;
            so.ApplyModifiedPropertiesWithoutUndo();

            Assert.DoesNotThrow(() => _pawn.InitWithKeys("h7", Keys(), Color.grey, _assets, enemy: true));
            Assert.IsTrue(_pawn.GetComponent<HeroModel>().HasModel);
            Assert.AreSame(_pawn.transform, _pawn.GetComponent<HeroModel>().ModelInstance.transform.parent); // anchor falls back
        }
    }
}
