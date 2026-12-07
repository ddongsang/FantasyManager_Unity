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
    /// determinism, PickEnemyDeck, and regression of the collection-driven
    /// Build (now routed through LineupDefaults.AutoFill).
    /// </summary>
    public class MatchAssemblerLineupTests
    {
        private static MatchConfig Cfg() => new MatchConfig { MaxRounds = 3, RoundLengthSeconds = 60f, TickRateHz = 30f };

        // One-hero enemy deck (map-terrain §10, replaces the CSV preset row); battle position (500, 0).
        private static EnemyDeckData Preset(IGameDataProvider data, int id, int charId) =>
            EnemyDeckTestSupport.Deck(data, id, "Phalanx", "AllIn", 0, // team-tactics §2.4
                (charId, 500f, 0f, "Flank", "HighestHP", "Avenger"));

        private static FakeGameData ProviderWithPresets()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(Preset(data, 1, MetaUiTestSupport.WarriorCharId));
            data.Add(Preset(data, 2, MetaUiTestSupport.ArcherCharId));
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

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), lineup, 7, Cfg(), "ForcedMarch", "FocusFire");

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

            MatchSetup a = MatchAssembler.Build(data, heroes, lineup, 12345, Cfg(), "Phalanx", "Preserve");
            MatchSetup b = MatchAssembler.Build(data, heroes, lineup, 12345, Cfg(), "Phalanx", "Preserve");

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
        public void PickEnemyDeck_MatchesAssembledEnemyTeam()
        {
            FakeGameData data = ProviderWithPresets();

            for (int seed = 0; seed < 4; seed++)
            {
                EnemyDeckData picked = MatchAssembler.PickEnemyDeck(data, seed);
                MatchSetup setup = MatchAssembler.Build(data, Heroes(), seed, Cfg());
                Assert.AreEqual($"E{picked.Id}_0", setup.Team1[0].HeroId, $"seed {seed}");
            }
            Assert.AreEqual(1, MatchAssembler.PickEnemyDeck(data, 0).Id);
            Assert.AreEqual(2, MatchAssembler.PickEnemyDeck(data, 1).Id);
            Assert.AreEqual(2, MatchAssembler.PickEnemyDeck(data, int.MinValue + 1).Id); // sign-masked, no throw
        }

        [Test]
        public void PickEnemyDeck_NoDecks_Null()
        {
            Assert.IsNull(MatchAssembler.PickEnemyDeck(MetaUiTestSupport.StandardProvider(), 3));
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

            MatchSetup a = MatchAssembler.Build(data, heroes, unpadded, seed, Cfg());
            MatchSetup b = MatchAssembler.Build(data, heroes, padded, seed, Cfg());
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
            // Same construction as MatchController.StartRound (team-tactics §6/§7).
            float hold = s.Tuning.EngageHoldMul;
            var sim = new CombatSimulation(all, CombatRng.ForRound(seed, 0), s.Config.TickInterval,
                s.Config.RoundLengthSeconds, null, hold, hold, s.Tuning, s.Team0Tactics, s.Team1Tactics, s.TacticTuning);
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

        // ── team-tactics §7.1 / §10 — ParseTactics + tactic assembly ──

        [Test]
        public void ParseTactics_ValidEmptyUnknownNone()
        {
            TeamTactics t = MatchAssembler.ParseTactics("Skirmish", "laststand"); // case-insensitive
            Assert.AreEqual(MoveTactic.Skirmish, t.Move);
            Assert.AreEqual(OpTactic.LastStand, t.Op);
            Assert.IsNull(t.LeaderHeroId);

            // Empty → default silently (no Warn expected — an unexpected Warn does not fail, but nothing is asserted).
            TeamTactics empty = MatchAssembler.ParseTactics(null, string.Empty);
            Assert.AreEqual(TeamTactics.DefaultMove, empty.Move);
            Assert.AreEqual(TeamTactics.DefaultOp, empty.Op);
            Assert.AreEqual(MoveTactic.ForcedMarch, empty.Move);
            Assert.AreEqual(OpTactic.FocusFire, empty.Op);

            // Unknown name / "None" (not selectable, Q10) / undefined number → default + Warn.
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("Bogus"));
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("None"));
            TeamTactics bad = MatchAssembler.ParseTactics("Bogus", "None");
            Assert.AreEqual(MoveTactic.ForcedMarch, bad.Move);
            Assert.AreEqual(OpTactic.FocusFire, bad.Op);

            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("None"));
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("'42'"));
            TeamTactics bad2 = MatchAssembler.ParseTactics("None", "42");
            Assert.AreEqual(MoveTactic.ForcedMarch, bad2.Move);
            Assert.AreEqual(OpTactic.FocusFire, bad2.Op);
        }

        // deck-leader §6.1 (§11.2 rename): no deck LeaderHeroId → the first ASSEMBLED hero.
        [Test]
        public void Build_DraftTactics_ToTeam0_NoDeckLeader_LeaderIsFirstAssembledHero()
        {
            FakeGameData data = ProviderWithPresets();
            // ghost (missing) and a duplicate are skipped → the first ASSEMBLED hero is "arc".
            var lineup = new List<LineupEntryData>
            {
                Entry("ghost", -300f, 0f), Entry("arc", -300f, 100f), Entry("arc", -400f, 0f), Entry("war", -300f, -100f),
            };

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg(), "Skirmish", "FocusFire");

            Assert.AreEqual(MoveTactic.Skirmish, setup.Team0Tactics.Move);
            Assert.AreEqual(OpTactic.FocusFire, setup.Team0Tactics.Op);
            Assert.AreEqual("arc", setup.Team0Tactics.LeaderHeroId);
            Assert.IsTrue(setup.Team0[0].IsTacticLeader, "FocusFire team → leader flag on");
            Assert.IsFalse(setup.Team0[1].IsTacticLeader);
            Assert.AreEqual(TeamTacticTuning.DefaultPhalanxRadius, setup.TacticTuning.PhalanxRadius); // Resolve fallback
        }

        // ── deck-leader §6.1 — deck leader / enemy LeaderSlot / traits ──

        [Test]
        public void Build_DeckLeader_IsTeam0Leader()
        {
            FakeGameData data = ProviderWithPresets();
            var lineup = new List<LineupEntryData> { Entry("war", -300f, 0f), Entry("arc", -300f, 100f) };

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg(), "Skirmish", "FocusFire", "arc");

            Assert.AreEqual("arc", setup.Team0Tactics.LeaderHeroId);
            Assert.IsFalse(setup.Team0[0].IsTacticLeader);
            Assert.IsTrue(setup.Team0[1].IsTacticLeader, "FocusFire flag on the deck leader");
        }

        [Test]
        public void Build_DeckLeaderNotAssembled_FirstAssembledHero()
        {
            FakeGameData data = ProviderWithPresets();
            var lineup = new List<LineupEntryData> { Entry("ghost", -300f, 0f), Entry("war", -300f, 0f), Entry("arc", -300f, 100f) };

            // A leader that isn't in the collection (deleted) is skipped by assembly → the first assembled hero.
            Assert.AreEqual("war", MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg(), null, null, "ghost")
                .Team0Tactics.LeaderHeroId);
            // A leader not in this lineup at all → same.
            Assert.AreEqual("war", MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg(), null, null, "war2")
                .Team0Tactics.LeaderHeroId);
            Assert.AreEqual("war", MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg(), null, null, string.Empty)
                .Team0Tactics.LeaderHeroId);
        }

        // map-terrain §10.2 — enemy leader = DeckLeaderRules.Resolve(assembled enemy ids, Deck.LeaderHeroId), like the
        // player (replaces the CSV LeaderSlot rule: a leader not in the lineup → the first assembled hero, silently).
        [Test]
        public void Build_EnemyDeckLeader_ResolvedLikePlayer()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            EnemyDeckData deck = EnemyDeckTestSupport.Deck(data, 1, "Skirmish", "FocusFire", 2,
                (MetaUiTestSupport.ArcherCharId, 500f, 0f, "", "", ""),
                (0, 0f, 0f, "", "", ""),
                (MetaUiTestSupport.WarriorCharId, 600f, 100f, "", "", ""));
            data.Add(deck);

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), 0, Cfg());
            Assert.AreEqual("E1_2", setup.Team1Tactics.LeaderHeroId);
            Assert.IsFalse(setup.Team1[0].IsTacticLeader);
            Assert.IsTrue(setup.Team1[1].IsTacticLeader);

            deck.Deck.LeaderHeroId = "E1_9"; // not in the lineup
            Assert.AreEqual("E1_0", MatchAssembler.Build(data, Heroes(), 0, Cfg()).Team1Tactics.LeaderHeroId);

            deck.Deck.LeaderHeroId = string.Empty; // "" = the first hero
            Assert.AreEqual("E1_0", MatchAssembler.Build(data, Heroes(), 0, Cfg()).Team1Tactics.LeaderHeroId);
        }

        [Test]
        public void Build_LeaderTraits_ResolvedForEveryHero_PlayerExpressed_EnemyAndMirrorInitial()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(new LeaderTraitData { Id = 1, EffectType = "MeleeDamageUp", Param1 = 0.08f },
                new LeaderTraitData { Id = 4, EffectType = "KillHeal", Param1 = 0.1f });
            // The enemy characters lead with their InitialLeaderTraitId (replaces the Warrior row in place).
            data.Add(new CharacterData
            {
                Id = MetaUiTestSupport.WarriorCharId, DisplayName = "Warrior", BaseHP = 500, BaseAttack = 40, BaseDefense = 20,
                BaseSpeed = 90, ClassId = "Warrior", Grade = "N", InitialLeaderTraitId = 4,
            });
            var lineup = new List<LineupEntryData> { Entry("war", -300f, 0f), Entry("arc", -300f, 100f) };

            // Mirror fallback first (no presets): mirror heroes use the character's initial trait.
            MatchSetup mirror = MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg());
            Assert.AreEqual(LeaderEffectType.MeleeDamageUp, mirror.Team0[0].LeaderTrait.EffectType, "player: expressed trait 1");
            Assert.AreEqual(LeaderEffectType.MeleeDamageUp, mirror.Team0[1].LeaderTrait.EffectType);
            Assert.AreEqual(LeaderEffectType.KillHeal, mirror.Team1[0].LeaderTrait.EffectType, "mirror of the Warrior: 4");
            Assert.IsNull(mirror.Team1[1].LeaderTrait, "Archer: InitialLeaderTraitId 0 → none");
            Assert.AreEqual("Mirror_0", mirror.Team1Tactics.LeaderHeroId);

            data.Add(Preset(data, 1, MetaUiTestSupport.WarriorCharId));
            MatchSetup preset = MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg());
            Assert.AreEqual(LeaderEffectType.KillHeal, preset.Team1[0].LeaderTrait.EffectType,
                "enemy deck: the gen-1 hero's expressed trait = the character's initial trait");
            Assert.AreSame(preset.Team0[0].LeaderTrait, preset.Team0[1].LeaderTrait, "one def per trait per match");
        }

        [Test]
        public void ApplyTactics_KeepsTheLeaderId()
        {
            FakeGameData data = ProviderWithPresets();
            var lineup = new List<LineupEntryData> { Entry("war", -300f, 0f), Entry("arc", -300f, 100f) };
            MatchSetup setup = MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg(), null, null, "war");
            Assert.IsTrue(MatchAssembler.SetLeader(setup, 0, "arc"));

            var draft = new DeckPresetData { Heroes = lineup, MoveTactic = "Phalanx", OpTactic = "FocusFire", LeaderHeroId = "war" };
            Assert.IsTrue(MatchAssembler.ApplyTactics(data, setup, draft));
            Assert.AreEqual(MoveTactic.Phalanx, setup.Team0Tactics.Move);
            Assert.AreEqual("arc", setup.Team0Tactics.LeaderHeroId, "the draft's leader is not applied mid-match");
            Assert.IsTrue(setup.Team0[1].IsTacticLeader);
            Assert.IsFalse(setup.Team0[0].IsTacticLeader);
        }

        [Test]
        public void Build_NonFocusFireTeam_LeaderIdFilled_FlagOff()
        {
            FakeGameData data = ProviderWithPresets();
            var lineup = new List<LineupEntryData> { Entry("war", -300f, 0f), Entry("arc", -300f, 100f) };

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), lineup, 0, Cfg(), "Phalanx", "AllIn");

            Assert.AreEqual("war", setup.Team0Tactics.LeaderHeroId, "filled even without FocusFire (§7.1)");
            Assert.IsFalse(setup.Team0[0].IsTacticLeader);
            Assert.IsFalse(setup.Team0[1].IsTacticLeader);
        }

        // map-terrain §10.2: an empty deck LeaderHeroId → the first assembled enemy hero (silently, Resolve), and the
        // deck's two tactics reach Team1.
        [Test]
        public void Build_EnemyDeckTactics_ToTeam1_EmptyLeader_FirstAssembledHero()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(EnemyDeckTestSupport.Deck(data, 1, "Skirmish", "FocusFire", -1,
                (0, 0f, 0f, "", "", ""), // no slot-0 hero → the leader is E1_1
                (MetaUiTestSupport.ArcherCharId, 500f, 0f, "", "", ""),
                (MetaUiTestSupport.WarriorCharId, 600f, 100f, "", "", "")));

            MatchSetup setup = MatchAssembler.Build(data, Heroes(), 0, Cfg());

            Assert.AreEqual(MoveTactic.Skirmish, setup.Team1Tactics.Move);
            Assert.AreEqual(OpTactic.FocusFire, setup.Team1Tactics.Op);
            Assert.AreEqual("E1_1", setup.Team1Tactics.LeaderHeroId);
            Assert.IsTrue(setup.Team1[0].IsTacticLeader);
            // Collection path → the player gets the default tactics, leader = first AutoFill hero.
            Assert.AreEqual(MoveTactic.ForcedMarch, setup.Team0Tactics.Move);
            Assert.AreEqual(OpTactic.FocusFire, setup.Team0Tactics.Op);
            Assert.AreEqual("war", setup.Team0Tactics.LeaderHeroId);
        }

        [Test]
        public void Build_EnemyDeckEmptyOrUnknownTactic_DefaultPlusWarn()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(EnemyDeckTestSupport.Single(data, 1, MetaUiTestSupport.WarriorCharId, 500f, 0f,
                move: null, op: "Bogus")); // a data hole + a typo

            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("empty tactic"));
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("Bogus"));
            MatchSetup setup = MatchAssembler.Build(data, Heroes(), 0, Cfg());

            Assert.AreEqual(MoveTactic.ForcedMarch, setup.Team1Tactics.Move);
            Assert.AreEqual(OpTactic.FocusFire, setup.Team1Tactics.Op);
        }

        [Test]
        public void Build_MirrorFallback_DefaultEnemyTactics()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider(); // no presets
            MatchSetup setup = MatchAssembler.Build(data, Heroes(), new[] { Entry("arc", -300f, 0f) }, 0, Cfg(),
                "Phalanx", "LastStand");

            Assert.AreEqual(MoveTactic.Phalanx, setup.Team0Tactics.Move);
            Assert.AreEqual(OpTactic.LastStand, setup.Team0Tactics.Op);
            Assert.AreEqual(MoveTactic.ForcedMarch, setup.Team1Tactics.Move);
            Assert.AreEqual(OpTactic.FocusFire, setup.Team1Tactics.Op);
            Assert.AreEqual("Mirror_0", setup.Team1Tactics.LeaderHeroId);
        }

        [Test]
        public void Build_Collection_EqualsBuildWithAutoFill()
        {
            FakeGameData data = ProviderWithPresets();
            HeroCollection heroes = Heroes();

            MatchSetup viaCollection = MatchAssembler.Build(data, heroes, 99, Cfg());
            MatchSetup viaLineup = MatchAssembler.Build(data, heroes, LineupDefaults.AutoFill(data, heroes), 99, Cfg());

            AssertSameSetup(viaCollection, viaLineup);
        }

        private static void AssertSameSetup(MatchSetup a, MatchSetup b)
        {
            Assert.AreEqual(a.MatchSeed, b.MatchSeed);
            Assert.AreEqual(a.Tuning.EngageHoldMul, b.Tuning.EngageHoldMul);
            Assert.AreEqual(a.Team0Tactics.Move, b.Team0Tactics.Move);
            Assert.AreEqual(a.Team0Tactics.Op, b.Team0Tactics.Op);
            Assert.AreEqual(a.Team0Tactics.LeaderHeroId, b.Team0Tactics.LeaderHeroId);
            Assert.AreEqual(a.Team1Tactics.Move, b.Team1Tactics.Move);
            Assert.AreEqual(a.Team1Tactics.Op, b.Team1Tactics.Op);
            Assert.AreEqual(a.Team1Tactics.LeaderHeroId, b.Team1Tactics.LeaderHeroId);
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
