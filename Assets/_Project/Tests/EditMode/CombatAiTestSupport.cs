using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Shared helpers for the combat-ai EditMode tests (combat-ai spec §14):
    /// a fixed-list ICombatContext fake so the static evaluators can be tested
    /// in isolation, plus a HeroCombatant builder.
    /// </summary>
    internal static class CombatAiTestSupport
    {
        public static CombatStats Stats(float maxHp = 100f, float attack = 50f, float defense = 10f,
            float moveSpeed = 100f, float attackRange = 200f, float evadeChance = 0f, float critChance = 0f,
            float critMultiplier = 1.5f, float attackCooldown = 1f)
        {
            return new CombatStats(maxHp, attack, defense, moveSpeed, attackRange, evadeChance, critChance,
                critMultiplier, attackCooldown);
        }

        public static HeroCombatant Combatant(string heroId, int teamId, SimVec2 position, CombatStats stats,
            string classId = "Test", HeroRoleAssignment role = default, TacticSlot[] slots = null, float currentHp = -1f)
        {
            return new HeroCombatant
            {
                HeroId = heroId,
                TeamId = teamId,
                ClassId = classId,
                DisplayName = heroId,
                Stats = stats,
                CurrentHp = currentHp >= 0f ? currentHp : stats.MaxHp,
                Position = position,
                AttackCooldownRemaining = 0f,
                Role = role,
                TacticSlots = slots,
            };
        }

        public static HeroRoleAssignment Role(PositionBehavior position = PositionBehavior.None,
            TargetPriority target = TargetPriority.None, ReactionPattern reaction = ReactionPattern.None) =>
            new HeroRoleAssignment(position, target, reaction);

        // One always-true Attack slot, selector configurable (combat-ai §14 F).
        public static TacticSlot AttackSlot(int slotIndex, TargetSelector selector = TargetSelector.Nearest,
            float utility = 1f) =>
            new TacticSlot
            {
                SlotIndex = slotIndex,
                ConditionId = 0,
                ConditionCategory = ConditionCategory.None,
                ConditionComparator = Comparator.None,
                ConditionTarget = TacticTarget.Self,
                ConditionParam = 0,
                ActionId = 1,
                ActionCategory = ActionCategory.Attack,
                ActionSelector = selector,
                Enabled = true,
                UtilityScore = utility,
            };
    }

    internal sealed class FakeCombatContext : ICombatContext
    {
        private readonly List<HeroCombatant> _combatants;

        public float Team0HoldMul = 1f; // 1.0 = Balanced (hold at full range)
        public float Team1HoldMul = 1f;
        public CombatTuning TuningValue = CombatTuning.Default;

        public FakeCombatContext(List<HeroCombatant> combatants) => _combatants = combatants;
        public FakeCombatContext(params HeroCombatant[] combatants) => _combatants = new List<HeroCombatant>(combatants);

        public IReadOnlyList<HeroCombatant> Combatants => _combatants;
        public float HoldMulOf(int teamId) => teamId == 0 ? Team0HoldMul : Team1HoldMul;
        public CombatTuning Tuning => TuningValue;

        public HeroCombatant NearestEnemy(HeroCombatant self)
        {
            HeroCombatant best = null;
            float bestSqr = 0f;
            foreach (HeroCombatant o in _combatants)
            {
                if (o.TeamId == self.TeamId || !o.IsAlive) continue;
                float sqr = SimVec2.SqrDistance(self.Position, o.Position);
                if (best == null || sqr < bestSqr ||
                    (sqr == bestSqr && string.CompareOrdinal(o.HeroId, best.HeroId) < 0))
                {
                    best = o;
                    bestSqr = sqr;
                }
            }
            return best;
        }

        public HeroCombatant NearestAliveAlly(HeroCombatant self)
        {
            HeroCombatant best = null;
            float bestSqr = 0f;
            foreach (HeroCombatant o in _combatants)
            {
                if (o.TeamId != self.TeamId || ReferenceEquals(o, self) || !o.IsAlive) continue;
                float sqr = SimVec2.SqrDistance(self.Position, o.Position);
                if (best == null || sqr < bestSqr ||
                    (sqr == bestSqr && string.CompareOrdinal(o.HeroId, best.HeroId) < 0))
                {
                    best = o;
                    bestSqr = sqr;
                }
            }
            return best;
        }

        public HeroCombatant SelectEnemy(HeroCombatant self, TargetSelector sel)
        {
            switch (sel)
            {
                case TargetSelector.Nearest: return NearestEnemy(self);
                case TargetSelector.LowestHP: return ByHp(self, lowest: true);
                case TargetSelector.HighestHP: return ByHp(self, lowest: false);
                default: return null;
            }
        }

        private HeroCombatant ByHp(HeroCombatant self, bool lowest)
        {
            HeroCombatant best = null;
            float bestHp = 0f;
            foreach (HeroCombatant o in _combatants)
            {
                if (o.TeamId == self.TeamId || !o.IsAlive) continue;
                float hp = o.CurrentHp;
                bool better = best == null
                    || (lowest ? hp < bestHp : hp > bestHp)
                    || (hp == bestHp && string.CompareOrdinal(o.HeroId, best.HeroId) < 0);
                if (better)
                {
                    best = o;
                    bestHp = hp;
                }
            }
            return best;
        }
    }

    /// <summary>
    /// Minimal IGameDataProvider that only serves TeamInstructions — for
    /// TeamStanceEvaluator tests (combat-ai §14 F3). Everything else is
    /// null/empty (mirrors StubGameDataProvider, which is sealed so it can't be
    /// derived).
    /// </summary>
    internal sealed class StanceOnlyProvider : IGameDataProvider
    {
        private readonly List<TeamInstructionData> _rows;

        public StanceOnlyProvider(params TeamInstructionData[] rows) => _rows = new List<TeamInstructionData>(rows);

        public bool IsLoaded => true;
        public T GetConstant<T>(string key, T fallback) => fallback;
        public CharacterData GetCharacter(int id) => null;
        public IReadOnlyList<CharacterData> Characters => Array.Empty<CharacterData>();
        public HeroClassData GetHeroClass(string classId) => null;
        public TacticActionData GetTacticAction(int id) => null;
        public TacticConditionData GetTacticCondition(int id) => null;
        public DefaultTacticData[] GetDefaultTactics(string classId) => Array.Empty<DefaultTacticData>();
        public DefaultHeroRoleData GetDefaultHeroRole(string classId) => null;
        public EnemyPresetData GetEnemyPreset(int presetId) => null;
        public IReadOnlyList<EnemyPresetData> EnemyPresets => Array.Empty<EnemyPresetData>();
        public IReadOnlyList<TeamInstructionData> TeamInstructions => _rows;
        public MatchRewardData GetMatchReward(string pvpMode, string outcome) => null;
        public IReadOnlyList<SeasonRewardData> SeasonRewards => Array.Empty<SeasonRewardData>();
        public GachaBannerData GetGachaBanner(int bannerId) => null;
        public IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId) => Array.Empty<GachaBannerCharData>();
        public IReadOnlyList<RecruitPoolData> RecruitPool => Array.Empty<RecruitPoolData>();
        public IReadOnlyList<RecruitTagData> RecruitTags => Array.Empty<RecruitTagData>();
        public IReadOnlyList<RecruitTimeData> RecruitTimes => Array.Empty<RecruitTimeData>();
        public IReadOnlyList<PersonalityAlleleData> PersonalityAlleles => Array.Empty<PersonalityAlleleData>();
        public IReadOnlyList<SkillBasicAlleleData> SkillBasicAlleles => Array.Empty<SkillBasicAlleleData>();
    }
}
