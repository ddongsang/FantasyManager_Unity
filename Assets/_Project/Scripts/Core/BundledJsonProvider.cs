using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FantasyManager.Data;
using UnityEngine;

namespace FantasyManager.Core
{
    /// <summary>
    /// Real IGameDataProvider implementation — reads the CSV→JSON pipeline's
    /// output (StreamingAssets/GameData/*.json, produced by the Editor
    /// CsvToJsonImporter) and builds Dictionary/List indexes once at boot.
    /// Lives in Core (not Data) because it needs Log + File IO — same
    /// reasoning as SaveService (static-data-pipeline spec §13 Q7). Sync
    /// load: v1 desktop only, 17 small JSON files read once at boot
    /// (CLAUDE.md "sync load only for tiny data"). Runtime never writes —
    /// generation is Editor-only.
    /// </summary>
    public sealed class BundledJsonProvider : IGameDataProvider
    {
        private readonly string _gameDataFolder;

        public bool IsLoaded { get; private set; }

        private Dictionary<string, ConstantData> _constants;

        private List<CharacterData> _characterList;
        private Dictionary<int, CharacterData> _charactersById;

        private Dictionary<string, HeroClassData> _heroClassByClassId;

        private Dictionary<int, TacticActionData> _tacticActionsById;
        private Dictionary<int, TacticConditionData> _tacticConditionsById;

        private Dictionary<string, DefaultTacticData[]> _defaultTacticsByClassId;
        private Dictionary<string, DefaultHeroRoleData> _defaultHeroRoleByClassId;

        private List<EnemyPresetData> _enemyPresetList;
        private Dictionary<int, EnemyPresetData> _enemyPresetsById;

        private List<TeamInstructionData> _teamInstructions;

        private List<MatchRewardData> _matchRewards;
        private List<SeasonRewardData> _seasonRewards;

        private Dictionary<int, GachaBannerData> _gachaBannersById;
        private Dictionary<int, List<GachaBannerCharData>> _gachaBannerCharsByBannerId;

        private List<RecruitPoolData> _recruitPool;
        private List<RecruitTagData> _recruitTags;
        private List<RecruitTimeData> _recruitTimes;

        private List<PersonalityAlleleData> _personalityAlleles;
        private List<SkillBasicAlleleData> _skillBasicAlleles;

        // overrideGameDataFolder: test-only seam (mirrors SaveService's
        // overridePath) so EditMode tests can point at a scratch fixture
        // folder instead of the real StreamingAssets/GameData, which doesn't
        // exist until the CSV→JSON converter has been run at least once.
        public BundledJsonProvider(string overrideGameDataFolder = null)
        {
            _gameDataFolder = overrideGameDataFolder
                ?? Path.Combine(Application.streamingAssetsPath, "GameData");
        }

