using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using FantasyManager.Meta;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui spec §8.7 / §13 — MatchAssembler.Build(lineup): order/coords,
    /// PlayerZone clamp, missing-hero skip, tactic/role override (+ fallback),
    /// determinism, PickEnemyPreset, and regression of the collection-driven
    /// Build (now routed through LineupDefaults.AutoFill).
    /// </summary>
    public class MatchAssemblerLineupTests
    {
        private static MatchConfig Cfg() => new MatchConfig { MaxRounds = 3, RoundLengthSeconds = 60f, TickRateHz = 30f };

        private static EnemyPresetData Preset(int id, int charId) => new EnemyPresetData
        {
            Id = id, Slot0_CharId = charId, Slot0_PosX = 500f, Slot0_PosY = 0f,
            Slot0_Position = "Flank", Slot0_Target = "HighestHP", Slot0_Reaction = "Avenger",
            EnemyStance = "Aggressive",
        };

        private static FakeGameData ProviderWithPresets()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(Preset(1, MetaUiTestSupport.WarriorCharId));
            data.Add(Preset(2, MetaUiTestSupport.ArcherCharId));
            return data;
        }

        private static HeroCollection Heroes() => MetaUiTestSupport.Collection(
            ("war", MetaUiTestSupport.WarriorCharId), ("arc", MetaUiTestSupport.ArcherCharId),
            ("war2", MetaUiTestSupport.WarriorCharId));

        private static LineupEntryData Entry(string heroId, float x, float y) =>
            new LineupEntryData { HeroId = heroId, PosX = x, PosY = y };

        [Test]
        public void BuildLineup_FollowsLineupOrderAndCoordinates()
        {
            FakeGameData data = ProviderWithPresets();
            var lineup = new List<LineupEntryData> { Entry("arc", -500f, 100f), Entry("war", -300f, -200f) };

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), lineup, 7, Cfg(), CombatStance.Balanced);

            Assert.AreEqual(2, setup.Team0.Count);
            Assert.AreEqual("arc", setup.Team0[0].HeroId);
            Assert.AreEqual(-500f, setup.Team0[0].Position.X);
            Assert.AreEqual(100f, setup.Team0[0].Position.Y);
            Assert.AreEqual("war", setup.Team0[1].HeroId);
            Assert.AreEqual(-300f, setup.Team0[1].Position.X);
            Assert.AreEqual(-200f, setup.Team0[1].Position.Y);
            Assert.AreEqual(7, setup.MatchSeed);
        }

        [Test]
        public void BuildLineup_ClampsToPlayerZone()
        {
            FakeGameData data = ProviderWithPresets();
            var lineup = new List<LineupEntryData> { Entry("war", 100f, 900f), Entry("arc", -5000f, -5000f) };

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg());

            Assert.AreEqual(-200f, setup.Team0[0].Position.X);
            Assert.AreEqual(700f, setup.Team0[0].Position.Y);
            Assert.AreEqual(-1000f, setup.Team0[1].Position.X);
            Assert.AreEqual(-700f, setup.Team0[1].Position.Y);
        }

        [Test]
        public void BuildLineup_SkipsMissingAndDuplicateHeroes()
        {
            FakeGameData data = ProviderWithPresets();
            var lineup = new List<LineupEntryData>
            {
                Entry("ghost", -300f, 0f), null, Entry("war", -300f, 0f), Entry("war", -400f, 0f), Entry("arc", -300f, 100f),
            };

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg());

            Assert.AreEqual(2, setup.Team0.Count);
            Assert.AreEqual("war", setup.Team0[0].HeroId);
            Assert.AreEqual("arc", setup.Team0[1].HeroId);
        }

        [Test]
        public void BuildLineup_OverridesTacticsAndRole()
        {
            FakeGameData data = ProviderWithPresets();
            LineupEntryData entry = Entry("war", -300f, 0f);
            entry.RolePosition = "Retreat";
            entry.RoleTarget = "HighestHP";
            entry.RoleReaction = "Avenger";
            entry.TacticSlots.Add(new TacticSlotData
            {
                SlotIndex = 3, ConditionId = 2, ConditionTarget = "Ally", ConditionParam = 8, ActionId = 3,
                Enabled = true, UtilityScore = 2.5f,
            });
            entry.TacticSlots.Add(new TacticSlotData
            {
                SlotIndex = 1, ConditionId = 0, ConditionTarget = "Self", ActionId = 2, Enabled = false, UtilityScore = 1f,
            });

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), new[] { entry }, 0, Cfg());
            HeroCombatant c = setup.Team0[0];

            Assert.AreEqual(new HeroRoleAssignment(PositionBehavior.Retreat, TargetPriority.HighestHP, ReactionPattern.Avenger), c.Role);
            Assert.AreEqual(2, c.TacticSlots.Length);
            Assert.AreEqual(1, c.TacticSlots[0].SlotIndex);              // sorted
            Assert.AreEqual(TargetSelector.LowestHP, c.TacticSlots[0].ActionSelector);
            Assert.IsFalse(c.TacticSlots[0].Enabled);
            Assert.AreEqual(3, c.TacticSlots[1].SlotIndex);
            Assert.AreEqual(ConditionCategory.Distance, c.TacticSlots[1].ConditionCategory);
            Assert.AreEqual(Comparator.LessEqual, c.TacticSlots[1].ConditionComparator);
            Assert.AreEqual(TacticTarget.Ally, c.TacticSlots[1].ConditionTarget);
            Assert.AreEqual(8, c.TacticSlots[1].ConditionParam);
            Assert.AreEqual(TargetSelector.HighestHP, c.TacticSlots[1].ActionSelector);
            Assert.AreEqual(2.5f, c.TacticSlots[1].UtilityScore);
        }

        [Test]
        public void BuildLineup_BadOrEmptyRole_FallsBackToClassDefault_EmptySlotsKeepClassDefault()
        {
            FakeGameData data = ProviderWithPresets();
            LineupEntryData entry = Entry("war", -300f, 0f);
            entry.RolePosition = "Bogus";        // unknown -> class default axis (+ warn)
            entry.RoleTarget = string.Empty;     // empty -> class default axis
            entry.RoleReaction = "Opportunist";  // valid -> applied

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), new[] { entry }, 0, Cfg());
            HeroCombatant c = setup.Team0[0];

            // Warrior class default = Advance / Nearest / Protector.
            Assert.AreEqual(new HeroRoleAssignment(PositionBehavior.Advance, TargetPriority.Nearest, ReactionPattern.Opportunist), c.Role);

            (TacticSlot[] classSlots, _) = CombatantFactory.LoadAiData(data, "Warrior");
            CollectionAssert.AreEqual(classSlots, c.TacticSlots);
        }

        [Test]
        public void BuildLineup_SameInput_SameSetup()
        {
            FakeGameData data = ProviderWithPresets();
            HeroCollection heroes = Heroes();
            List<LineupEntryData> lineup = LineupDefaults.AutoFill(data, heroes);

            MatchSetup a = MatchAssembler.Build(data, heroes, lineup, 12345, Cfg(), CombatStance.Defensive);
            MatchSetup b = MatchAssembler.Build(data, heroes, lineup, 12345, Cfg(), CombatStance.Defensive);

            AssertSameSetup(a, b);
        }

        [Test]
        public void BuildLineup_CapsAtFiveHeroes()
        {
            FakeGameData data = ProviderWithPresets();
            HeroCollection heroes = MetaUiTestSupport.Collection(
                ("h0", 1), ("h1", 1), ("h2", 1), ("h3", 1), ("h4", 1), ("h5", 1));
            var lineup = new List<LineupEntryData>();
            for (int i = 0; i < 6; i++) lineup.Add(Entry($"h{i}", -300f, 0f));

            MatchSetup setup = MatchAssembler.Build(data, heroes, lineup, 0, Cfg());

            Assert.AreEqual(5, setup.Team0.Count);
        }

        [Test]
        public void PickEnemyPreset_MatchesAssembledEnemyTeam()
        {
            FakeGameData data = ProviderWithPresets();

            for (int seed = 0; seed < 4; seed++)
            {
                EnemyPresetData picked = MatchAssembler.PickEnemyPreset(data, seed);
                MatchSetup setup = MatchAssembler.Build(data, Heroes(), seed, Cfg());
                Assert.AreEqual($"E{picked.Id}_0", setup.Team1[0].HeroId, $"seed {seed}");
            }
            Assert.AreEqual(1, MatchAssembler.PickEnemyPreset(data, 0).Id);
            Assert.AreEqual(2, MatchAssembler.PickEnemyPreset(data, 1).Id);
            Assert.AreEqual(2, MatchAssembler.PickEnemyPreset(data, int.MinValue + 1).Id); // sign-masked, no throw
        }

        [Test]
        public void PickEnemyPreset_NoPresets_Null()
        {
            Assert.IsNull(MatchAssembler.PickEnemyPreset(MetaUiTestSupport.StandardProvider(), 3));
        }

        [Test]
        public void EnemyRole_PresetOverride_Unchanged()
        {
            FakeGameData data = ProviderWithPresets();

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), 0, Cfg());

            Assert.AreEqual(new HeroRoleAssignment(PositionBehavior.Flank, TargetPriority.HighestHP, ReactionPattern.Avenger),
                setup.Team1[0].Role);
        }

        [Test]
        public void MirrorFallback_UsesOnlyAssembledLineupHeroes()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider(); // no presets
            var lineup = new List<LineupEntryData> { Entry("ghost", -300f, 0f), Entry("arc", -300f, 0f) };

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg());

            Assert.AreEqual(1, setup.Team1.Count);
            Assert.AreEqual("Archer", setup.Team1[0].ClassId);
            Assert.AreEqual(200f, setup.Team1[0].Position.X); // -XMax
        }

        // ── Regression: collection-driven Build == pre-8단계 behavior ──

        [Test]
        public void Build_Collection_MatchesPre8CodePlacementAndClassDefaults()
        {
            FakeGameData data = ProviderWithPresets();
            HeroCollection heroes = Heroes(); // war, arc, war2 (acquisition order)

            MatchSetup setup = MatchAssembler.Build(data, heroes, 1, Cfg());

            string[] ids = { "war", "arc", "war2" };
            string[] classes = { "Warrior", "Archer", "Warrior" };
            float[] ys = { -700f, 0f, 700f };
            Assert.AreEqual(3, setup.Team0.Count);
            for (int i = 0; i < 3; i++)
            {
                HeroCombatant c = setup.Team0[i];
                Assert.AreEqual(ids[i], c.HeroId);
                Assert.AreEqual(-200f, c.Position.X);
                Assert.AreEqual(ys[i], c.Position.Y, 1e-3f);

                (TacticSlot[] expectedSlots, HeroRoleAssignment expectedRole) = CombatantFactory.LoadAiData(data, classes[i]);
                Assert.AreEqual(expectedRole, c.Role);
                // S5: AutoFill entries are padded to 8 — class prefix identical, the rest inert.
                Assert.AreEqual(8, c.TacticSlots.Length);
                for (int s = 0; s < expectedSlots.Length; s++) Assert.AreEqual(expectedSlots[s], c.TacticSlots[s]);
                for (int s = expectedSlots.Length; s < 8; s++) LineupDefaultsTests.AssertInert(c.TacticSlots[s], s);
            }
        }

        // S5 behavioural proof: padding with inert slots changes nothing in the sim. Same seed,
        // class-default 2-slot setup (empty lineup slot lists = keep class default) vs the padded
        // 8-slot setup → identical round results AND final positions/HP for every combatant.
        [TestCase(1)]
        [TestCase(77)]
        [TestCase(20261007)]
        public void PaddedSlots_SimulateIdentically_ToClassDefault(int seed)
        {
            FakeGameData data = ProviderWithPresets();
            HeroCollection heroes = Heroes();

            List<LineupEntryData> padded = LineupDefaults.AutoFill(data, heroes);
            var unpadded = new List<LineupEntryData>();
            foreach (LineupEntryData e in padded)
            {
                LineupEntryData copy = e.DeepCopy();
                copy.TacticSlots.Clear(); // empty list → MatchAssembler keeps the class default (2 slots)
                unpadded.Add(copy);
            }

            MatchSetup a = MatchAssembler.Build(data, heroes, unpadded, seed, Cfg(), CombatStance.Balanced);
            MatchSetup b = MatchAssembler.Build(data, heroes, padded, seed, Cfg(), CombatStance.Balanced);
            Assert.AreEqual(2, a.Team0[0].TacticSlots.Length);
            Assert.AreEqual(8, b.Team0[0].TacticSlots.Length);
            for (int i = 2; i < 8; i++)
            {
                Assert.IsFalse(b.Team0[0].TacticSlots[i].Enabled, "padding is disabled (2026-10-08) — still sim-neutral");
            }

            RoundResult ra = RunRound(a, seed);
            RoundResult rb = RunRound(b, seed);

            Assert.AreEqual(ra.Reason, rb.Reason);
            Assert.AreEqual(ra.TickCount, rb.TickCount);
            Assert.AreEqual(ra.Team0SurvivingHp, rb.Team0SurvivingHp);
            Assert.AreEqual(ra.Team1SurvivingHp, rb.Team1SurvivingHp);
            Assert.AreEqual(ra.WinningTeam, rb.WinningTeam);
            AssertSameState(a.Team0, b.Team0);
            AssertSameState(a.Team1, b.Team1);
        }

        private static RoundResult RunRound(MatchSetup s, int seed)
        {
            var all = new List<HeroCombatant>(s.Team0);
            all.AddRange(s.Team1);
            var sim = new CombatSimulation(all, CombatRng.ForRound(seed, 0), s.Config.TickInterval,
                s.Config.RoundLengthSeconds, null, s.Team0HoldMul, s.Team1HoldMul, s.Tuning);
            return sim.RunToEnd();
        }

        private static void AssertSameState(List<HeroCombatant> a, List<HeroCombatant> b)
        {
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].CurrentHp, b[i].CurrentHp, $"{a[i].HeroId} hp");
                Assert.AreEqual(a[i].Position.X, b[i].Position.X, $"{a[i].HeroId} x");
                Assert.AreEqual(a[i].Position.Y, b[i].Position.Y, $"{a[i].HeroId} y");
            }
        }

        [Test]
        public void ParseStance_FallsBackToBalanced()
        {
            Assert.AreEqual(CombatStance.Aggressive, MatchAssembler.ParseStance("Aggressive"));
            Assert.AreEqual(CombatStance.Balanced, MatchAssembler.ParseStance(null));
            Assert.AreEqual(CombatStance.Balanced, MatchAssembler.ParseStance(string.Empty));
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning,
                new System.Text.RegularExpressions.Regex("Bogus"));
            Assert.AreEqual(CombatStance.Balanced, MatchAssembler.ParseStance("Bogus"));
        }

        [Test]
        public void Build_Collection_EqualsBuildWithAutoFill()
        {
            FakeGameData data = ProviderWithPresets();
            HeroCollection heroes = Heroes();

            MatchSetup viaCollection = MatchAssembler.Build(data, heroes, 99, Cfg(), CombatStance.Aggressive);
            MatchSetup viaLineup = MatchAssembler.Build(data, heroes, LineupDefaults.AutoFill(data, heroes), 99, Cfg(),
                CombatStance.Aggressive);

            AssertSameSetup(viaCollection, viaLineup);
        }

        private static void AssertSameSetup(MatchSetup a, MatchSetup b)
        {
            Assert.AreEqual(a.MatchSeed, b.MatchSeed);
            Assert.AreEqual(a.Team0HoldMul, b.Team0HoldMul);
            Assert.AreEqual(a.Team1HoldMul, b.Team1HoldMul);
            AssertSameTeam(a.Team0, b.Team0);
            AssertSameTeam(a.Team1, b.Team1);
        }

        private static void AssertSameTeam(List<HeroCombatant> a, List<HeroCombatant> b)
        {
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].HeroId, b[i].HeroId);
                Assert.AreEqual(a[i].TeamId, b[i].TeamId);
                Assert.AreEqual(a[i].ClassId, b[i].ClassId);
                Assert.AreEqual(a[i].Position.X, b[i].Position.X);
                Assert.AreEqual(a[i].Position.Y, b[i].Position.Y);
                Assert.AreEqual(a[i].Stats.MaxHp, b[i].Stats.MaxHp);
                Assert.AreEqual(a[i].Role, b[i].Role);
                CollectionAssert.AreEqual(a[i].TacticSlots, b[i].TacticSlots);
            }
        }
    }
}
