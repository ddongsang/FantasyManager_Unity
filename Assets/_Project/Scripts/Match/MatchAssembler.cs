using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;

namespace FantasyManager.Match
{
    /// <summary>
    /// Locator-free match assembly (match-flow spec §3) — takes
    /// IGameDataProvider/IHeroCollection as parameters (1단계 rule,
    /// CombatantFactory precedent), never touches GameServices. Pure static.
    /// </summary>
    public static class MatchAssembler
    {
        private const int MaxPlayerTeamSize = 5; // design §2 — 5 heroes per match

        public static MatchSetup Build(IGameDataProvider data, IHeroCollection heroes, int matchSeed, MatchConfig cfg,
            CombatStance playerStance = CombatStance.Balanced)
        {
            IReadOnlyList<HeroInfo> all = heroes.GetAll();
            int playerCount = Math.Min(all.Count, MaxPlayerTeamSize);

            // Always the normal collection-read path (2026-09-17 decision B) —
            // no empty-collection special case here. Granting a starter team
            // when the collection is empty is the entry step's job
            // (DebugStarterTeam), a separate concern (spec §3.2).
            var selected = new List<HeroInfo>(playerCount);
            for (int i = 0; i < playerCount; i++)
            {
                selected.Add(all[i]);
            }

            List<HeroCombatant> team0 = BuildPlayerTeam(data, selected);
            List<HeroCombatant> team1 = BuildEnemyTeam(data, selected, matchSeed, out CombatStance enemyStance);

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

        // §3.2 — code placement: a vertical evenly-spaced line, at the front
        // edge of the player zone (XMax — nearest the opposing side). Free
        // drag placement is 8단계.
        private static List<HeroCombatant> BuildPlayerTeam(IGameDataProvider data, List<HeroInfo> selected)
        {
            (_, float xMax, float yMin, float yMax) = ReadPlayerZone(data);
            float x = xMax;

            var team0 = new List<HeroCombatant>(selected.Count);
            for (int i = 0; i < selected.Count; i++)
            {
                float y = EvenlySpacedY(i, selected.Count, yMin, yMax);
                team0.Add(CombatantFactory.Create(data, selected[i], teamId: 0, position: new SimVec2(x, y)));
            }
            return team0;
        }

        // §3.3 — EnemyPreset consumption: matchSeed % sortedCount selects the
        // preset deterministically (server re-simulation parity). Empty/failed
        // presets -> mirror fallback (safety net, enemy-preset.md §0).
        private static List<HeroCombatant> BuildEnemyTeam(IGameDataProvider data, List<HeroInfo> playerHeroes, int matchSeed,
            out CombatStance enemyStance)
        {
            IReadOnlyList<EnemyPresetData> presets = data.EnemyPresets;
            if (presets == null || presets.Count == 0)
            {
                enemyStance = CombatStance.Balanced; // mirror fallback = no preset stance
                return BuildMirrorFallback(data, playerHeroes);
            }

            var sorted = new List<EnemyPresetData>(presets);
            sorted.Sort((a, b) => a.Id.CompareTo(b.Id)); // determinism: stable id order before the modulo pick

            // (matchSeed & int.MaxValue), not Math.Abs — Abs(int.MinValue) throws;
            // masking the sign bit is a deterministic non-negative index.
            int index = (matchSeed & int.MaxValue) % sorted.Count;
            EnemyPresetData picked = sorted[index];
            enemyStance = AiEnums.ParseEnum(picked.EnemyStance, CombatStance.Balanced); // combat-ai §4.2

            var team1 = new List<HeroCombatant>(5);
            // combat-ai §4.2 — enemy role is overridden per preset slot (Position/
            // Target/Reaction); tactic slots stay class-based (as for the player).
            AddEnemySlot(data, team1, picked.Id, 0, picked.Slot0_CharId, picked.Slot0_PosX, picked.Slot0_PosY,
                picked.Slot0_Position, picked.Slot0_Target, picked.Slot0_Reaction);
            AddEnemySlot(data, team1, picked.Id, 1, picked.Slot1_CharId, picked.Slot1_PosX, picked.Slot1_PosY,
                picked.Slot1_Position, picked.Slot1_Target, picked.Slot1_Reaction);
            AddEnemySlot(data, team1, picked.Id, 2, picked.Slot2_CharId, picked.Slot2_PosX, picked.Slot2_PosY,
                picked.Slot2_Position, picked.Slot2_Target, picked.Slot2_Reaction);
            AddEnemySlot(data, team1, picked.Id, 3, picked.Slot3_CharId, picked.Slot3_PosX, picked.Slot3_PosY,
                picked.Slot3_Position, picked.Slot3_Target, picked.Slot3_Reaction);
            AddEnemySlot(data, team1, picked.Id, 4, picked.Slot4_CharId, picked.Slot4_PosX, picked.Slot4_PosY,
                picked.Slot4_Position, picked.Slot4_Target, picked.Slot4_Reaction);

            return team1;
        }

        private static void AddEnemySlot(IGameDataProvider data, List<HeroCombatant> team1, int presetId, int slotIndex,
            int charId, float posX, float posY, string posBehavior, string targetPriority, string reaction)
        {
            if (charId == 0) return; // empty slot -> skip

            string combatantId = $"E{presetId}_{slotIndex}";
            HeroCombatant combatant = CombatantFactory.CreateFromCharacter(data, charId, combatantId, teamId: 1, new SimVec2(posX, posY));

            // Override the class-default role with the preset slot's role (§4.2).
            combatant.Role = new HeroRoleAssignment(
                AiEnums.ParseEnum(posBehavior, PositionBehavior.HoldLine),
                AiEnums.ParseEnum(targetPriority, TargetPriority.Nearest),
                AiEnums.ParseEnum(reaction, ReactionPattern.Independent));

            team1.Add(combatant);
        }

        // Safety net when EnemyPresets is empty/unloaded — mirrors Team0's
        // CharacterIds onto the opposite side (X sign flipped, "우측 배치")
        // so a match can still be assembled (enemy-preset.md §0).
        private static List<HeroCombatant> BuildMirrorFallback(IGameDataProvider data, List<HeroInfo> playerHeroes)
        {
            (_, float xMax, float yMin, float yMax) = ReadPlayerZone(data);
            float mirroredX = -xMax;

            var team1 = new List<HeroCombatant>(playerHeroes.Count);
            for (int i = 0; i < playerHeroes.Count; i++)
            {
                float y = EvenlySpacedY(i, playerHeroes.Count, yMin, yMax);
                int characterId = playerHeroes[i].Genetic.CharacterId;
                string combatantId = $"Mirror_{i}";
                team1.Add(CombatantFactory.CreateFromCharacter(data, characterId, combatantId, teamId: 1, new SimVec2(mirroredX, y)));
            }
            return team1;
        }

        private static (float xMin, float xMax, float yMin, float yMax) ReadPlayerZone(IGameDataProvider data)
        {
            float xMin = data.GetConstant("Match_PlayerZone_XMin", -1000f);
            float xMax = data.GetConstant("Match_PlayerZone_XMax", -200f);
            float yMin = data.GetConstant("Match_PlayerZone_YMin", -700f);
            float yMax = data.GetConstant("Match_PlayerZone_YMax", 700f);
            return (xMin, xMax, yMin, yMax);
        }

        private static float EvenlySpacedY(int index, int count, float yMin, float yMax)
        {
            if (count <= 1) return (yMin + yMax) * 0.5f;
            return yMin + (yMax - yMin) * index / (count - 1);
        }
    }
}
