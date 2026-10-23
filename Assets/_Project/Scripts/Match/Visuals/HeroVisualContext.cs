using FantasyManager.Core;

namespace FantasyManager.Match
{
    /// <summary>
    /// Shared dependencies MatchLauncher hands to every HeroView.Bind (hero-visuals §7.2): the asset service
    /// and the match clock (VisualTimeScale). V3 adds the projectile pool here.
    /// </summary>
    public readonly struct HeroVisualContext
    {
        public readonly IAssetService Assets;
        public readonly MatchController Clock;

        public HeroVisualContext(IAssetService assets, MatchController clock)
        {
            Assets = assets;
            Clock = clock;
        }
    }
}
