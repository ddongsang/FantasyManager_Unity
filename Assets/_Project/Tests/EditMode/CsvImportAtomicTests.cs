using System.IO;
using FantasyManager.Editor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    // data-validator spec §3 / §5 / §8 — CsvToJsonImporter.Convert with temp folders (real CSVs copied in).
    public class CsvImportAtomicTests
    {
        private string _tmp;
        private string _data;
        private string _out;
        private string _result;

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true; // Convert logs Errors by design when validation fails
            _tmp = DataValidatorTests.NewTempDir();
            _data = DataValidatorTests.CopyRealCsvs(_tmp);
            _out = Path.Combine(_tmp, "out");
            _result = Path.Combine(_tmp, "logs", "last-result.json");
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = false;
            if (_tmp != null && Directory.Exists(_tmp)) Directory.Delete(_tmp, true);
        }

        private static void EditCsv(string path, string find, string replace)
        {
            string text = File.ReadAllText(path);
            Assert.IsTrue(text.Contains(find), $"fixture precondition: '{find}' not found in {Path.GetFileName(path)}");
            File.WriteAllText(path, text.Replace(find, replace));
        }

        private static DataValidationResult ReadResult(string path) =>
            JsonUtility.FromJson<DataValidationResult>(File.ReadAllText(path));

        private void AssertNothingWritten(DataValidationResult r)
        {
            Assert.IsFalse(r.passed);
            Assert.IsFalse(r.JsonWritten);
            Assert.IsTrue(File.Exists(_result), "result file is always written");
            Assert.IsFalse(ReadResult(_result).passed);
            string[] json = Directory.Exists(_out) ? Directory.GetFiles(_out, "*.json") : new string[0];
            Assert.AreEqual(0, json.Length, "no JSON may be written");
        }

        [Test]
        public void Pass_WritesAllJsonAndHashes()
        {
            DataValidationResult r = CsvToJsonImporter.Convert(_data, _out, _result);

            Assert.IsTrue(r.passed, string.Join("\n", r.errors));
            Assert.IsTrue(r.JsonWritten);
            Assert.AreEqual(20, Directory.GetFiles(_out, "*.json").Length); // EnemyPresetTable retired (map-terrain M6)

            DataValidationResult onDisk = ReadResult(_result);
            Assert.IsTrue(onDisk.passed);
            Assert.AreEqual(DataValidationResult.CurrentSchema, onDisk.schema);
            Assert.AreEqual(20, onDisk.csv.Count);
            foreach (DataValidationResult.CsvHash h in onDisk.csv)
            {
                Assert.AreEqual(DataValidationResult.Sha256Hex(File.ReadAllBytes(Path.Combine(_data, h.file))), h.sha256, h.file);
            }
        }

        [Test]
        public void Pass_CsvListIsOrdinalSortedAndIncludesUnknownCsv()
        {
            File.WriteAllText(Path.Combine(_data, "ZExtra.csv"), "x\n");
            DataValidationResult r = CsvToJsonImporter.Convert(_data, _out, _result);

            Assert.IsTrue(r.passed);
            Assert.AreEqual(21, r.csv.Count);
            for (int i = 1; i < r.csv.Count; i++)
                Assert.Less(string.CompareOrdinal(r.csv[i - 1].file, r.csv[i].file), 0);
            Assert.AreEqual(20, Directory.GetFiles(_out, "*.json").Length, "unknown CSV is hashed but not converted");
        }

        [Test]
        public void ValidationError_WritesNoJsonAndKeepsOldFiles()
        {
            LogAssert.ignoreFailingMessages = true; // set in the test body: the SetUp value is not honored (CLI run 2026-11-27)
            // Phase-2 enum error (EnemyPresetTable retired in map-terrain M6 → the TeamInstructionTable Value rule).
            EditCsv(Path.Combine(_data, "TeamInstructionTable.csv"), ",ForcedMarch,", ",ForceMarch,");
            Directory.CreateDirectory(_out);
            string old = Path.Combine(_out, "CharacterTable.json");
            File.WriteAllText(old, "OLD");

            DataValidationResult r = CsvToJsonImporter.Convert(_data, _out, _result);

            Assert.IsFalse(r.passed);
            Assert.IsFalse(r.JsonWritten);
            Assert.GreaterOrEqual(r.errorCount, 1);
            StringAssert.Contains("TeamInstructionTable", string.Join("\n", r.errors));
            Assert.AreEqual("OLD", File.ReadAllText(old), "existing JSON untouched");
            Assert.AreEqual(1, Directory.GetFiles(_out, "*.json").Length, "no new JSON");
            Assert.IsFalse(ReadResult(_result).passed);
        }

        [Test]
        public void Phase1Failure_HeaderTypo_WritesNoJson()
        {
            LogAssert.ignoreFailingMessages = true; // set in the test body: the SetUp value is not honored (CLI run 2026-11-27)
            EditCsv(Path.Combine(_data, "CharacterTable.csv"), ",BaseHP,", ",BaseHp,");

            DataValidationResult r = CsvToJsonImporter.Convert(_data, _out, _result);

            AssertNothingWritten(r);
            StringAssert.Contains("CharacterTable", string.Join("\n", r.errors));
        }

        [Test]
        public void Phase1Failure_MissingCsv_WritesNoJsonAndDropsItFromHashList()
        {
            LogAssert.ignoreFailingMessages = true; // set in the test body: the SetUp value is not honored (CLI run 2026-11-27)
            File.Delete(Path.Combine(_data, "SkillTable.csv"));

            DataValidationResult r = CsvToJsonImporter.Convert(_data, _out, _result);

            AssertNothingWritten(r);
            Assert.AreEqual(19, r.csv.Count);
        }

        [Test]
        public void ResultFile_IsWrittenEvenWhenPassed_AndOverwritten()
        {
            LogAssert.ignoreFailingMessages = true; // set in the test body: the SetUp value is not honored (CLI run 2026-11-27)
            Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(_result)), "precondition: Write must create the folder");
            CsvToJsonImporter.Convert(_data, _out, _result);
            Assert.IsTrue(ReadResult(_result).passed);

            EditCsv(Path.Combine(_data, "TeamInstructionTable.csv"), ",ForcedMarch,", ",ForceMarch,");
            CsvToJsonImporter.Convert(_data, _out, _result);
            Assert.IsFalse(ReadResult(_result).passed, "second run overwrites the first");
        }
    }
}
