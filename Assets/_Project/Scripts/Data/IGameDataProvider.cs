using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// Single-responsibility static game data contract (ADR 2026-09-08).
    /// Implemented by BundledJsonProvider (Core, static-data-pipeline spec
    /// §2단계) — the CSV→JSON pipeline's runtime reader — and by
    /// StubGameDataProvider (data-free fallback). No GameData facade (spec
    /// §13 Q5 = not adopted): callers use GameServices.Data directly; the
    /// combat sim receives this interface as a parameter instead
    /// (locator-free, 1단계 rule).
    /// </summary>
    public interface IGameDataProvider
    {
        bool IsLoaded { get; }

        // ── ConstantTable: key → scalar. Value type varies per key, so a
        //    single generic covers it. Implementations branch on typeof(T)
        //    for int/long/float/bool/string parsing. Missing/failed → fallback.
        T GetConstant<T>(string key, T fallback);

        // ── Rich tables (§5.3) — key/id → row. Missing id/key → null for
        //    single-row getters (list-returning members return empty
        //    instead); implementations log a warning on miss.
        CharacterData GetCharacter(int id);
        IReadOnlyList<CharacterData> Characters { get; }

        HeroClassData GetHeroClass(string classId);

        TacticActionData GetTacticAction(int id);
        TacticConditionData GetTacticCondition(int id);

        DefaultTacticData[] GetDefaultTactics(string classId);   // all slots for a class
        DefaultHeroRoleData GetDefaultHeroRole(string classId);

        EnemyPresetData GetEnemyPreset(int presetId);            // Id lookup (spec Q10 — caller picks which preset)
        IReadOnlyList<EnemyPresetData> EnemyPresets { get; }

        IReadOnlyList<TeamInstructionData> TeamInstructions { get; }   // combat-ai §6.3 — team stance rows

        MatchRewardData GetMatchReward(string pvpMode, string outcome);
        IReadOnlyList<SeasonRewardData> SeasonRewards { get; }

        GachaBannerData GetGachaBanner(int bannerId);
        IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId);

        IReadOnlyList<RecruitPoolData> RecruitPool { get; }
        IReadOnlyList<RecruitTagData> RecruitTags { get; }
        IReadOnlyList<RecruitTimeData> RecruitTimes { get; }

        IReadOnlyList<PersonalityAlleleData> PersonalityAlleles { get; }
        IReadOnlyList<SkillBasicAlleleData> SkillBasicAlleles { get; }
    }
}
