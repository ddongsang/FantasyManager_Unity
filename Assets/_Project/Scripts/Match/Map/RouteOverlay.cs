using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Pooled drawing surface for route lines and waypoint markers (map-terrain §7.1/§7.4). One overlay per owner:
    /// FormationStage draws the EDIT display, BattleRouteView the BATTLE display. Immediate-mode per pass:
    /// BeginDraw → DrawLine / DrawMarker … → EndDraw (unused pooled views are hidden). Views are created on demand and
    /// reused, so a steady pass allocates nothing. The overlay lives at the scene root (positions are world positions
    /// from the owner's sim→world function), created at runtime — nothing is placed in a scene.
    /// </summary>
    public sealed class RouteOverlay : MonoBehaviour
    {
        private readonly List<RouteLineView> _lines = new();
        private readonly List<WaypointMarkerView> _markers = new();
        private Material _material;
        private Func<SimVec2, Vector3> _toWorld;
        private int _lineUsed;
        private int _markerUsed;

        /// <summary>null when <paramref name="material"/> is null (the caller warned already) — draw nothing.</summary>
        public static RouteOverlay Create(string name, Material material, Func<SimVec2, Vector3> simToWorld)
        {
            if (material == null || simToWorld == null) return null;
            var go = new GameObject(name);
            RouteOverlay overlay = go.AddComponent<RouteOverlay>();
            overlay._material = material;
            overlay._toWorld = simToWorld;
            return overlay;
        }

        public void BeginDraw()
        {
            _lineUsed = 0;
            _markerUsed = 0;
        }

        /// <summary>Draws a line; returns its slot (for <see cref="RedrawLine"/>) or -1 when the path is too short to draw.</summary>
        public int DrawLine(IReadOnlyList<SimVec2> path, Color color, float width)
        {
            if (path == null || path.Count < 2) return -1;
            if (_lineUsed == _lines.Count) _lines.Add(RouteLineView.Create(transform, _material));
            int slot = _lineUsed++;
            _lines[slot].Show(path, _toWorld, color, width);
            return slot;
        }

        /// <summary>Re-shapes an already drawn line of this pass in place (live drag, map-terrain §7.3). false = bad slot.</summary>
        public bool RedrawLine(int slot, IReadOnlyList<SimVec2> path, Color color, float width)
        {
            if (slot < 0 || slot >= _lineUsed) return false;
            _lines[slot].Show(path, _toWorld, color, width);
            return true;
        }

        /// <summary>Stands a marker at <paramref name="sim"/> and returns its view (the caller may register its transform).</summary>
        public WaypointMarkerView DrawMarker(SimVec2 sim, int number, Color color)
        {
            if (_markerUsed == _markers.Count) _markers.Add(WaypointMarkerView.Create(transform, _material));
            WaypointMarkerView marker = _markers[_markerUsed++];
            marker.Show(_toWorld(sim), number, color);
            return marker;
        }

        public void EndDraw()
        {
            for (int i = _lineUsed; i < _lines.Count; i++) _lines[i].Hide();
            for (int i = _markerUsed; i < _markers.Count; i++) _markers[i].Hide();
        }

        /// <summary>Hides everything.</summary>
        public void Clear()
        {
            BeginDraw();
            EndDraw();
        }
    }
}
