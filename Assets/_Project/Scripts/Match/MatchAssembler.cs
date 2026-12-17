using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Meta;

namespace FantasyManager.Match
{
    /// <summary>
    /// Locator-free match assembly (match-flow spec §3, meta-ui spec §8.7) —
    /// takes IGameDataProvider/IHeroCollection as parameters (1단계 rule,
    /// CombatantFactory precedent), never touches GameServices. Pure static.
    /// Determinism: MatchSetup = f(lineup, seed, static data).
    /// </summary>
    public static class MatchAssembler
    {
        private const int MaxPlayerTeamSize = LineupDefaults.MaxLineupSize; // design §2 — 5 heroes per match

        /// <summary>
        /// Collection-driven build (pre-8단계 entry, kept for the debug path and
        /// existing callers): the auto lineup (LineupDefaults.AutoFill — sorted
        /// first 5, code placement, class-default AI) fed through the lineup
        /// overload. Results are identical to the pre-8단계 implementation.
        /// </summary>
        public static MatchSetup Build(IGameDataProvider data, IHeroCollection heroes, int matchSeed, MatchConfig cfg)
        {
            // Always the normal collection-read path (2026-09-17 decision B) —
            // no empty-collection special case here. Granting a starter team
            // when the collection is empty is the entry step's job
            // (DebugStarterTeam), a separate concern (match-flow §3.2).
            // No draft → the default tactics (team-tactics §7.1/§10), silently.
            List<LineupEntryData> lineup = LineupDefaults.AutoFill(data, heroes);
            return Build(data, heroes, lineup, matchSeed, cfg);
        }

