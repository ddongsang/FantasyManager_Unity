using System.Collections.Generic;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Meta;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>deck-leader §5.2 DeckLeaderRules.Resolve + §5.3 DeckPresetService.Save leader cleanup.</summary>
    public class DeckLeaderRulesTests
    {
        private string _path;

        [SetUp]
        public void SetUp() => _path = MetaUiTestSupport.TempSavePath("deck_leader");

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(_path)) File.Delete(_path);
        }

        private static List<LineupEntryData> Lineup(params string[] ids)
        {
            var list = new List<LineupEntryData>();
            foreach (string id in ids) list.Add(new LineupEntryData { HeroId = id });
            return list;
        }

        [Test]
        public void Resolve_EmptyId_FirstHero()
        {
            Assert.AreEqual("a", DeckLeaderRules.Resolve(new[] { "a", "b" }, ""));
            Assert.AreEqual("a", DeckLeaderRules.Resolve(new[] { "a", "b" }, null));
        }

        [Test]
        public void Resolve_IdInLineup_ThatHero()
        {
            Assert.AreEqual("b", DeckLeaderRules.Resolve(new[] { "a", "b", "c" }, "b"));
        }

        [Test]
        public void Resolve_IdNotInLineup_FirstHero()
        {
            Assert.AreEqual("a", DeckLeaderRules.Resolve(new[] { "a", "b" }, "zzz"));
        }

        [Test]
        public void Resolve_EmptyOrNullLineup_Null()
        {
            Assert.IsNull(DeckLeaderRules.Resolve(new string[0], "a"));
            Assert.IsNull(DeckLeaderRules.Resolve(null, "a"));
        }

        [Test]
        public void Resolve_SkipsNullAndEmptyIds()
        {
            Assert.AreEqual("b", DeckLeaderRules.Resolve(new[] { null, "", "b" }, ""));
            Assert.IsNull(DeckLeaderRules.Resolve(new[] { null, "" }, "a"));
        }

        [Test]
        public void DeckPresetData_LeaderHeroId_DefaultsToEmpty_AndDeepCopyKeepsIt()
        {
            var p = new DeckPresetData();
            Assert.AreEqual(string.Empty, p.LeaderHeroId);

            p.LeaderHeroId = "x";
            Assert.AreEqual("x", p.DeepCopy().LeaderHeroId);
        }

        [Test]
        public void Save_RewritesLeaderToResolvedValue()
        {
            var save = new SaveService(_path);
            save.Load();
            var service = new DeckPresetService(new FakeGameData(), save);

            // Leader not in lineup → first hero.
            var stale = new DeckPresetData { Heroes = Lineup("a", "b"), LeaderHeroId = "gone" };
            service.Save(0, stale);
            Assert.AreEqual("a", service.Get(0).LeaderHeroId);

            // Valid leader kept.
            var valid = new DeckPresetData { Heroes = Lineup("a", "b"), LeaderHeroId = "b" };
            service.Save(1, valid);
            Assert.AreEqual("b", service.Get(1).LeaderHeroId);

            // Empty id → first hero.
            var empty = new DeckPresetData { Heroes = Lineup("c", "d") };
            service.Save(2, empty);
            Assert.AreEqual("c", service.Get(2).LeaderHeroId);
        }

        [Test]
        public void Save_EmptyLineup_LeaderEmpty()
        {
            var save = new SaveService(_path);
            save.Load();
            var service = new DeckPresetService(new FakeGameData(), save);

            service.Save(0, new DeckPresetData { LeaderHeroId = "x" });

            Assert.AreEqual(string.Empty, service.Get(0).LeaderHeroId);
        }

        [Test]
        public void Save_DoesNotMutateCallersDraft()
        {
            var save = new SaveService(_path);
            save.Load();
            var service = new DeckPresetService(new FakeGameData(), save);
            var draft = new DeckPresetData { Heroes = Lineup("a"), LeaderHeroId = "gone" };

            service.Save(0, draft);

            Assert.AreEqual("gone", draft.LeaderHeroId, "Save works on a copy; the draft keeps its value");
        }
    }
}
