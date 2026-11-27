using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Map terrain static data (map-terrain spec §2.1) — <c>MapTable.json</c>, written by the editor map exporter
    /// (M2), never by hand and never by the CSV pipeline (no CSV — the one exception, ADR 2026-11-27; ConvertAll
    /// neither writes nor deletes it). Engine-agnostic POCOs: obstacle shapes are already in sim coordinates
    /// (rotated boxes are exported as 4-point polygons, so the sim needs no trigonometry, §3.6).
    /// The arena size is NOT part of a map (Combat_Arena_HalfX/HalfY stay the single source, design §3.1).
    /// </summary>
    [Serializable]
    public class MapData : IStringKeyedRow
    {
        string IStringKeyedRow.RowKey => MapId;   // looked up by MapId (case-sensitive)

        public string MapId;            // "Forest", "Fortress" — MapAuthoring.MapId
        public string DisplayName;      // "숲속 공터"
        public string PrefabAddress;    // Addressables address "Maps/{MapId}"
        public List<MapObstacleData> Obstacles;
    }

    /// <summary>
    /// One obstacle footprint (§2.1). <see cref="Shape"/> = "Polygon" | "Circle".
    /// Polygon: <see cref="Points"/> = x0,y0,x1,y1,… (sim coordinates, convex, counter-clockwise, 3~8 points).
    /// Circle: <see cref="Points"/> empty, <see cref="CX"/>/<see cref="CY"/>/<see cref="Radius"/> used.
    /// </summary>
    [Serializable]
    public class MapObstacleData
    {
        public const string ShapePolygon = "Polygon";
        public const string ShapeCircle = "Circle";

        public string Shape;
        public List<float> Points;
        public float CX;
        public float CY;
        public float Radius;
    }

    [Serializable]
    public class MapTable
    {
        public List<MapData> rows;
    }
}
