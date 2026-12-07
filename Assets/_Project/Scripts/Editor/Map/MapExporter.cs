using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// Map prefabs → <c>MapTable.json</c> (map-terrain §5.2). Menu <c>FantasyManager/Map/Export All Maps</c> and an
    /// [InitializeOnLoad] hook on <c>PrefabStage.prefabSaved</c> for any prefab under
    /// <see cref="MapSourceCollector.MapsFolder"/> (✅G6 — an obstacle prefab's footprint change makes the map JSON stale
    /// too). Order: collect → validate (§8.1) → on any Error write NOTHING + Console error → otherwise write only when
    /// the text differs from the existing file. The validation result file (§5.5) is written either way.
    /// JSON formatting = the other GameData tables (<c>JsonUtility</c> pretty print, UTF-8 without BOM).
    /// </summary>
    [InitializeOnLoad]
    public static class MapExporter
    {
        public const string MapTableAssetPath = "Assets/StreamingAssets/GameData/MapTable.json";

        private static bool _exportQueued;

        static MapExporter()
        {
            // Idempotent (-= then +=), unbound before the next domain reload.
            PrefabStage.prefabSaved -= OnPrefabSaved;
            PrefabStage.prefabSaved += OnPrefabSaved;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
        }

        private static void OnBeforeAssemblyReload()
        {
            PrefabStage.prefabSaved -= OnPrefabSaved;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
        }

        // §5.2 / G6 — any prefab saved under Art/Maps/ (map prefab or obstacle prefab) re-exports the whole table.
        private static void OnPrefabSaved(GameObject prefabRoot)
        {
            PrefabStage stage = prefabRoot != null ? PrefabStageUtility.GetPrefabStage(prefabRoot) : null;
            string path = stage != null ? stage.assetPath : null;
            if (!IsMapsPath(path)) return;

            // Run after the save finished (and coalesce several saves into one export).
            if (_exportQueued) return;
            _exportQueued = true;
            EditorApplication.delayCall += () =>
            {
                _exportQueued = false;
                ExportAll();
            };
        }

        public static bool IsMapsPath(string assetPath) =>
            !string.IsNullOrEmpty(assetPath) &&
            assetPath.StartsWith(MapSourceCollector.MapsFolder + "/", StringComparison.Ordinal);

        [MenuItem("FantasyManager/Map/Export All Maps")]
        public static void ExportAllMenu() => ExportAll();

        /// <summary>Exports every map (see class summary). Returns true when the export passed validation (file written or already current).</summary>
        public static bool ExportAll()
        {
            MapCollection collection = MapSourceCollector.Collect();
            // §8.1 last row: the committed enemy decks feed the placement Warn (an unreadable table = rule skipped here;
            // §8.2 reports it in the generated-data check).
            collection.EnemyDecks = EnemyDeckTableFile.TryRead(EnemyDeckExporter.DefaultTablePath, out List<EnemyDeckData> decks, out _) ? decks : null;
            string tablePath = AbsoluteTablePath();
            ExportOutcome outcome = Export(collection, tablePath);

            if (outcome.Written) AssetDatabase.ImportAsset(MapTableAssetPath, ImportAssetOptions.ForceUpdate);

            // Result file (§5.5) — always, pass or fail, from the FULL check (§8.1 + §8.2 + MapTable up-to-date). A map-only
            // result would record the EnemyDeckTable.json hash as "passed" without checking it (M6b review). The hashes
            // include the MapTable.json written just above.
            GeneratedDataCheck.RunAndWriteResult();
            if (outcome.Passed)
            {
                Log.Info(outcome.Written
                    ? $"MapExporter: wrote {MapTableAssetPath} ({collection.Maps.Count} map(s), {outcome.Warnings.Count} warning(s))."
                    : $"MapExporter: {MapTableAssetPath} is already up to date ({collection.Maps.Count} map(s), {outcome.Warnings.Count} warning(s)).");
            }
            else
            {
                Log.Error($"MapExporter: map check failed — {outcome.Errors.Count} error(s); {MapTableAssetPath} NOT written.");
            }
            return outcome.Passed;
        }

        public sealed class ExportOutcome
        {
            public bool Passed;
            public bool Written;
            public readonly List<string> Errors = new List<string>();
            public readonly List<string> Warnings = new List<string>();
        }

        /// <summary>Testable core: validate, then write <paramref name="tableFilePath"/> only when needed. Never touches AssetDatabase.</summary>
        public static ExportOutcome Export(MapCollection collection, string tableFilePath)
        {
            var outcome = new ExportOutcome();
            List<MapData> rows = BuildRows(collection.Maps);

            foreach (DataIssue issue in MapValidator.Validate(collection.ToInput(rows)))
            {
                if (issue.IsError)
                {
                    Log.Error(issue.Message);
                    outcome.Errors.Add(issue.Message);
                }
                else
                {
                    Log.Warn(issue.Message);
                    outcome.Warnings.Add(issue.Message);
                }
            }
            if (collection.Tuning != null && collection.Tuning.LoadWarning != null) outcome.Warnings.Add(collection.Tuning.LoadWarning);

            outcome.Passed = outcome.Errors.Count == 0;
            if (!outcome.Passed) return outcome;

            bool exists = File.Exists(tableFilePath);
            string expected = ExpectedText(rows, exists);
            if (expected == null) return outcome; // no maps and no file → nothing to write

            try
            {
                if (exists && string.Equals(ReadNormalized(tableFilePath), expected, StringComparison.Ordinal)) return outcome;
                Directory.CreateDirectory(Path.GetDirectoryName(tableFilePath));
                File.WriteAllText(tableFilePath, expected, new UTF8Encoding(false));
                outcome.Written = true;
            }
            catch (Exception e)
            {
                outcome.Passed = false;
                string msg = $"MapExporter: writing {tableFilePath} failed — {e.Message}";
                Log.Error(msg);
                outcome.Errors.Add(msg);
            }
            return outcome;
        }

        /// <summary>Rows sorted by MapId (ordinal), the obstacle lists as exported.</summary>
        public static List<MapData> BuildRows(IReadOnlyList<MapPrefabInfo> maps)
        {
            var rows = new List<MapData>(maps.Count);
            for (int i = 0; i < maps.Count; i++)
            {
                MapPrefabInfo m = maps[i];
                if (m == null) continue;
                rows.Add(new MapData
                {
                    MapId = m.MapId,
                    DisplayName = m.DisplayName,
                    PrefabAddress = FantasyManager.Match.MapAuthoring.AddressFor(m.MapId),
                    Obstacles = m.Obstacles,
                });
            }
            rows.Sort((a, b) => string.CompareOrdinal(a.MapId, b.MapId));
            return rows;
        }

        /// <summary>
        /// The file text the exporter would write for <paramref name="rows"/>. Null = "write nothing": no maps AND no
        /// existing file (the file is not created for an empty project). No maps with an existing file → an empty table.
        /// </summary>
        public static string ExpectedText(IReadOnlyList<MapData> rows, bool fileExists)
        {
            if (rows.Count == 0 && !fileExists) return null;
            var table = new MapTable { rows = new List<MapData>(rows) };
            return JsonUtility.ToJson(table, prettyPrint: true);
        }

        /// <summary>
        /// §5.5 "up-to-date" comparison (also the <c>MapTable_UpToDate</c> test and the build check): true when the
        /// committed file equals what a fresh export of <paramref name="rows"/> would write. Never writes.
        /// </summary>
        public static bool IsUpToDate(IReadOnlyList<MapData> rows, string tableFilePath, out string reason)
        {
            bool exists = File.Exists(tableFilePath);
            string expected = ExpectedText(rows, exists);
            if (expected == null)
            {
                reason = null;
                return true;
            }
            if (!exists)
            {
                reason = $"{MapTableAssetPath} is missing but {rows.Count} map prefab(s) exist — run FantasyManager/Map/Export All Maps.";
                return false;
            }
            if (!string.Equals(ReadNormalized(tableFilePath), expected, StringComparison.Ordinal))
            {
                reason = $"{MapTableAssetPath} is out of date with the map prefabs — run FantasyManager/Map/Export All Maps.";
                return false;
            }
            reason = null;
            return true;
        }

        // A git checkout may turn LF into CRLF; the content is the same, so compare with LF line endings.
        private static string ReadNormalized(string path) => File.ReadAllText(path).Replace("\r\n", "\n");

        public static string AbsoluteTablePath() =>
            Path.Combine(MapSourceCollector.ProjectRoot, MapTableAssetPath.Replace('/', Path.DirectorySeparatorChar));
    }
}
