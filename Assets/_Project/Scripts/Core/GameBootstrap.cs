using UnityEngine;

namespace FantasyManager.Core
{
    /// <summary>
    /// Single boot entry point. Runs once, before the first scene's Awake.
    /// </summary>
    public static class GameBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot() => InitializeServices();

        // Actual wiring. Called by the RIOLM hook above and by tests.
        // Every call rebuilds a clean state.
        internal static void InitializeServices()
        {
            GameServices.Reset(); // clear fast-enter-play-mode static leftovers

            var save = new SaveService();
            save.Load(); // load SaveData from persistentDataPath (new slot if missing)

            var data = new BundledJsonProvider(); // §2단계: CSV→JSON pipeline (was StubGameDataProvider)
            data.LoadAll();

            GameServices.Register(data, save);
            Log.Info("GameBootstrap: services ready."); // always-on milestone (visible for smoke test in any build)
            Log.Info($"GameBootstrap: game data loaded={data.IsLoaded} (Deck_MaxPresets={data.GetConstant("Deck_MaxPresets", -1)})."); // §2단계 data-pipeline milestone
        }
    }
}