        /// <summary>
        /// Lineup-driven build (meta-ui spec §8.7). In lineup order: a HeroId
        /// missing from the collection (or duplicated) is skipped + warned; the
        /// position is clamped to the PlayerZone; tactic slots/role override the
        /// class default (empty slot list or an empty role axis keeps the class
        /// default; an unknown enum name warns and falls back per axis). At most
        /// 5 heroes are assembled.
        /// Team tactics (team-tactics §7.1): <paramref name="moveTactic"/> / <paramref name="opTactic"/> = the
        /// battle draft's enum NAMES (DeckPresetData.MoveTactic/OpTactic) via ParseTactics; the enemy's come from
        /// the picked enemy deck snapshot (map-terrain §10.2, an empty cell warns too).
        /// Leader (deck-leader §6.1): player = DeckLeaderRules.Resolve(the ACTUALLY assembled Team0 ids in order,
        /// <paramref name="leaderHeroId"/>) — a leader dropped by assembly (deleted / duplicate) or none given → the
        /// first assembled hero, silently; enemy = the same Resolve over the assembled Team1 ids and the deck's
        /// LeaderHeroId (§10.2); mirror fallback → first hero.
        /// Enemy team (map-terrain §10.2): the deck picked by <see cref="PickEnemyDeck"/>, each lineup hero through the
        /// SAME per-hero path as the player (lookup = the snapshot's Heroes), position = <see cref="EnemyStartPosition"/>
        /// (clamp → X flip → blocked cell), waypoints X-flipped then normalized for team 1. No deck / 0 heroes → mirror. Every hero's LeaderTrait is resolved
        /// from one per-match LeaderTraitCatalog (anyone may become the leader in a 30 s window).
        /// Map (map-terrain §6.2 ✅N7): <paramref name="map"/> = the SimMap MatchLauncher built ONCE from the picked row
        /// (MapLoader — the same instance the Setup screen used); null = open map (no map picked / tests). It becomes
        /// MatchSetup.Map, drives the waypoint Normalize and moves enemies off blocked cells (§6.4). The caller builds it
        /// from the same static data (CombatTuning.Resolve) — the round sim rejects a map whose arena differs.
        /// </summary>
        public static MatchSetup Build(IGameDataProvider data, IHeroCollection heroes,
            IReadOnlyList<LineupEntryData> lineup, int matchSeed, MatchConfig cfg,
            string moveTactic = null, string opTactic = null, string leaderHeroId = null, SimMap map = null)
        {
            // skills §3.4 — one catalog per match, shared by both teams (heroes share SkillDef instances).
            SkillCatalog skills = SkillCatalog.Build(data);
            // deck-leader §1/§6.1 — same pattern for leader traits (unknown EffectType warns once, at build).
            LeaderTraitCatalog leaderTraits = LeaderTraitCatalog.Build(data);
            // hero-roster §12.3 — personality profiles, always passed (both teams, mirror included).
            PersonalityCatalog personalities = PersonalityCatalog.Build(data);

            // Resolved before the teams: the waypoint Normalize needs the arena (map-terrain §4.3). Same single
            // Resolve as before, only earlier (pure data read).
            CombatTuning tuning = CombatTuning.Resolve(data);

            var selected = new List<HeroInfo>(MaxPlayerTeamSize);
            List<HeroCombatant> team0 = BuildPlayerTeam(data, heroes, lineup, selected, skills, leaderTraits,
                personalities, map, in tuning);
            // map-terrain §10.2 — the picked enemy deck snapshot through the player's per-hero path; positions/waypoints
            // X-flipped and moved off blocked cells (team 1, the X-mirrored PlayerZone, §6.4 ✅N8) once, inside.
            // Player positions are NOT moved here: the Setup screen already did (rule 3), the sim sees the draft values.
            List<HeroCombatant> team1 = BuildEnemyTeam(data, selected, matchSeed, skills, leaderTraits, personalities, map,
                in tuning, out TeamTactics enemySlots, out string enemyLeaderId);

            // team-tactics §7.1 / deck-leader §6.1 — slots + leader (filled even when not FocusFire: it drives the
            // leader effect and a between-rounds switch to FocusFire), then the view-facing FocusFire flag.
            TeamTactics playerSlots = ParseTactics(moveTactic, opTactic);
            var team0Tactics = new TeamTactics(playerSlots.Move, playerSlots.Op,
                DeckLeaderRules.Resolve(HeroIdsOf(team0), leaderHeroId));
            var team1Tactics = new TeamTactics(enemySlots.Move, enemySlots.Op, enemyLeaderId);
            RefreshLeaderFlags(team0, team0Tactics);
            RefreshLeaderFlags(team1, team1Tactics);

            // Assembly-time resolution (combat-ai §4.3/§13, I5; team-tactics §7.1): tuning + tactics read once
            // here, forwarded via MatchSetup.
            return new MatchSetup
            {
                Team0 = team0,
                Team1 = team1,
                MatchSeed = matchSeed,
                Config = cfg,
                Tuning = tuning,
                Team0Tactics = team0Tactics,
                Team1Tactics = team1Tactics,
                TacticTuning = TeamTacticTuning.Resolve(data),
                Map = map,
            };
        }

        /// <summary>
        /// Tactic enum NAMES (draft / preset cells) → slots (team-tactics §7.1/§10), LeaderHeroId left null.
        /// Per slot: empty = the default tactic silently; an unknown name or "None" (not selectable in game data,
        /// Q10) = the default tactic + Warn. Assembly-time only (Enum parsing is reflection).
        /// </summary>
        public static TeamTactics ParseTactics(string moveTactic, string opTactic) =>
            new TeamTactics(
                ParseTacticSlot(moveTactic, TeamTactics.DefaultMove, MoveTactic.None),
                ParseTacticSlot(opTactic, TeamTactics.DefaultOp, OpTactic.None));

        private static T ParseTacticSlot<T>(string value, T fallback, T none) where T : struct, System.Enum
        {
            if (string.IsNullOrEmpty(value)) return fallback;
            // No ',' — Enum.TryParse accepts flag combinations ("ForcedMarch, Skirmish" = 3 = Phalanx).
            if (value.IndexOf(',') < 0 &&
                System.Enum.TryParse(value, ignoreCase: true, out T parsed) && System.Enum.IsDefined(typeof(T), parsed) &&
                !EqualityComparer<T>.Default.Equals(parsed, none))
            {
                return parsed;
            }
            Log.Warn($"[Match] MatchAssembler: {typeof(T).Name} '{value}' is not a selectable tactic -> {fallback}.");
            return fallback;
        }

