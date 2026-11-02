using FantasyManager.Data;

namespace FantasyManager.Genetics
{
    /// <summary>
    /// Weighting + mutation constants resolved once per breeding from
    /// <see cref="IGameDataProvider.GetConstant{T}"/> (ConstantTable, §7) —
    /// same shape as CombatTuning. Tuned without a recompile; shipped data sets
    /// mutation rate = 0.4 (enabled 2026-10-30, skills §12; 0 disables, §5.4). The generation cap N=4 is NOT here —
    /// <c>HeroGeneticInfo.CanBecomeParent()</c> is its single source.
    /// </summary>
    public sealed class GeneticsTuning
    {
        public readonly int WeightDominant;        // Genetics_Weight_Dominant (default 3)
        public readonly int WeightRecessive;       // Genetics_Weight_Recessive (default 1)
        public readonly int MutationThreshold;     // Genetics_Mutation_Threshold (default 8)
        public readonly float MutationRatePercent; // Genetics_Mutation_Rate_Percent (default 0 = disabled)
        public readonly float MutationCapPercent;  // Genetics_Mutation_Cap_Percent (default 2)

        public GeneticsTuning(IGameDataProvider data)
        {
            WeightDominant = data.GetConstant("Genetics_Weight_Dominant", 3);
            WeightRecessive = data.GetConstant("Genetics_Weight_Recessive", 1);
            MutationThreshold = data.GetConstant("Genetics_Mutation_Threshold", 8);
            MutationRatePercent = data.GetConstant("Genetics_Mutation_Rate_Percent", 0f);
            MutationCapPercent = data.GetConstant("Genetics_Mutation_Cap_Percent", 2f);
        }

        // Test-injection ctor (raw values) — exposed to the EditMode test asmdef
        // via InternalsVisibleTo (see AssemblyInfo.cs) so mutation statistics can
        // be exercised with rate>0 without a provider.
        internal GeneticsTuning(int weightDominant, int weightRecessive, int mutationThreshold,
            float mutationRatePercent, float mutationCapPercent)
        {
            WeightDominant = weightDominant;
            WeightRecessive = weightRecessive;
            MutationThreshold = mutationThreshold;
            MutationRatePercent = mutationRatePercent;
            MutationCapPercent = mutationCapPercent;
        }

        public int WeightOf(AlleleDominance d) => d == AlleleDominance.Dominant ? WeightDominant : WeightRecessive;
    }
}
