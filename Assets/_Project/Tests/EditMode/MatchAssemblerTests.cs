using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Group C (match-flow spec §13) — MatchAssembler.Build, headless. Needs
    /// FantasyManager.Match added to this asmdef's references (spec §1.3).
    /// </summary>
    public class MatchAssemblerTests
    {
        private static SaveService NewSave() =>
            new(Path.Combine(Path.GetTempPath(), $"fm_match_assembler_test_{Guid.NewGuid():N}.json"));

        private static HeroInfo MakeHero(string heroId, int characterId)
        {
            var hero = new HeroInfo();
            hero.InitializeFirstGen(heroId, "owner-1", characterId, 2, 3, 1);
            return hero;
        }

        private static MatchConfig MakeConfig() =>
            new MatchConfig { MaxRounds = 3, RoundLengthSeconds = 60f, TickRateHz = 30f };

        // Enemy deck snapshot (map-terrain §10); charId 0 = no hero in that slot. Battle positions (500, 100·slot).
        private static EnemyDeckData MakePreset(IGameDataProvider data, int id, int charId0, int charId1 = 0,
            int charId2 = 0, int charId3 = 0, int charId4 = 0) =>
            EnemyDeckTestSupport.Deck(data, id, "ForcedMarch", "FocusFire", -1,
                (charId0, 500f, 0f, "", "", ""),
                (charId1, 500f, 100f, "", "", ""),
                (charId2, 500f, 200f, "", "", ""),
                (charId3, 500f, 300f, "", "", ""),
                (charId4, 500f, 400f, "", "", ""));

        [Test]
        public void Assembler_EnemyDeck_SelectedBySeed_Deterministic()
        {
            var provider = new FakeGameData();
            provider.Add(new CharacterData
            {
                Id = 1, DisplayName = "Grunt1", BaseHP = 100, BaseAttack = 10, BaseDefense = 5, BaseSpeed = 50,
                ClassId = "Warrior", Grade = "N",
            });
            provider.SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);
            provider.Add(MakePreset(provider, id: 1, charId0: 1));
            provider.Add(MakePreset(provider, id: 2, charId0: 1));

            var heroes = new HeroCollection(NewSave());
            MatchConfig cfg = MakeConfig();

            MatchSetup first = MatchAssembler.Build(provider, heroes, matchSeed: 5, cfg);
            MatchSetup second = MatchAssembler.Build(provider, heroes, matchSeed: 5, cfg);
            Assert.AreEqual(first.Team1[0].HeroId, second.Team1[0].HeroId); // same seed -> same preset

            // sorted ids [1,2], count=2 -> seed%count picks the preset deterministically.
            MatchSetup bySeed0 = MatchAssembler.Build(provider, heroes, matchSeed: 0, cfg);
            MatchSetup bySeed1 = MatchAssembler.Build(provider, heroes, matchSeed: 1, cfg);
            Assert.IsTrue(bySeed0.Team1[0].HeroId.StartsWith("E1_"));
            Assert.IsTrue(bySeed1.Team1[0].HeroId.StartsWith("E2_"));
        }

        [Test]
        public void Assembler_EnemyDeck_AssemblesEveryLineupHero()
        {
            var provider = new FakeGameData();
            provider.Add(new CharacterData
            {
                Id = 1, DisplayName = "Grunt1", BaseHP = 100, BaseAttack = 10, BaseDefense = 5, BaseSpeed = 50,
                ClassId = "Warrior", Grade = "N",
            });
            provider.Add(new CharacterData
            {
                Id = 2, DisplayName = "Grunt2", BaseHP = 120, BaseAttack = 12, BaseDefense = 6, BaseSpeed = 55,
                ClassId = "Warrior", Grade = "N",
            });
            provider.SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);
            provider.Add(MakePreset(provider, id: 1, charId0: 1, charId1: 0, charId2: 2, charId3: 0, charId4: 0));

            var heroes = new HeroCollection(NewSave());
            MatchConfig cfg = MakeConfig();

            MatchSetup setup = MatchAssembler.Build(provider, heroes, matchSeed: 0, cfg);

            Assert.AreEqual(2, setup.Team1.Count); // the deck has 2 heroes (E1_0, E1_2)
            Assert.AreEqual(500f, setup.Team1[0].Position.X);
            Assert.AreEqual(0f, setup.Team1[0].Position.Y);
            Assert.AreEqual(500f, setup.Team1[1].Position.X);
            Assert.AreEqual(200f, setup.Team1[1].Position.Y);
        }

        [Test]
        public void Assembler_EmptyPresets_FallsBackToMirror()
        {
            var provider = new FakeGameData();
            provider.Add(new CharacterData
            {
                Id = 3, DisplayName = "Warrior", BaseHP = 500, BaseAttack = 40, BaseDefense = 20, BaseSpeed = 90,
                ClassId = "Warrior", Grade = "N",
            });
            provider.SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);
            provider.SetConstant("Match_PlayerZone_XMin", -1000f);
            provider.SetConstant("Match_PlayerZone_XMax", -200f);
            provider.SetConstant("Match_PlayerZone_YMin", -700f);
            provider.SetConstant("Match_PlayerZone_YMax", 700f);
            // No decks added -> GetRows<EnemyDeckData>() is empty.

            var heroes = new HeroCollection(NewSave());
            heroes.Add(MakeHero("hero-1", characterId: 3));
            heroes.Add(MakeHero("hero-2", characterId: 3));

            MatchConfig cfg = MakeConfig();

            MatchSetup setup = null;
            Assert.DoesNotThrow(() => setup = MatchAssembler.Build(provider, heroes, matchSeed: 42, cfg));

            Assert.AreEqual(setup.Team0.Count, setup.Team1.Count);
            for (int i = 0; i < setup.Team0.Count; i++)
            {
                Assert.AreEqual(setup.Team0[i].ClassId, setup.Team1[i].ClassId); // same CharacterId source
                Assert.AreEqual(-setup.Team0[i].Position.X, setup.Team1[i].Position.X, 1e-3f); // mirrored X
            }
        }

        [Test]
        public void Assembler_PlayerTeam_FromCollection_MaxFive()
        {
            var provider = new FakeGameData();
            provider.Add(new CharacterData
            {
                Id = 4, DisplayName = "Archer", BaseHP = 300, BaseAttack = 30, BaseDefense = 8, BaseSpeed = 100,
                ClassId = "Archer", Grade = "N",
            });
            provider.SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);
            provider.SetConstant("Match_PlayerZone_XMin", -1000f);
            provider.SetConstant("Match_PlayerZone_XMax", -200f);
            provider.SetConstant("Match_PlayerZone_YMin", -700f);
            provider.SetConstant("Match_PlayerZone_YMax", 700f);
            provider.Add(MakePreset(provider, id: 1, charId0: 4)); // keeps this test on the deck path

            var heroes = new HeroCollection(NewSave());
            for (int i = 0; i < 7; i++)
            {
                heroes.Add(MakeHero($"hero-{i}", characterId: 4));
            }

            MatchConfig cfg = MakeConfig();

            MatchSetup setup = MatchAssembler.Build(provider, heroes, matchSeed: 0, cfg);

            Assert.AreEqual(5, setup.Team0.Count);
            foreach (HeroCombatant c in setup.Team0)
            {
                Assert.GreaterOrEqual(c.Position.X, -1000f);
                Assert.LessOrEqual(c.Position.X, -200f);
                Assert.GreaterOrEqual(c.Position.Y, -700f);
                Assert.LessOrEqual(c.Position.Y, 700f);
            }
        }
    }
}
