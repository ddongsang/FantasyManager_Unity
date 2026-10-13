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

        /// <summary>Name / generation / level / grade badge tint / class band tint. card.userData = HeroId.</summary>
        public static void Bind(VisualElement card, HeroInfo hero, IGameDataProvider data)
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

            UiStyleClasses.SetExclusive(card.Q("card-band"), UiStyleClasses.AllClassClasses,
                UiStyleClasses.ClassClass(character?.ClassId));
        }

        private static void SetText(VisualElement card, string labelName, string text)
        {
            Label label = card.Q<Label>(labelName);
            if (label != null) label.text = text;
        }
    }
}