        private static string FirstHeroId(List<HeroCombatant> team) =>
            team != null && team.Count > 0 && team[0] != null ? team[0].HeroId : null;

        // Assembly-time only (allocates): the team's hero ids in assembly order (DeckLeaderRules input, deck-leader §5.2).
        private static List<string> HeroIdsOf(List<HeroCombatant> team)
        {
            var ids = new List<string>(team != null ? team.Count : 0);
            if (team == null) return ids;
            for (int i = 0; i < team.Count; i++) ids.Add(team[i]?.HeroId);
            return ids;
        }

        /// <summary>
        /// deck-leader §6.3 — replaces a team's current leader (the 30 s window's leader change) and recomputes
        /// the FocusFire view flag. Slots are kept. false = missing setup / id (nothing changed). Callers validate the
        /// hero (MatchController: a living hero of that team).
        /// </summary>
        public static bool SetLeader(MatchSetup setup, int teamId, string heroId)
        {
            if (setup == null || string.IsNullOrEmpty(heroId)) return false;
            if (teamId == 0)
            {
                setup.Team0Tactics = setup.Team0Tactics.WithLeader(heroId);
                RefreshLeaderFlags(setup.Team0, setup.Team0Tactics);
            }
            else
            {
                setup.Team1Tactics = setup.Team1Tactics.WithLeader(heroId);
                RefreshLeaderFlags(setup.Team1, setup.Team1Tactics);
            }
            return true;
        }

        // IsTacticLeader (match-scoped, view-read, §9) = the leader of a FocusFire team; everyone else false.
        private static void RefreshLeaderFlags(List<HeroCombatant> team, TeamTactics tactics)
        {
            if (team == null) return;
            bool focusFire = tactics.Op == OpTactic.FocusFire && !string.IsNullOrEmpty(tactics.LeaderHeroId);
            for (int i = 0; i < team.Count; i++)
            {
                HeroCombatant c = team[i];
                if (c != null) c.IsTacticLeader = focusFire && c.HeroId == tactics.LeaderHeroId;
            }
        }

        /// <summary>
        /// Deterministic enemy deck pick (match-flow §3.3, map-terrain §10.2 — the old enemy-preset rule unchanged):
        /// matchSeed % count over the decks sorted by Id. Public so the Setup preview and the
        /// real assembly use the SAME function — preview = actual (meta-ui
        /// §8.7). Null when no decks exist (caller falls back to mirror).
        /// </summary>
        public static EnemyDeckData PickEnemyDeck(IGameDataProvider data, int matchSeed)
        {
            IReadOnlyList<EnemyDeckData> decks = data.GetRows<EnemyDeckData>();
            if (decks == null || decks.Count == 0) return null;

            var sorted = new List<EnemyDeckData>(decks);
            sorted.Sort((a, b) => a.Id.CompareTo(b.Id)); // determinism: stable id order before the modulo pick

            // (matchSeed & int.MaxValue), not Math.Abs — Abs(int.MinValue) throws;
            // masking the sign bit is a deterministic non-negative index.
            int index = (matchSeed & int.MaxValue) % sorted.Count;
            return sorted[index];
        }

        // "MAPS" — the map pick's own hash salt (map-terrain §6.1).
        private const uint MapPickSalt = 0x4D415053u;

        /// <summary>
        /// Deterministic map pick (map-terrain §6.1): the rows sorted by MapId (ordinal), index =
        /// <c>SplitMix32((uint)matchSeed ^ 0x4D415053) % count</c>. A separate hash — NOT <c>seed % count</c> like
        /// <see cref="PickEnemyDeck"/> — so the map and the enemy deck are not tied together. No CombatRng (meta-side
        /// choice). 0 maps → null (open map, silently — no map table / tests). Null rows are ignored.
        /// </summary>
        public static MapData PickMap(IGameDataProvider data, int matchSeed) =>
            PickMap(data?.GetRows<MapData>(), matchSeed);

