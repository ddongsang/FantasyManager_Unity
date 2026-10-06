using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Maps data ids (class id / grade) to the USS tint classes declared in
    /// Components.uss (.cls-*, .grade-*). Colors stay in Theme.uss — C# only
    /// toggles class names. Lookups are allocation-free (bound per list row).
    /// </summary>
    public static class UiStyleClasses
    {
        // Class lists come from data (IGameDataProvider.GetRows<HeroClassData>(), S4-0); the
        // former hard-coded V1ClassIds list was removed. The USS tint classes below stay
        // fixed because Theme.uss/Components.uss declare exactly these.
        public static readonly string[] AllClassClasses =
            { "cls-warrior", "cls-rogue", "cls-archer", "cls-mage", "cls-healer" };

        public static readonly string[] AllGradeClasses =
            { "grade-n", "grade-r", "grade-sr", "grade-ssr" };

        /// <summary>USS class for a class id (case-insensitive), or null if unknown.</summary>
        public static string ClassClass(string classId)
        {
            if (string.IsNullOrEmpty(classId)) return null;
            for (int i = 0; i < AllClassClasses.Length; i++)
            {
                // "cls-".Length == 4
                if (string.Compare(AllClassClasses[i], 4, classId, 0, int.MaxValue,
                        System.StringComparison.OrdinalIgnoreCase) == 0)
                {
                    return AllClassClasses[i];
                }
            }
            return null;
        }

        /// <summary>USS class for a grade (N/R/SR/SSR); unknown/empty falls back to N.</summary>
        public static string GradeClass(string grade)
        {
            int rank = CollectionQuery.GradeRank(grade);
            return AllGradeClasses[rank];
        }

        /// <summary>Removes every class in <paramref name="all"/>, then adds <paramref name="chosen"/> (if any).</summary>
        public static void SetExclusive(VisualElement element, string[] all, string chosen)
        {
            if (element == null) return;
            for (int i = 0; i < all.Length; i++) element.RemoveFromClassList(all[i]);
            if (!string.IsNullOrEmpty(chosen)) element.AddToClassList(chosen);
        }
    }
}
