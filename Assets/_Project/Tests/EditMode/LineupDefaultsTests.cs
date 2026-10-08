using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Meta;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui spec §13 — LineupDefaults: CreateDefault parity with
    /// CombatantFactory.LoadAiData (drift guard), AutoFill coordinates,
    /// NextFreeSlot.
    /// </summary>
    public class LineupDefaultsTests
    {
        private static void AssertSameAi(IGameDataProvider data, string classId, LineupEntryData entry)
        {
            (TacticSlot[] expectedSlots, HeroRoleAssignment expectedRole) = CombatantFactory.LoadAiData(data, classId);

            TacticSlot[] slots = CombatantFactory.ResolveTacticSlots(data, entry.TacticSlots);
            HeroRoleAssignment role = CombatantFactory.ResolveRole(entry.RolePosition, entry.RoleTarget,
                entry.RoleReaction, CombatantFactory.FallbackRole);

            Assert.AreEqual(expectedRole, role);

            // S5: entries are padded to 8 — the non-empty PREFIX resolves identically to
            // LoadAiData, the trailing padded slots are inert (no condition, no action).
            Assert.AreEqual(LineupDefaults.MaxTacticSlots, slots.Length, "padded to 8");
            for (int i = 0; i < expectedSlots.Length; i++)
            {
                Assert.AreEqual(expectedSlots[i], slots[i], $"slot {i}");
            }
            for (int i = expectedSlots.Length; i < slots.Length; i++)
            {
                AssertInert(slots[i], i);
            }
        }

        internal static void AssertInert(TacticSlot s, int i)
        {
            Assert.AreEqual(0, s.ConditionId, $"slot {i} condition");
            Assert.AreEqual(0, s.ActionId, $"slot {i} action");
            Assert.AreEqual(ActionCategory.None, s.ActionCategory, $"slot {i} → never a candidate");
            Assert.AreEqual(TargetSelector.None, s.ActionSelector);
        }

        [TestCase(MetaUiTestSupport.WarriorCharId, "Warrior")]
        [TestCase(MetaUiTestSupport.ArcherCharId, "Archer")]
        [TestCase(MetaUiTestSupport.NoClassCharId, "Unlisted")]
        public void CreateDefault_ResolvesIdenticallyTo_LoadAiData(int charId, string classId)
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            HeroInfo hero = MetaUiTestSupport.MakeHero("h1", charId);

            LineupEntryData entry = LineupDefaults.CreateDefault(data, hero, -300f, 50f);

            Assert.AreEqual("h1", entry.HeroId);
            Assert.AreEqual(-300f, entry.PosX);
            Assert.AreEqual(50f, entry.PosY);
            AssertSameAi(data, classId, entry);
        }

        [Test]
        public void CreateDefault_CopiesRowsAsStrings_SortedBySlotIndex()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            LineupEntryData entry = LineupDefaults.CreateDefault(data,
                MetaUiTestSupport.MakeHero("h1", MetaUiTestSupport.WarriorCharId), 0f, 0f);

            Assert.AreEqual("Advance", entry.RolePosition);
            Assert.AreEqual("Nearest", entry.RoleTarget);
            Assert.AreEqual("Protector", entry.RoleReaction);
            Assert.AreEqual(8, entry.TacticSlots.Count, "2 class rows + 6 empty (spec §8.4)");
            Assert.AreEqual(0, entry.TacticSlots[0].SlotIndex);
            Assert.AreEqual(1, entry.TacticSlots[1].SlotIndex);
            Assert.AreEqual("Enemy", entry.TacticSlots[1].ConditionTarget);
            Assert.AreEqual(30, entry.TacticSlots[1].ConditionParam);
            Assert.AreEqual(1.2f, entry.TacticSlots[1].UtilityScore);
            for (int i = 2; i < 8; i++)
            {
                TacticSlotData s = entry.TacticSlots[i];
                Assert.AreEqual(i, s.SlotIndex, "padding continues the SlotIndex sequence");
                Assert.IsTrue(LineupDefaults.IsEmptySlot(s));
                Assert.IsFalse(s.Enabled, "empty slot = disabled (2026-10-08)");
                Assert.AreEqual(LineupDefaults.EmptySlotUtility, s.UtilityScore);
            }
        }

        [Test]
        public void PadTacticSlots_PadsShortList_LeavesFullAlone()
        {
            var entry = new LineupEntryData();
            entry.TacticSlots.Add(new TacticSlotData { SlotIndex = 3, ConditionId = 1, ActionId = 2 });
            Assert.IsTrue(LineupDefaults.PadTacticSlots(entry));
            Assert.AreEqual(8, entry.TacticSlots.Count);
            Assert.AreEqual(4, entry.TacticSlots[1].SlotIndex, "continues after the highest index");
            Assert.IsFalse(LineupDefaults.PadTacticSlots(entry), "already 8");
        }

        [Test]
        public void CreateDefault_UnlistedClass_EightEmptySlots()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            LineupEntryData entry = LineupDefaults.CreateDefault(data,
                MetaUiTestSupport.MakeHero("h1", MetaUiTestSupport.NoClassCharId), 0f, 0f);
            Assert.AreEqual(8, entry.TacticSlots.Count);
            foreach (TacticSlotData s in entry.TacticSlots) Assert.IsTrue(LineupDefaults.IsEmptySlot(s));
        }

        [Test]
        public void CreateDefault_CapsAtEightSlots()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            for (int i = 2; i < 12; i++)
            {
                data.Add(new DefaultTacticData
                {
                    Id = 100 + i, ClassId = "Warrior", SlotIndex = i, ActionId = 1, bEnabled = true, UtilityScore = 1f,
                });
            }

            LineupEntryData entry = LineupDefaults.CreateDefault(data,
                MetaUiTestSupport.MakeHero("h1", MetaUiTestSupport.WarriorCharId), 0f, 0f);

            Assert.AreEqual(LineupDefaults.MaxTacticSlots, entry.TacticSlots.Count);
            Assert.AreEqual(7, entry.TacticSlots[7].SlotIndex);
        }

        [Test]
        public void AutoFill_FirstFiveSorted_CodePlacementCoordinates()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            var collection = MetaUiTestSupport.Collection(
                ("a", MetaUiTestSupport.WarriorCharId), ("b", MetaUiTestSupport.ArcherCharId),
                ("c", MetaUiTestSupport.WarriorCharId), ("d", MetaUiTestSupport.ArcherCharId),
                ("e", MetaUiTestSupport.WarriorCharId), ("f", MetaUiTestSupport.ArcherCharId));

            List<LineupEntryData> lineup = LineupDefaults.AutoFill(data, collection);

            Assert.AreEqual(5, lineup.Count);
            string[] expectedIds = { "a", "b", "c", "d", "e" };
            float[] expectedY = { -700f, -350f, 0f, 350f, 700f };
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(expectedIds[i], lineup[i].HeroId);
                Assert.AreEqual(-200f, lineup[i].PosX);               // zone XMax (front edge)
                Assert.AreEqual(expectedY[i], lineup[i].PosY, 1e-3f);
            }
        }

        [Test]
        public void AutoFill_SingleHero_Centered()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            var collection = MetaUiTestSupport.Collection(("a", MetaUiTestSupport.WarriorCharId));

            List<LineupEntryData> lineup = LineupDefaults.AutoFill(data, collection);

            Assert.AreEqual(1, lineup.Count);
            Assert.AreEqual(-200f, lineup[0].PosX);
            Assert.AreEqual(0f, lineup[0].PosY);
        }

        [Test]
        public void NextFreeSlot_EmptyLineup_ReturnsFirstSlot()
        {
            var zone = new PlayerZone(-1000f, -200f, -700f, 700f);

            (float x, float y) = LineupDefaults.NextFreeSlot(zone, new List<LineupEntryData>());

            Assert.AreEqual(-200f, x);
            Assert.AreEqual(-700f, y);
        }

        [Test]
        public void NextFreeSlot_SkipsOccupiedSlots_IncludingNearbyDraggedEntries()
        {
            var zone = new PlayerZone(-1000f, -200f, -700f, 700f);
            var existing = new List<LineupEntryData>
            {
                new LineupEntryData { HeroId = "a", PosX = -200f, PosY = -700f },  // exactly slot 0
                new LineupEntryData { HeroId = "b", PosX = -250f, PosY = -330f },  // dragged near slot 1 (-350)
                new LineupEntryData { HeroId = "c", PosX = -900f, PosY = 0f },     // far behind slot 2 -> not blocking
            };

            (float x, float y) = LineupDefaults.NextFreeSlot(zone, existing);

            Assert.AreEqual(-200f, x);
            Assert.AreEqual(0f, y, 1e-3f); // slot 2
        }

        [Test]
        public void NextFreeSlot_AllOccupied_FallsBackToSlotZero()
        {
            var zone = new PlayerZone(-1000f, -200f, -700f, 700f);
            var existing = new List<LineupEntryData>();
            for (int i = 0; i < 5; i++)
            {
                existing.Add(new LineupEntryData { HeroId = $"h{i}", PosX = -200f, PosY = zone.EvenlySpacedY(i, 5) });
            }

            (float x, float y) = LineupDefaults.NextFreeSlot(zone, existing);

            Assert.AreEqual(-200f, x);
            Assert.AreEqual(-700f, y);
        }
    }
}