        /// <summary><see cref="PickMap(IGameDataProvider, int)"/> over an explicit row list (test seam).</summary>
        public static MapData PickMap(IReadOnlyList<MapData> maps, int matchSeed)
        {
            if (maps == null || maps.Count == 0) return null;

            var sorted = new List<MapData>(maps.Count);
            for (int i = 0; i < maps.Count; i++)
            {
                if (maps[i] != null) sorted.Add(maps[i]);
            }
            if (sorted.Count == 0) return null;
            sorted.Sort((a, b) => string.CompareOrdinal(a.MapId, b.MapId)); // determinism: stable id order before the pick

            uint h = MapPickHash(matchSeed);
            return sorted[(int)(h % (uint)sorted.Count)];
        }

        /// <summary>§6.1 — SplitMix32((uint)matchSeed ^ "MAPS"). Internal = test seam.</summary>
        internal static uint MapPickHash(int matchSeed)
        {
            unchecked
            {
                uint s = (uint)matchSeed ^ MapPickSalt;
                return SplitMix32(ref s);
            }
        }

        // The project's SplitMix32 step (same constants as CombatRng / MetaRng / GeneticsRng — each domain keeps its own
        // copy; the map pick must not depend on the combat-owned CombatRng, ADR 2026-09-11).
        private static uint SplitMix32(ref uint s)
        {
            unchecked
            {
                s += 0x9E3779B9u;
                uint z = s;
                z = (z ^ (z >> 16)) * 0x85EBCA6Bu;
                z = (z ^ (z >> 13)) * 0xC2B2AE35u;
                return z ^ (z >> 16);
            }
        }

        /// <summary>
        /// §6.4 ✅N8 for ONE enemy point (team 1, enemy zone = PlayerZone mirrored in X, Y unchanged). Shared by the
        /// battle assembly and the Setup enemy preview (M5a-Q1: preview = actual). Null map / no obstacles / free
        /// cell → unchanged.
        /// </summary>
        public static SimVec2 RelocateEnemyPoint(SimMap map, SimVec2 p, PlayerZone playerZone,
            out PlacementRelocation outcome)
        {
            float xMin = -System.Math.Max(playerZone.XMin, playerZone.XMax);
            float xMax = -System.Math.Min(playerZone.XMin, playerZone.XMax);
            return PlacementRules.RelocateIfBlocked(map, p, 1, xMin, xMax, playerZone.YMin, playerZone.YMax, out outcome);
        }

        /// <summary>
        /// map-terrain §6.4 ✅N8 (enemy side; since M6 used for the mirror-fallback team — deck enemies go through
        /// <see cref="EnemyStartPosition"/>) — every Team1 combatant whose team-1 cell is blocked moves to the nearest
        /// free cell centre inside the enemy zone (= the PlayerZone mirrored in X). Rule 2 only: no overlap resolution
        /// (enemy placement never had one). No free cell in the zone → position kept + Warn (the map validator forbids
        /// such maps, §8.1). Deterministic (no RNG, BFS order fixed). Internal = test seam.
        /// </summary>
        internal static void RelocateEnemiesOffBlockedCells(List<HeroCombatant> team1, SimMap map, PlayerZone playerZone)
        {
            if (team1 == null || map == null || !map.HasObstacles) return;

            for (int i = 0; i < team1.Count; i++)
            {
                HeroCombatant c = team1[i];
                if (c == null) continue;
                SimVec2 placed = RelocateEnemyPoint(map, c.Position, playerZone, out PlacementRelocation outcome);
                if (outcome == PlacementRelocation.NoFreeCell)
                {
                    Log.Warn($"[Match] MatchAssembler: enemy '{c.HeroId}' at ({c.Position.X}, {c.Position.Y}) is on a " +
                        $"blocked cell of map '{map.MapId}' and the enemy zone has no free cell — position kept.");
                    continue;
                }
                c.Position = placed;
            }
        }

