using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Per-hero UI badges (acquisition spec §10.12). Bit flags stored in <see cref="HeroInfo.Badges"/>;
    /// each badge defines its own grant and clear moments, the shared API only touches single bits.
    /// </summary>
    [Flags]
    public enum HeroBadge
    {
        None = 0,
        New = 1,   // acquired, not yet seen in the collection (cleared when Browse closes)
    }

    /// <summary>
    /// A player-owned hero (hero-data-model spec §2.4). Plain POCO — UE's
    /// UHeroInfo (UObject) becomes pure data here (CLAUDE.md: prefer POCO for
    /// data/logic, MonoBehaviour only for scene presence). Owned by
    /// IHeroCollection; JsonUtility round-trips it directly (no separate save
    /// DTO — see ADR 2026-09-16 raw-primitive serialization).
    /// </summary>
    [Serializable]
    public class HeroInfo
    {
        // Identity (string = Guid serialization workaround; JsonUtility can't do Guid)
        public string HeroId;
        public string OwnerPlayerId;
        public string DisplayName = string.Empty; // "" -> CharacterTable default name

        public HeroGeneticInfo Genetic = new();

        public int Level = 1; // v1: data only, growth application is a later step
        public int Experience = 0;
        public List<EquipmentSlot> Equipment = new(); // v1: slot structure only

        public long BreedCooldownEndsAtTicks = 0; // UTC ticks (breeding cooldown)

        // UTC ticks of acquisition (meta-ui spec §3.4). Stamped by
        // HeroCollection.Add when 0 (every acquisition path goes through Add);
        // pre-8단계 saves stay 0. Primary key of the deterministic GetAll order.
        public long AcquiredAtTicks = 0;

        // HeroBadge bit flags (acquisition spec §10.12), stored as int for JsonUtility. Old saves = 0.
        public int Badges = 0;

        public bool HasBadge(HeroBadge badge) => badge != HeroBadge.None && (Badges & (int)badge) == (int)badge;

        // Gen-1 init. Caller pre-reads initial alleles from CharacterTable
        // (see HeroFactory) — this method just applies them.
        public void InitializeFirstGen(string heroId, string ownerPlayerId, int characterId,
            int initialPersonality, int initialBasicSkill, int initialLeaderTrait)
        {
            HeroId = heroId;
            OwnerPlayerId = ownerPlayerId;
            DisplayName = string.Empty;

            Genetic.CharacterId = characterId;
            Genetic.ExpressedPersonality = initialPersonality;
            Genetic.ExpressedBasicSkill = initialBasicSkill;
            Genetic.PersonalityPool.AddAllele(initialPersonality, 2); // homozygous
            Genetic.BasicSkillPool.AddAllele(initialBasicSkill, 2);
            Genetic.ExpressedLeaderTrait = initialLeaderTrait; // deck-leader §2.1
            Genetic.LeaderTraitPool.AddAllele(initialLeaderTrait, 2);
            Genetic.Generation = 1;
            Genetic.Parent1 = new ParentSnapshot();
            Genetic.Parent2 = new ParentSnapshot();
            Genetic.BirthSeed = 0;

            BreedCooldownEndsAtTicks = 0;
        }

        public bool IsBreedReady(DateTime serverNowUtc) => serverNowUtc.Ticks >= BreedCooldownEndsAtTicks;

        public void StartBreedCooldown(DateTime serverNowUtc, int seconds)
        {
            BreedCooldownEndsAtTicks = serverNowUtc.AddSeconds(seconds).Ticks;
        }

        public bool CanBecomeParent(DateTime serverNowUtc) => IsBreedReady(serverNowUtc) && Genetic.CanBecomeParent();

        public bool IsValid() => !string.IsNullOrEmpty(HeroId) && Genetic.IsValid();

        public string ToDebugString() =>
            $"Hero[{HeroId}] owner={OwnerPlayerId} char={Genetic.CharacterId} gen={Genetic.Generation} lvl={Level}";
    }
}
