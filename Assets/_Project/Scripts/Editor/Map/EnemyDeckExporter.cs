using System;
using System.Collections.Generic;
using System.IO;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Match;
using FantasyManager.Meta;
using UnityEditor;
using UnityEngine;

namespace FantasyManager.Editor.Map
{
    /// <summary>Outcome of one enemy deck export (map-terrain §10.1). <see cref="Messages"/> = the lines the window shows.</summary>
    public sealed class EnemyDeckExportResult
    {
        public bool Success;
        public int NewId;
        public bool Written;
        public readonly List<string> Messages = new List<string>();
    }

    /// <summary>
    /// Save deck preset → <c>EnemyDeckTable.json</c> row (map-terrain §10.1, ✅M6-D2/D3). Static and window-free so it is
    /// unit-testable; <see cref="Export"/> takes the table path + game data as a seam (tests never touch the real file).
    /// Conversion = full deep copy of the lineup heroes' <see cref="HeroInfo"/> and the lineup (§2.4): hero ids →
    /// <c>E{Id}_{k}</c> (k = lineup order after dropping heroes missing from the save), personal fields cleared
    /// (OwnerPlayerId "enemy", BreedCooldownEndsAtTicks / AcquiredAtTicks / Badges / Experience 0, Equipment empty),
    /// coordinates unchanged (player side), InUse true, leader = <see cref="DeckLeaderRules.Resolve"/> then renamed.
    /// Order: read table → append → §8.2 → only when it passes rewrite the whole file (rows by Id). A failure writes nothing.
    /// </summary>
    public static class EnemyDeckExporter
    {
        public const string EnemyOwnerId = "enemy";
        public const string TableAssetPath = GeneratedDataCheck.EnemyDeckTablePath;

        public static string DefaultTablePath =>
            Path.Combine(MapSourceCollector.ProjectRoot, TableAssetPath.Replace('/', Path.DirectorySeparatorChar));

        // ── Save access / labels ───────────────────────────────────────────

