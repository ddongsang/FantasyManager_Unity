using System;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Evaluates a tactic slot's condition against the sim (combat-ai spec §7).
    /// Reads only the slot's cached enums (improvement I3) — no data lookup, no
    /// reflection. Distance comparisons use squared distance (improvement I2):
    /// both sides are squared so the ordering is preserved without a sqrt.
    /// v1 conditions = HP + Distance only.
    /// </summary>
    public static class ConditionEvaluator
    {
        // Continuous-value epsilon for Equal/NotEqual — CSV never uses these
        // (defensive only, spec §7.3).
        private const float Epsilon = 1e-3f;

        public static bool Eval(in TacticSlot slot, HeroCombatant self, ICombatContext ctx)
        {
            if (!self.IsAlive) return false;
            if (slot.ConditionId == 0) return true;         // default slot — always satisfied, quietly

            switch (slot.ConditionCategory)
            {
                case ConditionCategory.HP: return EvalHp(in slot, self, ctx);
                case ConditionCategory.Distance: return EvalDistance(in slot, self, ctx);
                default: return false;                       // None/unsupported — already warned at assembly
            }
        }

        private static bool EvalHp(in TacticSlot slot, HeroCombatant self, ICombatContext ctx)
        {
            HeroCombatant t = ResolveTarget(slot.ConditionTarget, self, ctx);
            if (t == null || t.Stats.MaxHp <= 0f) return false;

            float pct = t.CurrentHp / t.Stats.MaxHp * 100f;
            return Compare(pct, slot.ConditionParam, slot.ConditionComparator);
        }

        private static bool EvalDistance(in TacticSlot slot, HeroCombatant self, ICombatContext ctx)
        {
            HeroCombatant t = ResolveTarget(slot.ConditionTarget, self, ctx);
            if (t == null) return false;

            float sqrDist = SimVec2.SqrDistance(self.Position, t.Position);
            float paramSim = slot.ConditionParam * 100f;    // meters -> sim units (spec §7.3, decision C1)
            // Both sides squared — non-negative, so < <= > >= ordering is preserved (improvement I2).
            return Compare(sqrDist, paramSim * paramSim, slot.ConditionComparator);
        }

        // Condition-target resolution (spec §7.4). Self/Ally/Enemy only in v1;
        // AllAlly/AllEnemy are unsupported (never present in v1 data) -> null.
        public static HeroCombatant ResolveTarget(TacticTarget tgt, HeroCombatant self, ICombatContext ctx)
        {
            switch (tgt)
            {
                case TacticTarget.Self: return self;
                case TacticTarget.Ally: return ctx.NearestAliveAlly(self);
                case TacticTarget.Enemy: return ctx.NearestEnemy(self);
                default: return null;                        // AllAlly / AllEnemy — v1 unsupported
            }
        }

        private static bool Compare(float a, float b, Comparator comp)
        {
            switch (comp)
            {
                case Comparator.LessThan: return a < b;
                case Comparator.LessEqual: return a <= b;
                case Comparator.GreaterEqual: return a >= b;
                case Comparator.GreaterThan: return a > b;
                case Comparator.Equal: return Math.Abs(a - b) < Epsilon;      // continuous — CSV unused, weakened by squaring
                case Comparator.NotEqual: return Math.Abs(a - b) >= Epsilon;
                default: return false;                       // None
            }
        }
    }
}
