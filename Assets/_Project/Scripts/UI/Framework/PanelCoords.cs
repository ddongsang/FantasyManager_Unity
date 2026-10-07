using UnityEngine;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Panel ↔ screen coordinates for runtime UITK panels. Inverse of the
    /// conversion in UiRoot.IsPointerOverUi (screen bottom-left → flip Y →
    /// RuntimePanelUtils.ScreenToPanel). ScreenToPanel is affine (panel scale +
    /// offset), so its inverse is derived from two sample points — no access to
    /// PanelSettings internals needed. Allocation-free.
    /// </summary>
    public static class PanelCoords
    {
        /// <summary>
        /// Panel position → Input System screen position (bottom-left origin),
        /// i.e. what Camera.ScreenPointToRay / FormationField.TryScreenToSim expect.
        /// </summary>
        public static Vector2 PanelToScreen(IPanel panel, Vector2 panelPos)
        {
            if (panel == null) return panelPos;
            Vector2 origin = RuntimePanelUtils.ScreenToPanel(panel, Vector2.zero);
            Vector2 unit = RuntimePanelUtils.ScreenToPanel(panel, Vector2.one);
            return PanelToScreen(panelPos, origin, unit, Screen.height);
        }

        /// <summary>
        /// Input System screen position (bottom-left origin) → panel position — the same
        /// conversion UiRoot.IsPointerOverUi uses (flip Y, then RuntimePanelUtils.ScreenToPanel).
        /// </summary>
        public static Vector2 ScreenToPanel(IPanel panel, Vector2 screenPos)
        {
            var flipped = new Vector2(screenPos.x, Screen.height - screenPos.y);
            return panel != null ? RuntimePanelUtils.ScreenToPanel(panel, flipped) : flipped;
        }

        /// <summary>
        /// Pure core (tested): invert panel = origin + flippedScreen * (unit - origin),
        /// then un-flip Y (flippedY = screenHeight - screenY).
        /// </summary>
        public static Vector2 PanelToScreen(Vector2 panelPos, Vector2 panelOfScreenZero, Vector2 panelOfScreenOne,
            float screenHeight)
        {
            Vector2 scale = panelOfScreenOne - panelOfScreenZero;
            float fx = scale.x != 0f ? (panelPos.x - panelOfScreenZero.x) / scale.x : panelPos.x;
            float fy = scale.y != 0f ? (panelPos.y - panelOfScreenZero.y) / scale.y : panelPos.y;
            return new Vector2(fx, screenHeight - fy);
        }
    }
}
