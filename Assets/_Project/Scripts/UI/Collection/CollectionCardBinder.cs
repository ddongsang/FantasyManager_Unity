using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Instantiate + bind the shared CollectionCard.uxml template (meta-ui spec 6.1).
    /// Used by CollectionScreen (virtualized rows) and AcquireResultScreen (result
    /// grid, acquisition spec §10.4), so both show a hero identically. Binding is
    /// idempotent — every call resets the toggled tint classes (safe for recycled cards).
    /// </summary>
    public static class CollectionCardBinder
    {
        public const string CardClassName = "collection-card";

        /// <summary>One card element with the TemplateContainer wrapper removed.</summary>
        public static VisualElement Create(VisualTreeAsset cardTree, string ownerName)
        {
            if (cardTree == null)
            {
                Log.Error($"{ownerName}: CollectionCard UXML is not assigned in UiScreenCatalog.");
                var fallback = new VisualElement();
                fallback.AddToClassList(CardClassName);
                return fallback;
            }

            TemplateContainer container = cardTree.Instantiate();
            VisualElement card = container.Q(className: CardClassName) ?? container;
            card.RemoveFromHierarchy(); // drop the TemplateContainer wrapper from the layout
            return card;
        }

        public const string HeroNewBadgeName = "card-hero-new";

        /// <summary>
        /// Name / generation / level / grade badge tint / class band tint. card.userData = HeroId.
        /// <paramref name="showHeroBadges"/> (collection only): show the NEW pill when the hero carries
        /// <see cref="HeroBadge.New"/> (spec §10.12). Off for result grids, which draw their own
        /// character-new badge — a freshly acquired hero would otherwise show two.
        /// </summary>
        public static void Bind(VisualElement card, HeroInfo hero, IGameDataProvider data, bool showHeroBadges = false)
        {
            if (card == null || hero == null) return;
            card.userData = hero.HeroId; // read at click time by the owning screen

            CharacterData character = data?.GetById<CharacterData>(hero.Genetic.CharacterId);
            string name = !string.IsNullOrEmpty(hero.DisplayName) ? hero.DisplayName : character?.DisplayName;

            SetText(card, "card-name", string.IsNullOrEmpty(name) ? hero.HeroId : name);
            SetText(card, "card-gen", "G" + hero.Genetic.Generation);
            SetText(card, "card-level", "Lv." + hero.Level);

            string grade = character?.Grade;
            Label gradeBadge = card.Q<Label>("card-grade");
            if (gradeBadge != null)
            {
                gradeBadge.text = string.IsNullOrEmpty(grade) ? "N" : grade.ToUpperInvariant();
                UiStyleClasses.SetExclusive(gradeBadge, UiStyleClasses.AllGradeClasses, UiStyleClasses.GradeClass(grade));
            }
            // Grade frame around the whole card (style-guide §5, grade ornament kept on collection cards).
            UiStyleClasses.SetExclusive(card.Q("card-frame"), UiStyleClasses.AllGradeClasses, UiStyleClasses.GradeClass(grade));

            UiStyleClasses.SetExclusive(card.Q("card-band"), UiStyleClasses.AllClassClasses,
                UiStyleClasses.ClassClass(character?.ClassId));

            if (showHeroBadges) SetHeroNewBadge(card, hero.HasBadge(HeroBadge.New));
        }

        public const string PickDisabledClass = "pick-disabled";
        public const string PickReasonName = "card-pick-reason";

        /// <summary>
        /// Pick mode (spec §10.9): reason != null → greyed (<c>.pick-disabled</c>) + reason label; null → normal.
        /// Idempotent and recycle-safe: the label is created lazily and only toggled, so a virtualized card
        /// re-bound to a selectable hero loses the grey state again.
        /// </summary>
        public static void ApplyPickState(VisualElement card, string reason)
        {
            if (card == null) return;

            bool disabled = !string.IsNullOrEmpty(reason);
            if (disabled) card.AddToClassList(PickDisabledClass);
            else card.RemoveFromClassList(PickDisabledClass);

            Label label = card.Q<Label>(PickReasonName);
            if (label == null)
            {
                if (!disabled) return;
                label = new Label { name = PickReasonName, pickingMode = PickingMode.Ignore };
                label.AddToClassList(PickReasonName);
                card.Add(label);
            }
            label.text = disabled ? reason : string.Empty;
            label.style.display = disabled ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // Created lazily, then only toggled — recycled virtualized cards never accumulate badge elements.
        private static void SetHeroNewBadge(VisualElement card, bool show)
        {
            VisualElement badge = card.Q(HeroNewBadgeName);
            if (badge == null)
            {
                if (!show) return;
                badge = new Label("NEW") { name = HeroNewBadgeName, pickingMode = PickingMode.Ignore };
                badge.AddToClassList(AcquireResultScreen.NewBadgeClass);
                card.Add(badge);
            }
            badge.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static void SetText(VisualElement card, string labelName, string text)
        {
            Label label = card.Q<Label>(labelName);
            if (label != null) label.text = text;
        }
    }
}
