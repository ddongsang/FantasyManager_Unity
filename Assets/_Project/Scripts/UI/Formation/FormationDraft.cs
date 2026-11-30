using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Meta;

namespace FantasyManager.UI
{
    /// <summary>
    /// The preset being edited (meta-ui spec §8.2) — always a DEEP COPY of the
    /// source, so edits never touch the stored preset / live combatants. Plain
    /// C#, unit-tested. IsDirty is the coarse flag (any successful edit sets
    /// it; reverting by hand does not clear it — ⏸ spec §17); Load and
    /// MarkClean clear it.
    /// </summary>
    public sealed class FormationDraft
    {
        public const int MaxHeroes = LineupDefaults.MaxLineupSize;

        private DeckPresetData _preset = new();

        public FormationDraft() { }

        public FormationDraft(DeckPresetData source) => Load(source);

        public bool IsDirty { get; private set; }
        public int Count => _preset.Heroes.Count;
        public bool IsFull => Count >= MaxHeroes;
        public IReadOnlyList<LineupEntryData> Heroes => _preset.Heroes;
        public string MoveTactic => _preset.MoveTactic;   // team-tactics §8.5 — MoveTactic enum NAME
        public string OpTactic => _preset.OpTactic;       // OpTactic enum NAME

        /// <summary>
        /// Deep-copies <paramref name="source"/> (null = empty preset). Entries
        /// whose hero no longer exists (<paramref name="heroExists"/> false) or
        /// duplicate/blank ids are skipped with a Warn (spec §3.2). Clears dirty.
        /// Slot lists are padded to 8 (spec §8.4); an entry with NO slots means "class
        /// default" (§8.7), so it is first seeded with <paramref name="classDefaultSlots"/>
        /// (heroId → the class rows, unpadded) — otherwise the hero would silently lose its
        /// class tactics to 8 inert slots. Null delegate = pad only.
        /// </summary>
        public void Load(DeckPresetData source, Func<string, bool> heroExists = null,
            Func<string, IReadOnlyList<TacticSlotData>> classDefaultSlots = null)
        {
            DeckPresetData copy = source != null ? source.DeepCopy() : new DeckPresetData();
            copy.Heroes ??= new List<LineupEntryData>();

            var kept = new List<LineupEntryData>(copy.Heroes.Count);
            foreach (LineupEntryData e in copy.Heroes)
            {
                if (e == null || string.IsNullOrEmpty(e.HeroId)) continue;
                if (heroExists != null && !heroExists(e.HeroId))
                {
                    Log.Warn($"FormationDraft.Load: hero '{e.HeroId}' is no longer in the collection; skipped.");
                    continue;
                }
                if (IndexOf(kept, e.HeroId) >= 0)
                {
                    Log.Warn($"FormationDraft.Load: duplicate hero '{e.HeroId}' skipped.");
                    continue;
                }
                if (kept.Count >= MaxHeroes)
                {
                    Log.Warn($"FormationDraft.Load: more than {MaxHeroes} heroes; '{e.HeroId}' skipped.");
                    continue;
                }
                SeedClassDefaults(e, classDefaultSlots);
                LineupDefaults.PadTacticSlots(e); // pre-padding presets (2 rows) → 8 rows (spec §8.4); not dirty
                LineupDefaults.NormalizeEmptySlots(e); // ActionId 0 + Enabled true → Enabled false (2026-10-08); not dirty
                kept.Add(e);
            }
            copy.Heroes = kept;
            // team-tactics §10 — an old save (TeamStance only) or a blank cell reads as the default tactics; not dirty.
            if (string.IsNullOrEmpty(copy.MoveTactic)) copy.MoveTactic = DeckPresetData.DefaultMoveTactic;
            if (string.IsNullOrEmpty(copy.OpTactic)) copy.OpTactic = DeckPresetData.DefaultOpTactic;

            _preset = copy;
            IsDirty = false;
        }

        private static void SeedClassDefaults(LineupEntryData e, Func<string, IReadOnlyList<TacticSlotData>> classDefaultSlots)
        {
            e.TacticSlots ??= new List<TacticSlotData>();
            if (e.TacticSlots.Count > 0 || classDefaultSlots == null) return;

            IReadOnlyList<TacticSlotData> rows = classDefaultSlots(e.HeroId);
            if (rows == null) return;
            for (int i = 0; i < rows.Count && e.TacticSlots.Count < LineupDefaults.MaxTacticSlots; i++)
            {
                if (rows[i] != null) e.TacticSlots.Add(rows[i].DeepCopy()); // never share the provider's rows
            }
        }

        /// <summary>Deep copy for IDeckPresets.Save / StartBattle / ApplyPlayerTactics (draft stays private).</summary>
        public DeckPresetData ToPreset() => _preset.DeepCopy();

        public void MarkClean() => IsDirty = false;

        public bool Contains(string heroId) => IndexOf(_preset.Heroes, heroId) >= 0;

