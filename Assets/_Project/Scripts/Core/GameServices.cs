using FantasyManager.Data;

namespace FantasyManager.Core
{
    /// <summary>
    /// Static service locator. Registered services: IGameDataProvider,
    /// SaveService, IHeroCollection (hero-data-model spec §1.4), IDeckPresets
    /// + SceneFlow (meta-ui spec §3.2/§4), IClock + IPlayerWallet + IGachaService
    /// + IRecruitService + IBreedingSlots (acquisition spec §9), ISeason +
    /// IMatchSettlement (rewards-season spec §2.3), IAssetService (hero-visuals §4.1). Remaining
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
        public static IDeckPresets DeckPresets { get; private set; } // meta-ui spec §3.2 (impl in Meta)
        public static SceneFlow SceneFlow { get; private set; }      // meta-ui spec §4 (Core infra)
        public static IClock Clock { get; private set; }             // acquisition spec §5.1 (App registers an OffsetClock)
        public static IPlayerWallet Wallet { get; private set; }     // acquisition spec §4 (impl in Meta)
        public static IGachaService Gacha { get; private set; }      // acquisition spec §6 (impl in Meta)
        public static IRecruitService Recruit { get; private set; }  // acquisition spec §7 (impl in Meta)
        public static IBreedingSlots Breeding { get; private set; }  // acquisition spec §8 (impl in Meta)
        public static ISeason Season { get; private set; }           // rewards-season spec §4 (impl in Meta)
        public static IMatchSettlement Settlement { get; private set; } // rewards-season spec §5 (impl in Meta)

        public static IAssetService Assets { get; private set; }     // hero-visuals §4.1 (Addressables-backed, Core infra)

        public static bool IsReady { get; private set; }

        // Bootstrap-only registration API (internal — no arbitrary external
        // swap; only FantasyManager.App and tests may call this, via
        // InternalsVisibleTo).
        internal static void Register(IGameDataProvider data, SaveService save, IHeroCollection heroes,
            IDeckPresets deckPresets, SceneFlow sceneFlow, IClock clock, IPlayerWallet wallet,
            IGachaService gacha, IRecruitService recruit, IBreedingSlots breeding,
            ISeason season, IMatchSettlement settlement, IAssetService assets)
        {
            Assets = assets;
            Season = season;
            Settlement = settlement;
            Breeding = breeding;
            Clock = clock;
            Wallet = wallet;
            Gacha = gacha;
            Recruit = recruit;
            Data = data;
            Save = save;
            Heroes = heroes;
            DeckPresets = deckPresets;
            SceneFlow = sceneFlow;
            IsReady = true;
        }

        // Test / re-init use.
        internal static void Reset()
        {
            Data = null;
            Save = null;
            Heroes = null;
            DeckPresets = null;
            SceneFlow = null;
            Clock = null;
            Wallet = null;
            Gacha = null;
            Recruit = null;
            Breeding = null;
            Season = null;
            Settlement = null;
            Assets = null;
            IsReady = false;
        }
    }
}
