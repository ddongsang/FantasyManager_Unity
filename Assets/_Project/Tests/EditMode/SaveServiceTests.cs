using System;
using System.IO;
using FantasyManager.Core;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class SaveServiceTests
    {
        private string _tempPath;

        [TearDown]
        public void TearDown()
        {
            if (_tempPath != null && File.Exists(_tempPath))
            {
                File.Delete(_tempPath);
            }
            _tempPath = null;
        }

        [Test]
        public void SaveService_RoundTrip()
        {
            _tempPath = Path.Combine(Path.GetTempPath(), $"fm_save_test_{Guid.NewGuid():N}.json");

            var writer = new SaveService(_tempPath);
            writer.Load(); // no file yet -> fresh SaveData
            writer.Data.SchemaVersion = 7;
            writer.Save();

            var reader = new SaveService(_tempPath);
            reader.Load();

            Assert.AreEqual(7, reader.Data.SchemaVersion);
        }
    }
}
