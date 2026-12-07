using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Editor.Map;
using FantasyManager.Hero;
using FantasyManager.Match;
using FantasyManager.Meta;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// map-terrain M5a (§6, §11): PickMap, NavGrid.NearestFreeInRect + PlacementRules (§6.4 ✅N8), enemy relocation in
    /// MatchAssembler, map-aware overlap resolution, MapLoader (strict TryCreate / prefab check), the one-button
    /// ConfirmPopup and the map-load failure popup (§6.2).
    /// </summary>
    public class MapLoadTests
    {
        // ── helpers ───────────────────────────────────────────────────────

        private static MapData Row(string id, params MapObstacleData[] obstacles) => new MapData
        {
            MapId = id,
            DisplayName = id,
            PrefabAddress = MapAuthoring.AddressFor(id),
            Obstacles = new List<MapObstacleData>(obstacles),
        };

        private static MapObstacleData CircleObstacle(float cx, float cy, float r) => new MapObstacleData
        {
            Shape = MapObstacleData.ShapeCircle, Points = new List<float>(), CX = cx, CY = cy, Radius = r,
        };

        // Two-hero enemy deck; x0/x1 = the battle-side (right) X — stored left (−X) and flipped back at assembly (§10.2).
        private static EnemyDeckData Preset(IGameDataProvider data, int id, float x0, float y0, float x1, float y1) =>
            EnemyDeckTestSupport.Deck(data, id, "ForcedMarch", "FocusFire", 0,
                (1, x0, y0, "", "", ""),
                (1, x1, y1, "", "", ""));

        private static FakeGameData DataWithCharacter()
        {
            var data = new FakeGameData();
            data.Add(new CharacterData
            {
                Id = 1, DisplayName = "Grunt", BaseHP = 100, BaseAttack = 10, BaseDefense = 5, BaseSpeed = 50,
                ClassId = "Warrior", Grade = "N",
            });
            data.SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);
            return data;
        }

        private static HeroCollection EmptyHeroes() =>
            new(new SaveService(Path.Combine(Path.GetTempPath(), $"fm_map_load_test_{Guid.NewGuid():N}.json")));

        private static MatchConfig Cfg() => new MatchConfig { MaxRounds = 3, RoundLengthSeconds = 60f, TickRateHz = 30f };

        // Default arena (1100 × 700, cell 50, R 40) with one rock at (500, 0) r 30 → inflated 70: the enemy-side cells
        // centred (475|525, ±25) are blocked; (425, 25), (475, 75) … are free.
        private static SimMap EnemyRockMap() =>
            new SimMap("Rock", 1100f, 700f, 50f, 40f, new[] { MapGridTests.Circle(500f, 0f, 30f) });

        // ── PickMap (§6.1) ────────────────────────────────────────────────

        [Test]
        public void PickMap_EmptyOrNull_ReturnsNull()
        {
            Assert.IsNull(MatchAssembler.PickMap(new FakeGameData(), 7), "no MapTable rows → open map");
            Assert.IsNull(MatchAssembler.PickMap((IReadOnlyList<MapData>)null, 7));
            Assert.IsNull(MatchAssembler.PickMap(new List<MapData>(), 7));
            Assert.IsNull(MatchAssembler.PickMap(new List<MapData> { null }, 7), "null rows ignored");
        }

        [Test]
        public void PickMap_DeterministicAndIndependentOfRowOrder()
        {
            var ab = new List<MapData> { Row("Forest"), Row("Fortress") };
            var ba = new List<MapData> { Row("Fortress"), Row("Forest") };
            var seen = new HashSet<string>();
            for (int seed = -50; seed < 200; seed++)
            {
                MapData p1 = MatchAssembler.PickMap(ab, seed);
                MapData p2 = MatchAssembler.PickMap(ab, seed);
                MapData p3 = MatchAssembler.PickMap(ba, seed);
                Assert.AreSame(p1, p2, $"seed {seed}: same input → same map");
                Assert.AreEqual(p1.MapId, p3.MapId, $"seed {seed}: sorted by MapId before the pick");
                seen.Add(p1.MapId);
            }
            Assert.AreEqual(2, seen.Count, "both maps are picked over 250 seeds");
            Assert.AreEqual(MatchAssembler.PickMap(ab, int.MinValue).MapId,
                MatchAssembler.PickMap(ba, int.MinValue).MapId, "int.MinValue seed is fine (no Abs)");
        }

        // §6.1 golden: SplitMix32((uint)seed ^ 0x4D415053) and the pick over Forest < Fortress (index = hash % 2).
        // Literals only — never derive expected values from MapPickHash / the pick (.claude/rules/tests.md).
        // Captured 2026-12-01 and cross-checked by an independent big-integer computation of the same formula.
        [Test]
        public void PickMap_GoldenSeeds()
        {
            var maps = new List<MapData> { Row("Forest"), Row("Fortress") };
            var golden = new (int seed, uint hash, string map)[]
            {
                (0, 3932058782u, "Forest"),
                (1, 2598632799u, "Fortress"),
                (2, 2248750436u, "Forest"),
                (3, 3644565721u, "Fortress"),
                (12345, 3905516051u, "Fortress"),
                (-1, 1136315969u, "Fortress"),
                (int.MaxValue, 504242361u, "Fortress"),
                (int.MinValue, 3869316997u, "Fortress"),
            };
            // Unity's NUnit has no Assert.Multiple — collect every mismatch, then fail once (one run shows all actuals).
            var errors = new System.Text.StringBuilder();
            foreach ((int seed, uint hash, string map) in golden)
            {
                uint actualHash = MatchAssembler.MapPickHash(seed);
                string actualMap = MatchAssembler.PickMap(maps, seed).MapId;
                if (actualHash != hash || actualMap != map)
                    errors.Append($"seed {seed}: expected ({hash}u, {map}) actual ({actualHash}u, {actualMap}); ");
            }
            Assert.IsEmpty(errors.ToString());
        }

        // §11 PickMap_IndependentOfPreset — seeds 0~999: every map × enemy deck combination occurs (the deck is
        // seed % count, so a map picked the same way would be tied to the deck).
        [Test]
        public void PickMap_IndependentOfPreset()
        {
            FakeGameData data = DataWithCharacter();
            data.Add(Preset(data, 1, 500f, 0f, 500f, 100f), Preset(data, 2, 500f, 0f, 500f, 100f));
            data.Add(Row("Forest"), Row("Fortress"));

            var seen = new HashSet<string>();
            bool samePresetDifferentMap = false;
            string mapAtPreset1 = null;
            for (int seed = 0; seed < 1000; seed++)
            {
                int preset = MatchAssembler.PickEnemyDeck(data, seed).Id;
                string map = MatchAssembler.PickMap(data, seed).MapId;
                seen.Add($"{preset}/{map}");
                if (preset == 1)
                {
                    if (mapAtPreset1 == null) mapAtPreset1 = map;
                    else if (mapAtPreset1 != map) samePresetDifferentMap = true;
                }
            }
            Assert.AreEqual(4, seen.Count, "2 presets × 2 maps all occur: " + string.Join(", ", seen));
            Assert.IsTrue(samePresetDifferentMap, "two seeds with the same preset pick different maps");

            // 3 maps × 2 presets as well (an odd count must not lock either).
            data.Add(Row("Canyon"));
            seen.Clear();
            for (int seed = 0; seed < 1000; seed++)
                seen.Add($"{MatchAssembler.PickEnemyDeck(data, seed).Id}/{MatchAssembler.PickMap(data, seed).MapId}");
            Assert.AreEqual(6, seen.Count, "2 presets × 3 maps all occur");
        }

        // ── NavGrid.NearestFreeInRect (§6.4 ✅N8 rule 2) ───────────────────

        // 5×5 grid, centres −100, −50, 0, 50, 100 (R 0 → tiny circles block exactly the listed centres).
        private static SimMap Grid5(params MapShape[] shapes) => MapGridTests.Map(125f, 125f, 50f, 0f, shapes);

        [Test]
        public void NearestFreeInRect_FreePointUnchanged()
        {
            SimMap map = Grid5(MapGridTests.Circle(0f, 0f, 1f));
            NavGrid g = map.Grid;
            var p = new SimVec2(-110f, -90f);
            Assert.AreEqual(g.CellOf(p, 0), g.NearestFreeInRect(p, 0, 50f, 125f, 50f, 125f),
                "free cell → its own cell even outside the rectangle (callers only ask for blocked points)");

            Assert.AreEqual(p, PlacementRules.RelocateIfBlocked(map, p, 0, -125f, 125f, -125f, 125f, out PlacementRelocation o));
            Assert.AreEqual(PlacementRelocation.Unchanged, o);
            Assert.AreEqual(p, PlacementRules.RelocateIfBlocked(null, p, 0, -125f, 125f, -125f, 125f, out o), "null map");
            Assert.AreEqual(PlacementRelocation.Unchanged, o);
        }

        [Test]
        public void NearestFreeInRect_WholeArenaEqualsNearestFree()
        {
            SimMap map = Grid5(MapGridTests.Circle(0f, 0f, 1f), MapGridTests.Circle(50f, 0f, 1f), MapGridTests.Circle(0f, 50f, 1f));
            NavGrid g = map.Grid;
            var points = new[] { new SimVec2(0f, 0f), new SimVec2(10f, 20f), new SimVec2(-5f, 40f), new SimVec2(55f, -10f) };
            foreach (SimVec2 p in points)
            {
                for (int team = 0; team <= 1; team++)
                {
                    Assert.AreEqual(g.NearestFree(p, team), g.NearestFreeInRect(p, team, -125f, 125f, -125f, 125f),
                        $"({p.X},{p.Y}) team {team}");
                    Assert.AreEqual(g.NearestFree(p, team), g.NearestFreeInRect(p, team, 125f, -125f, 125f, -125f),
                        $"({p.X},{p.Y}) team {team}, bounds given reversed");
                }
            }
        }

        [Test]
        public void NearestFreeInRect_SkipsNearerCellOutsideRect()
        {
            // Only the centre blocked. p = (0, 20): N (0, 50) is 30 away (NearestFree's answer), but the rectangle is
            // the lower half (y ≤ −10) → S (0, −50), 70 away, is the nearest candidate.
            SimMap map = Grid5(MapGridTests.Circle(0f, 0f, 1f));
            NavGrid g = map.Grid;
            var p = new SimVec2(0f, 20f);
            Assert.AreEqual(g.Index(2, 3), g.NearestFree(p, 0));
            Assert.AreEqual(g.Index(2, 1), g.NearestFreeInRect(p, 0, -125f, 125f, -125f, -10f));

            SimVec2 moved = PlacementRules.RelocateIfBlocked(map, p, 0, -125f, 125f, -125f, -10f, out PlacementRelocation o);
            Assert.AreEqual(PlacementRelocation.Relocated, o);
            Assert.AreEqual(new SimVec2(0f, -50f), moved, "the cell centre");
        }

        [Test]
        public void NearestFreeInRect_WalksThroughFreeCellsOutsideRect()
        {
            // Rectangle = the right column only (centre x 100). The whole depth-1 ring is free but outside → walked
            // through; depth 2 has (4,2) at (100, 0) — the closest of the column.
            SimMap map = Grid5(MapGridTests.Circle(0f, 0f, 1f));
            NavGrid g = map.Grid;
            Assert.AreEqual(g.Index(4, 2), g.NearestFreeInRect(new SimVec2(0f, 0f), 0, 90f, 125f, -125f, 125f));
            Assert.AreEqual(g.Index(4, 2), g.NearestFreeInRect(new SimVec2(0f, 0f), 1, 90f, 125f, -125f, 125f));
        }

        [Test]
        public void NearestFreeInRect_Team1MirrorTie()
        {
            // Centre and N blocked; rectangle = upper half (symmetric in X). From (0, 0) the depth-1 candidates NE (50, 50)
            // and NW (−50, 50) tie → team 0 order (… NE, NW …) takes NE, team 1 (… NW, NE …) takes NW = the mirror.
            SimMap map = Grid5(MapGridTests.Circle(0f, 0f, 1f), MapGridTests.Circle(0f, 50f, 1f));
            NavGrid g = map.Grid;
            Assert.AreEqual(g.Index(3, 3), g.NearestFreeInRect(new SimVec2(0f, 0f), 0, -125f, 125f, 10f, 125f));
            Assert.AreEqual(g.Index(1, 3), g.NearestFreeInRect(new SimVec2(0f, 0f), 1, -125f, 125f, 10f, 125f));

            // Mirrored zones on a symmetric map: team 0 left zone / team 1 right zone → mirrored cells.
            int c0 = g.NearestFreeInRect(new SimVec2(-10f, 5f), 0, -125f, -10f, -125f, 125f);
            int c1 = g.NearestFreeInRect(new SimVec2(10f, 5f), 1, 10f, 125f, -125f, 125f);
            Assert.AreEqual(g.Width - 1 - g.CellI(c0), g.CellI(c1));
            Assert.AreEqual(g.CellJ(c0), g.CellJ(c1));
        }

        [Test]
        public void NearestFreeInRect_NoCandidate_ReturnsOriginalCell()
        {
            SimMap allBlocked = Grid5(MapGridTests.Circle(0f, 0f, 500f));
            var p = new SimVec2(10f, 10f);
            Assert.AreEqual(allBlocked.Grid.CellOf(p, 0), allBlocked.Grid.NearestFreeInRect(p, 0, -125f, 125f, -125f, 125f));

            SimMap one = Grid5(MapGridTests.Circle(0f, 0f, 1f));
            Assert.AreEqual(one.Grid.CellOf(p, 1), one.Grid.NearestFreeInRect(p, 1, 1000f, 2000f, -125f, 125f),
                "rectangle off the grid → no candidate");

            SimVec2 kept = PlacementRules.RelocateIfBlocked(one, p, 0, 1000f, 2000f, -125f, 125f, out PlacementRelocation o);
            Assert.AreEqual(PlacementRelocation.NoFreeCell, o);
            Assert.AreEqual(p, kept, "original point kept");
        }

        // ── MatchAssembler enemy relocation (§6.4 ✅N8, team 1) ───────────

        private static MatchSetup BuildWithEnemyPreset(SimMap map)
        {
            FakeGameData data = DataWithCharacter();
            data.Add(Preset(data, 1, 500f, 0f, 500f, 100f));
            return MatchAssembler.Build(data, EmptyHeroes(), new List<LineupEntryData>(), 3, Cfg(), map: map);
        }

        [Test]
        public void Assembler_EnemyOnBlockedCell_MovedIntoEnemyZone_Deterministic()
        {
            SimMap map = EnemyRockMap();
            MatchSetup a = BuildWithEnemyPreset(map);
            MatchSetup b = BuildWithEnemyPreset(map);

            Assert.AreSame(map, a.Map, "MatchSetup.Map = the given instance (✅N7)");
            HeroCombatant moved = a.Team1[0];
            // Team-1 cell of (500, 0) = (475, 25), blocked. Depth-1 free candidates W (425, 25), N (475, 75),
            // NE (525, 75), SW (425, −25) all tie at 6250 → team 1 order visits W first.
            Assert.AreEqual(new SimVec2(425f, 25f), moved.Position);
            Assert.IsFalse(PlacementRules.IsBlocked(map, moved.Position, 1), "not blocked");
            Assert.IsTrue(moved.Position.X >= 200f && moved.Position.X <= 1000f, "inside the mirrored PlayerZone");
            Assert.AreEqual(new SimVec2(500f, 100f), a.Team1[1].Position, "free cell → unchanged (not snapped)");

            Assert.AreEqual(a.Team1[0].Position, b.Team1[0].Position, "same map + preset → same position");
            Assert.AreEqual(a.Team1[1].Position, b.Team1[1].Position);
        }

        [Test]
        public void Assembler_NoMap_EnemyUnchanged()
        {
            MatchSetup setup = BuildWithEnemyPreset(null);
            Assert.IsNull(setup.Map);
            Assert.AreEqual(new SimVec2(500f, 0f), setup.Team1[0].Position);
            Assert.AreEqual(new SimVec2(500f, 100f), setup.Team1[1].Position);
        }

        [Test]
        public void EnemyPreview_WithMap_EqualsAssembledPositions()
        {
            // M5a-Q1 / ✅M6-D4: the Setup enemy preview = the battle positions (same EnemyStartPosition).
            SimMap map = EnemyRockMap();
            FakeGameData data = DataWithCharacter();
            EnemyDeckData preset = Preset(data, 1, 500f, 0f, 500f, 100f);
            data.Add(preset);
            MatchSetup setup = MatchAssembler.Build(data, EmptyHeroes(), new List<LineupEntryData>(), 3, Cfg(), map: map);

            var slots = new List<EnemyPreviewSlot>();
            EnemyPreviewSlot.Collect(preset, slots, map, PlayerZone.FromData(data));
            Assert.AreEqual(setup.Team1.Count, slots.Count);
            for (int i = 0; i < slots.Count; i++)
            {
                Assert.AreEqual(setup.Team1[i].Position, new SimVec2(slots[i].PosX, slots[i].PosY), $"slot {i}");
            }

            EnemyPreviewSlot.Collect(preset, slots, null, PlayerZone.FromData(data));
            Assert.AreEqual(new SimVec2(500f, 0f), new SimVec2(slots[0].PosX, slots[0].PosY), "no map → flipped deck position");
        }

        // ── FormationMath.ResolveNonOverlapping with a map (§6.4 rule 3) ──

        [Test]
        public void ResolveNonOverlapping_NeverReturnsBlockedSpot()
        {
            // Rock inside the player zone at (−600, 0) r 100 (+R 40 → 140).
            var map = new SimMap("Z", 1100f, 700f, 50f, 40f, new[] { MapGridTests.Circle(-600f, 0f, 100f) });
            var zone = new PlayerZone(-1000f, -200f, -700f, 700f);
            var others = new List<SimVec2>(1);
            int checkedCount = 0;
            for (float x = -760f; x <= -440f; x += 40f)
            {
                for (float y = -160f; y <= 160f; y += 40f)
                {
                    var drop = new SimVec2(x, y);
                    SimVec2 start = PlacementRules.RelocateIfBlocked(map, drop, 0, zone.XMin, zone.XMax, zone.YMin,
                        zone.YMax, out _);
                    others.Clear();
                    others.Add(new SimVec2(start.X + 10f, start.Y)); // always overlapping → forces the ring search
                    bool found = FormationMath.ResolveNonOverlapping(start, others, 80f, zone, map, out SimVec2 placed);

                    Assert.IsTrue(found, $"({x},{y}) found a spot");
                    Assert.IsFalse(PlacementRules.IsBlocked(map, placed, 0), $"({x},{y}) → ({placed.X},{placed.Y}) blocked");
                    Assert.IsTrue(FormationMath.IsInZone(placed, zone), $"({x},{y}) in zone");
                    Assert.GreaterOrEqual(SimVec2.SqrDistance(placed, others[0]), 80f * 80f - 0.01f, $"({x},{y}) spacing");
                    checkedCount++;
                }
            }
            Assert.Greater(checkedCount, 50);

            // A blocked drop with no others is moved off it too (the drop itself is a candidate).
            Assert.IsTrue(FormationMath.ResolveNonOverlapping(new SimVec2(-600f, 0f), new List<SimVec2>(), 80f, zone, map,
                out SimVec2 lone));
            Assert.IsFalse(PlacementRules.IsBlocked(map, lone, 0));

            // No map → the old behaviour (drop as is when nothing overlaps).
            Assert.IsTrue(FormationMath.ResolveNonOverlapping(new SimVec2(-600f, 0f), new List<SimVec2>(), 80f, zone, null,
                out SimVec2 open));
            Assert.AreEqual(new SimVec2(-600f, 0f), open);
        }

        // ── MapLoader (§6.2: strict TryCreate before the prefab, MapId check) ──

        private sealed class FakeAssets : IAssetService
        {
            public int LoadCalls;
            public string LastKey;
            public GameObject Result;

            public void Load<T>(object key, Action<T> onLoaded) where T : Object
            {
                LoadCalls++;
                LastKey = key?.ToString();
                onLoaded?.Invoke(Result as T);
            }

            public bool TryGet<T>(object key, out T asset) where T : Object
            {
                asset = null;
                return false;
            }

            public void Preload(IReadOnlyList<object> keys, Action onComplete) => onComplete?.Invoke();
        }

        private static GameObject MapPrefab(string mapId, bool withAuthoring = true)
        {
            var go = new GameObject("MapPrefab_" + mapId);
            if (withAuthoring) MapAuthoringEditorUtil.Configure(go.AddComponent<MapAuthoring>(), mapId, mapId);
            return go;
        }

        private static MapLoadResult LoadOnce(FakeGameData data, FakeAssets assets, string debugMapId = null)
        {
            MapLoadResult result = null;
            int calls = 0;
            MapLoader.Load(data, assets, 11, debugMapId, r => { result = r; calls++; });
            Assert.AreEqual(1, calls, "callback exactly once");
            return result;
        }

        [Test]
        public void MapLoader_NoMaps_OpenMapWithoutLoad()
        {
            var assets = new FakeAssets();
            MapLoadResult r = LoadOnce(new FakeGameData(), assets);
            Assert.IsFalse(r.Failed);
            Assert.IsNull(r.Row);
            Assert.IsNull(r.Map);
            Assert.AreEqual(0, assets.LoadCalls);
        }

        [Test]
        public void MapLoader_InvalidObstacle_FailsBeforePrefabLoad()
        {
            var data = new FakeGameData();
            data.Add(Row("Forest", CircleObstacle(0f, 130f, 110f), CircleObstacle(0f, -130f, 0f))); // radius 0 = invalid
            var assets = new FakeAssets();

            MapLoadResult r = LoadOnce(data, assets);
            Assert.IsTrue(r.Failed, "✅S5: an invalid obstacle is a map-load failure (no open-map fallback)");
            Assert.IsNull(r.Map);
            Assert.AreEqual("Forest", r.Row.MapId);
            StringAssert.Contains("obstacle #1", r.Error);
            Assert.AreEqual(0, assets.LoadCalls, "the prefab is not loaded when the data is bad");
        }

        [Test]
        public void MapLoader_PrefabMissingOrMismatched_Fails()
        {
            var data = new FakeGameData();
            data.Add(Row("Forest", CircleObstacle(0f, 130f, 110f)));

            var missing = new FakeAssets { Result = null };
            Assert.IsTrue(LoadOnce(data, missing).Failed, "load failure");
            Assert.AreEqual(1, missing.LoadCalls);

            GameObject wrongId = MapPrefab("Fortress");
            GameObject noAuthoring = MapPrefab("Forest", withAuthoring: false);
            try
            {
                MapLoadResult r1 = LoadOnce(data, new FakeAssets { Result = wrongId });
                Assert.IsTrue(r1.Failed, "MapId mismatch");
                Assert.IsNull(r1.Map);
                Assert.IsTrue(LoadOnce(data, new FakeAssets { Result = noAuthoring }).Failed, "no MapAuthoring");
            }
            finally
            {
                Object.DestroyImmediate(wrongId);
                Object.DestroyImmediate(noAuthoring);
            }
        }

        [Test]
        public void MapLoader_Success_OneSimMapAndAddress()
        {
            var data = new FakeGameData();
            data.Add(Row("Forest", CircleObstacle(0f, 130f, 110f)));
            GameObject prefab = MapPrefab("Forest");
            try
            {
                var assets = new FakeAssets { Result = prefab };
                MapLoadResult r = LoadOnce(data, assets);
                Assert.IsFalse(r.Failed, r.Error);
                Assert.AreSame(prefab, r.Prefab);
                Assert.AreEqual("Maps/Forest", assets.LastKey);
                Assert.IsNotNull(r.Map);
                Assert.AreEqual("Forest", r.Map.MapId);
                Assert.AreEqual(1, r.Map.Shapes.Count);
                Assert.AreEqual(CombatTuning.DefaultArenaHalfX, r.Map.HalfX, "built with the same resolved tuning as Build");
            }
            finally
            {
                Object.DestroyImmediate(prefab);
            }
        }

        [Test]
        public void MapLoader_Choose_DebugMapId()
        {
            var data = new FakeGameData();
            data.Add(Row("Forest"), Row("Fortress"));

            Assert.AreEqual("Fortress", MapLoader.Choose(data, 11, "Fortress").MapId, "known debug id wins");
            Assert.AreEqual(MatchAssembler.PickMap(data, 11).MapId, MapLoader.Choose(data, 11, null).MapId, "empty = seeded");

            LogAssert.Expect(LogType.Warning, new Regex("Nowhere"));
            Assert.AreEqual(MatchAssembler.PickMap(data, 11).MapId, MapLoader.Choose(data, 11, "Nowhere").MapId,
                "unknown debug id → Warn + seeded pick");
        }

        // ── MatchLauncher: a failed / throwing map load sets MapLoadFailed (§6.2) ──

        [Test]
        public void Launcher_FailedLoadResult_SetsMapLoadFailed()
        {
            var data = new FakeGameData();
            data.Add(Row("Forest", CircleObstacle(0f, 130f, 110f)));
            GameObject wrongId = MapPrefab("Fortress"); // MapAuthoring.MapId differs from the picked row
            var go = new GameObject("TestLauncher");
            try
            {
                MapLoadResult result = LoadOnce(data, new FakeAssets { Result = wrongId });
                Assert.IsTrue(result.Failed);

                var launcher = go.AddComponent<MatchLauncher>();
                Assert.IsFalse(launcher.MapLoadFailed);
                LogAssert.Expect(LogType.Error, new Regex("map load failed"));
                Assert.IsFalse(launcher.TryApplyLoadedMap(result), "failed result → not ready");
                Assert.IsTrue(launcher.MapLoadFailed);
                Assert.IsNull(launcher.Map);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(wrongId);
            }
        }

        [Test]
        public void Launcher_ExceptionInMapSteps_SetsMapLoadFailed()
        {
            // A "successful" result whose Row is null → PlaceMap throws (NullReference) after Instantiate: the exception
            // must become a load failure, not escape (spec §6.2 "예외도 로드 실패").
            var prefab = new GameObject("MapPrefab_Throws");
            var go = new GameObject("TestLauncher");
            try
            {
                var launcher = go.AddComponent<MatchLauncher>();
                LogAssert.Expect(LogType.Error, new Regex("map load threw"));
                MapLoadResult bad = MapLoadResult.Success(null, EnemyRockMap(), prefab);
                Assert.IsFalse(launcher.TryApplyLoadedMap(bad));
                Assert.IsTrue(launcher.MapLoadFailed);
                Assert.IsNull(launcher.Map, "no half-applied map");
            }
            finally
            {
                GameObject mapRoot = GameObject.Find("MapRoot");
                if (mapRoot != null) Object.DestroyImmediate(mapRoot);
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(prefab);
            }
        }

        // ── §11 EnemyDeckLoadFailure_ReturnsToLobby (M6a, ✅M6-G) ──────────
        // Seam level (like the map failure above): BeginLoad = the Start sequence after the request; the lobby request
        // is the popup's single action (MatchEntry polls StartFailure — the Update poll itself is Play Mode).

        /// <summary>FakeGameData + the optional broken-table status (FakeGameData is sealed).</summary>
        private sealed class DeckStatusData : IGameDataProvider, IEnemyDeckTableStatus
        {
            public readonly FakeGameData Inner;
            public bool EnemyDeckTableBroken { get; set; }
            public DeckStatusData(FakeGameData inner) { Inner = inner; }
            public bool IsLoaded => Inner.IsLoaded;
            public T GetConstant<T>(string key, T fallback) => Inner.GetConstant(key, fallback);
            public IReadOnlyList<T> GetRows<T>() where T : class, ITableRow => Inner.GetRows<T>();
            public T GetById<T>(int id) where T : class, IIntKeyedRow => Inner.GetById<T>(id);
            public T GetByKey<T>(string key) where T : class, IStringKeyedRow => Inner.GetByKey<T>(key);
            public DefaultTacticData[] GetDefaultTactics(string classId) => Inner.GetDefaultTactics(classId);
            public MatchRewardData GetMatchReward(string pvpMode, string outcome) => Inner.GetMatchReward(pvpMode, outcome);
            public IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId) => Inner.GetGachaBannerChars(bannerId);
        }

        // Runs the start sequence on a fresh launcher; asserts the enemy-deck failure path: no map pick / prefab load,
        // no map, StartFailure = EnemyDeck (= MapLoadFailed for MatchEntry), so Formation is never entered.
        private static void AssertDeckStartFails(IGameDataProvider data, string logPattern)
        {
            var go = new GameObject("TestLauncher");
            try
            {
                var launcher = go.AddComponent<MatchLauncher>();
                var assets = new FakeAssets();
                LogAssert.Expect(LogType.Error, new Regex(logPattern));
                launcher.BeginLoad(data, assets, 5, null);

                Assert.AreEqual(MatchStartFailure.EnemyDeck, launcher.StartFailure);
                Assert.IsTrue(launcher.MapLoadFailed, "MatchEntry reads the same flag");
                Assert.AreEqual(0, assets.LoadCalls, "no map pick / prefab load");
                Assert.IsNull(launcher.Map);
                Assert.IsFalse(launcher.BattleStarted);

                // First reason wins: a later map failure does not overwrite it.
                LogAssert.Expect(LogType.Error, new Regex("map load failed"));
                launcher.TryApplyLoadedMap(MapLoadResult.Failure(null, "late"));
                Assert.AreEqual(MatchStartFailure.EnemyDeck, launcher.StartFailure);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void EnemyDeckLoadFailure_ReturnsToLobby()
        {
            // 1) Broken table (missing / unreadable / duplicate Id — the provider's flag, BundledJsonProviderTests).
            var broken = new DeckStatusData(DataWithCharacter()) { EnemyDeckTableBroken = true };
            broken.Inner.Add(Row("Forest"));
            AssertDeckStartFails(broken, "enemy deck - .*missing / unreadable");

            // 2) The picked deck selects 0 heroes: lineup ids not in Heroes / no Deck / empty lineup.
            FakeGameData noHeroes = DataWithCharacter();
            noHeroes.Add(Row("Forest"));
            EnemyDeckData deck = Preset(noHeroes, 7, 500f, 0f, 500f, 100f);
            deck.Heroes.Clear();
            noHeroes.Add(deck);
            AssertDeckStartFails(noHeroes, "enemy deck 7 .*0 heroes");

            deck.Deck = null;
            AssertDeckStartFails(noHeroes, "enemy deck 7 .*0 heroes");

            deck.Deck = new DeckPresetData { Heroes = new List<LineupEntryData>() };
            AssertDeckStartFails(noHeroes, "enemy deck 7 .*0 heroes");

            // 3) Not failures: a valid table with 0 rows (mirror fallback), and a normal deck.
            Assert.IsNull(MatchLauncher.EnemyDeckStartProblem(DataWithCharacter(), 5, out int none), "0 rows → mirror");
            Assert.AreEqual(0, none);
            Assert.IsNull(MatchLauncher.EnemyDeckStartProblem(
                new DeckStatusData(DataWithCharacter()) { EnemyDeckTableBroken = false }, 5, out _));
            FakeGameData ok = DataWithCharacter();
            ok.Add(Preset(ok, 1, 500f, 0f, 500f, 100f));
            Assert.IsNull(MatchLauncher.EnemyDeckStartProblem(ok, 5, out int okId));
            Assert.AreEqual(1, okId);

            // 4) The popup: "매치 준비 실패" text, one button, OK → the lobby request exactly once.
            var layer = new VisualElement();
            var modals = new ModalLayer(layer, BuildConfirmRoot);
            int lobby = 0;
            Assert.IsTrue(MatchEntry.ShowStartFailurePopup(modals, MatchStartFailure.EnemyDeck, () => lobby++));
            // Literals (spec §10.2 / §6.5 ✅M6-G), not the production constants.
            Assert.AreEqual("매치 준비 실패", layer.Q<Label>("confirm-title").text);
            Assert.AreEqual("적 덱을 불러오지 못했습니다", layer.Q<Label>("confirm-body").text);
            Assert.AreEqual("로비로", layer.Q<Button>("confirm-ok").text);
            Assert.IsTrue(modals.Current.IsSingleButton);
            modals.Current.Confirm();
            Assert.AreEqual(1, lobby, "lobby requested once");
            Assert.IsFalse(modals.HasModal);

            // Map reason keeps the map text.
            Assert.IsTrue(MatchEntry.ShowStartFailurePopup(modals, MatchStartFailure.Map, () => lobby++));
            Assert.AreEqual("맵 로드 실패", layer.Q<Label>("confirm-title").text);
            modals.Current.Confirm();
        }

        [Test]
        public void Launcher_OpenMapResult_IsReady_NotFailed()
        {
            var go = new GameObject("TestLauncher");
            try
            {
                var launcher = go.AddComponent<MatchLauncher>();
                Assert.IsTrue(launcher.TryApplyLoadedMap(MapLoadResult.OpenMap()));
                Assert.IsFalse(launcher.MapLoadFailed);
                Assert.IsNull(launcher.Map);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ── Mirror fallback enemies are relocated too (§6.4 ✅M5a-Q6) ─────

        [Test]
        public void Assembler_MirrorFallbackEnemy_MovedOffBlockedCell()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider(); // no EnemyDeck rows → BuildMirrorFallback
            HeroCollection heroes = MetaUiTestSupport.Collection(("war", MetaUiTestSupport.WarriorCharId));
            var lineup = new List<LineupEntryData> { new LineupEntryData { HeroId = "war", PosX = -500f, PosY = 0f } };
            // One hero → the mirror enemy stands at (200, 0) (−PlayerZone.XMax, zone centre). Rock right on it.
            SimMap map = new SimMap("Rock", 1100f, 700f, 50f, 40f, new[] { MapGridTests.Circle(200f, 0f, 30f) });

            MatchSetup open = MatchAssembler.Build(data, heroes, lineup, 1, Cfg());
            Assert.AreEqual("Mirror_0", open.Team1[0].HeroId, "mirror fallback path");
            Assert.AreEqual(new SimVec2(200f, 0f), open.Team1[0].Position, "no map → not moved");

            MatchSetup blocked = MatchAssembler.Build(data, heroes, lineup, 1, Cfg(), map: map);
            HeroCombatant enemy = blocked.Team1[0];
            Assert.AreEqual("Mirror_0", enemy.HeroId);
            Assert.IsTrue(PlacementRules.IsBlocked(map, new SimVec2(200f, 0f), 1), "precondition: the mirror spot is blocked");
            Assert.AreNotEqual(new SimVec2(200f, 0f), enemy.Position, "moved");
            Assert.IsFalse(PlacementRules.IsBlocked(map, enemy.Position, 1), "off the blocked cells");
            Assert.IsTrue(enemy.Position.X >= 200f && enemy.Position.X <= 1000f, "inside the enemy zone");
        }

        // ── FormationScreen preset-load relocation (§6.4 ✅M5a-Q5, 리뷰(a)4) ──
        // Seam level: the full screen needs UXML + a panel; the load-time rule is the static helpers below.
        // GAP: that LoadPreset → LoadDraft calls RelocateBlockedPlacements on every tab load is not asserted (screen-only).

        [Test]
        public void FormationScreen_RelocateOnLoad_SetupWithObstacleMapOnly()
        {
            SimMap rock = EnemyRockMap();
            SimMap flat = new SimMap("Flat", 1100f, 700f, 50f, 40f, new MapShape[0]);

            Assert.IsTrue(FormationScreen.ShouldRelocateOnLoad(FormationMode.Setup, rock), "Setup + obstacle map");
            Assert.IsFalse(FormationScreen.ShouldRelocateOnLoad(FormationMode.DeckEdit, rock), "DeckEdit never relocates on load");
            Assert.IsFalse(FormationScreen.ShouldRelocateOnLoad(FormationMode.TacticEdit, rock), "TacticEdit never relocates on load");
            Assert.IsFalse(FormationScreen.ShouldRelocateOnLoad(FormationMode.Setup, null), "open map (no SimMap)");
            Assert.IsFalse(FormationScreen.ShouldRelocateOnLoad(FormationMode.Setup, flat), "map without obstacles");
        }

        [Test]
        public void FormationScreen_RelocatePresetPoint_ClampsToZoneBeforeBlockedCheck()
        {
            var zone = new PlayerZone(-1000f, -200f, -700f, 700f);
            // Rock on the zone's right edge (−200, 0): the coordinate (100, 0) is outside the zone and FREE as written,
            // but its pulled-in point (−200, 0) is blocked → it must be relocated (clamp first, then judge).
            var map = new SimMap("Edge", 1100f, 700f, 50f, 40f, new[] { MapGridTests.Circle(-200f, 0f, 30f) });
            var others = new List<SimVec2>();

            var raw = new SimVec2(100f, 0f);
            Assert.IsFalse(PlacementRules.IsBlocked(map, raw, 0), "precondition: free before the pull-in");
            SimVec2 placed = FormationScreen.RelocatePresetPoint(map, zone, 80f, others, raw);
            Assert.AreNotEqual(raw, placed, "relocated although the raw coordinate was free");
            Assert.IsTrue(FormationMath.IsInZone(placed, zone), "result inside the zone");
            Assert.IsFalse(PlacementRules.IsBlocked(map, placed, 0), "result not blocked");

            // In-zone blocked coordinate → relocated; in-zone free coordinate → untouched.
            SimVec2 blocked = FormationScreen.RelocatePresetPoint(map, zone, 80f, others, new SimVec2(-200f, 0f));
            Assert.IsFalse(PlacementRules.IsBlocked(map, blocked, 0));
            var free = new SimVec2(-800f, 300f);
            Assert.AreEqual(free, FormationScreen.RelocatePresetPoint(map, zone, 80f, others, free));
        }

        // ── ConfirmPopup one-button mode + the failure popup (§6.2) ──────

        private static VisualElement BuildConfirmRoot()
        {
            var root = new VisualElement();
            root.Add(new Label { name = "confirm-title" });
            root.Add(new Label { name = "confirm-body" });
            root.Add(new Button { name = "confirm-ok" });
            root.Add(new Button { name = "confirm-cancel" });
            return root;
        }

        [Test]
        public void ConfirmPopup_SingleButton_HidesCancel_BackIsOk()
        {
            int ok = 0, cancel = 0, closed = 0;
            VisualElement root = BuildConfirmRoot();
            var popup = new ConfirmPopup(root, "t", "b", "로비로", null, () => ok++, () => cancel++, _ => closed++);

            Assert.IsTrue(popup.IsSingleButton);
            Assert.AreEqual(DisplayStyle.None, root.Q<Button>("confirm-cancel").style.display.value);
            Assert.IsTrue(popup.OnBackRequested());
            popup.OnBackRequested();

            Assert.AreEqual(1, ok, "back = OK, once");
            Assert.AreEqual(0, cancel);
            Assert.AreEqual(1, closed);
            popup.Dispose();

            // Two-button popups keep back = cancel and a visible cancel button.
            int ok2 = 0, cancel2 = 0;
            VisualElement root2 = BuildConfirmRoot();
            var two = new ConfirmPopup(root2, "t", "b", "ok", "no", () => ok2++, () => cancel2++, null);
            Assert.IsFalse(two.IsSingleButton);
            Assert.AreNotEqual(DisplayStyle.None, root2.Q<Button>("confirm-cancel").style.display.value);
            two.OnBackRequested();
            Assert.AreEqual(0, ok2);
            Assert.AreEqual(1, cancel2);
            two.Dispose();
        }

        [Test]
        public void MapLoadFailurePopup_OkOrBack_ReturnsToLobbyOnce()
        {
            var layer = new VisualElement();
            var modals = new ModalLayer(layer, BuildConfirmRoot);
            int lobby = 0;

            Assert.IsTrue(MatchEntry.ShowMapLoadFailurePopup(modals, () => lobby++));
            // Literals (spec §6.2 ✅M5a-Q2), not the production constants.
            Assert.AreEqual("맵 로드 실패", layer.Q<Label>("confirm-title").text);
            Assert.AreEqual("맵을 불러오지 못했습니다", layer.Q<Label>("confirm-body").text);
            Assert.AreEqual("로비로", layer.Q<Button>("confirm-ok").text);
            Assert.IsTrue(modals.Current.IsSingleButton, "single button");
            Assert.AreEqual(DisplayStyle.None, layer.Q<Button>("confirm-cancel").style.display.value);
            Assert.AreEqual(0, lobby, "nothing runs before OK");
            modals.Current.Confirm();
            Assert.AreEqual(1, lobby, "OK runs toLobby once");
            Assert.IsFalse(modals.HasModal);

            Assert.IsTrue(MatchEntry.ShowMapLoadFailurePopup(modals, () => lobby++));
            Assert.IsTrue(modals.TryHandleBack(), "Back/Esc");
            Assert.AreEqual(2, lobby, "back = [로비로]");
            Assert.IsFalse(MatchEntry.ShowMapLoadFailurePopup(null, () => lobby++), "no modal layer → false (caller falls back)");
        }
    }
}
