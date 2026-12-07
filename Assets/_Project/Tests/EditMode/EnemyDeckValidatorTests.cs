using System;
using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.Editor;
using FantasyManager.Editor.Map;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// map-terrain §8.2 / §11 (M6b): <c>EnemyDeckValidator_Rules</c> (one case per rule on fake game data, no files) and
    /// <c>EnemyDeckTable_Valid</c> (the committed EnemyDeckTable.json against the real generated game data).
    /// </summary>
    public class EnemyDeckValidatorTests
    {
        private static EnemyDeckGameData Game() => new EnemyDeckGameData
        {
            CharacterIds = new HashSet<int> { 1, 2 },
            PersonalityIds = new HashSet<int> { 1, 2 },
            BasicSkillIds = new HashSet<int> { 1, 2 },
            LeaderTraitIds = new HashSet<int> { 1, 2 },
            ConditionIds = new HashSet<int> { 1, 2 },
            ActionIds = new HashSet<int> { 1, 2 },
        };

        internal static HeroInfo Hero(string id, int characterId = 1)
        {
            var h = new HeroInfo { HeroId = id, OwnerPlayerId = "enemy" };
            h.Genetic.CharacterId = characterId;
            h.Genetic.ExpressedPersonality = 1;
            h.Genetic.ExpressedBasicSkill = 1;
            h.Genetic.ExpressedLeaderTrait = 1;
            h.Genetic.Generation = 1;
            return h;
        }

        private static LineupEntryData Entry(string id, float x, float y) => new LineupEntryData
        {
            HeroId = id, PosX = x, PosY = y,
            RolePosition = "HoldLine", RoleTarget = "Nearest", RoleReaction = "Independent",
        };

        /// <summary>A deck that passes every §8.2 rule (2 heroes, one tactic row, 2 waypoints).</summary>
        private static EnemyDeckData ValidDeck(int id = 1)
        {
            var d = new EnemyDeckData
            {
                Id = id, Name = "valid",
                Heroes = new List<HeroInfo> { Hero($"E{id}_0"), Hero($"E{id}_1", 2) },
                Deck = new DeckPresetData
                {
                    InUse = true, MoveTactic = "ForcedMarch", OpTactic = "FocusFire", LeaderHeroId = $"E{id}_0",
                    Heroes = new List<LineupEntryData> { Entry($"E{id}_0", -600f, 0f), Entry($"E{id}_1", -400f, 100f) },
                },
            };
            d.Deck.Heroes[0].TacticSlots.Add(new TacticSlotData { SlotIndex = 0, ConditionTarget = "Self", Enabled = true });
            d.Deck.Heroes[0].Waypoints.Add(new WaypointData(-300f, 100f));
            d.Deck.Heroes[0].Waypoints.Add(new WaypointData(-100f, -50f));
            return d;
        }

        private static List<string> Errors(params EnemyDeckData[] rows)
        {
            var input = new EnemyDeckValidationInput { Rows = new List<EnemyDeckData>(rows), GameData = Game() };
            var list = new List<string>();
            foreach (DataIssue i in EnemyDeckValidator.Validate(input)) if (i.IsError) list.Add(i.Message);
            return list;
        }

        private static void Expect(Action<EnemyDeckData> mutate, string fragment)
        {
            EnemyDeckData d = ValidDeck();
            mutate(d);
            List<string> errors = Errors(d);
            Assert.IsTrue(MapToolTestSupport.AnyContains(errors, fragment),
                $"expected an Error containing \"{fragment}\" but got: [{string.Join(" | ", errors)}]");
        }

        // ── The passing deck ────────────────────────────────────────────────

        [Test]
        public void ValidDeck_HasNoErrors_InUseIsNotChecked_EmptyOptionalsPass()
        {
            Assert.AreEqual(0, Errors(ValidDeck()).Count, string.Join(" | ", Errors(ValidDeck())));

            EnemyDeckData d = ValidDeck();
            d.Deck.InUse = false;                                   // ✅M6-G5: nobody reads it
            d.Deck.MoveTactic = "";                                 // empty = default tactic silently
            d.Deck.OpTactic = null;
            d.Deck.Heroes[0].RolePosition = "";                     // empty axis = class default
            d.Deck.Heroes[0].RoleTarget = null;
            d.Deck.Heroes[0].TacticSlots[0].ConditionTarget = "";   // empty = Self
            d.Deck.Heroes[0].Waypoints.Clear();
            Assert.AreEqual(0, Errors(d).Count, string.Join(" | ", Errors(d)));
        }

        [Test]
        public void ValidDeck_ZoneAndArenaEdges_Pass()
        {
            EnemyDeckData d = ValidDeck();
            d.Deck.Heroes[0].PosX = -1000f; d.Deck.Heroes[0].PosY = -700f;   // zone corner (inclusive)
            d.Deck.Heroes[1].PosX = -200f;  d.Deck.Heroes[1].PosY = 700f;
            d.Deck.Heroes[0].Waypoints[0] = new WaypointData(-1100f, 700f);  // arena edge (not "outside")
            Assert.AreEqual(0, Errors(d).Count, string.Join(" | ", Errors(d)));
        }

        // ── Table level ─────────────────────────────────────────────────────

        [Test]
        public void NoRows_IsError()
        {
            Assert.IsTrue(MapToolTestSupport.AnyContains(Errors(), "no rows"));
        }

        [Test]
        public void MissingTable_IsError()
        {
            var input = new EnemyDeckValidationInput { Rows = null, GameData = Game() };
            input.SourceErrors.Add("EnemyDeckTable.json not found at X.");
            var errors = new List<string>();
            foreach (DataIssue i in EnemyDeckValidator.Validate(input)) if (i.IsError) errors.Add(i.Message);
            Assert.IsTrue(MapToolTestSupport.AnyContains(errors, "not found"));

            input.SourceErrors.Clear();
            errors.Clear();
            foreach (DataIssue i in EnemyDeckValidator.Validate(input)) if (i.IsError) errors.Add(i.Message);
            Assert.IsTrue(MapToolTestSupport.AnyContains(errors, "missing or unreadable"), "null rows always report");
        }

        [Test]
        public void Id_ZeroOrNegative_AndDuplicate_AreErrors()
        {
            Expect(d => d.Id = 0, "Id must be > 0");
            Expect(d => d.Id = -3, "Id must be > 0");
            Assert.IsTrue(MapToolTestSupport.AnyContains(Errors(ValidDeck(2), ValidDeck(2)), "duplicate Id"));
        }

        // ── Heroes / lineup ─────────────────────────────────────────────────

        [Test]
        public void HeroCount_ZeroAndSixOrMore_AreErrors()
        {
            Expect(d => { d.Heroes.Clear(); d.Deck.Heroes.Clear(); d.Deck.LeaderHeroId = ""; }, "Heroes has 0");
            Expect(d =>
            {
                for (int k = 2; k < 6; k++) { d.Heroes.Add(Hero($"E1_{k}")); d.Deck.Heroes.Add(Entry($"E1_{k}", -500f, k * 10f)); }
            }, "Heroes has 6");
            Expect(d =>
            {
                for (int k = 2; k < 6; k++) { d.Heroes.Add(Hero($"E1_{k}")); d.Deck.Heroes.Add(Entry($"E1_{k}", -500f, k * 10f)); }
            }, "lineup has 6");
        }

        [Test]
        public void Heroes_DuplicateHeroId_IsError()   // ✅M6-G13
        {
            Expect(d => d.Heroes[1].HeroId = "E1_0", "duplicate HeroId 'E1_0' in Heroes");
        }

        // ── ✅M6-G14: errors outside the §8.2 table (empty entries, missing parts, unreadable reference tables) ──

        [Test]
        public void EmptyRowHeroLineupEntryWaypoint_AreErrors()
        {
            Assert.IsTrue(MapToolTestSupport.AnyContains(Errors(new EnemyDeckData[] { null }), "row #0 is null"));
            Expect(d => d.Heroes[1] = null, "Heroes[1] is null");
            Expect(d => d.Deck.Heroes[1] = null, "lineup[1] is null");
            Expect(d => d.Deck.Heroes[0].Waypoints[1] = null, "waypoint #1 is null");
        }

        [Test]
        public void MissingDeck_AndMissingGenetic_AreErrors()
        {
            Expect(d => d.Deck = null, "Deck is missing");
            Expect(d => d.Heroes[0].Genetic = null, "Genetic is missing");
        }

        [Test]
        public void ReferenceTableReadFailure_IsError_AndSkipsOnlyThatRule()
        {
            EnemyDeckGameData game = Game();
            game.LoadErrors.Add("TacticActionTable.json not found in X — enemy deck references to it cannot be verified.");
            game.ActionIds = null;   // what Load leaves behind for an unreadable table

            var input = new EnemyDeckValidationInput { Rows = new List<EnemyDeckData> { ValidDeck() }, GameData = game };
            var errors = new List<string>();
            foreach (DataIssue i in EnemyDeckValidator.Validate(input)) if (i.IsError) errors.Add(i.Message);

            Assert.AreEqual(1, errors.Count, string.Join(" | ", errors));
            StringAssert.Contains("TacticActionTable.json", errors[0]);

            // The skipped rule really is skipped (no crash, no false Error) even with an unknown action id.
            input.Rows[0].Deck.Heroes[0].TacticSlots[0].ActionId = 99;
            errors.Clear();
            foreach (DataIssue i in EnemyDeckValidator.Validate(input)) if (i.IsError) errors.Add(i.Message);
            Assert.AreEqual(1, errors.Count, string.Join(" | ", errors));
        }

        [Test]
        public void Lineup_HeroIdMissingOrDuplicate_IsError()
        {
            Expect(d => d.Deck.Heroes[1].HeroId = "nobody", "'nobody' is not in Heroes");
            Expect(d => d.Deck.Heroes[1].HeroId = "", "is not in Heroes");
            Expect(d => d.Deck.Heroes[1].HeroId = "E1_0", "duplicate lineup HeroId");
        }

        [Test]
        public void Hero_IsValidFails_AndMissingTableIds_AreErrors()
        {
            Expect(d => d.Heroes[0].Genetic.Generation = 9, "IsValid() failed");
            Expect(d => d.Heroes[0].HeroId = "", "IsValid() failed");
            Expect(d => d.Heroes[0].Genetic.CharacterId = 99, "CharacterId 99 not found in CharacterTable");
            Expect(d => d.Heroes[0].Genetic.ExpressedPersonality = 99, "ExpressedPersonality 99 not found");
            Expect(d => d.Heroes[0].Genetic.ExpressedBasicSkill = 99, "ExpressedBasicSkill 99 not found");
            Expect(d => d.Heroes[0].Genetic.ExpressedLeaderTrait = 99, "ExpressedLeaderTrait 99 not found");
        }

        // ── Enum names ──────────────────────────────────────────────────────

        [Test]
        public void RoleAxes_Unknown_AreErrors()
        {
            Expect(d => d.Deck.Heroes[0].RolePosition = "Bogus", "RolePosition 'Bogus'");
            Expect(d => d.Deck.Heroes[0].RoleTarget = "3", "RoleTarget '3'");                      // numeric string
            Expect(d => d.Deck.Heroes[0].RoleReaction = "Protector, Avenger", "RoleReaction");    // flag-style combination
        }

        [Test]
        public void TacticSlotTarget_Unknown_IsError()
        {
            Expect(d => d.Deck.Heroes[0].TacticSlots[0].ConditionTarget = "Everyone", "ConditionTarget 'Everyone'");
        }

        [Test]
        public void TacticSlots_NineOrMore_IsError_EightPasses()   // ✅M6-G9
        {
            EnemyDeckData ok = ValidDeck();
            while (ok.Deck.Heroes[0].TacticSlots.Count < 8) ok.Deck.Heroes[0].TacticSlots.Add(new TacticSlotData { SlotIndex = ok.Deck.Heroes[0].TacticSlots.Count });
            Assert.AreEqual(0, Errors(ok).Count, string.Join(" | ", Errors(ok)));

            Expect(d =>
            {
                while (d.Deck.Heroes[0].TacticSlots.Count < 9) d.Deck.Heroes[0].TacticSlots.Add(new TacticSlotData { SlotIndex = d.Deck.Heroes[0].TacticSlots.Count });
            }, "9 tactic slots");
        }

        [Test]
        public void TacticSlots_UnknownConditionOrActionId_AreErrors_ZeroIsAllowed()   // ✅M6-G9
        {
            Expect(d => d.Deck.Heroes[0].TacticSlots[0].ConditionId = 99, "ConditionId 99 not found in TacticConditionTable");
            Expect(d => d.Deck.Heroes[0].TacticSlots[0].ActionId = 99, "ActionId 99 not found in TacticActionTable");

            EnemyDeckData d0 = ValidDeck();                       // ConditionId 0 = always, ActionId 0 = empty slot
            d0.Deck.Heroes[0].TacticSlots[0].ConditionId = 0;
            d0.Deck.Heroes[0].TacticSlots[0].ActionId = 0;
            Assert.AreEqual(0, Errors(d0).Count, string.Join(" | ", Errors(d0)));

            EnemyDeckData known = ValidDeck();
            known.Deck.Heroes[0].TacticSlots[0].ConditionId = 2;
            known.Deck.Heroes[0].TacticSlots[0].ActionId = 1;
            Assert.AreEqual(0, Errors(known).Count, string.Join(" | ", Errors(known)));
        }

        [Test]
        public void TeamTactics_UnknownOrNone_AreErrors()
        {
            Expect(d => d.Deck.MoveTactic = "Charge", "MoveTactic 'Charge'");
            Expect(d => d.Deck.MoveTactic = "None", "MoveTactic 'None'");          // the game warns + falls back on None
            Expect(d => d.Deck.OpTactic = "ForcedMarch, Skirmish", "OpTactic");   // comma combination
            Expect(d => d.Deck.OpTactic = "Nonsense", "OpTactic 'Nonsense'");
        }

        // ── Leader / placement / waypoints ──────────────────────────────────

        [Test]
        public void Leader_NotInLineup_IsError_EmptyPasses()   // ✅M6-G8
        {
            Expect(d => d.Deck.LeaderHeroId = "E1_9", "LeaderHeroId 'E1_9' is not in the lineup");

            EnemyDeckData empty = ValidDeck();
            empty.Deck.LeaderHeroId = "";
            Assert.AreEqual(0, Errors(empty).Count, string.Join(" | ", Errors(empty)));
            empty.Deck.LeaderHeroId = null;
            Assert.AreEqual(0, Errors(empty).Count);
        }

        [Test]
        public void Placement_OutsidePlayerZone_IsError()
        {
            Expect(d => d.Deck.Heroes[0].PosX = 600f, "outside the player deployment zone");    // enemy side
            Expect(d => d.Deck.Heroes[0].PosX = -1001f, "outside the player deployment zone");
            Expect(d => d.Deck.Heroes[0].PosY = 701f, "outside the player deployment zone");
            Expect(d => d.Deck.Heroes[0].PosX = float.NaN, "outside the player deployment zone");
        }

        [Test]
        public void Waypoints_ThreeOrMore_NaN_OutsideArena_AreErrors()
        {
            Expect(d => d.Deck.Heroes[0].Waypoints.Add(new WaypointData(-200f, 0f)), "3 waypoints");
            Expect(d => d.Deck.Heroes[0].Waypoints[0] = new WaypointData(float.NaN, 0f), "NaN");
            Expect(d => d.Deck.Heroes[0].Waypoints[1] = new WaypointData(-1200f, 0f), "outside the arena");
            Expect(d => d.Deck.Heroes[0].Waypoints[1] = new WaypointData(-100f, 800f), "outside the arena");
        }

        // ── Real data ───────────────────────────────────────────────────────

        [Test]
        public void EnemyDeckTable_Valid()
        {
            var errors = new List<string>();
            var warnings = new List<string>();
            List<EnemyDeckData> rows = GeneratedDataCheck.CheckEnemyDecks(
                EnemyDeckExporter.DefaultTablePath, EnemyDeckGameData.DefaultFolder, errors, warnings);

            Assert.IsNotNull(rows, "EnemyDeckTable.json must exist and parse");
            Assert.Greater(rows.Count, 0);
            Assert.AreEqual(0, errors.Count, string.Join("\n", errors));
        }
    }
}