        /// <summary>
        /// TacticEdit apply (meta-ui spec §8.8, S6): re-resolves Team0's AI from an edited
        /// draft. Each draft entry is matched to a Team0 combatant by HeroId → TacticSlots /
        /// Role through the SAME resolution as Build (ApplyEntryAi: empty slot list = class
        /// default, per-axis role fallback = class default role — NOT the current, possibly
        /// edited, role), then Team0Tactics from the draft's two slots (leader kept, IsTacticLeader
        /// recomputed — team-tactics §7.2). Positions and lineup
        /// composition are ignored (placement is locked mid-match); an unmatched HeroId is
        /// skipped silently; a duplicated HeroId applies only its first entry (Build parity).
        /// Team1 untouched. Called between rounds only — the next round's CombatSimulation
        /// reads the new values (in-round invariance). false = missing input, nothing changed.
        /// </summary>
        public static bool ApplyTactics(IGameDataProvider data, MatchSetup setup, DeckPresetData draft)
        {
            if (data == null || setup == null || draft == null) return false;

            List<LineupEntryData> entries = draft.Heroes;
            if (entries != null && setup.Team0 != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    LineupEntryData entry = entries[i];
                    if (entry == null || string.IsNullOrEmpty(entry.HeroId) || IsDuplicateBefore(entries, i)) continue;

                    HeroCombatant combatant = FindById(setup.Team0, entry.HeroId);
                    if (combatant == null) continue; // not in this battle (screen-made draft: not on the normal path)

                    // Class defaults exactly as CombatantFactory.Create resolved them at assembly.
                    (TacticSlot[] classSlots, HeroRoleAssignment classRole) =
                        CombatantFactory.LoadAiData(data, combatant.ClassId);
                    ApplyEntryAi(data, combatant, entry, classSlots, classRole);
                }
            }

            // team-tactics §7.2 — the draft's slots replace Team0's; the leader is kept — the
            // draft's LeaderHeroId is NOT applied mid-match (deck-leader §6.3: only SetLeader changes it).
            // Team1 untouched.
            TeamTactics slots = ParseTactics(draft.MoveTactic, draft.OpTactic);
            setup.Team0Tactics = setup.Team0Tactics.WithSlots(slots.Move, slots.Op);
            RefreshLeaderFlags(setup.Team0, setup.Team0Tactics);
            return true;
        }

        // Single lineup → combatant AI resolution shared by Build and ApplyTactics, so an
        // edit applied between rounds resolves exactly like the same draft assembled at start.
        // Replacing TacticSlots re-derives the per-slot skill auto flag (skills §8.3 — a GeneticSkill /
        // ClassSkill action slot turns that skill's auto use off), on both paths.
        private static void ApplyEntryAi(IGameDataProvider data, HeroCombatant combatant, LineupEntryData entry,
            TacticSlot[] defaultSlots, HeroRoleAssignment defaultRole)
        {
            combatant.TacticSlots = entry.TacticSlots != null && entry.TacticSlots.Count > 0
                ? CombatantFactory.ResolveTacticSlots(data, entry.TacticSlots)
                : defaultSlots;
            combatant.Role = CombatantFactory.ResolveRole(entry.RolePosition, entry.RoleTarget, entry.RoleReaction,
                defaultRole);
            combatant.RecomputeSkillAuto();
        }

        private static bool IsDuplicateBefore(List<LineupEntryData> entries, int index)
        {
            string id = entries[index].HeroId;
            for (int j = 0; j < index; j++)
            {
                if (entries[j] != null && entries[j].HeroId == id) return true;
            }
            return false;
        }

        private static HeroCombatant FindById(List<HeroCombatant> team, string heroId)
        {
            for (int i = 0; i < team.Count; i++)
            {
                if (team[i] != null && team[i].HeroId == heroId) return team[i];
            }
            return null;
        }

        /// <summary>One accepted lineup row and its hero (the shared selection result, map-terrain §10.2).</summary>
        internal readonly struct LineupPick
        {
            public readonly HeroInfo Hero;
            public readonly LineupEntryData Entry;

            public LineupPick(HeroInfo hero, LineupEntryData entry)
            {
                Hero = hero;
                Entry = entry;
            }
        }

