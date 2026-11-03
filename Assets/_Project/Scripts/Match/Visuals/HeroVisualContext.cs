using FantasyManager.Core;

namespace FantasyManager.Match
{
    /// <summary>
    /// Shared dependencies MatchLauncher hands to every HeroView.Bind (hero-visuals §7.2): the asset service,
    /// the match clock (VisualTimeScale), the projectile pool (null = no projectiles) and — skills §13 — the
    /// floating text pool and the placeholder VFX pool (null = that cosmetic is simply off).
    /// </summary>
    public readonly struct HeroVisualContext
    {
        public readonly IAssetService Assets;
        public readonly MatchController Clock;
        public readonly ProjectilePool Projectiles;
        public readonly FloatingTextPool FloatingText;
        public readonly PlaceholderVfxPool Vfx;

        public HeroVisualContext(IAssetService assets, MatchController clock, ProjectilePool projectiles = null,
            FloatingTextPool floatingText = null, PlaceholderVfxPool vfx = null)
        {
            Assets = assets;
            Clock = clock;
            Projectiles = projectiles;
            FloatingText = floatingText;
            Vfx = vfx;
        }
    }
}
