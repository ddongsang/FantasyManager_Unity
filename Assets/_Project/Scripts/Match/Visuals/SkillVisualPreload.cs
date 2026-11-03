using System.Collections.Generic;
using FantasyManager.Core;

namespace FantasyManager.Match
{
    /// <summary>
    /// Boot-time load of the SkillVisualCatalog (skills spec §13.3), started from HeroVisualPreload.Start so
    /// it shares the same boot point and IAssetService. A missing catalog is reported ONCE by the asset
    /// service (Warn: load failed) — this class only adds an Info line; after that every consumer uses
    /// TryGet and falls back to placeholders (consumers never call Load, so a failed key is not retried and
    /// not re-warned). No static state.
    /// </summary>
    public static class SkillVisualPreload
    {
        public static void Start(IAssetService assets)
        {
            if (assets == null) return;

            assets.Load<SkillVisualCatalog>(SkillVisualCatalog.Address, catalog =>
            {
                if (catalog == null)
                {
                    Log.Info("SkillVisualPreload: no SkillVisualCatalog — skill visuals use placeholders " +
                        "(run FantasyManager/Art/Build Skill Visual Catalog and mark it Addressable).");
                    return;
                }

                var keys = new List<object>(16);
                catalog.CollectAllKeys(keys);
                assets.Preload(keys, () => Log.Info($"SkillVisualPreload: catalog loaded, {keys.Count} VFX asset(s) preloaded."));
            });
        }
    }
}
