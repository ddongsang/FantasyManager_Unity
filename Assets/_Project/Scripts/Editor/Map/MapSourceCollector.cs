using System;
using System.Collections.Generic;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Match;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace FantasyManager.Editor.Map
{
    /// <summary>Everything the exporter / checker reads from the project in one go (the thin Unity-facing layer over <see cref="MapValidationInput"/>).</summary>
    public sealed class MapCollection
    {
        public readonly List<MapPrefabInfo> Maps = new List<MapPrefabInfo>();
        public readonly List<AddressEntryInfo> Addresses = new List<AddressEntryInfo>();
        public bool AddressablesAvailable;
        public MapTuningInfo Tuning = new MapTuningInfo();

        /// <summary>Committed EnemyDeckTable rows for the §8.1 enemy-placement Warn (null = not loaded → rule skipped). Set by the caller.</summary>
        public List<EnemyDeckData> EnemyDecks;

        /// <summary>The validator input for these maps, with <paramref name="tableRows"/> as the table to cross-check (null = skip).</summary>
        public MapValidationInput ToInput(List<MapData> tableRows) => new MapValidationInput
        {
            Maps = Maps,
            Addresses = Addresses,
            AddressablesAvailable = AddressablesAvailable,
            TableRows = tableRows,
            EnemyDecks = EnemyDecks,
            Tuning = Tuning,
        };
    }

    /// <summary>
    /// Reads every map prefab under <see cref="MapsFolder"/> (root with <see cref="MapAuthoring"/>; obstacle prefabs
    /// without it are skipped), extracts + mirror-snaps the obstacle footprints (§5.1 / §5.2) and lists the
    /// Addressables entries. Prefabs are opened with <c>PrefabUtility.LoadPrefabContents</c> so inactive checks and
    /// world transforms behave like in a scene.
    /// </summary>
    public static class MapSourceCollector
    {
        public const string MapsFolder = "Assets/_Project/Art/Maps";

        public static MapCollection Collect(string constantTablePath = null)
        {
            var result = new MapCollection { Tuning = MapTuningReader.Load(constantTablePath) };

            if (AssetDatabase.IsValidFolder(MapsFolder))
            {
                string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { MapsFolder });
                var paths = new List<string>(guids.Length);
                foreach (string guid in guids) paths.Add(AssetDatabase.GUIDToAssetPath(guid));
                paths.Sort(StringComparer.Ordinal);

                foreach (string path in paths)
                {
                    MapPrefabInfo info = ReadPrefab(path);
                    if (info != null) result.Maps.Add(info);
                }
            }

            CollectAddresses(result);
            return result;
        }

        /// <summary>Reads one prefab. Null when its root has no <see cref="MapAuthoring"/> (an obstacle prefab, §5.2 G6).</summary>
        public static MapPrefabInfo ReadPrefab(string assetPath)
        {
            GameObject root = null;
            try
            {
                root = PrefabUtility.LoadPrefabContents(assetPath);
                return ReadMapRoot(root, assetPath);
            }
            catch (Exception e)
            {
                Log.Error($"MapSourceCollector: cannot read prefab {assetPath} — {e.Message}");
                var failed = new MapPrefabInfo { PrefabPath = assetPath };
                failed.ExtractErrors.Add($"prefab could not be opened: {e.Message}");
                return failed;
            }
            finally
            {
                if (root != null) PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Builds the info from an already loaded map root (also used by the Scene-view overlay on the open prefab
        /// stage and by tests). Null when the root has no <see cref="MapAuthoring"/>.
        /// </summary>
        public static MapPrefabInfo ReadMapRoot(GameObject root, string assetPath)
        {
            if (root == null) return null;
            MapAuthoring authoring = root.GetComponent<MapAuthoring>();
            if (authoring == null) return null;

            var info = new MapPrefabInfo
            {
                PrefabPath = assetPath ?? "",
                MapId = authoring.MapId ?? "",
                DisplayName = authoring.DisplayName ?? "",
            };

            // §5.2 — hierarchy traversal order; inactive GameObjects are excluded.
            MapObstacle[] obstacles = root.GetComponentsInChildren<MapObstacle>(true);
            for (int k = 0; k < obstacles.Length; k++)
            {
                MapObstacle ob = obstacles[k];
                if (!MapShapeExtractor.IsActiveInHierarchyChain(ob.gameObject)) continue;

                string label = $"obstacle '{HierarchyPath(ob.transform)}'";
                if (MapShapeExtractor.TryExtract(ob, MapShapeExtractor.SimToWorldScale, label,
                        out MapObstacleData data, info.ExtractErrors, info.ExtractWarnings))
                {
                    info.Obstacles.Add(data);
                }
            }

            MapMirrorSnap.Apply(info.Obstacles);
            return info;
        }

        private static string HierarchyPath(Transform t)
        {
            string path = t.name;
            for (Transform p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        private static void CollectAddresses(MapCollection result)
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            result.AddressablesAvailable = settings != null;
            if (settings == null) return;

            foreach (AddressableAssetGroup group in settings.groups)
            {
                if (group == null) continue;
                foreach (AddressableAssetEntry entry in group.entries)
                {
                    string assetPath = entry.AssetPath ?? "";
                    bool underMaps = assetPath.StartsWith(MapsFolder + "/", StringComparison.Ordinal);
                    bool mapAddress = entry.address != null && entry.address.StartsWith(MapAuthoring.AddressPrefix, StringComparison.Ordinal);
                    if (!underMaps && !mapAddress) continue;
                    result.Addresses.Add(new AddressEntryInfo { Address = entry.address ?? "", AssetPath = assetPath });
                }
            }
        }

        /// <summary>Project root (the folder above <c>Assets</c>).</summary>
        public static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;
    }
}
