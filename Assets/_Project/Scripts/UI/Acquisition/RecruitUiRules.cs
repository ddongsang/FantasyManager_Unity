using System.Collections.Generic;
using System.Text;
using FantasyManager.Data;

namespace FantasyManager.UI
{
    /// <summary>
    /// Pure rules behind RecruitScreen / RecruitStartPopup (acquisition spec §10.5), kept static so they are
    /// unit-testable without a panel: which slot cards show, the usage label, tag selection (max
    /// enforcement, pre-fill) and tag-name joining.
    /// </summary>
    public static class RecruitUiRules
    {
        /// <summary>
        /// A card shows when its index is within the configured count, or when it is an in-use preserved
        /// extra slot (spec §7.2). An empty extra slot is not shown.
        /// </summary>
        public static bool IsSlotVisible(int index, int configuredCount, SlotState state) =>
            index < configuredCount || state != SlotState.Empty;

        /// <summary>"슬롯 {사용 중} / {설정 개수} 사용".</summary>
        public static string UsageText(int inUse, int configuredCount) => $"슬롯 {inUse} / {configuredCount} 사용";

        /// <summary>
        /// Toggles a tag: selected → removed (always allowed); unselected → added unless the selection is
        /// already at <paramref name="maxTags"/>. Returns whether the selection changed.
        /// </summary>
        public static bool ToggleTag(List<string> selected, string token, int maxTags)
        {
            if (selected == null || string.IsNullOrEmpty(token)) return false;
            if (selected.Remove(token)) return true;
            if (selected.Count >= maxTags) return false;
            selected.Add(token);
            return true;
        }

        /// <summary>Whether an unselected tag button must be disabled (selection is full).</summary>
        public static bool IsFull(int selectedCount, int maxTags) => selectedCount >= maxTags;

        /// <summary>
        /// Initial selection of a new popup: the remembered tokens that still exist in the tag table
        /// (<paramref name="validTokens"/>), without duplicates, cut to <paramref name="maxTags"/>.
        /// </summary>
        public static List<string> Prefill(IReadOnlyList<string> remembered, IReadOnlyList<string> validTokens, int maxTags)
        {
            var result = new List<string>();
            if (remembered == null || validTokens == null) return result;

            for (int i = 0; i < remembered.Count && result.Count < maxTags; i++)
            {
                string token = remembered[i];
                if (string.IsNullOrEmpty(token) || result.Contains(token)) continue;
                if (IndexOf(validTokens, token) < 0) continue;
                result.Add(token);
            }
            return result;
        }

        /// <summary>Display names joined with " · " (unknown token → the token itself).</summary>
        public static string JoinNames(IReadOnlyList<string> tokens, IReadOnlyDictionary<string, string> names)
        {
            if (tokens == null || tokens.Count == 0) return string.Empty;

            var sb = new StringBuilder();
            for (int i = 0; i < tokens.Count; i++)
            {
                if (i > 0) sb.Append(" · ");
                string token = tokens[i];
                sb.Append(names != null && names.TryGetValue(token, out string name) && !string.IsNullOrEmpty(name) ? name : token);
            }
            return sb.ToString();
        }

        private static int IndexOf(IReadOnlyList<string> list, string token)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == token) return i;
            }
            return -1;
        }
    }
}
