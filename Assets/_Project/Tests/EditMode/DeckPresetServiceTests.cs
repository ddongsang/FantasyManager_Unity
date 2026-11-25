using System.Collections.Generic;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui spec §13 — DeckPresetService: size normalization, deep copy on
    /// Get/Save, out-of-range rejection (no event), Changed, SaveData
    /// round-trip through the real SaveService (temp path).
    /// </summary>
    public class DeckPresetServiceTests
    {
        private string _path;

        [SetUp]
        public void SetUp() => _path = MetaUiTestSupport.TempSavePath("deck_preset");

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(_path)) File.Delete(_path);
        }

        private SaveService LoadedSave()
        {
            var save = new SaveService(_path);
            save.Load();
            return save;
        }

        private static DeckPresetData MakePreset(string heroId, float x = -300f)
        {
            var preset = new DeckPresetData { MoveTactic = "Skirmish", OpTactic = "LastStand" };
            var entry = new LineupEntryData
            {
                HeroId = heroId, PosX = x, PosY = 10f,
                RolePosition = "Advance", RoleTarget = "LowestHP", RoleReaction = "Protector",
            };
            entry.TacticSlots.Add(new TacticSlotData
            {
                SlotIndex = 0, ConditionId = 1, ConditionTarget = "Enemy", ConditionParam = 30, ActionId = 2,
                Enabled = true, UtilityScore = 1.2f,
            });
            preset.Heroes.Add(entry);
            return preset;
        }

        [Test]
        public void Ctor_NormalizesEmptyListToMaxPresets_Fallback3()
        {
            SaveService save = LoadedSave(); // fresh slot -> 0 presets
            var service = new DeckPresetService(new FakeGameData(), save); // no Deck_MaxPresets -> 3

            Assert.AreEqual(3, service.MaxPresets);
            Assert.AreEqual(3, save.Data.DeckPresets.Count);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsFalse(save.Data.DeckPresets[i].InUse);
                Assert.IsFalse(service.IsValid(i));
            }
            Assert.AreEqual(0, service.LastUsedIndex);
        }

        [Test]
        public void Ctor_UsesConstantTableMax()
        {
            var data = new FakeGameData();
            data.SetConstant("Deck_MaxPresets", 5);

            var service = new DeckPresetService(data, LoadedSave());

            Assert.AreEqual(5, service.MaxPresets);
        }

        [Test]
        public void Save_StoresDeepCopy_DraftEditsDoNotLeak()
        {
            SaveService save = LoadedSave();
            var service = new DeckPresetService(new FakeGameData(), save);
            DeckPresetData draft = MakePreset("h1");

            service.Save(1, draft);
            draft.Heroes[0].PosX = 999f;
            draft.Heroes[0].TacticSlots[0].ConditionParam = 77;
            draft.Heroes.Add(new LineupEntryData { HeroId = "h2" });

            DeckPresetData stored = service.Get(1);
            Assert.IsTrue(stored.InUse);
            Assert.AreEqual(1, stored.Heroes.Count);
            Assert.AreEqual(-300f, stored.Heroes[0].PosX);
            Assert.AreEqual(30, stored.Heroes[0].TacticSlots[0].ConditionParam);
            Assert.AreEqual("Skirmish", stored.MoveTactic);
            Assert.AreEqual("LastStand", stored.OpTactic);
            Assert.IsTrue(service.IsValid(1));
            Assert.AreEqual(1, service.LastUsedIndex);
        }

        [Test]
        public void Get_ReturnsDeepCopy_EditsDoNotLeak()
        {
            var service = new DeckPresetService(new FakeGameData(), LoadedSave());
            service.Save(0, MakePreset("h1"));

            DeckPresetData copy = service.Get(0);
            copy.Heroes[0].RolePosition = "Retreat";
            copy.Heroes[0].TacticSlots.Clear();

            DeckPresetData again = service.Get(0);
            Assert.AreNotSame(copy, again);
            Assert.AreEqual("Advance", again.Heroes[0].RolePosition);
            Assert.AreEqual(1, again.Heroes[0].TacticSlots.Count);
        }

        [Test]
        public void OutOfRange_Rejected_NoEvent()
        {
            SaveService save = LoadedSave();
            var service = new DeckPresetService(new FakeGameData(), save);
            int fired = 0;
            service.Changed += () => fired++;

            Assert.IsNull(service.Get(-1));
            Assert.IsNull(service.Get(3));
            Assert.IsFalse(service.IsValid(3));
            service.Save(3, MakePreset("h1"));
            service.Save(-1, MakePreset("h1"));
            service.SetLastUsed(3);
            service.Save(0, null);

            Assert.AreEqual(0, fired);
            Assert.AreEqual(0, service.LastUsedIndex);
            Assert.IsFalse(File.Exists(_path)); // rejected paths never persist
        }

        [Test]
        public void Changed_FiresOnSaveAndSetLastUsed()
        {
            var service = new DeckPresetService(new FakeGameData(), LoadedSave());
            int fired = 0;
            service.Changed += () => fired++;

            service.Save(2, MakePreset("h1"));
            Assert.AreEqual(1, fired);
            Assert.AreEqual(2, service.LastUsedIndex);

            service.SetLastUsed(0);
            Assert.AreEqual(2, fired);
            Assert.AreEqual(0, service.LastUsedIndex);
        }

        [Test]
        public void Save_PersistsAndRoundTripsThroughJson()
        {
            var service = new DeckPresetService(new FakeGameData(), LoadedSave());
            service.Save(1, MakePreset("h1", x: -444f));

            Assert.IsTrue(File.Exists(_path));

            SaveService reloaded = LoadedSave();
            var service2 = new DeckPresetService(new FakeGameData(), reloaded);

            Assert.AreEqual(1, service2.LastUsedIndex);
            Assert.IsTrue(service2.IsValid(1));
            DeckPresetData p = service2.Get(1);
            Assert.AreEqual("Skirmish", p.MoveTactic); // team-tactics §10 — new fields round-trip
            Assert.AreEqual("LastStand", p.OpTactic);
            Assert.AreEqual("h1", p.Heroes[0].HeroId);
            Assert.AreEqual(-444f, p.Heroes[0].PosX);
            Assert.AreEqual("LowestHP", p.Heroes[0].RoleTarget);
            Assert.AreEqual(2, p.Heroes[0].TacticSlots[0].ActionId);
            Assert.AreEqual(1.2f, p.Heroes[0].TacticSlots[0].UtilityScore);
        }

        [Test]
        public void OldSave_WithoutPresetFields_LoadsAsEmptyNormalized()
        {
            // Pre-8단계 save JSON (no DeckPresets / LastUsedPresetIndex keys). Schema 2 = current (a schema-1 file is reset, deck-leader §4).
            File.WriteAllText(_path, "{\"SchemaVersion\":2,\"UserId\":\"u1\",\"Heroes\":[]}");
            SaveService save = LoadedSave();

            var service = new DeckPresetService(new FakeGameData(), save);

            Assert.AreEqual(2, save.Data.SchemaVersion);
            Assert.AreEqual(3, save.Data.DeckPresets.Count);
            Assert.AreEqual(0, service.LastUsedIndex);
        }

        [Test]
        public void SaveData_JsonUtility_RoundTrip()
        {
            var data = new SaveData { LastUsedPresetIndex = 2 };
            data.DeckPresets = new List<DeckPresetData> { MakePreset("h9") };

            SaveData back = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));

            Assert.AreEqual(2, back.LastUsedPresetIndex);
            Assert.AreEqual(1, back.DeckPresets.Count);
            Assert.AreEqual("h9", back.DeckPresets[0].Heroes[0].HeroId);
            Assert.AreEqual("Enemy", back.DeckPresets[0].Heroes[0].TacticSlots[0].ConditionTarget);
            Assert.AreEqual("Skirmish", back.DeckPresets[0].MoveTactic);
            Assert.AreEqual("LastStand", back.DeckPresets[0].OpTactic);
        }
    }
}
