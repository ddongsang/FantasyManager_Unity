using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.UI;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>team-tactics §8.2~§8.4 — option lists, description text, weak-Skirmish suffix, leader pick (pure).</summary>
    public class TacticBarRulesTests
    {
        private static TeamInstructionData Row(int id, string cat, string value, string name, string effect = "e", string cost = "c") =>
            new TeamInstructionData { Id = id, Category = cat, Value = value, DisplayName = name, Effect = effect, Cost = cost };

        [Test]
        public void Options_FromRows_ByCategory_IdOrder()
        {
            var rows = new List<TeamInstructionData>
            {
                Row(4, "Op", "FocusFire", "일점사"),
                Row(2, "Move", "Skirmish", "유격"),
                Row(1, "Move", "ForcedMarch", "강행군"),
                Row(3, "Move", "Phalanx", "방진"),
                Row(5, "Op", "OpeningBurst", "초반 폭발"),
            };
            TacticOptions move = TacticOptions.Build(rows, "Move", typeof(MoveTactic));
            TacticOptions op = TacticOptions.Build(rows, "Op", typeof(OpTactic));

            CollectionAssert.AreEqual(new[] { "ForcedMarch", "Skirmish", "Phalanx" }, move.Values);
            CollectionAssert.AreEqual(new[] { "강행군", "유격", "방진" }, move.Names);
            CollectionAssert.AreEqual(new[] { "FocusFire", "OpeningBurst" }, op.Values);
            Assert.AreEqual(1, move.IndexOfValue("Skirmish"));
            Assert.AreEqual(-1, move.IndexOfValue("Nope"));
            Assert.AreEqual(-1, move.IndexOfValue(null));
        }

        [Test]
        public void Options_NoRows_FallsBackToEnumNamesWithoutNone()
        {
            TacticOptions move = TacticOptions.Build(new List<TeamInstructionData>(), "Move", typeof(MoveTactic));
            TacticOptions op = TacticOptions.Build(null, "Op", typeof(OpTactic));

            CollectionAssert.AreEqual(new[] { "ForcedMarch", "Skirmish", "Phalanx" }, move.Values);
            CollectionAssert.AreEqual(move.Values, move.Names, "enum names double as labels");
            CollectionAssert.AreEqual(new[] { "FocusFire", "OpeningBurst", "Preserve", "AllIn", "LastStand" }, op.Values);
            CollectionAssert.DoesNotContain(op.Values, "None");
        }

        [Test]
        public void Options_BlankDisplayName_UsesValue_DuplicateValueFirstWins()
        {
            var rows = new List<TeamInstructionData>
            {
                Row(1, "Move", "ForcedMarch", ""),
                Row(2, "Move", "ForcedMarch", "again"),
            };
            TacticOptions move = TacticOptions.Build(rows, "Move", null);
            Assert.AreEqual(1, move.Values.Count);
            Assert.AreEqual("ForcedMarch", move.Names[0]);
        }

        [Test]
        public void SkirmishWeak_WhenAtMostOneRanged()
        {
            Assert.IsTrue(TacticBarRules.IsSkirmishWeak(0));
            Assert.IsTrue(TacticBarRules.IsSkirmishWeak(1));
            Assert.IsFalse(TacticBarRules.IsSkirmishWeak(2));
            Assert.IsFalse(TacticBarRules.IsSkirmishWeak(5));
        }

        [Test]
        public void ItemLabel_SuffixOnlyOnWeakSkirmish()
        {
            Assert.AreEqual("유격 (효과 적음)", TacticBarRules.ItemLabel("Skirmish", "유격", true));
            Assert.AreEqual("유격", TacticBarRules.ItemLabel("Skirmish", "유격", false));
            Assert.AreEqual("방진", TacticBarRules.ItemLabel("Phalanx", "방진", true));
        }

        [Test]
        public void DescriptionLine_NameEffectCost()
        {
            Assert.AreEqual("강행군: 빠르게 / 대가: 쿨 증가", TacticBarRules.DescriptionLine("강행군", "빠르게", "쿨 증가"));
            Assert.AreEqual("강행군", TacticBarRules.DescriptionLine("강행군", "", ""), "no data row = just the name");
            Assert.AreEqual("강행군: 빠르게", TacticBarRules.DescriptionLine("강행군", "빠르게", null));
            Assert.AreEqual("강행군: 대가: 쿨 증가", TacticBarRules.DescriptionLine("강행군", null, "쿨 증가"));
        }

        [Test]
        public void DescriptionRows_MoveOpLeader_EmptyLeaderRowHidden()
        {
            DescriptionRow[] rows = TacticBarRules.DescriptionRows("a: x / 대가: y", "b: z / 대가: w", "");
            Assert.AreEqual(3, rows.Length);
            Assert.AreEqual("a: x / 대가: y", rows[0].Text);
            Assert.AreEqual("b: z / 대가: w", rows[1].Text);
            Assert.IsTrue(rows[0].Visible && rows[1].Visible);
            Assert.IsFalse(rows[2].Visible);
        }

        [Test]
        public void AllyLabel_TacticEditNeedsALivingAlly_OtherModesEveryLineupHero()
        {
            Assert.IsTrue(TacticBarRules.WantsAllyLabel(false, true, false), "DeckEdit / Setup: lineup hero");
            Assert.IsFalse(TacticBarRules.WantsAllyLabel(false, false, false), "not in the lineup");
            Assert.IsTrue(TacticBarRules.WantsAllyLabel(true, true, true), "TacticEdit: living ally");
            Assert.IsFalse(TacticBarRules.WantsAllyLabel(true, true, false), "TacticEdit: dead hero (no token) = no label");
            Assert.IsFalse(TacticBarRules.WantsAllyLabel(true, false, true), "not in the lineup");
        }

        [Test]
        public void LabelAnchorAbove_MovesUpByTheGap_PanelYGrowsDownward()
        {
            UnityEngine.Vector2 a = TacticBarRules.LabelAnchorAbove(new UnityEngine.Vector2(120f, 300f), 8f);
            Assert.AreEqual(120f, a.x, 1e-5f);
            Assert.AreEqual(292f, a.y, 1e-5f, "bottom edge 8 px above the HP bar top edge");
            Assert.AreEqual(300f, TacticBarRules.LabelAnchorAbove(new UnityEngine.Vector2(0f, 300f), 0f).y, 1e-5f);
        }

        // hero-roster §12.4: a label whose top would cross the limit is pinned to it (stays above, overlaps the head).
        [Test]
        public void LabelAnchorClampedY_PinsTheTopToTheLimit()
        {
            // label 56 high, limit 100: the anchor (bottom edge) may not go above 156
            Assert.AreEqual(200f, TacticBarRules.LabelAnchorClampedY(200f, 56f, 100f), 1e-5f, "clear: unchanged");
            Assert.AreEqual(156f, TacticBarRules.LabelAnchorClampedY(156f, 56f, 100f), 1e-5f, "exactly on the limit: unchanged");
            Assert.AreEqual(156f, TacticBarRules.LabelAnchorClampedY(155f, 56f, 100f), 1e-5f, "crosses: pinned");
            Assert.AreEqual(56f, TacticBarRules.LabelAnchorClampedY(10f, 56f, 0f), 1e-5f, "off the top of the panel: pinned");
        }

        [Test]
        public void LabelAnchorClampedY_NaN_LeavesTheAnchor()
        {
            Assert.IsTrue(float.IsNaN(TacticBarRules.LabelAnchorClampedY(float.NaN, 56f, 0f)));
            Assert.AreEqual(10f, TacticBarRules.LabelAnchorClampedY(10f, 56f, float.NaN), 1e-5f);
            Assert.AreEqual(10f, TacticBarRules.LabelAnchorClampedY(10f, float.NaN, 0f), 1e-5f);
        }

        [Test]
        public void LeaderChip_AlwaysFirstLineupHero()
        {
            // 2026-11-16: the chip no longer depends on the tactic — it is always the first lineup hero's.
            var heroes = new List<LineupEntryData>
            {
                null,
                new LineupEntryData { HeroId = "" },
                new LineupEntryData { HeroId = "h2" },
                new LineupEntryData { HeroId = "h3" },
            };
            Assert.AreEqual("h2", TacticBarRules.LeaderHeroId(heroes), "first usable entry in draft order");
            Assert.IsNull(TacticBarRules.LeaderHeroId(new List<LineupEntryData>()));
            Assert.IsNull(TacticBarRules.LeaderHeroId(null));
        }
    }
}
