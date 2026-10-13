using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Genetics;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Breeding slot orchestration (acquisition spec §8). Server-authoritative tier: pure .NET
    /// (Core logger only), locator-free — every dependency is ctor-injected, time comes from the
    /// injected <see cref="IClock"/>.
    ///
    /// Start = validate (§5.7-1: slot, parents, eligibility, resources) → pure
    /// <see cref="BreedingService.BreedChild"/> with the injected seed → commit: ONE atomic
    /// TrySpend(Gold + Essence) → both parents' cooldown → slot payload + timer → one save.
    /// No state change (and no save) on any failure. The child is stored in the slot and never
    /// exposed while running; Claim / SkipAndClaim follow the RecruitService commit pattern
    /// (state changes before Add, <c>try { Add } finally { Save }</c>).
    /// Constants are checked once at construction by <see cref="BreedingDataValidator"/>.
    /// </summary>
    public sealed class BreedingSlotService : IBreedingSlots
    {
        private readonly IGameDataProvider _data;
        private readonly SaveService _save;
        private readonly IPlayerWallet _wallet;
        private readonly IHeroCollection _heroes;
        private readonly IClock _clock;
        private readonly Func<int> _nextSeed;
        private readonly AcquisitionTuning _tuning;
        private readonly int _configuredSlotCount;

        private List<BreedingSlotData> Slots => _save.Data.BreedingSlots;

        public BreedingSlotService(IGameDataProvider data, SaveService save, IPlayerWallet wallet, IHeroCollection heroes,
            IClock clock, Func<int> nextSeed)
            : this(data, save, wallet, heroes, clock, nextSeed, new AcquisitionTuning(data))
        {
        }

        // Test-injection ctor (raw tuning values) — InternalsVisibleTo the EditMode tests.
        // validateData=false lets mechanics tests use partial data without the boot-time validator's Error logs.
        internal BreedingSlotService(IGameDataProvider data, SaveService save, IPlayerWallet wallet, IHeroCollection heroes,
            IClock clock, Func<int> nextSeed, AcquisitionTuning tuning, bool validateData = true)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
            _heroes = heroes ?? throw new ArgumentNullException(nameof(heroes));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _nextSeed = nextSeed ?? throw new ArgumentNullException(nameof(nextSeed));
            _tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));

            _configuredSlotCount = Math.Max(0, tuning.BreedingSlotCount);

            _save.Data.BreedingSlots ??= new List<BreedingSlotData>();
            SlotTimer.NormalizeCount(Slots, _configuredSlotCount, () => new BreedingSlotData(),
                s => s.Timer != null && s.Timer.InUse, "BreedingSlotService");
            for (int i = 0; i < Slots.Count; i++)
            {
                BreedingSlotData slot = Slots[i];
                // JsonUtility may hand back null nested objects for hand-edited / older saves.
                slot.Timer ??= new TimedSlotData();
                slot.PendingChild ??= new HeroInfo();

                // Corrupt-save defense (§8.4): a running slot without a valid child can never be claimed.
                if (slot.Timer.InUse && !slot.PendingChild.IsValid())
                {
                    Log.Error($"BreedingSlotService: slot {i} is in use but its pending child is invalid — slot cleared (corrupt save).");
                    ClearSlot(slot);
                }
            }

            if (validateData) LogDataIssues();
        }

        // Boot-time data check (shared rules with the Editor importer + shipped-data test).
        private void LogDataIssues()
        {
            List<DataIssue> issues = BreedingDataValidator.Validate(_tuning.BreedingEssenceType,
                _tuning.BreedingGoldCost, _tuning.BreedingEssenceCost,
                _tuning.BreedingTime1GSeconds, _tuning.BreedingTime2GSeconds, _tuning.BreedingTime3GSeconds,
                _tuning.BreedingCooldownSeconds, _tuning.BreedingSlotCount, _tuning.BreedingSpeedUpGemPerHour,
                _data.GetRows<EssenceTypeData>());
            for (int i = 0; i < issues.Count; i++)
            {
                if (issues[i].IsError) Log.Error("BreedingSlotService data: " + issues[i].Message);
                else Log.Warn("BreedingSlotService data: " + issues[i].Message);
            }
        }

        // ── Queries ──────────────────────────────────────────────────────
        public int SlotCount => Slots.Count;

        public int ConfiguredSlotCount => _configuredSlotCount;

        public BreedingCostView GetCost() =>
            new BreedingCostView(Math.Max(0, _tuning.BreedingGoldCost), _tuning.BreedingEssenceType, Math.Max(0, _tuning.BreedingEssenceCost));

        public BreedingSlotView GetSlot(int index)
        {
            if (index < 0 || index >= Slots.Count) return new BreedingSlotView(SlotState.Empty, TimeSpan.Zero, 0);

            DateTime now = _clock.UtcNow;
            BreedingSlotData slot = Slots[index];
            SlotState state = SlotTimer.State(slot.Timer, now);
            TimeSpan remaining = state == SlotState.Running ? SlotTimer.Remaining(slot.Timer, now) : TimeSpan.Zero;
            long skipCost = state == SlotState.Running ? SlotTimer.SkipGemCost(remaining, _tuning.BreedingSpeedUpGemPerHour) : 0;

            // Parent ids are Start inputs (safe to show); the child is deliberately never exposed.
            return state == SlotState.Empty
                ? new BreedingSlotView(state, remaining, skipCost)
                : new BreedingSlotView(state, remaining, skipCost, slot.Parent1Id, slot.Parent2Id);
        }

        // Only the configured range counts (an in-use extra kept from a larger old config is never a Start target).
        public int FindEmptySlot()
        {
            int limit = Math.Min(_configuredSlotCount, Slots.Count);
            for (int i = 0; i < limit; i++)
            {
                if (!Slots[i].Timer.InUse) return i;
            }
            return -1;
        }

        // Priority: GenerationLimit (permanent) before OnCooldown (time-released), spec §8.1.
        public ParentEligibility EvaluateParent(HeroInfo hero) => Evaluate(hero, _clock.UtcNow);

        private static ParentEligibility Evaluate(HeroInfo hero, DateTime now)
        {
            if (hero == null) return ParentEligibility.GenerationLimit; // not a usable parent; callers check existence first
            if (!hero.Genetic.CanBecomeParent()) return ParentEligibility.GenerationLimit;
            if (!hero.IsBreedReady(now)) return ParentEligibility.OnCooldown;
            return ParentEligibility.Ok;
        }

        // ── Start (spec §8.3) ────────────────────────────────────────────
        public BreedStartOutcome Start(int slotIndex, string parent1Id, string parent2Id)
        {
            // 1. Validation — no state change on any failure.
            if (slotIndex < 0 || slotIndex >= _configuredSlotCount || slotIndex >= Slots.Count)
                return BreedStartOutcome.Fail(AcquisitionFailReason.InvalidSlot);
            if (Slots[slotIndex].Timer.InUse) return BreedStartOutcome.Fail(AcquisitionFailReason.SlotBusy);

            HeroInfo p1 = string.IsNullOrEmpty(parent1Id) ? null : _heroes.Get(parent1Id);
            HeroInfo p2 = string.IsNullOrEmpty(parent2Id) ? null : _heroes.Get(parent2Id);
            if (p1 == null || p2 == null) return BreedStartOutcome.Fail(AcquisitionFailReason.InvalidParent);
            if (string.Equals(parent1Id, parent2Id, StringComparison.Ordinal)) return BreedStartOutcome.Fail(AcquisitionFailReason.SameParent);

            DateTime now = _clock.UtcNow;
            AcquisitionFailReason eligibility = ToFailReason(Evaluate(p1, now));
            if (eligibility != AcquisitionFailReason.None) return BreedStartOutcome.Fail(eligibility);
            eligibility = ToFailReason(Evaluate(p2, now));
            if (eligibility != AcquisitionFailReason.None) return BreedStartOutcome.Fail(eligibility);

            BreedingCostView cost = GetCost();
            if (!_wallet.CanAfford(CurrencyId.Gold, cost.Gold)) return BreedStartOutcome.Fail(AcquisitionFailReason.InsufficientGold);
            if (!_wallet.CanAfford(CurrencyId.Essence(cost.EssenceKey), cost.EssenceAmount))
                return BreedStartOutcome.Fail(AcquisitionFailReason.InsufficientEssence);

            // 2. Pure computation — still no state change.
            int seed = _nextSeed();
            BreedResult result = BreedingService.BreedChild(_data, p1, p2, _save.Data.UserId ?? string.Empty, seed, now);
            if (!result.Success)
            {
                return BreedStartOutcome.Fail(result.Reason switch
                {
                    BreedingValidation.OnCooldown => AcquisitionFailReason.ParentOnCooldown,
                    BreedingValidation.GenerationLimit => AcquisitionFailReason.ParentGenerationLimit,
                    _ => AcquisitionFailReason.InvalidParent,
                });
            }
            int duration = BreedTimeSeconds(p1.Genetic.Generation) + BreedTimeSeconds(p2.Genetic.Generation);

            // 3. Commit. Gold + Essence in ONE atomic spend.
            var costs = new[]
            {
                new CurrencyCost(CurrencyId.Gold, cost.Gold),
                new CurrencyCost(CurrencyId.Essence(cost.EssenceKey), cost.EssenceAmount),
            };
            // The wallet applies values BEFORE raising Changed, so a throwing subscriber means the spend already
            // happened: keep committing (state + Save in a finally) and rethrow afterwards.
            if (!TrySpendKeepingError(costs, out Exception spendError))
            {
                Log.Error("BreedingSlotService: TrySpend(Gold + Essence) failed after validation — commit aborted.");
                return BreedStartOutcome.Fail(AcquisitionFailReason.DataError);
            }

            try
            {
                // Parents are the collection-owned HeroInfo instances → SaveData.Heroes sees the cooldown on Save.
                int cooldown = Math.Max(0, _tuning.BreedingCooldownSeconds);
                p1.StartBreedCooldown(now, cooldown);
                p2.StartBreedCooldown(now, cooldown);

                BreedingSlotData slot = Slots[slotIndex];
                slot.PendingChild = result.Child;
                slot.Parent1Id = parent1Id;
                slot.Parent2Id = parent2Id;
                SlotTimer.Start(slot.Timer, now, duration);
            }
            finally
            {
                _save.Save();
            }
            Rethrow(spendError);

            Log.General($"BreedingSlotService: start slot={slotIndex} childGen={result.Child.Genetic.Generation} duration={duration}s.");
            return BreedStartOutcome.Ok(slotIndex);
        }

        // ── Claim / SkipAndClaim (spec §8.3) ─────────────────────────────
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

            BreedingSlotData data = Slots[slot];
            DateTime now = _clock.UtcNow;
            switch (SlotTimer.State(data.Timer, now))
            {
                case SlotState.Empty:
                    return AcquireOutcome.Fail(AcquisitionFailReason.SlotEmpty);

                case SlotState.Ready:
                    return CommitClaim(data, 0);

                default:
                    // The service value is authoritative (the UI's displayed price may be an hour-boundary behind).
                    long cost = SlotTimer.SkipGemCost(SlotTimer.Remaining(data.Timer, now), _tuning.BreedingSpeedUpGemPerHour);
                    if (!_wallet.CanAfford(CurrencyId.Gem, cost)) return AcquireOutcome.Fail(AcquisitionFailReason.InsufficientGem);
                    return CommitClaim(data, cost);
            }
        }

        // Shared claim commit. gemCost > 0 = skip: pay, FinishNow, then the same claim commit —
        // one Save in total. Everything that can fail runs before the first state change.
        private AcquireOutcome CommitClaim(BreedingSlotData slot, long gemCost)
        {
            HeroInfo child = slot.PendingChild;
            if (child == null || !child.IsValid())
            {
                Log.Error("BreedingSlotService: slot pending child is invalid — claim aborted, no state change.");
                return AcquireOutcome.Fail(AcquisitionFailReason.DataError);
            }

            int characterId = child.Genetic.CharacterId;
            CharacterData character = _data.GetById<CharacterData>(characterId);
            if (character == null)
            {
                Log.Error($"BreedingSlotService: child character {characterId} is not in CharacterTable — claim aborted, no state change.");
                return AcquireOutcome.Fail(AcquisitionFailReason.DataError);
            }

            // A corrupt / hand-edited save must not silently drop the child (HeroCollection.Add rejects duplicates).
            if (_heroes.Get(child.HeroId) != null)
            {
                Log.Error($"BreedingSlotService: pending child id '{child.HeroId}' already exists in the collection — claim aborted, no state change.");
                return AcquireOutcome.Fail(AcquisitionFailReason.DataError);
            }

            bool isNew = _heroes.GetByCharacterId(characterId).Count == 0; // §5.6 (a claim adds a single hero)
            HeroGrade grade = HeroGrades.Of(character);
            string heroId = child.HeroId;

            Exception spendError = null;
            if (gemCost > 0)
            {
                if (!TrySpendKeepingError(new[] { new CurrencyCost(CurrencyId.Gem, gemCost) }, out spendError))
                {
                    Log.Error($"BreedingSlotService: TrySpend(Gem, {gemCost}) failed after validation — commit aborted.");
                    return AcquireOutcome.Fail(AcquisitionFailReason.DataError);
                }
                SlotTimer.FinishNow(slot.Timer, _clock.UtcNow);
            }

            // Exception safety (same as RecruitService): HeroCollection.Add raises Changed synchronously, so ALL
            // slot mutations happen before Add and the single Save runs in a finally. A throw still propagates
            // to the caller, after state + file are consistent.
            ClearSlot(slot);
            child.Badges |= (int)HeroBadge.New; // collection NEW badge (spec §10.12)
            try
            {
                _heroes.Add(child);
            }
            finally
            {
                _save.Save();
            }
            Rethrow(spendError);

            Log.General($"BreedingSlotService: claimed hero={heroId} character={characterId} grade={grade} new={isNew} gemCost={gemCost}.");
            return AcquireOutcome.Ok(new AcquiredHero(heroId, characterId, grade, isNew));
        }

        // ── Internals ────────────────────────────────────────────────────

        // TrySpend after CanAfford validation. PlayerWallet applies values before raising Changed, so an exception
        // means the spend DID happen: report success + the error so the caller can finish its commit first.
        private bool TrySpendKeepingError(CurrencyCost[] costs, out Exception error)
        {
            error = null;
            try
            {
                return _wallet.TrySpend(costs);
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

        private static void ClearSlot(BreedingSlotData slot)
        {
            SlotTimer.Clear(slot.Timer);
            slot.PendingChild = new HeroInfo();
            slot.Parent1Id = null;
            slot.Parent2Id = null;
        }

        private static AcquisitionFailReason ToFailReason(ParentEligibility eligibility)
        {
            switch (eligibility)
            {
                case ParentEligibility.GenerationLimit: return AcquisitionFailReason.ParentGenerationLimit;
                case ParentEligibility.OnCooldown: return AcquisitionFailReason.ParentOnCooldown;
                default: return AcquisitionFailReason.None;
            }
        }

        // Time(1/2/3) = Breeding_Time_{n}G_Seconds. Parents are never above gen 3 (eligibility), anything else uses 3G.
        private int BreedTimeSeconds(int generation)
        {
            switch (generation)
            {
                case 1: return _tuning.BreedingTime1GSeconds;
                case 2: return _tuning.BreedingTime2GSeconds;
                default: return _tuning.BreedingTime3GSeconds;
            }
        }
    }
}
