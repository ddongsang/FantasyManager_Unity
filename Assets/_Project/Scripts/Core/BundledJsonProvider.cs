using System;
using System.Collections;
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
    /// CsvToJsonImporter) and builds row lists + key indexes once at boot.
    /// Lives in Core (not Data) because it needs Log + File IO — same
    /// reasoning as SaveService (static-data-pipeline spec §13 Q7). Sync
    /// load: v1 desktop only, 23 small JSON files read once at boot (19 core + 4 non-gating)
    /// (CLAUDE.md "sync load only for tiny data"). Runtime never writes —
    /// generation is Editor-only.
    ///
    /// Generic lookup (meta-ui S4-0): every loaded table is registered in a
    /// type-keyed registry — rows in file order (GetRows) + a unique-key index
    /// for IIntKeyedRow/IStringKeyedRow types (GetById/GetByKey). A duplicate or
    /// empty key is non-fatal (first row wins + Log.Error + IsLoaded=false) —
    /// unlike the old ToDictionary, which threw out of boot.
    /// </summary>
    public sealed class BundledJsonProvider : IGameDataProvider, IMapTableStatus, IEnemyDeckTableStatus
    {
        private readonly string _gameDataFolder;

        public bool IsLoaded { get; private set; }

        /// <inheritdoc/>
        public bool MapTableUnreadable { get; private set; }

        /// <inheritdoc/>
        public bool EnemyDeckTableBroken { get; private set; }

        // ── Type-keyed registry (rebuilt by LoadAll) ─────────────────────
        private readonly Dictionary<Type, IList> _rowsByType = new();            // List<T>, file order
        private readonly Dictionary<Type, IDictionary> _indexByType = new();     // Dictionary<int|string, T>
        private readonly Dictionary<Type, MissLabel> _missLabels = new();        // per-table miss-warning wording
        private readonly HashSet<Type> _warnedUnregistered = new();
        private bool _keysOk = true; // false if any non-graceful table had a duplicate/empty key (ReportBadKey)

        // Typed shortcuts for the hot-ish / special lookups.
        private Dictionary<string, ConstantData> _constants;
        private Dictionary<string, DefaultTacticData[]> _defaultTacticsByClassId;
        private List<MatchRewardData> _matchRewards;
        private Dictionary<int, List<GachaBannerCharData>> _gachaBannerCharsByBannerId;

        // Keeps the pre-S4-0 warning text per table ("character missing: id=999").
        private readonly struct MissLabel
        {
            public readonly string Table;
            public readonly string KeyName;

            public MissLabel(string table, string keyName)
            {
                Table = table;
                KeyName = keyName;
            }
        }

        // overrideGameDataFolder: test-only seam (mirrors SaveService's
        // overridePath) so EditMode tests can point at a scratch fixture
        // folder instead of the real StreamingAssets/GameData, which doesn't
        // exist until the CSV→JSON converter has been run at least once.
        public BundledJsonProvider(string overrideGameDataFolder = null)
        {
            _gameDataFolder = overrideGameDataFolder
                ?? Path.Combine(Application.streamingAssetsPath, "GameData");
        }

        /// <summary>Row types registered by the last LoadAll (test seam — registry completeness).</summary>
        internal IReadOnlyCollection<Type> RegisteredRowTypes => _rowsByType.Keys;

        public void LoadAll()
        {
            bool allOk = true;
            _keysOk = true;
            _rowsByType.Clear();
            _indexByType.Clear();
            _missLabels.Clear();
            _warnedUnregistered.Clear();

            var constantTable = LoadTableOrNull<ConstantTable>("ConstantTable", ref allOk);
            Register(constantTable?.rows, "constant", "key");
            _constants = (Dictionary<string, ConstantData>)_indexByType[typeof(ConstantData)];

            var characterTable = LoadTableOrNull<CharacterTable>("CharacterTable", ref allOk);
            Register(characterTable?.rows, "character", "id");

            var heroClassTable = LoadTableOrNull<HeroClassTable>("HeroClassTable", ref allOk);
            Register(heroClassTable?.rows, "hero class", "classId");

            var tacticActionTable = LoadTableOrNull<TacticActionTable>("TacticActionTable", ref allOk);
            Register(tacticActionTable?.rows, "tactic action", "id");

            var tacticConditionTable = LoadTableOrNull<TacticConditionTable>("TacticConditionTable", ref allOk);
            Register(tacticConditionTable?.rows, "tactic condition", "id");

            var defaultTacticTable = LoadTableOrNull<DefaultTacticTable>("DefaultTacticTable", ref allOk);
            List<DefaultTacticData> defaultTactics = Register(defaultTacticTable?.rows, "default tactic", "id");
            _defaultTacticsByClassId = new Dictionary<string, DefaultTacticData[]>();
            foreach (var group in defaultTactics.GroupBy(r => r.ClassId))
            {
                _defaultTacticsByClassId[group.Key] = group.ToArray();
            }

            var defaultHeroRoleTable = LoadTableOrNull<DefaultHeroRoleTable>("DefaultHeroRoleTable", ref allOk);
            Register(defaultHeroRoleTable?.rows, "default hero role", "classId");

            // TeamInstructionTable is loaded GRACEFULLY (local ok, not the shared
            // allOk) — a project that hasn't re-imported the CSV yet must
            // still boot; the UI then shows raw tactic enum names (team-tactics
            // §2.2). Its absence must not flip IsLoaded nor log an Error (which
            // would fail EditMode tests that don't expect one).
            int teamInstructionCount = LoadTeamInstructions();

            var matchRewardTable = LoadTableOrNull<MatchRewardTable>("MatchRewardTable", ref allOk);
            _matchRewards = Register(matchRewardTable?.rows, "match reward", "id");

            var seasonRewardTable = LoadTableOrNull<SeasonRewardTable>("SeasonRewardTable", ref allOk);
            Register(seasonRewardTable?.rows, "season reward", "id");

            var gachaBannerTable = LoadTableOrNull<GachaBannerTable>("GachaBannerTable", ref allOk);
            Register(gachaBannerTable?.rows, "gacha banner", "bannerId"); // RowKey = BannerId

            var gachaBannerCharTable = LoadTableOrNull<GachaBannerCharTable>("GachaBannerCharTable", ref allOk);
            List<GachaBannerCharData> bannerChars = Register(gachaBannerCharTable?.rows, "gacha banner char", "id");
            _gachaBannerCharsByBannerId = new Dictionary<int, List<GachaBannerCharData>>();
            foreach (var group in bannerChars.GroupBy(r => r.BannerId))
            {
                _gachaBannerCharsByBannerId[group.Key] = group.ToList();
            }

            var recruitPoolTable = LoadTableOrNull<RecruitPoolTable>("RecruitPoolTable", ref allOk);
            Register(recruitPoolTable?.rows, "recruit pool", "id");

            var recruitTagTable = LoadTableOrNull<RecruitTagTable>("RecruitTagTable", ref allOk);
            Register(recruitTagTable?.rows, "recruit tag", "id");

            var recruitTimeTable = LoadTableOrNull<RecruitTimeTable>("RecruitTimeTable", ref allOk);
            Register(recruitTimeTable?.rows, "recruit time", "id");

            var essenceTypeTable = LoadTableOrNull<EssenceTypeTable>("EssenceTypeTable", ref allOk);
            Register(essenceTypeTable?.rows, "essence type", "key");

            var personalityTable = LoadTableOrNull<PersonalityDominanceTable>("PersonalityDominanceTable", ref allOk);
            Register(personalityTable?.rows, "personality allele", "id");

            var skillBasicTable = LoadTableOrNull<SkillBasicDominanceTable>("SkillBasicDominanceTable", ref allOk);
            Register(skillBasicTable?.rows, "skill-basic allele", "id");

            // PersonalityTierTable (hero-roster §12.6) is REQUIRED like LeaderTraitTable.
            var personalityTierTable = LoadTableOrNull<PersonalityTierTable>("PersonalityTierTable", ref allOk);
            Register(personalityTierTable?.rows, "personality tier", "id");

            // LeaderTraitTable (deck-leader §3.1) is REQUIRED like PersonalityDominanceTable: missing/failed → Error + IsLoaded=false.
            var leaderTraitTable = LoadTableOrNull<LeaderTraitTable>("LeaderTraitTable", ref allOk);
            List<LeaderTraitData> leaderTraits = Register(leaderTraitTable?.rows, "leader trait", "id");
            int leaderTraitCount = leaderTraits.Count;

            // SkillTable is loaded GRACEFULLY too (skills §2.2) — before the CSV re-import the game must
            // still boot and fight with no skills (every SkillCatalog.Find → null). Same Warn-not-Error rule.
            int skillCount = LoadSkills();

            // MapTable (map-terrain §2.1/§6.1) is editor-exported, not CSV — loaded GRACEFULLY: with 0 map prefabs the
            // exporter writes no file (§5.2 R4) and 0 maps = open map, so a missing file must not fail the boot.
            int mapCount = LoadMaps();

            // EnemyDeckTable (map-terrain §2.4/§10, M6) replaces the CSV EnemyPresetTable. Editor-exported like MapTable;
            // a broken table never fails the boot — EnemyDeckTableBroken makes the MATCH start fail instead (§10.2).
            int enemyDeckCount = LoadEnemyDecks();

            allOk &= _keysOk; // duplicate/empty keys (ReportBadKey) gate IsLoaded like a failed table
            IsLoaded = allOk;
            if (allOk) Log.Info($"BundledJsonProvider: all 19 core tables loaded ({teamInstructionCount} team-instruction rows, " +
                $"{skillCount} skill rows, {leaderTraitCount} leader-trait rows, {mapCount} map rows, " +
                $"{enemyDeckCount} enemy-deck rows; 23 tables total).");
            else Log.Error("BundledJsonProvider: one or more core tables failed to load — IsLoaded stays false.");
        }

        // Graceful, non-gating load (combat-ai §6.3): missing/failed file -> empty
        // list + a Warn (never an Error), IsLoaded unaffected. Registered either way.
        private int LoadTeamInstructions()
        {
            string path = Path.Combine(_gameDataFolder, "TeamInstructionTable.json");
            try
            {
                string json = File.ReadAllText(path);
                var table = JsonUtility.FromJson<TeamInstructionTable>(json);
                return Register(table?.rows, "team instruction", "id", graceful: true).Count;
            }
            catch (Exception e)
            {
                Log.Warn($"BundledJsonProvider: TeamInstructionTable.json unavailable ({path}) — team-tactic names fall back to enum names until CSV re-import. {e.Message}");
                return Register(new List<TeamInstructionData>(), "team instruction", "id").Count;
            }
        }

        // Graceful, non-gating load (skills §2.2) — same shape as LoadTeamInstructions: missing/failed file ->
        // empty list + a Warn (never an Error), IsLoaded unaffected. Registered either way.
        private int LoadSkills()
        {
            string path = Path.Combine(_gameDataFolder, "SkillTable.json");
            try
            {
                string json = File.ReadAllText(path);
                var table = JsonUtility.FromJson<SkillTable>(json);
                return Register(table?.rows, "skill", "id", graceful: true).Count;
            }
            catch (Exception e)
            {
                Log.Warn($"BundledJsonProvider: SkillTable.json unavailable ({path}) — heroes fight without skills until CSV re-import. {e.Message}");
                return Register(new List<SkillData>(), "skill", "id").Count;
            }
        }

        // Graceful, non-gating load (map-terrain §6.1) — same shape as LoadSkills: missing/failed file -> empty list +
        // a Warn (never an Error), IsLoaded unaffected. Registered either way (GetRows<MapData> never warns).
        // M5a 리뷰(b)1: a file that EXISTS but cannot be read (parse failure / IO error / null table) is NOT the open map —
        // MapTableUnreadable is set (Error log) and the map load fails. Only a missing file / empty table = open map.
        private int LoadMaps()
        {
            MapTableUnreadable = false;
            string path = Path.Combine(_gameDataFolder, "MapTable.json");
            string json;
            try
            {
                json = File.ReadAllText(path);
            }
            catch (Exception e) when (e is FileNotFoundException || e is DirectoryNotFoundException)
            {
                Log.Warn($"BundledJsonProvider: MapTable.json unavailable ({path}) — matches use the open map. {e.Message}");
                return Register(new List<MapData>(), "map", "mapId").Count;
            }
            catch (Exception e)
            {
                return MarkMapTableUnreadable(path, e.Message);
            }

            try
            {
                var table = JsonUtility.FromJson<MapTable>(json);
                if (table == null) return MarkMapTableUnreadable(path, "parsed to null");
                return Register(table.rows, "map", "mapId", graceful: true).Count;
            }
            catch (Exception e)
            {
                return MarkMapTableUnreadable(path, e.Message);
            }
        }

        // Non-gating load (map-terrain §10.2 ✅M6-G1~G3): a missing file, an unreadable one (IO / parse failure / null
        // table) or a duplicate Id = Error log + EnemyDeckTableBroken (the MATCH start fails: popup → Lobby, nothing is
        // repaired) and NO rows are registered. IsLoaded is not gated (same as MapTableUnreadable). A table that parses
        // with 0 rows is NOT broken (mirror fallback). Registered either way (GetRows<EnemyDeckData> never warns).
        private int LoadEnemyDecks()
        {
            EnemyDeckTableBroken = false;
            string path = Path.Combine(_gameDataFolder, "EnemyDeckTable.json");
            EnemyDeckTable table;
            try
            {
                table = JsonUtility.FromJson<EnemyDeckTable>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                return MarkEnemyDeckTableBroken(path, e is FileNotFoundException || e is DirectoryNotFoundException
                    ? "the file is missing" : $"unreadable — {e.Message}");
            }
            if (table == null) return MarkEnemyDeckTableBroken(path, "parsed to null");

            List<EnemyDeckData> rows = table.rows ?? new List<EnemyDeckData>();
            var seen = new HashSet<int>();
            foreach (EnemyDeckData row in rows)
            {
                if (row == null) continue;
                if (!seen.Add(row.Id)) return MarkEnemyDeckTableBroken(path, $"duplicate Id {row.Id}");
            }
            return Register(rows, "enemy deck", "id", graceful: true).Count;
        }

        private int MarkEnemyDeckTableBroken(string path, string reason)
        {
            EnemyDeckTableBroken = true;
            Log.Error($"BundledJsonProvider: EnemyDeckTable.json is broken ({path}): {reason} — matches will not start.");
            return Register(new List<EnemyDeckData>(), "enemy deck", "id").Count;
        }

        private int MarkMapTableUnreadable(string path, string reason)
        {
            MapTableUnreadable = true;
            Log.Error($"BundledJsonProvider: MapTable.json exists but is unreadable ({path}) — the match map load will fail. {reason}");
            return Register(new List<MapData>(), "map", "mapId").Count;
        }

        /// <summary>
        /// Registers a table's rows (file order; null → empty) and, for keyed
        /// row types, builds the unique-key index. A duplicate or null/empty key
        /// is NON-FATAL (S4-0 review): first row wins, Log.Error (Warn when
        /// <paramref name="graceful"/>), and IsLoaded goes false — a CSV mistake in a
        /// secondary key the importer doesn't check (ClassId/BannerId) must not
        /// throw out of boot. Rows list itself is untouched (GetRows unchanged).
        /// </summary>
        private List<T> Register<T>(List<T> rows, string table, string keyName, bool graceful = false)
            where T : class, ITableRow
        {
            rows ??= new List<T>();
            Type type = typeof(T);

            if (typeof(IIntKeyedRow).IsAssignableFrom(type))
            {
                var index = new Dictionary<int, T>(rows.Count);
                foreach (T row in rows)
                {
                    int key = ((IIntKeyedRow)row).RowKey;
                    if (!index.TryAdd(key, row)) ReportBadKey(table, keyName, key.ToString(), graceful);
                }
                _indexByType[type] = index;
            }
            else if (typeof(IStringKeyedRow).IsAssignableFrom(type))
            {
                var index = new Dictionary<string, T>(rows.Count); // default comparer = ordinal, case-sensitive (unchanged)
                foreach (T row in rows)
                {
                    string key = ((IStringKeyedRow)row).RowKey;
                    if (string.IsNullOrEmpty(key) || !index.TryAdd(key, row))
                    {
                        ReportBadKey(table, keyName, key ?? "<null>", graceful);
                    }
                }
                _indexByType[type] = index;
            }

            _rowsByType[type] = rows;
            _missLabels[type] = new MissLabel(table, keyName);
            return rows;
        }

        private void ReportBadKey(string table, string keyName, string key, bool graceful)
        {
            string msg = $"BundledJsonProvider: {table} has a duplicate/empty {keyName}={key} — first row kept, later row unreachable by key.";
            if (graceful)
            {
                Log.Warn(msg);
                return;
            }
            Log.Error(msg);
            _keysOk = false;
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

        // ── Generic lookups (meta-ui S4-0) ───────────────────────────────
        public IReadOnlyList<T> GetRows<T>() where T : class, ITableRow
        {
            if (_rowsByType.TryGetValue(typeof(T), out IList rows)) return (List<T>)rows;

            if (_warnedUnregistered.Add(typeof(T)))
            {
                Log.Warn($"BundledJsonProvider: no table registered for row type {typeof(T).Name} — returning empty.");
            }
            return Array.Empty<T>();
        }

        public T GetById<T>(int id) where T : class, IIntKeyedRow
        {
            if (_indexByType.TryGetValue(typeof(T), out IDictionary index)
                && ((Dictionary<int, T>)index).TryGetValue(id, out T row))
            {
                return row;
            }
            WarnMiss(typeof(T), id.ToString());
            return null;
        }

        public T GetByKey<T>(string key) where T : class, IStringKeyedRow
        {
            if (!string.IsNullOrEmpty(key)
                && _indexByType.TryGetValue(typeof(T), out IDictionary index)
                && ((Dictionary<string, T>)index).TryGetValue(key, out T row))
            {
                return row;
            }
            WarnMiss(typeof(T), key);
            return null;
        }

        private void WarnMiss(Type type, string key)
        {
            if (_missLabels.TryGetValue(type, out MissLabel label))
            {
                Log.Warn($"BundledJsonProvider: {label.Table} missing: {label.KeyName}={key}");
            }
            else
            {
                Log.Warn($"BundledJsonProvider: {type.Name} missing: key={key} (table not registered)");
            }
        }

        // ── Special lookups ──────────────────────────────────────────────
        public DefaultTacticData[] GetDefaultTactics(string classId)
        {
            if (_defaultTacticsByClassId != null && _defaultTacticsByClassId.TryGetValue(classId, out var rows)) return rows;
            Log.Warn($"BundledJsonProvider: default tactics missing: classId={classId}");
            return Array.Empty<DefaultTacticData>();
        }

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

        public IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId)
        {
            if (_gachaBannerCharsByBannerId != null && _gachaBannerCharsByBannerId.TryGetValue(bannerId, out var rows)) return rows;
            Log.Warn($"BundledJsonProvider: gacha banner chars missing: bannerId={bannerId}");
            return Array.Empty<GachaBannerCharData>();
        }
    }
}
