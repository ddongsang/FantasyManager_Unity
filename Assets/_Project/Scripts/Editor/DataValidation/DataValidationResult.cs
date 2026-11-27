using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FantasyManager.Core;
using UnityEngine;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Result file DTO (data-validator spec §5) written to Logs/data-validation/last-result.json after every
    /// import. Field names are the JSON keys (read by .claude/hooks/require-data-validation.ps1).
    /// </summary>
    [Serializable]
    public class DataValidationResult
    {
        public const int CurrentSchema = 1;
        public const int MaxListed = 50;

        [Serializable]
        public class CsvHash
        {
            public string file;
            public string sha256;
        }

        public int schema = CurrentSchema;
        public string finishedUtc;
        public bool passed;
        public bool writeFailed;
        public int errorCount;
        public int warnCount;
        public List<CsvHash> csv = new List<CsvHash>();
        public List<string> errors = new List<string>();
        public List<string> warnings = new List<string>();

        // Not part of the file (JsonUtility skips NonSerialized): runtime outcome flags for the caller.
        [NonSerialized] public bool JsonWritten;
        [NonSerialized] public bool ResultFileWritten;

        /// <summary>Lowercase hex SHA-256 of the raw bytes.</summary>
        public static string Sha256Hex(byte[] bytes)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes ?? Array.Empty<byte>());
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>Keeps at most <see cref="MaxListed"/> entries; when truncated the last one is "… N more".</summary>
        public static List<string> Cap(List<string> items)
        {
            if (items == null || items.Count <= MaxListed) return items ?? new List<string>();
            var capped = new List<string>(items.GetRange(0, MaxListed - 1));
            capped.Add($"… {items.Count - (MaxListed - 1)} more");
            return capped;
        }

        /// <summary>Writes UTF-8 (no BOM) JSON, creating the folder. Returns false (and logs) on IO failure.</summary>
        public bool Write(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, JsonUtility.ToJson(this, prettyPrint: true), new UTF8Encoding(false));
                return true;
            }
            catch (Exception e)
            {
                Log.Error($"DataValidationResult: cannot write result file {path} — {e.Message}");
                return false;
            }
        }
    }
}
