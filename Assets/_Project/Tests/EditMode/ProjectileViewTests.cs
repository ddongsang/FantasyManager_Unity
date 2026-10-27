using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>hero-visuals §9 — ProjectileMotion math + ProjectilePool launch/release with a fake IAssetService.</summary>
    public class ProjectileViewTests
    {
        private const string Guid32 = "0123456789abcdef0123456789abcdef";
        private const int ArcherId = 7;
        private const int WarriorId = 1;

        private sealed class FakeAssets : IAssetService
        {
            public readonly Dictionary<string, UnityEngine.Object> Cache = new Dictionary<string, UnityEngine.Object>();
            public readonly List<string> LoadRequests = new List<string>();

            public void Load<T>(object key, Action<T> onLoaded) where T : UnityEngine.Object
            {
                LoadRequests.Add(key.ToString());
                onLoaded?.Invoke(null); // warm-only in these tests: pretend it is still not available
            }

            public bool TryGet<T>(object key, out T asset) where T : UnityEngine.Object
            {
                asset = Cache.TryGetValue(key.ToString(), out var o) ? o as T : null;
                return asset != null;
            }

            public void Preload(IReadOnlyList<object> keys, Action onComplete) => onComplete?.Invoke();
        }

        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
        private FakeAssets _assets;
        private ProjectilePool _pool;
        private Transform _target;
        private GameObject _prefab;

        private T Track<T>(T o) where T : UnityEngine.Object
        {
            _made.Add(o);
            return o;
        }

        [SetUp]
        public void SetUp()
        {
            _assets = new FakeAssets();
            _pool = Track(new GameObject("Pool")).AddComponent<ProjectilePool>();
            _pool.Init(_assets, null);
            _target = Track(new GameObject("Target")).transform;
            _prefab = Track(new GameObject("ArrowPrefab"));
            _prefab.SetActive(true);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _made.Count - 1; i >= 0; i--)
            {
                if (_made[i] != null) UnityEngine.Object.DestroyImmediate(_made[i]);
            }
            _made.Clear();
        }

        // Catalog with two entries: ArcherId → Arrow (reference set to Guid32), WarriorId → None.
        private HeroVisualCatalog PutCatalog(bool withArrowRef)
        {
            var catalog = Track(ScriptableObject.CreateInstance<HeroVisualCatalog>());
            var so = new SerializedObject(catalog);
            SerializedProperty entries = so.FindProperty("_entries");
            entries.arraySize = 2;
            SetEntry(entries.GetArrayElementAtIndex(0), ArcherId, ProjectileKind.Arrow);
            SetEntry(entries.GetArrayElementAtIndex(1), WarriorId, ProjectileKind.None);
            if (withArrowRef) so.FindProperty("_arrowProjectile.m_AssetGUID").stringValue = Guid32;
            so.ApplyModifiedPropertiesWithoutUndo();
            _assets.Cache[HeroVisualCatalog.Address] = catalog;
            return catalog;
        }

        private static void SetEntry(SerializedProperty e, int id, ProjectileKind kind)
        {
            e.FindPropertyRelative("CharacterId").intValue = id;
            e.FindPropertyRelative("Projectile").enumValueIndex = (int)kind;
            e.FindPropertyRelative("ModelScale").floatValue = 1f;
        }

        private ProjectileView Launch(int characterId) =>
            _pool.Launch(characterId, Vector3.zero, _target, Vector3.up, 0.5f);

        // ── ProjectileMotion ──

        [Test]
        public void Advance_Normal()
        {
            Assert.AreEqual(0.25f, ProjectileMotion.Advance(0f, 0.125f, 1f, 0.5f), 1e-5f);
        }

        [Test]
        public void Advance_TimeScale4_IsFourTimesFaster()
        {
            Assert.AreEqual(0.5f, ProjectileMotion.Advance(0f, 0.0625f, 4f, 0.5f), 1e-5f);
        }

        [Test]
        public void Advance_NonPositiveFlight_IsDone()
        {
            Assert.AreEqual(1f, ProjectileMotion.Advance(0f, 0.016f, 1f, 0f));
            Assert.AreEqual(1f, ProjectileMotion.Advance(0.2f, 0.016f, 1f, -1f));
        }

        [Test]
        public void Advance_ClampsToOne()
        {
            Assert.AreEqual(1f, ProjectileMotion.Advance(0.9f, 10f, 1f, 0.5f));
        }

        // ── ProjectilePool ──

        [Test]
        public void KindNone_NoSpawn()
        {
            PutCatalog(true);
            Assert.IsNull(Launch(WarriorId));
            Assert.AreEqual(0, _pool.ActiveCount);
            Assert.AreEqual(0, _pool.transform.childCount);
        }

        [Test]
        public void PrefabNotCached_NoSpawn_LoadRequested()
        {
            PutCatalog(true);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("ProjectilePool"));

            Assert.IsNull(Launch(ArcherId));
            Assert.AreEqual(0, _pool.ActiveCount);
            CollectionAssert.Contains(_assets.LoadRequests, Guid32);
        }

        [Test]
        public void Cached_SpawnsOneActiveViewWithComponent()
        {
            PutCatalog(true);
            _assets.Cache[Guid32] = _prefab;

            ProjectileView view = Launch(ArcherId);

            Assert.IsNotNull(view);
            Assert.AreEqual(1, _pool.ActiveCount);
            Assert.IsTrue(view.gameObject.activeSelf);
            Assert.AreSame(_pool.transform, view.transform.parent);
            Assert.IsNotNull(view.GetComponent<ProjectileView>());
        }

        [Test]
        public void ReleaseAll_DeactivatesAndPoolReusesInstance()
        {
            PutCatalog(true);
            _assets.Cache[Guid32] = _prefab;

            ProjectileView first = Launch(ArcherId);
            ProjectileView second = Launch(ArcherId);
            Assert.AreEqual(2, _pool.ActiveCount);

            _pool.ReleaseAll();

            Assert.AreEqual(0, _pool.ActiveCount);
            Assert.IsFalse(first.gameObject.activeSelf);
            Assert.IsFalse(second.gameObject.activeSelf);

            ProjectileView again = Launch(ArcherId);
            Assert.IsTrue(again == first || again == second, "pool should reuse a released instance");
            Assert.AreEqual(2, _pool.transform.childCount);
            Assert.IsTrue(again.gameObject.activeSelf);
        }
    }
}
