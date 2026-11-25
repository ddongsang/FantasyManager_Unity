using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Editor;
using FantasyManager.Match;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// team-tactics spec §11.1 data side — import (the shipped TeamInstructionTable / EnemyPresetTable CSVs match the
    /// importer's new columns, EnemyPreset tactics in the last two columns), the §2.3 ConstantTable rows equal the
    /// coded defaults, TeamTacticTuning / EngageHoldMul resolve + fallback, and save migration (an old preset with
    /// only TeamStance reads as the default tactics; the new fields round-trip; no save-version bump, §10).
    /// </summary>
    public class TeamTacticDataTests
    {
        private static List<string[]> ReadCsv(string table) =>
            CsvParser.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Data", table + ".csv")));

        private static Dictionary<string, int> Index(string[] header)
        {
            var idx = new Dictionary<string, int>();
            for (int i = 0; i < header.Length; i++) idx[header[i]] = i;
            return idx;
        }

        // ── import ───────────────────────────────────────────────────────

        [Test]
        public void TeamInstructionTableCsv_NewColumns_OneRowPerSelectableTactic()
        {
            List<string[]> table = ReadCsv("TeamInstructionTable");
            string[] header = table[0];
            Assert.IsTrue(CsvTableValidator.HeaderMatches(header, CsvToJsonImporter.TeamInstructionColumns()),
                "header = importer columns: " + string.Join(",", header));
            CollectionAssert.DoesNotContain(header, "HoldMul");

            Dictionary<string, int> idx = Index(header);
            string[] expected =
            {
                "Move:ForcedMarch", "Move:Skirmish", "Move:Phalanx",
                "Op:FocusFire", "Op:OpeningBurst", "Op:Preserve", "Op:AllIn", "Op:LastStand",
            };
            Assert.AreEqual(expected.Length + 1, table.Count);
            for (int r = 1; r < table.Count; r++)
            {
                string[] row = table[r];
                Assert.AreEqual(r.ToString(CultureInfo.InvariantCulture), row[idx["---"]], "Id = dropdown order (§8.2)");
                Assert.AreEqual(expected[r - 1], row[idx["Category"]] + ":" + row[idx["Value"]]);
                Assert.IsNotEmpty(row[idx["DisplayName"]]);
                Assert.IsNotEmpty(row[idx["Effect"]]);
                Assert.IsNotEmpty(row[idx["Cost"]]);
            }

            // Every selectable enum value (None excluded, Q10) has exactly one row, and every row parses.
            foreach (MoveTactic m in Enum.GetValues(typeof(MoveTactic)))
            {
                if (m == MoveTactic.None) continue;
                Assert.AreEqual(1, Array.FindAll(expected, s => s == "Move:" + m).Length, m.ToString());
            }
            foreach (OpTactic o in Enum.GetValues(typeof(OpTactic)))
            {
                if (o == OpTactic.None) continue;
                Assert.AreEqual(1, Array.FindAll(expected, s => s == "Op:" + o).Length, o.ToString());
            }
        }

        [Test]
        public void EnemyPresetTableCsv_TacticColumns_PresetValues()
        {
            List<string[]> table = ReadCsv("EnemyPresetTable");
            string[] header = table[0];
            Assert.IsTrue(CsvTableValidator.HeaderMatches(header, CsvToJsonImporter.EnemyPresetColumns()),
                "header = importer columns: " + string.Join(",", header));
            CollectionAssert.Contains(header, "EnemyMoveTactic"); // LeaderSlot is the last column (deck-leader §3.3)
            CollectionAssert.Contains(header, "EnemyOpTactic");
            CollectionAssert.DoesNotContain(header, "EnemyStance");

            Dictionary<string, int> idx = Index(header);
            var byId = new Dictionary<string, string[]>();
            for (int r = 1; r < table.Count; r++) byId[table[r][idx["---"]]] = table[r];

            // ✅ Q-C: preset 1 = ForcedMarch + AllIn, preset 2 = Phalanx + Preserve.
            Assert.AreEqual("ForcedMarch", byId["1"][idx["EnemyMoveTactic"]]);
            Assert.AreEqual("AllIn", byId["1"][idx["EnemyOpTactic"]]);
            Assert.AreEqual("Phalanx", byId["2"][idx["EnemyMoveTactic"]]);
            Assert.AreEqual("Preserve", byId["2"][idx["EnemyOpTactic"]]);

            TeamTactics p2 = MatchAssembler.ParseTactics(byId["2"][idx["EnemyMoveTactic"]], byId["2"][idx["EnemyOpTactic"]]);
            Assert.AreEqual(MoveTactic.Phalanx, p2.Move);
            Assert.AreEqual(OpTactic.Preserve, p2.Op);
        }

        [Test]
        public void ConstantTableCsv_HasEveryTacticKey_EqualToTheCodedDefaults()
        {
            List<string[]> table = ReadCsv("ConstantTable");
            Dictionary<string, int> idx = Index(table[0]);
            var data = new FakeGameData();
            var keys = new HashSet<string>();
            for (int r = 1; r < table.Count; r++)
            {
                string[] row = table[r];
                string key = row[idx["---"]];
                if (!key.StartsWith("Tactic_", StringComparison.Ordinal) && key != "Combat_EngageHoldMul") continue;
                keys.Add(key);
                if (key == "Tactic_LastStand_MaxStacks" || key == "Tactic_Preserve_MinEngaged")
                {
                    data.SetConstant(key, int.Parse(row[idx["IntValue"]], CultureInfo.InvariantCulture)); // IntValue column
                }
                else
                {
                    data.SetConstant(key, float.Parse(row[idx["FloatValue"]], CultureInfo.InvariantCulture));
                }
            }

            string[] required =
            {
                "Combat_EngageHoldMul",
                "Tactic_ForcedMarch_MaxRatio",
                "Tactic_Skirmish_MoveLock_Seconds", "Tactic_Skirmish_Backpedal_SpeedMul", "Tactic_Skirmish_AttackCooldownMul",
                "Tactic_Phalanx_Radius", "Tactic_Phalanx_Reduce_One", "Tactic_Phalanx_Reduce_Two",
                "Tactic_Phalanx_Isolated_Penalty", "Tactic_Phalanx_MoveSpeedMul",
                "Tactic_FocusFire_Bonus", "Tactic_FocusFire_LeaderTaken",
                "Tactic_Burst_Seconds", "Tactic_Burst_AttackCooldownMul", "Tactic_Burst_MoveSpeedMul",
                "Tactic_Tired_Seconds", "Tactic_Tired_AttackCooldownMul", "Tactic_Tired_MoveSpeedMul",
                "Tactic_Preserve_HpFrac", "Tactic_Preserve_Seconds", "Tactic_Preserve_ReturnTaken", "Tactic_Preserve_MinEngaged",
                "Tactic_AllIn_DamageBonus", "Tactic_AllIn_Upfront_HpFrac",
                "Tactic_LastStand_PerDeath", "Tactic_LastStand_MaxStacks", "Tactic_LastStand_Taken",
            };
            foreach (string k in required) Assert.IsTrue(keys.Contains(k), "missing ConstantTable row " + k);
            // Tactic_Slot_Weight_* are the (older) hero tactic-slot keys, not team tactics.
            keys.RemoveWhere(k => k.StartsWith("Tactic_Slot_", StringComparison.Ordinal));
            Assert.AreEqual(required.Length, keys.Count, "no unknown team-tactic key");

            TeamTacticTuning fromCsv = TeamTacticTuning.Resolve(data);
            TeamTacticTuning d = TeamTacticTuning.Default;
            Assert.AreEqual(d.ForcedMarchMaxRatio, fromCsv.ForcedMarchMaxRatio, 1e-6f);
            Assert.AreEqual(d.SkirmishMoveLockSeconds, fromCsv.SkirmishMoveLockSeconds, 1e-6f);
            Assert.AreEqual(d.SkirmishBackpedalSpeedMul, fromCsv.SkirmishBackpedalSpeedMul, 1e-6f);
            Assert.AreEqual(d.SkirmishAttackCooldownMul, fromCsv.SkirmishAttackCooldownMul, 1e-6f);
            Assert.AreEqual(d.PhalanxRadius, fromCsv.PhalanxRadius, 1e-6f);
            Assert.AreEqual(d.PhalanxReduceOne, fromCsv.PhalanxReduceOne, 1e-6f);
            Assert.AreEqual(d.PhalanxReduceTwo, fromCsv.PhalanxReduceTwo, 1e-6f);
            Assert.AreEqual(d.PhalanxIsolatedPenalty, fromCsv.PhalanxIsolatedPenalty, 1e-6f);
            Assert.AreEqual(d.PhalanxMoveSpeedMul, fromCsv.PhalanxMoveSpeedMul, 1e-6f);
            Assert.AreEqual(d.FocusFireBonus, fromCsv.FocusFireBonus, 1e-6f);
            Assert.AreEqual(d.FocusFireLeaderTaken, fromCsv.FocusFireLeaderTaken, 1e-6f);
            Assert.AreEqual(d.BurstSeconds, fromCsv.BurstSeconds, 1e-6f);
            Assert.AreEqual(d.BurstAttackCooldownMul, fromCsv.BurstAttackCooldownMul, 1e-6f);
            Assert.AreEqual(d.BurstMoveSpeedMul, fromCsv.BurstMoveSpeedMul, 1e-6f);
            Assert.AreEqual(d.TiredSeconds, fromCsv.TiredSeconds, 1e-6f);
            Assert.AreEqual(d.TiredAttackCooldownMul, fromCsv.TiredAttackCooldownMul, 1e-6f);
            Assert.AreEqual(d.TiredMoveSpeedMul, fromCsv.TiredMoveSpeedMul, 1e-6f);
            Assert.AreEqual(d.PreserveHpFrac, fromCsv.PreserveHpFrac, 1e-6f);
            Assert.AreEqual(d.PreserveReturnTaken, fromCsv.PreserveReturnTaken, 1e-6f);
            Assert.AreEqual(d.PreserveSeconds, fromCsv.PreserveSeconds, 1e-6f);
            Assert.AreEqual(d.AllInDamageBonus, fromCsv.AllInDamageBonus, 1e-6f);
            Assert.AreEqual(d.AllInUpfrontHpFrac, fromCsv.AllInUpfrontHpFrac, 1e-6f);
            Assert.AreEqual(d.LastStandPerDeath, fromCsv.LastStandPerDeath, 1e-6f);
            Assert.AreEqual(d.LastStandMaxStacks, fromCsv.LastStandMaxStacks);
            Assert.AreEqual(d.PreserveMinEngaged, fromCsv.PreserveMinEngaged);
            Assert.AreEqual(d.LastStandTaken, fromCsv.LastStandTaken, 1e-6f);
            Assert.AreEqual(CombatTuning.DefaultEngageHoldMul, CombatTuning.Resolve(data).EngageHoldMul, 1e-6f);
        }

        // ── tuning resolve ──────────────────────────────────────────────

        [Test]
        public void TacticTuning_Resolve_OverridesAndFallbacks()
        {
            var data = new FakeGameData()
                .SetConstant("Tactic_Phalanx_Radius", 450f)
                .SetConstant("Tactic_LastStand_MaxStacks", 2)
                .SetConstant("Combat_EngageHoldMul", 0.7f);

            TeamTacticTuning t = TeamTacticTuning.Resolve(data);
            Assert.AreEqual(450f, t.PhalanxRadius);
            Assert.AreEqual(2, t.LastStandMaxStacks);
            Assert.AreEqual(TeamTacticTuning.DefaultFocusFireBonus, t.FocusFireBonus, "missing key → default");
            Assert.AreEqual(0.7f, CombatTuning.Resolve(data).EngageHoldMul, 1e-6f);

            Assert.AreEqual(0.85f, CombatTuning.Default.EngageHoldMul, 1e-6f);
            Assert.AreEqual(0.85f, CombatTuning.Resolve(new FakeGameData()).EngageHoldMul, 1e-6f);
            Assert.AreEqual(0.85f, new CombatTuning(5f, 1.5f, -0.1f, 0.1f, 1f, 200f, 300f, 0.9f).EngageHoldMul, 1e-6f,
                "trailing optional ctor param");
        }

        // ── save (§10) ──────────────────────────────────────────────────

        [Test]
        public void OldSave_TeamStanceOnly_ReadsAsDefaultTactics()
        {
            const string oldJson =
                "{\"LastUsedPresetIndex\":0,\"DeckPresets\":[{\"InUse\":true,\"Heroes\":[],\"TeamStance\":\"Aggressive\"}]}";
            SaveData save = JsonUtility.FromJson<SaveData>(oldJson);
            Assert.AreEqual(1, save.DeckPresets.Count);
            DeckPresetData p = save.DeckPresets[0];

            // JsonUtility keeps the field initializer or leaves null — both land on the defaults below.
            Assert.That(p.MoveTactic, Is.Null.Or.EqualTo(DeckPresetData.DefaultMoveTactic));
            Assert.That(p.OpTactic, Is.Null.Or.EqualTo(DeckPresetData.DefaultOpTactic));

            var draft = new FormationDraft(p);
            Assert.AreEqual("ForcedMarch", draft.MoveTactic);
            Assert.AreEqual("FocusFire", draft.OpTactic);
            Assert.IsFalse(draft.IsDirty, "migration on load is not an edit");

            TeamTactics parsed = MatchAssembler.ParseTactics(p.MoveTactic, p.OpTactic);
            Assert.AreEqual(MoveTactic.ForcedMarch, parsed.Move);
            Assert.AreEqual(OpTactic.FocusFire, parsed.Op);
        }

        [Test]
        public void NewTacticFields_RoundTrip_NoStanceWritten()
        {
            var preset = new DeckPresetData { InUse = true, MoveTactic = "Skirmish", OpTactic = "Preserve" };
            string json = JsonUtility.ToJson(preset);
            StringAssert.DoesNotContain("TeamStance", json);

            DeckPresetData back = JsonUtility.FromJson<DeckPresetData>(json);
            Assert.AreEqual("Skirmish", back.MoveTactic);
            Assert.AreEqual("Preserve", back.OpTactic);

            var fresh = new DeckPresetData();
            Assert.AreEqual("ForcedMarch", fresh.MoveTactic, "new preset = default tactics (§10, Q-A)");
            Assert.AreEqual("FocusFire", fresh.OpTactic);
            Assert.AreEqual("ForcedMarch", fresh.DeepCopy().MoveTactic);
        }

        [Test]
        public void OldEnemyPresetJson_WithStanceOnly_HasNoTactics()
        {
            EnemyPresetData old = JsonUtility.FromJson<EnemyPresetData>("{\"Id\":1,\"Slot0_CharId\":1,\"EnemyStance\":\"Aggressive\"}");
            Assert.IsTrue(string.IsNullOrEmpty(old.EnemyMoveTactic), "un-reimported JSON → empty → default + Warn at assembly");
            Assert.IsTrue(string.IsNullOrEmpty(old.EnemyOpTactic));
        }
    }
}
