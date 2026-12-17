using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Section builders shared by HeroDetailScreen and BreedingResultScreen (acquisition spec §10.8:
    /// "no duplicated stat-bar logic"). Extracted verbatim from HeroDetailScreen — the detail screen's
    /// output is unchanged. Static and panel-free (plain VisualElements), so EditMode tests can drive it.
    /// </summary>
    public static class HeroDetailSections
    {
        public const string Unknown = "?";
        public const float MinFill = 0.04f; // keep a visible sliver for the lowest value

        private static readonly IFormatProvider Inv = System.Globalization.CultureInfo.InvariantCulture; // "1.5" not "1,5"

        /// <summary>
        /// Base stats (HP / 공격 / 방어 / 속도): single-color bar, length = value / max of that stat across
        /// CharacterTable. Unknown character → "?" rows without a bar.
        /// </summary>
        public static void BuildBaseStats(VisualElement list, CharacterData character, IGameDataProvider data) =>
            BuildStatBars(list, character, data, null, personalityApplied: false);

        /// <summary>
        /// hero-roster §12.4 — the four stats with the personality applied (same math as the sim: PersonalityRules),
        /// a green / red "+8%" / "−8%" mark, and bar maximum = CharacterTable max × the largest personality multiplier.
        /// <paramref name="personality"/> null = no effect (no marks).
        /// </summary>
        public static void BuildAppliedStats(VisualElement list, CharacterData character, IGameDataProvider data,
            PersonalityAlleleData personality) =>
            BuildStatBars(list, character, data, personality, personalityApplied: true);

        private static void BuildStatBars(VisualElement list, CharacterData character, IGameDataProvider data,
            PersonalityAlleleData personality, bool personalityApplied)
        {
            if (list == null) return;

            float maxMul = personalityApplied ? PersonalityDisplay.MaxStatMul(data) : 1f;
            int maxHp = 0, maxAtk = 0, maxDef = 0, maxSpd = 0;
            IReadOnlyList<CharacterData> all = data?.GetRows<CharacterData>();
            if (all != null)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] == null) continue;
                    if (all[i].BaseHP > maxHp) maxHp = all[i].BaseHP;
                    if (all[i].BaseAttack > maxAtk) maxAtk = all[i].BaseAttack;
                    if (all[i].BaseDefense > maxDef) maxDef = all[i].BaseDefense;
                    if (all[i].BaseSpeed > maxSpd) maxSpd = all[i].BaseSpeed;
                }
            }

            AddBaseStat(list, "HP", character, character?.BaseHP ?? 0, maxHp * maxMul, personality?.HpMul ?? 1f);
            AddBaseStat(list, "공격", character, character?.BaseAttack ?? 0, maxAtk * maxMul, personality?.AttackMul ?? 1f);
            AddBaseStat(list, "방어", character, character?.BaseDefense ?? 0, maxDef * maxMul, personality?.DefenseMul ?? 1f);
            AddBaseStat(list, "속도", character, character?.BaseSpeed ?? 0, maxSpd * maxMul, personality?.SpeedMul ?? 1f);

            // Every applied row carries the mark label (empty when unchanged) so the bars stay aligned.
            if (!personalityApplied) return;
            int first = list.childCount - 4;
            AddDelta(list[first], personality?.HpMul ?? 1f);
            AddDelta(list[first + 1], personality?.AttackMul ?? 1f);
            AddDelta(list[first + 2], personality?.DefenseMul ?? 1f);
            AddDelta(list[first + 3], personality?.SpeedMul ?? 1f);
        }

        public const string StatDeltaClass = "stat-delta";

        private static void AddDelta(VisualElement row, float mul)
        {
            float m = PersonalityRules.SanitizeMul(mul, out _);
            int percent = (int)Math.Round((m - 1f) * 100f);
            var label = new Label(percent > 0 ? "+" + percent + "%" : percent < 0 ? "−" + (-percent) + "%" : string.Empty);
            label.AddToClassList(StatDeltaClass);
            if (percent != 0) label.AddToClassList(percent > 0 ? "stat-delta--up" : "stat-delta--down");
            row.Add(label);
        }

        /// <summary>Class modifiers (사거리 / 회피 / 치명 / 치명배율): bar = value / max of that stat across HeroClassTable.</summary>
        public static void BuildClassStats(VisualElement list, HeroClassData cls, IGameDataProvider data)
        {
            if (list == null) return;

            float maxRange = 0f, maxEvade = 0f, maxCrit = 0f, maxCritMul = 0f;
            IReadOnlyList<HeroClassData> classes = data?.GetRows<HeroClassData>();
            for (int i = 0; classes != null && i < classes.Count; i++)
            {
                HeroClassData c = classes[i];
                if (c == null) continue;
                maxRange = Math.Max(maxRange, c.BaseAttackRange);
                maxEvade = Math.Max(maxEvade, c.BaseEvadeChance);
                maxCrit = Math.Max(maxCrit, c.BaseCritChance);
                maxCritMul = Math.Max(maxCritMul, c.BaseCritMultiplier);
            }

            AddClassStat(list, "사거리", cls, cls?.BaseAttackRange ?? 0f, maxRange, "0.#", "", "");
            AddClassStat(list, "회피", cls, cls?.BaseEvadeChance ?? 0f, maxEvade, "0.#", "", "%");
            AddClassStat(list, "치명", cls, cls?.BaseCritChance ?? 0f, maxCrit, "0.#", "", "%");
            AddClassStat(list, "치명배율", cls, cls?.BaseCritMultiplier ?? 0f, maxCritMul, "0.##", "x", "");
        }

        // A real 0 shows an empty track (e.g. 회피 0%) — unlike base stats, no min sliver, since 0 is meaningful here.
        private static void AddClassStat(VisualElement list, string label, HeroClassData cls, float value, float max,
            string format, string prefix, string suffix)
        {
            if (cls == null)
            {
                AddStatRow(list, label, Unknown, -1f);
                return;
            }

            float fill = max > 0f ? Math.Min(1f, value / max) : 0f;
            AddStatRow(list, label, prefix + value.ToString(format, Inv) + suffix, fill);
        }

        // mul 1 = the base value unchanged (PersonalityRules.ApplyStatMul).
        private static void AddBaseStat(VisualElement list, string label, CharacterData character, int value, float max,
            float mul)
        {
            if (character == null)
            {
                AddStatRow(list, label, Unknown, -1f);
                return;
            }

            float applied = PersonalityRules.ApplyStatMul(value, mul, out _);
            float fill = max > 0f ? Math.Max(MinFill, Math.Min(1f, applied / max)) : MinFill;
            AddStatRow(list, label, applied.ToString("0.#", Inv), fill);
        }

        // fill01 < 0 = no bar (value only, e.g. missing data).
        private static void AddStatRow(VisualElement list, string label, string valueText, float fill01)
        {
            var row = new VisualElement();
            row.AddToClassList("stat-row");

            var labelEl = new Label(label);
            labelEl.AddToClassList("stat-label");
            row.Add(labelEl);

            var valueEl = new Label(valueText);
            valueEl.AddToClassList("stat-value");
            row.Add(valueEl);

            var bar = new VisualElement();
            bar.AddToClassList("stat-bar");
            if (fill01 >= 0f)
            {
                var fillEl = new VisualElement();
                fillEl.AddToClassList("stat-fill");
                fillEl.style.width = Length.Percent(fill01 * 100f);
                bar.Add(fillEl);
            }
            row.Add(bar);

            list.Add(row);
        }

        /// <summary>
        /// Allele pool rows (name + "xN" chip) appended to <paramref name="container"/>. Shared by
        /// HeroDetailScreen and RecruitResultScreen (acquisition spec §10.4a). Null container / pool = no-op.
        /// </summary>
        public static void BuildPool(VisualElement container, AllelePool pool, Func<int, string> nameOf)
        {
            if (container == null || pool == null || nameOf == null) return;

            for (int i = 0; i < pool.Entries.Count; i++)
            {
                AlleleEntry entry = pool.Entries[i];

                var row = new VisualElement();
                row.AddToClassList("pool-row");

                var nameEl = new Label(nameOf(entry.Id));
                nameEl.AddToClassList("pool-name");
                row.Add(nameEl);

                var countEl = new Label("x" + entry.Count);
                countEl.AddToClassList("chip");
                row.Add(countEl);

                container.Add(row);
            }
        }

        // ── Leader trait (deck-leader §8.4 / §8.5) ──

        /// <summary>LeaderTraitTable row for an id; null for id 0, no provider or no row.</summary>
        public static LeaderTraitData LeaderTraitOrNull(IGameDataProvider data, int id) =>
            id == 0 ? null : data?.GetById<LeaderTraitData>(id);

        /// <summary>The leader-trait line "리더 자질 · {DisplayName}" (unknown name = "?" like the other gene lines).</summary>
        public static string LeaderTraitLine(string displayName) =>
            "리더 자질 · " + (string.IsNullOrEmpty(displayName) ? "?" : displayName);

        // ── Allele name lookup (null = not found; callers decide the fallback / warning) ──

        public static string PersonalityNameOrNull(IGameDataProvider data, int id)
        {
            IReadOnlyList<PersonalityAlleleData> table = data?.GetRows<PersonalityAlleleData>();
            if (table == null) return null;
            for (int i = 0; i < table.Count; i++)
            {
                if (table[i] != null && table[i].Id == id) return table[i].AlleleName;
            }
            return null;
        }

        /// <summary>
        /// Skill name by id (skills §10): SkillTable.DisplayName first (covers enhanced 101+ and class 201+), then the
        /// genetics allele name, else null.
        /// </summary>
        public static string SkillNameOrNull(IGameDataProvider data, int id)
        {
            SkillData skill = SkillDataOrNull(data, id);
            if (skill != null && !string.IsNullOrEmpty(skill.DisplayName)) return skill.DisplayName;

            IReadOnlyList<SkillBasicAlleleData> table = data?.GetRows<SkillBasicAlleleData>();
            if (table == null) return null;
            for (int i = 0; i < table.Count; i++)
            {
                if (table[i] != null && table[i].Id == id) return table[i].AlleleName;
            }
            return null;
        }

        /// <summary>SkillTable row for an id; null for id 0, no provider or no row.</summary>
        public static SkillData SkillDataOrNull(IGameDataProvider data, int id) =>
            id == 0 ? null : data?.GetById<SkillData>(id);

        /// <summary>First id of the enhanced range; enhanced id = base id + 100 (genetics ApplyMutation).</summary>
        private const int EnhancedOffset = 100;
        private const int ClassSkillMinId = 200;

        /// <summary>
        /// Original (un-enhanced) skill id: SkillTable BaseSkillId when the row exists, else the id-100 rule for the
        /// 101~199 range (SkillTable not loaded / row missing), else the id itself. 0 stays 0.
        /// </summary>
        public static int BaseSkillIdOf(IGameDataProvider data, int id)
        {
            if (id == 0) return 0;
            SkillData skill = SkillDataOrNull(data, id);
            if (skill != null && skill.BaseSkillId != 0) return skill.BaseSkillId;
            return id > EnhancedOffset && id < ClassSkillMinId ? id - EnhancedOffset : id;
        }

        public static bool IsEnhancedSkill(IGameDataProvider data, int id) => id != 0 && BaseSkillIdOf(data, id) != id;

        // ── Skill tags (hero-roster §10.2.1 / §10.13 Q23) ──

        /// <summary>Korean tag name (code constant table); null for None / an unknown value.</summary>
        public static string SkillTagName(SkillTag tag)
        {
            switch (tag)
            {
                case SkillTag.Strike: return "타격";
                case SkillTag.Shot: return "사격";
                case SkillTag.Fire: return "화염";
                case SkillTag.Dark: return "암흑";
                case SkillTag.Poison: return "독";
                case SkillTag.Heal: return "회복";
                case SkillTag.Protect: return "보호";
                case SkillTag.Buff: return "강화";
                case SkillTag.Debuff: return "약화";
                case SkillTag.Movement: return "이동";
                default: return null;
            }
        }

        /// <summary>"[타격·이동]" from the row's Tag1 / Tag2 (that order); empty = no skill or no tag (show nothing).</summary>
        public static string SkillTagText(SkillData skill)
        {
            if (skill == null) return string.Empty;
            string first = TagNameOf(skill.Tag1);
            string second = TagNameOf(skill.Tag2);
            if (first == null) return second == null ? string.Empty : "[" + second + "]";
            return second == null ? "[" + first + "]" : "[" + first + "·" + second + "]";
        }

        public const string NoTagText = "[없음]";

        /// <summary>
        /// hero-roster §10.13 Q23 — replaces "{0}" in a leader-trait description with the hero's genetic skill tag text
        /// ("[타격·이동]"; no tags or no skill = "[없음]"). <paramref name="expressedSkillId"/> = the hero's ExpressedBasicSkill,
        /// resolved like the hero detail (a mutation id reads its own row). Plain Replace, never string.Format: other braces
        /// stay. A null / empty description or one without "{0}" is returned unchanged.
        /// </summary>
        public static string LeaderDescriptionText(IGameDataProvider data, int expressedSkillId, string description)
        {
            if (string.IsNullOrEmpty(description) || description.IndexOf("{0}", StringComparison.Ordinal) < 0) return description;
            string tags = SkillTagText(SkillDataOrNull(data, expressedSkillId));
            return description.Replace("{0}", tags.Length > 0 ? tags : NoTagText);
        }

        // Same name rule as SkillCatalog.ParseTag (case-sensitive tag NAME only); anything else = no tag.
        private static string TagNameOf(string name)
        {
            if (string.IsNullOrEmpty(name) || !char.IsLetter(name[0]) || name.IndexOf(',') >= 0) return null;
            return Enum.TryParse(name, ignoreCase: false, out SkillTag tag) ? SkillTagName(tag) : null;
        }

        /// <summary>"쿨다운 6초" / "쿨다운 2.5초" (invariant, no trailing zeros).</summary>
        public static string SkillCooldownText(float seconds) =>
            "쿨다운 " + seconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "초";
    }
}
