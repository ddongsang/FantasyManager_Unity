using System.Collections.Generic;
using FantasyManager.Data;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Phase-1 result: the 21 converted tables handed to <see cref="DataValidator"/> (data-validator spec §7).
    /// A table that failed Phase 1 stays null — every rule touching it (as source or as reference target) is skipped.
    /// </summary>
    public sealed class ImportedTables
    {
        public List<ConstantData> Constant;
        public List<CharacterData> Character;
        public List<PersonalityAlleleData> PersonalityDominance;
        public List<SkillBasicAlleleData> SkillBasicDominance;
        public List<HeroClassData> HeroClass;
        public List<TacticConditionData> TacticCondition;
        public List<TacticActionData> TacticAction;
        public List<DefaultTacticData> DefaultTactic;
        public List<DefaultHeroRoleData> DefaultHeroRole;
        public List<TeamInstructionData> TeamInstruction;
        public List<MatchRewardData> MatchReward;
        public List<SeasonRewardData> SeasonReward;
        public List<GachaBannerData> GachaBanner;
        public List<GachaBannerCharData> GachaBannerChar;
        public List<RecruitPoolData> RecruitPool;
        public List<RecruitTagData> RecruitTag;
        public List<RecruitTimeData> RecruitTime;
        public List<EssenceTypeData> EssenceType;
        public List<SkillData> Skill;
        public List<LeaderTraitData> LeaderTrait;
        public List<PersonalityTierData> PersonalityTier;
    }
}
