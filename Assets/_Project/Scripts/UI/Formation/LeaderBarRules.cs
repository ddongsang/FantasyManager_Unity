using System.Collections.Generic;

namespace FantasyManager.UI
{
    /// <summary>One lineup hero as a leader-dropdown candidate (deck-leader §8.1): display name + leader-effect name (null/empty = unknown).</summary>
    public readonly struct LeaderCandidate
    {
        public readonly string HeroId;
        public readonly string HeroName;
        public readonly string EffectName;
        public readonly bool Fallen; // 30 s window: a hero that already died this match (§8.1, Q-L10)

        public LeaderCandidate(string heroId, string heroName, string effectName, bool fallen = false)
        {
            HeroId = heroId;
            HeroName = heroName;
            EffectName = effectName;
            Fallen = fallen;
        }
    }

    /// <summary>One leader-dropdown item: the unique list text and the closed-box text (hero name only).</summary>
    public readonly struct LeaderOption
    {
        public readonly string HeroId;
        public readonly string Text;       // "{영웅 이름} · {효과 이름}" (+ " (2)" … on a repeat) — the DropdownField value / list text
        public readonly string ClosedText; // the hero name only — what the closed box shows
        public readonly bool Fallen;       // text ends with " (쓰러짐)" and the list shows it grey (LeaderBarRules.ListItemText)

        public LeaderOption(string heroId, string text, string closedText, bool fallen = false)
        {
            HeroId = heroId;
            Text = text;
            ClosedText = closedText;
            Fallen = fallen;
        }
    }

    /// <summary>
    /// Pure text / decision helpers of the formation screen's deck-leader display (deck-leader §8.1 / §8.2 / §5.3) —
    /// EditMode-tested. No UI Toolkit types here.
    /// </summary>
    public static class LeaderBarRules
    {
        public const string EmptyName = "—";
        public const string Separator = " · ";
        public const string FallenSuffix = " (쓰러짐)";

        /// <summary>
        /// Grey of a fallen hero's list item (§8.1) = Theme.uss <c>--color-ink-faint</c>, the colour the formation screen's disabled
        /// text uses. A rich-text tag cannot read a USS variable, so the hex is repeated here once — keep in sync with Theme.uss.
        /// </summary>
        public const string FallenColorHex = "#A89A7C";

        /// <summary>Toast when a fallen hero is picked in the 30 s window (§8.1).</summary>
        public const string FallenPickToast = "쓰러진 영웅은 리더가 될 수 없습니다";

        /// <summary>The list text of an item (formatListItemCallback): fallen ones wrapped in a grey rich-text tag; the value / closed text stay tag-free.</summary>
        public static string ListItemText(string itemText, bool fallen) =>
            fallen ? $"<color={FallenColorHex}>{itemText}</color>" : itemText;

        /// <summary>Item text (§8.1): "{영웅 이름} · {효과 이름}"; the hero name alone when the effect is unknown.</summary>
        public static string ItemText(string heroName, string effectName)
        {
            string name = string.IsNullOrEmpty(heroName) ? EmptyName : heroName;
            return string.IsNullOrEmpty(effectName) ? name : name + Separator + effectName;
        }

        /// <summary>
        /// The dropdown items (§8.1), one per candidate in the given (lineup slot) order. Texts that repeat get " (2)", " (3)"
        /// … from the second one on, in list order — DropdownField finds its value by text, so texts must be unique.
        /// Null / empty-id candidates are skipped.
        /// </summary>
        public static List<LeaderOption> BuildOptions(IReadOnlyList<LeaderCandidate> candidates)
        {
            var options = new List<LeaderOption>(candidates != null ? candidates.Count : 0);
            if (candidates == null) return options;
            var seen = new Dictionary<string, int>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                LeaderCandidate c = candidates[i];
                if (string.IsNullOrEmpty(c.HeroId)) continue;
                string text = ItemText(c.HeroName, c.EffectName);
                seen.TryGetValue(text, out int count);
                seen[text] = ++count;
                if (count > 1) text = $"{text} ({count})";
                if (c.Fallen) text += FallenSuffix; // after the dedupe number, so the text stays unique
                options.Add(new LeaderOption(c.HeroId, text, string.IsNullOrEmpty(c.HeroName) ? EmptyName : c.HeroName, c.Fallen));
            }
            return options;
        }

        /// <summary>Index of <paramref name="heroId"/> in <paramref name="options"/>, -1 when absent.</summary>
        public static int IndexOfHero(IReadOnlyList<LeaderOption> options, string heroId)
        {
            if (options == null || string.IsNullOrEmpty(heroId)) return -1;
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].HeroId == heroId) return i;
            }
            return -1;
        }

        /// <summary>
        /// The leader the chip / dropdown / description show. TacticEdit = the match's current leader (empty → falls back to the
        /// draft); DeckEdit / Setup = the draft's effective leader (DeckLeaderRules.Resolve). null = empty lineup.
        /// </summary>
        public static string CurrentLeaderId(bool tacticEdit, string matchLeaderId, string draftEffectiveLeaderId) =>
            tacticEdit && !string.IsNullOrEmpty(matchLeaderId) ? matchLeaderId : draftEffectiveLeaderId;

        /// <summary>The leader description row (§8.1.1): "{이름}: {설명}"; name only without a description; "" without a name.</summary>
        public static string DescriptionLine(string effectName, string effectDescription)
        {
            if (string.IsNullOrEmpty(effectName)) return string.Empty;
            return string.IsNullOrEmpty(effectDescription) ? effectName : $"{effectName}: {effectDescription}";
        }

        /// <summary>The popup's effect line (§8.1): "리더 효과 · {이름}: {설명}". "" (line hidden) when the hero has no trait data.</summary>
        public static string PopupEffectLine(string effectName, string effectDescription)
        {
            string line = DescriptionLine(effectName, effectDescription);
            return line.Length == 0 ? string.Empty : "리더 효과 · " + line;
        }

        /// <summary>Toast when removing the leader moves the crown (§5.3): "리더가 {이름}(으)로 바뀌었습니다".</summary>
        public static string LeaderChangedToast(string newLeaderName) => $"리더가 {newLeaderName}(으)로 바뀌었습니다";

        /// <summary>Toast when the 30 s window opened with a fallen leader (§8.2): "리더가 쓰러져 {이름}이(가) 리더가 됐습니다".</summary>
        public static string LeaderAutoReplacedToast(string newLeaderName) => $"리더가 쓰러져 {newLeaderName}이(가) 리더가 됐습니다";
    }
}
