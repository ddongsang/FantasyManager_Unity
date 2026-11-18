using FantasyManager.Core;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Shared dependencies MatchLauncher hands to every HeroView.Bind (hero-visuals §7.2): the asset service,
    /// the match clock (VisualTimeScale), the projectile pool (null = no projectiles) and — skills §13 — the
    /// floating text pool and the placeholder VFX pool (null = that cosmetic is simply off). CrownSprite = the
    /// leader crown for the HP bar (team-tactics §9.1); null = no crown icon.
    /// </summary>
    public readonly struct HeroVisualContext
    {
        public readonly IAssetService Assets;
        public readonly MatchController Clock;
        public readonly ProjectilePool Projectiles;
        public readonly FloatingTextPool FloatingText;
        public readonly PlaceholderVfxPool Vfx;
        public readonly Sprite CrownSprite;
        public readonly Sprite RetreatSprite; // Preserve ◀◀ icon (team-tactics §9.1); null = no retreat icon
        public readonly Sprite[] StatusIconSprites; // status icon row (§9.2), index = StatusIcon; null / short = those icons hidden

        public HeroVisualContext(IAssetService assets, MatchController clock, ProjectilePool projectiles = null,
            FloatingTextPool floatingText = null, PlaceholderVfxPool vfx = null, Sprite crownSprite = null,
            Sprite retreatSprite = null, Sprite[] statusIconSprites = null)
        {
            StatusIconSprites = statusIconSprites;
            Assets = assets;
            Clock = clock;
            Projectiles = projectiles;
            FloatingText = floatingText;
            Vfx = vfx;
            CrownSprite = crownSprite;
            RetreatSprite = retreatSprite;
        }
    }
}
