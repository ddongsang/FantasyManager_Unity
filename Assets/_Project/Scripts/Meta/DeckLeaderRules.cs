using System.Collections.Generic;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Effective deck-leader rule (deck-leader §5.2) — pure static. The formation chip, match assembly and
    /// DeckPresetService.Save all call this one function so the three never disagree.
    /// </summary>
    public static class DeckLeaderRules
    {
        /// <summary>
        /// Null/empty ids are skipped. leaderId non-empty and present in the list → leaderId; otherwise the first
        /// usable id; null when there is none.
        /// </summary>
        public static string Resolve(IReadOnlyList<string> heroIds, string leaderId)
        {
            if (heroIds == null) return null;

            string first = null;
            for (int i = 0; i < heroIds.Count; i++)
            {
                string id = heroIds[i];
                if (string.IsNullOrEmpty(id)) continue;
                first ??= id;
                if (!string.IsNullOrEmpty(leaderId) && id == leaderId) return id;
            }
            return first;
        }
    }
}
