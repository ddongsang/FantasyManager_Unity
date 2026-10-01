using System;
using FantasyManager.Data;
using UnityEngine.SceneManagement;

namespace FantasyManager.Core
{
    /// <summary>
    /// Scene transition service + Lobby -> Match handoff (meta-ui spec §4).
    /// Persistent (registered in GameServices by the App bootstrap), so
    /// PendingMatch is the ONE piece of state that crosses a scene load
    /// (spec §11). Infra only — no domain references.
    ///
    /// v1 uses synchronous SceneManager.LoadScene (2 light scenes); async load
    /// + loading screen is parked until Addressables (⏸, spec §4).
    /// </summary>
    public class SceneFlow
    {
        public const string LobbySceneName = "Lobby";
        public const string MatchSceneName = "Match";

        private readonly Action<string> _loadScene;

        public MatchRequest PendingMatch { get; private set; }

        // loadScene override = test seam (EditMode cannot call
        // SceneManager.LoadScene); production uses the synchronous loader.
        public SceneFlow(Action<string> loadScene = null)
        {
            _loadScene = loadScene ?? (name => SceneManager.LoadScene(name));
        }

        public void LoadLobby()
        {
            Log.Info("SceneFlow: loading Lobby.");
            _loadScene(LobbySceneName);
        }

        public void LoadMatch(MatchRequest request)
        {
            if (request == null)
            {
                Log.Warn("SceneFlow.LoadMatch: rejected — null request.");
                return;
            }

            PendingMatch = request;
            Log.Info($"SceneFlow: loading Match (preset={request.PresetIndex}, seed={request.MatchSeed}).");
            _loadScene(MatchSceneName);
        }

        /// <summary>
        /// One-shot read: returns the pending request and clears it, so a
        /// later direct Match load (or a reload) never replays a stale request.
        /// Null when nothing is pending (e.g. Match scene played directly).
        /// </summary>
        public MatchRequest ConsumePendingMatch()
        {
            MatchRequest request = PendingMatch;
            PendingMatch = null;
            return request;
        }
    }
}
