using System;
using System.Collections.Generic;
using System.Text;
using FantasyManager.Combat;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>A hero's expressed personality as the UI shows it (hero-roster §12.4).</summary>
    public readonly struct HeroPersonality
    {
        public readonly PersonalityAlleleData Row; // null = id 0 / not in the table → no effect (§12.8)
        public readonly PersonalityTierData Tier;  // null = no row or no tier rows → no tactic marks
        public readonly int Count;                 // allele count of the expressed personality

        private HeroPersonality(PersonalityAlleleData row, PersonalityTierData tier, int count)
        {
            Row = row;
            Tier = tier;
            Count = count;
        }

        /// <summary>Same resolution as Combat's PersonalityCatalog.CreateProfile (first row per Id, pool count → tier).</summary>
        public static HeroPersonality Of(IGameDataProvider data, HeroGeneticInfo genetic)
        {
            int id = genetic?.ExpressedPersonality ?? 0;
            int count = genetic?.PersonalityPool?.GetCount(id) ?? 0;
            PersonalityAlleleData row = PersonalityDisplay.RowOrNull(data, id);
            PersonalityTierData tier = row == null
                ? null
                : PersonalityRules.ResolveTier(data.GetRows<PersonalityTierData>(), count);
            return new HeroPersonality(row, tier, count);
        }
    }

    /// <summary>
    /// Personality display texts (hero-roster §12.4). Every judgment goes through Data's PersonalityRules (shared with
    /// the sim). Pure and panel-free — EditMode-tested.
    /// </summary>
    public static class PersonalityDisplay
    {
        public const string BoostGlyph = "◎";
        public const string ReducedGlyph = "△";

        private const string BoostPrefix = "잘 따름: ";
        private const string ReducedPrefix = "덜 따름: ";

        public static PersonalityAlleleData RowOrNull(IGameDataProvider data, int id)
        {
            if (id == 0) return null;
            IReadOnlyList<PersonalityAlleleData> rows = data?.GetRows<PersonalityAlleleData>();
            for (int i = 0; rows != null && i < rows.Count; i++)
            {
                if (rows[i] != null && rows[i].Id == id) return rows[i];
            }
            return null;
        }

        /// <summary>◎ / △ / normal for a tactic enum name. No tier = the sim has no tactic effect → normal.</summary>
        public static PersonalityFollow Follow(in HeroPersonality p, string tacticValue)
        {
            if (p.Tier == null || tacticValue == nameof(MoveTactic.None)) return PersonalityFollow.Normal;
            return PersonalityRules.Judge(p.Row, tacticValue);
        }

        /// <summary>
        /// "강행군 ◎ · 일점사 △" (tactic names) for the two selected tactics; normal slots are omitted ("" = both normal). Skirmish is never
        /// marked on a melee hero (<paramref name="ranged"/> = ProjectileSpeed &gt; 0, the sim's test).
        /// </summary>
        public static string FollowMarks(in HeroPersonality p, string moveValue, string opValue, bool ranged,
            bool forcedMarchEffective = true, string moveName = null, string opName = null)
        {
            // No effect → no mark: melee Skirmish, and ForcedMarch for a hero whose ratio is 1 (the team's fastest, §12.4).
            bool noEffect = (!ranged && moveValue == TacticBarRules.SkirmishValue) ||
                            (!forcedMarchEffective && moveValue == nameof(MoveTactic.ForcedMarch));
            PersonalityFollow move = noEffect ? PersonalityFollow.Normal : Follow(p, moveValue);
            // The part names the TACTIC (TeamInstructionTable DisplayName; the enum name when no name is given).
            string movePart = MarkPart(moveName ?? moveValue, move);
            string opPart = MarkPart(opName ?? opValue, Follow(p, opValue));
            if (movePart.Length == 0) return opPart;
            return opPart.Length == 0 ? movePart : movePart + " · " + opPart;
        }

        private static string MarkPart(string slot, PersonalityFollow follow) =>
            follow == PersonalityFollow.Normal
                ? string.Empty
                : slot + " " + (follow == PersonalityFollow.Boost ? BoostGlyph : ReducedGlyph);

        /// <summary>"비겁 (뚜렷함 · 인자 4개)" / without count "비겁 (뚜렷함)"; no tier (or unnamed tier) drops that part.</summary>
        public static string Header(string name, in HeroPersonality p, bool withCount)
        {
            if (p.Tier == null) return name;
            string tier = p.Tier.Name;
            string count = withCount ? "인자 " + p.Count + "개" : null;
            if (string.IsNullOrEmpty(tier)) return count == null ? name : $"{name} ({count})";
            return count == null ? $"{name} ({tier})" : $"{name} ({tier} · {count})";
        }

        /// <summary>"잘 따름: …" / "덜 따름: …" with TeamInstructionTable names (Move then Op, Id order). "" = none.</summary>
        public static (string boost, string reduced) FollowLines(IGameDataProvider data, in HeroPersonality p, bool ranged)
        {
            if (p.Row == null || p.Tier == null) return (string.Empty, string.Empty);

            IReadOnlyList<TeamInstructionData> rows = data?.GetRows<TeamInstructionData>();
            var boost = new StringBuilder();
            var reduced = new StringBuilder();
            // §12.4: a melee hero's lines leave Skirmish out; ForcedMarch stays (team-independent). 균형 lists nothing → "".
            Collect(TacticOptions.Build(rows, "Move", typeof(MoveTactic)), p, ranged, boost, reduced);
            Collect(TacticOptions.Build(rows, "Op", typeof(OpTactic)), p, true, boost, reduced);
            return (boost.Length > 0 ? BoostPrefix + boost : string.Empty,
                reduced.Length > 0 ? ReducedPrefix + reduced : string.Empty);
        }

        /// <summary>The sim's ranged test (class ProjectileSpeed &gt; 0) for a character; unknown class = melee.</summary>
        public static bool IsRanged(IGameDataProvider data, CharacterData character)
        {
            string classId = character?.ClassId;
            HeroClassData cls = string.IsNullOrEmpty(classId) ? null : data?.GetByKey<HeroClassData>(classId);
            return cls != null && cls.ProjectileSpeed > 0f;
        }

        private static void Collect(TacticOptions options, in HeroPersonality p, bool ranged, StringBuilder boost,
            StringBuilder reduced)
        {
            for (int i = 0; i < options.Values.Count; i++)
            {
                if (!ranged && options.Values[i] == TacticBarRules.SkirmishValue) continue;
                PersonalityFollow follow = Follow(p, options.Values[i]);
                if (follow == PersonalityFollow.Normal) continue;
                StringBuilder target = follow == PersonalityFollow.Boost ? boost : reduced;
                if (target.Length > 0) target.Append('·');
                target.Append(options.Names[i]);
            }
        }

        /// <summary>Largest stat multiplier in the table (at least 1) — the stat-bar maximum factor (§12.4).</summary>
        public static float MaxStatMul(IGameDataProvider data)
        {
            float max = 1f;
            IReadOnlyList<PersonalityAlleleData> rows = data?.GetRows<PersonalityAlleleData>();
            for (int i = 0; rows != null && i < rows.Count; i++)
            {
                PersonalityAlleleData r = rows[i];
                if (r == null) continue;
                max = Math.Max(max, PersonalityRules.SanitizeMul(r.HpMul, out _));
                max = Math.Max(max, PersonalityRules.SanitizeMul(r.AttackMul, out _));
                max = Math.Max(max, PersonalityRules.SanitizeMul(r.DefenseMul, out _));
                max = Math.Max(max, PersonalityRules.SanitizeMul(r.SpeedMul, out _));
            }
            return max;
        }

        /// <summary>Sets a line label and hides it when the text is empty. Null label = no-op.</summary>
        public static void SetLine(Label label, string text)
        {
            if (label == null) return;
            label.text = text ?? string.Empty;
            label.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
