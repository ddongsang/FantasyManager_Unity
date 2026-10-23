using System;
using System.Collections.Generic;
using FantasyManager.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    // hero-visuals §4.1 — exercises the real AssetServiceBase bookkeeping through a fake loader.
    public class AssetServiceTests
    {
        private sealed class FakeAssetService : AssetServiceBase
        {
            public readonly List<string> Started = new List<string>();
            private readonly Dictionary<string, Action<UnityEngine.Object>> _inflight =
                new Dictionary<string, Action<UnityEngine.Object>>();

            protected override void StartLoad<T>(string key, Action<UnityEngine.Object> done)
            {
                Started.Add(key);
                _inflight[key] = done;
            }

            public void Finish(string key, UnityEngine.Object result)
            {
                var done = _inflight[key];
                _inflight.Remove(key);
                done(result);
            }
        }

        // Completes inside StartLoad (Addressables does this for already-loaded assets).
        private sealed class SyncAssetService : AssetServiceBase
        {
            public readonly Dictionary<string, UnityEngine.Object> Results = new Dictionary<string, UnityEngine.Object>();
            public int StartCount;

            protected override void StartLoad<T>(string key, Action<UnityEngine.Object> done)
            {
                StartCount++;
                Results.TryGetValue(key, out UnityEngine.Object result);
                done(result);
            }
        }

        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
        private FakeAssetService _svc;

        [SetUp]
        public void SetUp() => _svc = new FakeAssetService();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _made) UnityEngine.Object.DestroyImmediate(o);
            _made.Clear();
        }

        private GameObject Make()
        {
            var go = new GameObject("asset");
            _made.Add(go);
            return go;
        }

        [Test]
        public void Load_Cached_InvokesSynchronously()
        {
            var go = Make();
            _svc.Load<GameObject>("a", _ => { });
            _svc.Finish("a", go);

            GameObject got = null;
            _svc.Load<GameObject>("a", g => got = g);

            Assert.AreSame(go, got); // set before Load returned
            Assert.AreEqual(1, _svc.Started.Count);
        }

        [Test]
        public void Load_SameKeyInFlight_OneStartBothCallbacks()
        {
            var go = Make();
            GameObject a = null, b = null;
            _svc.Load<GameObject>("a", g => a = g);
            _svc.Load<GameObject>("a", g => b = g);

            Assert.AreEqual(1, _svc.Started.Count);
            Assert.IsNull(a);

            _svc.Finish("a", go);
            Assert.AreSame(go, a);
            Assert.AreSame(go, b);
        }

        [Test]
        public void Load_Failure_NullToAll_ThenNextLoadRetries()
        {
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("load failed for 'a'"));
            bool aCalled = false, bCalled = false;
            GameObject a = Make(), b = Make();
            _svc.Load<GameObject>("a", g => { a = g; aCalled = true; });
            _svc.Load<GameObject>("a", g => { b = g; bCalled = true; });
            _svc.Finish("a", null);

            Assert.IsTrue(aCalled && bCalled);
            Assert.IsNull(a);
            Assert.IsNull(b);

            _svc.Load<GameObject>("a", _ => { }); // failure is not cached -> retry
            Assert.AreEqual(2, _svc.Started.Count);
        }

        [Test]
        public void Load_NullKey_WarnsAndReturnsNull()
        {
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("null/empty key"));
            GameObject got = Make();
            bool called = false;
            _svc.Load<GameObject>(null, g => { got = g; called = true; });

            Assert.IsTrue(called);
            Assert.IsNull(got);
            Assert.AreEqual(0, _svc.Started.Count);
        }

        [Test]
        public void TryGet_BeforeAndAfterLoad()
        {
            var go = Make();
            Assert.IsFalse(_svc.TryGet<GameObject>("a", out _));

            _svc.Load<GameObject>("a", _ => { });
            Assert.IsFalse(_svc.TryGet<GameObject>("a", out _)); // in flight != cached

            _svc.Finish("a", go);
            Assert.IsTrue(_svc.TryGet<GameObject>("a", out var got));
            Assert.AreSame(go, got);
        }

        [Test]
        public void Preload_CompletesOnce_IncludingFailuresAndDuplicates()
        {
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("load failed for 'bad'"));
            int completed = 0;
            var keys = new List<object> { "ok", "bad", "ok" };
            _svc.Preload(keys, () => completed++);

            Assert.AreEqual(2, _svc.Started.Count); // duplicate joined
            _svc.Finish("ok", Make());
            Assert.AreEqual(0, completed);
            _svc.Finish("bad", null);
            Assert.AreEqual(1, completed);
        }

        [Test]
        public void Preload_Empty_CompletesImmediately()
        {
            int completed = 0;
            _svc.Preload(new List<object>(), () => completed++);
            _svc.Preload(null, () => completed++);
            Assert.AreEqual(2, completed);
        }

        [Test]
        public void Load_CallbackThrows_OthersStillRun()
        {
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("load callback for 'a' threw"));
            var go = Make();
            GameObject second = null;
            _svc.Load<GameObject>("a", _ => throw new InvalidOperationException("boom"));
            _svc.Load<GameObject>("a", g => second = g);
            _svc.Finish("a", go);

            Assert.AreSame(go, second);
            Assert.IsTrue(_svc.TryGet<GameObject>("a", out _)); // still cached
        }

        [Test]
        public void Load_StartLoadCompletesSynchronously_CallbackAndCache()
        {
            var sync = new SyncAssetService();
            var go = Make();
            sync.Results["a"] = go;

            GameObject got = null;
            sync.Load<GameObject>("a", g => got = g);
            Assert.AreSame(go, got); // delivered inside the Load call
            sync.Load<GameObject>("a", _ => { });
            Assert.AreEqual(1, sync.StartCount); // second Load hit the cache
        }

        [Test]
        public void Preload_AllSynchronous_CompletesExactlyOnce()
        {
            var sync = new SyncAssetService();
            sync.Results["a"] = Make();
            sync.Results["b"] = Make();
            int completed = 0;
            sync.Preload(new List<object> { "a", "b", "a" }, () => completed++);
            Assert.AreEqual(1, completed);

            completed = 0;
            sync.Preload(new List<object> { "a", "b" }, () => completed++); // everything cached now
            Assert.AreEqual(1, completed);
        }

        [Test]
        public void Load_FromInsideCallback_SameAndOtherKey()
        {
            var a = Make();
            var b = Make();
            GameObject nestedSame = null, nestedOther = null;
            _svc.Load<GameObject>("a", _ =>
            {
                _svc.Load<GameObject>("a", g => nestedSame = g);   // cached by now -> immediate
                _svc.Load<GameObject>("b", g => nestedOther = g);  // new in-flight load
            });
            _svc.Finish("a", a);

            Assert.AreSame(a, nestedSame);
            Assert.IsNull(nestedOther);
            _svc.Finish("b", b);
            Assert.AreSame(b, nestedOther);
        }

        [Test]
        public void Load_CachedAssetDestroyed_ReloadsInsteadOfNull()
        {
            var first = new GameObject("first");
            _svc.Load<GameObject>("a", _ => { });
            _svc.Finish("a", first);
            UnityEngine.Object.DestroyImmediate(first);

            _svc.Load<GameObject>("a", _ => { });
            Assert.AreEqual(2, _svc.Started.Count); // evicted -> new load started
        }
    }
}