        /// <summary>
        /// The ONE lineup-selection rule shared by the player team, the enemy deck team and the Setup enemy preview
        /// (map-terrain §10.2): in lineup order, null entries are skipped, a HeroId the lookup cannot find (deleted /
        /// unknown) or a hero already picked (duplicate) is skipped, at most 5 are kept. <paramref name="warn"/> =
        /// false for the preview (the battle assembly warns once). Assembly-time only (allocates).
        /// </summary>
        internal static void SelectLineup(IReadOnlyList<LineupEntryData> lineup, System.Func<string, HeroInfo> lookup,
            string source, bool warn, List<LineupPick> into)
        {
            into.Clear();
            if (lineup == null) return;

            for (int i = 0; i < lineup.Count; i++)
            {
                LineupEntryData entry = lineup[i];
                if (entry == null) continue;

                if (into.Count >= MaxPlayerTeamSize)
                {
                    if (warn)
                    {
                        Log.Warn($"[Match] MatchAssembler: {source} has more than {MaxPlayerTeamSize} heroes; " +
                            $"entry '{entry.HeroId}' and later are ignored.");
                    }
                    break;
                }

                HeroInfo hero = !string.IsNullOrEmpty(entry.HeroId) && lookup != null ? lookup(entry.HeroId) : null;
                if (hero == null)
                {
                    // Deleted/unknown hero referenced by a saved preset (meta-ui §3.2) / a snapshot hole (§10.2).
                    if (warn) Log.Warn($"[Match] MatchAssembler: {source} hero '{entry.HeroId}' not found — skipped.");
                    continue;
                }
                if (ContainsHero(into, hero))
                {
                    if (warn) Log.Warn($"[Match] MatchAssembler: duplicate {source} hero '{entry.HeroId}' — skipped.");
                    continue;
                }
                into.Add(new LineupPick(hero, entry));
            }
        }

        private static bool ContainsHero(List<LineupPick> picks, HeroInfo hero)
        {
            for (int i = 0; i < picks.Count; i++)
            {
                if (ReferenceEquals(picks[i].Hero, hero)) return true;
            }
            return false;
        }

        /// <summary>
        /// One lineup hero → combatant, shared by both teams (map-terrain §10.2 "the same path as the player"):
        /// CombatantFactory.Create (stats, both skills, leader trait), then the lineup's AI over the class default
        /// (ApplyEntryAi — empty slot list / empty role axis = class default, ✅M6-D6), the ignored-skill-slot report
        /// for lineup slots, and the normalized waypoints (already in the team's own coordinates).
        /// </summary>
        private static HeroCombatant BuildLineupHero(IGameDataProvider data, HeroInfo hero, LineupEntryData entry,
            int teamId, SimVec2 position, IReadOnlyList<WaypointData> waypoints, SkillCatalog skills,
            LeaderTraitCatalog leaderTraits, PersonalityCatalog personalities, SimMap map, in CombatTuning tuning)
        {
            HeroCombatant combatant = CombatantFactory.Create(data, hero, teamId, position, skills, leaderTraits,
                personalities);

            // Override the class default (already resolved by Create) with the
            // lineup's edited AI — the SAME helper ApplyTactics uses (§8.8).
            ApplyEntryAi(data, combatant, entry, combatant.TacticSlots, combatant.Role);
            if (entry.TacticSlots != null && entry.TacticSlots.Count > 0)
            {
                CombatantFactory.ReportIgnoredSkillSlots(combatant); // the lineup's own slots (once per assembly)
            }

            // map-terrain §4.4 — the lineup's waypoints → round 1 (the sim ctor moves Pending into the route).
            combatant.PendingWaypoints = WaypointRules.Normalize(waypoints, map, teamId, in tuning, combatant.HeroId);
            return combatant;
        }

        private static List<HeroCombatant> BuildPlayerTeam(IGameDataProvider data, IHeroCollection heroes,
            IReadOnlyList<LineupEntryData> lineup, List<HeroInfo> selected, SkillCatalog skills,
            LeaderTraitCatalog leaderTraits, PersonalityCatalog personalities, SimMap map, in CombatTuning tuning)
        {
            var team0 = new List<HeroCombatant>(MaxPlayerTeamSize);
            var picks = new List<LineupPick>(MaxPlayerTeamSize);
            System.Func<string, HeroInfo> lookup = heroes != null ? new System.Func<string, HeroInfo>(heroes.Get) : null;
            SelectLineup(lineup, lookup, "lineup", warn: true, picks);

            PlayerZone zone = PlayerZone.FromData(data);
            for (int i = 0; i < picks.Count; i++)
            {
                LineupEntryData entry = picks[i].Entry;
                var pos = new SimVec2(zone.ClampX(entry.PosX), zone.ClampY(entry.PosY));
                team0.Add(BuildLineupHero(data, picks[i].Hero, entry, 0, pos, entry.Waypoints, skills, leaderTraits,
                    personalities, map, in tuning));
                selected.Add(picks[i].Hero);
            }
            return team0;
        }

