using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Gacha contract (acquisition spec §6.1). Implemented by Meta (GachaService).
    /// Pity counters are banner-shared (single <see cref="GachaSaveData"/>).
    /// </summary>
    public interface IGachaService
    {
        /// <summary>GachaBannerTable rows in file order.</summary>
        IReadOnlyList<GachaBannerView> GetBanners();

        GachaStatus GetStatus();

        /// <summary>1 → Gacha_Ticket_Cost_Single, 10 → Gacha_Ticket_Cost_Ten, anything else → -1.</summary>
        long GetTicketCost(int count);

        /// <summary>count ∈ {1, 10}. All-or-nothing (spec §5.7); Results are in draw order.</summary>
        GachaPullOutcome Pull(int bannerId, int count);
    }

    /// <summary>Display data of one banner (no rows — the service owns the draw table).</summary>
    public readonly struct GachaBannerView
    {
        public readonly int BannerId;
        public readonly string DisplayName;
        public readonly int RateUpCharacterId;   // 0 = no rate-up

        public GachaBannerView(int bannerId, string displayName, int rateUpCharacterId)
        {
            BannerId = bannerId;
            DisplayName = displayName;
            RateUpCharacterId = rateUpCharacterId;
        }
    }

    /// <summary>Banner-shared pity state (spec §6.1).</summary>
    public readonly struct GachaStatus
    {
        public readonly int PityCount;         // draws since the last SSR
        public readonly int PityThreshold;     // Gacha_Pity_SSR_Count (60)
        public readonly int RateUpCount;       // draws since the last rate-up character
        public readonly int RateUpThreshold;   // Gacha_Pity_RateUp_Count (120)

        public GachaStatus(int pityCount, int pityThreshold, int rateUpCount, int rateUpThreshold)
        {
            PityCount = pityCount;
            PityThreshold = pityThreshold;
            RateUpCount = rateUpCount;
            RateUpThreshold = rateUpThreshold;
        }
    }

    /// <summary>Result of <see cref="IGachaService.Pull"/>. Results is never null (empty on failure).</summary>
    public readonly struct GachaPullOutcome
    {
        public readonly bool Success;
        public readonly AcquisitionFailReason Reason;           // None on success
        public readonly IReadOnlyList<AcquiredHero> Results;    // draw order

        public GachaPullOutcome(bool success, AcquisitionFailReason reason, IReadOnlyList<AcquiredHero> results)
        {
            Success = success;
            Reason = reason;
            Results = results ?? Array.Empty<AcquiredHero>();
        }

        public static GachaPullOutcome Fail(AcquisitionFailReason reason) =>
            new GachaPullOutcome(false, reason, Array.Empty<AcquiredHero>());

        public static GachaPullOutcome Ok(IReadOnlyList<AcquiredHero> results) =>
            new GachaPullOutcome(true, AcquisitionFailReason.None, results);
    }
}
