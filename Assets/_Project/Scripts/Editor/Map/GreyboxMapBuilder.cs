using System.Collections.Generic;
using System.IO;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Match;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// Grey-box map generator (map-terrain §5.4, ✅G3): writes <c>Assets/_Project/Art/Maps/{MapId}.prefab</c> for the two
    /// draft maps (root = <see cref="MapAuthoring"/> + a collider-less floor plane + one child per obstacle with
    /// <see cref="MapObstacle"/>), registers each as an Addressable (<c>Default Local Group</c>, address <c>Maps/{MapId}</c>)
    /// and finishes with <see cref="MapExporter.ExportAll"/>. An existing prefab is skipped (never overwritten — delete it
    /// to regenerate). Layout = the spec's §5.4 table (confirmed by the M3 measurement, §16.7). Callable from batch mode:
    /// <c>-executeMethod FantasyManager.Editor.Map.GreyboxMapBuilder.CreateAll</c>.
    /// </summary>
    public static class GreyboxMapBuilder
    {
        private const string DefaultGroupName = "Default Local Group";

        // Footprints in sim units (§5.4 table). Shared with ObstaclePrefabBuilder (§9.1) so the decorated obstacle
        // prefabs get exactly the same numbers as the grey boxes (same footprint = same MapTable.json).
        internal const float BoulderRadius = 110f;
        internal const float RockClusterRadius = 70f;
        internal const float TreeClusterRadius = 60f;
        internal const float LogSizeX = 160f, LogSizeY = 80f;
        internal const float WallSizeX = 60f, WallSizeY = 400f;
        internal const float CrateSizeX = 100f, CrateSizeY = 100f;
        internal const float FenceSizeX = 250f, FenceSizeY = 40f;

        private enum Kind { Circle, Box }

        // Sim-unit layout row. For a box SizeX × SizeY is the footprint before the yaw; for a circle Radius is used.
        // Mirror = also create the X-mirrored right-hand partner (circle (−x, y); box (−x, y) with yaw −yaw).
        private sealed class ObstacleSpec
        {
            public string Name;
            public Kind Kind;
            public float X, Y;
            public float Radius;
            public float SizeX, SizeY;
            public float YawDegrees;
            public float HeightWorld;   // view only (0.6–1.2 reads as low/mid)
            public bool Mirror;
        }

        private sealed class MapSpec
        {
            public string MapId;
            public string DisplayName;
            public List<ObstacleSpec> Obstacles = new List<ObstacleSpec>();
        }

        private static ObstacleSpec Circle(string name, float x, float y, float r, float h, bool mirror) =>
            new ObstacleSpec { Name = name, Kind = Kind.Circle, X = x, Y = y, Radius = r, HeightWorld = h, Mirror = mirror };

        private static ObstacleSpec Box(string name, float x, float y, float sx, float sy, float yaw, float h, bool mirror) =>
            new ObstacleSpec { Name = name, Kind = Kind.Box, X = x, Y = y, SizeX = sx, SizeY = sy, YawDegrees = yaw, HeightWorld = h, Mirror = mirror };

        // §5.4 draft layout (left-side values; Mirror rows get their right-hand partner generated).
        private static List<MapSpec> BuildSpecs()
        {
            var forest = new MapSpec { MapId = "Forest", DisplayName = "숲속 공터" };
            forest.Obstacles.Add(Circle("Rock_Centre_Top", 0f, 130f, BoulderRadius, 1.2f, false));      // self-paired (X = 0)
            forest.Obstacles.Add(Circle("Rock_Centre_Bottom", 0f, -130f, BoulderRadius, 1.2f, false));  // self-paired (X = 0)
            forest.Obstacles.Add(Circle("Rocks_Top", -450f, 380f, RockClusterRadius, 1.0f, true));
            forest.Obstacles.Add(Circle("Rocks_Bottom", -450f, -380f, RockClusterRadius, 1.0f, true));
            forest.Obstacles.Add(Circle("Trees", -750f, 150f, TreeClusterRadius, 1.2f, true));
            forest.Obstacles.Add(Box("Fallen_Log", -650f, -250f, LogSizeX, LogSizeY, 30f, 0.6f, true));

            var fortress = new MapSpec { MapId = "Fortress", DisplayName = "성채 앞 들판" };
            fortress.Obstacles.Add(Box("Wall_Top", 0f, 350f, WallSizeX, WallSizeY, 0f, 1.2f, false));     // self-paired, y 150~550
            fortress.Obstacles.Add(Box("Wall_Bottom", 0f, -350f, WallSizeX, WallSizeY, 0f, 1.2f, false)); // self-paired
            fortress.Obstacles.Add(Box("Crates", -450f, 0f, CrateSizeX, CrateSizeY, 0f, 0.8f, true));
            fortress.Obstacles.Add(Box("Fence_Top", -700f, 350f, FenceSizeX, FenceSizeY, 0f, 0.6f, true));
            fortress.Obstacles.Add(Box("Fence_Bottom", -700f, -350f, FenceSizeX, FenceSizeY, 0f, 0.6f, true));

            return new List<MapSpec> { forest, fortress };
        }

        [MenuItem("FantasyManager/Map/Create Grey-box Maps")]
        public static void CreateAll()
        {
            bool ok = true;
            int created = 0;
            try
            {
                EnsureFolder(MapSourceCollector.MapsFolder);

                foreach (MapSpec spec in BuildSpecs())
                {
                    string path = $"{MapSourceCollector.MapsFolder}/{spec.MapId}.prefab";
                    if (File.Exists(Path.Combine(MapSourceCollector.ProjectRoot, path)))
                    {
                        Log.Info($"GreyboxMapBuilder: {path} already exists — skipped (delete it to regenerate).");
                        // §5.4 R9: a skipped prefab still gets its missing / wrong Addressable entry repaired.
                        if (!EnsureAddressable(path, MapAuthoring.AddressFor(spec.MapId))) ok = false;
                        continue;
                    }

                    if (!CreatePrefab(spec, path)) { ok = false; continue; }
                    if (!RegisterAddressable(path, MapAuthoring.AddressFor(spec.MapId))) ok = false;
                    created++;
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                ok &= MapExporter.ExportAll();
            }
            catch (System.Exception e)
            {
                ok = false;
                Log.Error($"GreyboxMapBuilder: failed — {e.GetType().Name}: {e.Message}");
            }

            Log.Info($"GreyboxMapBuilder: {created} map prefab(s) created.");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool CreatePrefab(MapSpec spec, string assetPath)
        {
            var root = new GameObject(spec.MapId);
            try
            {
                MapAuthoringEditorUtil.Configure(root.AddComponent<MapAuthoring>(), spec.MapId, spec.DisplayName);

                // Floor: sized to the arena, no collider (view only).
                GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.name = "Floor";
                Object.DestroyImmediate(floor.GetComponent<Collider>());
                floor.transform.SetParent(root.transform, false);
                // Plane = 10 × 10 world units at scale 1; arena = 2·Half sim units × 0.01.
                floor.transform.localScale = new Vector3(
                    2f * CombatTuning.DefaultArenaHalfX * MapShapeExtractor.SimToWorldScale / 10f, 1f,
                    2f * CombatTuning.DefaultArenaHalfY * MapShapeExtractor.SimToWorldScale / 10f);

                foreach (ObstacleSpec o in spec.Obstacles)
                {
                    AddObstacle(root.transform, o, o.Name, o.X, o.Y, o.YawDegrees);
                    if (o.Mirror) AddObstacle(root.transform, o, o.Name + "_R", -o.X, o.Y, -o.YawDegrees);
                }

                PrefabUtility.SaveAsPrefabAsset(root, assetPath, out bool success);
                if (!success) Log.Error($"GreyboxMapBuilder: SaveAsPrefabAsset failed for {assetPath}");
                else Log.Info($"GreyboxMapBuilder: created {assetPath}");
                return success;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void AddObstacle(Transform parent, ObstacleSpec o, string name, float simX, float simY, float yawDegrees)
        {
            float h = o.HeightWorld;
            Vector3 pos = SimWorld.ToWorld(new SimVec2(simX, simY), MapShapeExtractor.SimToWorldScale);
            pos.y = h * 0.5f;

            GameObject go;
            if (o.Kind == Kind.Circle)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(go.GetComponent<Collider>());   // the default CapsuleCollider → our vertical one
                float d = 2f * o.Radius * MapShapeExtractor.SimToWorldScale;
                go.transform.localScale = new Vector3(d, h * 0.5f, d);  // cylinder mesh: height 2, radius 0.5
                var capsule = go.AddComponent<CapsuleCollider>();
                capsule.direction = 1;                                  // Y axis (vertical)
                capsule.radius = 0.5f;
                capsule.height = 2f;
                capsule.center = Vector3.zero;
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);    // keeps its BoxCollider (size 1)
                go.transform.localScale = new Vector3(
                    o.SizeX * MapShapeExtractor.SimToWorldScale, h, o.SizeY * MapShapeExtractor.SimToWorldScale);
            }

            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
            go.AddComponent<MapObstacle>();
        }

        // Leaves a correct entry (any group) alone; registers a missing entry or fixes a wrong address.
        private static bool EnsureAddressable(string assetPath, string address)
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings != null)
            {
                AddressableAssetEntry existing = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(assetPath));
                if (existing != null && existing.address == address) return true;
            }
            Log.Info($"GreyboxMapBuilder: repairing Addressable entry of {assetPath} → {address}");
            return RegisterAddressable(assetPath, address);
        }

        private static bool RegisterAddressable(string assetPath, string address)
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null)
            {
                Log.Error("GreyboxMapBuilder: Addressables settings not found — cannot register " + assetPath);
                return false;
            }

            AddressableAssetGroup group = settings.FindGroup(DefaultGroupName) ?? settings.DefaultGroup;
            if (group == null)
            {
                Log.Error($"GreyboxMapBuilder: Addressables group '{DefaultGroupName}' not found — cannot register {assetPath}");
                return false;
            }

            string guid = AssetDatabase.AssetPathToGUID(assetPath);
            AddressableAssetEntry entry = settings.CreateOrMoveEntry(guid, group, readOnly: false, postEvent: false);
            if (entry == null)
            {
                Log.Error($"GreyboxMapBuilder: could not create an Addressable entry for {assetPath}");
                return false;
            }
            entry.address = address;   // default would be the file path — the rule is Maps/{MapId} (§5.1)
            settings.SetDirty(AddressableAssetSettings.ModificationEvent.EntryMoved, entry, true);
            return true;
        }

        // Creates every missing folder of "Assets/A/B/C" through the AssetDatabase.
        internal static void EnsureFolder(string assetFolder)
        {
            string[] parts = assetFolder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
