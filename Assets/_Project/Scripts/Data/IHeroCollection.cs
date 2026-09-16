using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Hero collection contract (hero-data-model spec §3.1). Lives in Data
    /// (lowest layer) so GameServices (Core) can hold it without Core
    /// referencing the Hero domain asmdef — same pattern as
    /// IGameDataProvider. Implemented by HeroCollection (FantasyManager.Hero).
    /// </summary>
    public interface IHeroCollection
    {
        int Count { get; }

        HeroInfo Get(string heroId); // null if not found
        IReadOnlyList<HeroInfo> GetAll();
        IReadOnlyList<HeroInfo> GetByCharacterId(int characterId);

        void Add(HeroInfo hero); // rejects (warns) null/empty HeroId/duplicate HeroId
        bool Remove(string heroId);

        // Fires on successful Add/Remove only (not on rejected/no-op paths).
        // No subscribers in this step — 8단계 UI (roster/collection view) is
        // the first; that subscription must follow the matched-lifecycle-pair
        // rule (OnEnable/OnDisable, CLAUDE.md).
        event Action Changed;
    }
}