        public void LoadAll()
        {
            bool allOk = true;

            var constantTable = LoadTableOrNull<ConstantTable>("ConstantTable", ref allOk);
            _constants = (constantTable?.rows ?? new List<ConstantData>()).ToDictionary(r => r.Key);

            var characterTable = LoadTableOrNull<CharacterTable>("CharacterTable", ref allOk);
            _characterList = characterTable?.rows ?? new List<CharacterData>();
            _charactersById = _characterList.ToDictionary(r => r.Id);

            var heroClassTable = LoadTableOrNull<HeroClassTable>("HeroClassTable", ref allOk);
            _heroClassByClassId = (heroClassTable?.rows ?? new List<HeroClassData>()).ToDictionary(r => r.ClassId);

            var tacticActionTable = LoadTableOrNull<TacticActionTable>("TacticActionTable", ref allOk);
            _tacticActionsById = (tacticActionTable?.rows ?? new List<TacticActionData>()).ToDictionary(r => r.Id);

            var tacticConditionTable = LoadTableOrNull<TacticConditionTable>("TacticConditionTable", ref allOk);
            _tacticConditionsById = (tacticConditionTable?.rows ?? new List<TacticConditionData>()).ToDictionary(r => r.Id);

            var defaultTacticTable = LoadTableOrNull<DefaultTacticTable>("DefaultTacticTable", ref allOk);
            _defaultTacticsByClassId = new Dictionary<string, DefaultTacticData[]>();
            foreach (var group in (defaultTacticTable?.rows ?? new List<DefaultTacticData>()).GroupBy(r => r.ClassId))
            {
                _defaultTacticsByClassId[group.Key] = group.ToArray();
            }

            var defaultHeroRoleTable = LoadTableOrNull<DefaultHeroRoleTable>("DefaultHeroRoleTable", ref allOk);
            _defaultHeroRoleByClassId = (defaultHeroRoleTable?.rows ?? new List<DefaultHeroRoleData>()).ToDictionary(r => r.ClassId);

            var enemyPresetTable = LoadTableOrNull<EnemyPresetTable>("EnemyPresetTable", ref allOk);
            _enemyPresetList = enemyPresetTable?.rows ?? new List<EnemyPresetData>();
            _enemyPresetsById = _enemyPresetList.ToDictionary(r => r.Id);

            // TeamInstructionTable is loaded GRACEFULLY (local ok, not the shared
            // allOk) — a project that hasn't re-imported the 6단계 CSV yet must
            // still boot, with stance multipliers defaulting to 1.0 (combat-ai
            // §6.3). Its absence must not flip IsLoaded nor log an Error (which
            // would fail EditMode tests that don't expect one).
            LoadTeamInstructions();

            var matchRewardTable = LoadTableOrNull<MatchRewardTable>("MatchRewardTable", ref allOk);
            _matchRewards = matchRewardTable?.rows ?? new List<MatchRewardData>();

            var seasonRewardTable = LoadTableOrNull<SeasonRewardTable>("SeasonRewardTable", ref allOk);
            _seasonRewards = seasonRewardTable?.rows ?? new List<SeasonRewardData>();

            var gachaBannerTable = LoadTableOrNull<GachaBannerTable>("GachaBannerTable", ref allOk);
            _gachaBannersById = (gachaBannerTable?.rows ?? new List<GachaBannerData>()).ToDictionary(r => r.BannerId);

            var gachaBannerCharTable = LoadTableOrNull<GachaBannerCharTable>("GachaBannerCharTable", ref allOk);
            _gachaBannerCharsByBannerId = new Dictionary<int, List<GachaBannerCharData>>();
            foreach (var group in (gachaBannerCharTable?.rows ?? new List<GachaBannerCharData>()).GroupBy(r => r.BannerId))
            {
                _gachaBannerCharsByBannerId[group.Key] = group.ToList();
            }

            var recruitPoolTable = LoadTableOrNull<RecruitPoolTable>("RecruitPoolTable", ref allOk);
            _recruitPool = recruitPoolTable?.rows ?? new List<RecruitPoolData>();

            var recruitTagTable = LoadTableOrNull<RecruitTagTable>("RecruitTagTable", ref allOk);
            _recruitTags = recruitTagTable?.rows ?? new List<RecruitTagData>();

            var recruitTimeTable = LoadTableOrNull<RecruitTimeTable>("RecruitTimeTable", ref allOk);
            _recruitTimes = recruitTimeTable?.rows ?? new List<RecruitTimeData>();

            var personalityTable = LoadTableOrNull<PersonalityDominanceTable>("PersonalityDominanceTable", ref allOk);
            _personalityAlleles = personalityTable?.rows ?? new List<PersonalityAlleleData>();

            var skillBasicTable = LoadTableOrNull<SkillBasicDominanceTable>("SkillBasicDominanceTable", ref allOk);
            _skillBasicAlleles = skillBasicTable?.rows ?? new List<SkillBasicAlleleData>();

            IsLoaded = allOk;
            if (allOk) Log.Info($"BundledJsonProvider: all 17 core tables loaded ({_teamInstructions.Count} team-instruction rows; 18 tables total).");
            else Log.Error("BundledJsonProvider: one or more core tables failed to load — IsLoaded stays false.");
        }

        // Graceful, non-gating load (combat-ai §6.3): missing/failed file -> empty
        // list + a Warn (never an Error), IsLoaded unaffected.
        private void LoadTeamInstructions()
        {
            string path = Path.Combine(_gameDataFolder, "TeamInstructionTable.json");
            try
            {
                string json = File.ReadAllText(path);
                var table = JsonUtility.FromJson<TeamInstructionTable>(json);
                _teamInstructions = table?.rows ?? new List<TeamInstructionData>();
            }
            catch (Exception e)
            {
                Log.Warn($"BundledJsonProvider: TeamInstructionTable.json unavailable ({path}) — combat stance ×1.0 fallback until CSV re-import. {e.Message}");
                _teamInstructions = new List<TeamInstructionData>();
            }
        }

        private T LoadTableOrNull<T>(string tableName, ref bool allOk) where T : class
        {
            string path = Path.Combine(_gameDataFolder, tableName + ".json");
            try
            {
                string json = File.ReadAllText(path);
                var table = JsonUtility.FromJson<T>(json);
                if (table == null)
                {
                    Log.Error($"BundledJsonProvider: {tableName}.json parsed to null ({path}).");
                    allOk = false;
                }
                return table;
            }
            catch (Exception e)
            {
                Log.Error($"BundledJsonProvider: failed to load {tableName}.json ({path}) — {e.Message}");
                allOk = false;
                return null;
            }
        }

        // ── §5.2 GetConstant<T> ──────────────────────────────────────────
        public T GetConstant<T>(string key, T fallback)
        {
            if (_constants == null || !_constants.TryGetValue(key, out var row))
            {
                Log.Warn($"BundledJsonProvider: constant missing: {key}");
                return fallback;
            }

            Type t = typeof(T);
            object value;
            if (t == typeof(int)) value = (int)row.IntValue;
            else if (t == typeof(long)) value = row.IntValue;
            else if (t == typeof(float)) value = row.FloatValue;
            else if (t == typeof(bool)) value = row.IntValue != 0;
            else if (t == typeof(string)) value = row.StringValue;
            else
            {
                Log.Warn($"BundledJsonProvider: constant type unsupported for {key} ({t.Name}).");
                return fallback;
            }

            return (T)value;
        }

