using FantasyManager.Data;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Acquisition constants resolved once from <see cref="IGameDataProvider.GetConstant{T}"/>
    /// (ConstantTable, acquisition spec §3.4) — same shape as GeneticsTuning.
    /// Services build one at construction; tests use the internal raw-value ctor.
    /// </summary>
    public sealed class AcquisitionTuning
    {
        public const string DefaultEssenceKey = "General";

        // Gacha
        public readonly int GachaPitySsrCount;          // Gacha_Pity_SSR_Count (60)
        public readonly int GachaPityRateUpCount;       // Gacha_Pity_RateUp_Count (120)
        public readonly HeroGrade GachaTenPullMinGrade; // Gacha_TenPull_MinGrade (2 = SR)
        public readonly int GachaTicketCostSingle;      // Gacha_Ticket_Cost_Single (1)
        public readonly int GachaTicketCostTen;         // Gacha_Ticket_Cost_Ten (10)

        // Recruit
        public readonly int RecruitSlotCount;           // Recruit_Slot_Count (3)
        public readonly int RecruitGoldCost;            // Recruit_Gold_Cost (500)
        public readonly float RecruitTagBiasMultiplier; // Recruit_TagBias_Multiplier (3.0)
        public readonly int RecruitMaxTags;             // Recruit_Max_Tags (3)
        public readonly int RecruitSpeedUpGemPerHour;   // Recruit_SpeedUp_Gem_Per_Hour (10)

        // Breeding
        public readonly int BreedingGoldCost;           // Breeding_Gold_Cost (1000)
        public readonly int BreedingEssenceCost;        // Breeding_Essence_Cost (3)
        public readonly string BreedingEssenceType;     // Breeding_Essence_Type (StringValue, "General")
        public readonly int BreedingTime1GSeconds;      // Breeding_Time_1G_Seconds (3600)
        public readonly int BreedingTime2GSeconds;      // Breeding_Time_2G_Seconds (7200)
        public readonly int BreedingTime3GSeconds;      // Breeding_Time_3G_Seconds (14400)
        public readonly int BreedingSlotCount;          // Breeding_Slot_Count (3)
        public readonly int BreedingSpeedUpGemPerHour;  // Breeding_SpeedUp_Gem_Per_Hour (10)
        public readonly int BreedingCooldownSeconds;    // Breeding_Cooldown_Seconds (28800)

        // Player initial grant
        public readonly int PlayerInitialGold;          // Player_Initial_Gold (10000)
        public readonly int PlayerInitialGem;           // Player_Initial_Gem (0)
        public readonly int PlayerInitialTicket;        // Player_Initial_Ticket (10)
        public readonly int PlayerInitialEssence;       // Player_Initial_Essence (30) — General only

        public AcquisitionTuning(IGameDataProvider data)
        {
            GachaPitySsrCount = data.GetConstant("Gacha_Pity_SSR_Count", 60);
            GachaPityRateUpCount = data.GetConstant("Gacha_Pity_RateUp_Count", 120);
            GachaTenPullMinGrade = (HeroGrade)data.GetConstant("Gacha_TenPull_MinGrade", (int)HeroGrade.SR);
            GachaTicketCostSingle = data.GetConstant("Gacha_Ticket_Cost_Single", 1);
            GachaTicketCostTen = data.GetConstant("Gacha_Ticket_Cost_Ten", 10);

            RecruitSlotCount = data.GetConstant("Recruit_Slot_Count", 3);
            RecruitGoldCost = data.GetConstant("Recruit_Gold_Cost", 500);
            RecruitTagBiasMultiplier = data.GetConstant("Recruit_TagBias_Multiplier", 3f);
            RecruitMaxTags = data.GetConstant("Recruit_Max_Tags", 3);
            RecruitSpeedUpGemPerHour = data.GetConstant("Recruit_SpeedUp_Gem_Per_Hour", 10);

            BreedingGoldCost = data.GetConstant("Breeding_Gold_Cost", 1000);
            BreedingEssenceCost = data.GetConstant("Breeding_Essence_Cost", 3);
            string essenceType = data.GetConstant("Breeding_Essence_Type", DefaultEssenceKey);
            BreedingEssenceType = string.IsNullOrEmpty(essenceType) ? DefaultEssenceKey : essenceType;
            BreedingTime1GSeconds = data.GetConstant("Breeding_Time_1G_Seconds", 3600);
            BreedingTime2GSeconds = data.GetConstant("Breeding_Time_2G_Seconds", 7200);
            BreedingTime3GSeconds = data.GetConstant("Breeding_Time_3G_Seconds", 14400);
            BreedingSlotCount = data.GetConstant("Breeding_Slot_Count", 3);
            BreedingSpeedUpGemPerHour = data.GetConstant("Breeding_SpeedUp_Gem_Per_Hour", 10);
            BreedingCooldownSeconds = data.GetConstant("Breeding_Cooldown_Seconds", 28800);

            PlayerInitialGold = data.GetConstant("Player_Initial_Gold", 10000);
            PlayerInitialGem = data.GetConstant("Player_Initial_Gem", 0);
            PlayerInitialTicket = data.GetConstant("Player_Initial_Ticket", 10);
            PlayerInitialEssence = data.GetConstant("Player_Initial_Essence", 30);
        }

        // Test-injection ctor (raw values; defaults = shipped CSV values), exposed
        // to the EditMode test asmdef via InternalsVisibleTo (AssemblyInfo.cs).
        internal AcquisitionTuning(
            int gachaPitySsrCount = 60, int gachaPityRateUpCount = 120,
            HeroGrade gachaTenPullMinGrade = HeroGrade.SR,
            int gachaTicketCostSingle = 1, int gachaTicketCostTen = 10,
            int recruitSlotCount = 3, int recruitGoldCost = 500, float recruitTagBiasMultiplier = 3f,
            int recruitMaxTags = 3, int recruitSpeedUpGemPerHour = 10,
            int breedingGoldCost = 1000, int breedingEssenceCost = 3, string breedingEssenceType = DefaultEssenceKey,
            int breedingTime1GSeconds = 3600, int breedingTime2GSeconds = 7200, int breedingTime3GSeconds = 14400,
            int breedingSlotCount = 3, int breedingSpeedUpGemPerHour = 10, int breedingCooldownSeconds = 28800,
            int playerInitialGold = 10000, int playerInitialGem = 0, int playerInitialTicket = 10, int playerInitialEssence = 30)
        {
            GachaPitySsrCount = gachaPitySsrCount;
            GachaPityRateUpCount = gachaPityRateUpCount;
            GachaTenPullMinGrade = gachaTenPullMinGrade;
            GachaTicketCostSingle = gachaTicketCostSingle;
            GachaTicketCostTen = gachaTicketCostTen;
            RecruitSlotCount = recruitSlotCount;
            RecruitGoldCost = recruitGoldCost;
            RecruitTagBiasMultiplier = recruitTagBiasMultiplier;
            RecruitMaxTags = recruitMaxTags;
            RecruitSpeedUpGemPerHour = recruitSpeedUpGemPerHour;
            BreedingGoldCost = breedingGoldCost;
            BreedingEssenceCost = breedingEssenceCost;
            BreedingEssenceType = breedingEssenceType;
            BreedingTime1GSeconds = breedingTime1GSeconds;
            BreedingTime2GSeconds = breedingTime2GSeconds;
            BreedingTime3GSeconds = breedingTime3GSeconds;
            BreedingSlotCount = breedingSlotCount;
            BreedingSpeedUpGemPerHour = breedingSpeedUpGemPerHour;
            BreedingCooldownSeconds = breedingCooldownSeconds;
            PlayerInitialGold = playerInitialGold;
            PlayerInitialGem = playerInitialGem;
            PlayerInitialTicket = playerInitialTicket;
            PlayerInitialEssence = playerInitialEssence;
        }
    }
}
