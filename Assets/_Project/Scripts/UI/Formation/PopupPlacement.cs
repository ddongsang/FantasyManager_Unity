using UnityEngine;

namespace FantasyManager.UI
{
    /// <summary>
    /// Context-popup placement (meta-ui spec §8.4, UE match-ui §12): pure, tested.
    /// All values share one coordinate space (the popup's parent, y down).
    /// Horizontal: anchor.x + offset (right of the pawn) → overflow right = flip to
    /// the left side (anchor.x − offset − width) → still out = clamp. Vertical:
    /// centred on the anchor, clamped inside <paramref name="area"/> (the region
    /// between the top bar and the bottom strip). A popup bigger than the area
    /// pins to the area's top/left edge.
    /// </summary>
    public static class PopupPlacement
    {
        public const float DefaultOffsetX = 60f;

        public static Vector2 Place(Vector2 anchor, Vector2 popupSize, Rect area, float offsetX = DefaultOffsetX)
        {
            float w = popupSize.x;
            float h = popupSize.y;

            float x = anchor.x + offsetX;                       // right of the pawn
            if (x + w > area.xMax) x = anchor.x - offsetX - w;  // flip to the left
            x = ClampStart(x, w, area.xMin, area.xMax);

            float y = anchor.y - h * 0.5f;                      // centred vertically
            y = ClampStart(y, h, area.yMin, area.yMax);

            return new Vector2(x, y);
        }

        private static float ClampStart(float start, float size, float min, float max)
        {
            if (size >= max - min) return min;                  // larger than the area: pin to its start
            return Mathf.Clamp(start, min, max - size);
        }
    }
}