        // ── §5.3 Rich getters ────────────────────────────────────────────
        public CharacterData GetCharacter(int id)
        {
            if (_charactersById != null && _charactersById.TryGetValue(id, out var row)) return row;
            Log.Warn($"BundledJsonProvider: character missing: id={id}");
            return null;
        }

        public IReadOnlyList<CharacterData> Characters => _characterList ?? (IReadOnlyList<CharacterData>)Array.Empty<CharacterData>();

        public HeroClassData GetHeroClass(string classId)
        {
            if (_heroClassByClassId != null && _heroClassByClassId.TryGetValue(classId, out var row)) return row;
            Log.Warn($"BundledJsonProvider: hero class missing: classId={classId}");
            return null;
        }

        public TacticActionData GetTacticAction(int id)
        {
            if (_tacticActionsById != null && _tacticActionsById.TryGetValue(id, out var row)) return row;
            Log.Warn($"BundledJsonProvider: tactic action missing: id={id}");
            return null;
        }

        public TacticConditionData GetTacticCondition(int id)
        {
            if (_tacticConditionsById != null && _tacticConditionsById.TryGetValue(id, out var row)) return row;
            Log.Warn($"BundledJsonProvider: tactic condition missing: id={id}");
            return null;
        }

        public DefaultTacticData[] GetDefaultTactics(string classId)
        {
            if (_defaultTacticsByClassId != null && _defaultTacticsByClassId.TryGetValue(classId, out var rows)) return rows;
            Log.Warn($"BundledJsonProvider: default tactics missing: classId={classId}");
            return Array.Empty<DefaultTacticData>();
        }

        public DefaultHeroRoleData GetDefaultHeroRole(string classId)
        {
            if (_defaultHeroRoleByClassId != null && _defaultHeroRoleByClassId.TryGetValue(classId, out var row)) return row;
            Log.Warn($"BundledJsonProvider: default hero role missing: classId={classId}");
            return null;
        }

        public EnemyPresetData GetEnemyPreset(int presetId)
        {
            if (_enemyPresetsById != null && _enemyPresetsById.TryGetValue(presetId, out var row)) return row;
            Log.Warn($"BundledJsonProvider: enemy preset missing: id={presetId}");
            return null;
        }

        public IReadOnlyList<EnemyPresetData> EnemyPresets => _enemyPresetList ?? (IReadOnlyList<EnemyPresetData>)Array.Empty<EnemyPresetData>();

        public IReadOnlyList<TeamInstructionData> TeamInstructions => _teamInstructions ?? (IReadOnlyList<TeamInstructionData>)Array.Empty<TeamInstructionData>();

        public MatchRewardData GetMatchReward(string pvpMode, string outcome)
        {
            if (_matchRewards != null)
            {
                foreach (var row in _matchRewards)
                {
                    if (row.PvPMode == pvpMode && row.MatchOutcome == outcome) return row;
                }
            }
            Log.Warn($"BundledJsonProvider: match reward missing: pvpMode={pvpMode} outcome={outcome}");
            return null;
        }

        public IReadOnlyList<SeasonRewardData> SeasonRewards => _seasonRewards ?? (IReadOnlyList<SeasonRewardData>)Array.Empty<SeasonRewardData>();

        public GachaBannerData GetGachaBanner(int bannerId)
        {
            if (_gachaBannersById != null && _gachaBannersById.TryGetValue(bannerId, out var row)) return row;
            Log.Warn($"BundledJsonProvider: gacha banner missing: bannerId={bannerId}");
            return null;
        }

        public IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId)
        {
            if (_gachaBannerCharsByBannerId != null && _gachaBannerCharsByBannerId.TryGetValue(bannerId, out var rows)) return rows;
            Log.Warn($"BundledJsonProvider: gacha banner chars missing: bannerId={bannerId}");
            return Array.Empty<GachaBannerCharData>();
        }

        public IReadOnlyList<RecruitPoolData> RecruitPool => _recruitPool ?? (IReadOnlyList<RecruitPoolData>)Array.Empty<RecruitPoolData>();
        public IReadOnlyList<RecruitTagData> RecruitTags => _recruitTags ?? (IReadOnlyList<RecruitTagData>)Array.Empty<RecruitTagData>();
        public IReadOnlyList<RecruitTimeData> RecruitTimes => _recruitTimes ?? (IReadOnlyList<RecruitTimeData>)Array.Empty<RecruitTimeData>();

        public IReadOnlyList<PersonalityAlleleData> PersonalityAlleles => _personalityAlleles ?? (IReadOnlyList<PersonalityAlleleData>)Array.Empty<PersonalityAlleleData>();
        public IReadOnlyList<SkillBasicAlleleData> SkillBasicAlleles => _skillBasicAlleles ?? (IReadOnlyList<SkillBasicAlleleData>)Array.Empty<SkillBasicAlleleData>();
    }
}
