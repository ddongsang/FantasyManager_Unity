using System;
using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.Editor.Map;
using FantasyManager.Match;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>Shared builders for the M2 map-tool tests (map-terrain §11): obstacle DTOs, a valid fake validator input, in-memory map hierarchies.</summary>
    internal static class MapToolTestSupport
    {
        public const string ForestPath = "Assets/_Project/Art/Maps/Forest.prefab";

        public static MapObstacleData Circle(float cx, float cy, float r) => new MapObstacleData
        {
            Shape = MapObstacleData.ShapeCircle,
            Points = new List<float>(),
            CX = cx,
            CY = cy,
            Radius = r,
        };

        public static MapObstacleData Poly(params float[] xy) => new MapObstacleData
        {
            Shape = MapObstacleData.ShapePolygon,
            Points = new List<float>(xy),
        };

        /// <summary>A map "Forest" with one mirrored circle pair — passes every §8.1 rule on the default tuning.</summary>
        public static MapPrefabInfo ValidMap(string mapId = "Forest", string path = ForestPath)
        {
            var map = new MapPrefabInfo { PrefabPath = path, MapId = mapId, DisplayName = mapId };
            map.Obstacles.Add(Circle(-450f, 380f, 70f));
            map.Obstacles.Add(Circle(450f, 380f, 70f));
            return map;
        }

        public static MapValidationInput InputFor(params MapPrefabInfo[] maps)
        {
            var input = new MapValidationInput { AddressablesAvailable = true, TableRows = new List<MapData>() };
            foreach (MapPrefabInfo m in maps)
            {
                input.Maps.Add(m);
                input.Addresses.Add(new AddressEntryInfo { Address = MapAuthoring.AddressFor(m.MapId), AssetPath = m.PrefabPath });
                input.TableRows.Add(new MapData
                {
                    MapId = m.MapId,
                    DisplayName = m.DisplayName,
                    PrefabAddress = MapAuthoring.AddressFor(m.MapId),
                    Obstacles = m.Obstacles,
                });
            }
            return input;
        }

        public static MapCollection CollectionFor(params MapPrefabInfo[] maps)
        {
            MapValidationInput input = InputFor(maps);
            var c = new MapCollection { AddressablesAvailable = true };
            c.Maps.AddRange(input.Maps);
            c.Addresses.AddRange(input.Addresses);
            return c;
        }

        public static List<string> ErrorsOf(MapValidationInput input)
        {
            var list = new List<string>();
            foreach (DataIssue i in MapValidator.Validate(input)) if (i.IsError) list.Add(i.Message);
            return list;
        }

        public static List<string> WarningsOf(MapValidationInput input)
        {
            var list = new List<string>();
            foreach (DataIssue i in MapValidator.Validate(input)) if (!i.IsError) list.Add(i.Message);
            return list;
        }

        public static bool AnyContains(List<string> messages, string fragment) =>
            messages.Exists(m => m.IndexOf(fragment, StringComparison.Ordinal) >= 0);

        // ── In-memory map hierarchies (caller destroys the returned root) ─────

        public static GameObject NewMapRoot(string mapId)
        {
            var root = new GameObject(mapId);
            MapAuthoringEditorUtil.Configure(root.AddComponent<MapAuthoring>(), mapId, mapId);
            return root;
        }

        /// <summary>Primitive cylinder (its default CapsuleCollider is vertical) with a MapObstacle; footprint circle diameter = <paramref name="diameter"/> world units.</summary>
        public static GameObject AddCylinder(GameObject root, string name, Vector3 position, float diameter)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = position;
            go.transform.localScale = new Vector3(diameter, 0.5f, diameter);
            go.AddComponent<MapObstacle>();
            return go;
        }

        /// <summary>Primitive cube (BoxCollider size 1) with a MapObstacle, scaled to <paramref name="size"/> and yawed.</summary>
        public static GameObject AddCube(GameObject root, string name, Vector3 position, Vector3 size, float yawDegrees)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            go.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
            go.AddComponent<MapObstacle>();
            return go;
        }
    }
}
