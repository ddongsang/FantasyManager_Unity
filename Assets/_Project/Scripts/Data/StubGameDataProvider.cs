namespace FantasyManager.Data
{
    /// <summary>
    /// Fallback-only provider registered at boot until BundledJsonProvider
    /// (§2단계) replaces it. Lets v1 code compile/run before the CSV→JSON
    /// pipeline exists.
    /// </summary>
    public sealed class StubGameDataProvider : IGameDataProvider
    {
        public bool IsLoaded => false;

        public T GetConstant<T>(string key, T fallback) => fallback;
    }
}
