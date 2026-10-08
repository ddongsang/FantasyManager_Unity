using System.Collections.Generic;
using FantasyManager.Data;
using FantasyManager.Match;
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
        public void EnemyPreviewSlots_MatchAssembledEnemyIds_SkipEmpty()
        {
            var preset = new EnemyPresetData
            {
                Id = 4,
                Slot0_CharId = 1, Slot0_PosX = 500f, Slot0_PosY = 0f,
                Slot2_CharId = 2, Slot2_PosX = 600f, Slot2_PosY = 200f,
            };
            var slots = new List<EnemyPreviewSlot>();
            EnemyPreviewSlot.Collect(preset, slots);

            Assert.AreEqual(2, slots.Count);
            Assert.AreEqual("E4_0", slots[0].Id);
            Assert.AreEqual("E4_2", slots[1].Id);
            Assert.AreEqual(600f, slots[1].PosX);
            Assert.AreEqual(2, slots[1].CharacterId);

            // Same ids as the real assembly (preview = actual, spec §8.7).
            FakeGameData data = MetaUiTestSupport.StandardProvider().Add(preset);
            MatchSetup setup = MatchAssembler.Build(data, MetaUiTestSupport.Collection(("w", 1)), 0,
                new MatchConfig { MaxRounds = 1, RoundLengthSeconds = 10f, TickRateHz = 30f });
            Assert.AreEqual("E4_0", setup.Team1[0].HeroId);
            Assert.AreEqual("E4_2", setup.Team1[1].HeroId);

            EnemyPreviewSlot.Collect(null, slots);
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
            data.Add(new EnemyPresetData
            {
                Id = 1, Slot0_CharId = 1, Slot0_PosX = 1000f, Slot0_PosY = -400f,
                Slot1_CharId = 2, Slot1_PosX = 900f, Slot1_PosY = -200f,
            });
            data.Add(new EnemyPresetData
            {
                Id = 2, Slot0_CharId = 2, Slot0_PosX = 800f, Slot0_PosY = -150f,
                Slot3_CharId = 1, Slot3_PosX = 1000f, Slot3_PosY = 300f,
            });

            var preview = new List<EnemyPreviewSlot>();
            EnemyPreviewSlot.Collect(MatchAssembler.PickEnemyPreset(data, seed), preview);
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
