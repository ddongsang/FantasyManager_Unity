// Exposes GeneticsTuning's internal test-injection ctor to the EditMode test
// asmdef (mutation-rate statistics need rate>0 without a data provider).
// Added here rather than in the .asmdef per project rule — mirrors
// Core/AssemblyInfo.cs.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("FantasyManager.Tests.EditMode")]
