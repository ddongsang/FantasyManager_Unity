using System;
using System.Collections.Generic;

namespace FantasyManager.Core
{
    /// <summary>
    /// Engine-independent bookkeeping for <see cref="IAssetService"/> (hero-visuals §4.1):
    /// cache, one in-flight load per key with fanned-out callbacks, warn-once-per-key,
    /// and Preload counting. Subclasses only implement <see cref="StartLoad{T}"/>
    /// (Addressables in production, a fake in EditMode tests).
    /// Single-threaded (main thread) by design.
    /// </summary>
    internal abstract class AssetServiceBase : IAssetService
    {
        private readonly Dictionary<string, UnityEngine.Object> _cache = new Dictionary<string, UnityEngine.Object>();
        private readonly Dictionary<string, List<Action<UnityEngine.Object>>> _pending =
            new Dictionary<string, List<Action<UnityEngine.Object>>>();
        private readonly HashSet<string> _warned = new HashSet<string>();

        /// <summary>
        /// Begin the real load for <paramref name="key"/> and call <paramref name="done"/> exactly
        /// once (null = failure). May call it synchronously. Called at most once per key at a time.
        /// </summary>
        protected abstract void StartLoad<T>(string key, Action<UnityEngine.Object> done) where T : UnityEngine.Object;

        public void Load<T>(object key, Action<T> onLoaded) where T : UnityEngine.Object
        {
            string k = Normalize(key);
            if (k == null)
            {
                Log.Warn("AssetService: Load called with a null/empty key.");
                onLoaded?.Invoke(null);
                return;
            }

            if (_cache.TryGetValue(k, out UnityEngine.Object cached))
            {
                if (cached != null)
                {
                    onLoaded?.Invoke(Cast<T>(k, cached)); // cached: same-call callback
                    return;
                }
                _cache.Remove(k); // Unity null (destroyed asset): treat as a miss and reload
            }

            Action<UnityEngine.Object> cb = onLoaded == null
                ? (Action<UnityEngine.Object>)(_ => { })
                : obj => onLoaded(Cast<T>(k, obj));

            if (_pending.TryGetValue(k, out var list))
            {
                list.Add(cb); // join the in-flight load
                return;
            }

            list = new List<Action<UnityEngine.Object>> { cb };
            _pending[k] = list; // register before StartLoad: it may complete synchronously
            try
            {
                StartLoad<T>(k, result => Complete(k, result));
            }
            catch (Exception e)
            {
                Log.Error($"AssetService: StartLoad threw for '{k}': {e}");
                Complete(k, null);
            }
        }

        public bool TryGet<T>(object key, out T asset) where T : UnityEngine.Object
        {
            string k = Normalize(key);
            if (k != null && _cache.TryGetValue(k, out UnityEngine.Object cached))
            {
                asset = cached as T;
                return asset != null;
            }
            asset = null;
            return false;
        }

        public void Preload(IReadOnlyList<object> keys, Action onComplete)
        {
            if (keys == null || keys.Count == 0)
            {
                onComplete?.Invoke();
                return;
            }

            int remaining = keys.Count; // duplicates count too: each Load completes once
            bool fired = false;
            Action<UnityEngine.Object> oneDone = _ =>
            {
                if (--remaining > 0 || fired) return;
                fired = true;
                onComplete?.Invoke();
            };
            for (int i = 0; i < keys.Count; i++)
            {
                Load(keys[i], oneDone);
            }
        }

        private void Complete(string key, UnityEngine.Object result)
        {
            if (!_pending.TryGetValue(key, out var list)) return; // double-complete guard
            _pending.Remove(key);

            // Unity null: a destroyed object counts as failure.
            bool ok = result != null;
            if (ok)
            {
                _cache[key] = result;
            }
            else if (_warned.Add(key))
            {
                Log.Warn($"AssetService: load failed for '{key}' (callbacks get null; next Load retries).");
            }

            for (int i = 0; i < list.Count; i++)
            {
                try
                {
                    list[i](ok ? result : null);
                }
                catch (Exception e)
                {
                    Log.Error($"AssetService: load callback for '{key}' threw: {e}");
                }
            }
        }

        private T Cast<T>(string key, UnityEngine.Object obj) where T : UnityEngine.Object
        {
            if (obj == null) return null;
            if (obj is T typed) return typed;
            Log.Warn($"AssetService: '{key}' is {obj.GetType().Name}, not {typeof(T).Name}.");
            return null;
        }

        // key.ToString() is the cache identity (address string or AssetReference.RuntimeKey).
        private static string Normalize(object key)
        {
            string s = key?.ToString();
            return string.IsNullOrEmpty(s) ? null : s;
        }
    }
}
