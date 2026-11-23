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
                // Single choke point for every detail open (collection card, result-screen card, A4 breeding result):
                // viewing a hero clears ITS NEW badge and saves once if it changed (spec §10.12).
                try
                {
                    HeroBadgeActions.ClearNewOnView(heroes, heroId, () => GameServices.Save?.Save());
                }
                catch (System.Exception e)
                {
                    // A throwing Changed subscriber must not block opening the detail (save already ran in finally).
                    Log.Error($"LobbyEntry: clearing NEW for '{heroId}' threw: {e}");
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
                // NEW badges clear per hero on detail open (OpenHeroDetail) or via "NEW 모두 확인" (save callback).
                ui.Stack.Push(new CollectionScreen(catalog.Collection, catalog.CollectionCard, heroes, data,
                    OpenHeroDetail, ui.HandleBack, save: () => GameServices.Save?.Save()));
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
                    Toast = ui.Toast,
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
                    Toast = ui.Toast,
                }));
            }

            IRecruitService recruit = GameServices.Recruit;

            void OpenRecruit()
            {
                // All required: a claim without a result screen, no slot card template or no start popup would be a dead end.
                if (catalog.Recruit == null || catalog.RecruitSlotCard == null || catalog.RecruitResult == null
                    || catalog.RecruitStartPopup == null)
                {
                    Log.Error("LobbyEntry: Recruit / RecruitSlotCard / RecruitResult / RecruitStartPopup UXML not assigned in UiScreenCatalog.");
                    return;
                }
                ui.Stack.Push(new RecruitScreen(new RecruitScreenArgs
                {
                    Tree = catalog.Recruit,
                    SlotRowTree = catalog.RecruitSlotCard,
                    StartPopupTree = catalog.RecruitStartPopup,
                    ResultTree = catalog.RecruitResult,
                    Recruit = recruit,
                    Wallet = wallet,
                    Data = data,
                    Heroes = heroes,
                    PushOverlay = screen => ui.Stack.Push(screen, overlay: true),
                    PopTop = () => ui.Stack.Pop(),
                    RequestBack = ui.HandleBack,
                    OpenHero = OpenHeroDetail,
                    Toast = ui.Toast,
                }));
            }

            IBreedingSlots breeding = GameServices.Breeding;

            void OpenBreeding()
            {
                // All required: no slot card = invisible slots; no popup / pick-mode collection / card = cannot start;
                // no result screen = a claim would add the child with no feedback.
                if (catalog.Breeding == null || catalog.BreedingSlotCard == null || catalog.BreedingStartPopup == null
                    || catalog.BreedingResult == null || catalog.Collection == null || catalog.CollectionCard == null)
                {
                    Log.Error("LobbyEntry: Breeding / BreedingSlotCard / BreedingStartPopup / BreedingResult / Collection / " +
                              "CollectionCard UXML not assigned in UiScreenCatalog.");
                    return;
                }
                ui.Stack.Push(new BreedingScreen(new BreedingScreenArgs
                {
                    Tree = catalog.Breeding,
                    SlotCardTree = catalog.BreedingSlotCard,
                    StartPopupTree = catalog.BreedingStartPopup,
                    ResultTree = catalog.BreedingResult,
                    CardTree = catalog.CollectionCard,
                    CollectionTree = catalog.Collection,
                    Breeding = breeding,
                    Wallet = wallet,
                    Data = data,
                    Heroes = heroes,
                    PushOverlay = screen => ui.Stack.Push(screen, overlay: true),
                    PushScreen = screen => ui.Stack.Push(screen),
                    PopTop = () => ui.Stack.Pop(),
                    RequestBack = ui.HandleBack,
                    OpenHero = OpenHeroDetail,
                    Toast = ui.Toast,
                }));
            }

            ui.Stack.Push(new LobbyScreen(catalog.Lobby, playerLabel, GameServices.SceneFlow,
                presets, heroes, data, wallet, OpenCollection, OpenDeckEdit, OpenGacha, OpenRecruit, OpenBreeding, GameServices.Season,
                GameServices.Clock));
        }
    }
}
