using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Editor.Map;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// map-terrain §11 (M2): collider → footprint extraction (§5.1), the export-time mirror snap + CCW / fixed start
    /// vertex normalization (§5.2 ✅G5), and the prefab → JSON → SimMap round trip (<c>MapExport_RoundTrip</c>).
    /// Temp GameObjects are destroyed in TearDown.
    /// </summary>
    public class MapExportTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created)
            {
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
            _created.Clear();
        }

        private GameObject Root(string id)
        {
            GameObject r = MapToolTestSupport.NewMapRoot(id);
            _created.Add(r);
            return r;
        }

        private static float Dist(float x0, float y0, float x1, float y1) =>
            (float)Math.Sqrt((x0 - x1) * (x0 - x1) + (y0 - y1) * (y0 - y1));

        // ── Extraction (§5.1) ──────────────────────────────────────────────

        [Test]
        public void Extract_VerticalCapsule_IsCircle()
        {
            GameObject root = Root("T");
            GameObject rock = MapToolTestSupport.AddCylinder(root, "Rock", new Vector3(-4.5f, 0.5f, 3.8f), 1.4f);

            var errors = new List<string>();
            var warnings = new List<string>();
            bool ok = MapShapeExtractor.TryExtract(rock.GetComponent<MapObstacle>(), 0.01f, "rock", out MapObstacleData d, errors, warnings);

            Assert.IsTrue(ok, string.Join(";", errors));
            Assert.AreEqual(MapObstacleData.ShapeCircle, d.Shape);
            Assert.AreEqual(-450f, d.CX, 0.01f);
            Assert.AreEqual(380f, d.CY, 0.01f);
            Assert.AreEqual(70f, d.Radius, 0.01f);
            Assert.AreEqual(0, d.Points.Count);
            Assert.AreEqual(0, warnings.Count);
        }

        [Test]
        public void Extract_Sphere_RadiusUsesLargerOfXZScale()
        {
            GameObject root = Root("T");
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = new Vector3(1f, 0f, -2f);
            go.transform.localScale = new Vector3(2f, 5f, 4f);   // radius 0.5 × max(2, 4) = 2 world = 200 sim
            go.AddComponent<MapObstacle>();

            var errors = new List<string>();
            Assert.IsTrue(MapShapeExtractor.TryExtract(go.GetComponent<MapObstacle>(), 0.01f, "s", out MapObstacleData d, errors, new List<string>()));
            Assert.AreEqual(100f, d.CX, 0.01f);
            Assert.AreEqual(-200f, d.CY, 0.01f);
            Assert.AreEqual(200f, d.Radius, 0.01f);
        }

        [Test]
        public void Extract_YawedBox_IsFourCornerPolygon()
        {
            GameObject root = Root("T");
            GameObject log = MapToolTestSupport.AddCube(root, "Log", new Vector3(-6.5f, 0.3f, -2.5f), new Vector3(1.6f, 0.6f, 0.8f), 30f);

            var errors = new List<string>();
            var warnings = new List<string>();
            Assert.IsTrue(MapShapeExtractor.TryExtract(log.GetComponent<MapObstacle>(), 0.01f, "log", out MapObstacleData d, errors, warnings));
            Assert.AreEqual(0, warnings.Count, "pure Y rotation → no warning");
            Assert.AreEqual(MapObstacleData.ShapePolygon, d.Shape);
            Assert.AreEqual(8, d.Points.Count);

            // Unity yaw θ: box X axis → (cosθ, −sinθ) in (x, sim y), box Z axis → (sinθ, cosθ).
            float c = (float)Math.Cos(30.0 * Math.PI / 180.0), s = (float)Math.Sin(30.0 * Math.PI / 180.0);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float ex = -650f + sx * 80f * c + sz * 40f * s;
                    float ey = -250f + sx * 80f * -s + sz * 40f * c;
                    bool found = false;
                    for (int k = 0; k < 4; k++)
                        found |= Dist(ex, ey, d.Points[2 * k], d.Points[2 * k + 1]) < 0.05f;
                    Assert.IsTrue(found, $"corner ({ex:0.###}, {ey:0.###}) missing in {string.Join(",", d.Points)}");
                }
            }
        }

        [Test]
        public void Extract_BoxTiltedOffYAxis_WarnsAndStillExports()
        {
            GameObject root = Root("T");
            GameObject box = MapToolTestSupport.AddCube(root, "Tilted", Vector3.zero, Vector3.one, 20f);
            box.transform.localRotation = Quaternion.Euler(10f, 20f, 0f);

            var errors = new List<string>();
            var warnings = new List<string>();
            Assert.IsTrue(MapShapeExtractor.TryExtract(box.GetComponent<MapObstacle>(), 0.01f, "t", out MapObstacleData d, errors, warnings));
            Assert.AreEqual(0, errors.Count);
            Assert.AreEqual(1, warnings.Count, "non-Y rotation = Warn (§5.1)");
            Assert.AreEqual(8, d.Points.Count);
        }

        [Test]
        public void Extract_LyingCapsule_IsError()
        {
            GameObject root = Root("T");
            GameObject go = MapToolTestSupport.AddCylinder(root, "Lying", Vector3.zero, 1f);
            go.GetComponent<CapsuleCollider>().direction = 0; // X axis → lying (✅G5)

            var errors = new List<string>();
            Assert.IsFalse(MapShapeExtractor.TryExtract(go.GetComponent<MapObstacle>(), 0.01f, "lying", out MapObstacleData d, errors, new List<string>()));
            Assert.IsNull(d);
            Assert.AreEqual(1, errors.Count);
            StringAssert.Contains("lies on its side", errors[0]);
        }

        [Test]
        public void Extract_NoCollider_UnsupportedCollider_AndTwoColliders_AreErrors()
        {
            GameObject root = Root("T");

            var none = new GameObject("None");
            none.transform.SetParent(root.transform, false);
            none.AddComponent<MapObstacle>();
            var errors = new List<string>();
            Assert.IsFalse(MapShapeExtractor.TryExtract(none.GetComponent<MapObstacle>(), 0.01f, "none", out _, errors, new List<string>()));
            StringAssert.Contains("no collider", errors[0]);

            GameObject mesh = MapToolTestSupport.AddCube(root, "Mesh", Vector3.zero, Vector3.one, 0f);
            UnityEngine.Object.DestroyImmediate(mesh.GetComponent<BoxCollider>());
            mesh.AddComponent<MeshCollider>();
            errors.Clear();
            Assert.IsFalse(MapShapeExtractor.TryExtract(mesh.GetComponent<MapObstacle>(), 0.01f, "mesh", out _, errors, new List<string>()));
            StringAssert.Contains("unsupported collider", errors[0]);

            GameObject two = MapToolTestSupport.AddCube(root, "Two", Vector3.zero, Vector3.one, 0f);
            two.AddComponent<SphereCollider>();
            errors.Clear();
            Assert.IsFalse(MapShapeExtractor.TryExtract(two.GetComponent<MapObstacle>(), 0.01f, "two", out _, errors, new List<string>()));
            StringAssert.Contains("colliders", errors[0]);
        }

        [Test]
        public void Extract_IgnoresDisabledColliders_AndNestedObstacleColliders()
        {
            // ✅R2: a disabled extra collider and a nested child MapObstacle's collider do not count.
            GameObject root = Root("T");
            GameObject outer = MapToolTestSupport.AddCube(root, "Outer", Vector3.zero, Vector3.one, 0f);
            outer.AddComponent<SphereCollider>().enabled = false;
            MapToolTestSupport.AddCube(outer, "Inner", new Vector3(3f, 0f, 0f), Vector3.one, 0f);

            var errors = new List<string>();
            Assert.IsTrue(MapShapeExtractor.TryExtract(outer.GetComponent<MapObstacle>(), 0.01f, "outer", out MapObstacleData d, errors, new List<string>()),
                string.Join(" | ", errors));
            Assert.AreEqual("Polygon", d.Shape);
        }

        [Test]
        public void ReadMapRoot_SkipsInactiveObstacles_AndKeepsHierarchyOrder()
        {
            GameObject root = Root("T");
            MapToolTestSupport.AddCylinder(root, "A", new Vector3(-1f, 0f, 0f), 1f);
            GameObject off = MapToolTestSupport.AddCylinder(root, "Off", new Vector3(-2f, 0f, 0f), 1f);
            off.SetActive(false);
            MapToolTestSupport.AddCylinder(root, "B", new Vector3(-3f, 0f, 0f), 1f);

            MapPrefabInfo info = MapSourceCollector.ReadMapRoot(root, "p");
            Assert.AreEqual(0, info.ExtractErrors.Count);
            Assert.AreEqual(2, info.Obstacles.Count);
            // No mirror partners → left as extracted, in hierarchy order.
            Assert.AreEqual(-100f, info.Obstacles[0].CX, 0.01f);
            Assert.AreEqual(-300f, info.Obstacles[1].CX, 0.01f);
        }

        [Test]
        public void ReadMapRoot_NoMapAuthoring_ReturnsNull()
        {
            var go = new GameObject("ObstaclePrefab");
            _created.Add(go);
            Assert.IsNull(MapSourceCollector.ReadMapRoot(go, "p"));
        }

        // ── Mirror snap + normalization (§5.2 ✅G5) ─────────────────────────

        [Test]
        public void Snap_Pair_RightBecomesExactXFlipOfLeft()
        {
            var list = new List<MapObstacleData>
            {
                MapToolTestSupport.Circle(-450.4f, 380f, 70f),
                MapToolTestSupport.Circle(449.8f, 380.5f, 70.4f),
            };
            MapMirrorSnap.Apply(list);

            Assert.AreEqual(-450.4f, list[0].CX, "left (smaller centre X) is the source and is not changed");
            Assert.AreEqual(380f, list[0].CY);
            Assert.AreEqual(70f, list[0].Radius);
            Assert.AreEqual(-list[0].CX, list[1].CX);
            Assert.AreEqual(list[0].CY, list[1].CY);
            Assert.AreEqual(list[0].Radius, list[1].Radius);
        }

        [Test]
        public void Snap_Pair_LeftSourceChosenByCentreXNotListOrder()
        {
            var list = new List<MapObstacleData>
            {
                MapToolTestSupport.Circle(449.8f, 380.5f, 70.4f),   // right one first in the list
                MapToolTestSupport.Circle(-450.4f, 380f, 70f),
            };
            MapMirrorSnap.Apply(list);

            Assert.AreEqual(-450.4f, list[1].CX);
            Assert.AreEqual(450.4f, list[0].CX);
            Assert.AreEqual(380f, list[0].CY);
            Assert.AreEqual(70f, list[0].Radius);
        }

        [Test]
        public void Snap_PolygonPair_RightIsExactMirror_CcwWithFixedStartVertex()
        {
            // Left box given clockwise from its top-right; right box slightly off and in another start order.
            var list = new List<MapObstacleData>
            {
                MapToolTestSupport.Poly(-400f, 100f, -300f, 100f, -300f, 0f, -400f, 0f),                // CW
                MapToolTestSupport.Poly(400.5f, 0.4f, 300.3f, 0.2f, 300.2f, 100.1f, 400.2f, 99.8f),     // roughly mirrored
            };
            MapMirrorSnap.Apply(list);

            AssertPolygonNormalized(list[0]);
            AssertPolygonNormalized(list[1]);
            // Left: start = smallest y, then smallest x → (−400, 0), then CCW.
            CollectionAssert.AreEqual(new[] { -400f, 0f, -300f, 0f, -300f, 100f, -400f, 100f }, list[0].Points);
            // Right = exact X flip of the left: (400,0)... as a CCW set starting at (300, 0).
            CollectionAssert.AreEqual(new[] { 300f, 0f, 400f, 0f, 400f, 100f, 300f, 100f }, list[1].Points);
            Assert.IsTrue(MapShape.TryCreatePolygon(list[1].Points.ToArray(), out MapShape right, out _));
            Assert.IsTrue(MapShape.TryCreatePolygon(list[0].Points.ToArray(), out MapShape left, out _));
            Assert.IsTrue(MapShape.IsMirrorPair(left, right, 0f), "exact mirror (tolerance 0)");
        }

        [Test]
        public void Snap_SelfPair_CircleOnAxis_BecomesCx0()
        {
            var list = new List<MapObstacleData> { MapToolTestSupport.Circle(0.4f, 130f, 110f) };
            MapMirrorSnap.Apply(list);
            Assert.AreEqual(0f, list[0].CX);
            Assert.IsFalse(float.IsNegative(list[0].CX), "no negative zero");
            Assert.AreEqual(130f, list[0].CY);
        }

        [Test]
        public void Snap_SelfPair_Polygon_BecomesExactlySymmetric()
        {
            // A wall straddling X = 0, off by a fraction of a unit.
            var list = new List<MapObstacleData>
            {
                MapToolTestSupport.Poly(-30.3f, 150f, 29.8f, 150.4f, 30.2f, 549.7f, -29.7f, 550f),
            };
            MapMirrorSnap.Apply(list);

            Assert.IsTrue(MapShape.TryCreatePolygon(list[0].Points.ToArray(), out MapShape s, out string err), err);
            Assert.IsTrue(MapShape.IsMirrorPair(s, s, 0f), "exactly self-symmetric (tolerance 0)");
            AssertPolygonNormalized(list[0]);
        }

        [Test]
        public void Snap_Unpaired_StaysAsIs_ButIsStillNormalized()
        {
            var list = new List<MapObstacleData>
            {
                MapToolTestSupport.Poly(50f, 100f, 50f, 0f, 0f, 0f, 0f, 100f),   // CW, no partner
            };
            MapMirrorSnap.Apply(list);
            CollectionAssert.AreEqual(new[] { 0f, 0f, 50f, 0f, 50f, 100f, 0f, 100f }, list[0].Points);
        }

        [Test]
        public void Snap_IsIdempotent()
        {
            List<MapObstacleData> Make() => new List<MapObstacleData>
            {
                MapToolTestSupport.Circle(-450.4f, 380f, 70f),
                MapToolTestSupport.Circle(449.8f, 380.5f, 70.4f),
                MapToolTestSupport.Poly(-30.3f, 150f, 29.8f, 150.4f, 30.2f, 549.7f, -29.7f, 550f),
            };
            List<MapObstacleData> once = Make();
            MapMirrorSnap.Apply(once);
            string a = JsonUtility.ToJson(new MapTable { rows = new List<MapData> { new MapData { MapId = "x", Obstacles = once } } });
            MapMirrorSnap.Apply(once);
            string b = JsonUtility.ToJson(new MapTable { rows = new List<MapData> { new MapData { MapId = "x", Obstacles = once } } });
            Assert.AreEqual(a, b);
        }

        private static void AssertPolygonNormalized(MapObstacleData o)
        {
            int n = o.Points.Count / 2;
            double area2 = 0;
            int start = 0;
            for (int k = 0; k < n; k++)
            {
                int k1 = (k + 1) % n;
                area2 += (double)o.Points[2 * k] * o.Points[2 * k1 + 1] - (double)o.Points[2 * k1] * o.Points[2 * k + 1];
                float y = o.Points[2 * k + 1], x = o.Points[2 * k];
                float sy = o.Points[2 * start + 1], sx = o.Points[2 * start];
                if (y < sy || (y == sy && x < sx)) start = k;
            }
            Assert.Greater(area2, 0.0, "counter-clockwise");
            Assert.AreEqual(0, start, "first vertex = smallest y, then smallest x");
        }

        [TestCase(1.23456f, 1.235f)]
        [TestCase(-0.0004f, 0f)]
        [TestCase(70f, 70f)]
        public void Round_ThreeDecimals_AndNoNegativeZero(float input, float expected)
        {
            float r = MapShapeExtractor.Round(input);
            Assert.AreEqual(expected, r, 1e-6f);
            Assert.IsFalse(float.IsNegative(r) && r == 0f);
        }

        // ── Round trip (§11 MapExport_RoundTrip) ────────────────────────────

        [Test]
        public void MapExport_RoundTrip()
        {
            GameObject root = Root("Forest");
            MapToolTestSupport.AddCylinder(root, "Rock_L", new Vector3(-4.5f, 0.5f, 3.8f), 1.4f);
            MapToolTestSupport.AddCylinder(root, "Rock_R", new Vector3(4.5f, 0.5f, 3.8f), 1.4f);
            MapToolTestSupport.AddCube(root, "Log_L", new Vector3(-6.5f, 0.3f, -2.5f), new Vector3(1.6f, 0.6f, 0.8f), 30f);
            MapToolTestSupport.AddCube(root, "Log_R", new Vector3(6.5f, 0.3f, -2.5f), new Vector3(1.6f, 0.6f, 0.8f), -30f);
            MapToolTestSupport.AddCylinder(root, "Centre", new Vector3(0f, 0.5f, 1.3f), 2.2f);

            MapPrefabInfo info = MapSourceCollector.ReadMapRoot(root, MapToolTestSupport.ForestPath);
            Assert.AreEqual(0, info.ExtractErrors.Count, string.Join(";", info.ExtractErrors));
            Assert.AreEqual(5, info.Obstacles.Count);

            // Export-time snap: the right-hand partners are the exact X flip of the left ones.
            Assert.AreEqual(-info.Obstacles[0].CX, info.Obstacles[1].CX);
            Assert.AreEqual(0f, info.Obstacles[4].CX, "self-paired centre rock sits exactly on X = 0");

            // The exported rows validate clean (shapes, mirror, zones) on the default tuning.
            MapValidationInput input = MapToolTestSupport.InputFor(info);
            List<string> errors = MapToolTestSupport.ErrorsOf(input);
            Assert.AreEqual(0, errors.Count, string.Join(" | ", errors));

            // prefab → JSON → SimMap: same blocked cells as the SimMap built straight from the extracted footprints.
            MapData row = input.TableRows[0];
            Assert.IsTrue(MapFactory.TryCreate(row, CombatTuning.Default, out SimMap direct, out IReadOnlyList<string> e1), string.Join(";", e1));

            string json = JsonUtility.ToJson(new MapTable { rows = new List<MapData> { row } }, prettyPrint: true);
            MapTable back = JsonUtility.FromJson<MapTable>(json);
            Assert.AreEqual(1, back.rows.Count);
            Assert.AreEqual("Forest", back.rows[0].MapId);
            Assert.AreEqual("Maps/Forest", back.rows[0].PrefabAddress);
            Assert.IsTrue(MapFactory.TryCreate(back.rows[0], CombatTuning.Default, out SimMap viaJson, out IReadOnlyList<string> e2), string.Join(";", e2));

            Assert.Greater(direct.Grid.BlockedCount, 0);
            Assert.AreEqual(direct.Grid.CellCount, viaJson.Grid.CellCount);
            for (int cell = 0; cell < direct.Grid.CellCount; cell++)
                Assert.AreEqual(direct.Grid.IsBlocked(cell), viaJson.Grid.IsBlocked(cell), $"cell {cell}");
            Assert.AreEqual(direct.Shapes.Count, viaJson.Shapes.Count);

            // And the map really is mirror symmetric cell by cell (what the S2 rules rely on).
            NavGrid g = viaJson.Grid;
            for (int j = 0; j < g.Height; j++)
                for (int i = 0; i < g.Width; i++)
                    Assert.AreEqual(g.IsBlocked(i, j), g.IsBlocked(g.Width - 1 - i, j), $"cell ({i},{j})");
        }

        [Test]
        public void BuildRows_SortedByMapIdOrdinal_WithAddressRule()
        {
            var b = MapToolTestSupport.ValidMap("b", "Assets/_Project/Art/Maps/b.prefab");
            var a = MapToolTestSupport.ValidMap("a", "Assets/_Project/Art/Maps/a.prefab");
            var upper = MapToolTestSupport.ValidMap("Z", "Assets/_Project/Art/Maps/Z.prefab");

            List<MapData> rows = MapExporter.BuildRows(new[] { b, a, upper });
            Assert.AreEqual("Z", rows[0].MapId, "ordinal: uppercase before lowercase");
            Assert.AreEqual("a", rows[1].MapId);
            Assert.AreEqual("b", rows[2].MapId);
            Assert.AreEqual("Maps/a", rows[1].PrefabAddress);
        }

        [Test]
        public void IsMapsPath_OnlyUnderArtMaps()
        {
            Assert.IsTrue(MapExporter.IsMapsPath("Assets/_Project/Art/Maps/Forest.prefab"));
            Assert.IsTrue(MapExporter.IsMapsPath("Assets/_Project/Art/Maps/Obstacles/Rock.prefab"));
            Assert.IsFalse(MapExporter.IsMapsPath("Assets/_Project/Art/MapsOther/Forest.prefab"));
            Assert.IsFalse(MapExporter.IsMapsPath("Assets/_Project/Art/Hero/Forest.prefab"));
            Assert.IsFalse(MapExporter.IsMapsPath(null));
        }

        [Test]
        public void TuningReader_FromConstants_UsesKeysAndFallsBackPerKey()
        {
            var rows = new List<ConstantData>
            {
                new ConstantData { Key = "Combat_Nav_CellSize", FloatValue = 25f },
                new ConstantData { Key = "Match_PlayerZone_XMax", FloatValue = -300f },
            };
            MapTuningInfo t = MapTuningReader.FromConstants(rows);
            Assert.AreEqual(25f, t.Combat.NavCellSize);
            Assert.AreEqual(CombatTuning.DefaultHeroRadius, t.Combat.HeroRadius);
            Assert.AreEqual(-300f, t.PlayerZone.XMax);
            Assert.AreEqual(MapZoneRect.DefaultXMin, t.PlayerZone.XMin);
        }
    }
}
