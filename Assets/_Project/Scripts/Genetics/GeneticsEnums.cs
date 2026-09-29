using System;
using FantasyManager.Core;

namespace FantasyManager.Genetics
{
    /// <summary>
    /// Allele dominance (design §3-1, (A) bipartite weighting). Data-layer DTOs
    /// (<c>PersonalityAlleleData</c>/<c>SkillBasicAlleleData</c>) keep dominance
    /// as a raw string because Data is the lowest asmdef and can't reference
    /// this Genetics enum — parsing happens here, at expression time.
    /// </summary>
    public enum AlleleDominance
    {
        Recessive = 0,
        Dominant = 1,
    }

    public static class GeneticsEnumParse
    {
        // DTO string ("Dominant"/"Recessive") → enum. Case-insensitive; any
        // unknown/empty value falls back to Recessive with a warning (data
        // authoring error — always-on Log.Warn so it survives to release logs).
        public static AlleleDominance ParseDominance(string s)
        {
            if (string.Equals(s, "Dominant", StringComparison.OrdinalIgnoreCase))
                return AlleleDominance.Dominant;
            if (string.Equals(s, "Recessive", StringComparison.OrdinalIgnoreCase))
                return AlleleDominance.Recessive;

            Log.Warn($"GeneticsEnumParse: unknown dominance '{s}', defaulting to Recessive.");
            return AlleleDominance.Recessive;
        }
    }
}
