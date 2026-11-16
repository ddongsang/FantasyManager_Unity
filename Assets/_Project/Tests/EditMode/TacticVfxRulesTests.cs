using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// team-tactics §9 / §8 stage 2 — the pure marker decisions (TacticVfxRules) and the TacticVfxView state without a
    /// VFX pool. The view's frame wiring (HeroView.LateUpdate) is a Play Mode smoke.
    /// </summary>
    public class TacticVfxRulesTests
    {
        private static HeroCombatant Hero(string id, int team, float hp = 100f) =>
            CombatAiTestSupport.Combatant(id, team, new SimVec2(0f, 0f), CombatAiTestSupport.Stats(maxHp: 100f), currentHp: hp);

        // ── FindLeader ──

        [Test]
        public void FindLeader_OnlyWhileFocusFire_ByHeroId_LiveFromTactics()
        {
            var team = new List<HeroCombatant> { Hero("a", 1), Hero("b", 1) };
            var focus = new TeamTactics(MoveTactic.ForcedMarch, OpTactic.FocusFire, "b");
            var other = new TeamTactics(MoveTactic.ForcedMarch, OpTactic.AllIn, "b");

            Assert.AreSame(team[1], TacticVfxRules.FindLeader(team, in focus));
            Assert.IsNull(TacticVfxRules.FindLeader(team, in other), "Op != FocusFire = no leader");
            Assert.IsNull(TacticVfxRules.FindLeader(null, in focus));
            var noId = new TeamTactics(MoveTactic.ForcedMarch, OpTactic.FocusFire, null);
            Assert.IsNull(TacticVfxRules.FindLeader(team, in noId));
            var unknown = new TeamTactics(MoveTactic.ForcedMarch, OpTactic.FocusFire, "zzz");
            Assert.IsNull(TacticVfxRules.FindLeader(team, in unknown));
        }

        // ── Focus reticle ──

        [Test]
        public void FocusMark_RequiresRunningLeaderAliveTargetIsSelfAndTargetable()
        {
            HeroCombatant leader = Hero("L", 1);
            HeroCombatant me = Hero("me", 0);
            leader.CurrentTarget = me;

            Assert.IsTrue(TacticVfxRules.IsFocusMarked(true, leader, me));
            Assert.IsFalse(TacticVfxRules.IsFocusMarked(false, leader, me), "only during RoundInProgress");
            Assert.IsFalse(TacticVfxRules.IsFocusMarked(true, null, me), "no leader (not FocusFire)");

            HeroCombatant someoneElse = Hero("x", 0);
            Assert.IsFalse(TacticVfxRules.IsFocusMarked(true, leader, someoneElse), "leader targets another hero");

            me.RetreatRemaining = 3f;
            Assert.IsFalse(TacticVfxRules.IsFocusMarked(true, leader, me), "retreating target gets none");
            me.RetreatRemaining = 0f;

            me.CurrentHp = 0f;
            Assert.IsFalse(TacticVfxRules.IsFocusMarked(true, leader, me), "dead target gets none");
            me.CurrentHp = 100f;

            leader.RetreatRemaining = 3f; // spec §9 (2026-11-13): the sim keeps the +20 % on the last target
            Assert.IsTrue(TacticVfxRules.IsFocusMarked(true, leader, me), "retreating leader keeps the reticle");
            leader.RetreatRemaining = 0f;

            leader.CurrentHp = 0f;
            Assert.IsFalse(TacticVfxRules.IsFocusMarked(true, leader, me), "dead leader = effect over");
            leader.CurrentHp = 100f;

            leader.CurrentTarget = null;
            Assert.IsFalse(TacticVfxRules.IsFocusMarked(true, leader, me));
        }

        // ── Retreat icon ──

        [Test]
        public void Retreat_OnlyWhileRunningAndRetreatRemainingPositive()
        {
            HeroCombatant c = Hero("c", 0);
            Assert.IsFalse(TacticVfxRules.IsRetreating(true, c));
            c.RetreatRemaining = 2f;
            Assert.IsTrue(TacticVfxRules.IsRetreating(true, c));
            Assert.IsFalse(TacticVfxRules.IsRetreating(false, c), "30 s window / round end: off");
            c.CurrentHp = 0f;
            Assert.IsFalse(TacticVfxRules.IsRetreating(true, c), "a corpse is not retreating");
            Assert.IsFalse(TacticVfxRules.IsRetreating(true, null));
        }

        // ── LastStand aura + burst ──

        [Test]
        public void CountDead_CountsFallenAllies()
        {
            var team = new List<HeroCombatant> { Hero("a", 0), Hero("b", 0, 0f), Hero("c", 0, 0f) };
            Assert.AreEqual(2, TacticVfxRules.CountDead(team));
            Assert.AreEqual(0, TacticVfxRules.CountDead(null));
        }

        [Test]
        public void AuraLevel_ZeroUnlessRunningLastStandAliveAndSomeoneFell_CappedAtFour()
        {
            Assert.AreEqual(0, TacticVfxRules.AuraLevel(true, OpTactic.LastStand, true, 0));
            Assert.AreEqual(1, TacticVfxRules.AuraLevel(true, OpTactic.LastStand, true, 1));
            Assert.AreEqual(3, TacticVfxRules.AuraLevel(true, OpTactic.LastStand, true, 3));
            Assert.AreEqual(4, TacticVfxRules.AuraLevel(true, OpTactic.LastStand, true, 4));
            Assert.AreEqual(4, TacticVfxRules.AuraLevel(true, OpTactic.LastStand, true, 9), "4 levels");
            Assert.AreEqual(0, TacticVfxRules.AuraLevel(false, OpTactic.LastStand, true, 2), "not running");
            Assert.AreEqual(0, TacticVfxRules.AuraLevel(true, OpTactic.AllIn, true, 2), "other Op");
            Assert.AreEqual(0, TacticVfxRules.AuraLevel(true, OpTactic.LastStand, false, 2), "the dead hero itself");
        }

        [Test]
        public void Burst_OnlyWhenDeadCountRoseAfterAFirstDraw()
        {
            Assert.IsFalse(TacticVfxRules.ShouldBurst(-1, 2, 2), "first draw = aura only, no burst");
            Assert.IsFalse(TacticVfxRules.ShouldBurst(2, 2, 2), "unchanged");
            Assert.IsTrue(TacticVfxRules.ShouldBurst(1, 2, 2));
            Assert.IsTrue(TacticVfxRules.ShouldBurst(0, 1, 1));
            Assert.IsFalse(TacticVfxRules.ShouldBurst(1, 2, 0), "no aura (other Op / dead hero) = no burst");
            Assert.IsFalse(TacticVfxRules.ShouldBurst(3, 2, 2), "count cannot fall in a round; never bursts");
        }

        // ── Leader crown (§9.1) ──

        [Test]
        public void Crown_BothTeamsLeader_AnyOp_RunningAndAliveOnly()
        {
            HeroCombatant leader = Hero("L", 0);
            HeroCombatant other = Hero("o", 0);
            var allIn = new TeamTactics(MoveTactic.ForcedMarch, OpTactic.AllIn, "L");
            var none = new TeamTactics(MoveTactic.None, OpTactic.None, "L");
            var noLeader = TeamTactics.None;

            Assert.IsTrue(TacticVfxRules.IsTeamLeader(leader, in allIn), "not only FocusFire teams");
            Assert.IsTrue(TacticVfxRules.IsTeamLeader(leader, in none));
            Assert.IsFalse(TacticVfxRules.IsTeamLeader(other, in allIn));
            Assert.IsFalse(TacticVfxRules.IsTeamLeader(leader, in noLeader));
            Assert.IsFalse(TacticVfxRules.IsTeamLeader(null, in allIn));

            Assert.IsTrue(TacticVfxRules.ShowsCrown(true, true, leader));
            Assert.IsFalse(TacticVfxRules.ShowsCrown(false, true, leader), "running rounds only");
            Assert.IsFalse(TacticVfxRules.ShowsCrown(true, false, leader));
            leader.CurrentHp = 0f;
            Assert.IsFalse(TacticVfxRules.ShowsCrown(true, true, leader), "dead leader: HP bar gone, no crown");
        }

        // ── LastStand ring look (§9.1) ──

        [Test]
        public void RingColor_OrangeAtOne_RedAtFour_Monotonic()
        {
            Assert.AreEqual(TacticVfxRules.RingOrange, TacticVfxRules.RingColor(1));
            Assert.AreEqual(TacticVfxRules.RingRed, TacticVfxRules.RingColor(4));
            Assert.AreEqual(TacticVfxRules.RingRed, TacticVfxRules.RingColor(9), "clamped to 4");
            Assert.Greater(TacticVfxRules.RingColor(1).g, TacticVfxRules.RingColor(2).g);
            Assert.Greater(TacticVfxRules.RingColor(2).g, TacticVfxRules.RingColor(3).g);
            Assert.Greater(TacticVfxRules.RingColor(3).g, TacticVfxRules.RingColor(4).g, "more stacks = redder");
        }

        [Test]
        public void PulseHz_FasterWithStacks()
        {
            Assert.Less(TacticVfxRules.PulseHz(1), TacticVfxRules.PulseHz(2));
            Assert.Less(TacticVfxRules.PulseHz(3), TacticVfxRules.PulseHz(4));
            Assert.AreEqual(TacticVfxRules.PulseHz(4), TacticVfxRules.PulseHz(7), 1e-6f);
        }

        [Test]
        public void Pulse01_StaysInUnitRange()
        {
            for (float t = 0f; t < 5f; t += 0.07f)
            {
                float p = TacticVfxRules.Pulse01(t, 2f);
                Assert.GreaterOrEqual(p, 0f);
                Assert.LessOrEqual(p, 1f);
            }
        }

        [Test]
        public void RingLook_LevelZeroNoBurst_IsTheTeamColourUntouched()
        {
            Color team = new Color(0.25f, 0.55f, 1f, 1f);
            Color c = TacticVfxRules.RingLook(0, 1.234f, 0f, team, out float scale);
            Assert.AreEqual(team, c);
            Assert.AreEqual(1f, scale, 1e-6f);
        }

        [Test]
        public void RingLook_Stacks_RecolourAndPulseScale()
        {
            Color team = Color.blue;
            // Peak of the pulse (sin = 1): brightness 1, so the colour equals the level colour; scale grows with level.
            float hz1 = TacticVfxRules.PulseHz(1);
            float peak1 = 0.25f / hz1; // sin(2*pi*hz*t) = 1 at t = 1/(4 hz)
            Color c1 = TacticVfxRules.RingLook(1, peak1, 0f, team, out float s1);
            Assert.AreEqual(TacticVfxRules.RingColor(1).r, c1.r, 1e-4f);
            Assert.AreEqual(TacticVfxRules.RingColor(1).g, c1.g, 1e-4f);
            Assert.AreEqual(1f + 0.04f, s1, 1e-4f);

            float peak4 = 0.25f / TacticVfxRules.PulseHz(4);
            TacticVfxRules.RingLook(4, peak4, 0f, team, out float s4);
            Assert.Greater(s4, s1, "more stacks pulse bigger");

            // Trough (sin = -1): dimmer than the peak, scale back at 1.
            float trough4 = 0.75f / TacticVfxRules.PulseHz(4);
            Color dim = TacticVfxRules.RingLook(4, trough4, 0f, team, out float sTrough);
            Assert.Less(dim.r, TacticVfxRules.RingColor(4).r);
            Assert.AreEqual(1f, sTrough, 1e-4f);
        }

        [Test]
        public void RingLook_Burst_ScalesToBurstScaleAndFlashesBright_ThenFades()
        {
            Color team = Color.blue;
            Color full = TacticVfxRules.RingLook(0, 0f, 1f, team, out float sFull);
            Assert.AreEqual(TacticVfxRules.BurstScale, sFull, 1e-5f);
            Assert.AreEqual(TacticVfxRules.BurstColor.r, full.r, 1e-5f);

            Color half = TacticVfxRules.RingLook(0, 0f, 0.5f, team, out float sHalf);
            Assert.AreEqual(1f + (TacticVfxRules.BurstScale - 1f) * 0.5f, sHalf, 1e-5f);
            Assert.Less(half.r, full.r);

            TacticVfxRules.RingLook(0, 0f, 0f, team, out float sNone);
            Assert.AreEqual(1f, sNone, 1e-6f, "burst over = normal size");
        }

        [Test]
        public void Bob_StaysWithinAmplitude()
        {
            for (float t = 0f; t < 4f; t += 0.05f)
            {
                Assert.LessOrEqual(Mathf.Abs(TacticVfxRules.BobOffset(t)), TacticVfxRules.BobAmplitude + 1e-4f);
            }
        }

        // ── TacticVfxView state (no HP bar / ring: flags and the burst timer only) ──

        [Test]
        public void View_ReconcileTracksFlags_BurstTimerDecays_AndClearAllIsIdempotent()
        {
            var go = new GameObject("tactic-vfx-test");
            try
            {
                var view = go.AddComponent<TacticVfxView>(); // never Init'd: nothing is built, state still tracked
                view.Reconcile(new TacticVfxFrame(true, Color.blue, true, 3, true, false), 1f, 0.016f);
                Assert.IsTrue(view.HasFocusMark);
                Assert.IsTrue(view.HasRetreatBadge);
                Assert.AreEqual(3, view.RingLevel);
                Assert.AreEqual(TacticVfxRules.BurstSeconds, view.BurstRemaining, 1e-6f);

                view.Reconcile(new TacticVfxFrame(false, Color.blue, true, 2, false, false), 1.1f, 0.1f);
                Assert.IsFalse(view.HasFocusMark);
                Assert.IsTrue(view.HasRetreatBadge);
                Assert.AreEqual(2, view.RingLevel);
                Assert.AreEqual(TacticVfxRules.BurstSeconds - 0.1f, view.BurstRemaining, 1e-5f, "burst runs down in real time");

                view.Reconcile(default(TacticVfxFrame), 5f, 1f); // round ended / 30 s window: all off
                Assert.IsFalse(view.HasFocusMark);
                Assert.IsFalse(view.HasRetreatBadge);
                Assert.AreEqual(0, view.RingLevel);
                Assert.AreEqual(0f, view.BurstRemaining, "clamped at 0");

                view.ClearAll();
                view.ClearAll();
                Assert.AreEqual(0, view.RingLevel);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