        public LineupEntryData Find(string heroId)
        {
            int i = IndexOf(_preset.Heroes, heroId);
            return i >= 0 ? _preset.Heroes[i] : null;
        }

        /// <summary>
        /// Adds a hero with class defaults (LineupDefaults.CreateDefault) at the
        /// drop position (x, y), clamped into <paramref name="zone"/> as a safety net (the screen
        /// already rejects out-of-zone drops and resolves overlap, meta-ui §8.3) — list→field
        /// drag placement (spec §8.3, user decision 2026-10-07; tap-to-add at
        /// NextFreeSlot was removed). null = rejected (null hero, duplicate, or full).
        /// </summary>
        public LineupEntryData Add(IGameDataProvider data, HeroInfo hero, float x, float y, PlayerZone zone)
        {
            if (hero == null || string.IsNullOrEmpty(hero.HeroId)) return null;
            if (Contains(hero.HeroId) || IsFull) return null;

            LineupEntryData entry = LineupDefaults.CreateDefault(data, hero, zone.ClampX(x), zone.ClampY(y));
            _preset.Heroes.Add(entry);
            IsDirty = true;
            return entry;
        }

        public bool Remove(string heroId) => Remove(heroId, out _);

        /// <summary>
        /// Removes a hero. When it was the effective leader (deck-leader §5.3) the draft's LeaderHeroId is rewritten to the
        /// new effective leader on the spot (the new first hero; "" for an empty lineup) and
        /// <paramref name="newLeaderId"/> reports it (null = the leader did not change / no hero left to take over).
        /// </summary>
        public bool Remove(string heroId, out string newLeaderId)
        {
            newLeaderId = null;
            int i = IndexOf(_preset.Heroes, heroId);
            if (i < 0) return false;
            string before = EffectiveLeaderId;
            _preset.Heroes.RemoveAt(i);
            IsDirty = true;
            if (before == heroId)
            {
                string after = EffectiveLeaderId;
                _preset.LeaderHeroId = after ?? string.Empty;
                newLeaderId = after;
            }
            return true;
        }

        /// <summary>The stored designation (may be "" = first hero, or stale). Use <see cref="EffectiveLeaderId"/> for display.</summary>
        public string LeaderHeroId => _preset.LeaderHeroId;

        /// <summary>The leader the chip shows: DeckLeaderRules.Resolve over the lineup order (deck-leader §5.2). null = empty lineup.</summary>
        public string EffectiveLeaderId => TacticBarRules.LeaderHeroId(_preset.Heroes, _preset.LeaderHeroId);

        /// <summary>
        /// "리더로 지정" (deck-leader §8.1): the hero must be in the lineup and not already the effective leader.
        /// Stores the id + dirty; false = no change.
        /// </summary>
        public bool SetLeader(string heroId)
        {
            if (string.IsNullOrEmpty(heroId) || !Contains(heroId) || heroId == EffectiveLeaderId) return false;
            _preset.LeaderHeroId = heroId;
            IsDirty = true;
            return true;
        }

        public bool Move(string heroId, float x, float y)
        {
            LineupEntryData e = Find(heroId);
            if (e == null) return false;
            e.PosX = x;
            e.PosY = y;
            IsDirty = true;
            return true;
        }

        // ── Waypoints (map-terrain §2.3 / §7.2) ──────────────────────────
        // Sim coordinates, already snapped by WaypointRules.Normalize at the call site (FormationScreen, §4.3).
        // Every successful edit marks the draft dirty (DeckEdit unsaved marker; TacticEdit forwards the copy at once).

        public const int MaxWaypoints = FantasyManager.Combat.RoutePoints.Capacity;

        /// <summary>Waypoints of a lineup hero in order ①, ②; null = hero not in the lineup. Read-only view.</summary>
        public IReadOnlyList<WaypointData> WaypointsOf(string heroId) => Find(heroId)?.Waypoints;

        public int WaypointCountOf(string heroId) => Find(heroId)?.Waypoints?.Count ?? 0;

        /// <summary>Appends a waypoint. false = hero not in the lineup or already at <see cref="MaxWaypoints"/> (no change).</summary>
        public bool AddWaypoint(string heroId, float x, float y)
        {
            LineupEntryData e = Find(heroId);
            if (e == null) return false;
            e.Waypoints ??= new List<WaypointData>(); // old save → empty list
            if (e.Waypoints.Count >= MaxWaypoints) return false;
            e.Waypoints.Add(new WaypointData(x, y));
            IsDirty = true;
            return true;
        }

        /// <summary>Replaces waypoint <paramref name="index"/>. false = hero / index unknown (no change).</summary>
        public bool MoveWaypoint(string heroId, int index, float x, float y)
        {
            LineupEntryData e = Find(heroId);
            if (e?.Waypoints == null || index < 0 || index >= e.Waypoints.Count) return false;
            e.Waypoints[index] = new WaypointData(x, y);
            IsDirty = true;
            return true;
        }

