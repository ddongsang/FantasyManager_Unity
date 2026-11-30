using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FantasyManager.Core;
using UnityEngine;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Result file DTO of the generated-data check (map-terrain §5.5), written to
    /// <c>Logs/generated-data-validation/last-result.json</c> after every export / validation run. Field names are the
    /// JSON keys (read by .claude/hooks/require-map-validation.ps1). Mirrors <see cref="DataValidationResult"/>.
    /// </summary>
    [Serializable]
    public class GeneratedDataResult
    {
        public const int CurrentSchema = 1;

        [Serializable]
        public class FileHash
        {
            public string file;
            public string sha256;
        }

        public int schema = CurrentSchema;
        public string finishedUtc;
        public bool passed;
        public int errorCount;
        public int warnCount;
        public List<string> errors = new List<string>();
        public List<string> warnings = new List<string>();
        public List<FileHash> files = new List<FileHash>();

        /// <summary>Default location of the result file (git-ignored, survives Unity launches).</summary>
        public static string DefaultResultPath(string projectRoot) =>
            Path.Combine(projectRoot, "Logs", "generated-data-validation", "last-result.json");

        /// <summary>Writes UTF-8 (no BOM) JSON, creating the folder. False (and logs) on IO failure.</summary>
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
                Log.Error($"GeneratedDataResult: cannot write result file {path} — {e.Message}");
                return false;
            }
        }
    }
}
