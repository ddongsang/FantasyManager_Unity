namespace FantasyManager.Data
{
    /// <summary>
    /// Failure reasons for every acquisition operation (acquisition spec §5.7).
    /// Korean wording lives in UI (AcquisitionText) — Meta does not know text.
    /// </summary>
    public enum AcquisitionFailReason
    {
        None,
        InvalidSlot,
        SlotBusy,
        SlotEmpty,
        SlotNotReady,
        NoEmptySlot,
        InsufficientTicket,
        InsufficientGold,
        InsufficientEssence,
        InsufficientGem,
        InvalidBanner,
        InvalidCount,
        InvalidTags,
        InvalidParent,
        SameParent,
        ParentOnCooldown,
        ParentGenerationLimit,
        DataError,
    }

    /// <summary>Timed slot state (recruit / breeding), spec §5.4.</summary>
    public enum SlotState
    {
        Empty,
        Running,
        Ready,
    }

    /// <summary>Parent eligibility, priority GenerationLimit (permanent) over OnCooldown (spec §8.1).</summary>
    public enum ParentEligibility
    {
        Ok,
        GenerationLimit,
        OnCooldown,
    }
}
