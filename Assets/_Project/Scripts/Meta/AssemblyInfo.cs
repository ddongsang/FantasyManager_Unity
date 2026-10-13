// Exposes Meta's internal test-injection ctors (e.g. AcquisitionTuning raw-value
// ctor) to the EditMode test asmdef. Mirrors Core/Genetics AssemblyInfo.cs.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("FantasyManager.Tests.EditMode")]
// Debug-only write paths (e.g. GachaService.ResetPity) for App's DebugAcquisition
// (acquisition spec §11) — kept off the public service interfaces.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("FantasyManager.App")]
