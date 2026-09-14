namespace FantasyManager.Data
{
    /// <summary>
    /// Single-responsibility static game data contract (ADR 2026-09-08).
    /// This step exposes only the ConstantTable lookup; typed rich-table
    /// getters (HeroClassData, CharacterData, ...) are added in §2~3단계
    /// once their POCOs exist.
    /// </summary>
    public interface IGameDataProvider
    {
        bool IsLoaded { get; }

        // ── ② ConstantTable: key → scalar. Value type varies per key, so a
        //    single generic covers it. Implementations branch on typeof(T)
        //    for int/long/float/bool/string parsing. Missing/failed → fallback.
        T GetConstant<T>(string key, T fallback);

        // ── ① Rich tables (key/id → struct) get their POCOs defined in
        //    §2~3단계, then get declared here. Not declared yet — shape preview:
        //      HeroClassData                GetHeroClass(string classId);
        //      CharacterData                GetCharacter(int id);
        //      IReadOnlyList<CharacterData> Characters { get; }
        //      TacticConditionData          GetTacticCondition(int id);
        //      TacticActionData             GetTacticAction(int id);
        //      EnemyPresetData              GetEnemyPreset(int matchSeed);
        //      ... (remaining tables — all key/id → struct)
    }
}
