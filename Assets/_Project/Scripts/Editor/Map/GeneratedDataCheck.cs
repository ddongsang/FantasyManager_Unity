using System;
using System.Collections.Generic;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Editor.Map;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Generated-data check (map-terrain §5.5): the validation result file the commit hook reads, the
    /// <c>Validate Generated Data</c> menu / CLI entry, and the pre-build check. Lives in namespace
    /// <c>FantasyManager.Editor</c> so the CLI name stays <c>FantasyManager.Editor.GeneratedDataCheck.ValidateAll</c>.
    ///
    /// Guarded files (G4) — project-root-relative, '/' separators, ordinal order, SHA-256 of the raw bytes, lower-case hex:
    /// <c>Assets/_Project/Art/Maps/**/*.prefab</c> (recursive, existing only), <c>Assets/AddressableAssetsData/AssetGroups/*.asset</c>
    /// (top level, existing only) and the two fixed paths <c>MapTable.json</c> / <c>EnemyDeckTable.json</c> (always listed,
    /// <c>sha256: ""</c> when missing). <c>.meta</c> files are not listed.
    /// </summary>
    public sealed class GeneratedDataCheck : IPreprocessBuildWithReport
    {
        public const string MapsFolder = "Assets/_Project/Art/Maps";
        public const string AssetGroupsFolder = "Assets/AddressableAssetsData/AssetGroups";
        public const string MapTablePath = "Assets/StreamingAssets/GameData/MapTable.json";
        public const string EnemyDeckTablePath = "Assets/StreamingAssets/GameData/EnemyDeckTable.json";

        public int callbackOrder => 0;

        // ── Menu / CLI ─────────────────────────────────────────────────────

        /// <summary>
        /// Menu <c>FantasyManager/Map/Validate Generated Data</c> and CLI
        /// <c>-executeMethod FantasyManager.Editor.GeneratedDataCheck.ValidateAll</c>. Never writes MapTable.json (use Export All Maps).
        /// Batch mode exits 0 = passed, 1 = failed (like CsvToJsonImporter.ConvertAll).
        /// </summary>
        [MenuItem("FantasyManager/Map/Validate Generated Data")]
        public static void ValidateAll()
        {
            string projectRoot = MapSourceCollector.ProjectRoot;
            GeneratedDataResult result = Run(forBuild: false, projectRoot);
            bool written = result.Write(GeneratedDataResult.DefaultResultPath(projectRoot));

            if (result.passed)
                Log.Info($"GeneratedDataCheck: passed ({result.warnCount} warning(s), {result.files.Count} guarded file(s) hashed).");
            else
                Log.Error($"GeneratedDataCheck: FAILED — {result.errorCount} error(s), {result.warnCount} warning(s).");

            if (Application.isBatchMode) EditorApplication.Exit(result.passed && written ? 0 : 1);
        }

        // ── Pre-build check ────────────────────────────────────────────────

        public void OnPreprocessBuild(BuildReport report)
        {
            GeneratedDataResult result = Run(forBuild: true, MapSourceCollector.ProjectRoot);
            if (result.passed)
            {
                Log.Info($"GeneratedDataCheck: pre-build check passed ({result.warnCount} warning(s)).");
                return;
            }

            string summary = $"Generated data check failed — {result.errorCount} error(s). Fix them, run FantasyManager/Map/Validate Generated Data, then build again.";
            foreach (string e in result.errors) Log.Error(e);
            throw new BuildFailedException(summary);
        }

        // ── The check ──────────────────────────────────────────────────────

        /// <summary>
        /// Runs the checks and returns the result (does NOT write the file). Always: §8.1 map check over the prefabs +
        /// the committed MapTable rows (row ↔ prefab) + "MapTable.json equals a fresh export" (§5.5 up-to-date) +
        /// the §8.2 enemy deck check of EnemyDeckTable.json (a missing file is an Error since M6b).
        /// <paramref name="forBuild"/> adds: ≥ 1 map row, and <c>BuildAddressablesWithPlayerBuild</c> must be on (build-with-player).
        /// </summary>
        public static GeneratedDataResult Run(bool forBuild, string projectRoot)
        {
            var errors = new List<string>();
            var warnings = new List<string>();

            try
            {
                // §8.2 enemy deck check first: the rows also feed the §8.1 enemy-placement Warn. Kept in separate lists —
                // the "MapTable up to date" comparison below only runs when the MAP rules passed.
                var deckErrors = new List<string>();
                var deckWarnings = new List<string>();
                List<EnemyDeckData> deckRows = CheckEnemyDecks(EnemyDeckTableFilePath(projectRoot), GameDataFolder(projectRoot), deckErrors, deckWarnings);

                MapCollection collection = MapSourceCollector.Collect();
                collection.EnemyDecks = deckRows;
                string tablePath = MapExporter.AbsoluteTablePath();

                // Committed rows (null when the file does not exist) — cross-checked against the prefabs.
                List<MapData> committed = ReadCommittedRows(tablePath, errors);

                foreach (DataIssue issue in MapValidator.Validate(collection.ToInput(committed)))
                    (issue.IsError ? errors : warnings).Add(issue.Message);
                if (collection.Tuning != null && collection.Tuning.LoadWarning != null) warnings.Add(collection.Tuning.LoadWarning);

                // Up-to-date: only meaningful when the maps themselves are valid (otherwise there is nothing to compare).
                if (errors.Count == 0)
                {
                    List<MapData> fresh = MapExporter.BuildRows(collection.Maps);
                    if (!MapExporter.IsUpToDate(fresh, tablePath, out string reason)) errors.Add(reason);
                }

                errors.AddRange(deckErrors);
                warnings.AddRange(deckWarnings);

                if (forBuild)
                {
                    int rowCount = committed != null ? committed.Count : 0;
                    if (rowCount < 1) errors.Add($"{MapTablePath} has no map row — a Player build needs at least one map (run Create Grey-box Maps / Export All Maps).");
                    CheckAddressablesBuildOption(errors);
                }
            }
            catch (Exception e)
            {
                errors.Add($"GeneratedDataCheck: unexpected exception — {e.GetType().Name}: {e.Message}");
            }

            return BuildResult(projectRoot, errors, warnings);
        }

        /// <summary>
        /// §8.2 enemy deck check of the table at <paramref name="tablePath"/> against the game data in
        /// <paramref name="gameDataFolder"/>. A MISSING file is an Error (§5.5, M6b — the game cannot start a match
        /// without it). Returns the parsed rows (null when the file is missing / unreadable).
        /// </summary>
        public static List<EnemyDeckData> CheckEnemyDecks(string tablePath, string gameDataFolder, List<string> errors, List<string> warnings)
        {
            EnemyDeckValidationInput input = EnemyDeckTableFile.LoadInput(tablePath, EnemyDeckGameData.Load(gameDataFolder));
            foreach (DataIssue issue in EnemyDeckValidator.Validate(input))
                (issue.IsError ? errors : warnings).Add(issue.Message);
            return input.Rows;
        }

        private static string EnemyDeckTableFilePath(string projectRoot) =>
            Path.Combine(projectRoot, EnemyDeckTablePath.Replace('/', Path.DirectorySeparatorChar));

        private static string GameDataFolder(string projectRoot) =>
            Path.Combine(projectRoot, "Assets", "StreamingAssets", "GameData");

        /// <summary>Full check (<paramref name="forBuild"/> = false) + writes the default result file. Used by the enemy deck export after it writes the table.</summary>
        public static GeneratedDataResult RunAndWriteResult()
        {
            string projectRoot = MapSourceCollector.ProjectRoot;
            GeneratedDataResult result = Run(forBuild: false, projectRoot);
            result.Write(GeneratedDataResult.DefaultResultPath(projectRoot));
            return result;
        }

        private static List<MapData> ReadCommittedRows(string tablePath, List<string> errors)
        {
            if (!File.Exists(tablePath)) return null;
            try
            {
                var table = JsonUtility.FromJson<MapTable>(File.ReadAllText(tablePath));
                return table != null && table.rows != null ? table.rows : new List<MapData>();
            }
            catch (Exception e)
            {
                errors.Add($"{MapTablePath} cannot be parsed — {e.Message}");
                return null;
            }
        }

        // §5.5 ② — kept in a separate method so no Addressables type appears in a public signature.
        private static void CheckAddressablesBuildOption(List<string> errors)
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null)
            {
                errors.Add("Addressables settings not found — the Player build would ship without map prefabs.");
                return;
            }
            if (settings.BuildAddressablesWithPlayerBuild != AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer)
            {
                errors.Add("AddressableAssetSettings.BuildAddressablesWithPlayerBuild is not 'Build Addressables content on Player Build' — " +
                           "the Player would be built without the map bundles. Turn it on (Addressables Settings > Build and Play Mode Scripts).");
            }
        }

        // ── Result file ────────────────────────────────────────────────────

        public static GeneratedDataResult BuildResult(string projectRoot, IEnumerable<string> errors, IEnumerable<string> warnings)
        {
            var errorList = new List<string>(errors ?? Array.Empty<string>());
            var warnList = new List<string>(warnings ?? Array.Empty<string>());
            return new GeneratedDataResult
            {
                schema = GeneratedDataResult.CurrentSchema,
                finishedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                passed = errorList.Count == 0,
                errorCount = errorList.Count,
                warnCount = warnList.Count,
                errors = DataValidationResult.Cap(errorList),
                warnings = DataValidationResult.Cap(warnList),
                files = ComputeFileHashes(projectRoot),
            };
        }

        /// <summary>Builds + writes the result file (default path). False when the file could not be written.</summary>
        public static bool WriteResultFile(string projectRoot, IEnumerable<string> errors, IEnumerable<string> warnings, string resultPath = null)
        {
            try
            {
                GeneratedDataResult result = BuildResult(projectRoot, errors, warnings);
                return result.Write(resultPath ?? GeneratedDataResult.DefaultResultPath(projectRoot));
            }
            catch (Exception e)
            {
                Log.Error($"GeneratedDataCheck: cannot build the result file — {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// The guarded-file hash list (G4, see class summary). <paramref name="projectRoot"/> = the folder that holds
        /// <c>Assets</c>. A missing fixed-path file gets <c>sha256: ""</c>; glob matches only exist when present.
        /// </summary>
        public static List<GeneratedDataResult.FileHash> ComputeFileHashes(string projectRoot)
        {
            var paths = new SortedSet<string>(StringComparer.Ordinal)
            {
                MapTablePath,
                EnemyDeckTablePath,
            };

            AddGlob(projectRoot, MapsFolder, "*.prefab", SearchOption.AllDirectories, paths);
            AddGlob(projectRoot, AssetGroupsFolder, "*.asset", SearchOption.TopDirectoryOnly, paths);

            var list = new List<GeneratedDataResult.FileHash>(paths.Count);
            foreach (string rel in paths)
            {
                string full = Path.Combine(projectRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                string hash = File.Exists(full) ? DataValidationResult.Sha256Hex(File.ReadAllBytes(full)) : "";
                list.Add(new GeneratedDataResult.FileHash { file = rel, sha256 = hash });
            }
            return list;
        }

        private static void AddGlob(string projectRoot, string relFolder, string pattern, SearchOption option, SortedSet<string> into)
        {
            string folder = Path.Combine(projectRoot, relFolder.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(folder)) return;

            string ext = pattern.Substring(1); // "*.prefab" → ".prefab"
            foreach (string full in Directory.GetFiles(folder, pattern, option))
            {
                // "*.asset" style patterns can match longer extensions on some runtimes — keep the exact extension only.
                if (!string.Equals(Path.GetExtension(full), ext, StringComparison.OrdinalIgnoreCase)) continue;
                string rel = Path.GetRelativePath(projectRoot, full).Replace('\\', '/');
                into.Add(rel);
            }
        }
    }
}
