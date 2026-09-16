using System;
using System.Collections.Generic;
using System.Text;

namespace FantasyManager.Data
{
    /// <summary>
    /// One allele id + how many copies a hero carries (0/1/2 in practice, but
    /// unbounded so Merge can accumulate across generations). Struct: small,
    /// value-copy semantics match "just a count row".
    /// </summary>
    [Serializable]
    public struct AlleleEntry
    {
        public int Id;
        public int Count;
    }

    /// <summary>
    /// Personality/basic-skill allele bag carried by a hero for pass-down to
    /// offspring (hero-data-model spec §2.1). JsonUtility can't serialize
    /// Dictionary, so the runtime shape is a List directly — no separate
    /// runtime index needed since lookups are O(few) per hero.
    /// </summary>
    [Serializable]
    public class AllelePool
    {
        public List<AlleleEntry> Entries = new(); // serialized field — mutate via AddAllele, not directly

        public bool IsEmpty() => Entries.Count == 0;

        public int TotalCount()
        {
            int sum = 0;
            foreach (var e in Entries) sum += e.Count;
            return sum;
        }

        public int GetCount(int id)
        {
            foreach (var e in Entries)
            {
                if (e.Id == id) return e.Count;
            }
            return 0;
        }

        public int UniqueCount() => Entries.Count;

        public void AddAllele(int id, int count = 1)
        {
            for (int i = 0; i < Entries.Count; i++)
            {
                if (Entries[i].Id == id)
                {
                    var entry = Entries[i];
                    entry.Count += count;
                    Entries[i] = entry;
                    return;
                }
            }
            Entries.Add(new AlleleEntry { Id = id, Count = count });
        }

        public void Clear() => Entries.Clear();

        // Pure combination — used by breeding (7단계) but kept here since it
        // has no orchestration logic, just pool math.
        public static AllelePool Merge(AllelePool a, AllelePool b)
        {
            var result = new AllelePool();
            if (a != null)
            {
                foreach (var e in a.Entries) result.AddAllele(e.Id, e.Count);
            }
            if (b != null)
            {
                foreach (var e in b.Entries) result.AddAllele(e.Id, e.Count);
            }
            return result;
        }

        // Id -> count equality, order-independent (List order isn't semantic).
        public bool Equals(AllelePool other)
        {
            if (other == null) return false;
            if (Entries.Count != other.Entries.Count) return false;
            foreach (var e in Entries)
            {
                if (other.GetCount(e.Id) != e.Count) return false;
            }
            return true;
        }

        public string ToDebugString()
        {
            var sb = new StringBuilder("{");
            for (int i = 0; i < Entries.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(Entries[i].Id).Append(':').Append(Entries[i].Count);
            }
            sb.Append('}');
            return sb.ToString();
        }
    }
}
