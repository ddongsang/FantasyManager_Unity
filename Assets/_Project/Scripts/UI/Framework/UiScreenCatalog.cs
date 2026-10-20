using UnityEngine;
using UnityEngine.Serialization;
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
        [SerializeField] private VisualTreeAsset _collection;
        [SerializeField] private VisualTreeAsset _heroDetail;

        [Header("Components")]
        [SerializeField] private VisualTreeAsset _confirmPopup;
        [SerializeField] private VisualTreeAsset _collectionCard;

        [Header("Formation (S4)")]
        [SerializeField] private VisualTreeAsset _formation;
        [SerializeField] private VisualTreeAsset _lineupListItem;
        [SerializeField] private VisualTreeAsset _tacticSlotRow;

        [Header("Acquisition (9단계)")]
        [SerializeField] private VisualTreeAsset _gacha;
        [SerializeField] private VisualTreeAsset _acquireResult;
        [SerializeField] private VisualTreeAsset _recruit;
        [FormerlySerializedAs("_timedSlotRow")]
        [SerializeField] private VisualTreeAsset _recruitSlotCard;   // RecruitSlotCard.uxml (was TimedSlotRow.uxml, A4 rename)
        [SerializeField] private VisualTreeAsset _recruitStartPopup;
        [SerializeField] private VisualTreeAsset _recruitResult;   // RecruitResult.uxml (A5: one-hero reveal)

        [Header("Breeding (9단계 A4)")]
        [SerializeField] private VisualTreeAsset _breeding;
        [SerializeField] private VisualTreeAsset _breedingSlotCard;
        [SerializeField] private VisualTreeAsset _breedingStartPopup;
        [SerializeField] private VisualTreeAsset _breedingResult;

        [Header("Match result (10단계 R2)")]
        [SerializeField] private VisualTreeAsset _matchResult;   // MatchResult.uxml

        public StyleSheet Theme => _theme;
        public VisualTreeAsset MatchResult => _matchResult;
        public StyleSheet Components => _components;
        public FontAsset BodyFont => _bodyFont;
        public VisualTreeAsset Lobby => _lobby;
        public VisualTreeAsset Collection => _collection;
        public VisualTreeAsset HeroDetail => _heroDetail;
        public VisualTreeAsset ConfirmPopup => _confirmPopup;
        public VisualTreeAsset CollectionCard => _collectionCard;
        public VisualTreeAsset Formation => _formation;
        public VisualTreeAsset LineupListItem => _lineupListItem;
        public VisualTreeAsset TacticSlotRow => _tacticSlotRow;
        public VisualTreeAsset Gacha => _gacha;
        public VisualTreeAsset AcquireResult => _acquireResult;
        public VisualTreeAsset Recruit => _recruit;
        public VisualTreeAsset RecruitSlotCard => _recruitSlotCard;
        public VisualTreeAsset RecruitStartPopup => _recruitStartPopup;
        public VisualTreeAsset RecruitResult => _recruitResult;
        public VisualTreeAsset Breeding => _breeding;
        public VisualTreeAsset BreedingSlotCard => _breedingSlotCard;
        public VisualTreeAsset BreedingStartPopup => _breedingStartPopup;
        public VisualTreeAsset BreedingResult => _breedingResult;
    }
}
