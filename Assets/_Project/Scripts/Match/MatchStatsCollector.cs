using System.Collections.Generic;
using FantasyManager.Combat;

namespace FantasyManager.Match
{
    /// <summary>
    /// Match statistics observer (rewards-season spec §6). Accumulates Team0 damage dealt / taken
    /// across ALL rounds of one match (the same instance is handed to every round's CombatSimulation).
    /// Raw damage (overkill included, Q3), evades excluded. Read-only side channel: never mutates sim
    /// state, so it cannot affect determinism (server re-sim runs with a null observer — display only).
    /// No per-attack allocation: the per-hero dictionary is pre-populated in the ctor, later writes
    /// only update existing keys.
    /// Skills (skills spec §13.6, ✅Q3): skill Damage hits and DoT ticks count too, on the same basis as a
    /// basic attack (raw damage, overkill included, evades excluded); a DoT tick is credited to its source.
    /// Healing is not counted (v1).
    /// Deck leader (deck-leader §8.6): also an ILeaderObserver — accumulates each Team0 leader's contribution (the
    /// enemy's is never shown, D8). One row per Team0 hero that led at least one round (a leader replaced in a 30 s window → 2 rows; aggregation only, not shown on the result screen),
    /// registered by MatchController at round start (<see cref="NoteRoundLeader"/>) so a zero contribution still shows.
    /// </summary>
    public sealed class MatchStatsCollector : ISimObserver, ISkillObserver, ILeaderObserver
    {
        private readonly List<HeroCombatant> _team0;                 // assembly order = MVP tie-break
        private readonly Dictionary<HeroCombatant, float> _dealt;    // Team0 heroes only
        private float _team0Dealt;
        private float _team0Taken;

        // deck-leader §8.6 — per-leader contribution, pre-populated for every Team0 hero (any may become the leader in a
        // 30 s window) so an effect event only updates an existing key (no per-event allocation).
        private readonly Dictionary<HeroCombatant, float> _leaderAmount;
        private readonly List<LeaderRow> _leaders = new List<LeaderRow>(2); // first-leadership order

        private struct LeaderRow
        {
            public HeroCombatant Hero;
            public LeaderEffectType Effect;
        }

        /// <param name="team0">Team0 in assembly order (MVP tie → earlier entry wins). Copied.</param>
        public MatchStatsCollector(IReadOnlyList<HeroCombatant> team0)
        {
            int count = team0 != null ? team0.Count : 0;
            _team0 = new List<HeroCombatant>(count);
            _dealt = new Dictionary<HeroCombatant, float>(count > 0 ? count : 1);
            _leaderAmount = new Dictionary<HeroCombatant, float>(count > 0 ? count : 1);
            for (int i = 0; i < count; i++)
            {
                HeroCombatant hero = team0[i];
                if (hero == null || _dealt.ContainsKey(hero)) continue;
                _team0.Add(hero);
                _dealt[hero] = 0f;
                _leaderAmount[hero] = 0f;
            }
        }

        /// <summary>
        /// deck-leader §8.6 — registers <paramref name="leader"/> as a Team0 round leader (MatchController calls it at
        /// every round start with the round's LeaderSide.Leader). Ignored: null, not Team0, no trait (no effect →
        /// nothing to show), not a Team0 hero given to the ctor, or already registered.
        /// </summary>
        public void NoteRoundLeader(HeroCombatant leader)
        {
            if (leader == null || leader.TeamId != 0 || leader.LeaderTrait == null) return;
            if (!_leaderAmount.ContainsKey(leader) || IndexOfLeader(leader) >= 0) return;
            _leaders.Add(new LeaderRow { Hero = leader, Effect = leader.LeaderTrait.EffectType });
        }

        // ── ILeaderObserver (deck-leader §8.6) ───────────────────────────

        public void OnLeaderProc(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type) { } // view-only (floating text)

        public void OnLeaderEffect(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type, float amount)
        {
            if (leader == null || leader.TeamId != 0) return; // D8 — the enemy's contribution is not shown
            if (!_leaderAmount.TryGetValue(leader, out float sum)) return;
            _leaderAmount[leader] = sum + amount;
            // A leader seen only through events (no round registration — tests / tools): register on first event.
            if (IndexOfLeader(leader) < 0) _leaders.Add(new LeaderRow { Hero = leader, Effect = type });
        }

        private int IndexOfLeader(HeroCombatant hero)
        {
            for (int i = 0; i < _leaders.Count; i++)
            {
                if (ReferenceEquals(_leaders[i].Hero, hero)) return i;
            }
            return -1;
        }

        public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds)
        {
            // Not used: stats count only damage that actually lands (Resolved). A projectile that
            // fizzles or is discarded at round end never reaches the totals (combat-projectile §4).
        }

