using System;
using System.Collections.Generic;
using System.Globalization;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Match settlement (rewards-season spec §5.4). Server-authoritative tier: pure .NET (Core
    /// logger only), locator-free — every dependency is ctor-injected so v2 can move it server-side.
    ///
    /// Settle order:
    ///  1. outcome / Base / Wipe (<see cref="RankPointFormula"/>).
    ///  2. MatchRewardTable row (V1PvPMode × outcome): missing → RewardMissing + Error, no currency.
    ///     Gold &gt; 0 → wallet. Essence &gt; 0 → key empty / not in wallet.EssenceKeys → Error + skip
    ///     (pre-checked so the wallet's own Error never doubles the log); else wallet.
    ///  3. season.ApplyDelta(Base + Wipe) — applied even when the reward row is missing (spec §1 #14).
    ///  4. save.Save() exactly once.
    ///  5. One Log.Match summary line.
    /// Steps 2–3 change memory only; the single save in step 4 persists both (9단계 commit pattern).
    /// Exception window (accepted): if something throws between the first wallet.Add and Save()
    /// (step 2–3), the in-memory wallet/RP changes stay applied but UNSAVED — the next successful
    /// save persists them, or they are lost if the app quits first. No rollback is attempted; the
    /// calls in that window are plain in-memory mutations that do not throw in practice, and
    /// SaveService.Save itself catches and logs write failures internally (never throws here).
    /// Stateless per call — the once-per-match guarantee is the caller's (MatchController._settled).
    /// Reward data is checked once at construction by <see cref="RewardDataValidator"/>.
    /// </summary>
    public sealed class MatchSettlementService : IMatchSettlement
    {
        /// <summary>v1 settlement mode (TODO v2: from MatchRequest when SyncPvP exists).</summary>
        public const string V1PvPMode = RewardDataValidator.V1PvPMode;

        private readonly IGameDataProvider _data;
        private readonly IPlayerWallet _wallet;
        private readonly ISeason _season;
        private readonly SaveService _save;
        private readonly RewardTuning _tuning;

        public MatchSettlementService(IGameDataProvider data, IPlayerWallet wallet, ISeason season, SaveService save,
            RewardTuning tuning)
            : this(data, wallet, season, save, tuning, validateData: true)
        {
        }

        // Test-injection ctor — validateData=false lets mechanics tests use partial data without
        // the boot-time validator's Error logs (BreedingSlotService precedent).
        internal MatchSettlementService(IGameDataProvider data, IPlayerWallet wallet, ISeason season, SaveService save,
            RewardTuning tuning, bool validateData)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
            _season = season ?? throw new ArgumentNullException(nameof(season));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));

            if (validateData) LogDataIssues();
        }

        // Boot-time data check (shared rules with the Editor importer + shipped-data test).
        private void LogDataIssues()
        {
            List<DataIssue> issues = RewardDataValidator.Validate(_data.GetRows<MatchRewardData>(), _data.GetRows<EssenceTypeData>(),
                _tuning.RankPointMin, _tuning.RankPointMax, _tuning.FullWipeBonus, _tuning.StartingRankPoint,
                _tuning.SeasonLengthWeeks);
            for (int i = 0; i < issues.Count; i++)
            {
                if (issues[i].IsError) Log.Error("MatchSettlementService data: " + issues[i].Message);
                else Log.Warn("MatchSettlementService data: " + issues[i].Message);
            }
        }

        public MatchSettlementResult Settle(MatchSettlementInput input)
        {
            // 1) verdict + rank point
            RankPointBreakdown rp = RankPointFormula.Compute(input, _tuning);
            var result = new MatchSettlementResult
            {
                Outcome = rp.Outcome,
                BaseDelta = rp.BaseDelta,
                WipeBonus = rp.WipeBonus,
            };

            // 2) currency reward (memory only)
            MatchRewardData row = _data.GetMatchReward(V1PvPMode, rp.Outcome.ToString());
            if (row == null)
            {
                result.RewardMissing = true;
                Log.Error($"MatchSettlementService: no MatchRewardTable row for {V1PvPMode} × {rp.Outcome} — no currency granted (RP still applied).");
            }
            else
            {
                if (row.GoldReward > 0)
                {
                    _wallet.Add(CurrencyId.Gold, row.GoldReward);
                    result.Gold = row.GoldReward;
                }

                result.EssenceKey = row.EssenceKey;
                if (row.EssenceReward > 0)
                {
                    if (string.IsNullOrEmpty(row.EssenceKey))
                    {
                        Log.Error($"MatchSettlementService: reward row Id={row.Id} has EssenceReward {row.EssenceReward} but no EssenceKey — essence skipped.");
                    }
                    else if (!Contains(_wallet.EssenceKeys, row.EssenceKey))
                    {
                        Log.Error($"MatchSettlementService: reward row Id={row.Id} EssenceKey '{row.EssenceKey}' is not in EssenceTypeTable — essence skipped.");
                    }
                    else
                    {
                        _wallet.Add(CurrencyId.Essence(row.EssenceKey), row.EssenceReward);
                        result.Essence = row.EssenceReward;
                    }
                }
            }

            // 3) rank point — independent of the reward table (spec §1 #14)
            result.Rank = _season.ApplyDelta(rp.RequestedDelta);

            // 4) one save for the whole settlement. A throw in steps 2–3 skips this save and leaves the
            //    memory changes unsaved (accepted — see the class summary); Save() catches write errors.
            _save.Save();

            // 5) summary
            Log.Match(string.Format(CultureInfo.InvariantCulture,
                "MatchSettlementService: {0} r0={1:0.###} r1={2:0.###} base={3:+0;-0;0} wipe={4:+0;-0;0} RP {5}->{6} " +
                "gold=+{7} essence[{8}]=+{9}{10}",
                rp.Outcome, rp.Team0Ratio, rp.Team1Ratio, rp.BaseDelta, rp.WipeBonus, result.Rank.Before, result.Rank.After,
                result.Gold, result.EssenceKey ?? "-", result.Essence, result.RewardMissing ? " (reward row missing)" : ""));

            return result;
        }

        private static bool Contains(IReadOnlyList<string> keys, string key)
        {
            if (keys == null) return false;
            for (int i = 0; i < keys.Count; i++)
            {
                if (string.Equals(keys[i], key, StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }
}
