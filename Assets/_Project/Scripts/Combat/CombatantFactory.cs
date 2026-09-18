using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Combat
{
    /// <summary>
    /// Assembles CombatStats/HeroCombatant from static data (combat-sim-core
    /// spec §5). Locator-free — takes IGameDataProvider as a parameter
    /// (project-foundation spec §1 rule), never touches GameServices.
    /// </summary>
    public static class CombatantFactory
    {
        // Data-error defense only — NOT a ConstantTable key (spec §5/§8
        // Open Question resolved: inline constant, sibling to the
        // evade0/crit0/critMul1 fallbacks below).
        public const float FallbackAttackRange = 400f;

        /// <summary>
        /// Resolves a class's tactic slots (condition/action enums baked in,
        /// improvement I3) + 3-axis role from static data (combat-ai spec §4.1).
        /// Assembly-time only — the sim tick never touches IGameDataProvider.
        /// A blank classId or a class absent from the tables yields empty slots
        /// + the fallback role (HoldLine/Nearest/Independent) so the sim still
        /// runs (nearest-target minimum behavior).
        /// </summary>
        public static (TacticSlot[] slots, HeroRoleAssignment role) LoadAiData(IGameDataProvider data, string classId)
        {
            HeroRoleAssignment role;
            DefaultHeroRoleData roleRow = !string.IsNullOrEmpty(classId) ? data.GetDefaultHeroRole(classId) : null;
            if (roleRow != null)
            {
                role = new HeroRoleAssignment(
                    AiEnums.ParseEnum(roleRow.Position, PositionBehavior.HoldLine),
                    AiEnums.ParseEnum(roleRow.Target, TargetPriority.Nearest),
                    AiEnums.ParseEnum(roleRow.Reaction, ReactionPattern.Independent));
            }
            else
            {
                role = new HeroRoleAssignment(PositionBehavior.HoldLine, TargetPriority.Nearest, ReactionPattern.Independent);
            }

            DefaultTacticData[] rows = !string.IsNullOrEmpty(classId)
                ? data.GetDefaultTactics(classId)
                : System.Array.Empty<DefaultTacticData>();
            if (rows == null || rows.Length == 0)
            {
                return (System.Array.Empty<TacticSlot>(), role);
            }

            var slots = new TacticSlot[rows.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                DefaultTacticData row = rows[i];
                // ConditionId 0 = "always" — no condition row to resolve (skip the
                // lookup so it doesn't warn on the common default slot).
                TacticConditionData cond = row.ConditionId != 0 ? data.GetTacticCondition(row.ConditionId) : null;
                TacticActionData act = data.GetTacticAction(row.ActionId);

                slots[i] = new TacticSlot
                {
                    SlotIndex = row.SlotIndex,
                    ConditionId = row.ConditionId,
                    ConditionCategory = AiEnums.ParseEnum(cond?.Category, ConditionCategory.None),
                    ConditionComparator = AiEnums.ParseEnum(cond?.Comparator, Comparator.None),
                    ConditionTarget = AiEnums.ParseEnum(row.ConditionTarget, TacticTarget.Self),
                    ConditionParam = row.ConditionParam,
                    ActionId = row.ActionId,
                    ActionCategory = AiEnums.ParseEnum(act?.Category, ActionCategory.None),
                    ActionSelector = AiEnums.ParseEnum(act?.TargetSelector, TargetSelector.None),
                    Enabled = row.bEnabled,
                    UtilityScore = row.UtilityScore,
                };
            }

            System.Array.Sort(slots, (a, b) => a.SlotIndex.CompareTo(b.SlotIndex));
            return (slots, role);
        }

        public static CombatStats BuildStats(CharacterData ch, HeroClassData cls, float attackCooldown)
        {
            return new CombatStats(
                maxHp: ch.BaseHP,
                attack: ch.BaseAttack,
                defense: ch.BaseDefense,
                moveSpeed: ch.BaseSpeed,
                attackRange: cls != null ? cls.BaseAttackRange : FallbackAttackRange,
                evadeChance: cls != null ? cls.BaseEvadeChance : 0f,
                critChance: cls != null ? cls.BaseCritChance : 0f,
                critMultiplier: cls != null ? cls.BaseCritMultiplier : 1f,
                attackCooldown: attackCooldown);
        }

        public static HeroCombatant Create(IGameDataProvider data, HeroInfo hero, int teamId, SimVec2 position)
        {
            CharacterData ch = data.GetCharacter(hero.Genetic.CharacterId);
            HeroClassData cls = ch != null ? data.GetHeroClass(ch.ClassId) : null;
            float attackCooldown = data.GetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);

            CombatStats stats;
            if (ch != null)
            {
                stats = BuildStats(ch, cls, attackCooldown);
            }
            else
            {
                // Data-error defense: unresolvable CharacterId. Graceful minimal
                // stat set (spec §5) — same evade0/crit0/critMul1/fallback-range
                // shape as the missing-class branch, plus a non-lethal HP floor.
                // Always-on Warn (not verbose Log.Combat): an unresolvable
                // CharacterId is a data-integrity bug (bad save/CSV/genetics),
                // which must stay visible in release Player builds too.
                Log.Warn($"[Combat] CombatantFactory.Create: missing CharacterData for hero '{hero.HeroId}' " +
                    $"(CharacterId={hero.Genetic.CharacterId}) — data integrity error; using graceful fallback stats.");
                stats = new CombatStats(maxHp: 1f, attack: 0f, defense: 0f, moveSpeed: 0f,
                    attackRange: FallbackAttackRange, evadeChance: 0f, critChance: 0f, critMultiplier: 1f,
                    attackCooldown: attackCooldown);
            }

            // Name fallback chain (project precedent): hero DisplayName → CharData
            // DisplayName → HeroId. Never null — a null would surface in the 5단계
            // HP-bar/UI consumer.
            string displayName =
                !string.IsNullOrEmpty(hero.DisplayName) ? hero.DisplayName
                : !string.IsNullOrEmpty(ch?.DisplayName) ? ch.DisplayName
                : hero.HeroId;

            string classId = ch?.ClassId ?? string.Empty;
            (TacticSlot[] slots, HeroRoleAssignment role) = LoadAiData(data, classId);

            return new HeroCombatant
            {
                HeroId = hero.HeroId,
                TeamId = teamId,
                ClassId = classId,
                DisplayName = displayName,
                Stats = stats,
                CurrentHp = stats.MaxHp,
                Position = position,
                AttackCooldownRemaining = 0f,
                TacticSlots = slots,
                Role = role,
            };
        }

        /// <summary>
        /// Builds a HeroCombatant directly from a CharacterId, with no
        /// HeroInfo involved (match-flow spec §3.4) — enemy-preset combatants
        /// have no genetic/ownership identity, unlike player heroes. Shares
        /// BuildStats and the same graceful-fallback shape as Create() above
        /// (no duplication of the data-error defense).
        /// </summary>
        public static HeroCombatant CreateFromCharacter(IGameDataProvider data, int characterId, string combatantId, int teamId, SimVec2 pos)
        {
            CharacterData ch = data.GetCharacter(characterId);
            HeroClassData cls = ch != null ? data.GetHeroClass(ch.ClassId) : null;
            float attackCooldown = data.GetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);

            CombatStats stats;
            if (ch != null)
            {
                stats = BuildStats(ch, cls, attackCooldown);
            }
            else
            {
                // Data-error defense, same shape as Create()'s missing-hero branch:
                // an unresolvable CharacterId (e.g. bad EnemyPresetTable row) is a
                // data-integrity bug, so it stays an always-on Warn.
                Log.Warn($"[Combat] CombatantFactory.CreateFromCharacter: missing CharacterData for characterId={characterId} " +
                    $"(combatantId='{combatantId}') — data integrity error; using graceful fallback stats.");
                stats = new CombatStats(maxHp: 1f, attack: 0f, defense: 0f, moveSpeed: 0f,
                    attackRange: FallbackAttackRange, evadeChance: 0f, critChance: 0f, critMultiplier: 1f,
                    attackCooldown: attackCooldown);
            }

            string displayName = !string.IsNullOrEmpty(ch?.DisplayName) ? ch.DisplayName : combatantId;

            string classId = ch?.ClassId ?? string.Empty;
            (TacticSlot[] slots, HeroRoleAssignment role) = LoadAiData(data, classId);

            return new HeroCombatant
            {
                HeroId = combatantId,
                TeamId = teamId,
                ClassId = classId,
                DisplayName = displayName,
                Stats = stats,
                CurrentHp = stats.MaxHp,
                Position = pos,
                AttackCooldownRemaining = 0f,
                TacticSlots = slots,
                Role = role,
            };
        }
    }
}
