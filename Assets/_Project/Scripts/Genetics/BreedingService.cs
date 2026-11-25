using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Genetics
{
    /// <summary>
    /// Pure breeding failure reasons. Resource/slot reasons (InsufficientGold,
    /// SlotInUse, …) are validated by the caller (9단계, Meta enum) BEFORE
    /// BreedChild — this enum covers only the pure-genetics rejections.
    /// </summary>
    public enum BreedingValidation
    {
        Ok,
        NullOrInvalidParent,
        SameHero,             // same HeroId (self). Same CharacterId (same species) is allowed.
        NotOwnedByRequester,
        OnCooldown,
        GenerationLimit,
    }

    public readonly struct BreedResult
    {
        public readonly bool Success;
        public readonly BreedingValidation Reason;
        public readonly HeroInfo Child; // null on failure

        public BreedResult(bool success, BreedingValidation reason, HeroInfo child)
        {
            Success = success;
            Reason = reason;
            Child = child;
        }
    }

    /// <summary>
    /// Breeding as a PURE static function (ADR-lite §12.2): validate → decide
    /// generation → inherit CharacterId whole 50:50 → merge pools → express →
    /// snapshot parents → return the child HeroInfo. ZERO side effects — no
    /// resource spend, no cooldown start, no collection add, no save; those are
    /// the caller's job (DebugBreed in 7단계, the breeding slot in 9단계). Every
    /// dependency is a parameter (locator-free), so this ports to a headless
    /// server unchanged and is trivially unit-testable.
    /// </summary>
    public static class BreedingService
    {
        public static BreedResult BreedChild(
            IGameDataProvider data,
            HeroInfo parent1, HeroInfo parent2,
            string requestingOwnerId,
            int seed,
            DateTime serverNowUtc)
        {
            // 1. Input validation (each failure logs + returns; no child).
            if (parent1 == null || parent2 == null || !parent1.IsValid() || !parent2.IsValid())
            {
                Log.Warn("BreedChild: null or invalid parent.");
                return new BreedResult(false, BreedingValidation.NullOrInvalidParent, null);
            }
            if (parent1.HeroId == parent2.HeroId)
            {
                Log.Warn("BreedChild: same hero (self-breed rejected).");
                return new BreedResult(false, BreedingValidation.SameHero, null);
            }
            if (parent1.OwnerPlayerId != requestingOwnerId || parent2.OwnerPlayerId != requestingOwnerId)
            {
                Log.Warn("BreedChild: a parent is not owned by the requester.");
                return new BreedResult(false, BreedingValidation.NotOwnedByRequester, null);
            }
            if (!parent1.IsBreedReady(serverNowUtc) || !parent2.IsBreedReady(serverNowUtc))
            {
                Log.Warn("BreedChild: a parent is on breeding cooldown.");
                return new BreedResult(false, BreedingValidation.OnCooldown, null);
            }
            if (!parent1.Genetic.CanBecomeParent() || !parent2.Genetic.CanBecomeParent())
            {
                Log.Warn("BreedChild: a parent is at the generation limit.");
                return new BreedResult(false, BreedingValidation.GenerationLimit, null);
            }

            // 2. Generation + defensive net (CanBecomeParent should already gate this).
            int childGen = Math.Max(parent1.Genetic.Generation, parent2.Genetic.Generation) + 1;
            if (childGen > 4)
            {
                Log.Warn("BreedChild: child generation exceeds N=4 (defensive).");
                return new BreedResult(false, BreedingValidation.GenerationLimit, null);
            }

            // 3. One RNG instance shared by ref below. The FIXED draw order
            //    (parentPick → personality → basic skill → leader trait) is exactly what makes
            //    (parents, seed) → child.Genetic reproducible — do NOT reorder.
            var rng = new GeneticsRng((uint)seed);

            // 4. CharacterId inherited whole 50:50 (appearance = stat bundle,
            //    exact copy, no blending — design §1).
            int childCharacterId = rng.Range(0, 2) == 0
                ? parent1.Genetic.CharacterId
                : parent2.Genetic.CharacterId;

            // 5. Merge allele pools (copies accumulate for pass-down).
            AllelePool childPersonalityPool =
                AllelePool.Merge(parent1.Genetic.PersonalityPool, parent2.Genetic.PersonalityPool);
            AllelePool childBasicSkillPool =
                AllelePool.Merge(parent1.Genetic.BasicSkillPool, parent2.Genetic.BasicSkillPool);
            AllelePool childLeaderTraitPool =
                AllelePool.Merge(parent1.Genetic.LeaderTraitPool, parent2.Genetic.LeaderTraitPool);

            // 6. Tuning + dominance dictionaries from the provider.
            var tuning = new GeneticsTuning(data);
            Dictionary<int, AlleleDominance> personalityDom = BuildDominance(data.GetRows<PersonalityAlleleData>());
            Dictionary<int, AlleleDominance> skillDom = BuildDominance(data.GetRows<SkillBasicAlleleData>());
            Dictionary<int, AlleleDominance> leaderTraitDom = BuildDominance(data.GetRows<LeaderTraitData>());

            // 7. Expression draws — order fixed: personality, basic skill, then leader trait (LAST — deck-leader §2.2,
            //    so the earlier draws stay byte-identical for a given seed).
            int expressedPersonality =
                AlleleExpression.ExpressPersonality(childPersonalityPool, personalityDom, tuning, ref rng);
            int expressedBasicSkill =
                AlleleExpression.ExpressBasicSkill(childBasicSkillPool, skillDom, tuning, ref rng);
            int expressedLeaderTrait =
                AlleleExpression.ExpressLeaderTrait(childLeaderTraitPool, leaderTraitDom, tuning, ref rng);

            // 8. Frozen parent snapshots for lineage.
            ParentSnapshot p1Snap = MakeSnapshot(parent1);
            ParentSnapshot p2Snap = MakeSnapshot(parent2);

            // 9. Child HeroInfo. HeroId (Guid) is intentionally non-deterministic
            //    IDENTITY — only Genetic is reproducible for a given (parents, seed).
            var child = new HeroInfo
            {
                HeroId = Guid.NewGuid().ToString("N"),
                OwnerPlayerId = requestingOwnerId,
                DisplayName = string.Empty, // → CharacterTable default name
                Genetic = new HeroGeneticInfo
                {
                    CharacterId = childCharacterId,
                    ExpressedPersonality = expressedPersonality,
                    ExpressedBasicSkill = expressedBasicSkill,
                    PersonalityPool = childPersonalityPool,
                    BasicSkillPool = childBasicSkillPool,
                    ExpressedLeaderTrait = expressedLeaderTrait,
                    LeaderTraitPool = childLeaderTraitPool,
                    Generation = childGen,
                    Parent1 = p1Snap,
                    Parent2 = p2Snap,
                    BirthSeed = seed,
                },
                Level = 1,
                Experience = 0,
                Equipment = new List<EquipmentSlot>(),
                BreedCooldownEndsAtTicks = 0,
            };

            return new BreedResult(true, BreedingValidation.Ok, child);
        }

        // §6.4 — snapshot preserves only summary/pool SIZES (not the pools
        // themselves), so lineage stays inspectable without a live parent ref.
        public static ParentSnapshot MakeSnapshot(HeroInfo h) => new ParentSnapshot
        {
            CharacterId = h.Genetic.CharacterId,
            ExpressedPersonality = h.Genetic.ExpressedPersonality,
            ExpressedBasicSkill = h.Genetic.ExpressedBasicSkill,
            Generation = h.Genetic.Generation,
            PersonalityPoolSize = h.Genetic.PersonalityPool.TotalCount(),
            BasicSkillPoolSize = h.Genetic.BasicSkillPool.TotalCount(),
            ExpressedLeaderTrait = h.Genetic.ExpressedLeaderTrait,
            LeaderTraitPoolSize = h.Genetic.LeaderTraitPool.TotalCount(),
        };

        // Two overloads because the DTOs share the (Id, Dominance) shape but no
        // common base type/interface in the Data layer.
        private static Dictionary<int, AlleleDominance> BuildDominance(IReadOnlyList<PersonalityAlleleData> rows)
        {
            var dict = new Dictionary<int, AlleleDominance>(rows?.Count ?? 0);
            if (rows != null)
            {
                foreach (PersonalityAlleleData r in rows)
                    dict[r.Id] = GeneticsEnumParse.ParseDominance(r.Dominance);
            }
            return dict;
        }

        private static Dictionary<int, AlleleDominance> BuildDominance(IReadOnlyList<LeaderTraitData> rows)
        {
            var dict = new Dictionary<int, AlleleDominance>(rows?.Count ?? 0);
            if (rows != null)
            {
                foreach (LeaderTraitData r in rows)
                    dict[r.Id] = GeneticsEnumParse.ParseDominance(r.Dominance);
            }
            return dict;
        }

        private static Dictionary<int, AlleleDominance> BuildDominance(IReadOnlyList<SkillBasicAlleleData> rows)
        {
            var dict = new Dictionary<int, AlleleDominance>(rows?.Count ?? 0);
            if (rows != null)
            {
                foreach (SkillBasicAlleleData r in rows)
                    dict[r.Id] = GeneticsEnumParse.ParseDominance(r.Dominance);
            }
            return dict;
        }
    }
}
