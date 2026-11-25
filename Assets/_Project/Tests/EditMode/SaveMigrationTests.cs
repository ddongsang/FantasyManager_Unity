using System;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>deck-leader §4 — schema 1 → 2 save reset with a save.v1.bak backup.</summary>
    public class SaveMigrationTests
    {
        private string _dir;
        private string _path;
        private string _backup;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "fm_save_migration_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _path = Path.Combine(_dir, SaveService.SlotFileName);
            _backup = Path.Combine(_dir, SaveService.V1BackupFileName);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        [Test]
        public void NewSaveData_DefaultsToSchema2()
        {
            Assert.AreEqual(2, new SaveData().SchemaVersion);
        }

        [Test]
        public void Schema1_BacksUpOriginalFile_AndResets()
        {
            const string v1 = "{\"SchemaVersion\":1,\"UserId\":\"old-user\",\"Wallet\":{\"Initialized\":true,\"Gold\":5}}";
            File.WriteAllText(_path, v1);

            var save = new SaveService(_path);
            save.Load();

            Assert.IsTrue(File.Exists(_backup), "save.v1.bak created next to the save");
            Assert.AreEqual(v1, File.ReadAllText(_backup), "backup is a copy of the v1 file");
            Assert.AreEqual(2, save.Data.SchemaVersion);
            Assert.IsTrue(string.IsNullOrEmpty(save.Data.UserId), "reset to a fresh SaveData");
            Assert.AreEqual(0, save.Data.Heroes.Count);
            Assert.IsFalse(save.Data.Wallet.Initialized);
        }

        [Test]
        public void Schema1_BackupOverwritesExistingBak()
        {
            File.WriteAllText(_backup, "stale");
            File.WriteAllText(_path, "{\"SchemaVersion\":1,\"UserId\":\"u\"}");

            new SaveService(_path).Load();

            StringAssert.Contains("\"UserId\":\"u\"", File.ReadAllText(_backup));
        }

        [Test]
        public void Schema1_BackupFailure_IsNonFatal_StillResets()
        {
            Directory.CreateDirectory(_backup); // a directory at the .bak path makes File.Copy throw
            File.WriteAllText(_path, "{\"SchemaVersion\":1,\"UserId\":\"old-user\"}");

            var save = new SaveService(_path);
            Assert.DoesNotThrow(() => save.Load());

            Assert.AreEqual(2, save.Data.SchemaVersion);
            Assert.IsTrue(string.IsNullOrEmpty(save.Data.UserId), "still reset to a fresh SaveData");
            Assert.IsTrue(Directory.Exists(_backup), "the blocking directory is untouched");
        }

        [Test]
        public void CorruptJson_NewSave_ParseFailurePathUnchanged_NoBackup()
        {
            File.WriteAllText(_path, "{ this is not json");

            var save = new SaveService(_path);
            save.Load();

            Assert.IsNotNull(save.Data);
            Assert.AreEqual(2, save.Data.SchemaVersion);
            Assert.IsTrue(string.IsNullOrEmpty(save.Data.UserId));
            Assert.IsFalse(File.Exists(_backup), "parse failure falls back to a new save before migration; no backup is made");
        }

        [Test]
        public void Schema2_LoadsAsIs_NoBackup()
        {
            File.WriteAllText(_path, "{\"SchemaVersion\":2,\"UserId\":\"keep-me\"}");

            var save = new SaveService(_path);
            save.Load();

            Assert.AreEqual("keep-me", save.Data.UserId);
            Assert.IsFalse(File.Exists(_backup));
        }

        [Test]
        public void MissingFile_NewSave_NoBackup()
        {
            var save = new SaveService(_path);
            save.Load();

            Assert.AreEqual(2, save.Data.SchemaVersion);
            Assert.IsFalse(File.Exists(_backup));
        }

        [Test]
        public void ResetThenSave_WritesSchema2File_BackupStaysV1()
        {
            const string v1 = "{\"SchemaVersion\":1,\"UserId\":\"old\"}";
            File.WriteAllText(_path, v1);

            var save = new SaveService(_path);
            save.Load();
            save.Save();

            var reread = JsonUtility.FromJson<SaveData>(File.ReadAllText(_path));
            Assert.AreEqual(2, reread.SchemaVersion);
            Assert.AreEqual(v1, File.ReadAllText(_backup));

            // A second boot of the migrated file must not back up / reset again.
            File.WriteAllText(_backup, "marker");
            new SaveService(_path).Load();
            Assert.AreEqual("marker", File.ReadAllText(_backup));
        }
    }
}