        public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result)
        {
            if (result.Evaded) return;
            AddDamage(attacker, target, result.Damage);
        }

        public void OnHeroDied(HeroCombatant hero)
        {
            // Not used in v1 (per-hero death stats are a v2 item, spec §18).
        }

        // ── ISkillObserver (skills §13.6) ────────────────────────────────

        public void OnSkillHit(HeroCombatant caster, HeroCombatant target, SkillDef skill, in AttackResult result)
        {
            if (result.Evaded) return;
            AddDamage(caster, target, result.Damage);
        }

        public void OnDotTick(HeroCombatant source, HeroCombatant target, float damage) => AddDamage(source, target, damage);

        public void OnSkillCast(HeroCombatant caster, SkillSlotKind kind, SkillDef skill, HeroCombatant primaryTarget,
            float flightSeconds)
        {
            // Not used: only landed damage counts.
        }

        public void OnSkillDetonated(HeroCombatant caster, SkillDef skill, SimVec2 center) { }   // not used

        public void OnHealed(HeroCombatant caster, HeroCombatant target, SkillDef skill, float amount) { } // healing stats: v2

        public void OnStatusApplied(HeroCombatant target, StatusKind kind, SkillDef skill, int ticks) { } // not used

        public void OnStatusEnded(HeroCombatant target, StatusKind kind) { }                     // not used

        // Not used: stats keep the RAW damage (rewards-season Q3) — actual HP loss is a view concern.
        public void OnDamageTaken(HeroCombatant target, float hpLost, float absorbed) { }

        // hero-roster §4.9 — movement is not a stat.
        public void OnSkillMoved(HeroCombatant caster, SkillDef skill, SkillMoveKind kind, SimVec2 from, SimVec2 to,
            float seconds) { }

        // Raw damage (overkill included) — the single accumulation path for basic attacks, skill hits and DoT.
        private void AddDamage(HeroCombatant attacker, HeroCombatant target, float damage)
        {
            if (attacker != null && attacker.TeamId == 0)
            {
                _team0Dealt += damage;
                if (_dealt.TryGetValue(attacker, out float dealt)) _dealt[attacker] = dealt + damage;
            }
            if (target != null && target.TeamId == 0) _team0Taken += damage;
        }

        /// <summary>Builds the display snapshot (called once at MatchEnd by MatchController).</summary>
        public MatchStatsSnapshot Snapshot(float battleSeconds, int roundsPlayed, int maxRounds)
        {
            string mvpId = null;
            float mvpDamage = 0f;
            for (int i = 0; i < _team0.Count; i++)
            {
                float dealt = _dealt[_team0[i]];
                if (dealt > mvpDamage) // strict: a tie keeps the earlier hero; all zero → no MVP
                {
                    mvpDamage = dealt;
                    mvpId = _team0[i].HeroId;
                }
            }

            var leaderRows = new List<LeaderContributionStat>(_leaders.Count);
            for (int i = 0; i < _leaders.Count; i++)
            {
                LeaderRow row = _leaders[i];
                leaderRows.Add(new LeaderContributionStat
                {
                    HeroId = row.Hero.HeroId,
                    DisplayName = row.Hero.DisplayName,
                    LeaderTraitId = row.Hero.LeaderTrait != null ? row.Hero.LeaderTrait.Id : 0,
                    Effect = row.Effect,
                    Amount = _leaderAmount[row.Hero],
                });
            }

            return new MatchStatsSnapshot
            {
                BattleSeconds = battleSeconds,
                RoundsPlayed = roundsPlayed,
                MaxRounds = maxRounds,
                Team0DamageDealt = _team0Dealt,
                Team0DamageTaken = _team0Taken,
                MvpHeroId = mvpId,
                MvpDamage = mvpDamage,
                LeaderContributions = leaderRows,
            };
        }
    }

    /// <summary>
    /// One Team0 leader's contribution (deck-leader §8.6) — raw accumulated amount (the screen rounds it). Amount unit
    /// by Effect: damage added (MeleeDamageUp / OpeningRush / ExecuteDamageUp), damage prevented (LeaderAuraTakenDown /
    /// GuardOath), HP healed (KillHeal), extra HP healed (HealReceivedUp), cooldown seconds removed (SkillCastRefund / SkillKillRefund).
    /// </summary>
    public sealed class LeaderContributionStat
    {
        public string HeroId;
        public string DisplayName;
        public int LeaderTraitId;          // LeaderTraitTable Id (effect name lookup), 0 if unknown
        public LeaderEffectType Effect;
        public float Amount;
    }

    /// <summary>Display-only match statistics (rewards-season spec §6.3).</summary>
    public sealed class MatchStatsSnapshot
    {
        /// <summary>Sum of each played round's sim Elapsed (sim seconds — speed independent).</summary>
        public float BattleSeconds;
        public int RoundsPlayed;
        public int MaxRounds;
        public float Team0DamageDealt;
        public float Team0DamageTaken;

        /// <summary>Team0 hero with the most damage dealt; null when nobody dealt any.</summary>
        public string MvpHeroId;
        public float MvpDamage;

        /// <summary>Team0 leaders in first-leadership order (deck-leader §8.6). Empty, never null, from Snapshot.</summary>
        public List<LeaderContributionStat> LeaderContributions = new List<LeaderContributionStat>();
    }
}
