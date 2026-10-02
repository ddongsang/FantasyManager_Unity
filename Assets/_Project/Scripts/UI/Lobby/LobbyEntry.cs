using FantasyManager.Core;
using FantasyManager.Match;
using UnityEngine;

namespace FantasyManager.UI
{
    /// <summary>
    /// Lobby scene entry point (meta-ui spec §5.2). One of the few places
    /// allowed to touch GameServices — the controller gets everything by ctor.
    /// </summary>
    [RequireComponent(typeof(UiRoot))]
    public sealed class LobbyEntry : MonoBehaviour
    {
        private const int PlayerLabelLength = 8;

        private UiRoot _ui;

        private void Start()
        {
            if (!GameServices.IsReady)
            {
                Log.Error("LobbyEntry: GameServices is not ready (bootstrap did not run).");
                return;
            }

            // Stand-in until the 9단계 gacha grants heroes (match-flow spec §3.2).
            DebugStarterTeam.EnsureTeam();

            if (_ui == null) _ui = GetComponent<UiRoot>();

            UiScreenCatalog catalog = _ui.Catalog;
            if (catalog == null || catalog.Lobby == null)
            {
                Log.Error("LobbyEntry: UiScreenCatalog / Lobby UXML not assigned.");
                return;
            }

            string userId = GameServices.Save?.Data?.UserId ?? string.Empty;
            string playerLabel = userId.Length > PlayerLabelLength ? userId.Substring(0, PlayerLabelLength) : userId;

            _ui.Stack.Push(new LobbyScreen(catalog.Lobby, playerLabel, GameServices.SceneFlow,
                GameServices.DeckPresets, GameServices.Heroes, GameServices.Data));
        }
    }
}
