using System.Collections.Generic;

namespace FantasyManager.UI
{
    public enum StatTier
    {
        Weak,
        Mid,
        Strong,
    }

    // Currently UNUSED by the UI (hero detail shows single-color bars); parked + tested for the future stat-grade design (style-guide 3.5).
    /// <summary>
    /// TODO 잠정 — 스탯 등급 기획 대기 (style-guide 3.5). v1 tier = tertile of
    /// a stat across all CharacterTable rows. Position uses the mid-rank
    /// (below + equal/2) / n, so ties share the middle of their group: a table
    /// where every value is equal reads Mid, not Weak. Pure — EditMode-tested.
    /// </summary>
    public static class StatTiering
    {
        public static StatTier TierOf(int value, IReadOnlyList<int> allValues)
        {
            if (allValues == null || allValues.Count == 0) return StatTier.Mid;

            int below = 0;
            int equal = 0;
            for (int i = 0; i < allValues.Count; i++)
            {
                if (allValues[i] < value) below++;
                else if (allValues[i] == value) equal++;
            }

            // score = (below + equal/2) / n  in [0,1]; compare as integers: 2*below+equal vs n*2/3.
            long twiceCount = 2L * below + equal;
            long n = allValues.Count;
            if (twiceCount * 3 < 2 * n) return StatTier.Weak;   // score < 1/3
            if (twiceCount * 3 >= 4 * n) return StatTier.Strong; // score >= 2/3
            return StatTier.Mid;
        }

        // USS mapping (tier → color class) intentionally absent while parked: the tier color classes
        // were removed from Components.uss; re-add both together with the stat-grade design.
    }
}
