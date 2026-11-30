using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Match;
using FantasyManager.Meta;
using FantasyManager.UI;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// map-terrain M4b (§7) — the pure logic behind the waypoint editing screen: FormationDraft waypoint edits (dirty,
    /// ② → ① shift, max 2), the pick-mode state machine (K3 continue at ②, 2-point auto finish, "지우고 다시 찍기"),
    /// the marker token id, the route line shape (RoutePathPreview, same search as the sim) and the battle trail (K5).
    /// Visual MonoBehaviours (marker / line views, overlay, battle view) are not covered here.
    /// </summary>
    public class WaypointEditTests
    {
        private static FormationDraft DraftWith(params string[] heroIds)
        {
            var preset = new DeckPresetData { InUse = true };
            for (int i = 0; i < heroIds.Length; i++)
            {
                preset.Heroes.Add(new LineupEntryData { HeroId = heroIds[i], PosX = -300f, PosY = i * 100f });
            }
            return new FormationDraft(preset);
        }

        // ── FormationDraft waypoint edits ────────────────────────────────

        [Test]
        public void Draft_AddWaypoint_MaxTwo_SetsDirty()
        {
            FormationDraft d = DraftWith("h1");
            Assert.IsFalse(d.IsDirty);

            Assert.IsTrue(d.AddWaypoint("h1", 10f, 20f));
            Assert.IsTrue(d.IsDirty);
            Assert.IsTrue(d.AddWaypoint("h1", 30f, 40f));
            Assert.AreEqual(2, d.WaypointCountOf("h1"));

            d.MarkClean();
            Assert.IsFalse(d.AddWaypoint("h1", 50f, 60f), "3rd point refused");
            Assert.IsFalse(d.IsDirty, "a refused edit does not dirty");
            Assert.IsFalse(d.AddWaypoint("nobody", 1f, 1f), "hero not in the lineup");
            Assert.AreEqual(10f, d.WaypointsOf("h1")[0].X);
            Assert.AreEqual(40f, d.WaypointsOf("h1")[1].Y);
        }

        [Test]
        public void Draft_RemoveWaypoint_FirstShiftsSecondDown()
        {
            FormationDraft d = DraftWith("h1");
            d.AddWaypoint("h1", 10f, 20f);
            d.AddWaypoint("h1", 30f, 40f);
            d.MarkClean();

            Assert.IsTrue(d.RemoveWaypoint("h1", 0));
            Assert.IsTrue(d.IsDirty);
            Assert.AreEqual(1, d.WaypointCountOf("h1"));
            Assert.AreEqual(30f, d.WaypointsOf("h1")[0].X, "② became ①");

            d.MarkClean();
            Assert.IsFalse(d.RemoveWaypoint("h1", 5), "bad index = no change");
            Assert.IsFalse(d.IsDirty);
        }

        [Test]
        public void Draft_MoveAndClear()
        {
            FormationDraft d = DraftWith("h1");
            d.AddWaypoint("h1", 10f, 20f);
            d.MarkClean();

            Assert.IsTrue(d.MoveWaypoint("h1", 0, 99f, 98f));
            Assert.IsTrue(d.IsDirty);
            Assert.AreEqual(99f, d.WaypointsOf("h1")[0].X);
            Assert.IsFalse(d.MoveWaypoint("h1", 1, 0f, 0f), "no second point");

            d.MarkClean();
            Assert.IsTrue(d.ClearWaypoints("h1"));
            Assert.AreEqual(0, d.WaypointCountOf("h1"));
            Assert.IsTrue(d.IsDirty);

            d.MarkClean();
            Assert.IsFalse(d.ClearWaypoints("h1"), "already empty = no change, not dirty");
            Assert.IsFalse(d.IsDirty);
        }

        [Test]
        public void Draft_OldSaveNullWaypoints_IsEmptyList_AndAddWorks()
        {
            var preset = new DeckPresetData { InUse = true };
            preset.Heroes.Add(new LineupEntryData { HeroId = "old", Waypoints = null });
            var d = new FormationDraft(preset);

            Assert.AreEqual(0, d.WaypointCountOf("old"));
            Assert.IsTrue(d.AddWaypoint("old", 1f, 2f));
            Assert.AreEqual(1, d.ToPreset().Heroes[0].Waypoints.Count, "the deep copy carries the points");
        }

        // ── Pick mode ────────────────────────────────────────────────────

        [Test]
        public void PickMode_FromZero_PlacesTwoThenEndsByItself()
        {
            FormationDraft d = DraftWith("h1");
            var pick = new WaypointPickMode();

            Assert.IsTrue(pick.Begin(d, "h1", out bool deleted));
            Assert.IsFalse(deleted);
            Assert.IsTrue(pick.Active);
            Assert.AreEqual("h1", pick.HeroId);

            Assert.IsTrue(pick.Place(d, 1f, 1f));
            Assert.IsTrue(pick.Active, "one point: still picking ②");
            Assert.IsTrue(pick.Place(d, 2f, 2f));
            Assert.IsFalse(pick.Active, "2 points = auto finish");
            Assert.IsNull(pick.HeroId);
            Assert.AreEqual(2, d.WaypointCountOf("h1"));
            Assert.IsFalse(pick.Place(d, 3f, 3f), "not active any more");
        }

        [Test]
        public void PickMode_OnePoint_ContinuesAtSecond()
        {
            FormationDraft d = DraftWith("h1");
            d.AddWaypoint("h1", 5f, 5f);
            var pick = new WaypointPickMode();

            Assert.IsTrue(pick.Begin(d, "h1", out bool deleted));
            Assert.IsFalse(deleted, "1 point is kept (K3)");
            Assert.AreEqual(1, d.WaypointCountOf("h1"));
            Assert.IsTrue(pick.Place(d, 6f, 6f));
            Assert.IsFalse(pick.Active);
            Assert.AreEqual(6f, d.WaypointsOf("h1")[1].X);
        }

        [Test]
        public void PickMode_TwoPoints_BeginDeletesBoth_ThenFromFirst()
        {
            FormationDraft d = DraftWith("h1");
            d.AddWaypoint("h1", 5f, 5f);
            d.AddWaypoint("h1", 6f, 6f);
            d.MarkClean();
            var pick = new WaypointPickMode();

            Assert.IsTrue(pick.Begin(d, "h1", out bool deleted));
            Assert.IsTrue(deleted);
            Assert.IsTrue(d.IsDirty);
            Assert.AreEqual(0, d.WaypointCountOf("h1"));
            Assert.IsTrue(pick.Active);
        }

        [Test]
        public void PickMode_UnknownHero_StaysOff()
        {
            FormationDraft d = DraftWith("h1");
            var pick = new WaypointPickMode();

            Assert.IsFalse(pick.Begin(d, "ghost", out _));
            Assert.IsFalse(pick.Active);
            Assert.IsFalse(pick.Begin(d, null, out _));
            Assert.IsFalse(pick.Begin(null, "h1", out _));
        }

        [Test]
        public void PickMode_HeroLeavesLineup_PlaceFailsWithoutChange()
        {
            FormationDraft d = DraftWith("h1", "h2");
            var pick = new WaypointPickMode();
            pick.Begin(d, "h1", out _);
            d.Remove("h1");

            Assert.IsFalse(pick.Place(d, 1f, 1f));
            Assert.AreEqual(1, d.Count);
        }

        [Test]
        public void PickMode_Texts_FollowTheNextNumberAndCount()
        {
            Assert.AreEqual("경로 찍기", WaypointPickMode.ButtonLabel(0));
            Assert.AreEqual("경로 찍기", WaypointPickMode.ButtonLabel(1), "1 point: the button stays 경로 찍기 (K3)");
            Assert.AreEqual("지우고 다시 찍기", WaypointPickMode.ButtonLabel(2));

            Assert.AreEqual("땅을 눌러 경유 지점 ①을 찍으세요 · Esc/우클릭 = 끝내기", WaypointPickMode.Hint(0, touch: false));
            Assert.AreEqual("땅을 눌러 경유 지점 ②를 찍으세요 · Esc/우클릭 = 끝내기", WaypointPickMode.Hint(1, touch: false));
            Assert.AreEqual("땅을 눌러 경유 지점 ①을 찍으세요 · 다른 영웅 탭 = 끝내기", WaypointPickMode.Hint(0, touch: true));
            Assert.AreEqual("땅을 눌러 경유 지점 ②를 찍으세요 · 다른 영웅 탭 = 끝내기", WaypointPickMode.Hint(1, touch: true));
        }

        // ── Marker token id ──────────────────────────────────────────────

        [Test]
        public void TokenId_RoundTrips_AndTolerantOfColonInHeroId()
        {
            string id = WaypointTokenId.Make("hero:7", 1);
            Assert.IsTrue(WaypointTokenId.IsMarker(id));
            Assert.IsTrue(WaypointTokenId.TryParse(id, out string hero, out int index));
            Assert.AreEqual("hero:7", hero);
            Assert.AreEqual(1, index);

            Assert.IsFalse(WaypointTokenId.IsMarker("w1"));
            Assert.IsFalse(WaypointTokenId.IsMarker(null));
            Assert.IsFalse(WaypointTokenId.TryParse("wp:x:hero", out _, out _));
            Assert.IsFalse(WaypointTokenId.TryParse("wp:1", out _, out _));
            Assert.IsFalse(WaypointTokenId.TryParse("plain", out string h, out int i) || h != null || i != -1);
        }

        // ── Route line shape (§7.3) ──────────────────────────────────────

        private static SimMap RockMap() =>
            new SimMap("Rock", CombatTuning.DefaultArenaHalfX, CombatTuning.DefaultArenaHalfY,
                CombatTuning.DefaultNavCellSize, CombatTuning.DefaultHeroRadius,
                new[] { MapGridTests.Circle(0f, 0f, 100f) });

        [Test]
        public void RoutePreview_OpenMap_IsStraightThroughTheGoals()
        {
            var preview = new RoutePathPreview(null);
            var goals = new List<SimVec2> { new SimVec2(100f, 0f), new SimVec2(100f, 200f) };
            var path = new List<SimVec2>();

            preview.Build(new SimVec2(-300f, 0f), goals, 0, 0, path);

            Assert.IsFalse(preview.HasObstacles);
            Assert.AreEqual(3, path.Count);
            Assert.AreEqual(new SimVec2(-300f, 0f), path[0]);
            Assert.AreEqual(new SimVec2(100f, 0f), path[1]);
            Assert.AreEqual(new SimVec2(100f, 200f), path[2]);

            preview.Build(new SimVec2(-300f, 0f), goals, 1, 0, path); // remaining points only (battle)
            Assert.AreEqual(2, path.Count);
            Assert.AreEqual(new SimVec2(100f, 200f), path[1]);

            preview.Build(new SimVec2(1f, 2f), null, 0, 0, path);
            Assert.AreEqual(1, path.Count, "no goals = just the start");
        }

        [Test]
        public void RoutePreview_ObstacleMap_BendsAroundTheRock_SameSearchAsTheSim()
        {
            SimMap map = RockMap();
            var preview = new RoutePathPreview(map);
            var start = new SimVec2(-600f, 0f);
            var goal = new SimVec2(600f, 0f);
            Assert.IsFalse(map.Grid.IsSegmentClear(start, goal, 0), "precondition: the rock blocks the straight line");

            var path = new List<SimVec2>();
            int searchesBefore = map.Pathfinder.SearchCount;
            preview.Build(start, new List<SimVec2> { goal }, 0, 0, path);

            Assert.IsTrue(preview.HasObstacles);
            Assert.GreaterOrEqual(path.Count, 3, "start + at least one corner + goal");
            Assert.AreEqual(start, path[0]);
            Assert.AreEqual(goal, path[path.Count - 1], "the last corner is the real goal");
            Assert.AreEqual(searchesBefore, map.Pathfinder.SearchCount, "the sim's own pathfinder is not touched");
            for (int k = 1; k < path.Count - 1; k++) // every inner corner is a free cell centre, outside the rock
            {
                Assert.Greater(SimVec2.SqrDistance(path[k], new SimVec2(0f, 0f)), 100f * 100f, $"corner {k} clears the rock");
            }
        }

        // ── Battle trail (§7.4, K5) ──────────────────────────────────────

        [Test]
        public void RouteTrail_FirstVertexFollowsHero_PassedCornersDrop()
        {
            var trail = new RouteTrail();
            trail.Reset(new List<SimVec2> { new SimVec2(0f, 0f), new SimVec2(100f, 0f), new SimVec2(100f, 100f) });
            var line = new List<SimVec2>();

            trail.Write(new SimVec2(50f, 0f), line);
            Assert.AreEqual(3, line.Count);
            Assert.AreEqual(new SimVec2(50f, 0f), line[0], "first vertex = the hero");
            Assert.AreEqual(new SimVec2(100f, 0f), line[1]);

            trail.Write(new SimVec2(100f, 40f), line); // past the corner
            Assert.AreEqual(2, line.Count);
            Assert.AreEqual(new SimVec2(100f, 40f), line[0]);
            Assert.AreEqual(new SimVec2(100f, 100f), line[1]);

            trail.Write(new SimVec2(60f, 0f), line); // never goes back to a passed corner
            Assert.AreEqual(2, line.Count);
        }

        [Test]
        public void RouteTrail_HeroOnTheCorner_DropsIt_AndBeforeReset_IsJustThePosition()
        {
            var trail = new RouteTrail();
            var line = new List<SimVec2>();
            trail.Write(new SimVec2(3f, 4f), line);
            Assert.AreEqual(1, line.Count);

            trail.Reset(new List<SimVec2> { new SimVec2(0f, 0f), new SimVec2(100f, 0f), new SimVec2(100f, 100f) });
            trail.Write(new SimVec2(100f, 0f), line);
            Assert.AreEqual(2, line.Count);
            Assert.AreEqual(new SimVec2(100f, 100f), line[1]);
        }
    }
}
