using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Recruit contract (acquisition spec §7.2). Implemented by Meta (RecruitService).
    /// Slot times come from the service's injected IClock — callers never see a clock.
    /// </summary>
    public interface IRecruitService
    {
        /// <summary>Slots shown to the UI: the configured count plus any in-use extras kept from a larger old config.</summary>
        int SlotCount { get; }

        /// <summary>Recruit_Slot_Count — only indices below this can start a recruit (extras are claim-only).</summary>
        int ConfiguredSlotCount { get; }

        /// <summary>Recruit_Max_Tags.</summary>
        int MaxTags { get; }

        /// <summary>Recruit_Gold_Cost.</summary>
        long GoldCost { get; }

        /// <summary>State / remaining time / skip price of a slot. The drawn hero is never exposed. Bad index → Empty.</summary>
        RecruitSlotView GetSlot(int index);

        /// <summary>First empty slot index, or -1.</summary>
        int FindEmptySlot();

        /// <summary>
        /// Starts a recruit in the chosen slot (spec §10.5 / §18 Q1). Out of range (incl. preserved extra slots
        /// beyond the configured count) → InvalidSlot; slot in use → SlotBusy. 0 tags allowed (no bias).
        /// </summary>
        RecruitStartOutcome Start(int slotIndex, IReadOnlyList<string> tagTokens);

        /// <summary>Ready slots only.</summary>
        AcquireOutcome Claim(int slot);

        /// <summary>Running → pay gems, finish now, claim; Ready → same as Claim; Empty → SlotEmpty (spec §5.5).</summary>
        AcquireOutcome SkipAndClaim(int slot);
    }

    /// <summary>Display data of one recruit slot (no result exposure while running).</summary>
    public readonly struct RecruitSlotView
    {
        public readonly SlotState State;
        public readonly TimeSpan Remaining;     // zero unless Running
        public readonly long SkipGemCost;       // 0 unless Running
        public readonly IReadOnlyList<string> TagTokens;   // tags chosen at Start (an input, not the result); empty when Empty

        public RecruitSlotView(SlotState state, TimeSpan remaining, long skipGemCost, IReadOnlyList<string> tagTokens = null)
        {
            State = state;
            Remaining = remaining;
            SkipGemCost = skipGemCost;
            TagTokens = tagTokens ?? Array.Empty<string>();
        }
    }

    /// <summary>Result of <see cref="IRecruitService.Start"/>. SlotIndex is -1 on failure.</summary>
    public readonly struct RecruitStartOutcome
    {
        public readonly bool Success;
        public readonly AcquisitionFailReason Reason;   // None on success
        public readonly int SlotIndex;

        public RecruitStartOutcome(bool success, AcquisitionFailReason reason, int slotIndex)
        {
            Success = success;
            Reason = reason;
            SlotIndex = slotIndex;
        }

        public static RecruitStartOutcome Fail(AcquisitionFailReason reason) =>
            new RecruitStartOutcome(false, reason, -1);

        public static RecruitStartOutcome Ok(int slotIndex) =>
            new RecruitStartOutcome(true, AcquisitionFailReason.None, slotIndex);
    }
}
