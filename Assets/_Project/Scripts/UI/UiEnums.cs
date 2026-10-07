namespace FantasyManager.UI
{
    // UI-domain enums (CLAUDE.md: one per-domain enum file). Older UI enums
    // (CollectionSort, StatTier) still live next to their owners — migrate
    // opportunistically.

    /// <summary>
    /// FormationScreen mode (meta-ui spec §8.1, style-guide §8). One screen,
    /// mode-gated sections. S4 implements DeckEdit; Setup = S5, TacticEdit = S6.
    /// </summary>
    public enum FormationMode
    {
        DeckEdit,   // lobby stage, edits + saves a preset
        Setup,      // match map before battle, transient edits, 전투 시작
        TacticEdit, // between rounds (30 s), placement locked, 준비 완료
    }

    /// <summary>Role 3-axis selector for FormationDraft.SetRole (combat-ai role axes).</summary>
    public enum RoleAxis
    {
        Position, // PositionBehavior
        Target,   // TargetPriority
        Reaction, // ReactionPattern
    }
}
