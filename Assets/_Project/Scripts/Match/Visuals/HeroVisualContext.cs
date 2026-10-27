using FantasyManager.Core;

namespace FantasyManager.Match
{
    /// <summary>
    /// Shared dependencies MatchLauncher hands to every HeroView.Bind (hero-visuals §7.2): the asset service,
    /// the match clock (VisualTimeScale) and the projectile pool (null = no projectiles).
    /// </summary>
    public readonly struct HeroVisualContext
    {
        public readonly IAssetService Assets;
        public readonly MatchController Clock;
        public readonly ProjectilePool Projectiles;

        public HeroVisualContext(IAssetService assets, MatchController clock, ProjectilePool projectiles = null)
        {
            Assets = assets;
            Clock = clock;
            Projectiles = projectiles;
        }
    }
}
