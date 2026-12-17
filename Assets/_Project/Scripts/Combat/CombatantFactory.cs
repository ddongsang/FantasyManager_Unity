using System.Collections.Generic;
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
            DefaultHeroRoleData roleRow = !string.IsNullOrEmpty(classId) ? data.GetByKey<DefaultHeroRoleData>(classId) : null;
            HeroRoleAssignment role = roleRow != null
                ? ResolveRole(roleRow.Position, roleRow.Target, roleRow.Reaction, FallbackRole)
                : FallbackRole;

            DefaultTacticData[] rows = !string.IsNullOrEmpty(classId)
                ? data.GetDefaultTactics(classId)
                : System.Array.Empty<DefaultTacticData>();
            if (rows == null || rows.Length == 0)
            {
                return (System.Array.Empty<TacticSlot>(), role);
            }

            // (SlotIndex, Id) order — same tie-break as LineupDefaults.CreateDefault,
            // so the class-default and lineup paths agree by construction even if
            // the data has duplicate SlotIndex rows (meta-ui spec §3.3 parity).
            var ordered = (DefaultTacticData[])rows.Clone();
            System.Array.Sort(ordered, (a, b) =>
            {
                int bySlot = a.SlotIndex.CompareTo(b.SlotIndex);
                return bySlot != 0 ? bySlot : a.Id.CompareTo(b.Id);
            });

            var slots = new TacticSlot[ordered.Length];
            for (int i = 0; i < ordered.Length; i++)
            {
                DefaultTacticData row = ordered[i];
                slots[i] = ResolveSlot(data, row.SlotIndex, row.ConditionId, row.ConditionTarget, row.ConditionParam,
                    row.ActionId, row.bEnabled, row.UtilityScore);
            }

            return (slots, role);
        }

        /// <summary>
        /// Role used when a class has no DefaultHeroRoleTable row (and the
        /// per-axis fallback for the class-default path).
        /// </summary>
        public static HeroRoleAssignment FallbackRole =>
            new HeroRoleAssignment(PositionBehavior.HoldLine, TargetPriority.Nearest, ReactionPattern.Independent);

        /// <summary>
        /// Resolves player-edited tactic slot DTOs (meta-ui spec §3.1/§8.7) —
        /// the SAME per-slot resolution LoadAiData uses for the class-default
        /// rows (shared ResolveSlot), so a lineup entry copied from the class
        /// default resolves identically (LineupDefaults parity, spec §3.3).
        /// Null entries are skipped; result sorted by SlotIndex. Assembly-time
        /// only.
        /// </summary>
        public static TacticSlot[] ResolveTacticSlots(IGameDataProvider data, IReadOnlyList<TacticSlotData> slots)
        {
            if (slots == null || slots.Count == 0)
            {
                return System.Array.Empty<TacticSlot>();
            }

            // Stable order: (SlotIndex, then list position) — Array.Sort alone is unstable, so a
            // duplicate SlotIndex would otherwise order nondeterministically across runtimes (same
            // tie-break philosophy as LoadAiData's (SlotIndex, Id)). Assembly-time allocation only.
            var resolved = new List<(TacticSlot slot, int order)>(slots.Count);
            for (int i = 0; i < slots.Count; i++)
            {
                TacticSlotData s = slots[i];
                if (s == null) continue;
                resolved.Add((ResolveSlot(data, s.SlotIndex, s.ConditionId, s.ConditionTarget, s.ConditionParam,
                    s.ActionId, s.Enabled, s.UtilityScore), i));
            }
            resolved.Sort((a, b) =>
            {
                int bySlot = a.slot.SlotIndex.CompareTo(b.slot.SlotIndex);
                return bySlot != 0 ? bySlot : a.order.CompareTo(b.order);
            });

            var result = new TacticSlot[resolved.Count];
            for (int i = 0; i < result.Length; i++) result[i] = resolved[i].slot;
            return result;
        }

        /// <summary>
        /// Parses the 3 role axes from enum-name strings (combat-ai §2.1).
        /// Per-axis fallback: an empty axis silently takes the fallback axis; an
        /// unrecognized name warns (AiEnums.ParseEnum) and takes the fallback
        /// axis. Shared by the class-default path (fallback = FallbackRole) and
        /// lineup overrides (fallback = the hero's class-default role).
        /// </summary>
        public static HeroRoleAssignment ResolveRole(string position, string target, string reaction,
            HeroRoleAssignment fallback)
        {
            return new HeroRoleAssignment(
                AiEnums.ParseEnum(position, fallback.Position),
                AiEnums.ParseEnum(target, fallback.Target),
                AiEnums.ParseEnum(reaction, fallback.Reaction));
        }

        // Single per-slot resolution (improvement I3 — enums baked once at
        // assembly). ConditionId 0 = "always" — no condition row to resolve
        // (skip the lookup so it doesn't warn on the common default slot).
        // ActionId 0 = "none" (padded empty slot, meta-ui §8.4) — likewise no
        // lookup: ActionCategory stays None, so ActionExecutor returns no target
        // and BehaviorEvaluator never adds a candidate (no weight, no RNG draw).
        private static TacticSlot ResolveSlot(IGameDataProvider data, int slotIndex, int conditionId,
            string conditionTarget, int conditionParam, int actionId, bool enabled, float utilityScore)
        {
            TacticConditionData cond = conditionId != 0 ? data.GetById<TacticConditionData>(conditionId) : null;
            TacticActionData act = actionId != 0 ? data.GetById<TacticActionData>(actionId) : null;

            ActionCategory category = AiEnums.ParseEnum(act?.Category, ActionCategory.None);
            TargetSelector selector = AiEnums.ParseEnum(act?.TargetSelector, TargetSelector.None);
            if (category == ActionCategory.Attack && selector == TargetSelector.Default)
            {
                // skills §8.3: Default is a skill-only selector — on an Attack slot it means None.
                Log.Warn($"[Combat] tactic action Id={actionId}: TargetSelector 'Default' is skill-only — treated as None on an Attack slot.");
                selector = TargetSelector.None;
            }
            else if ((category == ActionCategory.GeneticSkill || category == ActionCategory.ClassSkill)
                     && selector != TargetSelector.Default && selector != TargetSelector.LowestHP
                     && selector != TargetSelector.Nearest)
            {
                // skills §8.3 selector table covers only Default / LowestHP / Nearest — anything else never
                // yields a target (SkillTargeting.ResolveSelector → null), i.e. the slot is inert.
                Log.Warn($"[Combat] tactic action Id={actionId}: {category} with TargetSelector '{selector}' is unsupported " +
                    "(skills use Default / LowestHP / Nearest) — this slot never casts.");
            }

            return new TacticSlot
            {
                SlotIndex = slotIndex,
                ConditionId = conditionId,
                ConditionCategory = AiEnums.ParseEnum(cond?.Category, ConditionCategory.None),
                ConditionComparator = AiEnums.ParseEnum(cond?.Comparator, Comparator.None),
                ConditionTarget = AiEnums.ParseEnum(conditionTarget, TacticTarget.Self),
                ConditionParam = conditionParam,
                ActionId = actionId,
                ActionCategory = category,
                ActionSelector = selector,
                Enabled = enabled,
                UtilityScore = utilityScore,
            };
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
                attackCooldown: attackCooldown,
                projectileSpeed: SanitizeProjectileSpeed(cls));
        }

        /// <summary>
        /// hero-roster §12.3 — the personality stat pair on a BuildStats result, once at assembly: HP / attack / defense /
        /// move speed each (float)(base × mul) (PersonalityRules.ApplyStatMul; mul 1 → the base untouched). Team-tactic
        /// and leader factors multiply on top later. null profile → <paramref name="stats"/> unchanged.
        /// </summary>
        public static CombatStats ApplyPersonalityStats(in CombatStats stats, PersonalityProfile profile)
        {
            if (profile == null) return stats;
            // The profile's multipliers are already sanitized (catalog Warn) → replaced is always false here.
            return new CombatStats(
                maxHp: PersonalityRules.ApplyStatMul(stats.MaxHp, profile.HpMul, out _),
                attack: PersonalityRules.ApplyStatMul(stats.Attack, profile.AttackMul, out _),
                defense: PersonalityRules.ApplyStatMul(stats.Defense, profile.DefenseMul, out _),
                moveSpeed: PersonalityRules.ApplyStatMul(stats.MoveSpeed, profile.SpeedMul, out _),
                attackRange: stats.AttackRange,
                evadeChance: stats.EvadeChance,
                critChance: stats.CritChance,
                critMultiplier: stats.CritMultiplier,
                attackCooldown: stats.AttackCooldown,
                projectileSpeed: stats.ProjectileSpeed);
        }

        // combat-projectile §2: missing class = 0 (melee), same graceful-fallback rule as evade0/crit0.
        // Negative (bad/unsanitized data — the importer already Errors + writes 0) or NaN also floors to
        // 0 so CombatStats.ProjectileSpeed is always >= 0.
        private static float SanitizeProjectileSpeed(HeroClassData cls) =>
            cls != null && cls.ProjectileSpeed > 0f ? cls.ProjectileSpeed : 0f;

        /// <summary>
        /// Player hero → combatant. <paramref name="skills"/> (skills §3.4): genetic slot = the hero's
        /// expressed basic skill, class slot = HeroClassData.ClassSkillId. null (old callers / tests) → both
        /// slots empty → exactly the pre-skill behavior (the §14.1 bit-identity basis).
        /// <paramref name="leaderTraits"/> (deck-leader §6.1): LeaderTrait = the hero's ExpressedLeaderTrait from the
        /// per-match catalog; null (old callers / tests) → no leader trait → no leader effect (bit-identical).
        /// <paramref name="personalities"/> (hero-roster §12.3): profile = the expressed personality with its count in the
        /// PersonalityPool; null catalog / unknown Id → no profile → bit-identical.
        /// </summary>
        public static HeroCombatant Create(IGameDataProvider data, HeroInfo hero, int teamId, SimVec2 position,
            SkillCatalog skills = null, LeaderTraitCatalog leaderTraits = null, PersonalityCatalog personalities = null)
        {
            CharacterData ch = data.GetById<CharacterData>(hero.Genetic.CharacterId);
            HeroClassData cls = ch != null ? data.GetByKey<HeroClassData>(ch.ClassId) : null;
            float attackCooldown = data.GetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);

            int expressedPersonality = hero.Genetic.ExpressedPersonality;
            PersonalityProfile personality = personalities?.CreateProfile(expressedPersonality,
                hero.Genetic.PersonalityPool?.GetCount(expressedPersonality) ?? 0, hero.HeroId);

            CombatStats stats;
            if (ch != null)
            {
                stats = ApplyPersonalityStats(BuildStats(ch, cls, attackCooldown), personality);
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
                    attackCooldown: attackCooldown, projectileSpeed: 0f); // melee fallback (combat-projectile §2)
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

            var combatant = new HeroCombatant
            {
                HeroId = hero.HeroId,
                TeamId = teamId,
                ClassId = classId,
                DisplayName = displayName,
                CharacterId = hero.Genetic.CharacterId, // kept on the fallback path too (hero-visuals §5.1)
                PersonalityId = hero.Genetic.ExpressedPersonality, // hero-roster §10.4 — player + enemy-deck snapshot
                Stats = stats,
                CurrentHp = stats.MaxHp,
                Position = position,
                AttackCooldownRemaining = 0f,
                TacticSlots = slots,
                Role = role,
            };
            AttachSkills(combatant, skills, hero.Genetic.ExpressedBasicSkill, cls);
            combatant.LeaderTrait = leaderTraits?.Find(hero.Genetic.ExpressedLeaderTrait); // deck-leader §6.1 — every hero
            combatant.Personality = personality; // hero-roster §12.3
            return combatant;
        }

        // skills §3.4 — both slots from the shared per-match catalog, then the per-slot auto flag. Callers that
        // later replace TacticSlots (MatchAssembler lineup / TacticEdit) recompute it again.
        private static void AttachSkills(HeroCombatant combatant, SkillCatalog skills, int geneticSkillId, HeroClassData cls)
        {
            combatant.Skills[HeroCombatant.GeneticSkillIndex].Def = skills?.Find(geneticSkillId);
            combatant.Skills[HeroCombatant.ClassSkillIndex].Def = skills?.Find(cls?.ClassSkillId ?? 0);
            combatant.RecomputeSkillAuto();
            ReportIgnoredSkillSlots(combatant);
        }

        /// <summary>
        /// skills §8.3 — a GeneticSkill / ClassSkill tactic slot whose skill slot is empty (e.g. missing class
        /// skill data) is simply ignored by the sim; reported once per assembly as Info (no Warn). Called at
        /// attach time and by MatchAssembler when a lineup replaces the slots — NOT on TacticEdit.
        /// </summary>
        public static void ReportIgnoredSkillSlots(HeroCombatant combatant)
        {
            SkillState[] skills = combatant.Skills;
            for (int i = 0; i < skills.Length; i++)
            {
                SkillState s = skills[i];
                if (s.Def == null && combatant.HasTacticSlotOf(s.Category))
                {
                    Log.Info($"[Combat] {combatant.HeroId}: {s.Category} tactic slot ignored — no {s.Kind} skill equipped.");
                }
            }
        }

        /// <summary>
        /// Builds a HeroCombatant directly from a CharacterId, with no
        /// HeroInfo involved (match-flow spec §3.4) — used only by the mirror
        /// fallback enemy (MatchAssembler.BuildMirrorFallback); enemy decks are
        /// HeroInfo snapshots and go through Create (map-terrain §10.2). Shares
        /// BuildStats and the same graceful-fallback shape as Create() above
        /// (no duplication of the data-error defense).
        /// </summary>
        public static HeroCombatant CreateFromCharacter(IGameDataProvider data, int characterId, string combatantId, int teamId, SimVec2 pos,
            SkillCatalog skills = null, LeaderTraitCatalog leaderTraits = null, PersonalityCatalog personalities = null)
        {
            CharacterData ch = data.GetById<CharacterData>(characterId);
            HeroClassData cls = ch != null ? data.GetByKey<HeroClassData>(ch.ClassId) : null;
            float attackCooldown = data.GetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);

            // hero-roster §12.1.3 — a mirror hero has no pool: its initial personality counts as MirrorAlleleCount (2).
            PersonalityProfile personality = personalities?.CreateProfile(ch?.InitialPersonalityId ?? 0,
                PersonalityRules.MirrorAlleleCount, combatantId);

            CombatStats stats;
            if (ch != null)
            {
                stats = ApplyPersonalityStats(BuildStats(ch, cls, attackCooldown), personality);
            }
            else
            {
                // Data-error defense, same shape as Create()'s missing-hero branch:
                // an unresolvable CharacterId (e.g. a bad mirror-fallback hero) is a
                // data-integrity bug, so it stays an always-on Warn.
                Log.Warn($"[Combat] CombatantFactory.CreateFromCharacter: missing CharacterData for characterId={characterId} " +
                    $"(combatantId='{combatantId}') — data integrity error; using graceful fallback stats.");
                stats = new CombatStats(maxHp: 1f, attack: 0f, defense: 0f, moveSpeed: 0f,
                    attackRange: FallbackAttackRange, evadeChance: 0f, critChance: 0f, critMultiplier: 1f,
                    attackCooldown: attackCooldown, projectileSpeed: 0f); // melee fallback (combat-projectile §2)
            }

            string displayName = !string.IsNullOrEmpty(ch?.DisplayName) ? ch.DisplayName : combatantId;

            string classId = ch?.ClassId ?? string.Empty;
            (TacticSlot[] slots, HeroRoleAssignment role) = LoadAiData(data, classId);

            var combatant = new HeroCombatant
            {
                HeroId = combatantId,
                TeamId = teamId,
                ClassId = classId,
                DisplayName = displayName,
                CharacterId = characterId, // kept on the fallback path too (hero-visuals §5.1)
                PersonalityId = ch?.InitialPersonalityId ?? 0, // hero-roster §10.4 — mirror = the character's initial personality
                Stats = stats,
                CurrentHp = stats.MaxHp,
                Position = pos,
                AttackCooldownRemaining = 0f,
                TacticSlots = slots,
                Role = role,
            };
            // skills §3.4 — mirror heroes carry both skills too: genetic = the character's initial skill.
            AttachSkills(combatant, skills, ch?.InitialBasicSkillId ?? 0, cls);
            // deck-leader §6.1 — mirror heroes lead with the character's initial leader trait.
            combatant.LeaderTrait = leaderTraits?.Find(ch?.InitialLeaderTraitId ?? 0);
            combatant.Personality = personality; // hero-roster §12.3
            return combatant;
        }
    }
}
