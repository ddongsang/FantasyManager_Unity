using System;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using FantasyManager.Meta;
using UnityEngine;

namespace FantasyManager.App
{
    /// <summary>
    /// Single boot entry point — the top-level composition root (moved here
    /// from Core per ADR 2026-09-16: Core stays domain-free/infra-only, and
    /// assembly of domain services lives at the top of the asmdef graph
    /// instead of piling into the bottom layer). Runs once, before the first
    /// scene's Awake.
    /// </summary>
    public static class GameBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot() => InitializeServices();

        // Actual wiring. Called by the RIOLM hook above and by tests.
        // Every call rebuilds a clean state. Tests inject a temp-path
        // SaveService so EditMode runs never touch the real player save.
        internal static void InitializeServices(SaveService saveOverride = null)
        {
            GameServices.Reset(); // clear fast-enter-play-mode static leftovers

            var save = saveOverride ?? new SaveService();
            save.Load(); // load SaveData from persistentDataPath (new slot if missing)
            EnsureLocalUserId(save); // hero-data-model spec §5 (Q2=b): first-run local owner id; 9단계 PlayerInfo promotes this

            var data = new BundledJsonProvider(); // §2단계: CSV→JSON pipeline (was StubGameDataProvider)
            data.LoadAll();

            var heroes = new HeroCollection(save); // Hero asmdef — SaveService-injected
            heroes.Load(); // SaveData.Heroes -> runtime index

            var deckPresets = new DeckPresetService(data, save); // Meta asmdef — size-normalizes SaveData.DeckPresets (meta-ui spec §3.2)
            var sceneFlow = new SceneFlow(); // Core — Lobby<->Match transitions + PendingMatch handoff (meta-ui spec §4)

            // 9단계 acquisition (spec §9). Gacha, recruit and breeding services share the wallet, clock and seed source.
            var clock = new OffsetClock(new SystemClock()); // debug offset wraps the real clock; exposed as IClock
            Func<int> seeds = SeedSource.Default();         // spec §5.3 — shared by every Meta acquisition service
            var wallet = new PlayerWallet(data, save);      // Meta — operates on save.Data.Wallet, never saves itself
            bool walletGranted = wallet.EnsureInitialized(); // new / pre-9단계 save: one-time initial grant

            // 10단계 rewards/season (rewards-season spec §2.3 / §11): wallet → season → settlement.
            var rewardTuning = new RewardTuning(data);       // ConstantTable read once, shared by season + settlement
            var season = new SeasonService(data, save, clock, rewardTuning); // Meta — initializes save.Data.Season in memory, never saves itself
            if (walletGranted || season.ModifiedOnLoad) save.Save(); // persist the initial grant / pinned season start once
            var settlement = new MatchSettlementService(data, wallet, season, save, rewardTuning); // Meta — spec §5 (validates reward data)

            var gacha = new GachaService(data, save, wallet, heroes, seeds); // Meta — spec §6

            var recruit = new RecruitService(data, save, wallet, heroes, clock, seeds); // Meta — spec §7 (normalizes SaveData.RecruitSlots)

            var breeding = new BreedingSlotService(data, save, wallet, heroes, clock, seeds); // Meta — spec §8 (normalizes SaveData.BreedingSlots)

            var assets = new AddressablesAssetService(); // Core — hero-visuals §4.1; lazy, touches Addressables only on first Load

            GameServices.Register(data, save, heroes, deckPresets, sceneFlow, clock, wallet, gacha, recruit, breeding,
                season, settlement, assets);
            Log.Info("GameBootstrap: services ready.");

            // hero-visuals §4.1: start the visual preload without waiting for it. Skipped outside Play Mode —
            // EditMode tests call InitializeServices and Addressables is not initialized there.
            if (Application.isPlaying) HeroVisualPreload.Start(assets);
            else Log.Info("GameBootstrap: hero visual preload skipped (not playing).");
            Log.Info("GameBootstrap: asset service ready (Addressables)."); // hero-visuals V0 milestone // always-on milestone (visible for smoke test in any build)
            Log.Info($"GameBootstrap: game data loaded={data.IsLoaded} (Deck_MaxPresets={data.GetConstant("Deck_MaxPresets", -1)})."); // §2단계 data-pipeline milestone
            Log.Info($"GameBootstrap: heroes loaded={heroes.Count}."); // hero-data-model spec §1.5 milestone
            Log.Info($"GameBootstrap: wallet Gold={wallet.Get(CurrencyId.Gold)} Gem={wallet.Get(CurrencyId.Gem)} " +
                     $"Ticket={wallet.Get(CurrencyId.Ticket)} Essence[General]={wallet.Get(CurrencyId.Essence("General"))}."); // acquisition spec §9 milestone
            GachaStatus pity = gacha.GetStatus();
            Log.Info($"GameBootstrap: gacha banners={gacha.GetBanners().Count} pity={pity.PityCount}/{pity.PityThreshold} " +
                     $"rateUp={pity.RateUpCount}/{pity.RateUpThreshold}."); // acquisition A2 milestone
            Log.Info($"GameBootstrap: recruit slots={recruit.SlotCount} maxTags={recruit.MaxTags} goldCost={recruit.GoldCost}."); // acquisition A3 milestone
            Log.Info($"GameBootstrap: breeding slots={breeding.SlotCount} configured={breeding.ConfiguredSlotCount}."); // acquisition A4 milestone
            Log.Info($"GameBootstrap: season={season.SeasonId} RP={season.RankPoint} remaining={season.Remaining.TotalDays:0.#}d " +
                     $"expired={season.IsExpired}."); // rewards-season R1 milestone
        }

        private static void EnsureLocalUserId(SaveService save)
        {
            if (string.IsNullOrEmpty(save.Data.UserId))
            {
                save.Data.UserId = Guid.NewGuid().ToString("N");
                save.Save();
            }
        }
    }
}
