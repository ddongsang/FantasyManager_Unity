using System;
using System.Collections.Generic;
using System.IO;
using FantasyManager.Data;
using FantasyManager.Editor.Map;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// map-terrain §10.1 / §11 (M6b): <c>EnemyDeckExport_CopiesAll</c> and <c>EnemyDeckExport_ResolvesLeader</c>.
    /// The exporter core runs against a temp table file + hand-made game data — the real EnemyDeckTable.json is never touched.
    /// </summary>
    public class EnemyDeckExporterTests
    {
        private string _dir;
        private string _table;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "fm-edx-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _table = Path.Combine(_dir, "EnemyDeckTable.json");
            EnemyDeckTableFile.Write(_table, new List<EnemyDeckData> { Existing(1), Existing(5) });
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
            catch (IOException) { /* best effort */ }
        }

        private static EnemyDeckGameData Game() => new EnemyDeckGameData
        {
            CharacterIds = new HashSet<int> { 1, 2 },
            PersonalityIds = new HashSet<int> { 1, 2 },
            BasicSkillIds = new HashSet<int> { 1, 2 },
            LeaderTraitIds = new HashSet<int> { 1, 2 },
        };

        private static EnemyDeckData Existing(int id)
        {
            var d = new EnemyDeckData
            {
                Id = id, Name = $"existing {id}",
                Heroes = new List<HeroInfo> { EnemyDeckValidatorTests.Hero($"E{id}_0") },
                Deck = new DeckPresetData { InUse = true, LeaderHeroId = $"E{id}_0" },
            };
            d.Deck.Heroes.Add(new LineupEntryData { HeroId = $"E{id}_0", PosX = -500f, PosY = 0f });
            return d;
        }

        // A player-style hero: personal fields filled so the clearing is observable.
        private static HeroInfo PlayerHero(string guid, string name, int characterId)
        {
            HeroInfo h = EnemyDeckValidatorTests.Hero(guid, characterId);
            h.OwnerPlayerId = "player-1";
            h.DisplayName = name;
            h.Level = 7;
            h.Experience = 99;
            h.BreedCooldownEndsAtTicks = 123456789L;
            h.AcquiredAtTicks = 987654321L;
            h.Badges = (int)HeroBadge.New;
            h.Equipment.Add(default(EquipmentSlot));
            h.Genetic.PersonalityPool.AddAllele(1, 2);
            h.Genetic.BasicSkillPool.AddAllele(1, 1);
            h.Genetic.BasicSkillPool.AddAllele(2, 1);
            h.Genetic.LeaderTraitPool.AddAllele(1, 2);
            h.Genetic.BirthSeed = 42;
            return h;
        }

        private static LineupEntryData Entry(string id, float x, float y)
        {
            var e = new LineupEntryData
            {
                HeroId = id, PosX = x, PosY = y,
                RolePosition = "Flank", RoleTarget = "LowestHP", RoleReaction = "Protector",
            };
            for (int k = 0; k < 8; k++)
                e.TacticSlots.Add(new TacticSlotData { SlotIndex = k, ConditionId = k, ConditionTarget = "Enemy", ConditionParam = 10 * k, ActionId = k + 1, Enabled = k % 2 == 0, UtilityScore = 1.5f + k });
            e.Waypoints.Add(new WaypointData(-300f, 100f));
            e.Waypoints.Add(new WaypointData(-100f, -50f));
            return e;
        }

        private static SaveData Save(string leader = "guid-b", params string[] lineupIds)
        {
            var s = new SaveData();
            s.Heroes.Add(PlayerHero("guid-a", "리나", 1));
            s.Heroes.Add(PlayerHero("guid-b", "", 2));
            s.Heroes.Add(PlayerHero("guid-c", "그라르", 1));

            s.DeckPresets.Add(new DeckPresetData { InUse = false });                       // slot 0: empty
            var preset = new DeckPresetData { InUse = true, MoveTactic = "Phalanx", OpTactic = "AllIn", LeaderHeroId = leader };
            string[] ids = lineupIds.Length > 0 ? lineupIds : new[] { "guid-a", "guid-b" };
            for (int k = 0; k < ids.Length; k++) preset.Heroes.Add(Entry(ids[k], -600f + 100f * k, 50f * k));
            s.DeckPresets.Add(preset);                                                      // slot 1
            return s;
        }

        private List<EnemyDeckData> ReadTable()
        {
            Assert.IsTrue(EnemyDeckTableFile.TryRead(_table, out List<EnemyDeckData> rows, out string error), error);
            return rows;
        }

        // ── EnemyDeckExport_CopiesAll ───────────────────────────────────────

        [Test]
        public void EnemyDeckExport_CopiesAll()
        {
            SaveData save = Save();
            EnemyDeckExportResult r = EnemyDeckExporter.Export(save, 1, "", _table, Game());

            Assert.IsTrue(r.Success, string.Join(" | ", r.Messages));
            Assert.IsTrue(r.Written);
            Assert.AreEqual(6, r.NewId, "max existing Id (5) + 1");

            List<EnemyDeckData> rows = ReadTable();
            Assert.AreEqual(3, rows.Count);
            CollectionAssert.AreEqual(new[] { 1, 5, 6 }, new[] { rows[0].Id, rows[1].Id, rows[2].Id }, "rows sorted by Id");
            Assert.AreEqual("existing 1", rows[0].Name, "existing rows untouched");
            Assert.AreEqual("existing 5", rows[1].Name);

            EnemyDeckData d = rows[2];
            Assert.AreEqual("Deck 6", d.Name, "empty name → \"Deck {Id}\"");
            Assert.AreEqual(2, d.Heroes.Count);

            // Hero ids renamed E{Id}_{k}; genetics / name / level kept; personal fields cleared.
            HeroInfo h0 = d.Heroes[0], h1 = d.Heroes[1];
            Assert.AreEqual("E6_0", h0.HeroId);
            Assert.AreEqual("E6_1", h1.HeroId);
            Assert.AreEqual("enemy", h0.OwnerPlayerId);
            Assert.AreEqual("리나", h0.DisplayName);
            Assert.AreEqual("", h1.DisplayName);
            Assert.AreEqual(7, h0.Level);
            Assert.AreEqual(1, h0.Genetic.CharacterId);
            Assert.AreEqual(2, h1.Genetic.CharacterId);
            Assert.AreEqual(42, h0.Genetic.BirthSeed);
            Assert.AreEqual(1, h0.Genetic.PersonalityPool.Entries.Count);
            Assert.AreEqual(2, h0.Genetic.PersonalityPool.Entries[0].Count);
            Assert.AreEqual(2, h0.Genetic.BasicSkillPool.Entries.Count, "pools copied whole");
            Assert.AreEqual(1, h0.Genetic.ExpressedLeaderTrait);
            Assert.AreEqual(0, h0.Experience);
            Assert.AreEqual(0L, h0.BreedCooldownEndsAtTicks);
            Assert.AreEqual(0L, h0.AcquiredAtTicks);
            Assert.AreEqual(0, h0.Badges);
            Assert.AreEqual(0, h0.Equipment.Count);

            // Lineup: HeroId renamed, everything else as saved (coordinates NOT mirrored).
            DeckPresetData deck = d.Deck;
            Assert.IsTrue(deck.InUse);
            Assert.AreEqual(2, deck.Heroes.Count);
            LineupEntryData e0 = deck.Heroes[0], e1 = deck.Heroes[1];
            Assert.AreEqual("E6_0", e0.HeroId);
            Assert.AreEqual("E6_1", e1.HeroId);
            Assert.AreEqual(-600f, e0.PosX);
            Assert.AreEqual(0f, e0.PosY);
            Assert.AreEqual(-500f, e1.PosX);
            Assert.AreEqual(50f, e1.PosY);
            Assert.AreEqual("Flank", e0.RolePosition);
            Assert.AreEqual("LowestHP", e0.RoleTarget);
            Assert.AreEqual("Protector", e0.RoleReaction);
            Assert.AreEqual(8, e0.TacticSlots.Count, "all 8 tactic rows kept");
            TacticSlotData t3 = e0.TacticSlots[3];
            Assert.AreEqual(3, t3.SlotIndex);
            Assert.AreEqual(3, t3.ConditionId);
            Assert.AreEqual("Enemy", t3.ConditionTarget);
            Assert.AreEqual(30, t3.ConditionParam);
            Assert.AreEqual(4, t3.ActionId);
            Assert.IsFalse(t3.Enabled);
            Assert.AreEqual(4.5f, t3.UtilityScore);
            Assert.AreEqual(2, e0.Waypoints.Count);
            Assert.AreEqual(-300f, e0.Waypoints[0].X);
            Assert.AreEqual(100f, e0.Waypoints[0].Y);
            Assert.AreEqual(-100f, e0.Waypoints[1].X);
            Assert.AreEqual(-50f, e0.Waypoints[1].Y);
            Assert.AreEqual("Phalanx", deck.MoveTactic);
            Assert.AreEqual("AllIn", deck.OpTactic);

            // The save is not modified (deep copies).
            Assert.AreEqual("guid-a", save.Heroes[0].HeroId);
            Assert.AreEqual("player-1", save.Heroes[0].OwnerPlayerId);
            Assert.AreEqual(99, save.Heroes[0].Experience);
            Assert.AreEqual(1, save.Heroes[0].Equipment.Count);
            Assert.AreEqual("guid-a", save.DeckPresets[1].Heroes[0].HeroId);
            Assert.IsFalse(ReferenceEquals(save.DeckPresets[1].Heroes[0].TacticSlots, e0.TacticSlots));
        }

        [Test]
        public void EnemyDeckExport_UsesTheGivenName_AndTrimsIt()
        {
            EnemyDeckExportResult r = EnemyDeckExporter.Export(Save(), 1, "  좌측 우회 ", _table, Game());
            Assert.IsTrue(r.Success, string.Join(" | ", r.Messages));
            Assert.AreEqual("좌측 우회", ReadTable()[2].Name);
        }

        [Test]
        public void EnemyDeckExport_TwoExports_GetConsecutiveIds()
        {
            Assert.AreEqual(6, EnemyDeckExporter.Export(Save(), 1, "a", _table, Game()).NewId);
            Assert.AreEqual(7, EnemyDeckExporter.Export(Save(), 1, "b", _table, Game()).NewId);
            Assert.AreEqual(4, ReadTable().Count);
        }

        [Test]
        public void EnemyDeckExport_EmptySlotOrBadIndex_Fails_AndMissingTableFails()
        {
            string before = File.ReadAllText(_table);
            Assert.IsFalse(EnemyDeckExporter.Export(Save(), 0, "x", _table, Game()).Success, "InUse = false slot");
            Assert.IsFalse(EnemyDeckExporter.Export(Save(), 7, "x", _table, Game()).Success, "index out of range");
            Assert.IsFalse(EnemyDeckExporter.Export(null, 1, "x", _table, Game()).Success);
            Assert.AreEqual(before, File.ReadAllText(_table));

            string missing = Path.Combine(_dir, "nope.json");
            Assert.IsFalse(EnemyDeckExporter.Export(Save(), 1, "x", missing, Game()).Success);
            Assert.IsFalse(File.Exists(missing), "a failed export creates no file");
        }

        // ── EnemyDeckExport_ResolvesLeader ──────────────────────────────────

        [Test]
        public void EnemyDeckExport_ResolvesLeader_EmptyAndForeignLeader_BecomeFirstHero_ExplicitLeaderIsRenamed()
        {
            // Explicit leader (2nd hero) → its renamed id.
            Assert.IsTrue(EnemyDeckExporter.Export(Save("guid-b"), 1, "", _table, Game()).Success);
            Assert.AreEqual("E6_1", ReadTable()[2].Deck.LeaderHeroId);

            // Empty leader → first hero.
            Assert.IsTrue(EnemyDeckExporter.Export(Save(""), 1, "", _table, Game()).Success);
            Assert.AreEqual("E7_0", ReadTable()[3].Deck.LeaderHeroId);

            // Leader not in the lineup (guid-c is a saved hero but not in this lineup; "ghost" is nowhere) → first hero.
            Assert.IsTrue(EnemyDeckExporter.Export(Save("guid-c"), 1, "", _table, Game()).Success);
            Assert.AreEqual("E8_0", ReadTable()[4].Deck.LeaderHeroId);
            Assert.IsTrue(EnemyDeckExporter.Export(Save("ghost"), 1, "", _table, Game()).Success);
            Assert.AreEqual("E9_0", ReadTable()[5].Deck.LeaderHeroId);
        }

        [Test]
        public void EnemyDeckExport_ResolvesLeader_HeroMissingFromSave_IsDroppedAndReported_LeaderFollowsTheRemaining()
        {
            // Lineup: missing-1, guid-b, guid-a. Leader = guid-b → after dropping the missing hero guid-b is k = 0.
            SaveData save = Save("guid-b", "missing-1", "guid-b", "guid-a");
            EnemyDeckExportResult r = EnemyDeckExporter.Export(save, 1, "", _table, Game());

            Assert.IsTrue(r.Success, string.Join(" | ", r.Messages));
            Assert.IsTrue(MapToolTestSupport.AnyContains(r.Messages, "missing-1"), "the dropped hero is reported");

            EnemyDeckData d = ReadTable()[2];
            Assert.AreEqual(2, d.Heroes.Count);
            Assert.AreEqual("E6_0", d.Deck.Heroes[0].HeroId);
            Assert.AreEqual(2, d.Heroes[0].Genetic.CharacterId, "k = order AFTER the drop: guid-b became E6_0");
            Assert.AreEqual("E6_0", d.Deck.LeaderHeroId);

            // The leader itself is the dropped hero → the first remaining hero leads.
            SaveData save2 = Save("missing-1", "missing-1", "guid-a", "guid-b");
            Assert.IsTrue(EnemyDeckExporter.Export(save2, 1, "", _table, Game()).Success);
            Assert.AreEqual("E7_0", ReadTable()[3].Deck.LeaderHeroId);
        }

        // ── ✅M6-G12: the lineup is selected by MatchAssembler.SelectLineup ─────────

        [Test]
        public void EnemyDeckExport_DuplicateHero_SecondRowSkippedAndReported()
        {
            // Lineup: guid-a, guid-a (again), guid-b → the 2nd row is skipped, guid-b is k = 1.
            SaveData save = Save("guid-b", "guid-a", "guid-a", "guid-b");
            EnemyDeckExportResult r = EnemyDeckExporter.Export(save, 1, "", _table, Game());

            Assert.IsTrue(r.Success, string.Join(" | ", r.Messages));
            Assert.IsTrue(MapToolTestSupport.AnyContains(r.Messages, "두 번"), string.Join(" | ", r.Messages));

            EnemyDeckData d = ReadTable()[2];
            Assert.AreEqual(2, d.Heroes.Count);
            Assert.AreEqual(2, d.Deck.Heroes.Count);
            Assert.AreEqual(1, d.Heroes[0].Genetic.CharacterId, "guid-a once");
            Assert.AreEqual(2, d.Heroes[1].Genetic.CharacterId, "guid-b is the second kept hero");
            Assert.AreEqual("E6_1", d.Deck.LeaderHeroId);
        }

        [Test]
        public void EnemyDeckExport_SixEntries_KeepsTheFirstFive_AndReportsTheRest()
        {
            SaveData save = Save("guid-a", "guid-a", "guid-b", "guid-c", "guid-d", "guid-e", "guid-f");
            save.Heroes.Add(PlayerHero("guid-d", "d", 1));
            save.Heroes.Add(PlayerHero("guid-e", "e", 1));
            save.Heroes.Add(PlayerHero("guid-f", "f", 2));

            EnemyDeckExportResult r = EnemyDeckExporter.Export(save, 1, "", _table, Game());

            Assert.IsTrue(r.Success, string.Join(" | ", r.Messages));
            Assert.IsTrue(MapToolTestSupport.AnyContains(r.Messages, "guid-f"), string.Join(" | ", r.Messages));
            Assert.IsTrue(MapToolTestSupport.AnyContains(r.Messages, "5명"));

            EnemyDeckData d = ReadTable()[2];
            Assert.AreEqual(5, d.Heroes.Count);
            Assert.AreEqual(5, d.Deck.Heroes.Count);
            Assert.AreEqual("E6_4", d.Deck.Heroes[4].HeroId);
            Assert.AreEqual("e", d.Heroes[4].DisplayName, "the 5th kept hero is guid-e; guid-f was cut");
        }

        [Test]
        public void EnemyDeckExport_NoHeroLeft_Fails_AndWritesNothing()
        {
            string before = File.ReadAllText(_table);
            EnemyDeckExportResult r = EnemyDeckExporter.Export(Save("x", "gone-1", "gone-2"), 1, "", _table, Game());

            Assert.IsFalse(r.Success);
            Assert.IsFalse(r.Written);
            Assert.AreEqual(before, File.ReadAllText(_table), "file untouched");
        }

        [Test]
        public void EnemyDeckExport_FailingValidation_WritesNothing()
        {
            // The hero's character is not in the (fake) CharacterTable → §8.2 Error → no file write.
            SaveData save = Save();
            save.Heroes[0].Genetic.CharacterId = 99;
            string before = File.ReadAllText(_table);

            EnemyDeckExportResult r = EnemyDeckExporter.Export(save, 1, "", _table, Game());

            Assert.IsFalse(r.Success);
            Assert.IsFalse(r.Written);
            Assert.IsTrue(MapToolTestSupport.AnyContains(r.Messages, "CharacterId 99"), string.Join(" | ", r.Messages));
            Assert.AreEqual(before, File.ReadAllText(_table));
        }
    }
}
