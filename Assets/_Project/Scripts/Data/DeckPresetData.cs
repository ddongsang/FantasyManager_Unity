using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    // Deck-preset DTOs (meta-ui spec §3.1). Engine-agnostic [Serializable]
    // POCOs persisted inside SaveData via JsonUtility. Combat enum columns
    // (role axes, condition target, team tactics) are kept as string — Data
    // cannot reference Combat (assembly layering, ADR 2026-09-11 /
    // EnemyPresetData precedent); Combat parses them at assembly time
    // (CombatantFactory.ResolveTacticSlots/ResolveRole).
    //
    // DeepCopy(): edit drafts and the stored copy must never share references
    // (spec §3.2) — DeckPresetService copies on both Get and Save.

    /// <summary>
    /// One editable tactic slot — mirrors DefaultTacticData's shape (spec
    /// §3.1). UtilityScore is not UI-editable: copied from the class default
    /// and preserved.
    /// </summary>
    [Serializable]
    public class TacticSlotData
    {
        public int SlotIndex;
        public int ConditionId;          // 0 = always
        public string ConditionTarget;   // TacticTarget enum name
        public int ConditionParam;       // HP = percent, Distance = meters (combat-ai §7.3)
        public int ActionId;
        public bool Enabled;
        public float UtilityScore;

        public TacticSlotData DeepCopy() => (TacticSlotData)MemberwiseClone(); // all value/immutable fields
    }

    /// <summary>
    /// One waypoint (map-terrain §2.3) — sim coordinates. Normalized at use time by
    /// Combat's WaypointRules (NaN dropped, first 2 kept, clamped, snapped off blocked cells).
    /// </summary>
    [Serializable]
    public class WaypointData
    {
        public float X;
        public float Y;

        public WaypointData()
        {
        }

        public WaypointData(float x, float y)
        {
            X = x;
            Y = y;
        }

        public WaypointData DeepCopy() => (WaypointData)MemberwiseClone(); // value fields only
    }

    /// <summary>
    /// One lineup hero: placement (2D sim coordinates — no height, spec §7.5)
    /// + 3-axis role + tactic slots (max 8) + waypoints (0–2, map-terrain §2.3).
    /// </summary>
    [Serializable]
    public class LineupEntryData
    {
        public string HeroId;
        public float PosX;               // sim units (PlayerZone X -1000..-200)
        public float PosY;               // sim units (PlayerZone Y -700..700)
        public string RolePosition;      // PositionBehavior enum name
        public string RoleTarget;        // TargetPriority enum name
        public string RoleReaction;      // ReactionPattern enum name
        public List<TacticSlotData> TacticSlots = new(); // max 8

        // map-terrain §2.3 — 0~2 points, order = ①, ②. Save schema stays 2: an old save reads this as
        // empty or null (no migration) — every reader treats null as empty.
        public List<WaypointData> Waypoints = new();

        public LineupEntryData DeepCopy()
        {
            var copy = (LineupEntryData)MemberwiseClone();
            copy.TacticSlots = new List<TacticSlotData>(TacticSlots?.Count ?? 0);
            if (TacticSlots != null)
            {
                foreach (TacticSlotData slot in TacticSlots)
                {
                    if (slot != null) copy.TacticSlots.Add(slot.DeepCopy());
                }
            }
            copy.Waypoints = new List<WaypointData>(Waypoints?.Count ?? 0); // null (old save) → empty
            if (Waypoints != null)
            {
                foreach (WaypointData wp in Waypoints)
                {
                    if (wp != null) copy.Waypoints.Add(wp.DeepCopy());
                }
            }
            return copy;
        }
    }

    /// <summary>
    /// One deck preset slot (spec §3.1) — lineup (max 5) + the two team tactics (team-tactics §2/§10).
    /// InUse=false marks an empty slot. An old save's TeamStance is ignored by JsonUtility (no field) and
    /// the missing tactic fields keep their initializers = the default tactics (no save-version bump, §10).
    /// </summary>
    [Serializable]
    public class DeckPresetData
    {
        // Default tactics (team-tactics §10, ✅ Q-A) — enum NAMES (Data cannot reference Combat's enums).
        public const string DefaultMoveTactic = "ForcedMarch";
        public const string DefaultOpTactic = "FocusFire";

        public bool InUse;
        public List<LineupEntryData> Heroes = new(); // max 5
        public string MoveTactic = DefaultMoveTactic; // MoveTactic enum name (기동 slot)
        public string OpTactic = DefaultOpTactic;     // OpTactic enum name (운영 slot)
        public string LeaderHeroId = string.Empty;    // deck-leader §5.1 — "" = first lineup hero (DeckLeaderRules.Resolve)

        public DeckPresetData DeepCopy()
        {
            var copy = (DeckPresetData)MemberwiseClone();
            copy.Heroes = new List<LineupEntryData>(Heroes?.Count ?? 0);
            if (Heroes != null)
            {
                foreach (LineupEntryData entry in Heroes)
                {
                    if (entry != null) copy.Heroes.Add(entry.DeepCopy());
                }
            }
            return copy;
        }
    }
}