        /// <summary>
        /// The snapshot's hero lookup (map-terrain §10.2): the first <see cref="EnemyDeckData.Heroes"/> entry with that
        /// HeroId, null when missing.
        /// </summary>
        internal static HeroInfo FindDeckHero(EnemyDeckData deck, string heroId)
        {
            List<HeroInfo> heroes = deck?.Heroes;
            if (heroes == null || string.IsNullOrEmpty(heroId)) return null;
            for (int i = 0; i < heroes.Count; i++)
            {
                if (heroes[i] != null && heroes[i].HeroId == heroId) return heroes[i];
            }
            return null;
        }

        /// <summary>
        /// The enemy deck's accepted lineup rows (§10.2) — the same <see cref="SelectLineup"/> rule as the player with
        /// the snapshot's <c>Heroes</c> as the hero lookup. Shared by the battle assembly and the Setup preview.
        /// </summary>
        internal static void SelectEnemyLineup(EnemyDeckData deck, bool warn, List<LineupPick> into)
        {
            if (deck == null)
            {
                into.Clear();
                return;
            }
            SelectLineup(deck.Deck?.Heroes, id => FindDeckHero(deck, id), $"enemy deck {deck.Id} lineup", warn, into);
        }

        /// <summary>
        /// map-terrain §10.2 ✅M6-D4 — an enemy lineup entry's start position: clamp into the PlayerZone (left side,
        /// exactly like the player) → X flip (−X, Y) → blocked-cell relocation (§6.4, <see cref="RelocateEnemyPoint"/>).
        /// Shared by the battle assembly and the Setup enemy preview (preview = actual, M5a-Q1). Null map → no relocation.
        /// </summary>
        public static SimVec2 EnemyStartPosition(LineupEntryData entry, PlayerZone playerZone, SimMap map,
            out PlacementRelocation outcome)
        {
            var mirrored = new SimVec2(-playerZone.ClampX(entry.PosX), playerZone.ClampY(entry.PosY));
            return RelocateEnemyPoint(map, mirrored, playerZone, out outcome);
        }

        // Waypoints stored on the left side → enemy side: each (−X, Y). Null points stay null (Normalize drops + warns).
        private static List<WaypointData> MirrorWaypoints(List<WaypointData> points)
        {
            if (points == null) return null;
            var mirrored = new List<WaypointData>(points.Count);
            for (int k = 0; k < points.Count; k++)
            {
                WaypointData wp = points[k];
                mirrored.Add(wp != null ? new WaypointData(-wp.X, wp.Y) : null);
            }
            return mirrored;
        }

