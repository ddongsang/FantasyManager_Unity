using FantasyManager.Combat;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.CombatAiTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-ai spec §14 G — the five Position movement patterns around the
    /// engagement distance (holdDist = AttackRange × HoldMul), squared-
    /// distance hold band with hysteresis, Flank offset, HoldLine screening.
    /// </summary>
    public class HeroAiMovementTests
    {
        private const float Dt = 1f; // MoveSpeed 100 * 1 = 100 sim units/tick

        private static CombatStats MoveStats(float range = 200f) =>
            Stats(moveSpeed: 100f, attackRange: range);

        [Test]
        public void Advance_ClosesDistance()
        {
            // Advance ignores holdDist entirely — always charges.
            HeroCombatant c = Combatant("c", 0, new SimVec2(0, 0), MoveStats(), role: Role(position: PositionBehavior.Advance));
            HeroCombatant enemy = Combatant("e", 1, new SimVec2(1000, 0), MoveStats());
            var ctx = new FakeCombatContext(c, enemy);

            float before = SimVec2.SqrDistance(c.Position, enemy.Position);
            HeroAi.ApplyMovement(c, enemy, ctx, Dt);
            Assert.Less(SimVec2.SqrDistance(c.Position, enemy.Position), before);
        }

        [Test]
        public void Retreat_HoldBand_TooFar_MovesToward()
        {
            // range 200, HoldMul 1.0 -> holdDist 200; dist 400 > 200 -> close in.
            HeroCombatant c = Combatant("c", 0, new SimVec2(400, 0), MoveStats(range: 200f), role: Role(position: PositionBehavior.Retreat));
            HeroCombatant enemy = Combatant("e", 1, new SimVec2(0, 0), MoveStats());
            var ctx = new FakeCombatContext(c, enemy);

            HeroAi.ApplyMovement(c, enemy, ctx, Dt);
            Assert.AreEqual(300f, c.Position.X, 1e-3f);
        }

        [Test]
        public void Retreat_HoldBand_TooClose_MovesAway()
        {
            // holdDist 200, hysteresis 0.9 -> lower bound 180; dist 100 < 180 -> back off.
            HeroCombatant c = Combatant("c", 0, new SimVec2(100, 0), MoveStats(range: 200f), role: Role(position: PositionBehavior.Retreat));
            HeroCombatant enemy = Combatant("e", 1, new SimVec2(0, 0), MoveStats());
            var ctx = new FakeCombatContext(c, enemy);

            HeroAi.ApplyMovement(c, enemy, ctx, Dt);
            // combat-baseline §3: back-off is a backpedal at step × BackpedalSpeedMul (0.6) → 100 + 60.
            Assert.AreEqual(100f + 100f * ctx.Tuning.BackpedalSpeedMul, c.Position.X, 1e-3f);
            Assert.IsTrue(c.IsBackpedaling);
        }

        // ── combat-baseline §3 — backpedal ───────────────────────────────

        [Test]
        public void Backpedal_RetreatBackoff_UsesReducedSpeed()
        {
            HeroCombatant c = Combatant("c", 0, new SimVec2(100, 50), MoveStats(range: 200f), role: Role(position: PositionBehavior.Retreat));
            HeroCombatant enemy = Combatant("e", 1, new SimVec2(0, 50), MoveStats());
            var ctx = new FakeCombatContext(c, enemy);
            ctx.TuningValue = new CombatTuning(5f, 1.5f, -0.1f, 0.1f, 1f, 200f, 300f, 0.9f, backpedalSpeedMul: 0.5f);

            HeroAi.ApplyMovement(c, enemy, ctx, Dt);

            Assert.AreEqual(150f, c.Position.X, 1e-3f, "step 100 × 0.5 away from the enemy");
            Assert.AreEqual(50f, c.Position.Y, 1e-3f);
            Assert.IsTrue(c.IsBackpedaling);
        }

        [Test]
        public void Backpedal_Approach_FullSpeedAndFlagFalse()
        {
            // Too far → close in at full speed; the flag left over from an earlier back-off is cleared.
            HeroCombatant c = Combatant("c", 0, new SimVec2(400, 0), MoveStats(range: 200f), role: Role(position: PositionBehavior.Retreat));
            HeroCombatant enemy = Combatant("e", 1, new SimVec2(0, 0), MoveStats());
            var ctx = new FakeCombatContext(c, enemy);
            c.IsBackpedaling = true;

            HeroAi.ApplyMovement(c, enemy, ctx, Dt);

            Assert.AreEqual(300f, c.Position.X, 1e-3f, "approach is not slowed");
            Assert.IsFalse(c.IsBackpedaling);

            // Hold band and non-Retreat roles never raise it either.
            c.Position = new SimVec2(195, 0);
            c.IsBackpedaling = true;
            HeroAi.ApplyMovement(c, enemy, ctx, Dt);
            Assert.IsFalse(c.IsBackpedaling, "hold band");

            foreach (PositionBehavior pos in new[] { PositionBehavior.Advance, PositionBehavior.Roam, PositionBehavior.Flank, PositionBehavior.HoldLine })
            {
                HeroCombatant m = Combatant("m", 0, new SimVec2(50, 0), MoveStats(range: 200f), role: Role(position: pos));
                m.IsBackpedaling = true;
                HeroAi.ApplyMovement(m, enemy, new FakeCombatContext(m, enemy), Dt);
                Assert.IsFalse(m.IsBackpedaling, $"{pos}");
            }
        }

        [Test]
        public void Retreat_HoldBand_NoMove()
        {
            // 195 is inside [180, 200] -> hold.
            var start = new SimVec2(195, 0);
            HeroCombatant c = Combatant("c", 0, start, MoveStats(range: 200f), role: Role(position: PositionBehavior.Retreat));
            HeroCombatant enemy = Combatant("e", 1, new SimVec2(0, 0), MoveStats());
            var ctx = new FakeCombatContext(c, enemy);

            HeroAi.ApplyMovement(c, enemy, ctx, Dt);
            Assert.AreEqual(start.X, c.Position.X, 1e-4f);
            Assert.AreEqual(start.Y, c.Position.Y, 1e-4f);
        }

        [Test]
        public void Flank_ApproachesSideOffset()
        {
            HeroCombatant c = Combatant("c", 0, new SimVec2(0, 0), MoveStats(), role: Role(position: PositionBehavior.Flank));
            HeroCombatant enemy = Combatant("e", 1, new SimVec2(0, 300), MoveStats());
            var ctx = new FakeCombatContext(c, enemy);

            // dist 300 > holdDist 200 -> approach flank point (300,300).
            var flankPos = new SimVec2(300, 300);
            float before = SimVec2.SqrDistance(c.Position, flankPos);
            HeroAi.ApplyMovement(c, enemy, ctx, Dt);
            Assert.Less(SimVec2.SqrDistance(c.Position, flankPos), before);
            Assert.Greater(c.Position.X, 0f);
        }

        // §10.3 (2026-11-09) — flankers detour around the side they already stand on.
        // Team0 at x≈0 faces an enemy at (1000,0); allies at y=0 put the centroid near the axis.
        [Test]
        public void Flank_GoesAroundOwnSide()
        {
            HeroCombatant up = Combatant("up", 0, new SimVec2(0, 200), MoveStats(), role: Role(position: PositionBehavior.Flank));
            HeroCombatant down = Combatant("down", 0, new SimVec2(0, -200), MoveStats(), role: Role(position: PositionBehavior.Flank));
            HeroCombatant mid = Combatant("mid", 0, new SimVec2(0, 0), MoveStats());
            HeroCombatant enemy = Combatant("e", 1, new SimVec2(1000, 0), MoveStats());
            var ctx = new FakeCombatContext(up, down, mid, enemy);

            HeroAi.ApplyMovement(up, enemy, ctx, Dt);
            HeroAi.ApplyMovement(down, enemy, ctx, Dt);

            Assert.Greater(up.Position.Y, 200f, "flanker above the axis detours further up (its own side)");
            Assert.Less(down.Position.Y, -200f, "flanker below the axis detours further down (its own side)");
        }

        [Test]
        public void Flank_SideIsMirrorSymmetric()
        {
            // Same relative setup, X-mirrored (team1 on the right attacking leftwards).
            // The old fixed-RightPerp rule detoured to opposite relative sides here.
            HeroCombatant l = Combatant("l", 0, new SimVec2(-500, 200), MoveStats(), role: Role(position: PositionBehavior.Flank));
            HeroCombatant lMate = Combatant("lm", 0, new SimVec2(-500, -200), MoveStats());
            HeroCombatant lTarget = Combatant("lt", 1, new SimVec2(500, 0), MoveStats());
            HeroCombatant r = Combatant("r", 1, new SimVec2(500, 200), MoveStats(), role: Role(position: PositionBehavior.Flank));
            HeroCombatant rMate = Combatant("rm", 1, new SimVec2(500, -200), MoveStats());
            HeroCombatant rTarget = Combatant("rt", 0, new SimVec2(-500, 0), MoveStats());

            var ctxL = new FakeCombatContext(l, lMate, lTarget);
            var ctxR = new FakeCombatContext(r, rMate, rTarget);
            HeroAi.ApplyMovement(l, lTarget, ctxL, Dt);
            HeroAi.ApplyMovement(r, rTarget, ctxR, Dt);

            Assert.AreEqual(l.FlankSide, -r.FlankSide, "mirroring flips the right/left label");
            Assert.AreEqual(l.Position.Y, r.Position.Y, 1e-3f, "but both detour to the same screen side (mirror image)");
            Assert.AreEqual(l.Position.X, -r.Position.X, 1e-3f);
        }

        // §10.3 (2026-11-20) — a lone flanker is exactly on its own axis (centroid == self).
        // Team0 takes +1 and team1 takes -1, so both detour to the same screen side.
        [Test]
        public void Flank_LoneFlanker_TeamSidesMirror()
        {
            HeroCombatant l = Combatant("l", 0, new SimVec2(-500, 100), MoveStats(), role: Role(position: PositionBehavior.Flank));
            HeroCombatant lTarget = Combatant("lt", 1, new SimVec2(500, 100), MoveStats());
            HeroCombatant r = Combatant("r", 1, new SimVec2(500, 100), MoveStats(), role: Role(position: PositionBehavior.Flank));
            HeroCombatant rTarget = Combatant("rt", 0, new SimVec2(-500, 100), MoveStats());

            var ctxL = new FakeCombatContext(l, lTarget);
            var ctxR = new FakeCombatContext(r, rTarget);
            HeroAi.ApplyMovement(l, lTarget, ctxL, Dt);
            HeroAi.ApplyMovement(r, rTarget, ctxR, Dt);

            Assert.AreEqual(1, l.FlankSide, "team0 on-axis -> +1 (unchanged)");
            Assert.AreEqual(-1, r.FlankSide, "team1 on-axis -> -1");
            Assert.AreEqual(l.Position.Y, r.Position.Y, 1e-3f, "same screen side (mirror image)");
            Assert.AreEqual(l.Position.X, -r.Position.X, 1e-3f);
            Assert.AreNotEqual(100f, l.Position.Y, "actually detoured off the straight line");
        }

        [Test]
        public void Flank_SideLatchedUntilRoundReset()
        {
            HeroCombatant c = Combatant("c", 0, new SimVec2(0, 200), MoveStats(), role: Role(position: PositionBehavior.Flank));
            HeroCombatant mate = Combatant("m", 0, new SimVec2(0, 0), MoveStats());
            HeroCombatant enemy = Combatant("e", 1, new SimVec2(1000, 0), MoveStats());
            var ctx = new FakeCombatContext(c, mate, enemy);

            HeroAi.ApplyMovement(c, enemy, ctx, Dt);
            int side = c.FlankSide;
            Assert.AreNotEqual(0, side);

            // Centroid swings across the axis — latched side must not flip mid-round.
            mate.Position = new SimVec2(0, 2000);
            HeroAi.ApplyMovement(c, enemy, ctx, Dt);
            Assert.AreEqual(side, c.FlankSide);

            c.ResetRoundAiState();
            Assert.AreEqual(0, c.FlankSide);
        }

        [Test]
        public void HoldLine_ProtectsFrontAlly()
        {
            HeroCombatant c = Combatant("c", 0, new SimVec2(0, 0), MoveStats(), role: Role(position: PositionBehavior.HoldLine));
            HeroCombatant enemy = Combatant("e", 1, new SimVec2(1000, 0), MoveStats());
            HeroCombatant ally = Combatant("ally", 0, new SimVec2(500, 0), MoveStats()); // ahead of c (closer to enemy)
            ally.LastAttackedBy = enemy;
            ally.AttackedRecency = 5f;
            var ctx = new FakeCombatContext(c, enemy, ally);

            var protectPos = new SimVec2(700, 0); // ally + normalize(enemy-ally)*200
            float before = SimVec2.SqrDistance(c.Position, protectPos);
            HeroAi.ApplyMovement(c, enemy, ctx, Dt);
            Assert.Less(SimVec2.SqrDistance(c.Position, protectPos), before);
            Assert.Greater(c.Position.X, 0f);
        }

        [Test]
        public void SmallerHoldMul_HoldsCloser()
        {
            // Same Retreat unit converges to holdDist = range × HoldMul: a 0.5
            // factor holds at half the range a 1.0 factor does (numeric test seam —
            // the game path uses the shared EngageHoldMul, team-tactics §6).
            // Fine step so it settles inside the hold band.
            float ConvergedDistance(float holdMul)
            {
                HeroCombatant c = Combatant("c", 0, new SimVec2(1000, 0), Stats(moveSpeed: 100f, attackRange: 200f),
                    role: Role(position: PositionBehavior.Retreat));
                HeroCombatant enemy = Combatant("e", 1, new SimVec2(0, 0), Stats(moveSpeed: 0f, attackRange: 200f));
                var ctx = new FakeCombatContext(c, enemy) { Team0HoldMul = holdMul };
                for (int i = 0; i < 300; i++) HeroAi.ApplyMovement(c, enemy, ctx, 0.1f); // step 10
                return SimVec2.Distance(c.Position, enemy.Position);
            }

            float close = ConvergedDistance(0.5f); // holdDist 100
            float far = ConvergedDistance(1.0f);   // holdDist 200

            Assert.AreEqual(100f, close, 10f);
            Assert.AreEqual(200f, far, 10f);
            Assert.Less(close, far);
        }

        [Test]
        public void ApproachRole_NoBackoff_WhenTooClose()
        {
            // Roam / Flank / HoldLine use backoff:false — even inside holdDist
            // they hold, never step backward (no melee back-pedalling).
            foreach (PositionBehavior pos in new[] { PositionBehavior.Roam, PositionBehavior.Flank, PositionBehavior.HoldLine })
            {
                var start = new SimVec2(50, 0); // well inside holdDist (range 200 × 1.0)
                HeroCombatant c = Combatant("c", 0, start, MoveStats(range: 200f), role: Role(position: pos));
                HeroCombatant enemy = Combatant("e", 1, new SimVec2(0, 0), MoveStats());
                var ctx = new FakeCombatContext(c, enemy);

                HeroAi.ApplyMovement(c, enemy, ctx, Dt);
                Assert.AreEqual(start.X, c.Position.X, 1e-4f, $"{pos} must not back off");
                Assert.AreEqual(start.Y, c.Position.Y, 1e-4f, $"{pos} must not back off");
            }
        }
    }
}
