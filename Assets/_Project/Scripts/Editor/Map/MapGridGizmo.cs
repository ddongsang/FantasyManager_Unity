using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Match;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// Scene-view overlay for the map prefab open in Prefab Mode (map-terrain §5.3): the arena rectangle, both
    /// deployment zones, the BLOCKED nav cells (translucent red) and the inflated obstacle outlines. The numbers come
    /// from the sim itself — the footprints are extracted + mirror-snapped exactly like an export and built into a
    /// <see cref="SimMap"/> (<see cref="NavGrid"/>), so what you see is what the sim blocks.
    /// Toggle: menu <c>FantasyManager/Map/Show Nav Grid</c> (persisted in EditorPrefs). The sim data is recomputed at
    /// most every <see cref="RefreshSeconds"/> while the stage is open, not per repaint.
    /// </summary>
    [InitializeOnLoad]
    public static class MapGridGizmo
    {
        private const string PrefKey = "FantasyManager.Map.ShowNavGrid";
        private const string MenuPath = "FantasyManager/Map/Show Nav Grid";
        private const double RefreshSeconds = 0.25;

        private static readonly Color ArenaColor = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color PlayerZoneColor = new Color(0.2f, 0.6f, 1f, 0.9f);
        private static readonly Color EnemyZoneColor = new Color(1f, 0.6f, 0.2f, 0.9f);
        private static readonly Color BlockedFill = new Color(1f, 0.1f, 0.1f, 0.25f);
        private static readonly Color InflatedColor = new Color(1f, 0.3f, 0.3f, 0.95f);
        private const float Y = 0.02f; // draw just above the floor

        private static SimMap _map;
        private static MapTuningInfo _tuning;
        private static double _nextRefresh;
        private static string _cachedPath;

        static MapGridGizmo()
        {
            SceneView.duringSceneGui -= OnSceneGui;
            SceneView.duringSceneGui += OnSceneGui;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
        }

        private static void OnBeforeAssemblyReload()
        {
            SceneView.duringSceneGui -= OnSceneGui;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
        }

        private static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, true);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        [MenuItem(MenuPath)]
        private static void Toggle()
        {
            Enabled = !Enabled;
            SceneView.RepaintAll();
        }

        [MenuItem(MenuPath, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }

        private static void OnSceneGui(SceneView view)
        {
            if (!Enabled) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;

            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage == null || stage.prefabContentsRoot == null || stage.prefabContentsRoot.GetComponent<MapAuthoring>() == null)
            {
                _map = null;
                _cachedPath = null;
                return;
            }

            Refresh(stage);
            if (_tuning == null) return;

            DrawArenaAndZones();
            if (_map != null) DrawBlocked(_map);
        }

        private static void Refresh(PrefabStage stage)
        {
            double now = EditorApplication.timeSinceStartup;
            if (_tuning != null && stage.assetPath == _cachedPath && now < _nextRefresh) return;
            _nextRefresh = now + RefreshSeconds;
            _cachedPath = stage.assetPath;

            _tuning = MapTuningReader.Load();
            MapPrefabInfo info = MapSourceCollector.ReadMapRoot(stage.prefabContentsRoot, stage.assetPath);
            _map = null;
            if (info == null) return;

            // Strict build: an invalid footprint leaves no grid (the validator / Console explain why on export).
            var data = new MapData { MapId = info.MapId, Obstacles = info.Obstacles };
            if (MapFactory.TryCreate(data, _tuning.Combat, out SimMap map, out _)) _map = map;
        }

        private static Vector3 ToWorld(float simX, float simY) =>
            new Vector3(simX, 0f, simY) * MapShapeExtractor.SimToWorldScale + Vector3.up * Y;

        private static void DrawRect(float xMin, float xMax, float yMin, float yMax, Color color)
        {
            Handles.color = color;
            var corners = new[] { ToWorld(xMin, yMin), ToWorld(xMax, yMin), ToWorld(xMax, yMax), ToWorld(xMin, yMax), ToWorld(xMin, yMin) };
            Handles.DrawAAPolyLine(3f, corners);
        }

        private static void DrawArenaAndZones()
        {
            float hx = MapFactory.ResolveArenaHalfX(_tuning.Combat);
            float hy = MapFactory.ResolveArenaHalfY(_tuning.Combat);
            DrawRect(-hx, hx, -hy, hy, ArenaColor);

            MapZoneRect p = _tuning.PlayerZone;
            MapZoneRect e = p.Mirrored;
            DrawRect(Math.Min(p.XMin, p.XMax), Math.Max(p.XMin, p.XMax), Math.Min(p.YMin, p.YMax), Math.Max(p.YMin, p.YMax), PlayerZoneColor);
            DrawRect(Math.Min(e.XMin, e.XMax), Math.Max(e.XMin, e.XMax), Math.Min(e.YMin, e.YMax), Math.Max(e.YMin, e.YMax), EnemyZoneColor);
        }

        private static void DrawBlocked(SimMap map)
        {
            NavGrid grid = map.Grid;
            float half = grid.CellSize * 0.5f;
            Handles.color = BlockedFill;
            for (int j = 0; j < grid.Height; j++)
            {
                for (int i = 0; i < grid.Width; i++)
                {
                    if (!grid.IsBlocked(i, j)) continue;
                    SimVec2 c = grid.CellCenter(i, j);
                    var quad = new[]
                    {
                        ToWorld(c.X - half, c.Y - half), ToWorld(c.X + half, c.Y - half),
                        ToWorld(c.X + half, c.Y + half), ToWorld(c.X - half, c.Y + half),
                    };
                    Handles.DrawSolidRectangleWithOutline(quad, BlockedFill, new Color(1f, 0.1f, 0.1f, 0.5f));
                }
            }

            Handles.color = InflatedColor;
            IReadOnlyList<MapShape> shapes = map.Shapes;
            for (int s = 0; s < shapes.Count; s++) DrawInflated(shapes[s], map.HeroRadius);
        }

        // Inflated outline = the shape grown by R: a circle of r + R; a polygon's edges pushed out by R joined by arcs at the vertices.
        private static void DrawInflated(MapShape shape, float r)
        {
            if (shape.Kind == MapShapeKind.Circle)
            {
                Handles.DrawWireDisc(ToWorld(shape.CenterX, shape.CenterY), Vector3.up, (shape.Radius + r) * MapShapeExtractor.SimToWorldScale);
                return;
            }

            int n = shape.PointCount;
            for (int k = 0; k < n; k++)
            {
                int k1 = (k + 1) % n;
                int kPrev = (k + n - 1) % n;

                Vector2 a = new Vector2(shape.PointX(k), shape.PointY(k));
                Vector2 b = new Vector2(shape.PointX(k1), shape.PointY(k1));
                Vector2 pPrev = new Vector2(shape.PointX(kPrev), shape.PointY(kPrev));

                Vector2 nOut = OutwardNormal(a, b);      // edge k
                Vector2 nPrev = OutwardNormal(pPrev, a); // edge k−1 (ends at this vertex)

                // Offset edge k.
                Handles.DrawLine(ToWorld(a.x + nOut.x * r, a.y + nOut.y * r), ToWorld(b.x + nOut.x * r, b.y + nOut.y * r));

                // Arc around vertex k, from the previous edge's normal to this edge's normal (convex → turns the same way each vertex).
                Vector3 from = new Vector3(nPrev.x, 0f, nPrev.y);
                Vector3 to = new Vector3(nOut.x, 0f, nOut.y);
                float angle = Vector3.SignedAngle(from, to, Vector3.up);
                if (Mathf.Abs(angle) > 0.01f)
                    Handles.DrawWireArc(ToWorld(a.x, a.y), Vector3.up, from, angle, r * MapShapeExtractor.SimToWorldScale);
            }
        }

        // CCW polygon: outward normal = right-hand normal of the edge direction (ey, −ex).
        private static Vector2 OutwardNormal(Vector2 a, Vector2 b)
        {
            Vector2 e = b - a;
            float len = e.magnitude;
            return len > 0f ? new Vector2(e.y / len, -e.x / len) : Vector2.zero;
        }
    }
}
