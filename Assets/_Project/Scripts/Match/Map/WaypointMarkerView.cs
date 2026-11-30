using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace FantasyManager.Match
{
    /// <summary>
    /// One waypoint marker (map-terrain §7.1): a small flag stood on the ground — pole cylinder + flag quad + a
    /// world-space TMP number, all code-built primitives (no prefab). Primitive colliders are removed (picking is
    /// FormationField's screen-space test). The flag and number billboard toward the camera. Colour via
    /// MaterialPropertyBlock on the shared M_RouteLine material. Pooled by <see cref="RouteOverlay"/>.
    /// </summary>
    public sealed class WaypointMarkerView : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private const float NumberLiftAboveFlag = 0.16f; // TODO(Q10)

        private Transform _billboard;
        private Renderer _pole;
        private Renderer _flag;
        private TextMeshPro _number;
        private MaterialPropertyBlock _block;
        private int _shownNumber = -1;
        private Camera _camera;

        public static WaypointMarkerView Create(Transform parent, Material material)
        {
            var root = new GameObject("WaypointMarker");
            root.transform.SetParent(parent, false);
            WaypointMarkerView view = root.AddComponent<WaypointMarkerView>();
            view._block = new MaterialPropertyBlock();

            GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Pole";
            StripCollider(pole);
            pole.transform.SetParent(root.transform, false);
            // Unity's cylinder is 2 units tall / 1 wide: half-height scale, centred up half the pole.
            pole.transform.localScale = new Vector3(RouteStyle.PoleWidth, RouteStyle.PoleHeight * 0.5f, RouteStyle.PoleWidth);
            pole.transform.localPosition = new Vector3(0f, RouteStyle.PoleHeight * 0.5f, 0f);
            view._pole = Style(pole.GetComponent<Renderer>(), material);

            var billboard = new GameObject("Billboard");
            billboard.transform.SetParent(root.transform, false);
            billboard.transform.localPosition = new Vector3(0f, RouteStyle.PoleHeight - RouteStyle.FlagHeight * 0.5f, 0f);
            view._billboard = billboard.transform;

            GameObject flag = GameObject.CreatePrimitive(PrimitiveType.Quad);
            flag.name = "Flag";
            StripCollider(flag);
            flag.transform.SetParent(billboard.transform, false);
            flag.transform.localScale = new Vector3(RouteStyle.FlagWidth, RouteStyle.FlagHeight, 1f);
            flag.transform.localPosition = new Vector3(RouteStyle.FlagWidth * 0.5f, 0f, 0f);
            view._flag = Style(flag.GetComponent<Renderer>(), material);

            var text = new GameObject("Number");
            text.transform.SetParent(billboard.transform, false);
            TextMeshPro tmp = text.AddComponent<TextMeshPro>(); // swaps Transform → RectTransform: position after
            text.transform.localPosition = new Vector3(RouteStyle.FlagWidth * 0.5f,
                RouteStyle.FlagHeight * 0.5f + NumberLiftAboveFlag, -0.01f);
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.fontSize = RouteStyle.NumberFontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.raycastTarget = false;
            tmp.rectTransform.sizeDelta = new Vector2(1f, 0.5f);
            view._number = tmp;

            root.SetActive(false);
            return view;
        }

        /// <summary>Stands the marker at <paramref name="worldBase"/> (the ground point) showing <paramref name="number"/> (1-based).</summary>
        public void Show(Vector3 worldBase, int number, Color color)
        {
            transform.position = worldBase;
            if (number != _shownNumber)
            {
                _shownNumber = number;
                _number.SetText(number.ToString()); // small ints; one-off allocation per change, not per frame
            }
            _block.SetColor(BaseColorId, color);
            _pole.SetPropertyBlock(_block);
            _flag.SetPropertyBlock(_block);
            _number.color = color;
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
                Billboard();
            }
        }

        public void Hide()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private void LateUpdate() => Billboard();

        private void Billboard()
        {
            if (_camera == null) _camera = Camera.main; // re-resolved only when lost (scene change)
            if (_camera != null) _billboard.rotation = _camera.transform.rotation;
        }

        private static Renderer Style(Renderer r, Material material)
        {
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        private static void StripCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c == null) return;
            if (Application.isPlaying) Destroy(c);
            else DestroyImmediate(c);
        }
    }
}
