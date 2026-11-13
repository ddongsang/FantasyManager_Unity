using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// meta-ui S6 (spec §8.8 / §8.10 / §13): MatchAssembler.ApplyTactics (pure), the
    /// MatchController TacticEdit API guards (AddComponent, driven through the internal
    /// Step seam — no player loop in EditMode), determinism of between-round edits, and
    /// MatchVerdict.Judge.
    /// </summary>
    public class MatchTacticEditTests
    {
        // Short rounds (3 s) so round 0 ends by time with both teams alive → TacticEdit is reached.
        private static MatchConfig Cfg(float tacticEditSeconds = 30f) => new MatchConfig
        {
            MaxRounds = 3, RoundLengthSeconds = 3f, TickRateHz = 30f, TacticEditSeconds = tacticEditSeconds,
        };

        private static FakeGameData Data()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(new EnemyPresetData
            {
                Id = 1, EnemyMoveTactic = "ForcedMarch", EnemyOpTactic = "FocusFire",
                Slot0_CharId = MetaUiTestSupport.WarriorCharId, Slot0_PosX = 500f, Slot0_PosY = 0f,
                Slot0_Position = "HoldLine", Slot0_Target = "Nearest", Slot0_Reaction = "Independent",
                Slot1_CharId = MetaUiTestSupport.ArcherCharId, Slot1_PosX = 700f, Slot1_PosY = 200f,
                Slot1_Position = "HoldLine", Slot1_Target = "Nearest", Slot1_Reaction = "Independent",
            });
            // Display rows only (team-tactics §2.2) — the tactic numbers come from TeamTacticTuning.
            data.Add(
                new TeamInstructionData { Id = 1, Category = "Move", Value = "ForcedMarch", DisplayName = "강행군" },
                new TeamInstructionData { Id = 3, Category = "Move", Value = "Phalanx", DisplayName = "방진" },
                new TeamInstructionData { Id = 4, Category = "Op", Value = "FocusFire", DisplayName = "일점사" },
                new TeamInstructionData { Id = 8, Category = "Op", Value = "LastStand", DisplayName = "결사 항전" });
            return data;
        }

        private static HeroCollection Heroes() => MetaUiTestSupport.Collection(
            ("war", MetaUiTestSupport.WarriorCharId), ("arc", MetaUiTestSupport.ArcherCharId));

        private static DeckPresetData DraftOf(FakeGameData data, HeroCollection heroes) =>
            new DeckPresetData { InUse = true, Heroes = LineupDefaults.AutoFill(data, heroes) };

        private static MatchSetup BuildSetup(FakeGameData data, HeroCollection heroes, DeckPresetData draft, int seed,
            MatchConfig cfg = null) =>
            MatchAssembler.Build(data, heroes, draft.Heroes, seed, cfg ?? Cfg(), draft.MoveTactic, draft.OpTactic);

        private static TacticSlotData Slot(int index, int cond, string target, int param, int action, bool enabled) =>
            new TacticSlotData
            {
                SlotIndex = index, ConditionId = cond, ConditionTarget = target, ConditionParam = param,
                ActionId = action, Enabled = enabled, UtilityScore = 1f,
            };

        // Every Team0 hero: role Retreat/HighestHP/Avenger + a single custom slot; tactics Phalanx + LastStand.
        private static DeckPresetData EditedDraft(DeckPresetData baseDraft)
        {
            DeckPresetData d = baseDraft.DeepCopy();
            d.MoveTactic = "Phalanx";
            d.OpTactic = "LastStand";
            foreach (LineupEntryData e in d.Heroes)
            {
                e.RolePosition = "Retreat";
                e.RoleTarget = "HighestHP";
                e.RoleReaction = "Avenger";
                e.TacticSlots.Clear();
                e.TacticSlots.Add(Slot(0, 2, "Enemy", 5, 3, true));
            }
            return d;
        }

        // ── MatchAssembler.ApplyTactics (pure) ──────────────────────────

        [Test]
        public void ApplyTactics_ResolvesLikeBuild_ForTheSameDraft()
        {
            FakeGameData data = Data();
            HeroCollection heroes = Heroes();
            DeckPresetData start = DraftOf(data, heroes);
            DeckPresetData edited = EditedDraft(start);

            MatchSetup applied = BuildSetup(data, heroes, start, 7);
            Assert.IsTrue(MatchAssembler.ApplyTactics(data, applied, edited));
            MatchSetup built = BuildSetup(data, heroes, edited, 7);

            Assert.AreEqual(built.Team0.Count, applied.Team0.Count);
            for (int i = 0; i < built.Team0.Count; i++)
            {
                Assert.AreEqual(built.Team0[i].HeroId, applied.Team0[i].HeroId);
                Assert.AreEqual(built.Team0[i].Role, applied.Team0[i].Role, applied.Team0[i].HeroId);
                CollectionAssert.AreEqual(built.Team0[i].TacticSlots, applied.Team0[i].TacticSlots, applied.Team0[i].HeroId);
            }
            // team-tactics §7.2 — Team0's slots re-resolved like Build, the leader kept.
            Assert.AreEqual(built.Team0Tactics.Move, applied.Team0Tactics.Move);
            Assert.AreEqual(built.Team0Tactics.Op, applied.Team0Tactics.Op);
            Assert.AreEqual(built.Team0Tactics.LeaderHeroId, applied.Team0Tactics.LeaderHeroId);
            Assert.AreEqual(MoveTactic.Phalanx, applied.Team0Tactics.Move);
            Assert.AreEqual(OpTactic.LastStand, applied.Team0Tactics.Op);
            Assert.AreEqual("war", applied.Team0Tactics.LeaderHeroId);
            Assert.AreEqual(new HeroRoleAssignment(PositionBehavior.Retreat, TargetPriority.HighestHP, ReactionPattern.Avenger),
                applied.Team0[0].Role);
            Assert.AreEqual(TargetSelector.HighestHP, applied.Team0[0].TacticSlots[0].ActionSelector);
        }

        [Test]
        public void ApplyTactics_IgnoresPositionsAndLineup_SkipsUnmatched_Team1Untouched()
        {
            FakeGameData data = Data();
            HeroCollection heroes = Heroes();
            DeckPresetData start = DraftOf(data, heroes);
            MatchSetup setup = BuildSetup(data, heroes, start, 3);

            var before0 = new SimVec2[setup.Team0.Count];
            for (int i = 0; i < before0.Length; i++) before0[i] = setup.Team0[i].Position;
            HeroRoleAssignment arcRole = setup.Team0[1].Role;
            TacticSlot[] arcSlots = setup.Team0[1].TacticSlots;
            HeroRoleAssignment enemyRole = setup.Team1[0].Role;
            TeamTactics team1Tactics = setup.Team1Tactics;

            // Edited draft: war moved + re-roled, arc missing, a hero that isn't in the battle.
            DeckPresetData edited = start.DeepCopy();
            edited.Heroes.RemoveAt(1); // arc
            edited.Heroes[0].PosX = -900f;
            edited.Heroes[0].PosY = 600f;
            edited.Heroes[0].RolePosition = "Retreat";
            edited.Heroes.Add(new LineupEntryData { HeroId = "ghost", RolePosition = "Flank" });

            Assert.IsTrue(MatchAssembler.ApplyTactics(data, setup, edited));

            Assert.AreEqual(2, setup.Team0.Count, "lineup composition locked");
            for (int i = 0; i < before0.Length; i++)
            {
                Assert.AreEqual(before0[i].X, setup.Team0[i].Position.X, "position ignored");
                Assert.AreEqual(before0[i].Y, setup.Team0[i].Position.Y, "position ignored");
            }
            Assert.AreEqual(PositionBehavior.Retreat, setup.Team0[0].Role.Position);
            Assert.AreEqual(arcRole, setup.Team0[1].Role, "no entry → unchanged");
            Assert.AreSame(arcSlots, setup.Team0[1].TacticSlots);
            Assert.AreEqual(enemyRole, setup.Team1[0].Role);
            Assert.AreEqual(team1Tactics.Move, setup.Team1Tactics.Move, "Team1 tactics untouched (§7.2)");
            Assert.AreEqual(team1Tactics.Op, setup.Team1Tactics.Op);
            Assert.AreEqual(team1Tactics.LeaderHeroId, setup.Team1Tactics.LeaderHeroId);
        }

        [Test]
        public void ApplyTactics_EmptySlotsAndRole_FallBackToClassDefault_NotToPreviousEdit()
        {
            FakeGameData data = Data();
            HeroCollection heroes = Heroes();
            DeckPresetData start = DraftOf(data, heroes);
            MatchSetup setup = BuildSetup(data, heroes, start, 0);

            MatchAssembler.ApplyTactics(data, setup, EditedDraft(start)); // war = Retreat + custom slot

            DeckPresetData cleared = start.DeepCopy();
            cleared.MoveTactic = "Skirmish";
            cleared.OpTactic = "FocusFire";
            LineupEntryData war = cleared.Heroes[0];
            war.RolePosition = string.Empty;
            war.RoleTarget = null;
            war.RoleReaction = string.Empty;
            war.TacticSlots.Clear();
            Assert.IsTrue(MatchAssembler.ApplyTactics(data, setup, cleared));

            (TacticSlot[] classSlots, HeroRoleAssignment classRole) = CombatantFactory.LoadAiData(data, "Warrior");
            Assert.AreEqual(classRole, setup.Team0[0].Role, "empty axes → CLASS default, not the earlier edit");
            CollectionAssert.AreEqual(classSlots, setup.Team0[0].TacticSlots, "empty slot list → class default");
            Assert.AreEqual(MoveTactic.Skirmish, setup.Team0Tactics.Move, "tactics re-resolved");
            Assert.AreEqual(OpTactic.FocusFire, setup.Team0Tactics.Op);
            // IsTacticLeader recomputed on every apply: off under LastStand, back on under FocusFire (leader = war).
            Assert.IsTrue(setup.Team0[0].IsTacticLeader);
            Assert.IsFalse(setup.Team0[1].IsTacticLeader);
        }

        [Test]
        public void ApplyTactics_MissingInput_False_NothingChanged()
        {
            FakeGameData data = Data();
            HeroCollection heroes = Heroes();
            DeckPresetData start = DraftOf(data, heroes);
            MatchSetup setup = BuildSetup(data, heroes, start, 0);
            TeamTactics before = setup.Team0Tactics;

            Assert.IsFalse(MatchAssembler.ApplyTactics(null, setup, EditedDraft(start)));
            Assert.IsFalse(MatchAssembler.ApplyTactics(data, null, start));
            Assert.IsFalse(MatchAssembler.ApplyTactics(data, setup, null));
            Assert.AreEqual(before.Move, setup.Team0Tactics.Move);
            Assert.AreEqual(before.Op, setup.Team0Tactics.Op);
            Assert.AreNotEqual(PositionBehavior.Retreat, setup.Team0[0].Role.Position);
        }

        // ── MatchController (AddComponent, Step seam) ───────────────────

        private static void RunUntil(MatchController c, MatchState target, float dt = 0.5f, int maxSteps = 5000)
        {
            for (int i = 0; i < maxSteps && c.State != target; i++)
            {
                if (c.State == MatchState.MatchEnd) break;
                c.Step(dt);
            }
            Assert.AreEqual(target, c.State, $"expected {target} (round {c.CurrentRound})");
        }

        private static void WithController(Action<MatchController> body)
        {
            var go = new GameObject("MatchController");
            try
            {
                body(go.AddComponent<MatchController>());
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ApplyPlayerTactics_OnlyInTacticEdit()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                HeroCollection heroes = Heroes();
                DeckPresetData start = DraftOf(data, heroes);
                DeckPresetData edited = EditedDraft(start);

                Assert.IsFalse(c.ApplyPlayerTactics(edited), "Booting");

                MatchSetup setup = BuildSetup(data, heroes, start, 11);
                c.Begin(setup, null, data, start);
                Assert.AreEqual(MatchState.RoundInProgress, c.State);
                Assert.IsFalse(c.ApplyPlayerTactics(edited), "mid-round edits are refused (in-round invariance)");
                Assert.AreNotEqual(PositionBehavior.Retreat, setup.Team0[0].Role.Position);
                Assert.AreEqual(start.MoveTactic, c.PlayerDraftCopy().MoveTactic);
                Assert.AreEqual(start.OpTactic, c.PlayerDraftCopy().OpTactic);
                Assert.AreEqual(OpTactic.FocusFire, setup.Team0Tactics.Op, "mid-round: tactics unchanged");

                RunUntil(c, MatchState.TacticEdit);
                Assert.IsTrue(c.ApplyPlayerTactics(edited));
                Assert.AreEqual(PositionBehavior.Retreat, setup.Team0[0].Role.Position);
                Assert.AreEqual(MoveTactic.Phalanx, setup.Team0Tactics.Move);
                Assert.AreEqual(OpTactic.LastStand, setup.Team0Tactics.Op);
            });
        }

        [Test]
        public void ApplyPlayerTactics_WithoutData_WarnsAndRefuses()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                HeroCollection heroes = Heroes();
                DeckPresetData start = DraftOf(data, heroes);
                c.Begin(BuildSetup(data, heroes, start, 2), null); // legacy 2-arg Begin
                Assert.IsNull(c.PlayerDraftCopy());

                RunUntil(c, MatchState.TacticEdit);
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("no IGameDataProvider"));
                Assert.IsFalse(c.ApplyPlayerTactics(EditedDraft(start)));
            });
        }

        [Test]
        public void EndTacticEdit_Guarded_AdvancesExactlyOnce()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                HeroCollection heroes = Heroes();
                DeckPresetData start = DraftOf(data, heroes);
                c.Begin(BuildSetup(data, heroes, start, 5), null, data, start);

                Assert.IsFalse(c.EndTacticEdit(), "RoundInProgress");
                Assert.AreEqual(0, c.CurrentRound);

                RunUntil(c, MatchState.TacticEdit);
                Assert.AreEqual(0, c.CurrentRound);
                Assert.IsTrue(c.EndTacticEdit());
                Assert.IsFalse(c.EndTacticEdit(), "second call (ready + expiry in one frame) is harmless");
                Assert.AreEqual(1, c.CurrentRound);
                Assert.AreEqual(MatchState.RoundInProgress, c.State);
            });
        }

        [Test]
        public void TacticEdit_Timer_ConfigSeconds_SpeedIndependent_ExpiryAdvances()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                HeroCollection heroes = Heroes();
                DeckPresetData start = DraftOf(data, heroes);
                c.Begin(BuildSetup(data, heroes, start, 5, Cfg(tacticEditSeconds: 4f)), null, data, start);
                Assert.AreEqual(0f, c.StateTimeRemaining, "0 outside TacticEdit");

                RunUntil(c, MatchState.TacticEdit);
                Assert.AreEqual(4f, c.StateTimeRemaining, 1e-4f);

                c.SetSpeed(4);
                c.Step(1f);
                Assert.AreEqual(3f, c.StateTimeRemaining, 1e-4f, "wall-clock, not scaled by speed");

                c.Step(3.5f);
                Assert.AreEqual(MatchState.RoundInProgress, c.State, "expiry = EndTacticEdit");
                Assert.AreEqual(1, c.CurrentRound);
                Assert.AreEqual(0f, c.StateTimeRemaining);
            });
        }

        [Test]
        public void TacticEditSeconds_NonPositive_FallsBackToDefault()
        {
            Assert.AreEqual(MatchConfig.DefaultTacticEditSeconds, Cfg(0f).TacticEditDuration);
            Assert.AreEqual(MatchConfig.DefaultTacticEditSeconds, Cfg(-1f).TacticEditDuration);
            Assert.AreEqual(12f, Cfg(12f).TacticEditDuration);
            Assert.AreEqual(MatchConfig.DefaultTacticEditSeconds, new MatchConfig().TacticEditSeconds);
        }

        [Test]
        public void PlayerDraftCopy_IsDeep_AndFollowsApply()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                HeroCollection heroes = Heroes();
                DeckPresetData start = DraftOf(data, heroes);
                c.Begin(BuildSetup(data, heroes, start, 9), null, data, start);

                start.MoveTactic = "Skirmish"; // caller mutation after Begin must not leak in
                DeckPresetData a = c.PlayerDraftCopy();
                DeckPresetData b = c.PlayerDraftCopy();
                Assert.AreNotSame(a, b);
                Assert.AreEqual("ForcedMarch", a.MoveTactic);
                a.Heroes[0].RolePosition = "Flank";
                Assert.AreNotEqual("Flank", c.PlayerDraftCopy().Heroes[0].RolePosition);

                RunUntil(c, MatchState.TacticEdit);
                DeckPresetData edited = EditedDraft(c.PlayerDraftCopy());
                Assert.IsTrue(c.ApplyPlayerTactics(edited));
                edited.MoveTactic = "Skirmish"; // mutation after apply must not leak in either
                DeckPresetData after = c.PlayerDraftCopy();
                Assert.AreEqual("Phalanx", after.MoveTactic, "stored draft = last applied");
                Assert.AreEqual("LastStand", after.OpTactic);
                Assert.AreEqual("Retreat", after.Heroes[0].RolePosition);
            });
        }

        [Test]
        public void TeamMaxHp_SumsOnce_AndOutcomeUsesIt()
        {
            WithController(c =>
            {
                FakeGameData data = Data();
                HeroCollection heroes = Heroes();
                MatchSetup setup = BuildSetup(data, heroes, DraftOf(data, heroes), 1);
                c.Begin(setup, null, data, null);

                Assert.AreEqual(800f, c.Team0MaxHp, "Warrior 500 + Archer 300");
                Assert.AreEqual(800f, c.Team1MaxHp);
                Assert.AreEqual(MatchVerdict.Judge(c.Team0SurvivingHp, 800f, c.Team1SurvivingHp, 800f), c.Outcome);
            });
        }

        // ── Determinism (spec §8.8 / §13) ───────────────────────────────

        private struct Snapshot
        {
            public float[] Hp;
            public float[] X;
            public float[] Y;
        }

        private static Snapshot Snap(MatchSetup s)
        {
            var all = new List<HeroCombatant>(s.Team0);
            all.AddRange(s.Team1);
            var snap = new Snapshot { Hp = new float[all.Count], X = new float[all.Count], Y = new float[all.Count] };
            for (int i = 0; i < all.Count; i++)
            {
                snap.Hp[i] = all[i].CurrentHp;
                snap.X[i] = all[i].Position.X;
                snap.Y[i] = all[i].Position.Y;
            }
            return snap;
        }

        private static bool SameSnapshot(Snapshot a, Snapshot b)
        {
            if (a.Hp.Length != b.Hp.Length) return false;
            for (int i = 0; i < a.Hp.Length; i++)
            {
                if (a.Hp[i] != b.Hp[i] || a.X[i] != b.X[i] || a.Y[i] != b.Y[i]) return false;
            }
            return true;
        }

        /// <summary>
        /// Full match through the controller. editAt(roundJustEnded, storedDraft) returns the
        /// draft to apply in that TacticEdit (null = no edit). Frame dt varies per run to prove
        /// the frame pacing never changes the outcome. Returns per-TacticEdit snapshots + the end.
        /// </summary>
        private static List<Snapshot> RunMatch(int seed, Func<int, DeckPresetData, DeckPresetData> editAt, float dt,
            out MatchOutcome outcome)
        {
            var snaps = new List<Snapshot>();
            MatchOutcome result = MatchOutcome.Draw;
            WithController(c =>
            {
                FakeGameData data = Data();
                HeroCollection heroes = Heroes();
                DeckPresetData start = DraftOf(data, heroes);
                MatchSetup setup = BuildSetup(data, heroes, start, seed);
                c.Begin(setup, null, data, start);

                while (c.State != MatchState.MatchEnd)
                {
                    for (int guard = 0; guard < 5000 && c.State != MatchState.TacticEdit && c.State != MatchState.MatchEnd; guard++)
                    {
                        c.Step(dt);
                    }
                    if (c.State != MatchState.TacticEdit) break;

                    snaps.Add(Snap(setup)); // state at the round boundary (before any edit)
                    DeckPresetData edit = editAt(c.CurrentRound, c.PlayerDraftCopy());
                    if (edit != null) Assert.IsTrue(c.ApplyPlayerTactics(edit));
                    Assert.IsTrue(c.EndTacticEdit());
                }
                Assert.AreEqual(MatchState.MatchEnd, c.State);
                snaps.Add(Snap(setup));
                result = c.Outcome;
            });
            outcome = result;
            return snaps;
        }

        [TestCase(1)]
        [TestCase(4242)]
        [TestCase(20261008)]
        public void SameSeed_SameDraftHistory_SameMatch(int seed)
        {
            Func<int, DeckPresetData, DeckPresetData> history = (round, stored) =>
                round == 0 ? EditedDraft(stored) : null; // edit after round 1, none after round 2

            List<Snapshot> a = RunMatch(seed, history, 0.5f, out MatchOutcome oa);
            List<Snapshot> b = RunMatch(seed, history, 0.37f, out MatchOutcome ob);

            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) Assert.IsTrue(SameSnapshot(a[i], b[i]), $"snapshot {i}");
            Assert.AreEqual(oa, ob);
        }

        [TestCase(1)]
        [TestCase(4242)]
        public void ApplyBetweenRounds_ChangesTheNextRound(int seed)
        {
            List<Snapshot> plain = RunMatch(seed, (round, stored) => null, 0.5f, out _);
            List<Snapshot> edited = RunMatch(seed, (round, stored) => round == 0 ? EditedDraft(stored) : null, 0.5f, out _);

            Assert.GreaterOrEqual(plain.Count, 2, "round 0 must end in TacticEdit (no wipe) for this proof");
            Assert.IsTrue(SameSnapshot(plain[0], edited[0]), "round 0 identical — the edit only lands between rounds");
            Assert.IsFalse(SameSnapshot(plain[1], edited[1]), "the applied tactics changed round 1");
        }

        // ── MatchVerdict ────────────────────────────────────────────────

        [Test]
        public void Verdict_ByRatio()
        {
            Assert.AreEqual(MatchOutcome.Win, MatchVerdict.Judge(60f, 100f, 40f, 100f));
            Assert.AreEqual(MatchOutcome.Lose, MatchVerdict.Judge(40f, 100f, 60f, 100f));
        }

        [Test]
        public void Verdict_IsNormalized_NotAbsolute()
        {
            // More absolute HP left (300 > 200) but a lower share (30% < 80%) → Lose.
            Assert.AreEqual(MatchOutcome.Lose, MatchVerdict.Judge(300f, 1000f, 200f, 250f));
            // Less absolute HP (100 < 900) but a higher share (83% > 45%) → Win.
            Assert.AreEqual(MatchOutcome.Win, MatchVerdict.Judge(100f, 120f, 900f, 2000f));
        }

        [Test]
        public void Verdict_DrawWithinEpsilon()
        {
            Assert.AreEqual(MatchOutcome.Draw, MatchVerdict.Judge(500f, 1000f, 500f, 1000f));
            Assert.AreEqual(MatchOutcome.Draw, MatchVerdict.Judge(500f, 1000f, 500.5f, 1000f)); // Δ 0.0005
            Assert.AreEqual(MatchOutcome.Lose, MatchVerdict.Judge(500f, 1000f, 502f, 1000f));  // Δ 0.002
            Assert.AreEqual(MatchOutcome.Win, MatchVerdict.Judge(502f, 1000f, 500f, 1000f));
        }

        [Test]
        public void Verdict_MaxZero_RatioZero()
        {
            Assert.AreEqual(0f, MatchVerdict.Ratio(10f, 0f));
            Assert.AreEqual(MatchOutcome.Draw, MatchVerdict.Judge(0f, 0f, 0f, 0f));
            Assert.AreEqual(MatchOutcome.Draw, MatchVerdict.Judge(10f, 0f, 0f, 100f)); // both ratios 0
            Assert.AreEqual(MatchOutcome.Lose, MatchVerdict.Judge(0f, 0f, 50f, 100f));
            Assert.AreEqual(MatchOutcome.Win, MatchVerdict.Judge(50f, 100f, 0f, 0f));
        }
    }
}
