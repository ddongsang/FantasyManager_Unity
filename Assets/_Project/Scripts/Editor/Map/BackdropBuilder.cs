using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Match;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// Backdrop DRAFT generator (map-terrain §9.3, ✅Q15). Menu <c>FantasyManager/Map/Build Backdrops</c> /
    /// batch <c>-executeMethod FantasyManager.Editor.Map.BackdropBuilder.BuildAll</c> writes two prefabs from the
    /// KayKit Hexagon + Forest assets:
    /// - <c>Art/Maps/StageBackdrop.prefab</c> — the Lobby formation stage (root placed at the FormationStage; local
    ///   origin = arena centre). <c>hex_grass</c> floor over the arena and around it, buildings / trees behind (+Z),
    ///   trees / hills on the sides, only low bushes on the camera side (−Z). Root has <see cref="MapLighting"/> with
    ///   <c>_applyOnStart</c> ON and a child <c>Sun</c> directional light wired as <c>_mainLight</c> (the Lobby has none).
    /// - <c>Art/Maps/VillageBackdrop.prefab</c> — a village vista (camera at (0, 2, −8) looking +Z, low; centre floor left
    ///   empty). NOT placed in the Lobby (its main view is covered by the 2D UI background) — exported for another
    ///   project via <see cref="ExportStandalonePackage"/>. No MapLighting.
    /// Existing prefabs are OVERWRITTEN (draft tool — do not re-run after hand-tuning). The scene is never touched.
    /// Display only; the seeded System.Random is editor-only scatter, unrelated to the sim.
    /// </summary>
    public static class BackdropBuilder
    {
        public const string VillagePrefabPath = MapSourceCollector.MapsFolder + "/VillageBackdrop.prefab";
        public const string StagePrefabPath = MapSourceCollector.MapsFolder + "/StageBackdrop.prefab";

        private const string Hex = "Assets/_Project/Art/Environment/KayKit/Hexagon/";
        private const string Forest = "Assets/_Project/Art/Environment/KayKit/Forest/";
        private const string GrassTile = Hex + "Tiles/hex_grass.fbx";

        // TODO(provisional, §9.3): building scale vs hero height (~1.6 m) — Hexagon buildings are hex-tile sized.
        private const float BuildingScale = 1.8f;
        private const int ScatterSeed = 20261204;

        // (asset, local x, local z, yaw°, scale). Yaw 180 = the model's +Z front turned toward the camera (−Z) — TODO verify.
        private readonly struct Item
        {
            public readonly string Path;
            public readonly float X, Z, Yaw, Scale;
            public Item(string path, float x, float z, float yaw, float scale) { Path = path; X = x; Z = z; Yaw = yaw; Scale = scale; }
        }

        private readonly struct Rect2
        {
            public readonly float MinX, MaxX, MinZ, MaxZ;
            public Rect2(float minX, float maxX, float minZ, float maxZ) { MinX = minX; MaxX = maxX; MinZ = minZ; MaxZ = maxZ; }
            public bool Contains(float x, float z) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;
        }

        private static Item B(string name, float x, float z, float yaw, float scaleMul = 1f) =>
            new Item(Hex + "Buildings/" + name + ".fbx", x, z, yaw, BuildingScale * scaleMul);
        private static Item P(string name, float x, float z, float yaw, float scale = 1.6f) =>
            new Item(Hex + "Props/" + name + ".fbx", x, z, yaw, scale);
        private static Item N(string name, float x, float z, float yaw, float scale) =>
            new Item(Hex + "Nature/" + name + ".fbx", x, z, yaw, scale);
        private static Item F(string name, float x, float z, float yaw, float scale) =>
            new Item(Forest + name + ".fbx", x, z, yaw, scale);

        // ---- Village vista (origin, low camera at (0, 2, −8) looking +Z). Keep x ±6 / z −8..12 clear (heroes + line of sight). TODO(provisional): all values.
        private static readonly Item[] VillageItems =
        {
            // village row behind the heroes
            B("building_market_blue", 0f, 18.5f, 180f),
            B("building_tavern_blue", -5f, 19f, 185f),
            B("building_home_A_blue", -9.5f, 18f, 165f),
            B("building_church_blue", -14.5f, 21f, 200f),
            B("building_blacksmith_blue", 5f, 19f, 175f),
            B("building_home_B_blue", 9.5f, 18f, 195f),
            B("building_windmill_blue", 15f, 22f, 160f),
            B("building_well_blue", 2.5f, 15.5f, 180f, 0.8f),
            B("building_castle_blue", 0f, 30f, 180f, 1.5f),
            // sides
            B("building_tower_A_blue", -12.5f, 11f, 150f),
            B("building_lumbermill_blue", 12.5f, 12f, 210f),
            B("building_archeryrange_blue", -13.5f, 3.5f, 120f),
            B("building_barracks_blue", 13.5f, 4.5f, 240f),
            // far hills
            N("hills_A_trees", -18f, 34f, 0f, 3f),
            N("hills_B_trees", 0f, 42f, 0f, 3.5f),
            N("hills_C_trees", 18f, 35f, 0f, 3f),
            N("hill_single_A", -26f, 26f, 30f, 3f),
            N("hill_single_B", 26f, 27f, -20f, 3f),
            // trees (Forest pack, native ≈5 m)
            F("Tree_1_A_Color1", -8f, 13.5f, 0f, 0.8f),
            F("Tree_2_A_Color1", 8f, 14.5f, 40f, 0.8f),
            F("Tree_1_B_Color1", -17f, 9f, 80f, 0.9f),
            F("Tree_2_B_Color1", 17f, 10f, 120f, 0.9f),
            F("Tree_3_A_Color1", -11f, 25f, 10f, 1f),
            F("Tree_4_A_Color1", 11f, 25.5f, 200f, 1f),
            F("Tree_1_C_Color1", -21f, 15f, 60f, 1f),
            F("Tree_2_C_Color1", 21f, 16f, 300f, 1f),
            // props near the sides
            P("barrel", -8f, 1f, 0f),
            P("crate_A_big", -9f, 2.6f, 15f),
            P("sack", -7.4f, 3.3f, 40f),
            P("tent", -10.5f, -1.5f, 60f),
            P("wheelbarrow", 8.5f, 1.5f, -30f),
            P("crate_long_A", 9.6f, 3f, 80f),
            P("weaponrack", 10f, -0.8f, -60f),
            P("flag_blue", 7.6f, 5.2f, 0f),
        };

        // Hand-laid lobby floor (Floor0..4, x ±12 / z −7..~15) + 1 tile — the ring tiles stay outside it.
        private static readonly Rect2 VillageFloorKeepOut = new Rect2(-13f, 13f, -8f, 16f);
        private static readonly Rect2 VillageTileArea = new Rect2(-32f, 32f, -10f, 46f);

        // ---- Formation stage (local origin = arena centre, arena x ±11 / z ±7; camera on −Z at 50°). TODO(provisional).
        private static readonly Item[] StageItems =
        {
            // behind (+Z) — just past the arena's far edge (z 7) so the roofs show under the top bar (Play Mode 2026-12-04)
            B("building_home_A_blue", -8f, 9f, 180f, 0.78f),
            B("building_tavern_blue", -3f, 9.5f, 175f, 0.78f),
            B("building_blacksmith_blue", 3f, 9f, 185f, 0.78f),
            B("building_home_B_blue", 8f, 9.5f, 180f, 0.78f),
            B("building_church_blue", -13.5f, 10f, 200f, 0.78f),
            B("building_windmill_blue", 13.5f, 10f, 160f, 0.78f),
            F("Tree_1_A_Color1", -5.5f, 8.6f, 30f, 0.5f),
            F("Tree_2_A_Color1", 0f, 8.5f, 90f, 0.5f),
            F("Tree_1_B_Color1", 5.5f, 8.7f, 150f, 0.5f),
            F("Tree_3_A_Color1", -16.5f, 9f, 0f, 0.6f),
            F("Tree_4_A_Color1", 16.5f, 9.5f, 200f, 0.6f),
            // sides (±X) — small and pushed out so canopies / shadows stay off the arena (Play Mode 2026-12-04)
            F("Tree_2_B_Color1", -15.5f, -4f, 60f, 0.5f),
            F("Tree_1_C_Color1", -15.5f, 3f, 120f, 0.5f),
            F("Tree_2_C_Color1", 15.5f, -3f, 240f, 0.5f),
            F("Tree_3_B_Color1", 15.5f, 4f, 300f, 0.5f),
            N("hills_A_trees", -19.5f, 0f, 90f, 2.2f),
            N("hills_B_trees", 19.5f, 0f, 270f, 2.2f),
            P("barrel", -13f, 0f, 0f),
            P("crate_A_big", 13f, 0.5f, 20f),
            // camera side (−Z): low only
            F("Bush_1_A_Color1", -8f, -9f, 0f, 1f),
            F("Bush_2_A_Color1", -2f, -9.5f, 70f, 1f),
            F("Bush_1_B_Color1", 4f, -9f, 140f, 1f),
            F("Bush_2_B_Color1", 9f, -9.8f, 210f, 1f),
            F("Grass_1_A_Color1", -12.5f, -8.5f, 0f, 1f),
            F("Grass_2_A_Color1", 12.5f, -8.5f, 90f, 1f),
        };

        // Stage floor covers the arena too (replaces the hand-laid Floor0..4 under FormationStage/Ground) — no keep-out.
        private static readonly Rect2 NoKeepOut = new Rect2(1f, -1f, 1f, -1f); // empty (min > max)
        private static readonly Rect2 StageTileArea = new Rect2(-26f, 26f, -14f, 22f);

        [MenuItem("FantasyManager/Map/Build Backdrops")]
        public static void BuildAll()
        {
            bool ok = true;
            try
            {
                GreyboxMapBuilder.EnsureFolder(MapSourceCollector.MapsFolder);
                ok &= Build("VillageBackdrop", VillagePrefabPath, VillageItems, VillageTileArea, VillageFloorKeepOut, addLighting: false);
                ok &= Build("StageBackdrop", StagePrefabPath, StageItems, StageTileArea, NoKeepOut, addLighting: true);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
            catch (Exception e)
            {
                ok = false;
                Log.Error($"BackdropBuilder: failed — {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
            }

            Log.Info($"BackdropBuilder: {(ok ? "OK" : "FAILED")} — put StageBackdrop under FormationStage/StageVisuals at local 0, move ZoneIndicator there and delete Ground. VillageBackdrop is for the export package only.");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        // Standalone package for ANOTHER project: a copy of VillageBackdrop without MapLighting (project script) under
        // Assets/VillageBackdrop/, exported with its asset dependencies (FBX, atlases, materials) but no scripts. The temp
        // copy is deleted afterwards. Output: Logs/cli/VillageBackdrop.unitypackage (git-ignored).
        private const string PackageTempFolder = "Assets/VillageBackdrop";
        private const string PackageOutput = "Logs/cli/VillageBackdrop.unitypackage";

        [MenuItem("FantasyManager/Map/Export Village Backdrop Package")]
        public static void ExportStandalonePackage()
        {
            bool ok = false;
            string tempPrefab = PackageTempFolder + "/VillageBackdrop.prefab";
            try
            {
                GameObject contents = PrefabUtility.LoadPrefabContents(VillagePrefabPath);
                try
                {
                    foreach (MapLighting l in contents.GetComponentsInChildren<MapLighting>(true)) Object.DestroyImmediate(l);
                    if (!AssetDatabase.IsValidFolder(PackageTempFolder)) AssetDatabase.CreateFolder("Assets", "VillageBackdrop");
                    PrefabUtility.SaveAsPrefabAsset(contents, tempPrefab, out bool saved);
                    if (!saved) throw new InvalidOperationException("could not save the temp copy " + tempPrefab);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }

                var paths = new List<string>();
                foreach (string dep in AssetDatabase.GetDependencies(tempPrefab, true))
                {
                    if (dep.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || dep.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase))
                    {
                        Log.Warn($"BackdropBuilder: package skips script dependency {dep}");
                        continue;
                    }
                    paths.Add(dep);
                }
                System.IO.Directory.CreateDirectory("Logs/cli");
                AssetDatabase.ExportPackage(paths.ToArray(), PackageOutput, ExportPackageOptions.Default);
                Log.Info($"BackdropBuilder: exported {paths.Count} asset(s) → {PackageOutput}\n  " + string.Join("\n  ", paths));
                ok = true;
            }
            catch (Exception e)
            {
                Log.Error($"BackdropBuilder: package export failed — {e.GetType().Name}: {e.Message}");
            }
            finally
            {
                if (AssetDatabase.IsValidFolder(PackageTempFolder)) AssetDatabase.DeleteAsset(PackageTempFolder);
            }
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool Build(string rootName, string assetPath, Item[] items, Rect2 tileArea, Rect2 keepOut, bool addLighting)
        {
            var root = new GameObject(rootName);
            try
            {
                if (addLighting)
                {
                    // The Lobby scene has no directional light (§9.3 ✅Q16): the prefab carries its own Sun, wired to MapLighting
                    // (which sets its colour / intensity / rotation on Start).
                    var sunGo = new GameObject("Sun");
                    sunGo.transform.SetParent(root.transform, false);
                    sunGo.transform.localRotation = Quaternion.Euler(50f, -30f, 0f);
                    var sun = sunGo.AddComponent<Light>();
                    sun.type = LightType.Directional;
                    sun.shadows = LightShadows.Soft;

                    var lighting = root.AddComponent<MapLighting>();
                    var so = new SerializedObject(lighting);
                    so.FindProperty("_applyOnStart").boolValue = true;
                    so.FindProperty("_mainLight").objectReferenceValue = sun;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                float groundY = LayTiles(root.transform, tileArea, keepOut, out int tiles, out bool tilesOk);
                bool ok = tilesOk;

                Transform decor = new GameObject("Decor").transform;
                decor.SetParent(root.transform, false);
                var rng = new System.Random(ScatterSeed);
                int placed = 0;
                foreach (Item item in items)
                {
                    // small seeded jitter so rows do not look gridded (editor-only scatter)
                    float jx = (float)(rng.NextDouble() - 0.5) * 0.6f;
                    float jz = (float)(rng.NextDouble() - 0.5) * 0.6f;
                    float jyaw = (float)(rng.NextDouble() - 0.5) * 10f;
                    Transform t = Spawn(item.Path, decor);
                    if (t == null) { ok = false; continue; }
                    t.localPosition = new Vector3(item.X + jx, groundY, item.Z + jz);
                    t.localRotation = Quaternion.Euler(0f, item.Yaw + jyaw, 0f);
                    t.localScale = Vector3.one * item.Scale;
                    placed++;
                }

                PrefabUtility.SaveAsPrefabAsset(root, assetPath, out bool saved);
                if (!saved) { Log.Error($"BackdropBuilder: SaveAsPrefabAsset failed for {assetPath}"); return false; }
                Log.Info($"BackdropBuilder: wrote {assetPath} ({placed} decor, {tiles} grass tiles, ground y {groundY:0.###}).");
                return ok;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // hex_grass ring over tileArea minus keepOut, on a grid anchored at the local origin (matches the hand-laid lobby
        // floor: tile width 2, odd rows offset half a tile). Returns the tile top height (where decor stands).
        private static float LayTiles(Transform parent, Rect2 area, Rect2 keepOut, out int count, out bool ok)
        {
            count = 0;
            ok = true;
            Transform tiles = new GameObject("GroundTiles").transform;
            tiles.SetParent(parent, false);

            Transform probe = Spawn(GrassTile, tiles);
            if (probe == null) { ok = false; return 0f; }
            Bounds b = MeasureLocal(probe);
            Object.DestroyImmediate(probe.gameObject);
            float w = b.size.x, d = b.size.z;
            if (w < 0.01f || d < 0.01f) { Log.Error("BackdropBuilder: hex_grass has no measurable size."); ok = false; return 0f; }

            // Pointy-top (d > w): rows step 0.75·d, odd rows shift w/2. Flat-top (w ≥ d): columns step 0.75·w, odd columns shift d/2.
            bool pointy = d > w;
            float stepX = pointy ? w : 0.75f * w;
            float stepZ = pointy ? 0.75f * d : d;
            int iMin = Mathf.FloorToInt(area.MinX / stepX) - 1, iMax = Mathf.CeilToInt(area.MaxX / stepX) + 1;
            int jMin = Mathf.FloorToInt(area.MinZ / stepZ) - 1, jMax = Mathf.CeilToInt(area.MaxZ / stepZ) + 1;
            for (int j = jMin; j <= jMax; j++)
            {
                for (int i = iMin; i <= iMax; i++)
                {
                    float x = i * stepX, z = j * stepZ;
                    if (pointy && (j & 1) != 0) x += 0.5f * w;
                    if (!pointy && (i & 1) != 0) z += 0.5f * d;
                    if (!area.Contains(x, z) || keepOut.Contains(x, z)) continue;
                    Transform t = Spawn(GrassTile, tiles);
                    if (t == null) { ok = false; return 0f; }
                    t.localPosition = new Vector3(x, 0f, z);
                    count++;
                }
            }
            return b.max.y;
        }

        private static Transform Spawn(string assetPath, Transform parent)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (model == null)
            {
                Log.Error($"BackdropBuilder: model not found: {assetPath}");
                return null;
            }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            foreach (Collider c in instance.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            return instance.transform;
        }

        // Combined mesh bounds of an unrotated, unscaled instance, in its own local frame.
        private static Bounds MeasureLocal(Transform t)
        {
            bool has = false;
            var result = new Bounds();
            foreach (MeshFilter mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 m = t.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Vector3 c = mb.center, e = mb.extents;
                for (int k = 0; k < 8; k++)
                {
                    var corner = new Vector3(c.x + ((k & 1) == 0 ? -e.x : e.x), c.y + ((k & 2) == 0 ? -e.y : e.y), c.z + ((k & 4) == 0 ? -e.z : e.z));
                    Vector3 p = m.MultiplyPoint3x4(corner);
                    if (!has) { result = new Bounds(p, Vector3.zero); has = true; }
                    else result.Encapsulate(p);
                }
            }
            return result;
        }
    }
}
