using System.Collections.Generic;
using FantasyManager.Combat;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Shared fixtures for the deck-leader L2 tests (deck-leader spec §11.1): trait defs, a leader-aware sim factory
    /// (SkillTestSupport units + TeamTactics carrying the leader id) and a recorder of every observer channel incl.
    /// ILeaderObserver.
    /// </summary>
    internal static class LeaderTestSupport
    {
        public static LeaderTraitDef Def(LeaderEffectType type, float p1 = 0f, float p2 = 0f, float p3 = 0f, int id = 1) =>
            new LeaderTraitDef(id, type, p1, p2, p3);

        /// <summary>No tactic slots, only the leader id (leader-only team).</summary>
        public static TeamTactics LeaderOnly(string leaderId) => new TeamTactics(MoveTactic.None, OpTactic.None, leaderId);

        public static CombatSimulation LeaderSim(List<HeroCombatant> units, TeamTactics team0, TeamTactics team1,
            ISimObserver obs = null, int seed = 1, float initialRatio = 0f, float roundLength = RoundLength) =>
            TacticSim(units, team0, team1, obs, seed, initialRatio, roundLength);

        public static List<HeroCombatant> Units(params HeroCombatant[] units) => new List<HeroCombatant>(units);
    }

    /// <summary>Records attack results, skill hits/heals and leader effects (read-only observer).</summary>
    internal sealed class LeaderRecorder : ISimObserver, ISkillObserver, ILeaderObserver
    {
        public readonly List<(HeroCombatant attacker, HeroCombatant target, AttackResult result)> Resolved = new();
        public readonly List<(HeroCombatant caster, HeroCombatant target, AttackResult result)> SkillHits = new();
        public readonly List<(HeroCombatant target, float amount)> Heals = new();
        public readonly List<(HeroCombatant source, HeroCombatant target, float damage)> Dots = new();
        public readonly List<(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type, float amount)> Leader = new();
        public readonly List<(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type)> Procs = new();

        public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds) { }
        public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result) =>
            Resolved.Add((attacker, target, result));
        public void OnHeroDied(HeroCombatant hero) { }

        // (caster, that slot's CooldownRemaining AT OnSkillCast) — SkillCastRefund reduces before this event (§7.4.1).
        public readonly List<(HeroCombatant caster, float cooldownAtCast)> Casts = new();

        public void OnSkillCast(HeroCombatant caster, SkillSlotKind kind, SkillDef skill, HeroCombatant primaryTarget,
            float flightSeconds)
        {
            float cd = float.NaN;
            foreach (SkillState s in caster.Skills)
            {
                if (ReferenceEquals(s.Def, skill)) { cd = s.CooldownRemaining; break; }
            }
            Casts.Add((caster, cd));
        }
        public void OnSkillDetonated(HeroCombatant caster, SkillDef skill, SimVec2 center) { }
        public void OnSkillHit(HeroCombatant caster, HeroCombatant target, SkillDef skill, in AttackResult result) =>
            SkillHits.Add((caster, target, result));
        // hero-roster §10.12 — the call order of OnHealed vs OnLeaderEffect ("healed" / "leader:<type>").
        public readonly List<string> Sequence = new();

        public void OnHealed(HeroCombatant caster, HeroCombatant target, SkillDef skill, float amount)
        {
            Heals.Add((target, amount));
            Sequence.Add("healed");
        }
        public void OnStatusApplied(HeroCombatant target, StatusKind kind, SkillDef skill, int ticks) { }
        public void OnStatusEnded(HeroCombatant target, StatusKind kind) { }
        public void OnDotTick(HeroCombatant source, HeroCombatant target, float damage) => Dots.Add((source, target, damage));
        public void OnDamageTaken(HeroCombatant target, float hpLost, float absorbed) { }
        public void OnSkillMoved(HeroCombatant c, SkillDef s, SkillMoveKind k, SimVec2 from, SimVec2 to, float sec) { }

        public void OnLeaderEffect(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type, float amount)
        {
            Leader.Add((leader, subject, type, amount));
            Sequence.Add("leader:" + type);
        }

        public List<(HeroCombatant subject, float amount)> LeaderEvents(LeaderEffectType type)
        {
            var list = new List<(HeroCombatant, float)>();
            foreach (var e in Leader) if (e.type == type) list.Add((e.subject, e.amount));
            return list;
        }

        public AttackResult SkillHitOn(HeroCombatant target)
        {
            foreach (var h in SkillHits) if (ReferenceEquals(h.target, target)) return h.result;
            throw new System.InvalidOperationException("no skill hit on " + target.HeroId);
        }

        public void OnLeaderProc(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type) =>
            Procs.Add((leader, subject, type));

        public List<HeroCombatant> ProcSubjects(LeaderEffectType type)
        {
            var list = new List<HeroCombatant>();
            foreach (var p in Procs) if (p.type == type) list.Add(p.subject);
            return list;
        }

        public List<AttackResult> HitsBy(HeroCombatant attacker)
        {
            var list = new List<AttackResult>();
            foreach (var r in Resolved) if (ReferenceEquals(r.attacker, attacker) && !r.result.Evaded) list.Add(r.result);
            return list;
        }

        public List<float> LeaderAmounts(LeaderEffectType type)
        {
            var list = new List<float>();
            foreach (var e in Leader) if (e.type == type) list.Add(e.amount);
            return list;
        }
    }
}
