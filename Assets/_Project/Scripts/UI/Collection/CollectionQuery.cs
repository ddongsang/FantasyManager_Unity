using System;
using System.Collections.Generic;
using FantasyManager.Data;

namespace FantasyManager.UI
{
    public enum CollectionSort
    {
        Acquired,    // IHeroCollection.GetAll order (spec 3.4)
        Grade,       // descending
        Generation,  // descending
    }

    /// <summary>
    /// Pure filter / sort / row-chunk logic of the collection screen (meta-ui
    /// spec 6.1). No UI types — EditMode-testable. Every sort ties on the
    /// input (acquisition) index, so the result is a total order and never
    /// depends on sort-algorithm stability.
    /// </summary>
    public static class CollectionQuery
    {
        public const string AllFilter = null; // null/empty = "전체"

        /// <summary>N=0 &lt; R &lt; SR &lt; SSR. Unknown/empty grade ranks as N.</summary>
        public static int GradeRank(string grade)
        {
            if (string.IsNullOrEmpty(grade)) return 0;
            switch (grade.ToUpperInvariant())
            {
                case "R": return 1;
                case "SR": return 2;
                case "SSR": return 3;
                default: return 0;
            }
        }

        private struct Entry
        {
            public HeroInfo Hero;
            public int Index;  // position in the (acquisition-ordered) input
            public int Key;    // grade rank or generation (descending)
        }

        /// <summary>
        /// classFilter / gradeFilter: null or empty = no filtering. Class and
        /// grade resolve through CharacterTable; a hero whose character is
        /// missing only matches "전체".
        /// </summary>
        public static List<HeroInfo> Apply(IReadOnlyList<HeroInfo> all, IGameDataProvider data,
            string classFilter, string gradeFilter, CollectionSort sort)
        {
            var result = new List<HeroInfo>();
            if (all == null || all.Count == 0) return result;

            bool filterClass = !string.IsNullOrEmpty(classFilter);
            bool filterGrade = !string.IsNullOrEmpty(gradeFilter);
            var entries = new List<Entry>(all.Count);

            for (int i = 0; i < all.Count; i++)
            {
                HeroInfo hero = all[i];
                if (hero == null) continue;

                CharacterData character = data?.GetById<CharacterData>(hero.Genetic.CharacterId);

                if (filterClass &&
                    (character == null || !string.Equals(character.ClassId, classFilter, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
                if (filterGrade &&
                    (character == null || !string.Equals(character.Grade, gradeFilter, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                int key = 0;
                if (sort == CollectionSort.Grade) key = GradeRank(character?.Grade);
                else if (sort == CollectionSort.Generation) key = hero.Genetic.Generation;

                entries.Add(new Entry { Hero = hero, Index = i, Key = key });
            }

            if (sort != CollectionSort.Acquired)
            {
                entries.Sort(CompareDescendingThenIndex);
            }

            for (int i = 0; i < entries.Count; i++) result.Add(entries[i].Hero);
            return result;
        }

        private static int CompareDescendingThenIndex(Entry a, Entry b)
        {
            int byKey = b.Key.CompareTo(a.Key); // descending
            return byKey != 0 ? byKey : a.Index.CompareTo(b.Index);
        }

        /// <summary>Items per row for a list width; always at least 1.</summary>
        public static int ColumnsFor(float listWidth, float cardWidth)
        {
            if (cardWidth <= 0f || listWidth <= 0f) return 1;
            int n = (int)(listWidth / cardWidth);
            return n < 1 ? 1 : n;
        }

        /// <summary>Splits items into consecutive rows of perRow (last row may be short).</summary>
        public static List<List<T>> Chunk<T>(IReadOnlyList<T> items, int perRow)
        {
            var rows = new List<List<T>>();
            if (items == null || items.Count == 0) return rows;
            if (perRow < 1) perRow = 1;

            List<T> current = null;
            for (int i = 0; i < items.Count; i++)
            {
                if (i % perRow == 0)
                {
                    current = new List<T>(perRow);
                    rows.Add(current);
                }
                current.Add(items[i]);
            }
            return rows;
        }
    }
}
