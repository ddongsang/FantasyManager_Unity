using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>hero-visuals §2/§5.1/§6.3 — CharacterId plumbing and VisualTimeScale.</summary>
    public class HeroVisualWiringTests
    {
        private static FakeGameData SeededProvider() =>
            new FakeGameData()
                .Add(new CharacterData { Id = 7, DisplayName = "그라르", BaseHP = 900, BaseAttack = 70, BaseDefense = 45, BaseSpeed = 110, ClassId = "Archer", Grade = "N" })
                .Add(new HeroClassData { Id = 3, ClassId = "Archer", DisplayName = "궁수", BaseAttackRange = 700f, BaseClassId = "Archer", TierLevel = 1 })
                .SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);

        [Test]
        public void Create_SetsCharacterId()
        {
            var hero = new HeroInfo { HeroId = "h1" };
            hero.Genetic.CharacterId = 7;

            HeroCombatant c = CombatantFactory.Create(SeededProvider(), hero, 0, new SimVec2(0f, 0f));

            Assert.AreEqual(7, c.CharacterId);
        }

        [Test]
        public void Create_FallbackPath_KeepsCharacterId()
        {
            var hero = new HeroInfo { HeroId = "h2" };
            hero.Genetic.CharacterId = 999; // unresolvable -> fallback stats

            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("missing CharacterData"));
            HeroCombatant c = CombatantFactory.Create(new StubGameDataProvider(), hero, 1, new SimVec2(0f, 0f));

            Assert.AreEqual(999, c.CharacterId);
        }

        [Test]
        public void CreateFromCharacter_SetsCharacterId_BothPaths()
        {
            HeroCombatant ok = CombatantFactory.CreateFromCharacter(SeededProvider(), 7, "E1_0", 1, new SimVec2(0f, 0f));
            Assert.AreEqual(7, ok.CharacterId);

            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("missing CharacterData"));
            HeroCombatant fallback = CombatantFactory.CreateFromCharacter(new StubGameDataProvider(), 999, "E9_9", 1, new SimVec2(0f, 0f));
            Assert.AreEqual(999, fallback.CharacterId);
        }

        [Test]
        public void VisualTimeScale_IsSpeedOnlyWhileRoundInProgress()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(new EnemyPresetData
            {
                Id = 1, EnemyMoveTactic = "ForcedMarch", EnemyOpTactic = "FocusFire",
                Slot0_CharId = MetaUiTestSupport.WarriorCharId, Slot0_PosX = 500f, Slot0_PosY = 0f,
                Slot0_Position = "HoldLine", Slot0_Target = "Nearest", Slot0_Reaction = "Independent",
            });
            data.Add(new TeamInstructionData { Id = 1, Category = "Move", Value = "ForcedMarch", DisplayName = "강행군" });
            HeroCollection heroes = MetaUiTestSupport.Collection(("war", MetaUiTestSupport.WarriorCharId));
            var draft = new DeckPresetData { InUse = true, Heroes = LineupDefaults.AutoFill(data, heroes) };
            var cfg = new MatchConfig { MaxRounds = 1, RoundLengthSeconds = 2f, TickRateHz = 30f, TacticEditSeconds = 30f };
            MatchSetup setup = MatchAssembler.Build(data, heroes, draft.Heroes, 77, cfg, draft.MoveTactic, draft.OpTactic);

            var go = new GameObject("MatchController");
            try
            {
                var c = go.AddComponent<MatchController>();
                c.SetSpeed(4);
                Assert.AreEqual(1f, c.VisualTimeScale, "Booting: not running");

                c.Begin(setup, null, data);
                Assert.AreEqual(MatchState.RoundInProgress, c.State);
                Assert.AreEqual(4f, c.VisualTimeScale);

                for (int guard = 0; guard < 5000 && c.State == MatchState.RoundInProgress; guard++) c.Step(0.5f);
                Assert.AreNotEqual(MatchState.RoundInProgress, c.State);
                Assert.AreEqual(1f, c.VisualTimeScale, "RoundEnd / MatchEnd: sim paused -> 1x");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
