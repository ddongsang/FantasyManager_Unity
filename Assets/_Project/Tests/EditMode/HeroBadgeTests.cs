using System;
using System.Collections.Generic;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using FantasyManager.Meta;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// acquisition spec §10.12 / §16 — hero badges: NEW granted by the three acquisition commits (gacha pull,
    /// recruit claim, recruit skip) but not by the debug starter grant; ClearBadge clears one bit only and
    /// stays silent when nothing changes; CountWithBadge; save round trip; old saves default to 0; the
    /// collection card pill, the per-hero ClearBadge and the HeroBadgeActions decision helpers (A3.2).
    /// </summary>
    public class HeroBadgeTests
    {
        private const int ExtraBit = 2; // test-only second badge bit — proves ClearBadge(New) leaves other bits alone
        private static readonly DateTime T0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private readonly List<string> _paths = new();

        [TearDown]
        public void TearDown()
        {
            foreach (string path in _paths)
            {
                if (File.Exists(path)) File.Delete(path);
            }
            _paths.Clear();
        }

        // ── Fixtures ─────────────────────────────────────────────────────

        private string _lastPath;   // file of the most recent NewSave (SaveService exposes no path)

        private SaveService NewSave(string tag = "badge")
        {
            string path = MetaUiTestSupport.TempSavePath(tag);
            _paths.Add(path);
            _lastPath = path;
            var save = new SaveService(path);
            save.Load();
            save.Data.UserId = "user-1";
            save.Data.Wallet.Initialized = true;
            save.Data.Wallet.Gold = 100000;
            save.Data.Wallet.Gem = 1000;
            save.Data.Wallet.Ticket = 100;
            return save;
        }

        private static CharacterData Char(int id) => new CharacterData
        {
            Id = id, DisplayName = "C" + id, ClassId = "Warrior", Grade = "R",
            InitialPersonalityId = 1, InitialBasicSkillId = 1, InitialLeaderTraitId = 1,
        };

        private static HeroInfo HeroWith(string id, int badges)
        {
            HeroInfo hero = MetaUiTestSupport.MakeHero(id, 1, acquiredAtTicks: 1000);
            hero.Badges = badges;
            return hero;
        }

        // ── Grant ────────────────────────────────────────────────────────

        [Test]
        public void GachaPull_GrantsNew_ToThePulledHero()
        {
            var data = new FakeGameData();
            data.Add(Char(10));
            data.Add(new GachaBannerData { Id = 1, BannerId = 1, DisplayName = "T", RateUpCharacterId = 0 });
            data.Add(new GachaBannerCharData { Id = 1, BannerId = 1, CharacterId = 10, Probability = 100f });
            SaveService save = NewSave("badge_gacha");
            var heroes = new HeroCollection(save);
            var gacha = new GachaService(data, save, new PlayerWallet(data, save), heroes, () => 7,
                new AcquisitionTuning(), validateData: false);

            GachaPullOutcome outcome = gacha.Pull(1, 1);

            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.AreEqual(1, heroes.Count);
            Assert.AreEqual(1, heroes.CountWithBadge(HeroBadge.New));
            foreach (HeroInfo hero in heroes.GetAll()) Assert.IsTrue(hero.HasBadge(HeroBadge.New));
        }

        private (RecruitService recruit, HeroCollection heroes, FakeClock clock, SaveService save) RecruitFixture()
        {
            var data = new FakeGameData();
            data.Add(Char(1));
            data.Add(new RecruitTagData { Id = 1, TagToken = "Class_Warrior", DisplayName = "w", Category = "Class" });
            data.Add(new RecruitPoolData { Id = 1, CharacterId = 1, Weight = 10, Tags = new[] { "Class_Warrior" } });
            data.Add(new RecruitTimeData { Id = 1, Grade = "R", DurationSeconds = 7200, Weight = 1 });
            SaveService save = NewSave("badge_recruit");
            var heroes = new HeroCollection(save);
            var clock = new FakeClock(T0);
            var recruit = new RecruitService(data, save, new PlayerWallet(data, save), heroes, clock, () => 5,
                new AcquisitionTuning(), false);
            return (recruit, heroes, clock, save);
        }

        [Test]
        public void RecruitClaim_GrantsNew()
        {
            var f = RecruitFixture();
            Assert.IsTrue(f.recruit.Start(0, null).Success);
            f.clock.Advance(TimeSpan.FromHours(2));

            AcquireOutcome outcome = f.recruit.Claim(0);

            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.IsTrue(f.heroes.Get(outcome.Hero.HeroId).HasBadge(HeroBadge.New));
            Assert.AreEqual(1, f.heroes.CountWithBadge(HeroBadge.New));
        }

        [Test]
        public void RecruitSkipAndClaim_GrantsNew()
        {
            var f = RecruitFixture();
            Assert.IsTrue(f.recruit.Start(0, null).Success);

            AcquireOutcome outcome = f.recruit.SkipAndClaim(0); // still running: pays gems

            Assert.IsTrue(outcome.Success, outcome.Reason.ToString());
            Assert.IsTrue(f.heroes.Get(outcome.Hero.HeroId).HasBadge(HeroBadge.New));
        }

        [Test]
        public void DebugStarterTeam_DoesNotGrantNew()
        {
            var data = new FakeGameData();
            data.Add(Char(1), Char(2));
            SaveService save = NewSave("badge_starter");
            var heroes = new HeroCollection(save);

            DebugStarterTeam.Grant(data, heroes, save, count: 2);

            Assert.AreEqual(2, heroes.Count);
            Assert.AreEqual(0, heroes.CountWithBadge(HeroBadge.New));
        }

        // ── ClearBadge / CountWithBadge ──────────────────────────────────

        [Test]
        public void ClearBadge_ClearsOnlyThatBit_KeepsOthers_MirrorsAndFiresChangedOnce_WithoutWritingTheFile()
        {
            SaveService save = NewSave("badge_clear");
            var heroes = new HeroCollection(save);
            heroes.Add(HeroWith("a", (int)HeroBadge.New | ExtraBit));
            heroes.Add(HeroWith("b", (int)HeroBadge.New));
            heroes.Add(HeroWith("c", ExtraBit));
            int changed = 0;
            heroes.Changed += () => changed++;
            List<HeroInfo> mirrorBefore = save.Data.Heroes;

            heroes.ClearBadge(HeroBadge.New);

            Assert.AreEqual(1, changed, "one Changed for the whole batch");
            Assert.AreEqual(ExtraBit, heroes.Get("a").Badges, "other bits survive");
            Assert.AreEqual(0, heroes.Get("b").Badges);
            Assert.AreEqual(ExtraBit, heroes.Get("c").Badges);
            Assert.AreEqual(0, heroes.CountWithBadge(HeroBadge.New));
            Assert.AreEqual(2, heroes.CountWithBadge((HeroBadge)ExtraBit));
            Assert.AreNotSame(mirrorBefore, save.Data.Heroes, "SaveData.Heroes re-mirrored");
            Assert.AreEqual(3, save.Data.Heroes.Count);
            Assert.IsFalse(File.Exists(_lastPath), "ClearBadge never writes the file — the caller saves");
        }

        [Test]
        public void ClearBadge_WithNothingToClear_NoChangedAndNoMirrorChange()
        {
            SaveService save = NewSave("badge_noop");
            var heroes = new HeroCollection(save);
            heroes.Add(HeroWith("a", ExtraBit));
            heroes.Add(HeroWith("b", 0));
            int changed = 0;
            heroes.Changed += () => changed++;
            List<HeroInfo> mirrorBefore = save.Data.Heroes;

            heroes.ClearBadge(HeroBadge.New);
            heroes.ClearBadge(HeroBadge.None);

            Assert.AreEqual(0, changed);
            Assert.AreSame(mirrorBefore, save.Data.Heroes);
            Assert.AreEqual(ExtraBit, heroes.Get("a").Badges);
        }

        [Test]
        public void CountWithBadge_CountsHeroesThatHaveTheBit()
        {
            SaveService save = NewSave("badge_count");
            var heroes = new HeroCollection(save);
            Assert.AreEqual(0, heroes.CountWithBadge(HeroBadge.New));

            heroes.Add(HeroWith("a", (int)HeroBadge.New));
            heroes.Add(HeroWith("b", (int)HeroBadge.New | ExtraBit));
            heroes.Add(HeroWith("c", 0));

            Assert.AreEqual(2, heroes.CountWithBadge(HeroBadge.New));
            Assert.AreEqual(0, heroes.CountWithBadge(HeroBadge.None));
        }

        // ── Persistence ──────────────────────────────────────────────────

        [Test]
        public void SaveRoundTrip_KeepsBadges()
        {
            SaveService save = NewSave("badge_roundtrip");
            var heroes = new HeroCollection(save);
            heroes.Add(HeroWith("a", (int)HeroBadge.New | ExtraBit));
            heroes.Add(HeroWith("b", 0));
            save.Save();

            var reloaded = new SaveService(_lastPath);
            reloaded.Load();
            var loaded = new HeroCollection(reloaded);
            loaded.Load();

            Assert.AreEqual((int)HeroBadge.New | ExtraBit, loaded.Get("a").Badges);
            Assert.AreEqual(0, loaded.Get("b").Badges);
            Assert.AreEqual(1, loaded.CountWithBadge(HeroBadge.New));
        }

        [Test]
        public void OldSaveJson_WithoutBadgesField_DefaultsToZero()
        {
            HeroInfo old = JsonUtility.FromJson<HeroInfo>("{\"HeroId\":\"legacy\",\"Level\":3}");

            Assert.AreEqual(0, old.Badges);
            Assert.IsFalse(old.HasBadge(HeroBadge.New));

            HeroInfo fresh = JsonUtility.FromJson<HeroInfo>("{\"HeroId\":\"x\",\"Badges\":1}");
            Assert.IsTrue(fresh.HasBadge(HeroBadge.New));
        }

        // ── UI ───────────────────────────────────────────────────────────

        private static VisualElement HandBuiltCard()
        {
            var card = new VisualElement();
            card.AddToClassList(CollectionCardBinder.CardClassName);
            card.Add(new VisualElement { name = "card-band" });
            card.Add(new Label { name = "card-grade" });
            card.Add(new Label { name = "card-name" });
            card.Add(new Label { name = "card-gen" });
            card.Add(new Label { name = "card-level" });
            return card;
        }

        private static int BadgeCount(VisualElement card) => card.Query<Label>(CollectionCardBinder.HeroNewBadgeName).ToList().Count;

        [Test]
        public void CardBinder_ShowsNewPillOnlyWhenAskedAndBadged_AndNeverDuplicatesItOnRecycle()
        {
            VisualElement card = HandBuiltCard();
            HeroInfo badged = HeroWith("a", (int)HeroBadge.New);
            HeroInfo plain = HeroWith("b", 0);

            CollectionCardBinder.Bind(card, badged, null); // result grids: default = no hero badges
            Assert.AreEqual(0, BadgeCount(card));

            CollectionCardBinder.Bind(card, badged, null, showHeroBadges: true);
            Assert.AreEqual(1, BadgeCount(card));
            Assert.AreEqual(DisplayStyle.Flex, card.Q(CollectionCardBinder.HeroNewBadgeName).style.display.value);
            Assert.IsTrue(card.Q(CollectionCardBinder.HeroNewBadgeName).ClassListContains(AcquireResultScreen.NewBadgeClass));

            CollectionCardBinder.Bind(card, plain, null, showHeroBadges: true); // recycled row, hero without the badge
            Assert.AreEqual(1, BadgeCount(card), "recycling reuses the one element");
            Assert.AreEqual(DisplayStyle.None, card.Q(CollectionCardBinder.HeroNewBadgeName).style.display.value);

            CollectionCardBinder.Bind(card, badged, null, showHeroBadges: true);
            Assert.AreEqual(1, BadgeCount(card));
            Assert.AreEqual(DisplayStyle.Flex, card.Q(CollectionCardBinder.HeroNewBadgeName).style.display.value);
        }

        // CollectionScreen / LobbyEntry need panels and assets (not constructible in EditMode), so the clear
        // decisions live in the static HeroBadgeActions helper that is tested directly.
        [Test]
        public void ClearAllNew_ClearsAndSavesOnce_OnlyWhenSomethingWasNew()
        {
            SaveService save = NewSave("badge_all");
            var heroes = new HeroCollection(save);
            heroes.Add(HeroWith("a", (int)HeroBadge.New));
            heroes.Add(HeroWith("b", (int)HeroBadge.New | ExtraBit));
            int saves = 0;

            Assert.IsTrue(HeroBadgeActions.ClearAllNew(heroes, () => saves++));
            Assert.AreEqual(1, saves);
            Assert.AreEqual(0, heroes.CountWithBadge(HeroBadge.New));
            Assert.AreEqual(ExtraBit, heroes.Get("b").Badges);

            Assert.IsFalse(HeroBadgeActions.ClearAllNew(heroes, () => saves++), "nothing NEW left: no clear, no save");
            Assert.AreEqual(1, saves);
            Assert.IsFalse(HeroBadgeActions.ClearAllNew(null, () => saves++));
            Assert.AreEqual(1, saves);
        }

        [Test]
        public void ClearAllNew_StillSaves_WhenAChangedSubscriberThrows()
        {
            SaveService save = NewSave("badge_all_throw");
            var heroes = new HeroCollection(save);
            heroes.Add(HeroWith("a", (int)HeroBadge.New));
            heroes.Changed += () => throw new InvalidOperationException("subscriber boom");
            int saves = 0;

            Assert.Throws<InvalidOperationException>(() => HeroBadgeActions.ClearAllNew(heroes, () => saves++));

            Assert.AreEqual(1, saves, "the cleared badge must still be saved");
            Assert.AreEqual(0, heroes.CountWithBadge(HeroBadge.New));
        }

        // ── ClearBadge(heroId, badge) — A3.2 ─────────────────────────────

        [Test]
        public void ClearBadgeById_ClearsOnlyThatHeroAndThatBit_MirrorsAndFiresChangedOnce_WithoutWritingTheFile()
        {
            SaveService save = NewSave("badge_one");
            var heroes = new HeroCollection(save);
            heroes.Add(HeroWith("a", (int)HeroBadge.New | ExtraBit));
            heroes.Add(HeroWith("b", (int)HeroBadge.New));
            int changed = 0;
            heroes.Changed += () => changed++;
            List<HeroInfo> mirrorBefore = save.Data.Heroes;

            bool result = heroes.ClearBadge("a", HeroBadge.New);

            Assert.IsTrue(result);
            Assert.AreEqual(1, changed);
            Assert.AreEqual(ExtraBit, heroes.Get("a").Badges, "other bits survive");
            Assert.AreEqual((int)HeroBadge.New, heroes.Get("b").Badges, "other heroes untouched");
            Assert.AreEqual(1, heroes.CountWithBadge(HeroBadge.New));
            Assert.AreNotSame(mirrorBefore, save.Data.Heroes, "SaveData.Heroes re-mirrored");
            Assert.IsFalse(File.Exists(_lastPath), "ClearBadge never writes the file — the caller saves");
        }

        [Test]
        public void ClearBadgeById_AlreadyClearOrUnknownOrNone_ReturnsFalse_NoChanged()
        {
            SaveService save = NewSave("badge_one_noop");
            var heroes = new HeroCollection(save);
            heroes.Add(HeroWith("a", ExtraBit));
            heroes.Add(HeroWith("b", (int)HeroBadge.New));
            int changed = 0;
            heroes.Changed += () => changed++;
            List<HeroInfo> mirrorBefore = save.Data.Heroes;

            Assert.IsFalse(heroes.ClearBadge("a", HeroBadge.New), "bit already clear");
            Assert.IsFalse(heroes.ClearBadge("zzz", HeroBadge.New), "unknown id");
            Assert.IsFalse(heroes.ClearBadge("", HeroBadge.New));
            Assert.IsFalse(heroes.ClearBadge(null, HeroBadge.New));
            Assert.IsFalse(heroes.ClearBadge("b", HeroBadge.None));

            Assert.AreEqual(0, changed);
            Assert.AreSame(mirrorBefore, save.Data.Heroes);
            Assert.AreEqual((int)HeroBadge.New, heroes.Get("b").Badges);
        }

        // ── HeroBadgeActions.ClearNewOnView ──────────────────────────────

        [Test]
        public void ClearNewOnView_ClearsThatHeroOnly_AndSavesOnce()
        {
            SaveService save = NewSave("badge_view");
            var heroes = new HeroCollection(save);
            heroes.Add(HeroWith("a", (int)HeroBadge.New | ExtraBit));
            heroes.Add(HeroWith("b", (int)HeroBadge.New));
            int saves = 0;

            Assert.IsTrue(HeroBadgeActions.ClearNewOnView(heroes, "a", () => saves++));

            Assert.AreEqual(1, saves);
            Assert.AreEqual(ExtraBit, heroes.Get("a").Badges);
            Assert.AreEqual((int)HeroBadge.New, heroes.Get("b").Badges, "viewing a does not clear b");
        }

        [Test]
        public void ClearNewOnView_NothingToClear_DoesNotSave()
        {
            SaveService save = NewSave("badge_view_noop");
            var heroes = new HeroCollection(save);
            heroes.Add(HeroWith("a", ExtraBit));
            int saves = 0;

            Assert.IsFalse(HeroBadgeActions.ClearNewOnView(heroes, "a", () => saves++), "no NEW bit");
            Assert.IsFalse(HeroBadgeActions.ClearNewOnView(heroes, "missing", () => saves++), "unknown hero");
            Assert.IsFalse(HeroBadgeActions.ClearNewOnView(heroes, null, () => saves++));
            Assert.IsFalse(HeroBadgeActions.ClearNewOnView(null, "a", () => saves++));
            Assert.AreEqual(0, saves);

            heroes.Get("a").Badges = (int)HeroBadge.New;
            Assert.IsTrue(HeroBadgeActions.ClearNewOnView(heroes, "a", null), "a null save callback is tolerated");
            Assert.IsFalse(HeroBadgeActions.ClearNewOnView(heroes, "a", () => saves++), "second view: already cleared");
            Assert.AreEqual(0, saves);
        }

        [Test]
        public void ClearNewOnView_StillSaves_WhenAChangedSubscriberThrows()
        {
            SaveService save = NewSave("badge_view_throw");
            var heroes = new HeroCollection(save);
            heroes.Add(HeroWith("a", (int)HeroBadge.New));
            heroes.Changed += () => throw new InvalidOperationException("subscriber boom");
            int saves = 0;

            Assert.Throws<InvalidOperationException>(() => HeroBadgeActions.ClearNewOnView(heroes, "a", () => saves++));

            Assert.AreEqual(1, saves, "the cleared badge must still be saved");
            Assert.AreEqual(0, heroes.Get("a").Badges);
        }
    }
}
