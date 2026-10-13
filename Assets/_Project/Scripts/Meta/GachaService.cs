using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Gacha orchestration (acquisition spec §6). Server-authoritative tier: pure
    /// .NET (Core logger only), locator-free — every dependency is ctor-injected.
    ///
    /// Pull = validate (§5.7-1) → pure draw with ONE MetaRng shared by ref in a
    /// fixed order (§6.3) → commit: TrySpend(Ticket) → heroes.Add → counters →
    /// exactly one save. Any failure before the commit leaves every piece of state
    /// untouched. Pity counters live in <c>SaveData.Gacha</c> and are banner-shared.
    ///
    /// Draw tiers per draw, highest priority first (§6.3):
    ///   ① RateUp — r+1 ≥ RateUpThreshold and the banner has a rate-up character
    ///   ② SSR    — p+1 ≥ PityThreshold
    ///   ③ Ten    — 10-pull, 10th draw, no grade ≥ MinGrade so far
    ///   ④ All
    /// An empty pool falls to the next tier (①→②→③→④) with an Error EVERY time
    /// (e.g. a rate-up character with no banner row → SSR pool). A draw whose start
    /// tier was ① resets r, and ② resets p, even when it fell back (guarantee consumed).
    /// Banner data is checked once at construction by <see cref="GachaDataValidator"/>.
    /// </summary>
    public sealed class GachaService : IGachaService
    {
        private const int TierCount = 4;
        private const int TierRateUp = 0;
        private const int TierSsr = 1;
        private const int TierTen = 2;
        private const int TierAll = 3;
        private static readonly string[] TierNames = { "RateUp", "SSR", "TenPullGuarantee", "All" };

        private readonly IGameDataProvider _data;
        private readonly SaveService _save;
        private readonly IPlayerWallet _wallet;
        private readonly IHeroCollection _heroes;
        private readonly Func<int> _nextSeed;
        private readonly AcquisitionTuning _tuning;
        private readonly int _pityThreshold;
        private readonly int _rateUpThreshold;
        private readonly List<GachaBannerView> _banners = new();
        private readonly HashSet<string> _reported = new(StringComparer.Ordinal); // once-per-session data error keys

        private GachaSaveData Section => _save.Data.Gacha;

        private struct DrawRow
        {
            public int CharacterId;
            public HeroGrade Grade;
            public int Weight;
        }

        public GachaService(IGameDataProvider data, SaveService save, IPlayerWallet wallet, IHeroCollection heroes,
            Func<int> nextSeed)
            : this(data, save, wallet, heroes, nextSeed, new AcquisitionTuning(data))
        {
        }

        // Test-injection ctor (raw tuning values) — InternalsVisibleTo the EditMode tests.
        // validateData=false lets pull-mechanics tests use deliberately partial banners
        // (e.g. no SSR row) without the boot-time validator's expected Error logs.
        internal GachaService(IGameDataProvider data, SaveService save, IPlayerWallet wallet, IHeroCollection heroes,
            Func<int> nextSeed, AcquisitionTuning tuning, bool validateData = true)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
            _heroes = heroes ?? throw new ArgumentNullException(nameof(heroes));
            _nextSeed = nextSeed ?? throw new ArgumentNullException(nameof(nextSeed));
            _tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));

            _save.Data.Gacha ??= new GachaSaveData();

            _pityThreshold = ValidThreshold(tuning.GachaPitySsrCount, "Gacha_Pity_SSR_Count");
            _rateUpThreshold = ValidThreshold(tuning.GachaPityRateUpCount, "Gacha_Pity_RateUp_Count");

            IReadOnlyList<GachaBannerData> banners = _data.GetRows<GachaBannerData>();
            for (int i = 0; i < banners.Count; i++)
            {
                GachaBannerData b = banners[i];
                if (b == null) continue;
                _banners.Add(new GachaBannerView(b.BannerId, b.DisplayName, b.RateUpCharacterId));
            }

            if (validateData) LogDataIssues();
        }

        // Boot-time data check (shared rules with the Editor importer + shipped-data test):
        // a bad build is loud in the console at startup, before anyone pulls.
        private void LogDataIssues()
        {
            List<DataIssue> issues = GachaDataValidator.Validate(_data.GetRows<GachaBannerData>(),
                _data.GetRows<GachaBannerCharData>(), _data.GetRows<CharacterData>(), _tuning.GachaTenPullMinGrade);
            for (int i = 0; i < issues.Count; i++)
            {
                if (issues[i].IsError) Log.Error("GachaService data: " + issues[i].Message);
                else Log.Warn("GachaService data: " + issues[i].Message);
            }
        }

        // ── Queries ──────────────────────────────────────────────────────
        public IReadOnlyList<GachaBannerView> GetBanners() => _banners;

        public GachaStatus GetStatus() =>
            new GachaStatus(Section.PityCount, _pityThreshold, Section.RateUpCount, _rateUpThreshold);

        public long GetTicketCost(int count)
        {
            if (count == 1) return Math.Max(0, _tuning.GachaTicketCostSingle);
            if (count == 10) return Math.Max(0, _tuning.GachaTicketCostTen);
            return -1;
        }

        // ── Pull (spec §6.3) ─────────────────────────────────────────────
        public GachaPullOutcome Pull(int bannerId, int count)
        {
            // 1. Validation — no state change on any failure.
            if (count != 1 && count != 10) return GachaPullOutcome.Fail(AcquisitionFailReason.InvalidCount);

            GachaBannerData banner = FindBanner(bannerId);
            if (banner == null) return GachaPullOutcome.Fail(AcquisitionFailReason.InvalidBanner);

            List<DrawRow> rows = ResolveRows(banner);
            if (rows.Count == 0)
            {
                ReportOnce($"empty:{bannerId}", $"GachaService: banner {bannerId} has no valid rows (data error).");
                return GachaPullOutcome.Fail(AcquisitionFailReason.InvalidBanner);
            }

            long cost = GetTicketCost(count);
            if (!_wallet.CanAfford(CurrencyId.Ticket, cost)) return GachaPullOutcome.Fail(AcquisitionFailReason.InsufficientTicket);

            // 2. Pure computation — still no state change.
            int rateUpId = banner.RateUpCharacterId;
            BuildPools(rows, rateUpId, out int[][] poolRows, out int[][] poolWeights);

            var rng = new MetaRng(unchecked((uint)_nextSeed()));
            int p = Math.Max(0, Section.PityCount);
            int r = Math.Max(0, Section.RateUpCount);
            bool hasMinGrade = false;
            var drawn = new int[count]; // indices into rows

            for (int i = 0; i < count; i++)
            {
                int startTier;
                if (rateUpId != 0 && r + 1 >= _rateUpThreshold) startTier = TierRateUp;                // ① 120 (priority)
                else if (p + 1 >= _pityThreshold) startTier = TierSsr;                                  // ② 60
                else if (count == 10 && i == count - 1 && !hasMinGrade) startTier = TierTen;            // ③ 10-pull guarantee
                else startTier = TierAll;

                int rowIndex = DrawFrom(startTier, poolRows, poolWeights, bannerId, i, ref rng);
                DrawRow row = rows[rowIndex];

                // Natural rules: SSR resets p; drawing the rate-up character resets r (§18 Q2).
                // Guarantee rule (user decision, A2 review): a draw whose SELECTED start tier was a
                // pity guarantee consumes that guarantee even if the pool fell back — so a data error
                // can never chain into "every draw forced".
                p = row.Grade == HeroGrade.SSR || startTier == TierSsr ? 0 : p + 1;
                r = row.CharacterId == rateUpId || startTier == TierRateUp ? 0 : r + 1;
                hasMinGrade |= row.Grade >= _tuning.GachaTenPullMinGrade;
                drawn[i] = rowIndex;
            }

            // Hero objects are built BEFORE the spend: creation is pure (no shared state),
            // so an unexpected null can still abort with zero state change.
            string ownerId = _save.Data.UserId ?? string.Empty;
            var created = new HeroInfo[count];
            for (int i = 0; i < count; i++)
            {
                created[i] = HeroFactory.CreateFirstGen(_data, ownerId, rows[drawn[i]].CharacterId);
                if (created[i] == null)
                {
                    Log.Error($"GachaService: CreateFirstGen failed for character {rows[drawn[i]].CharacterId} — pull aborted, no state change.");
                    return GachaPullOutcome.Fail(AcquisitionFailReason.DataError);
                }
            }

            // IsNew (§5.6): not owned before this Pull AND first occurrence within it —
            // HashSet.Add returns false for both an owned and an already-drawn character.
            var seen = new HashSet<int>();
            IReadOnlyList<HeroInfo> owned = _heroes.GetAll();
            for (int i = 0; i < owned.Count; i++)
            {
                if (owned[i]?.Genetic != null) seen.Add(owned[i].Genetic.CharacterId);
            }
            var results = new AcquiredHero[count];
            for (int i = 0; i < count; i++)
            {
                DrawRow row = rows[drawn[i]];
                results[i] = new AcquiredHero(created[i].HeroId, row.CharacterId, row.Grade, seen.Add(row.CharacterId));
            }

            // 3. Commit.
            if (!_wallet.TrySpend(CurrencyId.Ticket, cost))
            {
                Log.Error($"GachaService: TrySpend(Ticket, {cost}) failed after validation — commit aborted.");
                return GachaPullOutcome.Fail(AcquisitionFailReason.DataError);
            }
            // Exception safety: HeroCollection.Add raises Changed synchronously. Counters are written BEFORE
            // the Add loop and the single Save runs in a finally, so a throwing subscriber cannot leave
            // spent tickets without counters or skip persistence (each hero is mirrored into
            // SaveData.Heroes before its Changed fires, hero-data-model §4.2). The throw still propagates.
            Section.PityCount = p;
            Section.RateUpCount = r;
            // A throwing subscriber must not drop the remaining heroes of a paid pull either: keep adding,
            // remember the first exception, save once, then rethrow.
            System.Runtime.ExceptionServices.ExceptionDispatchInfo failure = null;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    created[i].Badges |= (int)HeroBadge.New; // collection NEW badge (spec §10.12)
                    try { _heroes.Add(created[i]); }
                    catch (Exception e) { failure ??= System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e); }
                }
            }
            finally
            {
                _save.Save();
            }
            failure?.Throw();

            Log.General($"GachaService: pull banner={bannerId} x{count} -> pity={p}/{_pityThreshold} rateUp={r}/{_rateUpThreshold}.");
            return GachaPullOutcome.Ok(results);
        }

        // ── Debug (App via InternalsVisibleTo, spec §11) ─────────────────
        internal void ResetPity()
        {
            Section.PityCount = 0;
            Section.RateUpCount = 0;
            _save.Save();
        }

        // ── Internals ────────────────────────────────────────────────────
        private GachaBannerData FindBanner(int bannerId)
        {
            IReadOnlyList<GachaBannerData> banners = _data.GetRows<GachaBannerData>();
            for (int i = 0; i < banners.Count; i++)
            {
                if (banners[i] != null && banners[i].BannerId == bannerId) return banners[i];
            }
            return null;
        }

        // Banner rows sorted by Id ascending (deterministic order, §6.2). Rows whose
        // character is missing are dropped with one Error each; weight ≤ 0 rows are dropped.
        private List<DrawRow> ResolveRows(GachaBannerData banner)
        {
            var source = new List<GachaBannerCharData>();
            IReadOnlyList<GachaBannerCharData> raw = _data.GetGachaBannerChars(banner.BannerId);
            for (int i = 0; i < raw.Count; i++)
            {
                if (raw[i] != null) source.Add(raw[i]);
            }
            source.Sort((a, b) => a.Id.CompareTo(b.Id));

            var rows = new List<DrawRow>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                GachaBannerCharData row = source[i];
                CharacterData character = _data.GetById<CharacterData>(row.CharacterId);
                if (character == null)
                {
                    ReportOnce($"char:{banner.BannerId}:{row.Id}",
                        $"GachaService: banner {banner.BannerId} row {row.Id} references unknown character {row.CharacterId} — row excluded.");
                    continue;
                }

                int weight = GachaDataValidator.ToWeight(row.Probability); // same "valid row" rule as the validator
                if (weight <= 0) continue;

                if (!HeroGrades.TryParse(character.Grade, out HeroGrade grade))
                {
                    WarnOnce($"grade:{character.Id}", $"GachaService: character {character.Id} has unparsable Grade '{character.Grade}' — treated as N.");
                }
                rows.Add(new DrawRow { CharacterId = row.CharacterId, Grade = grade, Weight = weight });
            }
            return rows;
        }

        // Per tier: row indices + their weights (parallel arrays), in row (Id) order.
        private void BuildPools(List<DrawRow> rows, int rateUpId, out int[][] poolRows, out int[][] poolWeights)
        {
            var lists = new List<int>[TierCount];
            for (int t = 0; t < TierCount; t++) lists[t] = new List<int>();

            for (int i = 0; i < rows.Count; i++)
            {
                DrawRow row = rows[i];
                if (rateUpId != 0 && row.CharacterId == rateUpId) lists[TierRateUp].Add(i);
                if (row.Grade == HeroGrade.SSR) lists[TierSsr].Add(i);
                if (row.Grade >= _tuning.GachaTenPullMinGrade) lists[TierTen].Add(i);
                lists[TierAll].Add(i);
            }

            poolRows = new int[TierCount][];
            poolWeights = new int[TierCount][];
            for (int t = 0; t < TierCount; t++)
            {
                poolRows[t] = lists[t].ToArray();
                poolWeights[t] = new int[poolRows[t].Length];
                for (int k = 0; k < poolRows[t].Length; k++) poolWeights[t][k] = rows[poolRows[t][k]].Weight;
            }
        }

        // Exactly one rng draw per call (the first non-empty pool from startTier down).
        // EVERY fallback logs an Error (deliberately not deduplicated — user decision: a guarantee
        // that could not be honored must stay loud, incl. after the move to server logic).
        private int DrawFrom(int startTier, int[][] poolRows, int[][] poolWeights, int bannerId, int drawIndex,
            ref MetaRng rng)
        {
            for (int t = startTier; t < TierCount; t++)
            {
                if (poolRows[t].Length > 0)
                {
                    int pick = WeightedPick.Pick(poolWeights[t], ref rng);
                    if (pick >= 0) return poolRows[t][pick];
                }
                if (t < TierAll)
                {
                    Log.Error($"GachaService: banner {bannerId} draw #{drawIndex + 1} — {TierNames[t]} pool is empty, " +
                              $"falling back to {TierNames[t + 1]} (data error; guarantee consumed).");
                }
            }
            return 0; // unreachable: Pull validated ≥ 1 positive-weight row, so the All pool is never empty
        }

        private static int ValidThreshold(int value, string key)
        {
            if (value >= 1) return value;
            Log.Warn($"GachaService: {key}={value} is invalid — using 1.");
            return 1;
        }

        private void ReportOnce(string key, string message)
        {
            if (_reported.Add(key)) Log.Error(message);
        }

        private void WarnOnce(string key, string message)
        {
            if (_reported.Add(key)) Log.Warn(message);
        }
    }
}