        /// <summary>Deletes waypoint <paramref name="index"/>; a later point shifts down (② becomes ①). false = unknown (no change).</summary>
        public bool RemoveWaypoint(string heroId, int index)
        {
            LineupEntryData e = Find(heroId);
            if (e?.Waypoints == null || index < 0 || index >= e.Waypoints.Count) return false;
            e.Waypoints.RemoveAt(index);
            IsDirty = true;
            return true;
        }

        /// <summary>Deletes every waypoint of the hero. false = hero unknown or already empty (no change, not dirty).</summary>
        public bool ClearWaypoints(string heroId)
        {
            LineupEntryData e = Find(heroId);
            if (e?.Waypoints == null || e.Waypoints.Count == 0) return false;
            e.Waypoints.Clear();
            IsDirty = true;
            return true;
        }

        /// <summary>value = Combat enum NAME (PositionBehavior / TargetPriority / ReactionPattern).</summary>
        public bool SetRole(string heroId, RoleAxis axis, string value)
        {
            LineupEntryData e = Find(heroId);
            if (e == null) return false;
            switch (axis)
            {
                case RoleAxis.Position: e.RolePosition = value; break;
                case RoleAxis.Target: e.RoleTarget = value; break;
                case RoleAxis.Reaction: e.RoleReaction = value; break;
                default: return false;
            }
            IsDirty = true;
            return true;
        }

        // Tactic slot edits — slotPosition = index into the entry's TacticSlots
        // list (UI row order), not TacticSlotData.SlotIndex. UtilityScore is
        // never edited (spec §3.1).
        public bool SetSlotEnabled(string heroId, int slotPosition, bool enabled) =>
            EditSlot(heroId, slotPosition, s => s.Enabled = enabled);

        public bool SetSlotCondition(string heroId, int slotPosition, int conditionId) =>
            EditSlot(heroId, slotPosition, s => s.ConditionId = conditionId);

        public bool SetSlotTarget(string heroId, int slotPosition, string conditionTarget) =>
            EditSlot(heroId, slotPosition, s => s.ConditionTarget = conditionTarget);

        public bool SetSlotParam(string heroId, int slotPosition, int conditionParam) =>
            EditSlot(heroId, slotPosition, s => s.ConditionParam = conditionParam);

        public bool SetSlotAction(string heroId, int slotPosition, int actionId) =>
            EditSlot(heroId, slotPosition, s => s.ActionId = actionId);

        /// <summary>
        /// ▲▼ priority change (spec §8.4): swap the slot at <paramref name="slotPosition"/>
        /// with its neighbour (direction -1 = up, +1 = down), then renumber SlotIndex
        /// 0..n-1 in list order (slot weight depends on SlotIndex — the intended effect).
        /// Out of range / edge = false, no change.
        /// </summary>
        public bool MoveSlot(string heroId, int slotPosition, int direction)
        {
            LineupEntryData e = Find(heroId);
            if (e?.TacticSlots == null || (direction != -1 && direction != 1)) return false;
            int other = slotPosition + direction;
            if (slotPosition < 0 || slotPosition >= e.TacticSlots.Count || other < 0 || other >= e.TacticSlots.Count)
            {
                return false;
            }

            (e.TacticSlots[slotPosition], e.TacticSlots[other]) = (e.TacticSlots[other], e.TacticSlots[slotPosition]);
            for (int i = 0; i < e.TacticSlots.Count; i++)
            {
                if (e.TacticSlots[i] != null) e.TacticSlots[i].SlotIndex = i;
            }
            IsDirty = true;
            return true;
        }

        /// <summary>
        /// 기동 slot (team-tactics §8.5): value = MoveTactic enum NAME (TeamInstructionTable Value). Empty → rejected
        /// (false). Same value → false, no change. Otherwise stored + dirty (true).
        /// </summary>
        public bool SetMoveTactic(string value)
        {
            if (string.IsNullOrEmpty(value) || value == _preset.MoveTactic) return false;
            _preset.MoveTactic = value;
            IsDirty = true;
            return true;
        }

        /// <summary>운영 slot (team-tactics §8.5): value = OpTactic enum NAME. Same rules as SetMoveTactic.</summary>
        public bool SetOpTactic(string value)
        {
            if (string.IsNullOrEmpty(value) || value == _preset.OpTactic) return false;
            _preset.OpTactic = value;
            IsDirty = true;
            return true;
        }

        private bool EditSlot(string heroId, int slotPosition, Action<TacticSlotData> edit)
        {
            LineupEntryData e = Find(heroId);
            if (e?.TacticSlots == null || slotPosition < 0 || slotPosition >= e.TacticSlots.Count) return false;
            TacticSlotData slot = e.TacticSlots[slotPosition];
            if (slot == null) return false;
            edit(slot);
            IsDirty = true;
            return true;
        }

        private static int IndexOf(List<LineupEntryData> list, string heroId)
        {
            if (string.IsNullOrEmpty(heroId)) return -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].HeroId == heroId) return i;
            }
            return -1;
        }
    }
}
