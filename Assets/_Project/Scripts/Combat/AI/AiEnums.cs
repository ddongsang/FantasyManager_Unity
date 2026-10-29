using System;
using FantasyManager.Core;

namespace FantasyManager.Combat
{
    // Combat-domain AI enums (combat-ai spec §2). Data-layer DTOs keep these
    // columns as string (Data cannot reference Combat's enums, ADR 2026-09-11);
    // Combat parses them at ASSEMBLY time (once, spec §2.1 / improvement I3) —
    // never inside the sim tick. Grouped one-file-per-domain (CLAUDE.md).
    // v2 additions noted inline; v1 unsupported values fall back to a safe
    // default at parse time.

    public enum ConditionCategory { None, HP, Distance }                    // v2: EnemyCount, EnemyClass

    public enum Comparator { None, LessThan, LessEqual, Equal, NotEqual, GreaterEqual, GreaterThan }

    public enum TacticTarget { Self, Ally, Enemy, AllAlly, AllEnemy }        // v1: Self/Ally/Enemy; All* -> null in ResolveTarget

    // skills §8.3: GeneticSkill / ClassSkill drive the matching skill slot (SkillTargeting.SlotTarget);
    // ActionExecutor resolves only Attack, so skill slots never become WeightedPick candidates (S2).
    public enum ActionCategory { None, Attack, GeneticSkill, ClassSkill }   // v2: Retreat, EquipmentSkill

    // Default (skills §8.3) = skill-only "the skill's natural target"; on an Attack slot it is treated as
    // None (+ assembly Warn in CombatantFactory.ResolveSlot). Appended LAST — ordinals unchanged.
    public enum TargetSelector { None, Nearest, LowestHP, HighestHP, Default } // v2: PriorityTargetClass, InRange

    public enum PositionBehavior { None, HoldLine, Advance, Flank, Retreat, Roam }

    public enum TargetPriority { None, Nearest, LowestHP, HighestHP, HighestThreat }

    public enum ReactionPattern { None, Independent, Protector, Assistant, Avenger, Opportunist }

    public enum CombatStance { Balanced, Defensive, Aggressive }            // §6.3 team instruction v1

    /// <summary>
    /// String -> enum parser (combat-ai spec §2.1). Assembly-time only —
    /// Enum.TryParse is reflection, so it must never run inside the sim tick
    /// (improvement I3). Empty/null (empty preset slot, "None" cell) returns
    /// the fallback silently; an unrecognized non-empty value is a CSV typo,
    /// so it warns (always-on tier) and falls back.
    /// </summary>
    public static class AiEnums
    {
        public static T ParseEnum<T>(string s, T fallback) where T : struct, Enum
        {
            if (string.IsNullOrEmpty(s)) return fallback;
            if (Enum.TryParse<T>(s, ignoreCase: true, out T v)) return v;
            Log.Warn($"[Combat] unknown {typeof(T).Name} '{s}' -> {fallback}");
            return fallback;
        }
    }
}
