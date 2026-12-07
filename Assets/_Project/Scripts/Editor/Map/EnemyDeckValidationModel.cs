using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FantasyManager.Data;
using UnityEngine;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// The game-data facts <see cref="EnemyDeckValidator"/> (map-terrain §8.2) checks references against: the id sets of
    /// the CharacterTable / PersonalityDominanceTable / SkillBasicDominanceTable / LeaderTraitTable (same tables the
    /// DataValidator cross-checks CharacterTable against) and the tuning (player zone, arena) from ConstantTable.
    /// A null id set = that table could not be read → its rule is skipped (the read problem is in <see cref="LoadErrors"/>
    /// and is itself an Error). Plain data so EditMode tests build it by hand.
    /// </summary>
    public sealed class EnemyDeckGameData
    {
        public const string CharacterTableFile = "CharacterTable.json";
        public const string PersonalityTableFile = "PersonalityDominanceTable.json";
        public const string BasicSkillTableFile = "SkillBasicDominanceTable.json";
        public const string LeaderTraitTableFile = "LeaderTraitTable.json";
        public const string ConstantTableFile = "ConstantTable.json";
        public const string TacticConditionTableFile = "TacticConditionTable.json";
        public const string TacticActionTableFile = "TacticActionTable.json";

        /// <summary>TacticConditionTable ids (✅M6-G9; 0 = "always" is not in the table and is allowed by the validator).</summary>
        public HashSet<int> ConditionIds;

        /// <summary>TacticActionTable ids (✅M6-G9; 0 = empty slot is allowed by the validator, like the game).</summary>
        public HashSet<int> ActionIds;

        public HashSet<int> CharacterIds;
        public HashSet<int> PersonalityIds;
        public HashSet<int> BasicSkillIds;
        public HashSet<int> LeaderTraitIds;

        /// <summary>CharacterId → table DisplayName (export window labels only).</summary>
        public Dictionary<int, string> CharacterNames = new Dictionary<int, string>();

        public MapTuningInfo Tuning = new MapTuningInfo();

        /// <summary>Tables that could not be read — each is a validation Error (the rules reading them were skipped).</summary>
        public readonly List<string> LoadErrors = new List<string>();

        public static string DefaultFolder => Path.Combine(Application.streamingAssetsPath, "GameData");

        /// <summary>Reads the generated JSON tables from <paramref name="folder"/> (default: StreamingAssets/GameData).</summary>
        public static EnemyDeckGameData Load(string folder = null)
        {
            string dir = folder ?? DefaultFolder;
            var data = new EnemyDeckGameData
            {
                Tuning = MapTuningReader.Load(Path.Combine(dir, ConstantTableFile)),
            };

            if (TryRead(dir, CharacterTableFile, data.LoadErrors, out CharacterTable characters) && characters.rows != null)
            {
                data.CharacterIds = new HashSet<int>();
                foreach (CharacterData c in characters.rows)
                {
                    if (c == null) continue;
                    data.CharacterIds.Add(c.Id);
                    data.CharacterNames[c.Id] = c.DisplayName ?? string.Empty;
                }
            }
            data.PersonalityIds = ReadIds<PersonalityDominanceTable, PersonalityAlleleData>(dir, PersonalityTableFile, t => t.rows, r => r.Id, data.LoadErrors);
            data.BasicSkillIds = ReadIds<SkillBasicDominanceTable, SkillBasicAlleleData>(dir, BasicSkillTableFile, t => t.rows, r => r.Id, data.LoadErrors);
            data.LeaderTraitIds = ReadIds<LeaderTraitTable, LeaderTraitData>(dir, LeaderTraitTableFile, t => t.rows, r => r.Id, data.LoadErrors);
            data.ConditionIds = ReadIds<TacticConditionTable, TacticConditionData>(dir, TacticConditionTableFile, t => t.rows, r => r.Id, data.LoadErrors);
            data.ActionIds = ReadIds<TacticActionTable, TacticActionData>(dir, TacticActionTableFile, t => t.rows, r => r.Id, data.LoadErrors);
            return data;
        }

        private static HashSet<int> ReadIds<TTable, TRow>(string dir, string file, Func<TTable, List<TRow>> rows,
            Func<TRow, int> id, List<string> errors) where TTable : class where TRow : class
        {
            if (!TryRead(dir, file, errors, out TTable table)) return null;
            List<TRow> list = rows(table);
            if (list == null)
            {
                errors.Add($"{file} has no rows — enemy deck references to it cannot be verified.");
                return null;
            }
            var set = new HashSet<int>();
            foreach (TRow r in list)
            {
                if (r != null) set.Add(id(r));
            }
            return set;
        }

        private static bool TryRead<T>(string dir, string file, List<string> errors, out T value) where T : class
        {
            value = null;
            string path = Path.Combine(dir, file);
            try
            {
                if (!File.Exists(path))
                {
                    errors.Add($"{file} not found in {dir} — enemy deck references to it cannot be verified.");
                    return false;
                }
                value = JsonUtility.FromJson<T>(File.ReadAllText(path));
                if (value == null)
                {
                    errors.Add($"{file} is empty — enemy deck references to it cannot be verified.");
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                errors.Add($"{file} cannot be read ({e.Message}) — enemy deck references to it cannot be verified.");
                return false;
            }
        }
    }

    /// <summary>Input of <see cref="EnemyDeckValidator"/> (map-terrain §8.2).</summary>
    public sealed class EnemyDeckValidationInput
    {
        /// <summary>The table rows. Null = the file is missing / unreadable (one Error, from <see cref="SourceErrors"/>).</summary>
        public List<EnemyDeckData> Rows;

        /// <summary>Why <see cref="Rows"/> is null (missing file / parse failure); each entry is an Error.</summary>
        public List<string> SourceErrors = new List<string>();

        public EnemyDeckGameData GameData = new EnemyDeckGameData();
    }

    /// <summary>File access for <c>EnemyDeckTable.json</c> (same formatting as the other generated tables: JsonUtility pretty print, UTF-8 no BOM).</summary>
    public static class EnemyDeckTableFile
    {
        /// <summary>
        /// Reads + parses the table. False with a message when the file is missing, empty or unparsable. A file whose
        /// <c>rows</c> is absent reads as an empty list (the validator then reports "no rows").
        /// </summary>
        public static bool TryRead(string path, out List<EnemyDeckData> rows, out string error)
        {
            rows = null;
            error = null;
            try
            {
                if (!File.Exists(path))
                {
                    error = $"EnemyDeckTable.json not found at {path}.";
                    return false;
                }
                var table = JsonUtility.FromJson<EnemyDeckTable>(File.ReadAllText(path));
                if (table == null)
                {
                    error = $"EnemyDeckTable.json at {path} is empty.";
                    return false;
                }
                rows = table.rows ?? new List<EnemyDeckData>();
                return true;
            }
            catch (Exception e)
            {
                error = $"EnemyDeckTable.json cannot be parsed — {e.Message}";
                return false;
            }
        }

        /// <summary>The validator input for the table at <paramref name="path"/> (read problems land in SourceErrors).</summary>
        public static EnemyDeckValidationInput LoadInput(string path, EnemyDeckGameData gameData)
        {
            var input = new EnemyDeckValidationInput { GameData = gameData ?? new EnemyDeckGameData() };
            if (TryRead(path, out List<EnemyDeckData> rows, out string error)) input.Rows = rows;
            else input.SourceErrors.Add(error);
            return input;
        }

        public static string ToJson(IReadOnlyList<EnemyDeckData> rows) =>
            JsonUtility.ToJson(new EnemyDeckTable { rows = new List<EnemyDeckData>(rows) }, prettyPrint: true);

        public static void Write(string path, IReadOnlyList<EnemyDeckData> rows)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            // Atomic: write a sibling temp file, then replace — a crash mid-write never leaves a half-written table.
            string tmp = path + ".tmp";
            try
            {
                File.WriteAllText(tmp, ToJson(rows), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }
    }
}
