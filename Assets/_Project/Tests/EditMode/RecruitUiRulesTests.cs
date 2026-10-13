using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.UI;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// acquisition spec §10.5 (A3.2) — pure rules behind RecruitScreen / RecruitStartPopup: which slot cards
    /// show, the usage label, tag max enforcement, popup pre-fill, name joining. The screens themselves need
    /// a VisualTreeAsset (not constructible in EditMode).
    /// </summary>
    public class RecruitUiRulesTests
    {
        // ── Slot visibility ──────────────────────────────────────────────

        [Test]
        public void ConfiguredSlots_AreAlwaysShown_InAnyState()
        {
            foreach (SlotState state in new[] { SlotState.Empty, SlotState.Running, SlotState.Ready })
            {
                Assert.IsTrue(RecruitUiRules.IsSlotVisible(0, 3, state));
                Assert.IsTrue(RecruitUiRules.IsSlotVisible(2, 3, state));
            }
        }

        [Test]
        public void PreservedExtraSlot_IsShownOnlyWhileInUse()
        {
            Assert.IsFalse(RecruitUiRules.IsSlotVisible(3, 3, SlotState.Empty), "empty extra slot is hidden");
            Assert.IsTrue(RecruitUiRules.IsSlotVisible(3, 3, SlotState.Running));
            Assert.IsTrue(RecruitUiRules.IsSlotVisible(4, 3, SlotState.Ready));
        }

        [Test]
        public void UsageText_ShowsInUseOverConfigured()
        {
            Assert.AreEqual("슬롯 1 / 3 사용", RecruitUiRules.UsageText(1, 3));
            Assert.AreEqual("슬롯 0 / 3 사용", RecruitUiRules.UsageText(0, 3));
        }

        // ── Tag selection ────────────────────────────────────────────────

        [Test]
        public void ToggleTag_AddsUpToMax_ThenRefusesNewOnes_ButAlwaysAllowsRemoval()
        {
            var selected = new List<string>();

            Assert.IsTrue(RecruitUiRules.ToggleTag(selected, "A", 2));
            Assert.IsTrue(RecruitUiRules.ToggleTag(selected, "B", 2));
            Assert.IsFalse(RecruitUiRules.ToggleTag(selected, "C", 2), "at max: a new tag is refused");
            CollectionAssert.AreEqual(new[] { "A", "B" }, selected);

            Assert.IsTrue(RecruitUiRules.ToggleTag(selected, "A", 2), "a selected tag toggles off even at max");
            CollectionAssert.AreEqual(new[] { "B" }, selected);
            Assert.IsTrue(RecruitUiRules.ToggleTag(selected, "C", 2));
            CollectionAssert.AreEqual(new[] { "B", "C" }, selected, "click order is kept");
        }

        [Test]
        public void ToggleTag_ZeroMax_AddsNothing_AndBadInputIsIgnored()
        {
            var selected = new List<string>();
            Assert.IsFalse(RecruitUiRules.ToggleTag(selected, "A", 0));
            Assert.IsFalse(RecruitUiRules.ToggleTag(selected, "", 2));
            Assert.IsFalse(RecruitUiRules.ToggleTag(null, "A", 2));
            CollectionAssert.IsEmpty(selected);
        }

        [Test]
        public void IsFull_TrueAtOrAboveMax()
        {
            Assert.IsFalse(RecruitUiRules.IsFull(1, 2));
            Assert.IsTrue(RecruitUiRules.IsFull(2, 2));
            Assert.IsTrue(RecruitUiRules.IsFull(0, 0));
        }

        // ── Pre-fill ─────────────────────────────────────────────────────

        [Test]
        public void Prefill_KeepsRememberedOrder_DropsUnknownAndDuplicates_AndCutsToMax()
        {
            var valid = new[] { "A", "B", "C", "D" };

            List<string> result = RecruitUiRules.Prefill(new[] { "C", "X", "A", "C", "B" }, valid, 2);

            CollectionAssert.AreEqual(new[] { "C", "A" }, result);
        }

        [Test]
        public void Prefill_NullOrEmptyInput_GivesAnEmptyMutableList()
        {
            var valid = new[] { "A" };
            CollectionAssert.IsEmpty(RecruitUiRules.Prefill(null, valid, 3));
            CollectionAssert.IsEmpty(RecruitUiRules.Prefill(new string[0], valid, 3));
            CollectionAssert.IsEmpty(RecruitUiRules.Prefill(new[] { "A" }, null, 3));
            CollectionAssert.IsEmpty(RecruitUiRules.Prefill(new[] { "A" }, valid, 0));

            List<string> result = RecruitUiRules.Prefill(null, valid, 3);
            result.Add("A"); // the popup mutates it
            Assert.AreEqual(1, result.Count);
        }

        // ── Names ────────────────────────────────────────────────────────

        [Test]
        public void JoinNames_UsesDisplayNames_FallsBackToTheToken()
        {
            var names = new Dictionary<string, string> { { "Class_Warrior", "전사" }, { "P_Brave", "용감" } };

            Assert.AreEqual("전사 · 용감", RecruitUiRules.JoinNames(new[] { "Class_Warrior", "P_Brave" }, names));
            Assert.AreEqual("전사 · Unknown", RecruitUiRules.JoinNames(new[] { "Class_Warrior", "Unknown" }, names));
            Assert.AreEqual(string.Empty, RecruitUiRules.JoinNames(new string[0], names));
            Assert.AreEqual(string.Empty, RecruitUiRules.JoinNames(null, names));
        }
    }
}
