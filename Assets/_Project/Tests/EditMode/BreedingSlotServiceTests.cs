using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Genetics;
using FantasyManager.Hero;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// acquisition spec §8 / §16 — BreedingSlotService: parent eligibility priority, Start validation order with
    /// zero state change / zero saves on every failure, commit effects (atomic Gold + Essence spend, both parents
    /// on cooldown, PendingChild + parent ids stored, duration = sum of generation times), seed determinism vs a
    /// direct BreedChild, Claim / SkipAndClaim (price boundaries, NEW badge, throwing Changed subscriber), corrupt
    /// slot load hardening, save round trip and preserved extra slots. Clock = FakeClock, seed fixed.
    /// </summary>
    public class BreedingSlotServiceTests
    {
        private const string Owner = "owner-1";
        private const int Seed = 777;
        private static readonly DateTime T0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private readonly List<string> _paths = new();

        private sealed class Ctx
        {
            public CountingSaveService Save;
            public PlayerWallet Wallet;
            public HeroCollection Heroes;
            public FakeClock Clock;
            public BreedingSlotService Breeding;
            public FakeGameData Data;
            public string Path;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (string path in _paths)
            {
                if (File.Exists(path)) File.Delete(path);
            }
            _paths.Clear();
        }

        // ── Fixtures ─────────────────────────────────────────────────────

        private static FakeGameData BuildData()
        {
            var data = new FakeGameData();
            data.Add(new CharacterData { Id = 1, DisplayName = "C1", ClassId = "Warrior", Grade = "SR", InitialPersonalityId = 2, InitialBasicSkillId = 3 });
            data.Add(new CharacterData { Id = 2, DisplayName = "C2", ClassId = "Archer", Grade = "R", InitialPersonalityId = 2, InitialBasicSkillId = 3 });
            data.Add(new EssenceTypeData { Id = 1, Key = "General", DisplayName = "혈통 에센스" });
            for (int id = 1; id <= 7; id++)
            {
                data.Add(new PersonalityAlleleData { Id = id, AlleleName = $"P{id}", Dominance = "Dominant" });
                data.Add(new SkillBasicAlleleData { Id = id, AlleleName = $"S{id}", Dominance = "Dominant" });
                data.Add(new LeaderTraitData { Id = id, DisplayName = $"L{id}", Dominance = "Dominant" });
            }
            return data;
        }

        // Distinct generation times so a wrong sum cannot hide behind equal values.
        private static AcquisitionTuning Tuning(int time1 = 100, int time2 = 1000, int time3 = 10000,
            int gold = 1000, int essence = 3, int cooldown = 5000, int gemPerHour = 10, int slots = 3) =>
            new AcquisitionTuning(breedingGoldCost: gold, breedingEssenceCost: essence,
                breedingTime1GSeconds: time1, breedingTime2GSeconds: time2, breedingTime3GSeconds: time3,
                breedingSlotCount: slots, breedingSpeedUpGemPerHour: gemPerHour, breedingCooldownSeconds: cooldown);

        private static HeroInfo Gen(string id, int generation, int characterId = 1, int personality = 2, int skill = 3)
        {
            var hero = new HeroInfo
            {
                HeroId = id,
                OwnerPlayerId = Owner,
                Genetic = new HeroGeneticInfo
                {
                    CharacterId = characterId,
                    ExpressedPersonality = personality,
                    ExpressedBasicSkill = skill,
                    ExpressedLeaderTrait = 1,
                    Generation = generation,
                },
            };
            hero.Genetic.PersonalityPool.AddAllele(personality, 2);
            hero.Genetic.BasicSkillPool.AddAllele(skill, 2);
            hero.Genetic.LeaderTraitPool.AddAllele(1, 2);
            if (generation > 1)
            {
                hero.Genetic.Parent1 = Snapshot(characterId, personality, skill, generation - 1);
                hero.Genetic.Parent2 = Snapshot(characterId, personality, skill, generation - 1);
            }
            return hero;
        }

        private static ParentSnapshot Snapshot(int characterId, int personality, int skill, int generation) => new ParentSnapshot
        {
            CharacterId = characterId, ExpressedPersonality = personality, ExpressedBasicSkill = skill,
            ExpressedLeaderTrait = 1, Generation = generation, PersonalityPoolSize = 2, BasicSkillPoolSize = 2, LeaderTraitPoolSize = 2,
        };

        // Heroes "a" and "b" (gen 1, ready) are always present.
        private Ctx Create(long gold = 100000, long essence = 30, long gem = 0, int seed = Seed,
            AcquisitionTuning tuning = null, Action<SaveData> prepare = null, bool validate = false,
            FakeGameData data = null, params HeroInfo[] extraHeroes)
        {
            string path = MetaUiTestSupport.TempSavePath("breeding");
            _paths.Add(path);

            var save = new CountingSaveService(path);
            save.Load();
            save.Data.UserId = Owner;
            save.Data.Wallet.Initialized = true;
            save.Data.Wallet.Gold = gold;
            save.Data.Wallet.Gem = gem;
            save.Data.Wallet.Essences.Add(new EssenceAmountData { Key = "General", Amount = essence });
            prepare?.Invoke(save.Data);

            data ??= BuildData();
            var clock = new FakeClock(T0);
            var wallet = new PlayerWallet(data, save);
            var heroes = new HeroCollection(save);
            heroes.Load();
            var breeding = new BreedingSlotService(data, save, wallet, heroes, clock, () => seed, tuning ?? Tuning(), validate);

            heroes.Add(Gen("a", 1));
            heroes.Add(Gen("b", 1));
            foreach (HeroInfo hero in extraHeroes) heroes.Add(hero);

            return new Ctx { Save = save, Wallet = wallet, Heroes = heroes, Clock = clock, Breeding = breeding, Data = data, Path = path };
        }

        private static long Essence(Ctx c) => c.Wallet.Get(CurrencyId.Essence("General"));

        // The "no state change, no save" contract of every failed Start.
        private static void AssertUntouched(Ctx c, long gold, long essence, int saves = 0)
        {
            Assert.AreEqual(gold, c.Wallet.Get(CurrencyId.Gold), "gold unchanged");
            Assert.AreEqual(essence, Essence(c), "essence unchanged");
            Assert.AreEqual(saves, c.Save.SaveCount, "no save on failure");
            foreach (HeroInfo hero in c.Heroes.GetAll())
            {
                Assert.AreEqual(0, hero.BreedCooldownEndsAtTicks, $"{hero.HeroId}: cooldown untouched");
            }
        }

        // ── Eligibility ──────────────────────────────────────────────────

        [Test]
        public void EvaluateParent_GenerationLimitBeatsCooldown_AndCooldownReleasesWithTheClock()
        {
            Ctx c = Create();
            HeroInfo fresh = c.Heroes.Get("a");
            HeroInfo gen4 = Gen("g4", 4);
            HeroInfo gen4Cooling = Gen("g4c", 4);
            gen4Cooling.StartBreedCooldown(T0, 3600);
            HeroInfo cooling = Gen("cool", 1);
            cooling.StartBreedCooldown(T0, 3600);

            Assert.AreEqual(ParentEligibility.Ok, c.Breeding.EvaluateParent(fresh));
            Assert.AreEqual(ParentEligibility.GenerationLimit, c.Breeding.EvaluateParent(gen4));
            Assert.AreEqual(ParentEligibility.GenerationLimit, c.Breeding.EvaluateParent(gen4Cooling), "permanent reason wins");
            Assert.AreEqual(ParentEligibility.OnCooldown, c.Breeding.EvaluateParent(cooling));

            c.Clock.Advance(TimeSpan.FromSeconds(3599));
            Assert.AreEqual(ParentEligibility.OnCooldown, c.Breeding.EvaluateParent(cooling));
            c.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.AreEqual(ParentEligibility.Ok, c.Breeding.EvaluateParent(cooling), "cooldown over at exactly the end tick");
            Assert.AreEqual(ParentEligibility.GenerationLimit, c.Breeding.EvaluateParent(gen4Cooling));
        }

        // ── Start validation (order + no state change) ───────────────────

        [Test]
        public void Start_InvalidSlot_BeyondConfiguredOrNegative()
        {
            Ctx c = Create();
            foreach (int slot in new[] { -1, 3, 99 })
            {
                BreedStartOutcome outcome = c.Breeding.Start(slot, "a", "b");
                Assert.IsFalse(outcome.Success);
                Assert.AreEqual(AcquisitionFailReason.InvalidSlot, outcome.Reason);
                Assert.AreEqual(-1, outcome.SlotIndex);
            }
            AssertUntouched(c, 100000, 30);
        }

        [Test]
        public void Start_SlotBusy_IsReportedBeforeAnyParentCheck()
        {
            Ctx c = Create();
            Assert.IsTrue(c.Breeding.Start(0, "a", "b").Success);
            long gold = c.Wallet.Get(CurrencyId.Gold);
            long essence = Essence(c);

            BreedStartOutcome outcome = c.Breeding.Start(0, "missing", "missing");

            Assert.AreEqual(AcquisitionFailReason.SlotBusy, outcome.Reason);
            Assert.AreEqual(gold, c.Wallet.Get(CurrencyId.Gold));
            Assert.AreEqual(essence, Essence(c));
            Assert.AreEqual(1, c.Save.SaveCount, "only the first Start saved");
        }

        [Test]
        public void Start_InvalidParent_UnknownNullOrEmpty()
        {
            Ctx c = Create();
            var cases = new (string p1, string p2)[] { ("a", "missing"), ("missing", "b"), (null, "b"), ("a", ""), ("missing", "missing") };
            foreach ((string p1, string p2) in cases)
            {
                BreedStartOutcome outcome = c.Breeding.Start(0, p1, p2);
                Assert.AreEqual(AcquisitionFailReason.InvalidParent, outcome.Reason, $"{p1} / {p2}");
            }
            AssertUntouched(c, 100000, 30);
        }

        [Test]
        public void Start_SameParent_IsRejectedAfterExistenceCheck()
        {
            Ctx c = Create();

            Assert.AreEqual(AcquisitionFailReason.SameParent, c.Breeding.Start(0, "a", "a").Reason);
            AssertUntouched(c, 100000, 30);
        }

        [Test]
        public void Start_ParentEligibility_FirstParentFirst_GenerationLimitBeforeCooldown()
        {
            HeroInfo limit = Gen("lim", 4);
            HeroInfo cooling = Gen("cool", 1);
            cooling.BreedCooldownEndsAtTicks = T0.AddHours(8).Ticks;
            HeroInfo limitAndCooling = Gen("both", 4);
            limitAndCooling.BreedCooldownEndsAtTicks = T0.AddHours(8).Ticks;
            Ctx c = Create(extraHeroes: new[] { limit, cooling, limitAndCooling });

            Assert.AreEqual(AcquisitionFailReason.ParentOnCooldown, c.Breeding.Start(0, "cool", "lim").Reason, "parent 1 is evaluated first");
            Assert.AreEqual(AcquisitionFailReason.ParentGenerationLimit, c.Breeding.Start(0, "lim", "cool").Reason);
            Assert.AreEqual(AcquisitionFailReason.ParentGenerationLimit, c.Breeding.Start(0, "a", "lim").Reason);
            Assert.AreEqual(AcquisitionFailReason.ParentOnCooldown, c.Breeding.Start(0, "a", "cool").Reason);
            Assert.AreEqual(AcquisitionFailReason.ParentGenerationLimit, c.Breeding.Start(0, "both", "a").Reason);
            Assert.AreEqual(0, c.Save.SaveCount);
            Assert.AreEqual(100000, c.Wallet.Get(CurrencyId.Gold));
            Assert.AreEqual(30, Essence(c));
        }

        [Test]
        public void Start_Resources_GoldReportedBeforeEssence_AndEligibilityBeforeResources()
        {
            Ctx poorBoth = Create(gold: 999, essence: 2);
            Assert.AreEqual(AcquisitionFailReason.InsufficientGold, poorBoth.Breeding.Start(0, "a", "b").Reason, "both short → Gold first");
            AssertUntouched(poorBoth, 999, 2);

            Ctx noEssence = Create(gold: 1000, essence: 2);
            Assert.AreEqual(AcquisitionFailReason.InsufficientEssence, noEssence.Breeding.Start(0, "a", "b").Reason);
            AssertUntouched(noEssence, 1000, 2);

            HeroInfo limit = Gen("lim", 4);
            Ctx poorAndLimit = Create(gold: 0, essence: 0, extraHeroes: new[] { limit });
            Assert.AreEqual(AcquisitionFailReason.ParentGenerationLimit, poorAndLimit.Breeding.Start(0, "a", "lim").Reason);
        }

        [Test]
        public void Start_BreedChildFailure_IsMapped_AndLeavesNothingChanged()
        {
            // A parent owned by someone else passes every service check but BreedChild rejects it → InvalidParent.
            HeroInfo foreign = Gen("foreign", 1);
            foreign.OwnerPlayerId = "someone-else";
            Ctx c = Create(extraHeroes: new[] { foreign });

            Assert.AreEqual(AcquisitionFailReason.InvalidParent, c.Breeding.Start(0, "a", "foreign").Reason);
            AssertUntouched(c, 100000, 30);
            Assert.AreEqual(SlotState.Empty, c.Breeding.GetSlot(0).State);
        }

        // ── Start commit ─────────────────────────────────────────────────

        [Test]
        public void Start_Success_CommitsEverythingAtomically_WithOneSave()
        {
            Ctx c = Create();
            var changed = new List<CurrencyId>();
            c.Wallet.Changed += changed.Add;

            BreedStartOutcome outcome = c.Breeding.Start(1, "a", "b");

            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.AreEqual(1, outcome.SlotIndex);
            Assert.AreEqual(100000 - 1000, c.Wallet.Get(CurrencyId.Gold));
            Assert.AreEqual(30 - 3, Essence(c));
            CollectionAssert.AreEquivalent(new[] { CurrencyId.Gold, CurrencyId.Essence("General") }, changed, "one Changed per currency");
            Assert.AreEqual(1, changed.FindAll(id => id == CurrencyId.Gold).Count);

            long expectedEnd = T0.AddSeconds(5000).Ticks;
            Assert.AreEqual(expectedEnd, c.Heroes.Get("a").BreedCooldownEndsAtTicks);
            Assert.AreEqual(expectedEnd, c.Heroes.Get("b").BreedCooldownEndsAtTicks);

            BreedingSlotData slot = c.Save.Data.BreedingSlots[1];
            Assert.IsTrue(slot.Timer.InUse);
            Assert.IsTrue(slot.PendingChild.IsValid());
            Assert.AreEqual("a", slot.Parent1Id);
            Assert.AreEqual("b", slot.Parent2Id);
            Assert.AreEqual(1, c.Save.SaveCount, "exactly one save per commit");
            Assert.AreEqual(2, c.Heroes.Count, "the child is NOT in the collection until claimed");
        }

        [Test]
        public void Start_Duration_IsTheSumOfBothParentsGenerationTimes()
        {
            // time1 = 100, time2 = 1000, time3 = 10000
            Ctx mixed = Create(extraHeroes: new[] { Gen("g2", 2) });
            Assert.IsTrue(mixed.Breeding.Start(0, "g2", "a").Success);
            Assert.AreEqual(TimeSpan.FromSeconds(1000 + 100), mixed.Breeding.GetSlot(0).Remaining);

            Ctx oneOne = Create();
            Assert.IsTrue(oneOne.Breeding.Start(0, "a", "b").Success);
            Assert.AreEqual(TimeSpan.FromSeconds(200), oneOne.Breeding.GetSlot(0).Remaining);

            Ctx threes = Create(extraHeroes: new[] { Gen("g3a", 3), Gen("g3b", 3) });
            Assert.IsTrue(threes.Breeding.Start(0, "g3a", "g3b").Success);
            Assert.AreEqual(TimeSpan.FromSeconds(20000), threes.Breeding.GetSlot(0).Remaining);
        }

        [Test]
        public void Start_SameSeed_ProducesTheSameChildGeneticAsADirectBreedChild()
        {
            Ctx c = Create(seed: 4321, extraHeroes: new[] { Gen("x", 1, characterId: 2, personality: 4, skill: 5) });
            BreedResult direct = BreedingService.BreedChild(c.Data, c.Heroes.Get("a"), c.Heroes.Get("x"), Owner, 4321, T0);
            Assert.IsTrue(direct.Success);

            Assert.IsTrue(c.Breeding.Start(0, "a", "x").Success);

            HeroGeneticInfo stored = c.Save.Data.BreedingSlots[0].PendingChild.Genetic;
            HeroGeneticInfo expected = direct.Child.Genetic;
            Assert.AreEqual(expected.CharacterId, stored.CharacterId);
            Assert.AreEqual(expected.ExpressedPersonality, stored.ExpressedPersonality);
            Assert.AreEqual(expected.ExpressedBasicSkill, stored.ExpressedBasicSkill);
            Assert.AreEqual(expected.Generation, stored.Generation);
            Assert.AreEqual(4321, stored.BirthSeed);
            Assert.IsTrue(expected.PersonalityPool.Equals(stored.PersonalityPool));
            Assert.IsTrue(expected.BasicSkillPool.Equals(stored.BasicSkillPool));
            Assert.AreEqual(expected.Parent1.CharacterId, stored.Parent1.CharacterId);
            Assert.AreEqual(expected.Parent2.CharacterId, stored.Parent2.CharacterId);
        }

        [Test]
        public void Start_PutsBothParentsOnCooldown_ReleasedByTheClock()
        {
            Ctx c = Create();
            Assert.IsTrue(c.Breeding.Start(0, "a", "b").Success);

            Assert.AreEqual(ParentEligibility.OnCooldown, c.Breeding.EvaluateParent(c.Heroes.Get("a")));
            Assert.AreEqual(AcquisitionFailReason.ParentOnCooldown, c.Breeding.Start(1, "a", "b").Reason);

            c.Clock.Advance(TimeSpan.FromSeconds(5000));
            Assert.AreEqual(ParentEligibility.Ok, c.Breeding.EvaluateParent(c.Heroes.Get("a")));
            Assert.IsTrue(c.Breeding.Start(1, "a", "b").Success);
        }

        [Test]
        public void GetSlot_ExposesParentIds_OnlyWhileNotEmpty_NeverTheChild()
        {
            Ctx c = Create();
            Assert.IsNull(c.Breeding.GetSlot(0).Parent1Id);

            c.Breeding.Start(0, "a", "b");
            BreedingSlotView running = c.Breeding.GetSlot(0);
            Assert.AreEqual(SlotState.Running, running.State);
            Assert.AreEqual("a", running.Parent1Id);
            Assert.AreEqual("b", running.Parent2Id);

            c.Clock.Advance(TimeSpan.FromSeconds(200));
            Assert.AreEqual(SlotState.Ready, c.Breeding.GetSlot(0).State);
            Assert.AreEqual("a", c.Breeding.GetSlot(0).Parent1Id);

            Assert.IsTrue(c.Breeding.Claim(0).Success);
            BreedingSlotView empty = c.Breeding.GetSlot(0);
            Assert.AreEqual(SlotState.Empty, empty.State);
            Assert.IsNull(empty.Parent1Id);
            Assert.AreEqual(SlotState.Empty, c.Breeding.GetSlot(99).State);
        }

        [Test]
        public void GetCost_ReflectsTuning()
        {
            Ctx c = Create(tuning: Tuning(gold: 1500, essence: 4));

            BreedingCostView cost = c.Breeding.GetCost();

            Assert.AreEqual(1500, cost.Gold);
            Assert.AreEqual("General", cost.EssenceKey);
            Assert.AreEqual(4, cost.EssenceAmount);
        }

        // ── Claim ────────────────────────────────────────────────────────

        [Test]
        public void Claim_AddsTheChildWithNew_ClearsTheSlot_AndSavesOnce()
        {
            Ctx c = Create();
            c.Breeding.Start(0, "a", "b");
            string childId = c.Save.Data.BreedingSlots[0].PendingChild.HeroId;
            int childCharacter = c.Save.Data.BreedingSlots[0].PendingChild.Genetic.CharacterId;
            c.Clock.Advance(TimeSpan.FromSeconds(200));
            int savesBefore = c.Save.SaveCount;

            AcquireOutcome outcome = c.Breeding.Claim(0);

            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.AreEqual(childId, outcome.Hero.HeroId);
            Assert.AreEqual(childCharacter, outcome.Hero.CharacterId);
            Assert.AreEqual(HeroGrade.SR, outcome.Hero.Grade, "both parents are character 1 (SR) → so is the child");
            HeroInfo child = c.Heroes.Get(childId);
            Assert.IsNotNull(child);
            Assert.IsTrue(child.HasBadge(HeroBadge.New), "NEW badge (spec §10.12)");
            Assert.AreEqual(Owner, child.OwnerPlayerId);
            Assert.AreEqual(1, c.Heroes.CountWithBadge(HeroBadge.New));

            BreedingSlotData slot = c.Save.Data.BreedingSlots[0];
            Assert.IsFalse(slot.Timer.InUse);
            Assert.IsFalse(slot.PendingChild.IsValid(), "PendingChild reset");
            Assert.IsNull(slot.Parent1Id);
            Assert.IsNull(slot.Parent2Id);
            Assert.AreEqual(savesBefore + 1, c.Save.SaveCount);

            var reloaded = new SaveService(c.Path);
            reloaded.Load();
            Assert.IsTrue(reloaded.Data.Heroes.Exists(h => h.HeroId == childId), "child persisted");
        }

        [Test]
        public void Claim_IsNew_ReflectsWhetherTheCharacterIsOwned()
        {
            // Every parent is character 1 → the child is character 1, which is already owned.
            Ctx owned = Create();
            owned.Breeding.Start(0, "a", "b");
            owned.Clock.Advance(TimeSpan.FromSeconds(200));
            Assert.IsFalse(owned.Breeding.Claim(0).Hero.IsNew);
        }

        [Test]
        public void Claim_RejectsInvalidEmptyAndRunningSlots_WithoutChangingState()
        {
            Ctx c = Create();
            c.Breeding.Start(0, "a", "b");
            c.Clock.Advance(TimeSpan.FromSeconds(199));
            int heroes = c.Heroes.Count;
            int saves = c.Save.SaveCount;

            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Breeding.Claim(-1).Reason);
            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Breeding.Claim(99).Reason);
            Assert.AreEqual(AcquisitionFailReason.SlotEmpty, c.Breeding.Claim(1).Reason);
            Assert.AreEqual(AcquisitionFailReason.SlotNotReady, c.Breeding.Claim(0).Reason);

            Assert.AreEqual(heroes, c.Heroes.Count);
            Assert.AreEqual(saves, c.Save.SaveCount);
            Assert.AreEqual(SlotState.Running, c.Breeding.GetSlot(0).State);
        }

        [Test]
        public void Claim_ThrowingChangedSubscriber_StillSavesAndClearsTheSlot()
        {
            Ctx c = Create();
            c.Breeding.Start(0, "a", "b");
            string childId = c.Save.Data.BreedingSlots[0].PendingChild.HeroId;
            c.Clock.Advance(TimeSpan.FromSeconds(200));
            int savesBefore = c.Save.SaveCount;
            c.Heroes.Changed += () => throw new InvalidOperationException("subscriber boom");

            Assert.Throws<InvalidOperationException>(() => c.Breeding.Claim(0));

            Assert.IsNotNull(c.Heroes.Get(childId), "the child was added before the subscriber threw");
            Assert.AreEqual(SlotState.Empty, c.Breeding.GetSlot(0).State, "slot cleared BEFORE Add");
            Assert.IsFalse(c.Save.Data.BreedingSlots[0].PendingChild.IsValid());
            Assert.AreEqual(savesBefore + 1, c.Save.SaveCount, "Save ran in the finally");

            var reloaded = new SaveService(c.Path);
            reloaded.Load();
            Assert.IsFalse(reloaded.Data.BreedingSlots[0].Timer.InUse);
            Assert.IsTrue(reloaded.Data.Heroes.Exists(h => h.HeroId == childId));
        }

        [Test]
        public void Claim_ChildIdAlreadyInCollection_IsDataError_NoStateChange_NoSave()
        {
            Ctx c = Create();
            c.Breeding.Start(0, "a", "b");
            string childId = c.Save.Data.BreedingSlots[0].PendingChild.HeroId;
            c.Heroes.Add(Gen(childId, 1)); // corrupt / hand-edited save: the id is taken
            c.Clock.Advance(TimeSpan.FromSeconds(200));
            int saves = c.Save.SaveCount;
            int heroCount = c.Heroes.Count;

            LogAssert.Expect(UnityEngine.LogType.Error, new Regex("already exists in the collection"));
            AcquireOutcome outcome = c.Breeding.Claim(0);

            Assert.AreEqual(AcquisitionFailReason.DataError, outcome.Reason);
            Assert.IsTrue(c.Save.Data.BreedingSlots[0].Timer.InUse, "the child is not dropped");
            Assert.AreEqual(saves, c.Save.SaveCount);
            Assert.AreEqual(heroCount, c.Heroes.Count);
        }

        [Test]
        public void Start_ThrowingWalletSubscriber_StillCommitsAndPersists()
        {
            Ctx c = Create();
            c.Wallet.Changed += _ => throw new InvalidOperationException("wallet boom");

            Assert.Throws<InvalidOperationException>(() => c.Breeding.Start(0, "a", "b"));

            Assert.AreEqual(100000 - 1000, c.Wallet.Get(CurrencyId.Gold), "the spend already happened");
            Assert.AreEqual(SlotState.Running, c.Breeding.GetSlot(0).State, "slot committed despite the throw");
            Assert.AreEqual(T0.AddSeconds(5000).Ticks, c.Heroes.Get("a").BreedCooldownEndsAtTicks);
            Assert.AreEqual(1, c.Save.SaveCount, "Save ran in the finally");

            var reloaded = new SaveService(c.Path);
            reloaded.Load();
            Assert.IsTrue(reloaded.Data.BreedingSlots[0].Timer.InUse);
            Assert.AreEqual(100000 - 1000, reloaded.Data.Wallet.Gold);
        }

        [Test]
        public void SkipAndClaim_ThrowingWalletSubscriber_StillClaimsAndPersists()
        {
            Ctx c = TwoHourCtx(gem: 1000);
            int savesBefore = c.Save.SaveCount;
            c.Wallet.Changed += _ => throw new InvalidOperationException("wallet boom");

            Assert.Throws<InvalidOperationException>(() => c.Breeding.SkipAndClaim(0));

            Assert.AreEqual(SlotState.Empty, c.Breeding.GetSlot(0).State);
            Assert.AreEqual(3, c.Heroes.Count, "child added");
            Assert.AreEqual(980, c.Wallet.Get(CurrencyId.Gem));
            Assert.AreEqual(savesBefore + 1, c.Save.SaveCount);

            var reloaded = new SaveService(c.Path);
            reloaded.Load();
            Assert.IsFalse(reloaded.Data.BreedingSlots[0].Timer.InUse);
            Assert.AreEqual(3, reloaded.Data.Heroes.Count);
        }

        [Test]
        public void Start_CooldownsArePersisted_WhenHeroesCameFromLoadWithoutAnyAddAfterwards()
        {
            string path = MetaUiTestSupport.TempSavePath("breeding_persist");
            _paths.Add(path);

            // Session 1: write a save that holds heroes a and b.
            var first = new SaveService(path);
            first.Load();
            first.Data.UserId = Owner;
            first.Data.Wallet.Initialized = true;
            first.Data.Wallet.Gold = 100000;
            first.Data.Wallet.Essences.Add(new EssenceAmountData { Key = "General", Amount = 30 });
            var firstHeroes = new HeroCollection(first);
            firstHeroes.Load();
            firstHeroes.Add(Gen("a", 1));
            firstHeroes.Add(Gen("b", 1));
            first.Save();

            // Session 2: fresh load, heroes only via Load (no Add), then Start.
            FakeGameData data = BuildData();
            var second = new CountingSaveService(path);
            second.Load();
            var heroes = new HeroCollection(second);
            heroes.Load();
            var clock = new FakeClock(T0);
            var breeding = new BreedingSlotService(data, second, new PlayerWallet(data, second), heroes, clock, () => Seed, Tuning(), false);
            Assert.IsTrue(breeding.Start(0, "a", "b").Success);

            // Session 3: everything must be in the file.
            var third = new SaveService(path);
            third.Load();
            long expectedEnd = T0.AddSeconds(5000).Ticks;
            Assert.AreEqual(2, third.Data.Heroes.Count);
            foreach (HeroInfo hero in third.Data.Heroes)
            {
                Assert.AreEqual(expectedEnd, hero.BreedCooldownEndsAtTicks, hero.HeroId + " cooldown persisted");
            }
            BreedingSlotData slot = third.Data.BreedingSlots[0];
            Assert.IsTrue(slot.Timer.InUse);
            Assert.IsTrue(slot.PendingChild.IsValid());
            Assert.AreEqual("a", slot.Parent1Id);
            Assert.AreEqual("b", slot.Parent2Id);
        }

        [Test]
        public void Claim_UnknownChildCharacter_IsDataError_AndKeepsTheSlot()
        {
            Ctx c = Create();
            c.Breeding.Start(0, "a", "b");
            c.Save.Data.BreedingSlots[0].PendingChild.Genetic.CharacterId = 777; // data rolled back after Start
            c.Clock.Advance(TimeSpan.FromSeconds(200));

            LogAssert.Expect(UnityEngine.LogType.Error, new Regex("child character 777"));
            AcquireOutcome outcome = c.Breeding.Claim(0);

            Assert.AreEqual(AcquisitionFailReason.DataError, outcome.Reason);
            Assert.IsTrue(c.Save.Data.BreedingSlots[0].Timer.InUse);
            Assert.AreEqual(2, c.Heroes.Count);
        }

        // ── SkipAndClaim ─────────────────────────────────────────────────

        // 3600s per generation-1 parent → exactly 2h remaining after Start. 10 gems per hour.
        private Ctx TwoHourCtx(long gem)
        {
            Ctx c = Create(gem: gem, tuning: Tuning(time1: 3600));
            Assert.IsTrue(c.Breeding.Start(0, "a", "b").Success);
            return c;
        }

        [Test]
        public void SkipGemCost_AtHourBoundaries()
        {
            Ctx c = TwoHourCtx(gem: 0);

            Assert.AreEqual(20, c.Breeding.GetSlot(0).SkipGemCost, "exactly 2h left");
            c.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.AreEqual(20, c.Breeding.GetSlot(0).SkipGemCost, "1:59:59 rounds up to 2h");
            c.Clock.Advance(TimeSpan.FromSeconds(3599));
            Assert.AreEqual(10, c.Breeding.GetSlot(0).SkipGemCost, "exactly 1h left");
            c.Clock.Advance(TimeSpan.FromSeconds(3599));
            Assert.AreEqual(10, c.Breeding.GetSlot(0).SkipGemCost, "1s left rounds up to 1h");
            c.Clock.Advance(TimeSpan.FromSeconds(1));

            BreedingSlotView ready = c.Breeding.GetSlot(0);
            Assert.AreEqual(SlotState.Ready, ready.State);
            Assert.AreEqual(0, ready.SkipGemCost);
        }

        [Test]
        public void SkipAndClaim_Running_PaysTheServiceComputedCost_ClaimsAndSavesOnce()
        {
            Ctx c = TwoHourCtx(gem: 1000);
            c.Clock.Advance(TimeSpan.FromHours(1)); // exactly 1h left → 10 gems
            int savesBefore = c.Save.SaveCount;
            var changed = new List<CurrencyId>();
            c.Wallet.Changed += changed.Add;

            AcquireOutcome outcome = c.Breeding.SkipAndClaim(0);

            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.AreEqual(990, c.Wallet.Get(CurrencyId.Gem));
            CollectionAssert.AreEqual(new[] { CurrencyId.Gem }, changed);
            Assert.IsTrue(c.Heroes.Get(outcome.Hero.HeroId).HasBadge(HeroBadge.New));
            Assert.AreEqual(SlotState.Empty, c.Breeding.GetSlot(0).State);
            Assert.AreEqual(savesBefore + 1, c.Save.SaveCount, "one save for pay + finish + claim");
        }

        [Test]
        public void SkipAndClaim_InsufficientGem_LeavesEverythingUnchanged()
        {
            Ctx c = TwoHourCtx(gem: 19); // price is 20
            int savesBefore = c.Save.SaveCount;

            AcquireOutcome outcome = c.Breeding.SkipAndClaim(0);

            Assert.AreEqual(AcquisitionFailReason.InsufficientGem, outcome.Reason);
            Assert.AreEqual(19, c.Wallet.Get(CurrencyId.Gem));
            Assert.AreEqual(SlotState.Running, c.Breeding.GetSlot(0).State);
            Assert.AreEqual(2, c.Heroes.Count);
            Assert.AreEqual(savesBefore, c.Save.SaveCount);
        }

        [Test]
        public void SkipAndClaim_Ready_IsFree_Empty_And_InvalidSlot_AreRejected()
        {
            Ctx c = TwoHourCtx(gem: 0);
            Assert.AreEqual(AcquisitionFailReason.SlotEmpty, c.Breeding.SkipAndClaim(1).Reason);
            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Breeding.SkipAndClaim(9).Reason);

            c.Clock.Advance(TimeSpan.FromHours(2));
            AcquireOutcome outcome = c.Breeding.SkipAndClaim(0);

            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.AreEqual(0, c.Wallet.Get(CurrencyId.Gem));
            Assert.AreEqual(3, c.Heroes.Count);
        }

        // ── Load hardening / slot list / persistence ─────────────────────

        [Test]
        public void Load_RunningSlotWithoutValidChild_IsClearedWithAnError()
        {
            LogAssert.Expect(UnityEngine.LogType.Error, new Regex("slot 0 is in use but its pending child is invalid"));
            Ctx c = Create(prepare: d =>
            {
                var corrupt = new BreedingSlotData { Parent1Id = "a", Parent2Id = "b" }; // PendingChild stays the empty default
                SlotTimer.Start(corrupt.Timer, T0, 3600);
                d.BreedingSlots.Add(corrupt);
            });

            BreedingSlotData slot = c.Save.Data.BreedingSlots[0];
            Assert.IsFalse(slot.Timer.InUse);
            Assert.IsNull(slot.Parent1Id);
            Assert.AreEqual(SlotState.Empty, c.Breeding.GetSlot(0).State);
            Assert.AreEqual(0, c.Breeding.FindEmptySlot(), "the cleared slot is usable again");
        }

        [Test]
        public void Load_EmptySlotWithGarbageChild_IsIgnored()
        {
            Ctx c = Create(prepare: d => d.BreedingSlots.Add(new BreedingSlotData())); // !InUse, invalid child: fine

            Assert.AreEqual(SlotState.Empty, c.Breeding.GetSlot(0).State);
            Assert.AreEqual(3, c.Breeding.SlotCount);
        }

        [Test]
        public void SaveRoundTrip_KeepsSlotChildAndParentIds()
        {
            Ctx c = Create();
            c.Breeding.Start(2, "a", "b");
            string childId = c.Save.Data.BreedingSlots[2].PendingChild.HeroId;

            var reloaded = new CountingSaveService(c.Path);
            reloaded.Load();
            var wallet = new PlayerWallet(c.Data, reloaded);
            var heroes = new HeroCollection(reloaded);
            heroes.Load();
            var again = new BreedingSlotService(c.Data, reloaded, wallet, heroes, c.Clock, () => Seed, Tuning(), false);

            BreedingSlotView view = again.GetSlot(2);
            Assert.AreEqual(SlotState.Running, view.State);
            Assert.AreEqual("a", view.Parent1Id);
            Assert.AreEqual("b", view.Parent2Id);
            Assert.AreEqual(childId, reloaded.Data.BreedingSlots[2].PendingChild.HeroId);
            Assert.IsTrue(reloaded.Data.BreedingSlots[2].PendingChild.IsValid());

            c.Clock.Advance(TimeSpan.FromSeconds(200));
            AcquireOutcome outcome = again.Claim(2);
            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.AreEqual(childId, outcome.Hero.HeroId);
        }

        [Test]
        public void ExtraInUseSlot_IsKeptClaimOnly_AndNeverAStartTarget()
        {
            LogAssert.Expect(UnityEngine.LogType.Warning, new Regex("slot 3 is in use beyond the configured count 3"));
            Ctx c = Create(prepare: d =>
            {
                for (int i = 0; i < 3; i++) d.BreedingSlots.Add(new BreedingSlotData());
                var extra = new BreedingSlotData { PendingChild = Gen("kid", 2), Parent1Id = "a", Parent2Id = "b" };
                SlotTimer.Start(extra.Timer, T0, 0); // instantly ready
                d.BreedingSlots.Add(extra);
            });

            Assert.AreEqual(4, c.Breeding.SlotCount);
            Assert.AreEqual(3, c.Breeding.ConfiguredSlotCount);
            Assert.AreEqual(SlotState.Ready, c.Breeding.GetSlot(3).State);

            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Breeding.Start(3, "a", "b").Reason);
            Assert.IsTrue(c.Breeding.Claim(3).Success, "the kept extra is claimable");
            Assert.AreEqual(AcquisitionFailReason.InvalidSlot, c.Breeding.Start(3, "a", "b").Reason, "claimed extra is not a Start target");
            Assert.AreEqual(0, c.Breeding.FindEmptySlot());
        }

        [Test]
        public void Normalization_PadsMissingSlots()
        {
            Ctx c = Create();

            Assert.AreEqual(3, c.Breeding.SlotCount);
            Assert.AreEqual(3, c.Save.Data.BreedingSlots.Count);
        }

        [Test]
        public void FindEmptySlot_OnlyScansTheConfiguredRange_AndReturnsMinusOneWhenFull()
        {
            Ctx c = Create(tuning: Tuning(time1: 10, slots: 2));
            Assert.AreEqual(0, c.Breeding.FindEmptySlot());
            Assert.IsTrue(c.Breeding.Start(0, "a", "b").Success);
            Assert.AreEqual(1, c.Breeding.FindEmptySlot());

            c.Clock.Advance(TimeSpan.FromSeconds(5000)); // cooldowns over
            Assert.IsTrue(c.Breeding.Start(1, "a", "b").Success);
            Assert.AreEqual(-1, c.Breeding.FindEmptySlot());
        }

        [Test]
        public void Constructor_LogsValidatorIssues()
        {
            var data = new FakeGameData(); // no EssenceTypeTable → "General" can never be paid
            string path = MetaUiTestSupport.TempSavePath("breeding");
            _paths.Add(path);
            var save = new SaveService(path);
            save.Load();

            LogAssert.Expect(UnityEngine.LogType.Error, new Regex("Breeding_Essence_Type 'General' is not a Key in EssenceTypeTable"));
            _ = new BreedingSlotService(data, save, new PlayerWallet(data, save), new HeroCollection(save), new FakeClock(T0),
                () => Seed, new AcquisitionTuning());
        }
    }
}
