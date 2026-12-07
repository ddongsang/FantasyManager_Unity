using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.Match;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui S5 — Match-side formation pieces: pawn ownership (ally-only respawn keeps
    /// the enemy preview), enemy preview slots = assembled enemy ids, the Formation
    /// state transition, and the Setup draft source.
    /// </summary>
    public class MatchFormationTests
    {
        [Test]
        public void PawnRoster_AllyIdsExcludeEnemyPreview()
        {
            var roster = new PawnRoster();
            roster.Set("w1", PawnRoster.AllyTeam);
            roster.Set("a1", PawnRoster.AllyTeam);
            roster.Set("E4_0", PawnRoster.EnemyTeam);

            var allies = new List<string>();
            roster.IdsOfTeam(PawnRoster.AllyTeam, allies);
            CollectionAssert.AreEquivalent(new[] { "w1", "a1" }, allies);

            // Ally-only despawn (tab reload) = remove exactly those ids → the enemy preview remains.
            foreach (string id in allies) roster.Remove(id);
            Assert.AreEqual(1, roster.Count);
            Assert.IsTrue(roster.TryGetTeam("E4_0", out int team));
            Assert.AreEqual(PawnRoster.EnemyTeam, team);

            roster.Clear();
            Assert.AreEqual(0, roster.Count);
        }

        [Test]
        public void EnemyPreviewSlots_MatchAssembledEnemyIds_SkipMissingHeroes()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            EnemyDeckData preset = EnemyDeckTestSupport.Deck(data, 4, "ForcedMarch", "FocusFire", 0,
                (1, 500f, 0f, "", "", ""),
                (0, 0f, 0f, "", "", ""),
                (2, 600f, 200f, "", "", ""));
            // A lineup row whose hero is not in the snapshot is skipped like the assembly does (§10.2).
            preset.Deck.Heroes.Insert(1, new LineupEntryData { HeroId = "E4_ghost", PosX = -700f, PosY = 0f });
            var slots = new List<EnemyPreviewSlot>();
            PlayerZone zone = PlayerZone.FromData(data);
            EnemyPreviewSlot.Collect(preset, slots, null, zone);

            Assert.AreEqual(2, slots.Count);
            Assert.AreEqual("E4_0", slots[0].Id);
            Assert.AreEqual("E4_2", slots[1].Id);
            Assert.AreEqual(600f, slots[1].PosX, "stored −600 flipped back");
            Assert.AreEqual(2, slots[1].CharacterId);

            // Same ids as the real assembly (preview = actual, spec §8.7).
            data.Add(preset);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("E4_ghost"));
            MatchSetup setup = MatchAssembler.Build(data, MetaUiTestSupport.Collection(("w", 1)), 0,
                new MatchConfig { MaxRounds = 1, RoundLengthSeconds = 10f, TickRateHz = 30f });
            Assert.AreEqual("E4_0", setup.Team1[0].HeroId);
            Assert.AreEqual("E4_2", setup.Team1[1].HeroId);

            EnemyPreviewSlot.Collect(null, slots, null, zone);
            Assert.AreEqual(0, slots.Count);
        }

        [Test]
        public void MatchController_EnterFormation_OnlyFromBooting()
        {
            var go = new GameObject("MatchController");
            try
            {
                MatchController c = go.AddComponent<MatchController>();
                Assert.AreEqual(MatchState.Booting, c.State);
                Assert.IsTrue(c.EnterFormation());
                Assert.AreEqual(MatchState.Formation, c.State);

                UnityEngine.TestTools.LogAssert.Expect(LogType.Warning,
                    new System.Text.RegularExpressions.Regex("EnterFormation ignored"));
                Assert.IsFalse(c.EnterFormation(), "second call is a no-op");
                Assert.AreEqual(MatchState.Formation, c.State);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void BattleStartGate_OnceOnly_FromFormation_OrBootingWhenAutoStart()
        {
            var gate = new BattleStartGate();
            Assert.IsTrue(gate.CanStart(MatchState.Formation, debugAutoStart: false));
            Assert.IsFalse(gate.CanStart(MatchState.Booting, debugAutoStart: false), "Booting only via auto-start");
            Assert.IsTrue(gate.CanStart(MatchState.Booting, debugAutoStart: true));
            Assert.IsFalse(gate.CanStart(MatchState.RoundInProgress, debugAutoStart: true));
            Assert.IsFalse(gate.CanStart(MatchState.TacticEdit, debugAutoStart: false));

            gate.MarkStarted();
            Assert.IsTrue(gate.Started);
            Assert.IsFalse(gate.CanStart(MatchState.Formation, debugAutoStart: false), "second 전투 시작 ignored");
            Assert.IsFalse(gate.CanStart(MatchState.Booting, debugAutoStart: true));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(98765)]
        public void EnemyPreview_PositionsAndIds_EqualAssembledTeam1(int seed)
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(EnemyDeckTestSupport.Deck(data, 1, "ForcedMarch", "FocusFire", 0,
                (1, 1000f, -400f, "", "", ""),
                (2, 900f, -200f, "", "", "")));
            data.Add(EnemyDeckTestSupport.Deck(data, 2, "ForcedMarch", "FocusFire", 0,
                (2, 800f, -150f, "", "", ""),
                (0, 0f, 0f, "", "", ""),
                (0, 0f, 0f, "", "", ""),
                (1, 1000f, 300f, "", "", "")));

            var preview = new List<EnemyPreviewSlot>();
            EnemyPreviewSlot.Collect(MatchAssembler.PickEnemyDeck(data, seed), preview, null, PlayerZone.FromData(data));
            MatchSetup setup = MatchAssembler.Build(data, MetaUiTestSupport.Collection(("w", 1)), seed,
                new MatchConfig { MaxRounds = 1, RoundLengthSeconds = 10f, TickRateHz = 30f });

            Assert.AreEqual(setup.Team1.Count, preview.Count);
            for (int i = 0; i < preview.Count; i++)
            {
                Assert.AreEqual(setup.Team1[i].HeroId, preview[i].Id);
                Assert.AreEqual(setup.Team1[i].Position.X, preview[i].PosX);
                Assert.AreEqual(setup.Team1[i].Position.Y, preview[i].PosY);
            }
        }

        [Test]
        public void DraftFor_ValidPreset_Else_AutoFill()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            var heroes = MetaUiTestSupport.Collection(("w", 1), ("a", 2));

            DeckPresetData auto = MatchLauncher.DraftFor(data, heroes, presets: null, presetIndex: 0);
            Assert.AreEqual(2, auto.Heroes.Count, "no presets → AutoFill");
            Assert.IsFalse(auto.InUse);
            Assert.AreEqual(8, auto.Heroes[0].TacticSlots.Count, "AutoFill entries are padded too");
        }
    }
}
