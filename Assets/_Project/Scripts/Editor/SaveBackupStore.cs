using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FantasyManager.Core;

namespace FantasyManager.Editor
{
    /// <summary>One backup file in the backup folder (newest first in <see cref="SaveBackupStore.List"/>).</summary>
    public readonly struct SaveBackupEntry
    {
        public readonly string Path;
        public readonly string FileName;
        public readonly long SizeBytes;

        public SaveBackupEntry(string path, string fileName, long sizeBytes)
        {
            Path = path;
            FileName = fileName;
            SizeBytes = sizeBytes;
        }
    }

    /// <summary>
    /// File IO behind the Editor Save Tools window (first-playable spec §7). Backs up,
    /// lists, restores and resets the single save slot. Paths come in by ctor so EditMode
    /// tests run in a temp folder; no Unity API here. Restore / Reset always back up the
    /// current save first (auto-before-*), so nothing is lost by a wrong click.
    /// </summary>
    public sealed class SaveBackupStore
    {
        public const string BackupFolderName = "SaveBackups";
        public const string AutoBeforeRestoreLabel = "auto-before-restore";
        public const string AutoBeforeResetLabel = "auto-before-reset";

        private const string TimeFormat = "yyyyMMdd-HHmmss";
        private const string Extension = ".json";
        private const int MaxLabelLength = 40;

        private readonly Func<DateTime> _now;

        public string SavePath { get; }
        public string BackupDir { get; }
        public bool HasSave => File.Exists(SavePath);

        public SaveBackupStore(string savePath, string backupDir, Func<DateTime> now = null)
        {
            SavePath = savePath;
            BackupDir = backupDir;
            _now = now ?? (() => DateTime.Now);
        }

        /// <summary>The real save slot + its sibling SaveBackups folder.</summary>
        public static SaveBackupStore ForCurrentProject()
        {
            string savePath = SaveService.DefaultPath;
            return new SaveBackupStore(savePath, Path.Combine(Path.GetDirectoryName(savePath), BackupFolderName));
        }

        /// <summary>Copies the current save to a new backup. Null when there is no save.</summary>
        public string Backup(string label)
        {
            if (!HasSave) return null;
            Directory.CreateDirectory(BackupDir);
            string path = UniquePath(_now().ToString(TimeFormat) + LabelSuffix(label));
            File.Copy(SavePath, path);
            Log.Info($"SaveTools: backup → {path}");
            return path;
        }

        /// <summary>Backups, newest first (the timestamp prefix sorts by name).</summary>
        public IReadOnlyList<SaveBackupEntry> List()
        {
            var entries = new List<SaveBackupEntry>();
            if (!Directory.Exists(BackupDir)) return entries;
            foreach (string path in Directory.GetFiles(BackupDir, "*" + Extension))
            {
                entries.Add(new SaveBackupEntry(path, Path.GetFileName(path), new FileInfo(path).Length));
            }
            entries.Sort((a, b) => string.CompareOrdinal(b.FileName, a.FileName));
            return entries;
        }

        /// <summary>
        /// Replaces the current save with <paramref name="backupPath"/>. Backs up the current
        /// save first (when one exists) and returns that auto-backup's path (null if none).
        /// </summary>
        public string Restore(string backupPath)
        {
            if (!File.Exists(backupPath)) throw new FileNotFoundException("Backup not found.", backupPath);
            string auto = Backup(AutoBeforeRestoreLabel);
            string dir = Path.GetDirectoryName(SavePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Copy(backupPath, SavePath, overwrite: true);
            Log.Info($"SaveTools: restored {Path.GetFileName(backupPath)} → {SavePath}");
            return auto;
        }

        /// <summary>
        /// Moves the current save into the backup folder (auto-before-reset), so the next
        /// Play boots a new save. Returns the moved file's path; null when there was no save.
        /// </summary>
        public string Reset()
        {
            if (!HasSave) return null;
            Directory.CreateDirectory(BackupDir);
            string path = UniquePath(_now().ToString(TimeFormat) + LabelSuffix(AutoBeforeResetLabel));
            File.Move(SavePath, path);
            Log.Info($"SaveTools: reset — current save moved to {path}");
            return path;
        }

        /// <summary>Label → file-name-safe text: trimmed, invalid chars / whitespace → '_', max 40 chars.</summary>
        public static string SanitizeLabel(string label)
        {
            if (string.IsNullOrWhiteSpace(label)) return string.Empty;
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder();
            foreach (char c in label.Trim())
            {
                sb.Append(char.IsWhiteSpace(c) || Array.IndexOf(invalid, c) >= 0 ? '_' : c);
                if (sb.Length >= MaxLabelLength) break;
            }
            return sb.ToString();
        }

        private static string LabelSuffix(string label)
        {
            string clean = SanitizeLabel(label);
            return clean.Length == 0 ? string.Empty : "_" + clean;
        }

        // Same second + same label → "-2", "-3" … so a backup never overwrites another.
        private string UniquePath(string stem)
        {
            string path = Path.Combine(BackupDir, stem + Extension);
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(BackupDir, $"{stem}-{n}{Extension}");
            return path;
        }
    }
}
