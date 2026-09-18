using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Fallback-only provider registered at boot until BundledJsonProvider
    /// (§2단계) replaces it, and a data-free stand-in for tests/early-boot
    /// code. Every rich getter returns null/empty; IsLoaded is always false
    /// so callers know not to trust the (lack of) data.
    /// </summary>
    public sealed class StubGameDataProvider : IGameDataProvider
    {
        public bool IsLoaded => false;

        public T GetConstant<T>(string key, T fallback) => fallback;

        public CharacterData GetCharacter(int id) => null;
        public IReadOnlyList<CharacterData> Characters => Array.Empty<CharacterData>();

        public HeroClassData GetHeroClass(string classId) => null;

        public TacticActionData GetTacticAction(int id) => null;
        public TacticConditionData GetTacticCondition(int id) => null;

        public DefaultTacticData[] GetDefaultTactics(string classId) => Array.Empty<DefaultTacticData>();
        public DefaultHeroRoleData GetDefaultHeroRole(string classId) => null;

        public EnemyPresetData GetEnemyPreset(int presetId) => null;
        public IReadOnlyList<EnemyPresetData> EnemyPresets => Array.Empty<EnemyPresetData>();

        public IReadOnlyList<TeamInstructionData> TeamInstructions => Array.Empty<TeamInstructionData>();

        public MatchRewardData GetMatchReward(string pvpMode, string outcome) => null;
        public IReadOnlyList<SeasonRewardData> SeasonRewards => Array.Empty<SeasonRewardData>();

        public GachaBannerData GetGachaBanner(int bannerId) => null;
        public IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId) => Array.Empty<GachaBannerCharData>();

        public IReadOnlyList<RecruitPoolData> RecruitPool => Array.Empty<RecruitPoolData>();
        public IReadOnlyList<RecruitTagData> RecruitTags => Array.Empty<RecruitTagData>();
        public IReadOnlyList<RecruitTimeData> RecruitTimes => Array.Empty<RecruitTimeData>();

        public IReadOnlyList<PersonalityAlleleData> PersonalityAlleles => Array.Empty<PersonalityAlleleData>();
        public IReadOnlyList<SkillBasicAlleleData> SkillBasicAlleles => Array.Empty<SkillBasicAlleleData>();
    }
}