        /// <summary>Reads the save with the same <c>JsonUtility</c> path the game uses (<c>SaveService</c>). False + message when unreadable.</summary>
        public static bool TryReadSave(string path, out SaveData save, out string error)
        {
            save = null;
            error = null;
            try
            {
                if (!File.Exists(path))
                {
                    error = "세이브 파일이 없습니다.";
                    return false;
                }
                save = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                if (save == null)
                {
                    error = "세이브 파일이 비어 있습니다.";
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        /// <summary>The InUse preset indices of the save, ascending.</summary>
        public static List<int> UsablePresetIndices(SaveData save)
        {
            var list = new List<int>();
            if (save?.DeckPresets == null) return list;
            for (int i = 0; i < save.DeckPresets.Count; i++)
            {
                if (save.DeckPresets[i] != null && save.DeckPresets[i].InUse) list.Add(i);
            }
            return list;
        }

        /// <summary>Dropdown label "N번 — 영웅 이름들(명 수)" (first three names, then "…"). N = index + 1.</summary>
        public static string PresetLabel(SaveData save, int index, EnemyDeckGameData gameData)
        {
            DeckPresetData preset = save.DeckPresets[index];
            var names = new List<string>();
            int count = 0;
            if (preset.Heroes != null)
            {
                foreach (LineupEntryData entry in preset.Heroes)
                {
                    if (entry == null) continue;
                    count++;
                    if (names.Count >= 3) continue;
                    HeroInfo hero = FindHero(save, entry.HeroId);
                    names.Add(hero != null ? HeroName(hero, gameData) : "(없음)");
                }
            }
            string joined = string.Join("·", names) + (count > names.Count ? "·…" : string.Empty);
            return $"{index + 1}번 — {joined}({count}명)";
        }

        /// <summary><see cref="HeroInfo.DisplayName"/> or, when empty, the character's table name.</summary>
        public static string HeroName(HeroInfo hero, EnemyDeckGameData gameData)
        {
            if (!string.IsNullOrEmpty(hero.DisplayName)) return hero.DisplayName;
            int id = hero.Genetic != null ? hero.Genetic.CharacterId : 0;
            if (gameData != null && gameData.CharacterNames.TryGetValue(id, out string name) && !string.IsNullOrEmpty(name)) return name;
            return $"캐릭터 {id}";
        }

        // ── Export ─────────────────────────────────────────────────────────

        /// <summary>
        /// Project entry point (window): <see cref="Export"/> on the real table + game data, then Unity re-imports the file
        /// and the §5.5 verification result file is rewritten (full <see cref="GeneratedDataCheck"/> run — hashes include the new table).
        /// </summary>
        public static EnemyDeckExportResult ExportToProject(SaveData save, int presetIndex, string deckName)
        {
            EnemyDeckExportResult result = Export(save, presetIndex, deckName, DefaultTablePath, EnemyDeckGameData.Load());
            if (!result.Success)
            {
                foreach (string m in result.Messages) Log.Error($"EnemyDeckExporter: {m}");
                return result;
            }

            AssetDatabase.ImportAsset(TableAssetPath, ImportAssetOptions.ForceUpdate);
            Log.Info($"EnemyDeckExporter: added enemy deck {result.NewId} to {TableAssetPath}.");

            GeneratedDataResult check = GeneratedDataCheck.RunAndWriteResult();
            if (!check.passed)
            {
                string note = $"검증 결과 파일: 실패 ({check.errorCount}건) — FantasyManager/Map/Validate Generated Data 로 확인하세요. (적 덱 표 자체는 저장됨)";
                result.Messages.Add(note);
                Log.Warn($"EnemyDeckExporter: {note}");
            }
            return result;
        }

        /// <summary>Testable core (no AssetDatabase, no result file). See the class summary for the order and the conversion.</summary>
        public static EnemyDeckExportResult Export(SaveData save, int presetIndex, string deckName, string tablePath, EnemyDeckGameData gameData)
        {
            var result = new EnemyDeckExportResult();

            if (save == null) return Fail(result, "세이브가 없습니다.");
            if (save.DeckPresets == null || presetIndex < 0 || presetIndex >= save.DeckPresets.Count)
                return Fail(result, $"덱 프리셋 {presetIndex + 1}번이 세이브에 없습니다.");
            DeckPresetData preset = save.DeckPresets[presetIndex];
            if (preset == null || !preset.InUse) return Fail(result, $"덱 프리셋 {presetIndex + 1}번은 사용 중인 슬롯이 아닙니다.");

            // ✅M6-G10: a missing / unreadable table fails the export — no new file is created.
            if (!EnemyDeckTableFile.TryRead(tablePath, out List<EnemyDeckData> rows, out string readError))
                return Fail(result, readError);

            int newId = NextId(rows);

            // ✅M6-G12: the lineup is selected by the SAME function the match uses (MatchAssembler.SelectLineup — a HeroId
            // not in the save is skipped, a second row of the same hero is skipped, at most 5 are kept), so the enemy deck
            // is exactly what the player fought with. Skipped rows are reported in the result lines.
            var picks = new List<MatchAssembler.LineupPick>();
            MatchAssembler.SelectLineup(preset.Heroes, id => FindHero(save, id), "export", warn: false, picks);

            var heroes = new List<HeroInfo>();
            var lineup = new List<LineupEntryData>();
            var originalIds = new List<string>();
            var renamed = new Dictionary<string, string>(StringComparer.Ordinal);

            for (int k = 0; k < picks.Count; k++)
            {
                LineupEntryData entry = picks[k].Entry;
                string newHeroId = $"E{newId}_{k}";
                heroes.Add(CopyHero(picks[k].Hero, newHeroId));

                LineupEntryData copy = entry.DeepCopy();
                copy.HeroId = newHeroId;
                lineup.Add(copy);

                originalIds.Add(entry.HeroId);
                renamed.TryAdd(entry.HeroId, newHeroId);
            }
            ReportSkipped(save, preset.Heroes, picks, result.Messages);
            if (heroes.Count == 0) return Fail(result, "라인업에서 세이브에 남아 있는 영웅이 0명입니다.");

            // Leader (✅M6-D3): empty / not in the lineup → DeckLeaderRules.Resolve, then the renamed id.
            string leader = DeckLeaderRules.Resolve(originalIds, preset.LeaderHeroId);
            if (leader == null || !renamed.TryGetValue(leader, out string newLeader))
                return Fail(result, "리더를 정하지 못했습니다.");

            var row = new EnemyDeckData
            {
                Id = newId,
                Name = string.IsNullOrWhiteSpace(deckName) ? $"Deck {newId}" : deckName.Trim(),
                Heroes = heroes,
                Deck = new DeckPresetData
                {
                    InUse = true,
                    Heroes = lineup,
                    MoveTactic = preset.MoveTactic,
                    OpTactic = preset.OpTactic,
                    LeaderHeroId = newLeader,
                },
            };

            rows.Add(row);
            rows.Sort((a, b) => (a?.Id ?? 0).CompareTo(b?.Id ?? 0));

            // §8.2 over the whole table (hand-written rows too) — any Error → nothing is written.
            var input = new EnemyDeckValidationInput { Rows = rows, GameData = gameData ?? new EnemyDeckGameData() };
            var warnings = new List<string>();
            var errors = new List<string>();
            foreach (DataIssue issue in EnemyDeckValidator.Validate(input))
                (issue.IsError ? errors : warnings).Add(issue.Message);
            if (errors.Count > 0)
            {
                result.Messages.Add($"적 덱 검사 실패 ({errors.Count}건) — 파일을 쓰지 않았습니다.");
                result.Messages.AddRange(errors);
                return result;
            }

            try
            {
                EnemyDeckTableFile.Write(tablePath, rows);
            }
            catch (Exception e)
            {
                return Fail(result, $"EnemyDeckTable.json을 쓰지 못했습니다 — {e.Message}");
            }

            result.Success = true;
            result.Written = true;
            result.NewId = newId;
            foreach (string w in warnings) result.Messages.Add($"경고: {w}");
            return result;
        }

        // Result lines for the lineup rows SelectLineup did not accept: hero missing from the save / same hero already picked / beyond 5.
        private static void ReportSkipped(SaveData save, List<LineupEntryData> lineup, List<MatchAssembler.LineupPick> picks, List<string> messages)
        {
            if (lineup == null) return;
            foreach (LineupEntryData entry in lineup)
            {
                if (entry == null) continue;

                bool picked = false;
                foreach (MatchAssembler.LineupPick p in picks)
                {
                    if (ReferenceEquals(p.Entry, entry)) { picked = true; break; }
                }
                if (picked) continue;

                HeroInfo hero = FindHero(save, entry.HeroId);
                if (hero == null)
                {
                    messages.Add($"라인업의 영웅 '{entry.HeroId}'이(가) 세이브에 없어 뺐습니다.");
                    continue;
                }

                bool duplicate = false;
                foreach (MatchAssembler.LineupPick p in picks)
                {
                    if (ReferenceEquals(p.Hero, hero)) { duplicate = true; break; }
                }
                messages.Add(duplicate
                    ? $"라인업에 영웅 '{entry.HeroId}'이(가) 두 번 있어 두 번째 줄을 뺐습니다."
                    : $"라인업이 {EnemyDeckValidator.MaxHeroes}명을 넘어 영웅 '{entry.HeroId}'부터 뒤는 뺐습니다.");
            }
        }

        private static EnemyDeckExportResult Fail(EnemyDeckExportResult result, string message)
        {
            result.Success = false;
            result.Messages.Add(message);
            return result;
        }

        // Existing max Id + 1 (Ids ≤ 0 do not count; an empty table starts at 1).
        private static int NextId(List<EnemyDeckData> rows)
        {
            int max = 0;
            foreach (EnemyDeckData r in rows)
            {
                if (r != null && r.Id > max) max = r.Id;
            }
            return max + 1;
        }

        private static HeroInfo FindHero(SaveData save, string heroId)
        {
            if (save.Heroes == null || string.IsNullOrEmpty(heroId)) return null;
            foreach (HeroInfo h in save.Heroes)
            {
                if (h != null && h.HeroId == heroId) return h;
            }
            return null;
        }

        // Deep copy through the save's own serializer (every field of HeroInfo is JsonUtility data), then the §2.4 clearing.
        private static HeroInfo CopyHero(HeroInfo source, string newHeroId)
        {
            HeroInfo copy = JsonUtility.FromJson<HeroInfo>(JsonUtility.ToJson(source));
            copy.HeroId = newHeroId;
            copy.OwnerPlayerId = EnemyOwnerId;
            copy.BreedCooldownEndsAtTicks = 0;
            copy.AcquiredAtTicks = 0;
            copy.Badges = 0;
            copy.Experience = 0;
            copy.Equipment = new List<EquipmentSlot>();
            return copy;
        }
    }
}
