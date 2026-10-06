using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Hero detail as an overlay dialog, display only (meta-ui spec 6.2, mockup 02,
    /// style-guide 10). Pushed with ScreenStack overlay:true; close = ✕ button,
    /// backdrop click, or Esc (UiRoot).
    /// Built once in the ctor from a snapshot of the hero. Missing data
    /// (unknown hero / character / class / allele) shows "?" and logs one
    /// warning per kind — it never throws. No event subscriptions besides the
    /// back button (via the base helper).
    /// </summary>
    public sealed class HeroDetailScreen : ScreenController
    {
        private const string Unknown = "?";
        private const float MinFill = 0.04f; // keep a visible sliver for the lowest value
        private static readonly IFormatProvider Inv = System.Globalization.CultureInfo.InvariantCulture; // "1.5" not "1,5"

        private readonly IGameDataProvider _data;
        private readonly string _heroId;
        private readonly Action _requestBack;
        private readonly HashSet<string> _warned = new();
        private readonly VisualElement _backdrop;
        private bool _pressStartedOnBackdrop;

        public HeroDetailScreen(VisualTreeAsset tree, IGameDataProvider data, IHeroCollection heroes,
            string heroId, Action requestBack)
            : base(tree)
        {
            _data = data;
            _heroId = heroId;
            _requestBack = requestBack;

            RegisterClick(Require<Button>("btn-close"), OnBackClicked);
            _backdrop = Require<VisualElement>("backdrop");
            RegisterCallback<PointerDownEvent>(_backdrop, OnBackdropPointerDown);
            RegisterCallback<ClickEvent>(_backdrop, OnBackdropClicked);

            HeroInfo hero = heroes?.Get(heroId);
            if (hero == null)
            {
                WarnOnce("hero", $"HeroDetailScreen: hero '{heroId}' not found.");
                SetText("hd-name", Unknown);
                SetText("hd-class", Unknown);
                SetText("hd-gen", Unknown);
                SetText("hd-level", Unknown);
                SetText("hd-grade", Unknown);
                SetText("expressed-personality", Unknown);
                SetText("expressed-skill", Unknown);
                ShowFirstGen(false); // unknown hero — don't claim "1세대 (부모 없음)"
                return;
            }

            CharacterData character = _data?.GetById<CharacterData>(hero.Genetic.CharacterId);
            if (character == null)
            {
                WarnOnce("character", $"HeroDetailScreen: character {hero.Genetic.CharacterId} not found (hero '{_heroId}').");
            }
            string classId = character?.ClassId;
            HeroClassData cls = string.IsNullOrEmpty(classId) ? null : _data?.GetByKey<HeroClassData>(classId);
            if (cls == null)
            {
                WarnOnce("class", $"HeroDetailScreen: class '{classId}' not found (hero '{_heroId}').");
            }

            BuildHeader(hero, character, cls, classId);
            BuildStats(character, cls);
            BuildGenetics(hero.Genetic);
            BuildLineage(hero.Genetic);
            // No role 3-axis section (user decision 2026-10-02, style-guide §10): roles belong to
            // a deck preset, not the hero — they are shown/edited only in the formation screen (S4).
        }

        // ── Sections ─────────────────────────────────────────────────────

        private void BuildHeader(HeroInfo hero, CharacterData character, HeroClassData cls, string classId)
        {
            string name = !string.IsNullOrEmpty(hero.DisplayName) ? hero.DisplayName : character?.DisplayName;
            SetText("hd-name", string.IsNullOrEmpty(name) ? Unknown : name);
            SetText("hd-gen", "G" + hero.Genetic.Generation);
            SetText("hd-level", "Lv." + hero.Level);

            Label gradeLabel = Root.Q<Label>("hd-grade");
            if (gradeLabel != null)
            {
                string grade = character?.Grade;
                gradeLabel.text = string.IsNullOrEmpty(grade) ? Unknown : grade.ToUpperInvariant();
                UiStyleClasses.SetExclusive(gradeLabel, UiStyleClasses.AllGradeClasses, UiStyleClasses.GradeClass(grade));
            }

            Label classLabel = Root.Q<Label>("hd-class");
            if (classLabel != null)
            {
                classLabel.text = cls != null && !string.IsNullOrEmpty(cls.DisplayName) ? cls.DisplayName
                    : string.IsNullOrEmpty(classId) ? Unknown : classId;
                UiStyleClasses.SetExclusive(classLabel, UiStyleClasses.AllClassClasses, UiStyleClasses.ClassClass(classId));
            }
        }

        private void BuildStats(CharacterData character, HeroClassData cls)
        {
            VisualElement list = Require<VisualElement>("stats-list");
            if (list == null) return;

            // Base stats: single-color bar, length = value / max of that stat across CharacterTable.
            // (Tier colors parked: StatTiering is kept for the future stat-grade design.)
            int maxHp = 0, maxAtk = 0, maxDef = 0, maxSpd = 0;
            IReadOnlyList<CharacterData> all = _data?.GetRows<CharacterData>();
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

            AddBaseStat(list, "HP", character, character?.BaseHP ?? 0, maxHp);
            AddBaseStat(list, "공격", character, character?.BaseAttack ?? 0, maxAtk);
            AddBaseStat(list, "방어", character, character?.BaseDefense ?? 0, maxDef);
            AddBaseStat(list, "속도", character, character?.BaseSpeed ?? 0, maxSpd);

            // Class modifiers (user decision 2026-10-02): same row layout, bar = value / max of that stat
            // across the class table — ready for when growth/equipment make these vary per hero.
            // Class list = every HeroClassTable row (S4-0: data-driven, replaced the hard-coded v1 id list).
            VisualElement classList = Require<VisualElement>("class-stats-list");
            if (classList == null) return;

            float maxRange = 0f, maxEvade = 0f, maxCrit = 0f, maxCritMul = 0f;
            IReadOnlyList<HeroClassData> classes = _data?.GetRows<HeroClassData>();
            for (int i = 0; classes != null && i < classes.Count; i++)
            {
                HeroClassData c = classes[i];
                if (c == null) continue;
                maxRange = Math.Max(maxRange, c.BaseAttackRange);
                maxEvade = Math.Max(maxEvade, c.BaseEvadeChance);
                maxCrit = Math.Max(maxCrit, c.BaseCritChance);
                maxCritMul = Math.Max(maxCritMul, c.BaseCritMultiplier);
            }

            AddClassStat(classList, "사거리", cls, cls?.BaseAttackRange ?? 0f, maxRange, "0.#", "", "");
            AddClassStat(classList, "회피", cls, cls?.BaseEvadeChance ?? 0f, maxEvade, "0.#", "", "%");
            AddClassStat(classList, "치명", cls, cls?.BaseCritChance ?? 0f, maxCrit, "0.#", "", "%");
            AddClassStat(classList, "치명배율", cls, cls?.BaseCritMultiplier ?? 0f, maxCritMul, "0.##", "x", "");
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

        private static void AddBaseStat(VisualElement list, string label, CharacterData character, int value, int max)
        {
            if (character == null)
            {
                AddStatRow(list, label, Unknown, -1f);
                return;
            }

            float fill = max > 0 ? Math.Max(MinFill, Math.Min(1f, (float)value / max)) : MinFill;
            AddStatRow(list, label, value.ToString(Inv), fill);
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

        private void BuildGenetics(HeroGeneticInfo genetic)
        {
            IReadOnlyList<PersonalityAlleleData> personalities = _data?.GetRows<PersonalityAlleleData>();
            IReadOnlyList<SkillBasicAlleleData> skills = _data?.GetRows<SkillBasicAlleleData>();

            SetText("expressed-personality", PersonalityName(personalities, genetic.ExpressedPersonality, out _));
            SetText("expressed-skill", SkillName(skills, genetic.ExpressedBasicSkill, out _));

            FillPool(Root.Q("pool-personality"), genetic.PersonalityPool, id => PersonalityName(personalities, id, out _));
            FillPool(Root.Q("pool-skill"), genetic.BasicSkillPool, id => SkillName(skills, id, out _));

            // No dominant/recessive tag (user decision 2026-10-02): dominance only matters when two pools
            // merge at breeding — that preview belongs to the breeding screen (9단계 / v2 교배 미리보기).
            SetText("pool-legend", "xN = 풀 보유 수");
        }

        private string PersonalityName(IReadOnlyList<PersonalityAlleleData> table, int id, out string dominance)
        {
            dominance = null;
            if (table != null)
            {
                for (int i = 0; i < table.Count; i++)
                {
                    if (table[i] != null && table[i].Id == id)
                    {
                        dominance = table[i].Dominance;
                        return table[i].AlleleName;
                    }
                }
            }
            WarnOnce("personality", $"HeroDetailScreen: personality allele {id} not found.");
            return Unknown;
        }

        private string SkillName(IReadOnlyList<SkillBasicAlleleData> table, int id, out string dominance)
        {
            dominance = null;
            if (table != null)
            {
                for (int i = 0; i < table.Count; i++)
                {
                    if (table[i] != null && table[i].Id == id)
                    {
                        dominance = table[i].Dominance;
                        return table[i].AlleleName;
                    }
                }
            }
            WarnOnce("skill", $"HeroDetailScreen: basic-skill allele {id} not found.");
            return Unknown;
        }

        private static void FillPool(VisualElement container, AllelePool pool, Func<int, string> nameOf)
        {
            if (container == null || pool == null) return;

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

        private void BuildLineage(HeroGeneticInfo genetic)
        {
            bool firstGen = genetic.IsFirstGen();
            ShowFirstGen(firstGen);
            if (firstGen) return;

            SetText("parent1-text", ParentText(genetic.Parent1));
            SetText("parent2-text", ParentText(genetic.Parent2));
        }

        private void ShowFirstGen(bool firstGen)
        {
            VisualElement firstLabel = Root.Q("lineage-first-gen");
            VisualElement parents = Root.Q("parent-row");
            if (firstLabel != null) firstLabel.style.display = firstGen ? DisplayStyle.Flex : DisplayStyle.None;
            if (parents != null) parents.style.display = firstGen ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private string ParentText(ParentSnapshot parent)
        {
            if (parent == null || parent.IsEmpty()) return Unknown;

            CharacterData character = _data?.GetById<CharacterData>(parent.CharacterId);
            if (character == null) WarnOnce("parent", $"HeroDetailScreen: parent character {parent.CharacterId} not found.");
            string name = character != null && !string.IsNullOrEmpty(character.DisplayName) ? character.DisplayName : Unknown;

            string className = Unknown;
            if (character != null && !string.IsNullOrEmpty(character.ClassId))
            {
                HeroClassData cls = _data?.GetByKey<HeroClassData>(character.ClassId);
                className = cls != null && !string.IsNullOrEmpty(cls.DisplayName) ? cls.DisplayName : character.ClassId;
            }

            return $"{name} · {className}\nG{parent.Generation}\n성격 풀 {parent.PersonalityPoolSize} · 스킬 풀 {parent.BasicSkillPoolSize}";
        }

        // ── Helpers ──────────────────────────────────────────────────────

        private void SetText(string elementName, string text)
        {
            Label label = Root.Q<Label>(elementName);
            if (label != null) label.text = text;
        }

        private void WarnOnce(string kind, string message)
        {
            if (_warned.Add(kind)) Log.Warn(message);
        }

        private void OnBackClicked() => _requestBack?.Invoke();

        // Only a click that both STARTS and ends on the dim backdrop closes. A ClickEvent's target is the
        // common ancestor of down/up, so pressing inside the dialog (scrollbar drag, text) and releasing
        // over the dim would otherwise target the backdrop and close unexpectedly.
        private void OnBackdropPointerDown(PointerDownEvent evt) => _pressStartedOnBackdrop = evt.target == _backdrop;

        private void OnBackdropClicked(ClickEvent evt)
        {
            bool close = _pressStartedOnBackdrop && evt.target == _backdrop;
            _pressStartedOnBackdrop = false;
            if (close) _requestBack?.Invoke();
        }
    }
}
