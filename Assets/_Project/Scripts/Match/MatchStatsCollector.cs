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
    /// </summary>
    public sealed class MatchStatsCollector : ISimObserver
    {
        private readonly List<HeroCombatant> _team0;                 // assembly order = MVP tie-break
        private readonly Dictionary<HeroCombatant, float> _dealt;    // Team0 heroes only
        private float _team0Dealt;
        private float _team0Taken;

        /// <param name="team0">Team0 in assembly order (MVP tie → earlier entry wins). Copied.</param>
        public MatchStatsCollector(IReadOnlyList<HeroCombatant> team0)
        {
            int count = team0 != null ? team0.Count : 0;
            _team0 = new List<HeroCombatant>(count);
            _dealt = new Dictionary<HeroCombatant, float>(count > 0 ? count : 1);
            for (int i = 0; i < count; i++)
            {
                HeroCombatant hero = team0[i];
                if (hero == null || _dealt.ContainsKey(hero)) continue;
                _team0.Add(hero);
                _dealt[hero] = 0f;
            }
        }

        public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds)
        {
            // Not used: stats count only damage that actually lands (Resolved). A projectile that
            // fizzles or is discarded at round end never reaches the totals (combat-projectile §4).
        }

        public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result)
        {
            if (result.Evaded) return;
            float damage = result.Damage;

            if (attacker != null && attacker.TeamId == 0)
            {
                _team0Dealt += damage;
                if (_dealt.TryGetValue(attacker, out float dealt)) _dealt[attacker] = dealt + damage;
            }
            if (target != null && target.TeamId == 0) _team0Taken += damage;
        }

        public void OnHeroDied(HeroCombatant hero)
        {
            // Not used in v1 (per-hero death stats are a v2 item, spec §18).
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

            return new MatchStatsSnapshot
            {
                BattleSeconds = battleSeconds,
                RoundsPlayed = roundsPlayed,
                MaxRounds = maxRounds,
                Team0DamageDealt = _team0Dealt,
                Team0DamageTaken = _team0Taken,
                MvpHeroId = mvpId,
                MvpDamage = mvpDamage,
            };
        }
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
    }
}
