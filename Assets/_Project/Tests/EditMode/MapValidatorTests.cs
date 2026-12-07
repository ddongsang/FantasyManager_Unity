using System;
using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.Editor.Map;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// map-terrain §11 <c>MapValidator_Rules</c> — every §8.1 rule through fake inputs (no prefabs). The
    /// "enemy deck placement on a blocked cell = Warn" row (M6b) is at the end of the file.
    /// </summary>
    public class MapValidatorTests
    {
        private static MapPrefabInfo Map(string id = "Forest", string path = MapToolTestSupport.ForestPath) =>
            MapToolTestSupport.ValidMap(id, path);

        private static void AssertError(MapValidationInput input, string fragment)
        {
            List<string> errors = MapToolTestSupport.ErrorsOf(input);
            Assert.IsTrue(MapToolTestSupport.AnyContains(errors, fragment),
                $"expected an Error containing \"{fragment}\" but got: [{string.Join(" | ", errors)}]");
        }

        [Test]
        public void ValidMap_HasNoIssues()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(Map());
            Assert.AreEqual(0, MapToolTestSupport.ErrorsOf(input).Count, string.Join(" | ", MapToolTestSupport.ErrorsOf(input)));
            Assert.AreEqual(0, MapToolTestSupport.WarningsOf(input).Count);
        }

        [Test]
        public void NullInput_AndNoMaps_AreClean()
        {
            Assert.AreEqual(0, MapValidator.Validate(null).Count);
            Assert.AreEqual(0, MapToolTestSupport.ErrorsOf(MapToolTestSupport.InputFor()).Count);
        }

        // ── MapId ──────────────────────────────────────────────────────────

        [Test]
        public void MapId_Empty_IsError()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(Map(""));
            AssertError(input, "MapId is empty");
        }

        [Test]
        public void MapId_Duplicate_IsError()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(
                Map("Forest", "Assets/_Project/Art/Maps/A.prefab"),
                Map("Forest", "Assets/_Project/Art/Maps/B.prefab"));
            AssertError(input, "duplicate MapId");
        }

        [Test]
        public void MapId_IsCaseSensitive_NotDuplicate()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(
                Map("Forest", "Assets/_Project/Art/Maps/A.prefab"),
                Map("forest", "Assets/_Project/Art/Maps/B.prefab"));
            Assert.IsFalse(MapToolTestSupport.AnyContains(MapToolTestSupport.ErrorsOf(input), "duplicate MapId"));
        }

        // ── Addressables (✅QD ①) ───────────────────────────────────────────

        [Test]
        public void Addressable_NotRegistered_IsError()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(Map());
            input.Addresses.Clear();
            AssertError(input, "not registered as an Addressable");
        }

        [Test]
        public void Addressable_AddressMismatch_IsError()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(Map());
            input.Addresses[0].Address = "Assets/_Project/Art/Maps/Forest.prefab";   // the default (file path) address
            AssertError(input, "must be 'Maps/Forest'");
        }

        [Test]
        public void Addressable_SettingsMissing_IsError()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(Map());
            input.AddressablesAvailable = false;
            AssertError(input, "Addressables settings not found");
        }

        // ── MapTable row ↔ prefab ───────────────────────────────────────────

        [Test]
        public void Row_PointingAtNoPrefab_IsError()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(Map());
            input.TableRows.Add(new MapData { MapId = "Ghost", PrefabAddress = "Maps/Ghost", Obstacles = new List<MapObstacleData>() });
            AssertError(input, "MapTable row 'Ghost'");
        }

        [Test]
        public void Row_AddressRegisteredButFileIsNotAMapPrefab_IsError()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(Map());
            input.Addresses.Add(new AddressEntryInfo { Address = "Maps/Gone", AssetPath = "Assets/_Project/Art/Maps/Gone.prefab" });
            input.TableRows.Add(new MapData { MapId = "Gone", PrefabAddress = "Maps/Gone", Obstacles = new List<MapObstacleData>() });
            AssertError(input, "not a map prefab");
        }

        [Test]
        public void Row_MapIdDiffersFromPrefabMapAuthoring_IsError()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(Map());
            input.TableRows[0].MapId = "Fortress";   // row says Fortress, the prefab at Maps/Forest says Forest
            AssertError(input, "MapAuthoring.MapId 'Forest'");
        }

        [Test]
        public void Row_Null_TableRowsSkipsThatRule()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(Map());
            input.TableRows = null;
            Assert.AreEqual(0, MapToolTestSupport.ErrorsOf(input).Count);
        }

        // ── Extraction results ──────────────────────────────────────────────

        [Test]
        public void ExtractErrors_AreErrors_ExtractWarnings_AreWarnings()
        {
            MapPrefabInfo map = Map();
            map.ExtractErrors.Add("obstacle 'X': no collider");
            map.ExtractWarnings.Add("obstacle 'Y': rotated");
            MapValidationInput input = MapToolTestSupport.InputFor(map);

            AssertError(input, "no collider");
            Assert.IsFalse(MapToolTestSupport.AnyContains(MapToolTestSupport.ErrorsOf(input), "rotated"));
            Assert.IsTrue(MapToolTestSupport.AnyContains(MapToolTestSupport.WarningsOf(input), "rotated"));
        }

        // ── Shape validity (same MapShape.TryCreate* as the runtime) ────────

        [Test]
        public void Shape_NonConvexOrClockwisePolygon_IsError()
        {
            MapPrefabInfo map = Map();
            map.Obstacles.Add(MapToolTestSupport.Poly(0f, 0f, 0f, 100f, 100f, 100f, 100f, 0f)); // clockwise
            AssertError(MapToolTestSupport.InputFor(map), "obstacle #2");
        }

        [Test]
        public void Shape_ConcavePolygon_IsError()
        {
            MapPrefabInfo map = Map();
            map.Obstacles.Add(MapToolTestSupport.Poly(0f, 0f, 100f, 0f, 50f, 20f, 100f, 100f, 0f, 100f)); // dent in the bottom edge
            AssertError(MapToolTestSupport.InputFor(map), "not strictly convex");
        }

        [Test]
        public void Shape_TooFewPoints_IsError()
        {
            MapPrefabInfo map = Map();
            map.Obstacles.Add(MapToolTestSupport.Poly(0f, 0f, 100f, 0f));
            AssertError(MapToolTestSupport.InputFor(map), "polygon has 2 points");
        }

        [Test]
        public void Shape_NineOrMorePoints_IsError()
        {
            MapPrefabInfo map = Map();
            var xy = new float[18];
            for (int k = 0; k < 9; k++)
            {
                double a = 2.0 * Math.PI * k / 9.0;   // regular 9-gon, CCW
                xy[2 * k] = (float)(100.0 * Math.Cos(a));
                xy[2 * k + 1] = (float)(100.0 * Math.Sin(a));
            }
            map.Obstacles.Add(MapToolTestSupport.Poly(xy));
            AssertError(MapToolTestSupport.InputFor(map), "polygon has 9 points");
        }

        [Test]
        public void Shape_NonFiniteCoordinate_IsError()
        {
            MapPrefabInfo map = Map();
            map.Obstacles.Add(MapToolTestSupport.Poly(float.NaN, 0f, 100f, 0f, 50f, 100f));
            map.Obstacles.Add(MapToolTestSupport.Circle(float.PositiveInfinity, 0f, 10f));
            List<string> errors = MapToolTestSupport.ErrorsOf(MapToolTestSupport.InputFor(map));
            Assert.IsTrue(MapToolTestSupport.AnyContains(errors, "non-finite point"), string.Join(" | ", errors));
            Assert.IsTrue(MapToolTestSupport.AnyContains(errors, "non-finite value"), string.Join(" | ", errors));
        }

        [Test]
        public void Shape_CircleRadiusZeroOrNegative_IsError()
        {
            MapPrefabInfo map = Map();
            map.Obstacles.Add(MapToolTestSupport.Circle(0f, 0f, 0f));
            map.Obstacles.Add(MapToolTestSupport.Circle(0f, 300f, -5f));
            List<string> errors = MapToolTestSupport.ErrorsOf(MapToolTestSupport.InputFor(map));
            Assert.IsTrue(MapToolTestSupport.AnyContains(errors, "radius 0 <= 0"), string.Join(" | ", errors));
            Assert.IsTrue(MapToolTestSupport.AnyContains(errors, "radius -5 <= 0"), string.Join(" | ", errors));
        }

        [Test]
        public void Shape_UnknownShapeName_IsError()
        {
            MapPrefabInfo map = Map();
            map.Obstacles.Add(new MapObstacleData { Shape = "Blob", Points = new List<float>() });
            AssertError(MapToolTestSupport.InputFor(map), "unknown Shape 'Blob'");
        }

        // ── Arena ───────────────────────────────────────────────────────────

        [Test]
        public void Shape_CompletelyOutsideArena_IsError()
        {
            MapPrefabInfo map = Map();
            map.Obstacles.Add(MapToolTestSupport.Circle(-2000f, 0f, 100f));
            map.Obstacles.Add(MapToolTestSupport.Circle(2000f, 0f, 100f));   // symmetric, so only the arena rule fires
            MapValidationInput input = MapToolTestSupport.InputFor(map);
            AssertError(input, "completely outside the arena");
            Assert.IsFalse(MapToolTestSupport.AnyContains(MapToolTestSupport.ErrorsOf(input), "mirror partner"));
        }

        [Test]
        public void Shape_PartlyOutsideArena_IsFine()
        {
            MapPrefabInfo map = Map();
            map.Obstacles.Add(MapToolTestSupport.Circle(-1100f, 0f, 100f));   // straddles the arena edge
            map.Obstacles.Add(MapToolTestSupport.Circle(1100f, 0f, 100f));
            Assert.IsFalse(MapToolTestSupport.AnyContains(MapToolTestSupport.ErrorsOf(MapToolTestSupport.InputFor(map)), "outside the arena"));
        }

        // ── Symmetry ────────────────────────────────────────────────────────

        [Test]
        public void Symmetry_ShapeWithoutMirrorPartner_IsError()
        {
            MapPrefabInfo map = Map();
            map.Obstacles.Add(MapToolTestSupport.Circle(-300f, -400f, 50f));   // no partner at (300, −400)
            AssertError(MapToolTestSupport.InputFor(map), "no left-right mirror partner");
        }

        [Test]
        public void Symmetry_WithinOneUnit_IsAccepted_BeyondIsNot()
        {
            MapPrefabInfo ok = Map();
            ok.Obstacles[1] = MapToolTestSupport.Circle(450.9f, 380.9f, 70.9f);   // each value within 1 of the mirror
            Assert.IsFalse(MapToolTestSupport.AnyContains(MapToolTestSupport.ErrorsOf(MapToolTestSupport.InputFor(ok)), "mirror partner"));

            MapPrefabInfo bad = Map();
            bad.Obstacles[1] = MapToolTestSupport.Circle(451.5f, 380f, 70f);
            AssertError(MapToolTestSupport.InputFor(bad), "no left-right mirror partner");
        }

        [Test]
        public void Symmetry_ShapeStraddlingXZero_IsItsOwnPartner()
        {
            MapPrefabInfo map = Map();
            map.Obstacles.Add(MapToolTestSupport.Circle(0f, -300f, 90f));
            map.Obstacles.Add(MapToolTestSupport.Poly(-30f, 150f, 30f, 150f, 30f, 550f, -30f, 550f));
            Assert.IsFalse(MapToolTestSupport.AnyContains(MapToolTestSupport.ErrorsOf(MapToolTestSupport.InputFor(map)), "mirror partner"));
        }

        // ── Zones ───────────────────────────────────────────────────────────

        [Test]
        public void Zone_MostlyBlocked_IsError()
        {
            MapPrefabInfo map = Map();
            // Two huge rocks swallow most of both deployment zones (symmetric pair).
            map.Obstacles.Add(MapToolTestSupport.Circle(-600f, 0f, 560f));
            map.Obstacles.Add(MapToolTestSupport.Circle(600f, 0f, 560f));
            MapValidationInput input = MapToolTestSupport.InputFor(map);
            AssertError(input, "deployment zone has only");
            Assert.IsFalse(MapToolTestSupport.AnyContains(MapToolTestSupport.ErrorsOf(input), "mirror partner"));
        }

        [Test]
        public void Zone_JustAboveRatio_Passes()
        {
            // Free ratio is measured on cell centres; a small obstacle inside the zone stays well above 70%.
            MapPrefabInfo map = Map();
            map.Obstacles.Add(MapToolTestSupport.Circle(-750f, 150f, 60f));
            map.Obstacles.Add(MapToolTestSupport.Circle(750f, 150f, 60f));
            Assert.AreEqual(0, MapToolTestSupport.ErrorsOf(MapToolTestSupport.InputFor(map)).Count);
        }

        [Test]
        public void Zone_NoGridCellInside_IsError()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(Map());
            // A zone far outside the arena contains no cell centre.
            input.Tuning.PlayerZone = new MapZoneRect(-5000f, -4000f, -10f, 10f);
            AssertError(input, "contains no grid cell");
        }

        // ── Connectivity ────────────────────────────────────────────────────

        [Test]
        public void Connectivity_FullHeightWall_IsError()
        {
            MapPrefabInfo map = Map();
            // A self-symmetric wall across the whole arena height: the two deployment zones cannot reach each other.
            map.Obstacles.Add(MapToolTestSupport.Poly(-30f, -720f, 30f, -720f, 30f, 720f, -30f, 720f));
            AssertError(MapToolTestSupport.InputFor(map), "not connected");
        }

        [Test]
        public void Connectivity_WallWithAGap_Passes()
        {
            MapPrefabInfo map = Map();
            map.Obstacles.Add(MapToolTestSupport.Poly(-30f, -720f, 30f, -720f, 30f, 600f, -30f, 600f));   // open above y 640
            MapValidationInput input = MapToolTestSupport.InputFor(map);
            Assert.AreEqual(0, MapToolTestSupport.ErrorsOf(input).Count, string.Join(" | ", MapToolTestSupport.ErrorsOf(input)));
        }

        [Test]
        public void Connectivity_SealedPocketInsideZone_IsError()
        {
            // ✅R1: a hollow ring (8 thin walls around a free centre) inside each zone leaves a sealed free pocket,
            // even though the rest of the two zones is connected. Square ring around (∓600, 0): outer ±250, wall 20.
            MapPrefabInfo map = Map();
            foreach (float sx in new[] { -1f, 1f })
            {
                float cx = 600f * sx;
                map.Obstacles.Add(MapToolTestSupport.Poly(cx - 250f, 230f, cx + 250f, 230f, cx + 250f, 250f, cx - 250f, 250f));     // top
                map.Obstacles.Add(MapToolTestSupport.Poly(cx - 250f, -250f, cx + 250f, -250f, cx + 250f, -230f, cx - 250f, -230f)); // bottom
                map.Obstacles.Add(MapToolTestSupport.Poly(cx - 250f, -230f, cx - 230f, -230f, cx - 230f, 230f, cx - 250f, 230f));   // left
                map.Obstacles.Add(MapToolTestSupport.Poly(cx + 230f, -230f, cx + 250f, -230f, cx + 250f, 230f, cx + 230f, 230f));   // right
            }
            List<string> errors = MapToolTestSupport.ErrorsOf(MapToolTestSupport.InputFor(map));
            Assert.IsTrue(MapToolTestSupport.AnyContains(errors, "not connected"), string.Join(" | ", errors));
            Assert.IsFalse(MapToolTestSupport.AnyContains(errors, "deployment zone has only"), string.Join(" | ", errors));
        }

        // ── Every map is checked ────────────────────────────────────────────

        [Test]
        public void TwoMaps_ErrorsAreReportedPerMap()
        {
            MapPrefabInfo good = Map("Forest", "Assets/_Project/Art/Maps/Forest.prefab");
            MapPrefabInfo bad = Map("Fortress", "Assets/_Project/Art/Maps/Fortress.prefab");
            bad.Obstacles.Add(MapToolTestSupport.Circle(-300f, -400f, 50f));
            List<string> errors = MapToolTestSupport.ErrorsOf(MapToolTestSupport.InputFor(good, bad));

            Assert.AreEqual(1, errors.Count, string.Join(" | ", errors));
            StringAssert.Contains("Fortress", errors[0]);
        }

        // ── Enemy deck placement (§8.1 last row, M6b) ───────────────────────

        private static EnemyDeckData DeckAt(int id, params (float x, float y)[] placements)
        {
            var d = new EnemyDeckData { Id = id, Name = "d", Deck = new DeckPresetData { InUse = true } };
            for (int k = 0; k < placements.Length; k++)
                d.Deck.Heroes.Add(new LineupEntryData { HeroId = $"E{id}_{k}", PosX = placements[k].x, PosY = placements[k].y });
            return d;
        }

        [Test]
        public void EnemyDeckPlacement_MirroredOntoBlockedCell_IsWarnNotError()
        {
            // The rock pair is at (±450, 380) r 70. Player-side (-450, 380) flips to (450, 380) — inside the right rock.
            MapValidationInput input = MapToolTestSupport.InputFor(Map());
            input.EnemyDecks = new List<EnemyDeckData> { DeckAt(3, (-450f, 380f), (-600f, 0f)) };

            Assert.AreEqual(0, MapToolTestSupport.ErrorsOf(input).Count);
            List<string> warns = MapToolTestSupport.WarningsOf(input);
            Assert.AreEqual(1, warns.Count, string.Join(" | ", warns));
            StringAssert.Contains("enemy deck 3", warns[0]);
            StringAssert.Contains("E3_0", warns[0]);
        }

        [Test]
        public void EnemyDeckPlacement_FreeCells_NullDecks_AndOutOfZoneClamp_AreClean()
        {
            MapValidationInput input = MapToolTestSupport.InputFor(Map());
            input.EnemyDecks = new List<EnemyDeckData> { DeckAt(1, (-600f, 0f), (-1100f, 380f)) };   // 2nd clamps to X -1000 → (1000, 380): free
            Assert.AreEqual(0, MapToolTestSupport.WarningsOf(input).Count, string.Join(" | ", MapToolTestSupport.WarningsOf(input)));

            input.EnemyDecks = null;                                                                  // rule skipped
            Assert.AreEqual(0, MapToolTestSupport.WarningsOf(input).Count);

            // The un-mirrored position is on the LEFT rock too, but only the mirrored (enemy-side) cell counts for the enemy:
            // (450, 380) as a stored player-side X clamps to -200 → (200, 380) → free.
            input.EnemyDecks = new List<EnemyDeckData> { DeckAt(2, (450f, 380f)) };
            Assert.AreEqual(0, MapToolTestSupport.WarningsOf(input).Count);
        }
    }
}
