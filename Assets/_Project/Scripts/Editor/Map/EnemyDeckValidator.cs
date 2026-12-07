using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// Enemy deck check (map-terrain §8.2) — a pure function over <see cref="EnemyDeckValidationInput"/>, run when the
    /// export window saves, from <see cref="GeneratedDataCheck"/> (menu / CLI / pre-build) and from EditMode tests.
    /// Enum-name rules reuse <see cref="DataValidator.IsEnumName{T}"/> with the SAME acceptance the game's parsers have:
    /// a role axis / ConditionTarget may be empty (class default / Self silently) or a defined enum name; a team
    /// tactic may be empty (default tactic silently) or a defined name that is not "None" (the assembly warns and falls
    /// back on "None" / unknown — a divergence from what the author wrote). No numeric strings, no ',' combinations.
    /// ✅M6-G13/G14: duplicate HeroId in Heroes; null rows / heroes / lineup entries / waypoints, missing Deck / Genetic and
    /// unreadable reference tables are Errors too. <c>DeckPresetData.InUse</c> is NOT checked (✅M6-G5). Rules: ids / row count; hero count 1~5 (Heroes and lineup);
    /// lineup HeroId present + unique; HeroInfo.IsValid + table references; enum names; LeaderHeroId in the lineup;
    /// placement inside the player zone; waypoints ≤ 2, finite, inside the arena. All Errors (plus a ConstantTable
    /// read Warn).
    /// </summary>
    public static class EnemyDeckValidator
    {
        public const int MaxHeroes = 5;
        public const int MaxWaypoints = 2;
        public const int MaxTacticSlots = 8;

        public static List<DataIssue> Validate(EnemyDeckValidationInput input)
        {
            var o = new List<DataIssue>();
            if (input == null) return o;

            for (int k = 0; k < input.SourceErrors.Count; k++) Error(o, input.SourceErrors[k]);

            EnemyDeckGameData game = input.GameData ?? new EnemyDeckGameData();
            for (int k = 0; k < game.LoadErrors.Count; k++) Error(o, game.LoadErrors[k]);
            if (game.Tuning != null && game.Tuning.LoadWarning != null) Warn(o, game.Tuning.LoadWarning);

            if (input.Rows == null)
            {
                if (input.SourceErrors.Count == 0) Error(o, "EnemyDeckTable.json is missing or unreadable.");
                return o;
            }
            if (input.Rows.Count == 0)
            {
                Error(o, "EnemyDeckTable has no rows (the game needs at least one enemy deck).");
                return o;
            }

            MapTuningInfo tuning = game.Tuning ?? new MapTuningInfo();
            var seenIds = new HashSet<int>();
            for (int r = 0; r < input.Rows.Count; r++)
            {
                EnemyDeckData row = input.Rows[r];
                if (row == null)
                {
                    Error(o, $"EnemyDeckTable row #{r} is null.");
                    continue;
                }
                CheckRow(row, game, tuning, seenIds, o);
            }
            return o;
        }

        private static void Error(List<DataIssue> o, string message) => o.Add(new DataIssue(true, message));
        private static void Warn(List<DataIssue> o, string message) => o.Add(new DataIssue(false, message));

        private static void CheckRow(EnemyDeckData row, EnemyDeckGameData game, MapTuningInfo tuning, HashSet<int> seenIds, List<DataIssue> o)
        {
            string label = $"EnemyDeck Id={row.Id} '{row.Name}'";

            if (row.Id <= 0) Error(o, $"{label}: Id must be > 0.");
            else if (!seenIds.Add(row.Id)) Error(o, $"{label}: duplicate Id.");

            // Heroes (the snapshot's hero list). ✅M6-G11: the 1~5 count applies to Heroes AND the lineup (below).
            int heroCount = row.Heroes != null ? row.Heroes.Count : 0;
            if (heroCount == 0 || heroCount > MaxHeroes) Error(o, $"{label}: Heroes has {heroCount} hero(s) — must be 1~{MaxHeroes}.");
            if (row.Heroes != null)
            {
                for (int k = 0; k < row.Heroes.Count; k++)
                {
                    if (row.Heroes[k] == null) Error(o, $"{label}: Heroes[{k}] is null.");
                    else CheckHero(label, row.Heroes[k], game, o);
                }
            }

            if (row.Deck == null)
            {
                Error(o, $"{label}: Deck is missing.");
                return;
            }

            var heroIds = new HashSet<string>();
            if (row.Heroes != null)
            {
                foreach (HeroInfo h in row.Heroes)
                {
                    if (h == null || string.IsNullOrEmpty(h.HeroId)) continue;
                    // ✅M6-G13: the game uses the first hero with an id; a second one would be silently ignored.
                    if (!heroIds.Add(h.HeroId)) Error(o, $"{label}: duplicate HeroId '{h.HeroId}' in Heroes.");
                }
            }

            // Lineup.
            List<LineupEntryData> lineup = row.Deck.Heroes;
            int lineupCount = lineup != null ? lineup.Count : 0;
            if (lineupCount == 0 || lineupCount > MaxHeroes) Error(o, $"{label}: lineup has {lineupCount} hero(s) — must be 1~{MaxHeroes}.");

            var lineupIds = new HashSet<string>();
            if (lineup != null)
            {
                for (int k = 0; k < lineup.Count; k++)
                {
                    LineupEntryData e = lineup[k];
                    if (e == null)
                    {
                        Error(o, $"{label}: lineup[{k}] is null.");
                        continue;
                    }
                    string eLabel = $"{label} lineup[{k}] '{e.HeroId}'";
                    if (string.IsNullOrEmpty(e.HeroId) || !heroIds.Contains(e.HeroId))
                        Error(o, $"{eLabel}: lineup HeroId '{e.HeroId}' is not in Heroes.");
                    else if (!lineupIds.Add(e.HeroId))
                        Error(o, $"{eLabel}: duplicate lineup HeroId.");

                    CheckEntry(eLabel, e, game, tuning, o);
                }
            }

            // Team tactics: empty = default silently; otherwise a defined, non-None name.
            if (!string.IsNullOrEmpty(row.Deck.MoveTactic) && !DataValidator.IsEnumName<MoveTactic>(row.Deck.MoveTactic, true, true))
                Error(o, $"{label}: MoveTactic '{row.Deck.MoveTactic}' is not a selectable MoveTactic.");
            if (!string.IsNullOrEmpty(row.Deck.OpTactic) && !DataValidator.IsEnumName<OpTactic>(row.Deck.OpTactic, true, true))
                Error(o, $"{label}: OpTactic '{row.Deck.OpTactic}' is not a selectable OpTactic.");

            // ✅M6-G8: an EMPTY LeaderHeroId passes (= first hero via DeckLeaderRules.Resolve — same result in the game);
            // a non-empty id must be in the lineup.
            string leader = row.Deck.LeaderHeroId;
            if (!string.IsNullOrEmpty(leader) && !lineupIds.Contains(leader))
                Error(o, $"{label}: LeaderHeroId '{leader}' is not in the lineup.");
        }

        private static void CheckHero(string label, HeroInfo hero, EnemyDeckGameData game, List<DataIssue> o)
        {
            string h = $"{label} hero '{hero.HeroId}'";
            HeroGeneticInfo g = hero.Genetic;
            if (g == null)
            {
                Error(o, $"{h}: Genetic is missing.");
                return;
            }

            if (!hero.IsValid())
                Error(o, $"{h}: HeroInfo.IsValid() failed (empty HeroId, a zero CharacterId / personality / basic skill / leader trait, generation outside 1~4, or inconsistent parents).");

            // 0 is already covered by IsValid — only a non-zero id can be "not in the table".
            if (g.CharacterId != 0 && game.CharacterIds != null && !game.CharacterIds.Contains(g.CharacterId))
                Error(o, $"{h}: CharacterId {g.CharacterId} not found in CharacterTable.");
            if (g.ExpressedPersonality != 0 && game.PersonalityIds != null && !game.PersonalityIds.Contains(g.ExpressedPersonality))
                Error(o, $"{h}: ExpressedPersonality {g.ExpressedPersonality} not found in PersonalityDominanceTable.");
            if (g.ExpressedBasicSkill != 0 && game.BasicSkillIds != null && !game.BasicSkillIds.Contains(g.ExpressedBasicSkill))
                Error(o, $"{h}: ExpressedBasicSkill {g.ExpressedBasicSkill} not found in SkillBasicDominanceTable.");
            if (g.ExpressedLeaderTrait != 0 && game.LeaderTraitIds != null && !game.LeaderTraitIds.Contains(g.ExpressedLeaderTrait))
                Error(o, $"{h}: ExpressedLeaderTrait {g.ExpressedLeaderTrait} not found in LeaderTraitTable.");
        }

        private static void CheckEntry(string label, LineupEntryData e, EnemyDeckGameData game, MapTuningInfo tuning, List<DataIssue> o)
        {
            // Placement: inside the PLAYER zone (left side, stored un-mirrored). NaN is outside (Contains is false).
            if (!tuning.PlayerZone.Contains(e.PosX, e.PosY))
            {
                MapZoneRect z = tuning.PlayerZone;
                Error(o, $"{label}: placement ({e.PosX}, {e.PosY}) is outside the player deployment zone " +
                         $"(X {z.XMin}..{z.XMax}, Y {z.YMin}..{z.YMax}; positions are stored player-side).");
            }

            // Role axes: empty = class default silently; otherwise a defined name (None passes — it runs as written).
            CheckRoleAxis<PositionBehavior>(label, "RolePosition", e.RolePosition, o);
            CheckRoleAxis<TargetPriority>(label, "RoleTarget", e.RoleTarget, o);
            CheckRoleAxis<ReactionPattern>(label, "RoleReaction", e.RoleReaction, o);

            // Tactic rows: ConditionTarget is the one enum-name column (empty → Self silently).
            if (e.TacticSlots != null)
            {
                // ✅M6-G9: at most 8 rows; ids must exist in the tables (the game silently resolves a missing id to "none").
                if (e.TacticSlots.Count > MaxTacticSlots)
                    Error(o, $"{label}: {e.TacticSlots.Count} tactic slots — at most {MaxTacticSlots}.");

                for (int k = 0; k < e.TacticSlots.Count; k++)
                {
                    TacticSlotData s = e.TacticSlots[k];
                    if (s == null) continue;
                    // ConditionId 0 = always; ActionId 0 = empty slot (ResolveSlot / LineupDefaults.IsEmptySlot) — both valid, not in the tables.
                    if (s.ConditionId != 0 && game.ConditionIds != null && !game.ConditionIds.Contains(s.ConditionId))
                        Error(o, $"{label}: TacticSlots[{k}] ConditionId {s.ConditionId} not found in TacticConditionTable.");
                    if (s.ActionId != 0 && game.ActionIds != null && !game.ActionIds.Contains(s.ActionId))
                        Error(o, $"{label}: TacticSlots[{k}] ActionId {s.ActionId} not found in TacticActionTable.");
                    if (!string.IsNullOrEmpty(s.ConditionTarget) && !DataValidator.IsEnumName<TacticTarget>(s.ConditionTarget, true, false))
                        Error(o, $"{label}: TacticSlots[{k}] ConditionTarget '{s.ConditionTarget}' is not a TacticTarget.");
                }
            }

            CheckWaypoints(label, e.Waypoints, tuning, o);
        }

        private static void CheckRoleAxis<T>(string label, string column, string value, List<DataIssue> o) where T : struct, System.Enum
        {
            if (string.IsNullOrEmpty(value)) return;
            if (!DataValidator.IsEnumName<T>(value, true, false))
                Error(o, $"{label}: {column} '{value}' is not a {typeof(T).Name}.");
        }

        private static void CheckWaypoints(string label, List<WaypointData> points, MapTuningInfo tuning, List<DataIssue> o)
        {
            if (points == null) return;
            if (points.Count > MaxWaypoints)
                Error(o, $"{label}: {points.Count} waypoints — at most {MaxWaypoints}.");

            CombatTuning combat = tuning.Combat;
            float halfX = MapFactory.ResolveArenaHalfX(in combat);
            float halfY = MapFactory.ResolveArenaHalfY(in combat);

            for (int k = 0; k < points.Count; k++)
            {
                WaypointData p = points[k];
                if (p == null)
                {
                    Error(o, $"{label}: waypoint #{k} is null.");
                    continue;
                }
                if (float.IsNaN(p.X) || float.IsNaN(p.Y) || float.IsInfinity(p.X) || float.IsInfinity(p.Y))
                {
                    Error(o, $"{label}: waypoint #{k} has a NaN / infinite coordinate.");
                    continue;
                }
                if (System.Math.Abs(p.X) > halfX || System.Math.Abs(p.Y) > halfY)
                    Error(o, $"{label}: waypoint #{k} ({p.X}, {p.Y}) is outside the arena (±{halfX} × ±{halfY}).");
            }
        }
    }
}
