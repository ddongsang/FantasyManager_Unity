using FantasyManager.Data;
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

            IGameDataProvider data = new StubGameDataProvider(); // replaced by BundledJsonProvider in §2단계

            GameServices.Register(data, save);
            Log.Info("GameBootstrap: services ready."); // always-on milestone (visible for smoke test in any build)
        }
    }
}
