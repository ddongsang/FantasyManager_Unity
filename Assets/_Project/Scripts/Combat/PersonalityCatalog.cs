using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Combat
{
    /// <summary>
    /// The runtime factor sites a personality can scale with ScaleFactor (hero-roster §12.1.4) — one Warn per hero per
    /// site when the scaled factor would be &lt;= 0 (§12.8), never once per tick.
    /// </summary>
    public enum PersonalityFactorSite
    {
        ForcedMarchRatio = 0,
        SkirmishAttackCd = 1,
        PhalanxMove = 2,
        BurstMove = 3,
        BurstAttackCd = 4,
    }

    /// <summary>
    /// PersonalityDominanceTable + PersonalityTierTable resolved ONCE per match (hero-roster §12.3 / §12.6 — the
    /// LeaderTraitCatalog pattern). MatchAssembler builds one and hands it to every CombatantFactory call; each hero gets
    /// its own <see cref="PersonalityProfile"/>. Bad multipliers (&lt;= 0 / NaN) are replaced by 1 with ONE Warn per row /
    /// tier here (§12.8 — Data's PersonalityRules cannot log). Callers that pass no catalog (tests, experiments, legacy
    /// tooling) get no profile → bit-identical to the pre-personality sim. Assembly-time only.
    /// </summary>
    public sealed class PersonalityCatalog
    {
        private readonly Dictionary<int, ResolvedPersonality> _byId;
        private readonly IReadOnlyList<PersonalityTierData> _tiers;
        private readonly Dictionary<PersonalityTierData, ResolvedTier> _tierMuls = new Dictionary<PersonalityTierData, ResolvedTier>();
        private readonly HashSet<int> _warnedMissing = new HashSet<int>();

        private PersonalityCatalog(Dictionary<int, ResolvedPersonality> byId, IReadOnlyList<PersonalityTierData> tiers)
        {
            _byId = byId;
            _tiers = tiers;
        }

        public int Count => _byId.Count;

        /// <summary>Both tables from the provider. A null provider → an empty catalog (every hero: no profile).</summary>
        public static PersonalityCatalog Build(IGameDataProvider data) =>
            FromRows(data?.GetRows<PersonalityAlleleData>(), data?.GetRows<PersonalityTierData>());

        /// <summary>Catalog from rows (tests / tooling). Duplicate personality Id: first row wins + Warn.</summary>
        public static PersonalityCatalog FromRows(IReadOnlyList<PersonalityAlleleData> personalities,
            IReadOnlyList<PersonalityTierData> tiers)
        {
            int count = personalities?.Count ?? 0;
            var byId = new Dictionary<int, ResolvedPersonality>(count);
            for (int i = 0; i < count; i++)
            {
                PersonalityAlleleData row = personalities[i];
                if (row == null) continue;
                if (byId.ContainsKey(row.Id))
                {
                    Log.Warn($"[Combat] PersonalityCatalog: duplicate PersonalityDominanceTable Id={row.Id} — first row kept.");
                    continue;
                }
                byId[row.Id] = ResolvedPersonality.Resolve(row);
            }
            return new PersonalityCatalog(byId, tiers ?? Array.Empty<PersonalityTierData>());
        }

        /// <summary>
        /// The profile of one hero (§12.3). <paramref name="personalityId"/> 0 or absent from the table → null (no
        /// effect, §12.8; an absent non-zero Id warns once per id when the table has rows). <paramref name="alleleCount"/>
        /// = the expressed personality's count in the hero's PersonalityPool (mirror: PersonalityRules.MirrorAlleleCount);
        /// 0 / below every tier → the first tier (§12.1.3).
        /// </summary>
        public PersonalityProfile CreateProfile(int personalityId, int alleleCount, string heroId)
        {
            if (personalityId == 0) return null;
            if (!_byId.TryGetValue(personalityId, out ResolvedPersonality p))
            {
                if (_byId.Count > 0 && _warnedMissing.Add(personalityId))
                {
                    Log.Warn($"[Combat] PersonalityCatalog: personality Id={personalityId} not in PersonalityDominanceTable " +
                        $"(hero '{heroId}') — no personality effect.");
                }
                return null;
            }

            PersonalityTierData tier = PersonalityRules.ResolveTier(_tiers, alleleCount);
            ResolvedTier muls = ResolveTierMuls(tier);
            return new PersonalityProfile(personalityId, alleleCount, tier, p, muls.BoostMul, muls.ReduceMul);
        }

        // ◎ / △ multipliers of a tier, sanitized ONCE per tier (Warn once). No tier rows → 1 / 1 (no tactic effect).
        private ResolvedTier ResolveTierMuls(PersonalityTierData tier)
        {
            if (tier == null) return new ResolvedTier(1f, 1f);
            if (_tierMuls.TryGetValue(tier, out ResolvedTier cached)) return cached;

            float boost = PersonalityRules.TacticMul(PersonalityFollow.Boost, tier, out bool badBoost);
            float reduce = PersonalityRules.TacticMul(PersonalityFollow.Reduced, tier, out bool badReduce);
            if (badBoost || badReduce)
            {
                Log.Warn($"[Combat] PersonalityCatalog: tier Id={tier.Id} (MinCount {tier.MinCount}) has a multiplier <= 0 / NaN " +
                    $"(BoostMul {tier.BoostMul}, ReduceMul {tier.ReduceMul}) — replaced by 1.");
            }
            var resolved = new ResolvedTier(boost, reduce);
            _tierMuls[tier] = resolved;
            return resolved;
        }

        private readonly struct ResolvedTier
        {
            public readonly float BoostMul;
            public readonly float ReduceMul;

            public ResolvedTier(float boostMul, float reduceMul)
            {
                BoostMul = boostMul;
                ReduceMul = reduceMul;
            }
        }
    }

    /// <summary>
    /// One personality row resolved for the sim: sanitized stat multipliers and the ◎ / △ judgement per tactic enum value
    /// (index = (int)enum, None never judged). Shared by every hero with that personality (read-only).
    /// </summary>
    internal sealed class ResolvedPersonality
    {
        public float HpMul;
        public float AttackMul;
        public float DefenseMul;
        public float SpeedMul;
        public PersonalityFollow[] MoveFollow;
        public PersonalityFollow[] OpFollow;

        public static ResolvedPersonality Resolve(PersonalityAlleleData row)
        {
            var r = new ResolvedPersonality();
            r.HpMul = PersonalityRules.SanitizeMul(row.HpMul, out bool badHp);
            r.AttackMul = PersonalityRules.SanitizeMul(row.AttackMul, out bool badAtk);
            r.DefenseMul = PersonalityRules.SanitizeMul(row.DefenseMul, out bool badDef);
            r.SpeedMul = PersonalityRules.SanitizeMul(row.SpeedMul, out bool badSpd);
            r.MoveFollow = JudgeAll<MoveTactic>(row);
            r.OpFollow = JudgeAll<OpTactic>(row);
            if (badHp || badAtk || badDef || badSpd)
            {
                Log.Warn($"[Combat] PersonalityCatalog: personality Id={row.Id} has a stat multiplier <= 0 / NaN " +
                    $"(HP {row.HpMul}, ATK {row.AttackMul}, DEF {row.DefenseMul}, SPD {row.SpeedMul}) — replaced by 1.");
            }
            return r;
        }

        // Enum names are read here, at assembly (ToString / GetValues allocate — never in the tick).
        private static PersonalityFollow[] JudgeAll<T>(PersonalityAlleleData row) where T : struct, Enum
        {
            Array values = Enum.GetValues(typeof(T));
            int max = 0;
            foreach (object v in values) max = Math.Max(max, Convert.ToInt32(v));
            var result = new PersonalityFollow[max + 1];
            foreach (object v in values)
            {
                int i = Convert.ToInt32(v);
                if (i <= 0) continue; // None = no tactic → nothing to follow
                result[i] = PersonalityRules.Judge(row, v.ToString());
            }
            return result;
        }
    }

    /// <summary>
    /// A hero's personality as the sim sees it (hero-roster §12.3) — same lifetime as the HeroCombatant. Stat
    /// multipliers (applied once by CombatantFactory) + the per-tactic m (◎ = tier BoostMul, △ = ReduceMul, normal = 1)
    /// + the tier (Preserve threshold shift). Read by TeamTacticRules / CombatSimulation at the existing tactic sites;
    /// no RNG, no allocation after construction.
    /// </summary>
    public sealed class PersonalityProfile
    {
        public readonly int PersonalityId;
        public readonly int AlleleCount;
        public readonly PersonalityTierData Tier; // null = no tier rows (stats only, every m = 1)

        private readonly ResolvedPersonality _p;
        private readonly float _boostMul;
        private readonly float _reduceMul;
        private int _warnedSites; // bit = PersonalityFactorSite — one Warn per hero per site (§12.8)

        internal PersonalityProfile(int personalityId, int alleleCount, PersonalityTierData tier, ResolvedPersonality p,
            float boostMul, float reduceMul)
        {
            PersonalityId = personalityId;
            AlleleCount = alleleCount;
            Tier = tier;
            _p = p;
            _boostMul = boostMul;
            _reduceMul = reduceMul;
        }

        public float HpMul => _p.HpMul;
        public float AttackMul => _p.AttackMul;
        public float DefenseMul => _p.DefenseMul;
        public float SpeedMul => _p.SpeedMul;

        public PersonalityFollow MoveFollow(MoveTactic t) => FollowAt(_p.MoveFollow, (int)t);
        public PersonalityFollow OpFollow(OpTactic t) => FollowAt(_p.OpFollow, (int)t);

        /// <summary>m of the 기동 slot tactic (1 = normal / no tier).</summary>
        public float MoveMul(MoveTactic t) => MulOf(MoveFollow(t));

        /// <summary>m of the 운영 slot tactic (1 = normal / no tier).</summary>
        public float OpMul(OpTactic t) => MulOf(OpFollow(t));

        /// <summary>true when the Preserve threshold moves for this hero (◎ / △ on Preserve and a tier exists).</summary>
        public bool ShiftsPreserve => Tier != null && OpFollow(OpTactic.Preserve) != PersonalityFollow.Normal;

        /// <summary>The Preserve retreat threshold: <paramref name="baseFrac"/> ± the tier shift, clamped 0~1 (§12.1.4).</summary>
        public float PreserveThreshold(float baseFrac) =>
            PersonalityRules.PreserveThreshold(baseFrac, OpFollow(OpTactic.Preserve), Tier);

        /// <summary>
        /// 1 + (f − 1) × m (PersonalityRules.ScaleFactor); a result &lt;= 0 → 1 + ONE Warn per hero per site (§12.8).
        /// m == 1 returns f untouched.
        /// </summary>
        public float ScaleFactor(float f, float m, PersonalityFactorSite site, string heroId)
        {
            float result = PersonalityRules.ScaleFactor(f, m, out bool replaced);
            if (replaced)
            {
                int bit = 1 << (int)site;
                if ((_warnedSites & bit) == 0)
                {
                    _warnedSites |= bit;
                    Log.Warn($"[Combat] hero '{heroId}': personality {PersonalityId} scales {site} factor {f} by {m} " +
                        "to <= 0 — that factor is 1 for this hero.");
                }
            }
            return result;
        }

        private float MulOf(PersonalityFollow f) =>
            f == PersonalityFollow.Boost ? _boostMul : f == PersonalityFollow.Reduced ? _reduceMul : 1f;

        private static PersonalityFollow FollowAt(PersonalityFollow[] table, int index) =>
            table != null && index > 0 && index < table.Length ? table[index] : PersonalityFollow.Normal;
    }
}
