using FantasyManager.Data;

namespace FantasyManager.Core
{
    /// <summary>
    /// Static service locator. Registered services this step: IGameDataProvider,
    /// SaveService. Remaining services are added by each domain step.
    /// Kept deliberately thin (properties + Register/Reset only, no logic) so a
    /// future DI swap has minimal lock-in.
    ///
    /// Discipline (ADR): the deterministic combat sim never touches
    /// GameServices — sim POCOs receive IGameDataProvider/CombatRng as
    /// parameters instead.
    /// </summary>
    public static class GameServices
    {
        public static IGameDataProvider Data { get; private set; }
        public static SaveService Save { get; private set; }

        public static bool IsReady { get; private set; }

        // Bootstrap-only registration API (internal — no arbitrary external swap).
        internal static void Register(IGameDataProvider data, SaveService save)
        {
            Data = data;
            Save = save;
            IsReady = true;
        }

        // Test / re-init use.
        internal static void Reset()
        {
            Data = null;
            Save = null;
            IsReady = false;
        }
    }
}
