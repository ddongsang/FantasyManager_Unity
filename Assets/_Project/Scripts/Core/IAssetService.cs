using System;
using System.Collections.Generic;

namespace FantasyManager.Core
{
    /// <summary>
    /// Async asset cache (hero-visuals §4.1). Keys are addresses (string) or
    /// <c>AssetReference.RuntimeKey</c>; every key is normalized to
    /// <c>key.ToString()</c> for the cache, so the two forms of the same
    /// asset share one entry. v1 policy = hold forever (never released).
    /// Never blocks (no WaitForCompletion).
    /// </summary>
    public interface IAssetService
    {
        /// <summary>
        /// Cached: <paramref name="onLoaded"/> runs synchronously inside this call.
        /// Otherwise starts a load (or joins the in-flight load for the same key) and
        /// invokes the callback on completion. Failure or null key: Warn + callback(null).
        /// A failed key is not cached, so the next Load retries.
        /// </summary>
        void Load<T>(object key, Action<T> onLoaded) where T : UnityEngine.Object;

        /// <summary>Cache lookup only; never starts a load.</summary>
        bool TryGet<T>(object key, out T asset) where T : UnityEngine.Object;

        /// <summary>
        /// Loads every key; <paramref name="onComplete"/> fires exactly once after all
        /// finished (failures included). Null/empty list completes immediately.
        /// </summary>
        void Preload(IReadOnlyList<object> keys, Action onComplete);
    }
}
