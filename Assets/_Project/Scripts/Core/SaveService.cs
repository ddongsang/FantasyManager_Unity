using System;
using System.IO;
using FantasyManager.Data;
using UnityEngine;

namespace FantasyManager.Core
{
    /// <summary>
    /// Container IO for the single-slot JSON save (v1 local). Domain services
    /// contribute their own section to <see cref="Data"/> (contributor
    /// pattern) — SaveService itself has no domain knowledge.
    /// </summary>
    public class SaveService
    {
        public const string SlotFileName = "save_slot0.json";

        /// <summary>Real save location — also read by the Editor Save Tools window (first-playable §7.2).</summary>
        public static string DefaultPath => Path.Combine(Application.persistentDataPath, SlotFileName);

        private readonly string _path;

        public SaveData Data { get; private set; }

        public SaveService(string overridePath = null)
        {
            _path = overridePath ?? DefaultPath;
        }

        public void Load()
        {
            if (File.Exists(_path))
            {
                try
                {
                    Data = JsonUtility.FromJson<SaveData>(File.ReadAllText(_path)) ?? new SaveData();
                }
                catch (Exception e)
                {
                    Log.Warn($"Save load failed, new slot: {e.Message}");
                    Data = new SaveData();
                }
            }
            else
            {
                Data = new SaveData();
            }

            MigrateIfNeeded(Data);
        }

        // virtual: test seam only (EditMode counting subclass asserts "exactly one Save per commit").
        public virtual void Save()
        {
            try
            {
                File.WriteAllText(_path, JsonUtility.ToJson(Data, prettyPrint: true));
            }
            catch (Exception e)
            {
                Log.Warn($"Save write failed: {e.Message}");
            }
        }

        public const string V1BackupFileName = "save.v1.bak";

        private void MigrateIfNeeded(SaveData d)
        {
            // deck-leader §4: schema < 2 → back up the old file, then start a fresh save (design D7).
            if (d == null || d.SchemaVersion >= SaveData.CurrentSchemaVersion) return;

            try
            {
                if (File.Exists(_path))
                {
                    string dir = Path.GetDirectoryName(_path);
                    string backup = Path.Combine(string.IsNullOrEmpty(dir) ? string.Empty : dir, V1BackupFileName);
                    File.Copy(_path, backup, overwrite: true);
                }
            }
            catch (Exception e)
            {
                Log.Warn($"[Save] v1 backup failed, continuing with reset: {e.Message}");
            }

            Log.Warn("[Save] schema 1 → 2: save reset (deck-leader)");
            Data = new SaveData();
        }
    }
}
