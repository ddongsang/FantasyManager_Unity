using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Breeding slot contract (acquisition spec §8.2). Implemented by Meta (BreedingSlotService).
    /// Times and parent eligibility come from the service's injected IClock — callers never see a clock.
    /// </summary>
    public interface IBreedingSlots
    {
        /// <summary>Slots shown to the UI: the configured count plus any in-use extras kept from a larger old config.</summary>
        int SlotCount { get; }

        /// <summary>Breeding_Slot_Count — only indices below this can start a breeding (extras are claim-only).</summary>
        int ConfiguredSlotCount { get; }

        /// <summary>Gold + essence price of one breeding.</summary>
        BreedingCostView GetCost();

        /// <summary>State / remaining / skip price / parent ids of a slot. The child is never exposed. Bad index → Empty.</summary>
        BreedingSlotView GetSlot(int index);

        /// <summary>First empty slot index within the configured range, or -1.</summary>
        int FindEmptySlot();

        /// <summary>Priority: GenerationLimit (permanent) over OnCooldown (spec §8.1).</summary>
        ParentEligibility EvaluateParent(HeroInfo hero);

        /// <summary>Starts a breeding in the chosen slot (spec §8.3). No state change on any failure.</summary>
        BreedStartOutcome Start(int slotIndex, string parent1Id, string parent2Id);

        /// <summary>Ready slots only.</summary>
        AcquireOutcome Claim(int slot);

        /// <summary>Running → pay gems, finish now, claim; Ready → same as Claim; Empty → SlotEmpty (spec §5.5).</summary>
        AcquireOutcome SkipAndClaim(int slot);
    }

    /// <summary>Price of one breeding: Gold plus one essence type.</summary>
    public readonly struct BreedingCostView
    {
        public readonly long Gold;
        public readonly string EssenceKey;
        public readonly long EssenceAmount;

        public BreedingCostView(long gold, string essenceKey, long essenceAmount)
        {
            Gold = gold;
            EssenceKey = essenceKey;
            EssenceAmount = essenceAmount;
        }
    }

    /// <summary>Display data of one breeding slot (no child exposure while running).</summary>
    public readonly struct BreedingSlotView
    {
        public readonly SlotState State;
        public readonly TimeSpan Remaining;     // zero unless Running
        public readonly long SkipGemCost;       // 0 unless Running
        public readonly string Parent1Id;       // Start inputs (not the result); null when Empty
        public readonly string Parent2Id;

        public BreedingSlotView(SlotState state, TimeSpan remaining, long skipGemCost, string parent1Id = null, string parent2Id = null)
        {
            State = state;
            Remaining = remaining;
            SkipGemCost = skipGemCost;
            Parent1Id = parent1Id;
            Parent2Id = parent2Id;
        }
    }

    /// <summary>Result of <see cref="IBreedingSlots.Start"/>. SlotIndex is -1 on failure.</summary>
    public readonly struct BreedStartOutcome
    {
        public readonly bool Success;
        public readonly AcquisitionFailReason Reason;   // None on success
        public readonly int SlotIndex;

        public BreedStartOutcome(bool success, AcquisitionFailReason reason, int slotIndex)
        {
            Success = success;
            Reason = reason;
            SlotIndex = slotIndex;
        }

        public static BreedStartOutcome Fail(AcquisitionFailReason reason) =>
            new BreedStartOutcome(false, reason, -1);

        public static BreedStartOutcome Ok(int slotIndex) =>
            new BreedStartOutcome(true, AcquisitionFailReason.None, slotIndex);
    }
}
