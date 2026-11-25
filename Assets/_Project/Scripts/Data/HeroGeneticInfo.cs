using System;

namespace FantasyManager.Data
{
    /// <summary>
    /// Frozen snapshot of one parent at breeding time (hero-data-model spec
    /// §2.2) — copied into the child's HeroGeneticInfo so a hero's lineage
    /// stays inspectable without keeping a live reference to the parent.
    /// </summary>
    [Serializable]
    public class ParentSnapshot
    {
        public int CharacterId; // 0 = empty parent slot (gen-1 hero has no parents)
        public int ExpressedPersonality;
        public int ExpressedBasicSkill;
        public int Generation;
        public int PersonalityPoolSize;
        public int BasicSkillPoolSize;
        public int ExpressedLeaderTrait;  // deck-leader §2 — appended LAST; old saves = 0
        public int LeaderTraitPoolSize;

        public bool IsEmpty() => CharacterId == 0;
        public bool IsValid() => !IsEmpty();
    }

    /// <summary>
    /// A hero's genetic makeup — expressed traits + pass-down pools + parent
    /// lineage (hero-data-model spec §2.3). Breeding (7단계) reads/writes
    /// this; this step only defines the shape + validity rules.
    /// </summary>
    [Serializable]
    public class HeroGeneticInfo
    {
        public int CharacterId; // appearance/stats -> CharacterTable lookup
        public int ExpressedPersonality; // decided once at birth
        public int ExpressedBasicSkill;
        public AllelePool PersonalityPool = new(); // carried forward to offspring
        public AllelePool BasicSkillPool = new();
        public int ExpressedLeaderTrait; // deck-leader §2 — decided once at birth (LeaderTraitTable Id)
        public AllelePool LeaderTraitPool = new(); // third pool, carried forward to offspring
        public int Generation = 1; // 1 = gacha/recruit, capped at 4 (design)
        public ParentSnapshot Parent1 = new();
        public ParentSnapshot Parent2 = new();
        public int BirthSeed; // determinism replay (gen-1 = 0)

        public bool IsFirstGen() => Generation == 1;
        public bool CanBecomeParent() => Generation < 4; // N=4 cap (design)

        public bool IsValid()
        {
            if (CharacterId == 0) return false;
            if (ExpressedPersonality == 0 || ExpressedBasicSkill == 0) return false;
            if (ExpressedLeaderTrait == 0) return false; // deck-leader §2
            if (Generation < 1 || Generation > 4) return false;

            if (Generation == 1)
            {
                return Parent1.IsEmpty() && Parent2.IsEmpty();
            }
            return Parent1.IsValid() && Parent2.IsValid();
        }
    }
}
