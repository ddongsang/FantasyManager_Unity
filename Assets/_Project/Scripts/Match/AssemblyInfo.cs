// EditMode tests drive FormationField through an internal seam (no Input System pointer in EditMode).
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("FantasyManager.Tests.EditMode")]
// Enemy deck export (Editor) selects the lineup with the SAME rule as the match — MatchAssembler.SelectLineup
// (map-terrain §10.1 ✅M6-G12), so the snapshot = what the player actually fielded.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("FantasyManager.Editor")]
