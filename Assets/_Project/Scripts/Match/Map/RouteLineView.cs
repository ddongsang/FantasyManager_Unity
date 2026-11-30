using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace FantasyManager.Match
{
    /// <summary>
    /// One route polyline on the ground (map-terrain §7.1) — a code-built LineRenderer lying flat (TransformZ alignment,
    /// rotated to face up). Colour via MaterialPropertyBlock (_BaseColor of M_RouteLine, URP Unlit transparent), so
    /// every line shares one material. Pooled by <see cref="RouteOverlay"/>; created at runtime, never placed in a scene.
    /// </summary>
    public sealed class RouteLineView : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private LineRenderer _line;
        private MaterialPropertyBlock _block;
        private Vector3[] _buffer = new Vector3[8];

        public static RouteLineView Create(Transform parent, Material material)
        {
            var go = new GameObject("RouteLine");
            go.transform.SetParent(parent, false);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // TransformZ alignment: ribbon lies flat

            RouteLineView view = go.AddComponent<RouteLineView>();
            view._block = new MaterialPropertyBlock();
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.alignment = LineAlignment.TransformZ;
            line.numCornerVertices = 4;
            line.numCapVertices = 4;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.lightProbeUsage = LightProbeUsage.Off;
            line.reflectionProbeUsage = ReflectionProbeUsage.Off;
            line.loop = false;
            view._line = line;
            go.SetActive(false);
            return view;
        }

        /// <summary>Draws <paramref name="path"/> (≥ 2 points). Allocation-free once the buffer has grown.</summary>
        public void Show(IReadOnlyList<SimVec2> path, Func<SimVec2, Vector3> toWorld, Color color, float width)
        {
            int n = path.Count;
            if (n < 2)
            {
                Hide();
                return;
            }
            if (_buffer.Length < n) _buffer = new Vector3[Mathf.Max(n, _buffer.Length * 2)];
            for (int i = 0; i < n; i++)
            {
                Vector3 w = toWorld(path[i]);
                w.y += RouteStyle.LineLift;
                _buffer[i] = w;
            }

            _line.positionCount = n;
            _line.SetPositions(_buffer);
            _line.startWidth = width;
            _line.endWidth = width;
            _block.SetColor(BaseColorId, color);
            _line.SetPropertyBlock(_block);
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }
    }
}
