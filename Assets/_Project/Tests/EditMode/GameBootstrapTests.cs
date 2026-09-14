using FantasyManager.Core;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    public class GameBootstrapTests
    {
        [TearDown]
        public void TearDown()
        {
            GameServices.Reset(); // avoid cross-test static leakage
        }

        [Test]
        public void GameBootstrap_InitRegistersServices()
        {
            GameBootstrap.InitializeServices();

            Assert.IsTrue(GameServices.IsReady);
            Assert.IsNotNull(GameServices.Data);
            Assert.IsNotNull(GameServices.Save);
        }

        [Test]
        public void GameBootstrap_InitTwice_CleanState()
        {
            GameBootstrap.InitializeServices();
            GameBootstrap.InitializeServices();

            Assert.IsTrue(GameServices.IsReady);
            Assert.IsNotNull(GameServices.Data);
            Assert.IsNotNull(GameServices.Save);
        }

        [Test]
        public void GameServices_ResetClears()
        {
            GameBootstrap.InitializeServices();

            GameServices.Reset();

            Assert.IsFalse(GameServices.IsReady);
            Assert.IsNull(GameServices.Data);
            Assert.IsNull(GameServices.Save);
        }
    }
}
