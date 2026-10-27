using System;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Engine-agnostic 2D coordinate/direction (combat-sim-core spec §2.1).
    /// Quarter-view ground plane, continuing the UE-era "sim unit" scale
    /// (ConstantTable Match_PlayerZone_* — provisional UE cm scale).
    /// Struct (value type) — cheap per-combatant position storage.
    ///
    /// Determinism (spec §7.4): branch-affecting comparisons (range, nearest
    /// target) must use SqrDistance — sqrt is a floating-point platform-
    /// divergence risk for the v2 server re-simulation contract. Distance()
    /// (sqrt) is reserved for display/movement-finalization, never branches.
    /// </summary>
    public struct SimVec2
    {
        public float X;
        public float Y;

        public SimVec2(float x, float y)
        {
            X = x;
            Y = y;
        }

        public static SimVec2 operator +(SimVec2 a, SimVec2 b) => new SimVec2(a.X + b.X, a.Y + b.Y);
        public static SimVec2 operator -(SimVec2 a, SimVec2 b) => new SimVec2(a.X - b.X, a.Y - b.Y);
        public static SimVec2 operator *(SimVec2 a, float s) => new SimVec2(a.X * s, a.Y * s);
        public static SimVec2 operator *(float s, SimVec2 a) => new SimVec2(a.X * s, a.Y * s);

        public float SqrMagnitude() => X * X + Y * Y;

        // Branch-safe distance comparison — no sqrt (spec §7.4).
        public static float SqrDistance(SimVec2 a, SimVec2 b) => (a - b).SqrMagnitude();

        // Display/movement-finalization + magnitude inputs — never a range/nearest branch
        // comparison. Also feeds the projectile flight-tick ceil (combat-projectile §3.3):
        // Math.Sqrt is IEEE-754 correctly rounded, so that tick count stays deterministic.
        public static float Distance(SimVec2 a, SimVec2 b) => (float)Math.Sqrt(SqrDistance(a, b));

        // Straight-line approach toward tgt, advancing at most maxDelta;
        // snaps to tgt if the remaining distance is <= maxDelta (spec §2.1).
        // maxDelta <= 0 (e.g. MoveSpeed 0) means no movement capacity this
        // tick -> stays at cur (unless cur already equals tgt).
        public static SimVec2 MoveTowards(SimVec2 cur, SimVec2 tgt, float maxDelta)
        {
            if (maxDelta <= 0f)
            {
                return cur;
            }

            SimVec2 delta = tgt - cur;
            float sqrRemaining = delta.SqrMagnitude();

            if (sqrRemaining <= maxDelta * maxDelta)
            {
                return tgt;
            }

            float remaining = (float)Math.Sqrt(sqrRemaining);
            return cur + delta * (maxDelta / remaining);
        }

        // Straight-line retreat: advance maxDelta directly away from 'from'
        // (combat-ai spec §10.1, Retreat pattern). Degenerate cur == from has
        // no defined direction -> stays put. maxDelta <= 0 -> no movement.
        // sqrt is movement-finalization only, never a branch (spec §7.4/I2).
        public static SimVec2 MoveAwayFrom(SimVec2 cur, SimVec2 from, float maxDelta)
        {
            if (maxDelta <= 0f) return cur;

            SimVec2 away = cur - from;
            float sqr = away.SqrMagnitude();
            if (sqr <= 0f) return cur;

            float len = (float)Math.Sqrt(sqr);
            return cur + away * (maxDelta / len);
        }

        // 90-degree right perpendicular (combat-ai spec §10.1, Flank pattern) —
        // replaces the UE Target.Right basis. Pure rotation, no sqrt.
        public static SimVec2 RightPerp(SimVec2 dir) => new SimVec2(dir.Y, -dir.X);
    }
}
