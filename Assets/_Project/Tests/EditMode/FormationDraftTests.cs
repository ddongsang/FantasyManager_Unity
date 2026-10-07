using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.Meta;
using FantasyManager.UI;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui S4 §8.2 — FormationDraft: add (max 5 / duplicate reject), remove,
    /// move, role/slot/stance edits set dirty, load/MarkClean clear it, and the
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
            var preset = new DeckPresetData { InUse = true, TeamStance = "Defensive" };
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
            Assert.AreEqual(2, e.TacticSlots.Count);         // class default slots copied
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
        public void RoleSlotStanceEdits_SetDirty()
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

            Assert.IsTrue(draft.SetStance("Aggressive"));
            Assert.AreEqual("Aggressive", draft.TeamStance);
            Assert.IsTrue(draft.IsDirty);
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
            Assert.AreEqual("Defensive", draft.TeamStance);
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
        public void Load_Null_IsEmptyPreset()
        {
            var draft = new FormationDraft(null);
            Assert.AreEqual(0, draft.Count);
            Assert.AreEqual("Balanced", draft.TeamStance);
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
            draft.SetStance("Aggressive");
            draft.Add(Data(), Warrior("b"), -500f, 0f, Zone);

            LineupEntryData src = source.Heroes[0];
            Assert.AreEqual(1, source.Heroes.Count);
            Assert.AreEqual(-300f, src.PosX);
            Assert.AreEqual("Advance", src.RolePosition);
            Assert.AreNotEqual(77, src.TacticSlots[0].ConditionParam);
            Assert.AreEqual("Defensive", source.TeamStance);

            // ToPreset is a copy too.
            DeckPresetData saved = draft.ToPreset();
            saved.Heroes[0].PosX = 5f;
            Assert.AreEqual(-999f, draft.Find("a").PosX);
        }
    }
}
