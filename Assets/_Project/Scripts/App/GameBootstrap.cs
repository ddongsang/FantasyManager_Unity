using System;
using FantasyManager.Core;
using FantasyManager.Hero;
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

            GameServices.Register(data, save, heroes, deckPresets, sceneFlow);
            Log.Info("GameBootstrap: services ready."); // always-on milestone (visible for smoke test in any build)
            Log.Info($"GameBootstrap: game data loaded={data.IsLoaded} (Deck_MaxPresets={data.GetConstant("Deck_MaxPresets", -1)})."); // §2단계 data-pipeline milestone
            Log.Info($"GameBootstrap: heroes loaded={heroes.Count}."); // hero-data-model spec §1.5 milestone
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
