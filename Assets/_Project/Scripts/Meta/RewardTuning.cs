using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Rank-point / season constants resolved once from <see cref="IGameDataProvider.GetConstant{T}"/>
    /// (ConstantTable, rewards-season spec §3.2) — same shape as <see cref="AcquisitionTuning"/>.
    /// The bootstrap builds ONE instance and hands it to SeasonService + MatchSettlementService.
    /// Missing keys → default (the provider warns once per miss). Broken values are corrected
    /// here once: Max &lt; 1 → 10 (Error); Min &lt; 1 → 1 (Warn); then Min &gt; Max → Min = Max (Error);
    /// Season_Length_Weeks &lt;= 0 → default 4 (Error).
    /// Tests use the internal raw-value ctor (same correction).
    /// </summary>
    public sealed class RewardTuning
    {
        public readonly int RankPointMax;          // Match_RankPoint_Max (10)
        public readonly int RankPointMin;          // Match_RankPoint_Min (1)
        public readonly int FullWipeBonus;         // Match_RankPoint_FullWipeBonus (2)
        public readonly int StartingRankPoint;     // Match_RankPoint_StartingValue (1000)
        public readonly int SeasonLengthWeeks;     // Season_Length_Weeks (4)

        public RewardTuning(IGameDataProvider data)
            : this(
                data.GetConstant("Match_RankPoint_Max", RewardDataValidator.DefaultRankPointMax),
                data.GetConstant("Match_RankPoint_Min", RewardDataValidator.DefaultRankPointMin),
                data.GetConstant("Match_RankPoint_FullWipeBonus", RewardDataValidator.DefaultFullWipeBonus),
                data.GetConstant("Match_RankPoint_StartingValue", RewardDataValidator.DefaultStartingRankPoint),
                data.GetConstant("Season_Length_Weeks", RewardDataValidator.DefaultSeasonLengthWeeks))
        {
        }

        // Test-injection ctor (raw values; defaults = shipped CSV values), exposed to the
        // EditMode test asmdef via InternalsVisibleTo (AssemblyInfo.cs).
        internal RewardTuning(
            int rankPointMax = RewardDataValidator.DefaultRankPointMax,
            int rankPointMin = RewardDataValidator.DefaultRankPointMin,
            int fullWipeBonus = RewardDataValidator.DefaultFullWipeBonus,
            int startingRankPoint = RewardDataValidator.DefaultStartingRankPoint,
            int seasonLengthWeeks = RewardDataValidator.DefaultSeasonLengthWeeks)
        {
            // Order matters: floor Max/Min to ≥ 1 first, then Min > Max — so "Win ⇒ Base ≥ +1"
            // holds for any data (rewards-season §5.2).
            if (rankPointMax < 1)
            {
                Log.Error($"RewardTuning: Match_RankPoint_Max={rankPointMax} must be >= 1 — using {RewardDataValidator.DefaultRankPointMax}.");
                rankPointMax = RewardDataValidator.DefaultRankPointMax;
            }
            if (rankPointMin < 1)
            {
                Log.Warn($"RewardTuning: Match_RankPoint_Min={rankPointMin} is below 1 — using {RewardDataValidator.DefaultRankPointMin}.");
                rankPointMin = RewardDataValidator.DefaultRankPointMin;
            }
            if (rankPointMin > rankPointMax)
            {
                Log.Error($"RewardTuning: Match_RankPoint_Min={rankPointMin} > Match_RankPoint_Max={rankPointMax} — using Min = Max.");
                rankPointMin = rankPointMax;
            }
            if (seasonLengthWeeks <= 0)
            {
                Log.Error($"RewardTuning: Season_Length_Weeks={seasonLengthWeeks} must be > 0 — using {RewardDataValidator.DefaultSeasonLengthWeeks}.");
                seasonLengthWeeks = RewardDataValidator.DefaultSeasonLengthWeeks;
            }

            RankPointMax = rankPointMax;
            RankPointMin = rankPointMin;
            FullWipeBonus = fullWipeBonus;
            StartingRankPoint = startingRankPoint < 0 ? 0 : startingRankPoint; // RP floor 0 (spec §4.2)
            SeasonLengthWeeks = seasonLengthWeeks;
        }
    }
}
