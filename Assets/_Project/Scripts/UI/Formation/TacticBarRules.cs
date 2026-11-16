using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;

namespace FantasyManager.UI
{
    /// <summary>
    /// One tactic dropdown's option set (team-tactics §8.5): parallel lists in TeamInstructionTable Id order, or the enum
    /// names (None excluded) when the table has no rows for the category (un-reimported data / tests).
    /// </summary>
    public sealed class TacticOptions
    {
        public readonly List<string> Values = new();   // enum NAME (stored in the draft)
        public readonly List<string> Names = new();    // DisplayName (or the enum name)
        public readonly List<string> Effects = new();  // "" when no row
        public readonly List<string> Costs = new();

        public int IndexOfValue(string value)
        {
            if (string.IsNullOrEmpty(value)) return -1;
            for (int i = 0; i < Values.Count; i++)
            {
                if (Values[i] == value) return i;
            }
            return -1;
        }

        /// <summary>Row order = Id order (the table is read in file order, which the spec fixes as Id order).</summary>
        public static TacticOptions Build(IReadOnlyList<TeamInstructionData> rows, string category, Type fallbackEnum)
        {
            var o = new TacticOptions();
            if (rows != null)
            {
                var picked = new List<TeamInstructionData>(8);
                for (int i = 0; i < rows.Count; i++)
                {
                    TeamInstructionData r = rows[i];
                    if (r != null && r.Category == category && !string.IsNullOrEmpty(r.Value)) picked.Add(r);
                }
                picked.Sort((a, b) => a.Id.CompareTo(b.Id));
                for (int i = 0; i < picked.Count; i++)
                {
                    TeamInstructionData r = picked[i];
                    if (o.IndexOfValue(r.Value) >= 0) continue; // duplicate Value: first row wins
                    o.Values.Add(r.Value);
                    o.Names.Add(string.IsNullOrEmpty(r.DisplayName) ? r.Value : r.DisplayName);
                    o.Effects.Add(r.Effect ?? string.Empty);
                    o.Costs.Add(r.Cost ?? string.Empty);
                }
            }
            if (o.Values.Count > 0 || fallbackEnum == null) return o;

            foreach (string n in Enum.GetNames(fallbackEnum))
            {
                if (n == "None") continue;
                o.Values.Add(n);
                o.Names.Add(n);
                o.Effects.Add(string.Empty);
                o.Costs.Add(string.Empty);
            }
            return o;
        }
    }

    /// <summary>
    /// Pure text / decision helpers of the formation bar's tactic slots (team-tactics §8.2~§8.4) — EditMode-tested.
    /// </summary>
    public static class TacticBarRules
    {
        public const string SkirmishValue = "Skirmish";
        public const string FewRangedSuffix = " (효과 적음)";
        public const int MinRangedForSkirmish = 2; // ≤ 1 ranged hero = weak (§8.3)

        /// <summary>§8.3: Skirmish only does something for ranged heroes; with ≤ 1 in the lineup it is marked weak.</summary>
        public static bool IsSkirmishWeak(int rangedCount) => rangedCount < MinRangedForSkirmish;

        /// <summary>Dropdown item label: the name, plus " (효과 적음)" on a weak Skirmish.</summary>
        public static string ItemLabel(string value, string name, bool skirmishWeak) =>
            skirmishWeak && value == SkirmishValue ? name + FewRangedSuffix : name;

        /// <summary>
        /// §8.2 description line: "이름: 효과 / 대가: 대가". Missing effect AND cost (no data row) = just the name;
        /// a single missing half drops only that half.
        /// </summary>
        public static string DescriptionLine(string name, string effect, string cost)
        {
            bool hasEffect = !string.IsNullOrEmpty(effect);
            bool hasCost = !string.IsNullOrEmpty(cost);
            if (!hasEffect && !hasCost) return name ?? string.Empty;
            if (hasEffect && hasCost) return $"{name}: {effect} / 대가: {cost}";
            return hasEffect ? $"{name}: {effect}" : $"{name}: 대가: {cost}";
        }

        /// <summary>Two-line description text (move line, then op line) for the bar's label.</summary>
        public static string Description(string moveLine, string opLine) => moveLine + "\n" + opLine;

        /// <summary>
        /// Which lineup heroes get a head name label (§8.4): DeckEdit / Setup = every lineup hero; TacticEdit = only
        /// LIVING allies (a dead hero has no token → no label → no leader chip).
        /// </summary>
        public static bool WantsAllyLabel(bool tacticEdit, bool inLineup, bool livingAlly) =>
            inLineup && (!tacticEdit || livingAlly);

        /// <summary>
        /// TacticEdit label anchor (§8.4): the HP bar's TOP edge in panel pixels (y grows downward) moved up by
        /// <paramref name="gapPx"/>, so the label's bottom edge ends exactly <paramref name="gapPx"/> above the bar.
        /// </summary>
        public static UnityEngine.Vector2 LabelAnchorAbove(UnityEngine.Vector2 hpBarTopPanel, float gapPx) =>
            new UnityEngine.Vector2(hpBarTopPanel.x, hpBarTopPanel.y - gapPx);

        /// <summary>§8.4 / Q13 temporary rule: the leader = the first lineup hero in draft order (null = empty lineup).</summary>
        public static string LeaderHeroId(IReadOnlyList<LineupEntryData> heroes)
        {
            if (heroes == null) return null;
            for (int i = 0; i < heroes.Count; i++)
            {
                if (heroes[i] != null && !string.IsNullOrEmpty(heroes[i].HeroId)) return heroes[i].HeroId;
            }
            return null;
        }
    }
}
