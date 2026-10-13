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

        // Order contract (meta-ui spec §3.4): deterministic — AcquiredAtTicks
        // ascending, ties broken by HeroId ordinal compare. Independent of the
        // backing store's enumeration order, so it survives reloads and
        // remove-then-add. Both list getters return a fresh snapshot list.
        IReadOnlyList<HeroInfo> GetAll();
        IReadOnlyList<HeroInfo> GetByCharacterId(int characterId); // same order as GetAll

        // Rejects (warns) null/empty HeroId/duplicate HeroId. Stamps
        // AcquiredAtTicks = DateTime.UtcNow.Ticks when it is 0.
        void Add(HeroInfo hero);
        bool Remove(string heroId);

        // Fires on successful Add/Remove only (not on rejected/no-op paths).
        // No subscribers in this step — 8단계 UI (roster/collection view) is
        // the first; that subscription must follow the matched-lifecycle-pair
        // rule (OnEnable/OnDisable, CLAUDE.md).
        event Action Changed;

        // Badges (acquisition spec §10.12). ClearBadge clears ONLY that bit on every hero; if anything
        // changed it re-mirrors SaveData.Heroes and fires Changed once. It does NOT write the file —
        // the caller saves. CountWithBadge counts heroes that have the bit set.
        void ClearBadge(HeroBadge badge);

        // Single-hero variant (A3.2): clears that bit on ONE hero. If it changed, re-mirrors SaveData.Heroes and
        // fires Changed once; returns whether it changed (false = unknown id or bit already clear). No file write.
        bool ClearBadge(string heroId, HeroBadge badge);
        int CountWithBadge(HeroBadge badge);
    }
}