        // map-terrain §10.2 — the picked enemy deck snapshot assembled through the player's per-hero path. No deck or
        // 0 assembled heroes -> mirror fallback (safety net, enemy-preset.md §0).
        private static List<HeroCombatant> BuildEnemyTeam(IGameDataProvider data, List<HeroInfo> playerHeroes, int matchSeed,
            SkillCatalog skills, LeaderTraitCatalog leaderTraits, PersonalityCatalog personalities, SimMap map,
            in CombatTuning tuning, out TeamTactics enemySlots, out string leaderId)
        {
            EnemyDeckData picked = PickEnemyDeck(data, matchSeed);
            List<HeroCombatant> team1 = picked != null
                ? BuildEnemyDeckTeam(data, picked, skills, leaderTraits, personalities, map, in tuning)
                : null;

            if (team1 == null || team1.Count == 0)
            {
                if (picked != null)
                {
                    Log.Warn($"[Match] MatchAssembler: enemy deck {picked.Id} assembled 0 heroes -> mirror fallback.");
                }
                enemySlots = TeamTactics.Default(); // mirror fallback = no deck → default tactics (team-tactics §10)
                List<HeroCombatant> mirror = BuildMirrorFallback(data, playerHeroes, skills, leaderTraits, personalities);
                // map-terrain §6.4 ✅M5a-Q6 — the mirror enemies are moved off blocked cells by the same rule.
                if (map != null) RelocateEnemiesOffBlockedCells(mirror, map, PlayerZone.FromData(data));
                leaderId = FirstHeroId(mirror);     // deck-leader §6.1 — mirror: first hero
                return mirror;
            }

            DeckPresetData deck = picked.Deck;
            // team-tactics §2.4 — unlike the player draft, an EMPTY deck tactic cell warns too (data hole).
            if (string.IsNullOrEmpty(deck.MoveTactic) || string.IsNullOrEmpty(deck.OpTactic))
            {
                Log.Warn($"[Match] MatchAssembler: enemy deck {picked.Id} has an empty tactic cell " +
                    $"(move '{deck.MoveTactic}', op '{deck.OpTactic}') -> default tactic.");
            }
            enemySlots = ParseTactics(deck.MoveTactic, deck.OpTactic);
            // deck-leader §6.1 / map-terrain §10.2 — the player's rule over the ACTUALLY assembled enemy ids.
            leaderId = DeckLeaderRules.Resolve(HeroIdsOf(team1), deck.LeaderHeroId);
            return team1;
        }

        private static List<HeroCombatant> BuildEnemyDeckTeam(IGameDataProvider data, EnemyDeckData picked,
            SkillCatalog skills, LeaderTraitCatalog leaderTraits, PersonalityCatalog personalities, SimMap map,
            in CombatTuning tuning)
        {
            var team1 = new List<HeroCombatant>(MaxPlayerTeamSize);
            var picks = new List<LineupPick>(MaxPlayerTeamSize);
            SelectEnemyLineup(picked, warn: true, picks);

            PlayerZone zone = PlayerZone.FromData(data);
            for (int i = 0; i < picks.Count; i++)
            {
                LineupEntryData entry = picks[i].Entry;
                // ✅M6-D4 order: clamp → X flip → blocked cell (here) → waypoint Normalize for team 1 (in BuildLineupHero,
                // over the X-flipped points).
                SimVec2 pos = EnemyStartPosition(entry, zone, map, out PlacementRelocation outcome);
                if (outcome == PlacementRelocation.NoFreeCell)
                {
                    Log.Warn($"[Match] MatchAssembler: enemy '{entry.HeroId}' at ({pos.X}, {pos.Y}) is on a " +
                        $"blocked cell of map '{map?.MapId}' and the enemy zone has no free cell — position kept.");
                }
                team1.Add(BuildLineupHero(data, picks[i].Hero, entry, 1, pos, MirrorWaypoints(entry.Waypoints), skills,
                    leaderTraits, personalities, map, in tuning));
            }
            return team1;
        }

        // Safety net when the EnemyDeckTable has no rows (or the picked deck assembles nobody) — mirrors Team0's
        // CharacterIds onto the opposite side (X sign flipped, "우측 배치")
        // so a match can still be assembled (enemy-preset.md §0).
        private static List<HeroCombatant> BuildMirrorFallback(IGameDataProvider data, List<HeroInfo> playerHeroes,
            SkillCatalog skills, LeaderTraitCatalog leaderTraits, PersonalityCatalog personalities)
        {
            PlayerZone zone = PlayerZone.FromData(data);
            float mirroredX = -zone.XMax;

            var team1 = new List<HeroCombatant>(playerHeroes.Count);
            for (int i = 0; i < playerHeroes.Count; i++)
            {
                float y = zone.EvenlySpacedY(i, playerHeroes.Count);
                int characterId = playerHeroes[i].Genetic.CharacterId;
                string combatantId = $"Mirror_{i}";
                team1.Add(CombatantFactory.CreateFromCharacter(data, characterId, combatantId, teamId: 1,
                    new SimVec2(mirroredX, y), skills, leaderTraits, personalities)); // mirror: the character's initial trait (§6.1) / personality (§12.1.3)
            }
            return team1;
        }
    }
}
