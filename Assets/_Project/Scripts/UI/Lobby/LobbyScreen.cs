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
        private readonly ISeason _season;
        private readonly Label _rankLabel;         // RP · season · days left (rewards-season spec §8)
        private IVisualElementScheduledItem _dayTick;    // ≥ 1 day: one-shot for the next day drop (replaced, never re-armed)
        private IVisualElementScheduledItem _secondTick; // < 1 day: single repeating 1s item (created once, reused)
        private Action _refreshRank;                    // cached RefreshRankLabel delegate
        private bool _rankDisposed;
        private readonly OffsetClock _offsetClock;              // debug clock jumps → immediate re-evaluation
        private readonly Label _collectionBadge;   // count pill on the 컬렉션 button (hero NEW badges, spec §10.12)
        private string _appliedClassClass; // currently toggled .cls-* class (USS holds the colors)

        public LobbyScreen(VisualTreeAsset tree, string playerLabel, SceneFlow sceneFlow,
            IDeckPresets deckPresets, IHeroCollection heroes, IGameDataProvider data, IPlayerWallet wallet,
            Action openCollection, Action openDeckEdit, Action openGacha, Action openRecruit, Action openBreeding,
            ISeason season = null, IClock clock = null)
            : base(tree)
        {
            _season = season;
            _offsetClock = clock as OffsetClock; // only the debug offset clock can jump; the real clock is scheduled for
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

            _rankLabel = Require<Label>("rank-label");
            if (_season != null)
            {
                // ctor <-> Dispose pair via the base helper (-= then +=).
                Subscribe(() => _season.RankPointChanged += OnRankPointChanged, () => _season.RankPointChanged -= OnRankPointChanged);
            }
            if (_offsetClock != null)
            {
                Subscribe(() => _offsetClock.OffsetChanged += RefreshRankLabel, () => _offsetClock.OffsetChanged -= RefreshRankLabel);
            }
            // Days left change with time and no event fires — RefreshRankLabel schedules a fresh one-shot item for
            // the exact moment the text next changes (once a day; every second only under one day).
            _refreshRank = RefreshRankLabel; // cached delegate: no per-reschedule delegate allocation
            RefreshRankLabel();

            RefreshCollectionBadge();
        }

        protected override void OnDispose()
        {
            _rankDisposed = true;
            StopDayTick();
            _secondTick?.Pause();
            _secondTick = null;
            _currencyBar?.Dispose();
        }

        public override void OnShow()
        {
            OnHeroesChanged();
            RefreshRankLabel(); // time passes while the lobby is covered (days left)
        }

        private void OnRankPointChanged(int _) => RefreshRankLabel();

        // No season service (tests / bootstrap failure) → chip hidden rather than showing a wrong value.
        private void RefreshRankLabel()
        {
            if (_rankLabel == null) return;
            if (_season == null)
            {
                _rankLabel.style.display = DisplayStyle.None;
                return;
            }
            _rankLabel.style.display = DisplayStyle.Flex;
            TimeSpan remaining = _season.Remaining;
            bool expired = _season.IsExpired;
            string text = RankLabelText.Format(_season.RankPoint, _season.SeasonId, remaining, expired);
            if (_rankLabel.text != text) _rankLabel.text = text;

            ScheduleRankRefresh(remaining, expired);
        }

        // Two modes (rewards-season spec §8):
        //  ≥ 1 day — a one-shot item for the moment ceil(days) drops (created at most once a day).
        //  < 1 day — ONE repeating 1s item, created once and reused (no per-second allocation).
        // Never re-arm a one-shot item from inside its own callback: the UITK scheduler unschedules a
        // non-repeating item right after invoking it, cancelling the re-arm (bug 2026-10-15 — the countdown
        // ticked once, then stopped). So the one-shot is replaced, never re-armed.
        private void ScheduleRankRefresh(TimeSpan remaining, bool expired)
        {
            if (_rankDisposed || _refreshRank == null) return;

            TimeSpan? next = RankLabelText.NextChangeIn(remaining, expired);
            if (next == null) // expired: the text never changes again
            {
                StopDayTick();
                _secondTick?.Pause();
                return;
            }

            long delayMs = (long)Math.Ceiling(next.Value.TotalMilliseconds) + 20; // +20ms: land past the boundary
            if (remaining < TimeSpan.FromDays(1))
            {
                StopDayTick();
                if (_secondTick == null)
                    _secondTick = _rankLabel.schedule.Execute(_refreshRank).StartingIn(delayMs).Every(1000);
                else if (!_secondTick.isActive)
                    _secondTick.Resume();
                return; // already ticking: leave it alone (also when called from its own callback)
            }

            _secondTick?.Pause(); // a debug jump can only move forward, but stay correct either way
            StopDayTick();
            _dayTick = _rankLabel.schedule.Execute(_refreshRank).StartingIn(delayMs);
        }

        private void StopDayTick()
        {
            _dayTick?.Pause();
            _dayTick = null;
        }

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
