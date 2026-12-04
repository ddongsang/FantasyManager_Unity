using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Match;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// One-shot grey box → decorated map conversion (map-terrain §9.1, ✅N2). Menu
    /// <c>FantasyManager/Map/Build Obstacle Prefabs</c> / batch <c>-executeMethod FantasyManager.Editor.Map.ObstaclePrefabBuilder.BuildAll</c>:
    /// 1) writes <c>Art/Maps/Obstacles/{Name}.prefab</c> (root = MapObstacle + FadeOnOcclude + ONE footprint collider, child
    /// <c>Visual</c> = KayKit mesh instance(s) fitted to the footprint, P1/P2) — existing prefabs are never overwritten;
    /// 2) replaces every grey-box child (Cube/Cylinder + MapObstacle) of the map prefabs with a nested instance of the
    /// matching obstacle prefab (same local XZ, same rotation, scale 1, same name and sibling order);
    /// 3) runs <see cref="MapExporter.ExportAll"/> and FAILS when MapTable.json changed (= the M3 measurement would no
    /// longer hold). Footprint numbers come from <see cref="GreyboxMapBuilder"/>'s constants (one source).
    /// </summary>
    public static class ObstaclePrefabBuilder
    {
        public const string ObstaclesFolder = MapSourceCollector.MapsFolder + "/Obstacles";

        private const string ForestFolder = "Assets/_Project/Art/Environment/KayKit/Forest/";
        private const string HexagonFolder = "Assets/_Project/Art/Environment/KayKit/Hexagon/";
        private const string ForestFadeMaterial = "Assets/_Project/Art/Materials/M_DitherFade_Forest.mat";
        private const string HexagonFadeMaterial = "Assets/_Project/Art/Materials/M_DitherFade_Hexagon.mat";

        private const float CoverageWarnThreshold = 0.9f;   // §9.1 step 2: any axis below 90% = Warn
        private const float MinHeightMeters = 0.05f;
        private const float AxisEpsilon = 1e-3f;

        private enum Pack { Forest, Hexagon }

        // Extra / single mesh of a picture. (Fx, Fz) = centre offset as a fraction of the FIRST piece's XZ size.
        private sealed class Piece
        {
            public readonly string Path;
            public readonly float Fx, Fz;
            public Piece(string path, float fx = 0f, float fz = 0f) { Path = path; Fx = fx; Fz = fz; }
        }

        private sealed class ObstacleDef
        {
            public string Name;
            public bool IsCircle;
            public float RadiusSim;          // circle
            public float SizeXSim, SizeYSim; // box (before yaw)
            public Pack Pack;
            public bool Tile;                // repeat Pieces[0] along the long axis (wall / fence)
            public Piece[] Pieces;
        }

        // TODO(provisional, §9.1): the mesh picks and the multi-mesh offsets — chosen without seeing the models; the user
        // may swap the child meshes in Prefab Mode afterwards.
        private static readonly ObstacleDef[] Defs =
        {
            new ObstacleDef { Name = "Obs_BoulderLarge", IsCircle = true, RadiusSim = GreyboxMapBuilder.BoulderRadius, Pack = Pack.Forest,
                Pieces = new[] { new Piece(ForestFolder + "Rock_1_A_Color1.fbx") } },
            new ObstacleDef { Name = "Obs_RockCluster", IsCircle = true, RadiusSim = GreyboxMapBuilder.RockClusterRadius, Pack = Pack.Forest,
                Pieces = new[] { new Piece(ForestFolder + "Rock_2_B_Color1.fbx"), new Piece(ForestFolder + "Rock_3_A_Color1.fbx", 0.6f, 0.4f) } },
            new ObstacleDef { Name = "Obs_TreeCluster", IsCircle = true, RadiusSim = GreyboxMapBuilder.TreeClusterRadius, Pack = Pack.Forest,
                Pieces = new[] { new Piece(ForestFolder + "Tree_1_A_Color1.fbx"), new Piece(ForestFolder + "Tree_2_A_Color1.fbx", 0.7f, 0.5f),
                                 new Piece(ForestFolder + "Tree_1_B_Color1.fbx", -0.4f, 0.8f) } },
            new ObstacleDef { Name = "Obs_LogPile", SizeXSim = GreyboxMapBuilder.LogSizeX, SizeYSim = GreyboxMapBuilder.LogSizeY, Pack = Pack.Hexagon,
                Pieces = new[] { new Piece(HexagonFolder + "Props/resource_lumber.fbx") } },
            new ObstacleDef { Name = "Obs_WallSegment", SizeXSim = GreyboxMapBuilder.WallSizeX, SizeYSim = GreyboxMapBuilder.WallSizeY, Pack = Pack.Hexagon, Tile = true,
                Pieces = new[] { new Piece(HexagonFolder + "Buildings/wall_straight.fbx") } },
            new ObstacleDef { Name = "Obs_CrateStack", SizeXSim = GreyboxMapBuilder.CrateSizeX, SizeYSim = GreyboxMapBuilder.CrateSizeY, Pack = Pack.Hexagon,
                Pieces = new[] { new Piece(HexagonFolder + "Props/crate_A_big.fbx"), new Piece(HexagonFolder + "Props/crate_B_small.fbx", 0.75f, 0.25f) } },
            new ObstacleDef { Name = "Obs_Fence", SizeXSim = GreyboxMapBuilder.FenceSizeX, SizeYSim = GreyboxMapBuilder.FenceSizeY, Pack = Pack.Hexagon, Tile = true,
                Pieces = new[] { new Piece(HexagonFolder + "Buildings/fence_wood_straight.fbx") } },
        };

        // Grey-box child name (without the "_R" mirror suffix) → obstacle prefab name (§9.1 table, §5.4 layout).
        private static readonly Dictionary<string, string> GreyboxToPrefab = new Dictionary<string, string>
        {
            { "Rock_Centre_Top", "Obs_BoulderLarge" }, { "Rock_Centre_Bottom", "Obs_BoulderLarge" },
            { "Rocks_Top", "Obs_RockCluster" }, { "Rocks_Bottom", "Obs_RockCluster" },
            { "Trees", "Obs_TreeCluster" },
            { "Fallen_Log", "Obs_LogPile" },
            { "Wall_Top", "Obs_WallSegment" }, { "Wall_Bottom", "Obs_WallSegment" },
            { "Crates", "Obs_CrateStack" },
            { "Fence_Top", "Obs_Fence" }, { "Fence_Bottom", "Obs_Fence" },
        };

        [MenuItem("FantasyManager/Map/Build Obstacle Prefabs")]
        public static void BuildAll()
        {
            bool ok = true;
            int created = 0, replaced = 0;
            try
            {
                string tableBefore = ReadTable();
                GreyboxMapBuilder.EnsureFolder(ObstaclesFolder);

                foreach (ObstacleDef def in Defs)
                {
                    string path = $"{ObstaclesFolder}/{def.Name}.prefab";
                    if (File.Exists(Path.Combine(MapSourceCollector.ProjectRoot, path)))
                    {
                        Log.Info($"ObstaclePrefabBuilder: {path} already exists — skipped (delete it to regenerate).");
                        continue;
                    }
                    if (BuildObstaclePrefab(def, path)) created++;
                    else ok = false;
                }
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                foreach (string mapPath in FindMapPrefabPaths())
                {
                    if (!ReplaceGreyboxChildren(mapPath, ref replaced)) ok = false;
                }
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                // Step 4: the footprint is unchanged ⇒ MapTable.json must be byte-identical (M3 measurement still valid).
                bool exported = MapExporter.ExportAll();
                if (!exported) ok = false;
                else if (!CompareTable(tableBefore, ReadTable())) ok = false;
            }
            catch (Exception e)
            {
                ok = false;
                Log.Error($"ObstaclePrefabBuilder: failed — {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
            }

            Log.Info($"ObstaclePrefabBuilder: {created} obstacle prefab(s) created, {replaced} grey-box obstacle(s) replaced — {(ok ? "OK" : "FAILED")}.");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        // ── Step 1: obstacle prefab ──

        private static bool BuildObstaclePrefab(ObstacleDef def, string assetPath)
        {
            Material fadeMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                def.Pack == Pack.Forest ? ForestFadeMaterial : HexagonFadeMaterial);
            if (fadeMaterial == null)
            {
                Log.Error($"ObstaclePrefabBuilder: {def.Name}: dither material for {def.Pack} not found — skipped.");
                return false;
            }

            const float scale = MapShapeExtractor.SimToWorldScale;
            float fx = def.IsCircle ? 0f : def.SizeXSim * scale;
            float fz = def.IsCircle ? 0f : def.SizeYSim * scale;       // sim Y = world Z (like the grey-box Cube)
            float diameter = def.IsCircle ? 2f * def.RadiusSim * scale : 0f;

            var root = new GameObject(def.Name);
            try
            {
                var visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);

                if (!PlacePieces(def, visual.transform, def.IsCircle ? diameter : Mathf.Max(fx, fz), out string error))
                {
                    Log.Error($"ObstaclePrefabBuilder: {def.Name}: {error} — skipped.");
                    return false;
                }

                // P2: rotate Visual 90° about Y when the mesh's long XZ axis differs from the footprint's.
                Bounds g = Measure(root.transform, visual.transform);
                if (!def.IsCircle &&
                    Mathf.Abs(g.size.x - g.size.z) > AxisEpsilon * Mathf.Max(g.size.x, g.size.z) &&
                    Mathf.Abs(fx - fz) > AxisEpsilon * Mathf.Max(fx, fz) &&
                    (g.size.x >= g.size.z) != (fx >= fz))
                {
                    visual.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    g = Measure(root.transform, visual.transform);
                }
                if (g.size.x < AxisEpsilon || g.size.z < AxisEpsilon)
                {
                    Log.Error($"ObstaclePrefabBuilder: {def.Name}: the mesh has no XZ extent — skipped.");
                    return false;
                }

                // Uniform scale. P1: circle = long side of the bounds fits the diameter.
                float s = def.IsCircle
                    ? diameter / Mathf.Max(g.size.x, g.size.z)
                    : Mathf.Min(fx / g.size.x, fz / g.size.z);
                float coverX = def.IsCircle ? g.size.x * s / diameter : g.size.x * s / fx;
                float coverZ = def.IsCircle ? g.size.z * s / diameter : g.size.z * s / fz;
                float longCover = def.IsCircle ? Mathf.Max(coverX, coverZ) : Mathf.Min(coverX, coverZ);
                // Circle: judged on the long side only (§9.1 P1); box: both axes.
                if (longCover < CoverageWarnThreshold)
                {
                    Log.Warn($"ObstaclePrefabBuilder: {def.Name}: the picture covers only {longCover * 100f:0}% of the footprint " +
                             $"(x {coverX * 100f:0}%, z {coverZ * 100f:0}%) — the hero may look stopped by an invisible wall; adjust the child meshes.");
                }

                visual.transform.localScale = Vector3.one * s;
                visual.transform.localPosition = new Vector3(-g.center.x * s, -g.min.y * s, -g.center.z * s);
                float height = Mathf.Max(g.size.y * s, MinHeightMeters);

                root.AddComponent<MapObstacle>();
                FadeOnOcclude fade = root.AddComponent<FadeOnOcclude>();
                var so = new SerializedObject(fade);
                so.FindProperty("_fadeMaterial").objectReferenceValue = fadeMaterial;
                so.ApplyModifiedPropertiesWithoutUndo();

                if (def.IsCircle)
                {
                    var capsule = root.AddComponent<CapsuleCollider>();
                    capsule.direction = 1; // vertical
                    capsule.radius = def.RadiusSim * scale;
                    capsule.height = Mathf.Max(height, 2f * capsule.radius);
                    capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
                }
                else
                {
                    var box = root.AddComponent<BoxCollider>();
                    box.size = new Vector3(fx, height, fz);
                    box.center = new Vector3(0f, height * 0.5f, 0f);
                }

                PrefabUtility.SaveAsPrefabAsset(root, assetPath, out bool success);
                if (!success) Log.Error($"ObstaclePrefabBuilder: SaveAsPrefabAsset failed for {assetPath}");
                else Log.Info($"ObstaclePrefabBuilder: created {assetPath} (scale {s:0.###}, height {height:0.##} m)");
                return success;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // Instantiates the picture's meshes under Visual (identity rotation, scale 1). Tiling = n copies of piece 0 along
        // the mesh's long axis, n = round(footprint length / piece length) (§9.1 step 2).
        private static bool PlacePieces(ObstacleDef def, Transform visual, float footprintLength, out string error)
        {
            error = null;
            Transform first = Spawn(def.Pieces[0].Path, visual, out error);
            if (first == null) return false;
            Bounds fb = Measure(visual, first);

            if (def.Tile)
            {
                bool alongX = fb.size.x >= fb.size.z;
                float a = alongX ? fb.size.x : fb.size.z;
                if (a < AxisEpsilon) { error = "tile piece has no extent"; return false; }
                int n = Mathf.Max(1, Mathf.RoundToInt(footprintLength / a));
                for (int i = 0; i < n; i++)
                {
                    Transform t = i == 0 ? first : Spawn(def.Pieces[0].Path, visual, out error);
                    if (t == null) return false;
                    float target = (i - (n - 1) * 0.5f) * a;
                    t.localPosition = alongX
                        ? new Vector3(target - fb.center.x, 0f, -fb.center.z)
                        : new Vector3(-fb.center.x, 0f, target - fb.center.z);
                }
                return true;
            }

            for (int i = 0; i < def.Pieces.Length; i++)
            {
                Transform t = i == 0 ? first : Spawn(def.Pieces[i].Path, visual, out error);
                if (t == null) return false;
                Bounds b = i == 0 ? fb : Measure(visual, t);
                float tx = def.Pieces[i].Fx * fb.size.x;
                float tz = def.Pieces[i].Fz * fb.size.z;
                t.localPosition = new Vector3(tx - b.center.x, 0f, tz - b.center.z);
            }
            return true;
        }

        private static Transform Spawn(string modelPath, Transform parent, out string error)
        {
            error = null;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null)
            {
                error = $"model not found: {modelPath}";
                return null;
            }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            foreach (Collider c in instance.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c); // visual only
            instance.transform.localPosition = Vector3.zero;
            return instance.transform;
        }

        // Combined mesh bounds of everything under `target`, expressed in `space`'s local frame (no physics, no renderer.bounds).
        private static Bounds Measure(Transform space, Transform target)
        {
            bool has = false;
            var result = new Bounds();
            foreach (MeshFilter mf in target.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh != null) Encapsulate(space, mf.transform, mf.sharedMesh.bounds, ref result, ref has);
            }
            foreach (SkinnedMeshRenderer smr in target.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh != null) Encapsulate(space, smr.transform, smr.sharedMesh.bounds, ref result, ref has);
            }
            return result;
        }

        private static void Encapsulate(Transform space, Transform owner, Bounds local, ref Bounds result, ref bool has)
        {
            Vector3 c = local.center, e = local.extents;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    c.x + ((i & 1) == 0 ? -e.x : e.x),
                    c.y + ((i & 2) == 0 ? -e.y : e.y),
                    c.z + ((i & 4) == 0 ? -e.z : e.z));
                Vector3 p = space.InverseTransformPoint(owner.TransformPoint(corner));
                if (!has) { result = new Bounds(p, Vector3.zero); has = true; }
                else result.Encapsulate(p);
            }
        }

        // ── Step 3: grey box → nested obstacle prefab ──

        private static IEnumerable<string> FindMapPrefabPaths()
        {
            var paths = new List<string>();
            if (!AssetDatabase.IsValidFolder(MapSourceCollector.MapsFolder)) return paths;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { MapSourceCollector.MapsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith(ObstaclesFolder + "/", StringComparison.Ordinal)) continue;
                paths.Add(path);
            }
            paths.Sort(StringComparer.Ordinal);
            return paths;
        }

        private static bool ReplaceGreyboxChildren(string mapPath, ref int replaced)
        {
            GameObject root = null;
            try
            {
                root = PrefabUtility.LoadPrefabContents(mapPath);
                if (root.GetComponent<MapAuthoring>() == null) return true; // not a map prefab

                var work = new List<(Transform child, ObstacleDef def)>();
                bool matchOk = true;
                foreach (MapObstacle ob in root.GetComponentsInChildren<MapObstacle>(true))
                {
                    Transform child = ob.transform;
                    if (child.parent != root.transform) continue;
                    if (PrefabUtility.IsAnyPrefabInstanceRoot(child.gameObject)) continue; // already decorated
                    if (child.GetComponent<MeshFilter>() == null) continue;                 // not a grey-box primitive

                    if (TryMatch(child, out ObstacleDef def, out string error)) work.Add((child, def));
                    else
                    {
                        Log.Error($"ObstaclePrefabBuilder: {mapPath}: {error}");
                        matchOk = false;
                    }
                }

                if (!matchOk)
                {
                    Log.Error($"ObstaclePrefabBuilder: {mapPath} left unchanged (unmatched grey-box obstacle).");
                    return false;
                }
                if (work.Count == 0)
                {
                    Log.Info($"ObstaclePrefabBuilder: {mapPath} has no grey-box obstacles left — step 3 skipped.");
                    return true;
                }

                // Resolve all prefab assets first so a missing one changes nothing.
                var assets = new GameObject[work.Count];
                for (int i = 0; i < work.Count; i++)
                {
                    string prefabPath = $"{ObstaclesFolder}/{work[i].def.Name}.prefab";
                    assets[i] = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    if (assets[i] == null)
                    {
                        Log.Error($"ObstaclePrefabBuilder: {mapPath}: obstacle prefab {prefabPath} is missing — map left unchanged.");
                        return false;
                    }
                }

                for (int i = 0; i < work.Count; i++)
                {
                    Transform old = work[i].child;
                    string name = old.name;
                    Vector3 lp = old.localPosition;
                    Quaternion lr = old.localRotation;
                    int sibling = old.GetSiblingIndex();

                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(assets[i], root.transform);
                    instance.name = name;
                    // y = 0: the prefab stands on its own base (the grey box was centred at half its height).
                    instance.transform.SetLocalPositionAndRotation(new Vector3(lp.x, 0f, lp.z), lr);
                    instance.transform.localScale = Vector3.one;
                    instance.transform.SetSiblingIndex(sibling); // hierarchy order = exported shape order
                    Object.DestroyImmediate(old.gameObject);
                    replaced++;
                }

                PrefabUtility.SaveAsPrefabAsset(root, mapPath, out bool success);
                if (!success)
                {
                    Log.Error($"ObstaclePrefabBuilder: SaveAsPrefabAsset failed for {mapPath}");
                    return false;
                }
                Log.Info($"ObstaclePrefabBuilder: {mapPath}: {work.Count} grey-box obstacle(s) replaced.");
                return true;
            }
            finally
            {
                if (root != null) PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // Name → prefab, then verify the grey box really has that prefab's footprint (fail loudly on any mismatch).
        private static bool TryMatch(Transform child, out ObstacleDef def, out string error)
        {
            def = null;
            error = null;
            string baseName = child.name.EndsWith("_R", StringComparison.Ordinal) ? child.name.Substring(0, child.name.Length - 2) : child.name;
            if (!GreyboxToPrefab.TryGetValue(baseName, out string prefabName))
            {
                error = $"grey-box obstacle '{child.name}' has no obstacle prefab mapping.";
                return false;
            }
            foreach (ObstacleDef d in Defs)
            {
                if (d.Name == prefabName) def = d;
            }
            if (def == null)
            {
                error = $"mapping '{child.name}' → '{prefabName}' has no definition.";
                return false;
            }

            const float scale = MapShapeExtractor.SimToWorldScale;
            Vector3 sc = child.localScale;
            bool match;
            if (def.IsCircle)
            {
                float d = 2f * def.RadiusSim * scale;
                var cap = child.GetComponent<CapsuleCollider>();
                match = cap != null && cap.direction == 1 && Approx(sc.x, d) && Approx(sc.z, d);
            }
            else
            {
                match = child.GetComponent<BoxCollider>() != null &&
                        Approx(sc.x, def.SizeXSim * scale) && Approx(sc.z, def.SizeYSim * scale);
            }
            if (!match)
            {
                error = $"grey-box obstacle '{child.name}' footprint (scale {sc.x:0.###} × {sc.z:0.###}) does not match {prefabName}.";
                def = null;
                return false;
            }
            return true;
        }

        private static bool Approx(float a, float b) => Mathf.Abs(a - b) <= 1e-4f;

        // ── Step 4: MapTable.json before / after ──

        private static string ReadTable()
        {
            string path = MapExporter.AbsoluteTablePath();
            return File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n") : null;
        }

        // true = unchanged. Otherwise Log.Error with the changed rows.
        private static bool CompareTable(string before, string after)
        {
            if (string.Equals(before, after, StringComparison.Ordinal))
            {
                Log.Info("ObstaclePrefabBuilder: MapTable.json is identical to the pre-run file — the M3 measurement still holds.");
                return true;
            }

            var sb = new StringBuilder("ObstaclePrefabBuilder: MapTable.json CHANGED by the decoration (footprints must stay identical).");
            try
            {
                Dictionary<string, string> b = RowsById(before), a = RowsById(after);
                foreach (KeyValuePair<string, string> pair in a)
                {
                    if (!b.TryGetValue(pair.Key, out string old)) sb.Append($"\n  row '{pair.Key}': added");
                    else if (old != pair.Value) sb.Append($"\n  row '{pair.Key}': changed\n    before: {old.Replace("\n", " ")}\n    after:  {pair.Value.Replace("\n", " ")}");
                }
                foreach (string id in b.Keys)
                {
                    if (!a.ContainsKey(id)) sb.Append($"\n  row '{id}': removed");
                }
            }
            catch (Exception e)
            {
                sb.Append($"\n  (row diff unavailable: {e.Message})");
            }
            Log.Error(sb.ToString());
            return false;
        }

        private static Dictionary<string, string> RowsById(string json)
        {
            var result = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(json)) return result;
            MapTable table = JsonUtility.FromJson<MapTable>(json);
            if (table?.rows == null) return result;
            foreach (MapData row in table.rows) result[row.MapId ?? ""] = JsonUtility.ToJson(row, true);
            return result;
        }
    }
}
