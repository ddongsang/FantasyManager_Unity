using FantasyManager.Data;

namespace FantasyManager.Core
{
    /// <summary>
    /// Static service locator. Registered services: IGameDataProvider,
    /// SaveService, IHeroCollection (hero-data-model spec §1.4). Remaining
    /// services are added by each domain step. Kept deliberately thin
    /// (properties + Register/Reset only, no logic) so a future DI swap has
    /// minimal lock-in.
    ///
    /// The locator holds interfaces only (Data-layer) so Core never
    /// references a domain asmdef's implementation — assembly happens in
    /// FantasyManager.App, the top-level composition root (ADR 2026-09-16).
    ///
    /// Discipline (ADR): the deterministic combat sim never touches
    /// GameServices — sim POCOs receive IGameDataProvider/CombatRng as
    /// parameters instead.
    /// </summary>
    public static class GameServices
    {
        public static IGameDataProvider Data { get; private set; }
        public static SaveService Save { get; private set; }
        public static IHeroCollection Heroes { get; private set; }

        public static bool IsReady { get; private set; }

        // Bootstrap-only registration API (internal — no arbitrary external
        // swap; only FantasyManager.App and tests may call this, via
        // InternalsVisibleTo).
        internal static void Register(IGameDataProvider data, SaveService save, IHeroCollection heroes)
        {
            Data = data;
            Save = save;
            Heroes = heroes;
            IsReady = true;
        }

        // Test / re-init use.
        internal static void Reset()
        {
            Data = null;
            Save = null;
            Heroes = null;
            IsReady = false;
        }
    }
}
