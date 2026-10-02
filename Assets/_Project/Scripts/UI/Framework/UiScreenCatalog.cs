using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// One asset holding every UXML/USS/font reference (meta-ui spec §2.1,
    /// Q4). Each scene's UiRoot references just this catalog, so the Inspector
    /// wiring lives in one place and Lobby/Match share it. Editor-authored
    /// config only — no logic.
    /// </summary>
    [CreateAssetMenu(menuName = "FantasyManager/UI Screen Catalog")]
    public class UiScreenCatalog : ScriptableObject
    {
        [Header("Styles (added to the root by UiRoot)")]
        [SerializeField] private StyleSheet _theme;
        [SerializeField] private StyleSheet _components;

        [Header("Font")]
        [SerializeField] private FontAsset _bodyFont; // Noto Sans KR (Dynamic) — Korean shows as boxes without it

        [Header("Screens")]
        [SerializeField] private VisualTreeAsset _lobby;

        [Header("Components")]
        [SerializeField] private VisualTreeAsset _confirmPopup;

        // TODO S3: Collection, HeroDetail, CollectionCard
        // TODO S4: Formation, TacticSlotRow, LineupListItem

        public StyleSheet Theme => _theme;
        public StyleSheet Components => _components;
        public FontAsset BodyFont => _bodyFont;
        public VisualTreeAsset Lobby => _lobby;
        public VisualTreeAsset ConfirmPopup => _confirmPopup;
    }
}
