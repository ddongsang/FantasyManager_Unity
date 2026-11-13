using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Meta;
using FantasyManager.UI;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui S4 §8.2 — FormationDraft: add (max 5 / duplicate reject), remove,
    /// move, role/slot/team-tactic edits set dirty, load/MarkClean clear it, and the
    /// draft is a deep copy (editing it never mutates the source preset).
    /// </summary>
    public class FormationDraftTests
    {
        private static readonly PlayerZone Zone = new(-1000f, -200f, -700f, 700f);

        private static FakeGameData Data() => MetaUiTestSupport.StandardProvider();

        private static HeroInfo Warrior(string id) => MetaUiTestSupport.MakeHero(id, MetaUiTestSupport.WarriorCharId);

        private static DeckPresetData PresetWith(params string[] heroIds)
        {
            FakeGameData data = Data();
            var preset = new DeckPresetData { InUse = true, MoveTactic = "Phalanx", OpTactic = "Preserve" };
            for (int i = 0; i < heroIds.Length; i++)
            {
                preset.Heroes.Add(LineupDefaults.CreateDefault(data, Warrior(heroIds[i]), -300f, i * 100f));
            }
            return preset;
        }

        [Test]
        public void Add_AtPosition_ClassDefaults_SetsDirty()
        {
            var draft = new FormationDraft();
            LineupEntryData e = draft.Add(Data(), Warrior("h1"), -650f, 120f, Zone);

            Assert.IsNotNull(e);
            Assert.AreEqual(1, draft.Count);
            Assert.AreEqual(-650f, e.PosX);                  // drop position kept (inside the zone)
            Assert.AreEqual(120f, e.PosY);
            Assert.AreEqual("Advance", e.RolePosition);      // class default role copied
            Assert.AreEqual(8, e.TacticSlots.Count);         // 2 class default slots + 6 empty (S5 padding)
            Assert.IsTrue(draft.IsDirty);
        }

        [Test]
        public void Add_ClampsDropPositionToZone()
        {
            var draft = new FormationDraft();
            LineupEntryData e = draft.Add(Data(), Warrior("h1"), 400f, -950f, Zone); // enemy side, below Y min
            Assert.AreEqual(-200f, e.PosX);
            Assert.AreEqual(-700f, e.PosY);
        }

        [Test]
        public void Add_RejectsDuplicateAndSixth()
        {
            var draft = new FormationDraft();
            FakeGameData data = Data();
            for (int i = 0; i < 5; i++) Assert.IsNotNull(draft.Add(data, Warrior("h" + i), -500f, i * 100f, Zone));

            Assert.IsTrue(draft.IsFull);
            Assert.IsNull(draft.Add(data, Warrior("h5"), -500f, 0f, Zone), "6th hero rejected");
            Assert.AreEqual(5, draft.Count);

            var small = new FormationDraft();
            small.Add(data, Warrior("dup"), -500f, 0f, Zone);
            Assert.IsNull(small.Add(data, Warrior("dup"), -400f, 0f, Zone), "duplicate rejected");
            Assert.AreEqual(1, small.Count);
        }

        [Test]
        public void Remove_And_Move()
        {
            var draft = new FormationDraft(PresetWith("a", "b"));
            Assert.IsFalse(draft.IsDirty);

            Assert.IsTrue(draft.Move("a", -800f, 123f));
            Assert.AreEqual(-800f, draft.Find("a").PosX);
            Assert.AreEqual(123f, draft.Find("a").PosY);
            Assert.IsTrue(draft.IsDirty);

            draft.MarkClean();
            Assert.IsTrue(draft.Remove("b"));
            Assert.IsFalse(draft.Contains("b"));
            Assert.IsTrue(draft.IsDirty);

            draft.MarkClean();
            Assert.IsFalse(draft.Remove("missing"));
            Assert.IsFalse(draft.Move("missing", 0f, 0f));
            Assert.IsFalse(draft.IsDirty, "failed edits do not set dirty");
        }

        [Test]
        public void RoleSlotTacticEdits_SetDirty()
        {
            var draft = new FormationDraft(PresetWith("a"));

            Assert.IsTrue(draft.SetRole("a", RoleAxis.Target, "LowestHP"));
            Assert.AreEqual("LowestHP", draft.Find("a").RoleTarget);
            Assert.IsTrue(draft.IsDirty);

            draft.MarkClean();
            Assert.IsTrue(draft.SetSlotCondition("a", 0, 2));
            Assert.IsTrue(draft.SetSlotTarget("a", 0, "Ally"));
            Assert.IsTrue(draft.SetSlotParam("a", 0, 40));
            Assert.IsTrue(draft.SetSlotAction("a", 0, 3));
            Assert.IsTrue(draft.SetSlotEnabled("a", 0, false));
            TacticSlotData s = draft.Find("a").TacticSlots[0];
            Assert.AreEqual(2, s.ConditionId);
            Assert.AreEqual("Ally", s.ConditionTarget);
            Assert.AreEqual(40, s.ConditionParam);
            Assert.AreEqual(3, s.ActionId);
            Assert.IsFalse(s.Enabled);
            Assert.IsTrue(draft.IsDirty);

            draft.MarkClean();
            Assert.IsFalse(draft.SetSlotParam("a", 99, 1), "out-of-range slot rejected");
            Assert.IsFalse(draft.IsDirty);

            Assert.IsTrue(draft.SetMoveTactic("Skirmish"));
            Assert.AreEqual("Skirmish", draft.MoveTactic);
            Assert.IsTrue(draft.IsDirty);
        }

        // team-tactics §8.5 — the two tactic slots: empty rejected, unchanged value = no edit, a change sets dirty.
        [Test]
        public void TacticEdits_EmptyRejected_SameValueNoChange_ChangeSetsDirty()
        {
            var draft = new FormationDraft(PresetWith("a")); // Phalanx / Preserve
            Assert.AreEqual("Phalanx", draft.MoveTactic);
            Assert.AreEqual("Preserve", draft.OpTactic);

            Assert.IsFalse(draft.SetMoveTactic(null));
            Assert.IsFalse(draft.SetMoveTactic(string.Empty));
            Assert.IsFalse(draft.SetOpTactic(string.Empty));
            Assert.IsFalse(draft.SetMoveTactic("Phalanx"), "same value = no change");
            Assert.IsFalse(draft.SetOpTactic("Preserve"), "same value = no change");
            Assert.IsFalse(draft.IsDirty);
            Assert.AreEqual("Phalanx", draft.MoveTactic);

            Assert.IsTrue(draft.SetOpTactic("LastStand"));
            Assert.AreEqual("LastStand", draft.OpTactic);
            Assert.AreEqual("Phalanx", draft.MoveTactic, "the other slot untouched");
            Assert.IsTrue(draft.IsDirty);

            draft.MarkClean();
            Assert.IsTrue(draft.SetMoveTactic("ForcedMarch"));
            Assert.IsTrue(draft.IsDirty);
            Assert.AreEqual("ForcedMarch", draft.ToPreset().MoveTactic);
            Assert.AreEqual("LastStand", draft.ToPreset().OpTactic);
        }

        // team-tactics §10 — blank tactic cells (old save / empty) load as the defaults, not dirty.
        [Test]
        public void Load_EmptyTactics_FilledWithDefaults_NotDirty()
        {
            var preset = new DeckPresetData { InUse = true, MoveTactic = null, OpTactic = string.Empty };
            var draft = new FormationDraft(preset);

            Assert.AreEqual(DeckPresetData.DefaultMoveTactic, draft.MoveTactic);
            Assert.AreEqual(DeckPresetData.DefaultOpTactic, draft.OpTactic);
            Assert.AreEqual("ForcedMarch", draft.MoveTactic);
            Assert.AreEqual("FocusFire", draft.OpTactic);
            Assert.IsFalse(draft.IsDirty);
            Assert.IsNull(preset.MoveTactic, "source untouched (deep copy)");
        }

        [Test]
        public void Load_ResetsDirty_AndSkipsMissingHeroes()
        {
            var draft = new FormationDraft();
            draft.Add(Data(), Warrior("x"), -500f, 0f, Zone);
            Assert.IsTrue(draft.IsDirty);

            var existing = new HashSet<string> { "a" };
            draft.Load(PresetWith("a", "gone"), id => existing.Contains(id));

            Assert.IsFalse(draft.IsDirty);
            Assert.AreEqual(1, draft.Count);
            Assert.IsTrue(draft.Contains("a"));
            Assert.IsFalse(draft.Contains("gone"));
            Assert.AreEqual("Phalanx", draft.MoveTactic);
            Assert.AreEqual("Preserve", draft.OpTactic);
        }

        [Test]
        public void Load_SkipsDuplicateOverFiveAndMissing_ResetsDirty()
        {
            var draft = new FormationDraft();
            draft.Add(Data(), Warrior("x"), -500f, 0f, Zone);
            Assert.IsTrue(draft.IsDirty);

            // a, a(dup), gone(missing), b, c, d, e, f → keep a,b,c,d,e (max 5).
            DeckPresetData preset = PresetWith("a", "a", "gone", "b", "c", "d", "e", "f");
            draft.Load(preset, id => id != "gone");

            Assert.IsFalse(draft.IsDirty);
            Assert.AreEqual(5, draft.Count);
            string[] expected = { "a", "b", "c", "d", "e" };
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], draft.Heroes[i].HeroId);
            Assert.IsFalse(draft.Contains("gone"));
            Assert.IsFalse(draft.Contains("f"));
        }

        [Test]
        public void ToPreset_AfterLoad_EqualsInput_AsDeepCopy()
        {
            DeckPresetData source = PresetWith("a", "b");
            var draft = new FormationDraft(source);

            DeckPresetData copy = draft.ToPreset();

            Assert.AreEqual(UnityEngine.JsonUtility.ToJson(source), UnityEngine.JsonUtility.ToJson(copy));
            Assert.AreNotSame(source, copy);
            Assert.AreNotSame(source.Heroes[0], copy.Heroes[0]);
            Assert.AreNotSame(source.Heroes[0].TacticSlots[0], copy.Heroes[0].TacticSlots[0]);
        }

        [Test]
        public void Load_PadsShortSlotLists_ToEight_NotDirty()
        {
            var preset = new DeckPresetData { InUse = true };
            var e = new LineupEntryData { HeroId = "a" };
            e.TacticSlots.Add(new TacticSlotData { SlotIndex = 0, ConditionId = 1, ActionId = 2, Enabled = true });
            e.TacticSlots.Add(new TacticSlotData { SlotIndex = 1, ConditionId = 0, ActionId = 1, Enabled = true });
            preset.Heroes.Add(e);

            var draft = new FormationDraft(preset);

            Assert.AreEqual(8, draft.Find("a").TacticSlots.Count);
            Assert.IsTrue(LineupDefaults.IsEmptySlot(draft.Find("a").TacticSlots[7]));
            Assert.IsFalse(draft.IsDirty, "padding on load is not an edit");
            Assert.AreEqual(2, preset.Heroes[0].TacticSlots.Count, "source untouched (deep copy)");
        }

        [Test]
        public void Load_ZeroSlotEntry_SeededWithClassDefaults_ThenPadded()
        {
            // §8.7: an empty slot list means "class default" — Load must not turn it into 8 inert slots.
            FakeGameData data = Data();
            HeroInfo hero = Warrior("a");
            var preset = new DeckPresetData { InUse = true };
            preset.Heroes.Add(new LineupEntryData { HeroId = "a", PosX = -300f, PosY = 0f }); // 0 slots

            var draft = new FormationDraft();
            draft.Load(preset, null, id => LineupDefaults.ClassDefaultSlots(data, id == "a" ? hero : null));

            List<TacticSlotData> slots = draft.Find("a").TacticSlots;
            Assert.AreEqual(8, slots.Count);
            Assert.IsFalse(LineupDefaults.IsEmptySlot(slots[0]), "class row 0 seeded");
            Assert.IsFalse(LineupDefaults.IsEmptySlot(slots[1]), "class row 1 seeded");
            for (int i = 2; i < 8; i++) Assert.IsTrue(LineupDefaults.IsEmptySlot(slots[i]));
            Assert.IsFalse(draft.IsDirty);

            // Assembled prefix == the class default (what the 0-slot entry meant).
            (TacticSlot[] classSlots, _) = CombatantFactory.LoadAiData(data, "Warrior");
            TacticSlot[] resolved = CombatantFactory.ResolveTacticSlots(data, slots);
            for (int i = 0; i < classSlots.Length; i++) Assert.AreEqual(classSlots[i], resolved[i], $"slot {i}");

            // Without the delegate: pad only (old behaviour, explicit).
            var bare = new FormationDraft();
            bare.Load(preset);
            Assert.IsTrue(LineupDefaults.IsEmptySlot(bare.Find("a").TacticSlots[0]));
        }

        [Test]
        public void Load_NormalizesActionlessEnabledSlots_ToDisabled_NotDirty()
        {
            // Older saves padded empty slots with Enabled true; an action-less slot must load disabled.
            var preset = new DeckPresetData { InUse = true };
            var e = new LineupEntryData { HeroId = "a" };
            e.TacticSlots.Add(new TacticSlotData { SlotIndex = 0, ConditionId = 0, ActionId = 1, Enabled = true });
            e.TacticSlots.Add(new TacticSlotData { SlotIndex = 1, ConditionId = 0, ActionId = 0, Enabled = true });
            e.TacticSlots.Add(new TacticSlotData { SlotIndex = 2, ConditionId = 0, ActionId = 2, Enabled = false });
            preset.Heroes.Add(e);

            var draft = new FormationDraft(preset);
            List<TacticSlotData> slots = draft.Find("a").TacticSlots;

            Assert.IsTrue(slots[0].Enabled, "slot with an action untouched");
            Assert.IsFalse(slots[1].Enabled, "action-less + enabled → disabled");
            Assert.IsFalse(slots[2].Enabled, "manually disabled action stays disabled");
            for (int i = 3; i < 8; i++) Assert.IsFalse(slots[i].Enabled, "padding is disabled");
            Assert.IsFalse(draft.IsDirty);
            Assert.IsTrue(preset.Heroes[0].TacticSlots[1].Enabled, "source untouched (deep copy)");
        }

        [Test]
        public void MoveSlot_SwapsAndRenumbers_EdgesRejected()
        {
            var draft = new FormationDraft(PresetWith("a"));
            LineupEntryData a = draft.Find("a");
            TacticSlotData first = a.TacticSlots[0];
            TacticSlotData second = a.TacticSlots[1];

            Assert.IsTrue(draft.MoveSlot("a", 0, +1));       // ▼ on row 0
            Assert.AreSame(second, a.TacticSlots[0]);
            Assert.AreSame(first, a.TacticSlots[1]);
            for (int i = 0; i < 8; i++) Assert.AreEqual(i, a.TacticSlots[i].SlotIndex, "renumbered 0..7");
            Assert.IsTrue(draft.IsDirty);

            draft.MarkClean();
            Assert.IsFalse(draft.MoveSlot("a", 0, -1), "first ▲");
            Assert.IsFalse(draft.MoveSlot("a", 7, +1), "last ▼");
            Assert.IsFalse(draft.MoveSlot("a", 3, 2), "only ±1");
            Assert.IsFalse(draft.MoveSlot("missing", 1, -1));
            Assert.IsFalse(draft.IsDirty);

            Assert.IsTrue(draft.MoveSlot("a", 1, -1));       // ▲ back
            Assert.AreSame(first, a.TacticSlots[0]);
        }

        [Test]
        public void Load_Null_IsEmptyPreset()
        {
            var draft = new FormationDraft(null);
            Assert.AreEqual(0, draft.Count);
            Assert.AreEqual("ForcedMarch", draft.MoveTactic); // default tactics (team-tactics §10)
            Assert.AreEqual("FocusFire", draft.OpTactic);
            Assert.IsFalse(draft.IsDirty);
        }

        [Test]
        public void DeepCopy_EditingDraftNeverMutatesSource()
        {
            DeckPresetData source = PresetWith("a");
            var draft = new FormationDraft(source);

            draft.Move("a", -999f, 1f);
            draft.SetRole("a", RoleAxis.Position, "Flank");
            draft.SetSlotParam("a", 0, 77);
            draft.SetMoveTactic("Skirmish");
            draft.SetOpTactic("AllIn");
            draft.Add(Data(), Warrior("b"), -500f, 0f, Zone);

            LineupEntryData src = source.Heroes[0];
            Assert.AreEqual(1, source.Heroes.Count);
            Assert.AreEqual(-300f, src.PosX);
            Assert.AreEqual("Advance", src.RolePosition);
            Assert.AreNotEqual(77, src.TacticSlots[0].ConditionParam);
            Assert.AreEqual("Phalanx", source.MoveTactic);
            Assert.AreEqual("Preserve", source.OpTactic);

            // ToPreset is a copy too.
            DeckPresetData saved = draft.ToPreset();
            saved.Heroes[0].PosX = 5f;
            Assert.AreEqual(-999f, draft.Find("a").PosX);
        }
    }
}
