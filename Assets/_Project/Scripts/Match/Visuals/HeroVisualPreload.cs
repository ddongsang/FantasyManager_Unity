using System.Collections.Generic;
using FantasyManager.Core;

namespace FantasyManager.Match
{
    /// <summary>
    /// Boot-time preload of every hero visual asset (hero-visuals §4.1): loads the catalog by address, then
    /// preloads every reference it holds, so HeroModel.Request later resolves from the cache in the same
    /// call. No static state (Fast Enter Play Mode safe) — the loaded catalog lives in the IAssetService cache.
    /// </summary>
    public static class HeroVisualPreload
    {
        /// <summary>Fire-and-forget; null-safe. A missing catalog is reported by the asset service (Warn) and skipped.</summary>
        public static void Start(IAssetService assets)
        {
            if (assets == null) return;

            SkillVisualPreload.Start(assets); // skills §13.3 — same boot point

            assets.Load<HeroVisualCatalog>(HeroVisualCatalog.Address, catalog =>
            {
                if (catalog == null)
                {
                    Log.Info("HeroVisualPreload: no HeroVisualCatalog — heroes stay capsules (create it per hero-visuals §14).");
                    return;
                }

                var keys = new List<object>(32);
                catalog.CollectAllKeys(keys);
                assets.Preload(keys, () => Log.Info($"HeroVisualPreload: {keys.Count} hero visual asset(s) preloaded."));
            });
        }
    }
}
