using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FantasyManager.Data;
using FantasyManager.Editor;
using FantasyManager.Editor.Map;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// map-terrain §5.5 / §11 (M2): the guarded-file hash rule of the validation result file (✅G4), the result file
    /// itself, the MapTable up-to-date comparison + write-only-when-different export, and <c>MapTable_UpToDate</c> on the
    /// real project. Temp folders are deleted in TearDown.
    /// </summary>
    public class GeneratedDataCheckTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "fm-gdc-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
            catch (IOException) { /* best effort */ }
        }

        private string Write(string rel, string content)
        {
            string full = Path.Combine(_root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllBytes(full, Encoding.UTF8.GetBytes(content));
            return full;
        }

        // ── Hash list rule (G4) ─────────────────────────────────────────────

        [Test]
        public void Files_EmptyProject_ListsTheTwoFixedPathsWithEmptyHash()
        {
            List<GeneratedDataResult.FileHash> files = GeneratedDataCheck.ComputeFileHashes(_root);

            Assert.AreEqual(2, files.Count);
            Assert.AreEqual("Assets/StreamingAssets/GameData/EnemyDeckTable.json", files[0].file);
            Assert.AreEqual("Assets/StreamingAssets/GameData/MapTable.json", files[1].file);
            Assert.AreEqual("", files[0].sha256, "missing file → empty hash (not omitted)");
            Assert.AreEqual("", files[1].sha256);
        }

        [Test]
        public void Files_GlobsRecursivePrefabsAndTopLevelAssetsOnly_NoMeta_OrdinalSorted()
        {
            Write("Assets/_Project/Art/Maps/Forest.prefab", "forest");
            Write("Assets/_Project/Art/Maps/Forest.prefab.meta", "meta");
            Write("Assets/_Project/Art/Maps/Obstacles/Rock.prefab", "rock");
            Write("Assets/_Project/Art/Maps/Obstacles/Deep/Tree.prefab", "tree");
            Write("Assets/_Project/Art/Maps/notes.txt", "x");
            Write("Assets/_Project/Art/Other/Hero.prefab", "not guarded");
            Write("Assets/AddressableAssetsData/AssetGroups/Default Local Group.asset", "group");
            Write("Assets/AddressableAssetsData/AssetGroups/Default Local Group.asset.meta", "meta");
            Write("Assets/AddressableAssetsData/AssetGroups/Schemas/Schema.asset", "not top level");
            Write("Assets/StreamingAssets/GameData/MapTable.json", "{}");

            List<GeneratedDataResult.FileHash> files = GeneratedDataCheck.ComputeFileHashes(_root);
            var names = new List<string>();
            foreach (var f in files) names.Add(f.file);

            CollectionAssert.AreEqual(new[]
            {
                "Assets/AddressableAssetsData/AssetGroups/Default Local Group.asset",
                "Assets/StreamingAssets/GameData/EnemyDeckTable.json",
                "Assets/StreamingAssets/GameData/MapTable.json",
                "Assets/_Project/Art/Maps/Forest.prefab",
                "Assets/_Project/Art/Maps/Obstacles/Deep/Tree.prefab",
                "Assets/_Project/Art/Maps/Obstacles/Rock.prefab",
            }, names);

            var sorted = new List<string>(names);
            sorted.Sort(StringComparer.Ordinal);
            CollectionAssert.AreEqual(sorted, names, "ordinal order");
            foreach (string n in names) Assert.IsFalse(n.Contains("\\"), "'/' separators");
        }

        [Test]
        public void Files_Sha256_IsLowercaseHexOfRawBytes_MissingFixedFileIsEmpty()
        {
            Write("Assets/StreamingAssets/GameData/MapTable.json", "hello");
            List<GeneratedDataResult.FileHash> files = GeneratedDataCheck.ComputeFileHashes(_root);

            GeneratedDataResult.FileHash map = files.Find(f => f.file.EndsWith("MapTable.json", StringComparison.Ordinal));
            GeneratedDataResult.FileHash deck = files.Find(f => f.file.EndsWith("EnemyDeckTable.json", StringComparison.Ordinal));
            Assert.AreEqual("2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824", map.sha256);
            Assert.AreEqual("", deck.sha256);
        }

        [Test]
        public void Files_HashChangesWithContent_AndAppearsWhenFileIsCreated()
        {
            string before = GeneratedDataCheck.ComputeFileHashes(_root)[1].sha256;   // MapTable.json, missing
            Write("Assets/StreamingAssets/GameData/MapTable.json", "a");
            string a = GeneratedDataCheck.ComputeFileHashes(_root)[1].sha256;
            Write("Assets/StreamingAssets/GameData/MapTable.json", "b");
            string b = GeneratedDataCheck.ComputeFileHashes(_root)[1].sha256;

            Assert.AreEqual("", before);
            Assert.AreNotEqual(before, a, "missing → present is a change");
            Assert.AreNotEqual(a, b);
        }

        // ── Result file ─────────────────────────────────────────────────────

        [Test]
        public void ResultFile_Passed_HasSchemaAndFields()
        {
            Write("Assets/_Project/Art/Maps/Forest.prefab", "forest");
            string resultPath = Path.Combine(_root, "Logs", "generated-data-validation", "last-result.json");

            Assert.IsTrue(GeneratedDataCheck.WriteResultFile(_root, new string[0], new[] { "a warning" }, resultPath));

            var r = JsonUtility.FromJson<GeneratedDataResult>(File.ReadAllText(resultPath));
            Assert.AreEqual(1, r.schema);
            Assert.IsTrue(r.passed);
            Assert.AreEqual(0, r.errorCount);
            Assert.AreEqual(1, r.warnCount);
            Assert.AreEqual("a warning", r.warnings[0]);
            Assert.IsFalse(string.IsNullOrEmpty(r.finishedUtc));
            Assert.AreEqual(3, r.files.Count);   // 2 fixed + the prefab
            StringAssert.Contains("\"sha256\"", File.ReadAllText(resultPath));
        }

        [Test]
        public void ResultFile_WithErrors_IsNotPassed_AndRewritesTheOldResult()
        {
            string resultPath = Path.Combine(_root, "Logs", "generated-data-validation", "last-result.json");
            Assert.IsTrue(GeneratedDataCheck.WriteResultFile(_root, new string[0], new string[0], resultPath));
            Assert.IsTrue(GeneratedDataCheck.WriteResultFile(_root, new[] { "boom", "bang" }, new string[0], resultPath));

            var r = JsonUtility.FromJson<GeneratedDataResult>(File.ReadAllText(resultPath));
            Assert.IsFalse(r.passed, "a stale 'passed' must not survive a failing run");
            Assert.AreEqual(2, r.errorCount);
            Assert.AreEqual(2, r.errors.Count);
        }

        // ── MapTable up-to-date + write-only-when-different ─────────────────

        private static List<MapData> RowsOf(params MapPrefabInfo[] maps) => MapExporter.BuildRows(maps);

        [Test]
        public void UpToDate_NoMapsAndNoFile_IsTrue()
        {
            string table = Path.Combine(_root, "MapTable.json");
            Assert.IsTrue(MapExporter.IsUpToDate(RowsOf(), table, out string reason), reason);
            Assert.IsNull(MapExporter.ExpectedText(RowsOf(), fileExists: false), "an empty project gets no file");
        }

        [Test]
        public void UpToDate_MapsButNoFile_IsFalse()
        {
            string table = Path.Combine(_root, "MapTable.json");
            Assert.IsFalse(MapExporter.IsUpToDate(RowsOf(MapToolTestSupport.ValidMap()), table, out string reason));
            StringAssert.Contains("missing", reason);
        }

        [Test]
        public void UpToDate_FileEqualsFreshExport_IsTrue_EvenWithCrlf_AndFalseWhenChanged()
        {
            List<MapData> rows = RowsOf(MapToolTestSupport.ValidMap());
            string text = MapExporter.ExpectedText(rows, true);
            string table = Write("MapTable.json", text);
            Assert.IsTrue(MapExporter.IsUpToDate(rows, table, out string reason), reason);

            File.WriteAllText(table, text.Replace("\n", "\r\n"));
            Assert.IsTrue(MapExporter.IsUpToDate(rows, table, out reason), "CRLF checkout is the same content");

            rows[0].Obstacles[0].Radius = 71f;
            Assert.IsFalse(MapExporter.IsUpToDate(rows, table, out reason));
            StringAssert.Contains("out of date", reason);
        }

        [Test]
        public void UpToDate_NoMapsButStaleFile_IsFalse_AndEmptyTableFileIsTrue()
        {
            string table = Write("MapTable.json", MapExporter.ExpectedText(RowsOf(MapToolTestSupport.ValidMap()), true));
            Assert.IsFalse(MapExporter.IsUpToDate(RowsOf(), table, out _), "rows removed but the file still has them");

            File.WriteAllText(table, MapExporter.ExpectedText(RowsOf(), true));
            Assert.IsTrue(MapExporter.IsUpToDate(RowsOf(), table, out string reason), reason);
        }

        [Test]
        public void Export_WritesOnlyWhenDifferent()
        {
            string table = Path.Combine(_root, "GameData", "MapTable.json");
            MapCollection collection = MapToolTestSupport.CollectionFor(MapToolTestSupport.ValidMap());

            MapExporter.ExportOutcome first = MapExporter.Export(collection, table);
            Assert.IsTrue(first.Passed, string.Join(";", first.Errors));
            Assert.IsTrue(first.Written);
            Assert.IsTrue(File.Exists(table));
            StringAssert.Contains("\"MapId\": \"Forest\"", File.ReadAllText(table));
            StringAssert.Contains("\"PrefabAddress\": \"Maps/Forest\"", File.ReadAllText(table));

            DateTime stamp = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(table, stamp);
            MapExporter.ExportOutcome second = MapExporter.Export(collection, table);
            Assert.IsTrue(second.Passed);
            Assert.IsFalse(second.Written, "identical content → no rewrite");
            Assert.AreEqual(stamp, File.GetLastWriteTimeUtc(table), "file untouched");

            File.WriteAllText(table, "{\"rows\":[]}");
            Assert.IsTrue(MapExporter.Export(collection, table).Written, "different content → rewritten");
        }

        [Test]
        public void Export_WithAnyError_WritesNoFile_AndKeepsTheOldOne()
        {
            LogAssert.ignoreFailingMessages = true;   // Export logs each validation Error (count not fixed)

            string table = Write("GameData/MapTable.json", "OLD");
            MapPrefabInfo broken = MapToolTestSupport.ValidMap();
            broken.Obstacles.Add(MapToolTestSupport.Circle(-300f, -400f, 50f));   // no mirror partner → Error
            MapCollection collection = MapToolTestSupport.CollectionFor(broken);

            MapExporter.ExportOutcome outcome = MapExporter.Export(collection, table);

            Assert.IsFalse(outcome.Passed);
            Assert.IsFalse(outcome.Written);
            Assert.Greater(outcome.Errors.Count, 0);
            Assert.AreEqual("OLD", File.ReadAllText(table));
        }

        [Test]
        public void Export_NoMapsAndNoFile_CreatesNothing()
        {
            string table = Path.Combine(_root, "GameData", "MapTable.json");
            MapExporter.ExportOutcome outcome = MapExporter.Export(MapToolTestSupport.CollectionFor(), table);
            Assert.IsTrue(outcome.Passed);
            Assert.IsFalse(outcome.Written);
            Assert.IsFalse(File.Exists(table));
        }

        [Test]
        public void Export_RowsAreSortedByMapId()
        {
            string table = Path.Combine(_root, "GameData", "MapTable.json");
            MapCollection collection = MapToolTestSupport.CollectionFor(
                MapToolTestSupport.ValidMap("Fortress", "Assets/_Project/Art/Maps/Fortress.prefab"),
                MapToolTestSupport.ValidMap("Forest", "Assets/_Project/Art/Maps/Forest.prefab"));
            Assert.IsTrue(MapExporter.Export(collection, table).Passed);

            MapTable back = JsonUtility.FromJson<MapTable>(File.ReadAllText(table));
            Assert.AreEqual("Forest", back.rows[0].MapId);
            Assert.AreEqual("Fortress", back.rows[1].MapId);
        }

        // ── §8.2 enemy deck check (M6b: a missing EnemyDeckTable.json is an Error, §5.5) ─────────────

        [Test]
        public void EnemyDeckCheck_MissingFile_IsError()
        {
            var errors = new List<string>();
            var warnings = new List<string>();
            List<EnemyDeckData> rows = GeneratedDataCheck.CheckEnemyDecks(
                Path.Combine(_root, "GameData", "EnemyDeckTable.json"), EnemyDeckGameData.DefaultFolder, errors, warnings);

            Assert.IsNull(rows);
            Assert.AreEqual(1, errors.Count, string.Join(" | ", errors));
            StringAssert.Contains("not found", errors[0]);
        }

        [Test]
        public void EnemyDeckCheck_UnparsableOrEmptyTable_IsError()
        {
            var errors = new List<string>();
            string bad = Write("GameData/EnemyDeckTable.json", "not json {{");
            Assert.IsNull(GeneratedDataCheck.CheckEnemyDecks(bad, EnemyDeckGameData.DefaultFolder, errors, new List<string>()));
            Assert.IsTrue(errors.Count >= 1);

            errors.Clear();
            string empty = Write("GameData/Empty.json", "{\"rows\":[]}");
            GeneratedDataCheck.CheckEnemyDecks(empty, EnemyDeckGameData.DefaultFolder, errors, new List<string>());
            Assert.IsTrue(MapToolTestSupport.AnyContains(errors, "no rows"), string.Join(" | ", errors));
        }

        [Test]
        public void EnemyDeckCheck_CopyOfTheCommittedTable_Passes()
        {
            string copy = Path.Combine(_root, "GameData", "EnemyDeckTable.json");
            Directory.CreateDirectory(Path.GetDirectoryName(copy));
            File.Copy(EnemyDeckExporter.DefaultTablePath, copy);

            var errors = new List<string>();
            List<EnemyDeckData> rows = GeneratedDataCheck.CheckEnemyDecks(copy, EnemyDeckGameData.DefaultFolder, errors, new List<string>());
            Assert.IsNotNull(rows);
            Assert.AreEqual(0, errors.Count, string.Join(" | ", errors));
        }

        // ── Real project (MapTable_UpToDate) ─────────────────────────────────

        [Test]
        public void MapTable_UpToDate()
        {
            // Re-export the map prefabs in memory and compare with the committed MapTable.json. No map prefabs and no
            // JSON → passes (IsUpToDate treats "nothing to write" as current).
            MapCollection collection = MapSourceCollector.Collect();
            List<MapData> fresh = MapExporter.BuildRows(collection.Maps);

            bool upToDate = MapExporter.IsUpToDate(fresh, MapExporter.AbsoluteTablePath(), out string reason);
            Assert.IsTrue(upToDate, reason);
        }
    }
}
