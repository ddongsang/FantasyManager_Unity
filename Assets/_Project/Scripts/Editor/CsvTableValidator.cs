using System.Collections.Generic;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Table-agnostic validation primitives (static-data-pipeline spec §4.4)
    /// — pure static, unit-testable. Header/duplicate checks are hard
    /// errors that block writing that table's JSON. Cross-table reference
    /// checks are handled separately by CsvToJsonImporter as warnings only
    /// (spec §13 Q11) — not part of this class.
    /// </summary>
    public static class CsvTableValidator
    {
        // Order-agnostic set comparison — column reordering in the CSV isn't
        // an error, only missing/extra/renamed/duplicated columns are.
        public static bool HeaderMatches(string[] header, string[] expectedColumns)
        {
            if (header == null || expectedColumns == null) return false;
            if (header.Length != expectedColumns.Length) return false;

            var headerSet = new HashSet<string>(header);
            if (headerSet.Count != header.Length) return false; // duplicate column name in the header itself

            return headerSet.SetEquals(expectedColumns);
        }

        public static bool TryFindDuplicate(IEnumerable<string> keys, out string duplicate)
        {
            var seen = new HashSet<string>();
            foreach (var key in keys)
            {
                if (!seen.Add(key))
                {
                    duplicate = key;
                    return true;
                }
            }
            duplicate = null;
            return false;
        }
    }
}
