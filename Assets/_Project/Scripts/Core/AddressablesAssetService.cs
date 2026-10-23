using System;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace FantasyManager.Core
{
    /// <summary>
    /// Addressables-backed <see cref="IAssetService"/> (hero-visuals §4.1). Lazy: the
    /// constructor does not touch Addressables, so EditMode bootstrap stays safe; the first
    /// <c>Load</c> initializes it. v1 policy = permanent hold: successful handles are never
    /// released (failed handles are, since they hold no asset). No WaitForCompletion.
    /// </summary>
    internal sealed class AddressablesAssetService : AssetServiceBase
    {
        protected override void StartLoad<T>(string key, Action<UnityEngine.Object> done)
        {
            AsyncOperationHandle<T> handle = Addressables.LoadAssetAsync<T>(key);
            handle.Completed += op =>
            {
                if (op.Status == AsyncOperationStatus.Succeeded && op.Result != null)
                {
                    done(op.Result);
                    return;
                }
                if (op.IsValid()) Addressables.Release(op);
                done(null);
            };
        }
    }
}
