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
        /// the picked preset.
        /// Leader (deck-leader §6.1): player = DeckLeaderRules.Resolve(the ACTUALLY assembled Team0 ids in order,
        /// <paramref name="leaderHeroId"/>) — a leader dropped by assembly (deleted / duplicate) or none given → the
        /// first assembled hero, silently; enemy = the preset's LeaderSlot hero (out of range / empty slot → Warn +
        /// first assembled hero); mirror fallback → first hero. Every hero's LeaderTrait is resolved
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

            // Resolved before the teams: the waypoint Normalize needs the arena (map-terrain §4.3). Same single
            // Resolve as before, only earlier (pure data read).
            CombatTuning tuning = CombatTuning.Resolve(data);

            var selected = new List<HeroInfo>(MaxPlayerTeamSize);
            List<HeroCombatant> team0 = BuildPlayerTeam(data, heroes, lineup, selected, skills, leaderTraits, map,
                in tuning);
            // Enemy waypoints: the current CSV preset has none → every enemy's Pending stays empty (snapshots = M6, §10.2).
            List<HeroCombatant> team1 = BuildEnemyTeam(data, selected, matchSeed, skills, leaderTraits,
                out TeamTactics enemySlots, out string enemyLeaderId);
            // map-terrain §6.4 ✅N8 — enemy placement off blocked cells (team 1, the X-mirrored PlayerZone), once here.
            // Player positions are NOT moved here: the Setup screen already did (rule 3), the sim sees the draft values.
            if (map != null) RelocateEnemiesOffBlockedCells(team1, map, PlayerZone.FromData(data));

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
        /// Deterministic enemy preset pick (match-flow §3.3): matchSeed %
        /// count over presets sorted by Id. Public so the Setup preview and the
        /// real assembly use the SAME function — preview = actual (meta-ui
        /// §8.7). Null when no presets exist (caller falls back to mirror).
        /// </summary>
        public static EnemyPresetData PickEnemyPreset(IGameDataProvider data, int matchSeed)
        {
            IReadOnlyList<EnemyPresetData> presets = data.GetRows<EnemyPresetData>();
            if (presets == null || presets.Count == 0) return null;

            var sorted = new List<EnemyPresetData>(presets);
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
        /// <see cref="PickEnemyPreset"/> — so the map and the enemy preset are not tied together. No CombatRng (meta-side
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
        /// map-terrain §6.4 ✅N8 (enemy side) — every Team1 combatant whose team-1 cell is blocked moves to the nearest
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

        private static List<HeroCombatant> BuildPlayerTeam(IGameDataProvider data, IHeroCollection heroes,
            IReadOnlyList<LineupEntryData> lineup, List<HeroInfo> selected, SkillCatalog skills,
            LeaderTraitCatalog leaderTraits, SimMap map, in CombatTuning tuning)
        {
            var team0 = new List<HeroCombatant>(MaxPlayerTeamSize);
            if (lineup == null) return team0;

            PlayerZone zone = PlayerZone.FromData(data);
            for (int i = 0; i < lineup.Count; i++)
            {
                LineupEntryData entry = lineup[i];
                if (entry == null) continue;

                if (team0.Count >= MaxPlayerTeamSize)
                {
                    Log.Warn($"[Match] MatchAssembler: lineup has more than {MaxPlayerTeamSize} heroes; " +
                        $"entry '{entry.HeroId}' and later are ignored.");
                    break;
                }

                HeroInfo hero = !string.IsNullOrEmpty(entry.HeroId) ? heroes?.Get(entry.HeroId) : null;
                if (hero == null)
                {
                    // Deleted/unknown hero referenced by a saved preset (meta-ui §3.2).
                    Log.Warn($"[Match] MatchAssembler: lineup hero '{entry.HeroId}' not in collection — skipped.");
                    continue;
                }
                if (selected.Contains(hero))
                {
                    Log.Warn($"[Match] MatchAssembler: duplicate lineup hero '{entry.HeroId}' — skipped.");
                    continue;
                }

                var pos = new SimVec2(zone.ClampX(entry.PosX), zone.ClampY(entry.PosY));
                HeroCombatant combatant = CombatantFactory.Create(data, hero, teamId: 0, position: pos, skills: skills,
                    leaderTraits: leaderTraits);

                // Override the class default (already resolved by Create) with the
                // lineup's edited AI — the SAME helper ApplyTactics uses (§8.8).
                ApplyEntryAi(data, combatant, entry, combatant.TacticSlots, combatant.Role);
                if (entry.TacticSlots != null && entry.TacticSlots.Count > 0)
                {
                    CombatantFactory.ReportIgnoredSkillSlots(combatant); // the lineup's own slots (once per assembly)
                }

                // map-terrain §4.4 — the draft's waypoints → round 1 (the sim ctor moves Pending into the route).
                combatant.PendingWaypoints = WaypointRules.Normalize(entry.Waypoints, map, 0, in tuning, entry.HeroId);

                selected.Add(hero);
                team0.Add(combatant);
            }
            return team0;
        }

        // §3.3 — EnemyPreset consumption via PickEnemyPreset. Empty/failed
        // presets -> mirror fallback (safety net, enemy-preset.md §0).
        private static List<HeroCombatant> BuildEnemyTeam(IGameDataProvider data, List<HeroInfo> playerHeroes, int matchSeed,
            SkillCatalog skills, LeaderTraitCatalog leaderTraits, out TeamTactics enemySlots, out string leaderId)
        {
            EnemyPresetData picked = PickEnemyPreset(data, matchSeed);
            if (picked == null)
            {
                enemySlots = TeamTactics.Default(); // mirror fallback = no preset → default tactics (team-tactics §10)
                List<HeroCombatant> mirror = BuildMirrorFallback(data, playerHeroes, skills, leaderTraits);
                leaderId = FirstHeroId(mirror);     // deck-leader §6.1 — mirror: first hero
                return mirror;
            }

            // team-tactics §2.4 — unlike the player draft, an EMPTY preset cell warns too (un-reimported JSON / data hole).
            if (string.IsNullOrEmpty(picked.EnemyMoveTactic) || string.IsNullOrEmpty(picked.EnemyOpTactic))
            {
                Log.Warn($"[Match] MatchAssembler: enemy preset {picked.Id} has an empty tactic cell " +
                    $"(move '{picked.EnemyMoveTactic}', op '{picked.EnemyOpTactic}') -> default tactic.");
            }
            enemySlots = ParseTactics(picked.EnemyMoveTactic, picked.EnemyOpTactic);

            var team1 = new List<HeroCombatant>(5);
            // combat-ai §4.2 — enemy role is overridden per preset slot (Position/
            // Target/Reaction); tactic slots stay class-based (as for the player).
            AddEnemySlot(data, skills, leaderTraits, team1, picked.Id, 0, picked.Slot0_CharId, picked.Slot0_PosX, picked.Slot0_PosY,
                picked.Slot0_Position, picked.Slot0_Target, picked.Slot0_Reaction);
            AddEnemySlot(data, skills, leaderTraits, team1, picked.Id, 1, picked.Slot1_CharId, picked.Slot1_PosX, picked.Slot1_PosY,
                picked.Slot1_Position, picked.Slot1_Target, picked.Slot1_Reaction);
            AddEnemySlot(data, skills, leaderTraits, team1, picked.Id, 2, picked.Slot2_CharId, picked.Slot2_PosX, picked.Slot2_PosY,
                picked.Slot2_Position, picked.Slot2_Target, picked.Slot2_Reaction);
            AddEnemySlot(data, skills, leaderTraits, team1, picked.Id, 3, picked.Slot3_CharId, picked.Slot3_PosX, picked.Slot3_PosY,
                picked.Slot3_Position, picked.Slot3_Target, picked.Slot3_Reaction);
            AddEnemySlot(data, skills, leaderTraits, team1, picked.Id, 4, picked.Slot4_CharId, picked.Slot4_PosX, picked.Slot4_PosY,
                picked.Slot4_Position, picked.Slot4_Target, picked.Slot4_Reaction);

            leaderId = ResolveEnemyLeader(picked, team1);
            return team1;
        }

        // deck-leader §3.3 / §6.1 — the preset's LeaderSlot (0~4) names the leader; out of range or an empty slot
        // (CharId 0) → Warn + the first assembled hero. A filled slot is always assembled (AddEnemySlot skips only
        // CharId 0), so its combatant id E{preset}_{slot} is in team1.
        private static string ResolveEnemyLeader(EnemyPresetData picked, List<HeroCombatant> team1)
        {
            int slot = picked.LeaderSlot;
            if (slot >= 0 && slot <= 4 && SlotCharId(picked, slot) != 0) return EnemyCombatantId(picked.Id, slot);

            string first = FirstHeroId(team1);
            Log.Warn($"[Match] MatchAssembler: enemy preset {picked.Id} LeaderSlot {slot} is out of range or an empty slot " +
                $"-> leader = first assembled hero '{first ?? "-"}'.");
            return first;
        }

        private static int SlotCharId(EnemyPresetData p, int slot)
        {
            switch (slot)
            {
                case 0: return p.Slot0_CharId;
                case 1: return p.Slot1_CharId;
                case 2: return p.Slot2_CharId;
                case 3: return p.Slot3_CharId;
                case 4: return p.Slot4_CharId;
                default: return 0;
            }
        }

        private static string EnemyCombatantId(int presetId, int slotIndex) => $"E{presetId}_{slotIndex}";

        private static void AddEnemySlot(IGameDataProvider data, SkillCatalog skills, LeaderTraitCatalog leaderTraits,
            List<HeroCombatant> team1, int presetId, int slotIndex, int charId, float posX, float posY, string posBehavior,
            string targetPriority, string reaction)
        {
            if (charId == 0) return; // empty slot -> skip

            string combatantId = EnemyCombatantId(presetId, slotIndex);
            // Enemy presets carry both skills too (skills §3.4); tactic slots stay class-default, so the auto
            // flags computed by the factory stand (only the role is overridden below).
            HeroCombatant combatant = CombatantFactory.CreateFromCharacter(data, charId, combatantId, teamId: 1,
                new SimVec2(posX, posY), skills, leaderTraits);

            // Override the class-default role with the preset slot's role (§4.2).
            // Fallback = the fixed FallbackRole (HoldLine/Nearest/Independent),
            // unchanged from the pre-8단계 behavior.
            combatant.Role = CombatantFactory.ResolveRole(posBehavior, targetPriority, reaction,
                CombatantFactory.FallbackRole);

            team1.Add(combatant);
        }

        // Safety net when the EnemyPresetTable rows are empty/unloaded — mirrors Team0's
        // CharacterIds onto the opposite side (X sign flipped, "우측 배치")
        // so a match can still be assembled (enemy-preset.md §0).
        private static List<HeroCombatant> BuildMirrorFallback(IGameDataProvider data, List<HeroInfo> playerHeroes,
            SkillCatalog skills, LeaderTraitCatalog leaderTraits)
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
                    new SimVec2(mirroredX, y), skills, leaderTraits)); // mirror: the character's initial trait (§6.1)
            }
            return team1;
        }
    }
}
