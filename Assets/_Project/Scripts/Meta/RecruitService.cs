using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Recruit orchestration (acquisition spec §7). Server-authoritative tier: pure .NET
    /// (Core logger only), locator-free — every dependency is ctor-injected, time comes
    /// from the injected <see cref="IClock"/>.
    ///
    /// Start = validate (§5.7-1: free slot, tags, gold, pool) → pure draw with ONE MetaRng
    /// (character, THEN duration) → commit: TrySpend(Gold) → slot payload + timer → one
    /// save. The result (CharacterId) is fixed at Start and stored; Claim never re-rolls.
    /// Claim / SkipAndClaim build the hero BEFORE any spend so a data error aborts with
    /// zero state change, then commit with exactly one save.
    /// Pool / time / tag data is checked once at construction by <see cref="RecruitDataValidator"/>.
    /// </summary>
    public sealed class RecruitService : IRecruitService
    {
        private const int FallbackDurationSeconds = 3600;
        private const int WeightScale = 100;   // Weight × 100 so the tag multiplier keeps precision

        private readonly IGameDataProvider _data;
        private readonly SaveService _save;
        private readonly IPlayerWallet _wallet;
        private readonly IHeroCollection _heroes;
        private readonly IClock _clock;
        private readonly Func<int> _nextSeed;
        private readonly AcquisitionTuning _tuning;
        private readonly int _configuredSlotCount;
        private readonly float _tagBias;
        private readonly HashSet<string> _reported = new(StringComparer.Ordinal); // once-per-session data error keys

        private List<RecruitSlotData> Slots => _save.Data.RecruitSlots;

        private struct PoolRow
        {
            public int CharacterId;
            public HeroGrade Grade;
            public int BaseWeight;
            public string[] Tags;
        }

        public RecruitService(IGameDataProvider data, SaveService save, IPlayerWallet wallet, IHeroCollection heroes,
            IClock clock, Func<int> nextSeed)
            : this(data, save, wallet, heroes, clock, nextSeed, new AcquisitionTuning(data))
        {
        }

        // Test-injection ctor (raw tuning values) — InternalsVisibleTo the EditMode tests.
        // validateData=false lets mechanics tests use deliberately partial tables (e.g. a grade
        // without a time bucket) without the boot-time validator's expected Error logs.
        internal RecruitService(IGameDataProvider data, SaveService save, IPlayerWallet wallet, IHeroCollection heroes,
            IClock clock, Func<int> nextSeed, AcquisitionTuning tuning, bool validateData = true)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
            _heroes = heroes ?? throw new ArgumentNullException(nameof(heroes));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _nextSeed = nextSeed ?? throw new ArgumentNullException(nameof(nextSeed));
            _tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));

            _configuredSlotCount = Math.Max(0, tuning.RecruitSlotCount);
            _tagBias = tuning.RecruitTagBiasMultiplier;
            if (float.IsNaN(_tagBias) || _tagBias <= 0f)
            {
                Log.Warn($"RecruitService: Recruit_TagBias_Multiplier={tuning.RecruitTagBiasMultiplier} is invalid — using 1.");
                _tagBias = 1f;
            }

            _save.Data.RecruitSlots ??= new List<RecruitSlotData>();
            SlotTimer.NormalizeCount(Slots, _configuredSlotCount, () => new RecruitSlotData(),
                s => s.Timer != null && s.Timer.InUse, "RecruitService");
            for (int i = 0; i < Slots.Count; i++)
            {
                // JsonUtility may hand back null nested objects for hand-edited / older saves.
                Slots[i].Timer ??= new TimedSlotData();
                Slots[i].TagTokens ??= new List<string>();
            }

            if (validateData) LogDataIssues();
        }

        // Boot-time data check (shared rules with the Editor importer + shipped-data test).
        private void LogDataIssues()
        {
            List<DataIssue> issues = RecruitDataValidator.Validate(_data.GetRows<RecruitPoolData>(),
                _data.GetRows<RecruitTagData>(), _data.GetRows<RecruitTimeData>(), _data.GetRows<CharacterData>());
            for (int i = 0; i < issues.Count; i++)
            {
                if (issues[i].IsError) Log.Error("RecruitService data: " + issues[i].Message);
                else Log.Warn("RecruitService data: " + issues[i].Message);
            }
        }

        // ── Queries ──────────────────────────────────────────────────────
        public int SlotCount => Slots.Count;

        public int ConfiguredSlotCount => _configuredSlotCount;

        public int MaxTags => Math.Max(0, _tuning.RecruitMaxTags);

        public long GoldCost => Math.Max(0, _tuning.RecruitGoldCost);

        public RecruitSlotView GetSlot(int index)
        {
            if (index < 0 || index >= Slots.Count) return new RecruitSlotView(SlotState.Empty, TimeSpan.Zero, 0, Array.Empty<string>());

            DateTime now = _clock.UtcNow;
            TimedSlotData timer = Slots[index].Timer;
            SlotState state = SlotTimer.State(timer, now);
            TimeSpan remaining = state == SlotState.Running ? SlotTimer.Remaining(timer, now) : TimeSpan.Zero;
            long skipCost = state == SlotState.Running ? SlotTimer.SkipGemCost(remaining, _tuning.RecruitSpeedUpGemPerHour) : 0;

            // The tags chosen at Start are an input (safe to show); empty when the slot is empty. A copy,
            // so a caller can never mutate the stored list. CharacterId is deliberately never exposed.
            IReadOnlyList<string> tags = Array.Empty<string>();
            List<string> stored = Slots[index].TagTokens;
            if (state != SlotState.Empty && stored != null && stored.Count > 0) tags = stored.ToArray();
            return new RecruitSlotView(state, remaining, skipCost, tags);
        }

        // Only the configured range counts: an in-use extra slot kept from a larger old config
        // is never a Start target, even after it has been claimed (spec §5.4).
        public int FindEmptySlot()
        {
            int limit = Math.Min(_configuredSlotCount, Slots.Count);
            for (int i = 0; i < limit; i++)
            {
                if (!Slots[i].Timer.InUse) return i;
            }
            return -1;
        }

        // ── Start (spec §7.1 / §7.2) ─────────────────────────────────────
        public RecruitStartOutcome Start(int slotIndex, IReadOnlyList<string> tagTokens)
        {
            // 1. Validation — no state change on any failure.
            // Only the configured range is a Start target (an in-use extra kept from a larger old config is not).
            if (slotIndex < 0 || slotIndex >= _configuredSlotCount || slotIndex >= Slots.Count)
                return RecruitStartOutcome.Fail(AcquisitionFailReason.InvalidSlot);
            if (Slots[slotIndex].Timer.InUse) return RecruitStartOutcome.Fail(AcquisitionFailReason.SlotBusy);

            if (!TagsAreValid(tagTokens)) return RecruitStartOutcome.Fail(AcquisitionFailReason.InvalidTags);

            long cost = GoldCost;
            if (!_wallet.CanAfford(CurrencyId.Gold, cost)) return RecruitStartOutcome.Fail(AcquisitionFailReason.InsufficientGold);

            List<PoolRow> rows = ResolvePool();
            if (rows.Count == 0)
            {
                ReportOnce("empty-pool", "RecruitService: recruit pool has no valid rows (data error).");
                return RecruitStartOutcome.Fail(AcquisitionFailReason.DataError);
            }

            // 2. Pure computation — still no state change. One rng: character first, then time.
            var rng = new MetaRng(unchecked((uint)_nextSeed()));
            var weights = new int[rows.Count];
            for (int i = 0; i < rows.Count; i++) weights[i] = BiasedWeight(rows[i], tagTokens);

            int pick = WeightedPick.Pick(weights, ref rng);
            if (pick < 0)
            {
                Log.Error("RecruitService: weighted pick found no positive weight — start aborted, no state change.");
                return RecruitStartOutcome.Fail(AcquisitionFailReason.DataError);
            }
            PoolRow chosen = rows[pick];
            int duration = DrawDuration(chosen.Grade, ref rng);

            // 3. Commit.
            if (!TrySpendKeepingError(CurrencyId.Gold, cost, out Exception spendError))
            {
                Log.Error($"RecruitService: TrySpend(Gold, {cost}) failed after validation — commit aborted.");
                return RecruitStartOutcome.Fail(AcquisitionFailReason.DataError);
            }

            // A throwing wallet.Changed subscriber means the spend already happened: finish the commit, save in a
            // finally, rethrow afterwards.
            RecruitSlotData slot = Slots[slotIndex];
            try
            {
                slot.CharacterId = chosen.CharacterId;
                slot.TagTokens = new List<string>();
                if (tagTokens != null)
                {
                    for (int i = 0; i < tagTokens.Count; i++) slot.TagTokens.Add(tagTokens[i]);
                }
                SlotTimer.Start(slot.Timer, _clock.UtcNow, duration);
            }
            finally
            {
                _save.Save();
            }
            Rethrow(spendError);

            Log.General($"RecruitService: start slot={slotIndex} tags={slot.TagTokens.Count} grade={chosen.Grade} duration={duration}s.");
            return RecruitStartOutcome.Ok(slotIndex);
        }

        // ── Claim / SkipAndClaim (spec §7.2) ─────────────────────────────
        public AcquireOutcome Claim(int slot)
        {
            if (slot < 0 || slot >= Slots.Count) return AcquireOutcome.Fail(AcquisitionFailReason.InvalidSlot);

            switch (SlotTimer.State(Slots[slot].Timer, _clock.UtcNow))
            {
                case SlotState.Empty: return AcquireOutcome.Fail(AcquisitionFailReason.SlotEmpty);
                case SlotState.Running: return AcquireOutcome.Fail(AcquisitionFailReason.SlotNotReady);
                default: return CommitClaim(Slots[slot], 0);
            }
        }

        public AcquireOutcome SkipAndClaim(int slot)
        {
            if (slot < 0 || slot >= Slots.Count) return AcquireOutcome.Fail(AcquisitionFailReason.InvalidSlot);

            RecruitSlotData data = Slots[slot];
            DateTime now = _clock.UtcNow;
            switch (SlotTimer.State(data.Timer, now))
            {
                case SlotState.Empty:
                    return AcquireOutcome.Fail(AcquisitionFailReason.SlotEmpty);

                case SlotState.Ready:
                    return CommitClaim(data, 0);

                default:
                    // The service value is authoritative (the UI's displayed price may be an hour-boundary behind).
                    long cost = SlotTimer.SkipGemCost(SlotTimer.Remaining(data.Timer, now), _tuning.RecruitSpeedUpGemPerHour);
                    if (!_wallet.CanAfford(CurrencyId.Gem, cost)) return AcquireOutcome.Fail(AcquisitionFailReason.InsufficientGem);
                    return CommitClaim(data, cost);
            }
        }

        // Shared claim commit. gemCost > 0 = skip: pay, then FinishNow, then the same claim commit —
        // one Save in total. Everything that can fail runs before the first state change.
        private AcquireOutcome CommitClaim(RecruitSlotData slot, long gemCost)
        {
            int characterId = slot.CharacterId;
            CharacterData character = _data.GetById<CharacterData>(characterId);
            if (character == null)
            {
                Log.Error($"RecruitService: slot character {characterId} is not in CharacterTable — claim aborted, no state change.");
                return AcquireOutcome.Fail(AcquisitionFailReason.DataError);
            }

            HeroInfo hero = HeroFactory.CreateFirstGen(_data, _save.Data.UserId ?? string.Empty, characterId);
            if (hero == null)
            {
                Log.Error($"RecruitService: CreateFirstGen failed for character {characterId} — claim aborted, no state change.");
                return AcquireOutcome.Fail(AcquisitionFailReason.DataError);
            }

            bool isNew = _heroes.GetByCharacterId(characterId).Count == 0; // §5.6 (a claim adds a single hero)
            HeroGrade grade = HeroGrades.Of(character);

            Exception spendError = null;
            if (gemCost > 0)
            {
                if (!TrySpendKeepingError(CurrencyId.Gem, gemCost, out spendError))
                {
                    Log.Error($"RecruitService: TrySpend(Gem, {gemCost}) failed after validation — commit aborted.");
                    return AcquireOutcome.Fail(AcquisitionFailReason.DataError);
                }
                SlotTimer.FinishNow(slot.Timer, _clock.UtcNow);
            }

            // Exception safety: HeroCollection.Add raises Changed synchronously, so a throwing subscriber
            // must not leave a half-committed claim. ALL slot mutations happen before Add, and the single
            // Save runs in a finally (hero is already mirrored into SaveData.Heroes before Changed fires,
            // hero-data-model §4.2). A throw still propagates to the caller after state + file are consistent.
            SlotTimer.Clear(slot.Timer);
            slot.CharacterId = 0;
            slot.TagTokens.Clear();
            hero.Badges |= (int)HeroBadge.New; // collection NEW badge (spec §10.12)
            try
            {
                _heroes.Add(hero);
            }
            finally
            {
                _save.Save();
            }
            Rethrow(spendError);

            Log.General($"RecruitService: claimed character={characterId} grade={grade} new={isNew} gemCost={gemCost}.");
            return AcquireOutcome.Ok(new AcquiredHero(hero.HeroId, characterId, grade, isNew));
        }

        // ── Internals ────────────────────────────────────────────────────

        // TrySpend after CanAfford validation. PlayerWallet applies values before raising Changed, so an exception
        // means the spend DID happen: report success + the error so the caller can finish its commit first.
        private bool TrySpendKeepingError(CurrencyId id, long amount, out Exception error)
        {
            error = null;
            try
            {
                return _wallet.TrySpend(id, amount);
            }
            catch (Exception e)
            {
                error = e;
                return true;
            }
        }

        private static void Rethrow(Exception error)
        {
            if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        }

        // 0 tags allowed; > MaxTags, duplicates, empty or unknown tokens are invalid (§7.2).
        private bool TagsAreValid(IReadOnlyList<string> tagTokens)
        {
            if (tagTokens == null || tagTokens.Count == 0) return true;
            if (tagTokens.Count > MaxTags) return false;

            IReadOnlyList<RecruitTagData> known = _data.GetRows<RecruitTagData>();
            for (int i = 0; i < tagTokens.Count; i++)
            {
                string token = tagTokens[i];
                if (string.IsNullOrEmpty(token)) return false;

                for (int j = 0; j < i; j++)
                {
                    if (string.Equals(tagTokens[j], token, StringComparison.Ordinal)) return false;
                }

                bool found = false;
                for (int k = 0; k < known.Count; k++)
                {
                    if (known[k] != null && string.Equals(known[k].TagToken, token, StringComparison.Ordinal))
                    {
                        found = true;
                        break;
                    }
                }
                if (!found) return false;
            }
            return true;
        }

        // Pool rows sorted by Id ascending (deterministic order, §7.1). Rows with an unknown
        // character or Weight ≤ 0 are dropped (the validator reports them at boot).
        private List<PoolRow> ResolvePool()
        {
            var source = new List<RecruitPoolData>();
            IReadOnlyList<RecruitPoolData> raw = _data.GetRows<RecruitPoolData>();
            for (int i = 0; i < raw.Count; i++)
            {
                if (raw[i] != null) source.Add(raw[i]);
            }
            source.Sort((a, b) => a.Id.CompareTo(b.Id));

            var rows = new List<PoolRow>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                RecruitPoolData row = source[i];
                if (row.Weight <= 0) continue;

                CharacterData character = _data.GetById<CharacterData>(row.CharacterId);
                if (character == null)
                {
                    ReportOnce($"char:{row.Id}", $"RecruitService: pool row {row.Id} references unknown character {row.CharacterId} — row excluded.");
                    continue;
                }
                rows.Add(new PoolRow
                {
                    CharacterId = row.CharacterId,
                    Grade = HeroGrades.Of(character),
                    BaseWeight = row.Weight,
                    Tags = row.Tags ?? Array.Empty<string>(),
                });
            }
            return rows;
        }

        // Weight × 100; × tag multiplier (rounded) if ANY row tag is selected — non-stacking (§7.1, Q4).
        private int BiasedWeight(PoolRow row, IReadOnlyList<string> selected)
        {
            double weight = (double)row.BaseWeight * WeightScale;
            if (selected != null && Matches(row.Tags, selected))
            {
                weight = Math.Round(weight * _tagBias, MidpointRounding.AwayFromZero);
            }
            if (weight <= 0) return 0;
            return weight >= int.MaxValue ? int.MaxValue : (int)weight;
        }

        private static bool Matches(string[] rowTags, IReadOnlyList<string> selected)
        {
            for (int i = 0; i < rowTags.Length; i++)
            {
                for (int j = 0; j < selected.Count; j++)
                {
                    if (string.Equals(rowTags[i], selected[j], StringComparison.Ordinal)) return true;
                }
            }
            return false;
        }

        // Time rows of the grade (Id asc, weighted). No usable bucket → 3600s and an Error EVERY
        // time (deliberately not deduplicated, same rule as the gacha fallbacks); no rng draw then.
        private int DrawDuration(HeroGrade grade, ref MetaRng rng)
        {
            var rows = new List<RecruitTimeData>();
            IReadOnlyList<RecruitTimeData> raw = _data.GetRows<RecruitTimeData>();
            for (int i = 0; i < raw.Count; i++)
            {
                RecruitTimeData row = raw[i];
                if (row == null || row.DurationSeconds <= 0 || row.Weight <= 0) continue;
                if (HeroGrades.TryParse(row.Grade, out HeroGrade g) && g == grade) rows.Add(row);
            }

            if (rows.Count > 0)
            {
                rows.Sort((a, b) => a.Id.CompareTo(b.Id));
                var weights = new int[rows.Count];
                for (int i = 0; i < rows.Count; i++) weights[i] = rows[i].Weight;

                int pick = WeightedPick.Pick(weights, ref rng);
                if (pick >= 0) return rows[pick].DurationSeconds;
            }

            Log.Error($"RecruitService: no usable RecruitTimeTable row for grade {grade} — using {FallbackDurationSeconds}s (data error).");
            return FallbackDurationSeconds;
        }

        private void ReportOnce(string key, string message)
        {
            if (_reported.Add(key)) Log.Error(message);
        }
    }
}
