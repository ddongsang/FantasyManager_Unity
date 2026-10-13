using FantasyManager.Core;
using FantasyManager.Data;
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

        [SerializeField] private FormationStage _stage; // lobby formation stage (spec §5.1) — DeckEdit host

        private UiRoot _ui;

        // Plain delegate assignment (not an event) — cleared so the stage never
        // calls into a destroyed UiRoot if it outlives this component.
        private void OnDestroy()
        {
            if (_stage != null && _stage.Field != null) _stage.Field.IsPointerOverUi = null;
        }

        private void Start()
        {
            if (!GameServices.IsReady)
            {
                Log.Error("LobbyEntry: GameServices is not ready (bootstrap did not run).");
                return;
            }

            // Kept for match testing even though the gacha now grants heroes (acquisition spec §18 Q6).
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

            UiRoot ui = _ui;
            IHeroCollection heroes = GameServices.Heroes;
            IGameDataProvider data = GameServices.Data;

            // Screens get push/back delegates + services by ctor (no GameServices inside controllers).
            void OpenHeroDetail(string heroId)
            {
                if (catalog.HeroDetail == null)
                {
                    Log.Error("LobbyEntry: HeroDetail UXML not assigned in UiScreenCatalog.");
                    return;
                }
                ui.Stack.Push(new HeroDetailScreen(catalog.HeroDetail, data, heroes, heroId, ui.HandleBack),
                    overlay: true);
            }

            void OpenCollection()
            {
                if (catalog.Collection == null)
                {
                    Log.Error("LobbyEntry: Collection UXML not assigned in UiScreenCatalog.");
                    return;
                }
                ui.Stack.Push(new CollectionScreen(catalog.Collection, catalog.CollectionCard, heroes, data,
                    OpenHeroDetail, ui.HandleBack));
            }

            IDeckPresets presets = GameServices.DeckPresets;
            FormationStage stage = _stage;
            if (stage != null && stage.Field != null)
            {
                stage.Field.IsPointerOverUi = ui.IsPointerOverUi; // spec §2.2 — field ignores presses over UI
            }

            void OpenDeckEdit()
            {
                if (stage == null)
                {
                    Log.Error("LobbyEntry: FormationStage (_stage) is not assigned — cannot open deck edit.");
                    return;
                }
                if (catalog.Formation == null)
                {
                    Log.Error("LobbyEntry: Formation UXML not assigned in UiScreenCatalog.");
                    return;
                }
                ui.Stack.Push(new FormationScreen(new FormationScreenArgs
                {
                    Mode = FormationMode.DeckEdit,
                    Tree = catalog.Formation,
                    LineupItemTree = catalog.LineupListItem,
                    TacticRowTree = catalog.TacticSlotRow,
                    Data = data,
                    Heroes = heroes,
                    Presets = presets,
                    Stage = stage,
                    Modal = ui.Modal,
                    RequestBack = ui.HandleBack,
                    Close = () => ui.Stack.Pop(),
                }));
            }

            IPlayerWallet wallet = GameServices.Wallet;
            IGachaService gacha = GameServices.Gacha;

            void OpenGacha()
            {
                // Both required: pulling without a result screen would spend tickets with no feedback.
                if (catalog.Gacha == null || catalog.AcquireResult == null)
                {
                    Log.Error("LobbyEntry: Gacha / AcquireResult UXML not assigned in UiScreenCatalog.");
                    return;
                }
                ui.Stack.Push(new GachaScreen(new GachaScreenArgs
                {
                    Tree = catalog.Gacha,
                    ResultTree = catalog.AcquireResult,
                    CardTree = catalog.CollectionCard,
                    Gacha = gacha,
                    Wallet = wallet,
                    Data = data,
                    Heroes = heroes,
                    PushOverlay = screen => ui.Stack.Push(screen, overlay: true),
                    PopTop = () => ui.Stack.Pop(),
                    RequestBack = ui.HandleBack,
                    OpenHero = OpenHeroDetail,
                }));
            }

            ui.Stack.Push(new LobbyScreen(catalog.Lobby, playerLabel, GameServices.SceneFlow,
                presets, heroes, data, wallet, OpenCollection, OpenDeckEdit, OpenGacha));
        }
    }
}
