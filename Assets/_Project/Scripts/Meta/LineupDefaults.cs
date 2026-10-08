using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Meta
{
    /// <summary>
    /// Default lineup-entry construction (meta-ui spec §3.3). Pure static,
    /// locator-free, UnityEngine-free. Copies class-default rows as raw strings
    /// (no Combat enum parsing — Meta does not reference Combat); Combat
    /// resolves them at assembly via CombatantFactory.ResolveTacticSlots /
    /// ResolveRole, which share LoadAiData's code so a default entry resolves
    /// identically to the class-default path (pinned by tests).
    /// </summary>
    public static class LineupDefaults
    {
        public const int MaxLineupSize = 5;   // design §2 — 5 heroes per match
        public const int MaxTacticSlots = 8;  // spec §3.1

        /// <summary>
        /// UtilityScore of a padded EMPTY slot. The slot is inert in the sim
        /// regardless of this value — ActionId 0 resolves to ActionCategory.None,
        /// so ActionExecutor yields no target and BehaviorEvaluator never adds a
        /// candidate (no weight, no RNG draw). It only matters once the player
        /// assigns an action: 1.0 = a neutral utility (the CSV's common default).
        /// </summary>
        public const float EmptySlotUtility = 1f;

        /// <summary>
        /// Class-default entry for a hero at (x, y): DefaultTacticTable rows
        /// (SlotIndex ascending, max 8) + DefaultHeroRoleTable axes, copied as
        /// strings, then PADDED to 8 slots with inert empty slots (meta-ui §8.4,
        /// UE match-ui §12.7). Unresolvable character/class -> 8 empty slots +
        /// empty role strings (Combat then applies its fallback role, same as
        /// LoadAiData). The non-empty prefix resolves identically to LoadAiData.
        /// </summary>
        public static LineupEntryData CreateDefault(IGameDataProvider data, HeroInfo hero, float x, float y)
        {
            LineupEntryData entry = CreateClassRows(data, hero, x, y);
            if (hero != null) PadTacticSlots(entry);
            return entry;
        }

        /// <summary>
        /// Pads an entry's tactic slots to MaxTacticSlots with inert empty slots
        /// (ConditionId 0 / ActionId 0 / Enabled FALSE / ConditionTarget Self /
        /// UtilityScore EmptySlotUtility). New slots continue after the highest
        /// existing SlotIndex. Used at creation and when loading a pre-padding
        /// preset (FormationDraft.Load). Returns true if anything was added.
        /// </summary>
        public static bool PadTacticSlots(LineupEntryData entry)
        {
            if (entry == null) return false;
            entry.TacticSlots ??= new List<TacticSlotData>();
            if (entry.TacticSlots.Count >= MaxTacticSlots) return false;

            int next = 0;
            for (int i = 0; i < entry.TacticSlots.Count; i++)
            {
                TacticSlotData s = entry.TacticSlots[i];
                if (s != null && s.SlotIndex + 1 > next) next = s.SlotIndex + 1;
            }
            while (entry.TacticSlots.Count < MaxTacticSlots)
            {
                entry.TacticSlots.Add(CreateEmptySlot(next++));
            }
            return true;
        }

        /// <summary>
        /// An empty slot is DISABLED (user decision 2026-10-08, overrides the UE "empty slot
        /// bEnabled true" detail): the toggle shows it is off. The popup auto-enables it when
        /// an action is picked and auto-disables it when the action goes back to 없음; manual
        /// toggling stays free. Sim-neutral either way (disabled and action-less slots are both
        /// skipped by BehaviorEvaluator, no RNG draw).
        /// </summary>
        public static TacticSlotData CreateEmptySlot(int slotIndex) => new TacticSlotData
        {
            SlotIndex = slotIndex,
            ConditionId = 0,
            ConditionTarget = "Self",
            ConditionParam = 0,
            ActionId = 0,
            Enabled = false,
            UtilityScore = EmptySlotUtility,
        };

        /// <summary>
        /// Stored-preset normalisation: an action-less slot must not be enabled (older saves were
        /// padded with Enabled true). Returns how many slots changed. Not an edit (no dirty).
        /// </summary>
        public static int NormalizeEmptySlots(LineupEntryData entry)
        {
            if (entry?.TacticSlots == null) return 0;
            int changed = 0;
            foreach (TacticSlotData s in entry.TacticSlots)
            {
                if (s == null || s.ActionId != 0 || !s.Enabled) continue;
                s.Enabled = false;
                changed++;
            }
            return changed;
        }

        /// <summary>
        /// The hero's class-default tactic rows (sorted, max 8) WITHOUT padding — the same rows
        /// CreateDefault copies. Used to seed a loaded entry whose slot list is empty (spec §8.7:
        /// an empty list means "class default"). Unknown hero/class → empty list.
        /// </summary>
        public static List<TacticSlotData> ClassDefaultSlots(IGameDataProvider data, HeroInfo hero)
        {
            if (data == null || hero == null) return new List<TacticSlotData>();
            return CreateClassRows(data, hero, 0f, 0f).TacticSlots;
        }

        /// <summary>An empty (inert) slot: no condition, no action.</summary>
        public static bool IsEmptySlot(TacticSlotData s) => s != null && s.ConditionId == 0 && s.ActionId == 0;

        private static LineupEntryData CreateClassRows(IGameDataProvider data, HeroInfo hero, float x, float y)
        {
            var entry = new LineupEntryData
            {
                HeroId = hero?.HeroId,
                PosX = x,
                PosY = y,
            };
            if (hero == null) return entry;

            CharacterData ch = data.GetById<CharacterData>(hero.Genetic.CharacterId);
            string classId = ch?.ClassId;
            if (string.IsNullOrEmpty(classId)) return entry;

            DefaultHeroRoleData roleRow = data.GetByKey<DefaultHeroRoleData>(classId);
            if (roleRow != null)
            {
                entry.RolePosition = roleRow.Position;
                entry.RoleTarget = roleRow.Target;
                entry.RoleReaction = roleRow.Reaction;
            }

            DefaultTacticData[] rows = data.GetDefaultTactics(classId);
            if (rows == null || rows.Length == 0) return entry;

            var sorted = new List<DefaultTacticData>(rows.Length);
            foreach (DefaultTacticData row in rows)
            {
                if (row != null) sorted.Add(row);
            }
            // Stable tie-break on Id so duplicate SlotIndex rows copy in a fixed order.
            sorted.Sort((a, b) =>
            {
                int bySlot = a.SlotIndex.CompareTo(b.SlotIndex);
                return bySlot != 0 ? bySlot : a.Id.CompareTo(b.Id);
            });

            if (sorted.Count > MaxTacticSlots)
            {
                Log.Warn($"LineupDefaults.CreateDefault: class '{classId}' has {sorted.Count} default tactic rows; " +
                    $"only the first {MaxTacticSlots} are copied.");
            }

            int count = Math.Min(sorted.Count, MaxTacticSlots);
            for (int i = 0; i < count; i++)
            {
                DefaultTacticData row = sorted[i];
                entry.TacticSlots.Add(new TacticSlotData
                {
                    SlotIndex = row.SlotIndex,
                    ConditionId = row.ConditionId,
                    ConditionTarget = row.ConditionTarget,
                    ConditionParam = row.ConditionParam,
                    ActionId = row.ActionId,
                    Enabled = row.bEnabled,
                    UtilityScore = row.UtilityScore,
                });
            }
            return entry;
        }

        /// <summary>
        /// Auto lineup (spec §3.3): the collection's first MaxLineupSize heroes in
        /// the deterministic GetAll order (§3.4), placed exactly like the
        /// pre-8단계 MatchAssembler code placement — a vertical evenly spaced line
        /// at the zone's front edge (XMax, nearest the opposing side).
        /// </summary>
        public static List<LineupEntryData> AutoFill(IGameDataProvider data, IHeroCollection heroes)
        {
            IReadOnlyList<HeroInfo> all = heroes != null ? heroes.GetAll() : Array.Empty<HeroInfo>();
            int count = Math.Min(all.Count, MaxLineupSize);
            PlayerZone zone = PlayerZone.FromData(data);

            var lineup = new List<LineupEntryData>(count);
            for (int i = 0; i < count; i++)
            {
                lineup.Add(CreateDefault(data, all[i], zone.XMax, zone.EvenlySpacedY(i, count)));
            }
            return lineup;
        }

        /// <summary>
        /// Default position for a hero added from the list (spec §3.3/§8.3):
        /// the first of MaxLineupSize evenly spaced slots on the zone's front
        /// edge that no existing entry occupies. A slot counts as occupied when
        /// an entry lies strictly within half the slot spacing of it, so each
        /// entry blocks at most one slot — with fewer than MaxLineupSize
        /// entries a free slot always exists. All occupied -> slot 0.
        /// Returns sim coordinates (engine-free tuple; spec wording said Vector2).
        /// </summary>
        public static (float x, float y) NextFreeSlot(PlayerZone zone, IReadOnlyList<LineupEntryData> existing)
        {
            float x = zone.XMax;
            float spacing = Math.Abs(zone.YMax - zone.YMin) / (MaxLineupSize - 1);
            float radius = spacing * 0.5f;
            float radiusSqr = radius * radius;

            for (int i = 0; i < MaxLineupSize; i++)
            {
                float y = zone.EvenlySpacedY(i, MaxLineupSize);
                if (!IsOccupied(x, y, radiusSqr, existing))
                {
                    return (x, y);
                }
            }
            return (x, zone.EvenlySpacedY(0, MaxLineupSize));
        }

        private static bool IsOccupied(float x, float y, float radiusSqr, IReadOnlyList<LineupEntryData> existing)
        {
            if (existing == null) return false;
            for (int i = 0; i < existing.Count; i++)
            {
                LineupEntryData e = existing[i];
                if (e == null) continue;
                float dx = e.PosX - x;
                float dy = e.PosY - y;
                if (dx * dx + dy * dy < radiusSqr) return true;
            }
            return false;
        }
    }
}
