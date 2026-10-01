using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui spec §4/§13 — SceneFlow handoff. Scene loads go through the
    /// injected loader (EditMode cannot call SceneManager.LoadScene).
    /// </summary>
    public class SceneFlowTests
    {
        [Test]
        public void ConsumePendingMatch_IsOneShot()
        {
            var loaded = new List<string>();
            var flow = new SceneFlow(loaded.Add);
            var request = new MatchRequest { PresetIndex = 2, MatchSeed = 777 };

            flow.LoadMatch(request);

            Assert.AreSame(request, flow.PendingMatch);
            CollectionAssert.AreEqual(new[] { SceneFlow.MatchSceneName }, loaded);

            MatchRequest first = flow.ConsumePendingMatch();
            MatchRequest second = flow.ConsumePendingMatch();

            Assert.AreSame(request, first);
            Assert.IsNull(second);
            Assert.IsNull(flow.PendingMatch);
        }

        [Test]
        public void ConsumePendingMatch_NothingPending_Null()
        {
            var flow = new SceneFlow(_ => { });

            Assert.IsNull(flow.ConsumePendingMatch());
        }

        [Test]
        public void LoadMatch_Null_Rejected_NoLoad()
        {
            var loaded = new List<string>();
            var flow = new SceneFlow(loaded.Add);

            flow.LoadMatch(null);

            Assert.IsEmpty(loaded);
            Assert.IsNull(flow.PendingMatch);
        }

        [Test]
        public void LoadLobby_LoadsLobbyScene()
        {
            var loaded = new List<string>();
            var flow = new SceneFlow(loaded.Add);

            flow.LoadLobby();

            CollectionAssert.AreEqual(new[] { SceneFlow.LobbySceneName }, loaded);
        }
    }
}
