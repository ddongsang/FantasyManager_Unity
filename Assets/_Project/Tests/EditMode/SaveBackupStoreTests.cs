using System;
using System.IO;
using FantasyManager.Editor;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>first-playable spec §7.4 — Save Tools file IO in a temp folder (never the real save).</summary>
    public class SaveBackupStoreTests
    {
        private string _root;
        private string _savePath;
        private string _backupDir;
        private DateTime _now;
        private SaveBackupStore _store;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "fm-savetools-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            _savePath = Path.Combine(_root, "save_slot0.json");
            _backupDir = Path.Combine(_root, SaveBackupStore.BackupFolderName);
            _now = new DateTime(2026, 10, 16, 15, 30, 0);
            _store = new SaveBackupStore(_savePath, _backupDir, () => _now);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }

        [Test]
        public void Backup_NoSave_ReturnsNull()
        {
            Assert.IsNull(_store.Backup("x"));
            Assert.AreEqual(0, _store.List().Count);
        }

        [Test]
        public void Backup_CopiesSave_WithTimestampAndLabel()
        {
            File.WriteAllText(_savePath, "A");

            string path = _store.Backup("s5 done");

            Assert.AreEqual("20261016-153000_s5_done.json", Path.GetFileName(path));
            Assert.AreEqual("A", File.ReadAllText(path));
            Assert.IsTrue(File.Exists(_savePath), "backup must not touch the current save");
        }

        [Test]
        public void Backup_SameSecondSameLabel_DoesNotOverwrite()
        {
            File.WriteAllText(_savePath, "A");

            string first = _store.Backup("x");
            string second = _store.Backup("x");

            Assert.AreNotEqual(first, second);
            Assert.AreEqual(2, _store.List().Count);
        }

        [Test]
        public void List_NewestFirst()
        {
            File.WriteAllText(_savePath, "A");
            _store.Backup("old");
            _now = _now.AddMinutes(5);
            _store.Backup("new");

            var list = _store.List();

            Assert.AreEqual("20261016-153500_new.json", list[0].FileName);
            Assert.AreEqual("20261016-153000_old.json", list[1].FileName);
        }

        [Test]
        public void Restore_BacksUpCurrent_ThenReplaces()
        {
            File.WriteAllText(_savePath, "OLD");
            string backup = _store.Backup("keep");
            File.WriteAllText(_savePath, "CURRENT");
            _now = _now.AddMinutes(1);

            string auto = _store.Restore(backup);

            Assert.AreEqual("OLD", File.ReadAllText(_savePath));
            Assert.IsNotNull(auto);
            StringAssert.Contains(SaveBackupStore.AutoBeforeRestoreLabel, Path.GetFileName(auto));
            Assert.AreEqual("CURRENT", File.ReadAllText(auto));
        }

        [Test]
        public void Restore_NoCurrentSave_SkipsAutoBackup()
        {
            File.WriteAllText(_savePath, "OLD");
            string backup = _store.Backup("keep");
            File.Delete(_savePath);

            string auto = _store.Restore(backup);

            Assert.IsNull(auto);
            Assert.AreEqual("OLD", File.ReadAllText(_savePath));
        }

        [Test]
        public void Restore_MissingBackup_Throws()
        {
            Assert.Throws<FileNotFoundException>(() => _store.Restore(Path.Combine(_backupDir, "nope.json")));
        }

        [Test]
        public void Reset_MovesSaveIntoBackups()
        {
            File.WriteAllText(_savePath, "CURRENT");

            string moved = _store.Reset();

            Assert.IsFalse(_store.HasSave);
            StringAssert.Contains(SaveBackupStore.AutoBeforeResetLabel, Path.GetFileName(moved));
            Assert.AreEqual("CURRENT", File.ReadAllText(moved));
        }

        [Test]
        public void Reset_NoSave_ReturnsNull()
        {
            Assert.IsNull(_store.Reset());
        }

        [TestCase(null, "")]
        [TestCase("   ", "")]
        [TestCase(" a b ", "a_b")]
        [TestCase("x/y:z", "x_y_z")]
        public void SanitizeLabel(string input, string expected)
        {
            Assert.AreEqual(expected, SaveBackupStore.SanitizeLabel(input));
        }
    }
}
