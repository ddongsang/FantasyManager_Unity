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
        private const string FileName = "save_slot0.json";

        private readonly string _path;

        public SaveData Data { get; private set; }

        public SaveService(string overridePath = null)
        {
            _path = overridePath ?? Path.Combine(Application.persistentDataPath, FileName);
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

        private void MigrateIfNeeded(SaveData d)
        {
            // SchemaVersion bump → field migration hook.
        }
    }
}
