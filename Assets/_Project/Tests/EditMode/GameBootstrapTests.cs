using System;
using System.IO;
using FantasyManager.App;
using FantasyManager.Core;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class GameBootstrapTests
    {
        // Inject a temp-path SaveService so bootstrap (esp. EnsureLocalUserId's
        // first-run write) never touches the developer's real save slot.
        private string _tempSavePath;

        [SetUp]
        public void SetUp()
        {
            _tempSavePath = Path.Combine(Path.GetTempPath(), $"fm_bootstrap_test_{Guid.NewGuid():N}.json");
        }

        [TearDown]
        public void TearDown()
        {
            GameServices.Reset(); // avoid cross-test static leakage
            if (File.Exists(_tempSavePath))
            {
                File.Delete(_tempSavePath);
            }
        }

        private void Init() => GameBootstrap.InitializeServices(new SaveService(_tempSavePath));

        [Test]
        public void GameBootstrap_InitRegistersServices()
        {
            Init();

            Assert.IsTrue(GameServices.IsReady);
            Assert.IsNotNull(GameServices.Data);
            Assert.IsNotNull(GameServices.Save);
            Assert.IsNotNull(GameServices.Heroes);
            Assert.IsNotNull(GameServices.DeckPresets);
            Assert.IsNotNull(GameServices.SceneFlow);
            // DeckPresetService size-normalizes the save section at construction (meta-ui §3.2).
            Assert.AreEqual(GameServices.DeckPresets.MaxPresets, GameServices.Save.Data.DeckPresets.Count);
        }

        [Test]
        public void GameBootstrap_InitTwice_CleanState()
        {
            Init();
            Init();

            Assert.IsTrue(GameServices.IsReady);
            Assert.IsNotNull(GameServices.Data);
            Assert.IsNotNull(GameServices.Save);
            Assert.IsNotNull(GameServices.Heroes);
        }

        [Test]
        public void GameServices_ResetClears()
        {
            Init();

            GameServices.Reset();

            Assert.IsFalse(GameServices.IsReady);
            Assert.IsNull(GameServices.Data);
            Assert.IsNull(GameServices.Save);
            Assert.IsNull(GameServices.Heroes);
            Assert.IsNull(GameServices.DeckPresets);
            Assert.IsNull(GameServices.SceneFlow);
        }
    }
}
