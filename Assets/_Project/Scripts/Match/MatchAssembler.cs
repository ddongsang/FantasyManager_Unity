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
        public static MatchSetup Build(IGameDataProvider data, IHeroCollection heroes, int matchSeed, MatchConfig cfg,
            CombatStance playerStance = CombatStance.Balanced)
        {
            // Always the normal collection-read path (2026-09-17 decision B) —
            // no empty-collection special case here. Granting a starter team
            // when the collection is empty is the entry step's job
            // (DebugStarterTeam), a separate concern (match-flow §3.2).
            List<LineupEntryData> lineup = LineupDefaults.AutoFill(data, heroes);
            return Build(data, heroes, lineup, matchSeed, cfg, playerStance);
        }

        /// <summary>
        /// Lineup-driven build (meta-ui spec §8.7). In lineup order: a HeroId
        /// missing from the collection (or duplicated) is skipped + warned; the
        /// position is clamped to the PlayerZone; tactic slots/role override the
        /// class default (empty slot list or an empty role axis keeps the class
        /// default; an unknown enum name warns and falls back per axis). At most
        /// 5 heroes are assembled.
        /// </summary>
        public static MatchSetup Build(IGameDataProvider data, IHeroCollection heroes,
            IReadOnlyList<LineupEntryData> lineup, int matchSeed, MatchConfig cfg,
            CombatStance playerStance = CombatStance.Balanced)
        {
            // skills §3.4 — one catalog per match, shared by both teams (heroes share SkillDef instances).
            SkillCatalog skills = SkillCatalog.Build(data);

            var selected = new List<HeroInfo>(MaxPlayerTeamSize);
            List<HeroCombatant> team0 = BuildPlayerTeam(data, heroes, lineup, selected, skills);
            List<HeroCombatant> team1 = BuildEnemyTeam(data, selected, matchSeed, skills, out CombatStance enemyStance);

            // Assembly-time AI resolution (combat-ai §4.3/§6.3/§13, I5): stance
            // engagement-distance multipliers + tuning read once here, forwarded
            // via MatchSetup.
            return new MatchSetup
            {
                Team0 = team0,
                Team1 = team1,
                MatchSeed = matchSeed,
                Config = cfg,
                Team0HoldMul = TeamStanceEvaluator.ResolveHoldMul(data, playerStance),
                Team1HoldMul = TeamStanceEvaluator.ResolveHoldMul(data, enemyStance),
                Tuning = CombatTuning.Resolve(data),
            };
        }

        /// <summary>
        /// Battle-draft stance (DeckPresetData.TeamStance, a CombatStance NAME) → enum.
        /// Empty = Balanced silently; unknown name = Warn + Balanced (AiEnums.ParseEnum).
        /// Assembly-time only (meta-ui §8.6, S1 memo).
        /// </summary>
        public static CombatStance ParseStance(string teamStance) =>
            AiEnums.ParseEnum(teamStance, CombatStance.Balanced);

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

        /// <summary>
        /// TacticEdit apply (meta-ui spec §8.8, S6): re-resolves Team0's AI from an edited
        /// draft. Each draft entry is matched to a Team0 combatant by HeroId → TacticSlots /
        /// Role through the SAME resolution as Build (ApplyEntryAi: empty slot list = class
        /// default, per-axis role fallback = class default role — NOT the current, possibly
        /// edited, role), then Team0HoldMul from the draft stance. Positions and lineup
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

            setup.Team0HoldMul = TeamStanceEvaluator.ResolveHoldMul(data, ParseStance(draft.TeamStance));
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
            IReadOnlyList<LineupEntryData> lineup, List<HeroInfo> selected, SkillCatalog skills)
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
                HeroCombatant combatant = CombatantFactory.Create(data, hero, teamId: 0, position: pos, skills: skills);

                // Override the class default (already resolved by Create) with the
                // lineup's edited AI — the SAME helper ApplyTactics uses (§8.8).
                ApplyEntryAi(data, combatant, entry, combatant.TacticSlots, combatant.Role);
                if (entry.TacticSlots != null && entry.TacticSlots.Count > 0)
                {
                    CombatantFactory.ReportIgnoredSkillSlots(combatant); // the lineup's own slots (once per assembly)
                }

                selected.Add(hero);
                team0.Add(combatant);
            }
            return team0;
        }

        // §3.3 — EnemyPreset consumption via PickEnemyPreset. Empty/failed
        // presets -> mirror fallback (safety net, enemy-preset.md §0).
        private static List<HeroCombatant> BuildEnemyTeam(IGameDataProvider data, List<HeroInfo> playerHeroes, int matchSeed,
            SkillCatalog skills, out CombatStance enemyStance)
        {
            EnemyPresetData picked = PickEnemyPreset(data, matchSeed);
            if (picked == null)
            {
                enemyStance = CombatStance.Balanced; // mirror fallback = no preset stance
                return BuildMirrorFallback(data, playerHeroes, skills);
            }

            enemyStance = AiEnums.ParseEnum(picked.EnemyStance, CombatStance.Balanced); // combat-ai §4.2

            var team1 = new List<HeroCombatant>(5);
            // combat-ai §4.2 — enemy role is overridden per preset slot (Position/
            // Target/Reaction); tactic slots stay class-based (as for the player).
            AddEnemySlot(data, skills, team1, picked.Id, 0, picked.Slot0_CharId, picked.Slot0_PosX, picked.Slot0_PosY,
                picked.Slot0_Position, picked.Slot0_Target, picked.Slot0_Reaction);
            AddEnemySlot(data, skills, team1, picked.Id, 1, picked.Slot1_CharId, picked.Slot1_PosX, picked.Slot1_PosY,
                picked.Slot1_Position, picked.Slot1_Target, picked.Slot1_Reaction);
            AddEnemySlot(data, skills, team1, picked.Id, 2, picked.Slot2_CharId, picked.Slot2_PosX, picked.Slot2_PosY,
                picked.Slot2_Position, picked.Slot2_Target, picked.Slot2_Reaction);
            AddEnemySlot(data, skills, team1, picked.Id, 3, picked.Slot3_CharId, picked.Slot3_PosX, picked.Slot3_PosY,
                picked.Slot3_Position, picked.Slot3_Target, picked.Slot3_Reaction);
            AddEnemySlot(data, skills, team1, picked.Id, 4, picked.Slot4_CharId, picked.Slot4_PosX, picked.Slot4_PosY,
                picked.Slot4_Position, picked.Slot4_Target, picked.Slot4_Reaction);

            return team1;
        }

        private static void AddEnemySlot(IGameDataProvider data, SkillCatalog skills, List<HeroCombatant> team1, int presetId,
            int slotIndex, int charId, float posX, float posY, string posBehavior, string targetPriority, string reaction)
        {
            if (charId == 0) return; // empty slot -> skip

            string combatantId = $"E{presetId}_{slotIndex}";
            // Enemy presets carry both skills too (skills §3.4); tactic slots stay class-default, so the auto
            // flags computed by the factory stand (only the role is overridden below).
            HeroCombatant combatant = CombatantFactory.CreateFromCharacter(data, charId, combatantId, teamId: 1,
                new SimVec2(posX, posY), skills);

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
            SkillCatalog skills)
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
                    new SimVec2(mirroredX, y), skills));
            }
            return team1;
        }
    }
}
