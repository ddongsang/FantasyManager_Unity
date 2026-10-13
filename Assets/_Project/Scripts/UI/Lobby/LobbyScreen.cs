using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>
    /// Lobby screen (meta-ui spec §5.3, style-guide §7). Dependencies are
    /// ctor-injected by LobbyUiRoot (no GameServices access in here → unit
    /// testable). Bindings: ctor &lt;-&gt; Dispose via the base helpers.
    /// </summary>
    public sealed class LobbyScreen : ScreenController
    {
        private const string EmptyHeroText = "영웅 없음";
        private const string ClassClassPrefix = "cls-";
        private const string EssenceFallbackKey = "General";

        private readonly SceneFlow _sceneFlow;
        private readonly IDeckPresets _deckPresets;
        private readonly IHeroCollection _heroes;
        private readonly IGameDataProvider _data;
        private readonly CurrencyBar _currencyBar;
        private readonly Action _openCollection;
        private readonly Action _openDeckEdit;
        private readonly Action _openGacha;
        private readonly Action _openRecruit;
        private readonly Action _openBreeding;

        private readonly VisualElement _heroBox;
        private readonly Label _heroName;
        private readonly Label _heroClass;
        private readonly Label _collectionBadge;   // count pill on the 컬렉션 button (hero NEW badges, spec §10.12)
        private string _appliedClassClass; // currently toggled .cls-* class (USS holds the colors)

        public LobbyScreen(VisualTreeAsset tree, string playerLabel, SceneFlow sceneFlow,
            IDeckPresets deckPresets, IHeroCollection heroes, IGameDataProvider data, IPlayerWallet wallet,
            Action openCollection, Action openDeckEdit, Action openGacha, Action openRecruit, Action openBreeding)
            : base(tree)
        {
            _openBreeding = openBreeding;
            _openCollection = openCollection;
            _openDeckEdit = openDeckEdit;
            _openGacha = openGacha;
            _openRecruit = openRecruit;
            _sceneFlow = sceneFlow;
            _deckPresets = deckPresets;
            _heroes = heroes;
            _data = data;

            Label playerText = Require<Label>("player-label");
            if (playerText != null) playerText.text = playerLabel;

            _heroBox = Require<VisualElement>("hero-box");
            _heroName = Require<Label>("hero-name");
            _heroClass = Require<Label>("hero-class");
            _collectionBadge = Require<Label>("collection-badge");

            // Currency chips (acquisition spec §10.1): Gold / Gem / Ticket / Essence(Breeding_Essence_Type).
            VisualElement currencyContainer = Require<VisualElement>("currency-bar");
            if (currencyContainer != null && wallet != null)
            {
                string essenceKey = data != null ? data.GetConstant("Breeding_Essence_Type", EssenceFallbackKey) : EssenceFallbackKey;
                if (string.IsNullOrEmpty(essenceKey)) essenceKey = EssenceFallbackKey;

                _currencyBar = new CurrencyBar(currencyContainer, wallet, data, new[]
                {
                    CurrencyId.Gold, CurrencyId.Gem, CurrencyId.Ticket, CurrencyId.Essence(essenceKey),
                });
            }

            RegisterClick(Require<Button>("btn-deck"), OnDeckClicked);
            RegisterClick(Require<Button>("btn-collection"), OnCollectionClicked);
            RegisterClick(Require<Button>("btn-match"), OnMatchClicked);
            RegisterClick(Require<Button>("btn-gacha"), OnGachaClicked); // acquisition A2
            RegisterClick(Require<Button>("btn-recruit"), OnRecruitClicked); // acquisition A3
            RegisterClick(Require<Button>("btn-breeding"), OnBreedingClicked); // acquisition A4

            if (_heroes != null)
            {
                Subscribe(() => _heroes.Changed += OnHeroesChanged, () => _heroes.Changed -= OnHeroesChanged);
            }

            RefreshCollectionBadge();
        }

        protected override void OnDispose() => _currencyBar?.Dispose();

        public override void OnShow() => OnHeroesChanged();

        private void OnHeroesChanged()
        {
            RefreshHero();
            RefreshCollectionBadge();
        }

        // Pill with the number of heroes carrying the NEW badge; hidden at 0.
        private void RefreshCollectionBadge()
        {
            if (_collectionBadge == null) return;

            int count = _heroes != null ? _heroes.CountWithBadge(HeroBadge.New) : 0;
            _collectionBadge.text = count.ToString();
            _collectionBadge.style.display = count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // Representative hero = first of the deterministic GetAll order (spec §3.4).
        private void RefreshHero()
        {
            if (_heroBox == null || _heroName == null) return;

            ClearClassClass();

            HeroInfo hero = null;
            if (_heroes != null)
            {
                IReadOnlyList<HeroInfo> all = _heroes.GetAll();
                if (all.Count > 0) hero = all[0];
            }

            if (hero == null)
            {
                _heroName.text = EmptyHeroText;
                if (_heroClass != null) _heroClass.text = string.Empty;
                _heroBox.AddToClassList("hero-box--empty");
                return;
            }

            CharacterData character = _data?.GetById<CharacterData>(hero.Genetic.CharacterId);
            string displayName = !string.IsNullOrEmpty(hero.DisplayName) ? hero.DisplayName : character?.DisplayName;
            _heroName.text = string.IsNullOrEmpty(displayName) ? hero.HeroId : displayName;

            string classId = character?.ClassId;
            if (_heroClass != null)
            {
                HeroClassData classData = string.IsNullOrEmpty(classId) ? null : _data.GetByKey<HeroClassData>(classId);
                _heroClass.text = classData != null && !string.IsNullOrEmpty(classData.DisplayName)
                    ? classData.DisplayName
                    : classId ?? string.Empty;
            }

            _heroBox.RemoveFromClassList("hero-box--empty");
            if (!string.IsNullOrEmpty(classId))
            {
                _appliedClassClass = ClassClassPrefix + classId.ToLowerInvariant();
                _heroBox.AddToClassList(_appliedClassClass);
            }
        }

        private void ClearClassClass()
        {
            if (_appliedClassClass == null) return;
            _heroBox.RemoveFromClassList(_appliedClassClass);
            _appliedClassClass = null;
        }

        private void OnDeckClicked()
        {
            // FormationScreen(DeckEdit) on the lobby stage — no scene load (spec §5.3).
            if (_openDeckEdit == null)
            {
                Log.Error("LobbyScreen: openDeckEdit delegate missing — cannot open deck edit.");
                return;
            }
            _openDeckEdit();
        }

        private void OnCollectionClicked()
        {
            if (_openCollection == null)
            {
                Log.Error("LobbyScreen: openCollection delegate missing — cannot open collection.");
                return;
            }
            _openCollection();
        }

        private void OnGachaClicked()
        {
            if (_openGacha == null)
            {
                Log.Error("LobbyScreen: openGacha delegate missing — cannot open gacha.");
                return;
            }
            _openGacha();
        }

        private void OnRecruitClicked()
        {
            if (_openRecruit == null)
            {
                Log.Error("LobbyScreen: openRecruit delegate missing — cannot open recruit.");
                return;
            }
            _openRecruit();
        }

        private void OnBreedingClicked()
        {
            if (_openBreeding == null)
            {
                Log.Error("LobbyScreen: openBreeding delegate missing — cannot open breeding.");
                return;
            }
            _openBreeding();
        }

        private void OnMatchClicked()
        {
            if (_sceneFlow == null || _deckPresets == null)
            {
                Log.Error("LobbyScreen: SceneFlow/IDeckPresets missing — cannot start match.");
                return;
            }

            // Seed source is non-deterministic by design in v1 (v2 = server-issued, spec §5.3).
            _sceneFlow.LoadMatch(new MatchRequest
            {
                PresetIndex = _deckPresets.LastUsedIndex,
                MatchSeed = Environment.TickCount,
            });
        }
    }
}
