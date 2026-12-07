using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Round-end distribution under REAL play conditions (2026-11-18): the starter team (CharacterTable rows 1–5,
    /// as DebugStarterTeam grants) through the real assembly path (LineupDefaults.AutoFill placement + class-default
    /// AI → MatchAssembler.Build) against each real EnemyDeckTable row (picked by matchSeed parity, the same
    /// PickEnemyDeck the game uses), for every player tactic combo. Rounds run like MatchController.StartRound
    /// (CombatRng.ForRound(seed, roundIndex), shared EngageHoldMul, both teams' tactics). No between-round edits.
    /// NOT a regression test. Explicit — run by name only. Report: Logs/cli/preset-rounds.md.
    /// Since map-terrain M6 the enemy X 1100 positions are 1000 (✅M6-D1), so re-runs differ from pre-M6 reports.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class PresetRoundExperiment
    {
        private const int SeedsPerPreset = 300;

        private static readonly (string name, MoveTactic v)[] MoveOpts =
            { ("강행군", MoveTactic.ForcedMarch), ("유격", MoveTactic.Skirmish), ("방진", MoveTactic.Phalanx) };
        private static readonly (string name, OpTactic v)[] OpOpts =
        {
            ("일점사", OpTactic.FocusFire), ("폭발", OpTactic.OpeningBurst), ("보존", OpTactic.Preserve),
            ("전력", OpTactic.AllIn), ("결사", OpTactic.LastStand),
        };

        [Test, Timeout(3600000)]
        public void Run()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            Measure(data, "preset-rounds.md", "# 실제 프리셋 라운드 분포 (시작 팀 vs 적 프리셋)");
        }

        // ── Preset 2 fill-to-5 candidates (2026-11-18). Each candidate replaces preset 2 (same Id, same tactics
        //    Phalanx·Preserve); preset 1 stays so the parity pick is unchanged. Report: Logs/cli/preset2-candidates.md.
        [Test, Timeout(3600000)]
        public void RunPreset2Candidates()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            EnemyDeckData p1 = data.GetById<EnemyDeckData>(1);
            Assert.IsNotNull(p1);

            // Since map-terrain M6 the candidates are enemy deck snapshots; their X 1100 values are outside the placement
            // zone and are clamped to 1000 at assembly (✅M6-D1) — like the shipped presets 1·2 (stored as 1000). So a
            // re-run of this experiment (or of Run) no longer reproduces the pre-M6 reports (2026-11-18).
            var candidates = new[]
            {
                // A: front pair (Grar + taunt Bron) + Lina + Karl + Ines — class-default roles.
                Preset(data,
                    (1, 800f, -150f, "HoldLine", "Nearest", "Protector"),
                    (6, 800f, 150f, "HoldLine", "Nearest", "Protector"),
                    (2, 1000f, -300f, "Retreat", "HighestThreat", "Independent"),
                    (3, 1000f, 300f, "Retreat", "HighestThreat", "Avenger"),
                    (8, 1100f, 0f, "Retreat", "LowestHP", "Assistant")),
                // B: current 3 kept as-is + two healers (Ellen, Ines) — attrition.
                Preset(data,
                    (1, 800f, -150f, "HoldLine", "Nearest", "Protector"),
                    (1, 800f, 150f, "HoldLine", "Nearest", "Protector"),
                    (2, 1000f, 0f, "Flank", "Nearest", "Opportunist"),
                    (5, 1100f, -300f, "Retreat", "LowestHP", "Assistant"),
                    (8, 1100f, 300f, "Retreat", "LowestHP", "Assistant")),
                // C: current 3 kept as-is + Karl + Ellen.
                Preset(data,
                    (1, 800f, -150f, "HoldLine", "Nearest", "Protector"),
                    (1, 800f, 150f, "HoldLine", "Nearest", "Protector"),
                    (2, 1000f, 0f, "Flank", "Nearest", "Opportunist"),
                    (3, 1100f, -300f, "Retreat", "HighestThreat", "Avenger"),
                    (5, 1100f, 300f, "Retreat", "LowestHP", "Assistant")),
            };

            var sb = new StringBuilder();
            string[] names = { "A", "B", "C" };
            for (int i = 0; i < candidates.Length; i++)
            {
                var wrapped = new PresetOverrideProvider(data, new List<EnemyDeckData> { p1, candidates[i] });
                sb.Append(MeasureText(wrapped, $"# 후보 {names[i]}", onlyPresetId: 2));
                sb.AppendLine();
            }
            WriteReport("preset2-candidates.md", sb.ToString());
        }

        // x = the battle-side (right) X, as the old CSV preset stored it (EnemyDeckTestSupport stores −x).
        private static EnemyDeckData Preset(IGameDataProvider data,
            params (int c, float x, float y, string pos, string tgt, string rea)[] s)
        {
            var slots = new (int, float, float, string, string, string)[s.Length];
            for (int i = 0; i < s.Length; i++) slots[i] = (s[i].c, s[i].x, s[i].y, s[i].pos, s[i].tgt, s[i].rea);
            return EnemyDeckTestSupport.Deck(data, 2, "Phalanx", "Preserve", 0, slots);
        }

        /// <summary>Delegates everything to the real provider except the EnemyDeckTable rows.</summary>
        private sealed class PresetOverrideProvider : IGameDataProvider
        {
            private readonly IGameDataProvider _inner;
            private readonly List<EnemyDeckData> _presets;
            public PresetOverrideProvider(IGameDataProvider inner, List<EnemyDeckData> presets)
            { _inner = inner; _presets = presets; }
            public bool IsLoaded => _inner.IsLoaded;
            public T GetConstant<T>(string key, T fallback) => _inner.GetConstant(key, fallback);
            public IReadOnlyList<T> GetRows<T>() where T : class, ITableRow =>
                typeof(T) == typeof(EnemyDeckData) ? (IReadOnlyList<T>)(object)_presets : _inner.GetRows<T>();
            public T GetById<T>(int id) where T : class, IIntKeyedRow
            {
                if (typeof(T) == typeof(EnemyDeckData))
                    foreach (EnemyDeckData p in _presets) if (p.Id == id) return (T)(object)p;
                return _inner.GetById<T>(id);
            }
            public T GetByKey<T>(string key) where T : class, IStringKeyedRow => _inner.GetByKey<T>(key);
            public DefaultTacticData[] GetDefaultTactics(string classId) => _inner.GetDefaultTactics(classId);
            public MatchRewardData GetMatchReward(string pvpMode, string outcome) => _inner.GetMatchReward(pvpMode, outcome);
            public IReadOnlyList<GachaBannerCharData> GetGachaBannerChars(int bannerId) => _inner.GetGachaBannerChars(bannerId);
        }

        private static void Measure(IGameDataProvider data, string reportFile, string title) =>
            WriteReport(reportFile, MeasureText(data, title, onlyPresetId: 0));

        private static void WriteReport(string reportFile, string text)
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, reportFile);
            File.WriteAllText(path, text, new UTF8Encoding(false));
            Debug.Log($"[Experiment] {reportFile} report written: {path}");
        }

        private static string MeasureText(IGameDataProvider data, string title, int onlyPresetId)
        {
            var cfg = new MatchConfig
            {
                MaxRounds = data.GetConstant("Match_MaxRounds", 3),
                RoundLengthSeconds = data.GetConstant("Match_RoundLength_Seconds", 60f),
                TickRateHz = data.GetConstant("Combat_SimTickRate_Hz", 30f),
            };

            // Starter team with fixed HeroIds (the game uses Guids; fixed ids keep the HeroId tie-break reproducible).
            string savePath = Path.Combine(Path.GetTempPath(), $"fm_preset_rounds_{Guid.NewGuid():N}.json");
            var heroes = new HeroCollection(new SaveService(savePath));
            IReadOnlyList<CharacterData> chars = data.GetRows<CharacterData>();
            for (int i = 0; i < 5; i++)
            {
                var h = new HeroInfo();
                h.InitializeFirstGen($"H{i + 1}", "owner", chars[i].Id, chars[i].InitialPersonalityId,
                    chars[i].InitialBasicSkillId, chars[i].InitialLeaderTraitId);
                heroes.Add(h);
            }

            var presets = new List<EnemyDeckData>(data.GetRows<EnemyDeckData>());
            presets.Sort((a, b) => a.Id.CompareTo(b.Id));
            Assert.IsTrue(presets.Count > 0, "no enemy decks");

            var sb = new StringBuilder();
            sb.AppendLine(title);
            sb.AppendLine();
            sb.AppendLine($"- 플레이어 = 시작 팀(CharacterTable 1~5: {Names(chars, 5)}), 자동 배치(구역 앞줄 세로 일렬)·클래스 기본 AI. " +
                          "실제 조립 경로(`MatchAssembler.Build`).");
            sb.AppendLine($"- 적 = `EnemyDeckTable` 그대로(배치·역할·전술). 칸당 {SeedsPerPreset}판(시드만 다름, 진영 고정 = 실제 게임과 같음).");
            sb.AppendLine($"- {cfg.MaxRounds}라운드 × {cfg.RoundLengthSeconds:0}초, HP 이월, 전멸 종료. 라운드 사이 전술 편집 없음. " +
                          $"기본 전술 = {Name(TeamTactics.DefaultMove)}·{Name(TeamTactics.DefaultOp)}.");
            sb.AppendLine("- 승률 = 마지막 라운드 `WinningTeam`(시간 종료면 남은 HP 기준, 동률 0.5).");
            sb.AppendLine();

            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (EnemyDeckData p in presets)
            {
                if (onlyPresetId != 0 && p.Id != onlyPresetId) continue;
                int presetIndex = presets.IndexOf(p);
                sb.AppendLine($"## 적 덱 {p.Id} — {PresetDesc(data, p)} / 적 전술 {p.Deck?.MoveTactic}·{p.Deck?.OpTactic}");
                sb.AppendLine();
                sb.AppendLine("| 플레이어 전술 | 1R 전멸 | 2R 전멸 | 3R 전멸 | 3R 시간 종료 | 플레이어 전멸당함 | 플레이어 승률 | 평균 길이 |");
                sb.AppendLine("|---|---|---|---|---|---|---|---|");

                float[] sumEnds = new float[4];
                int sumRuns = 0;
                foreach (var (mn, mv) in MoveOpts)
                {
                    foreach (var (on, ov) in OpOpts)
                    {
                        var ends = new float[4];
                        float wins = 0f, secs = 0f, playerWiped = 0f;
                        int runs = 0;
                        for (int k = 0; k < SeedsPerPreset; k++)
                        {
                            // seed % presetCount == presetIndex → the game's own pick lands on this preset.
                            int seed = 1000 + k * presets.Count + presetIndex;
                            List<LineupEntryData> lineup = LineupDefaults.AutoFill(data, heroes);
                            MatchSetup setup = MatchAssembler.Build(data, heroes, lineup, seed, cfg, mv.ToString(), ov.ToString());
                            Assert.AreEqual(p.Id, MatchAssembler.PickEnemyDeck(data, seed).Id, "deck pick drifted");

                            var all = new List<HeroCombatant>(setup.Team0.Count + setup.Team1.Count);
                            all.AddRange(setup.Team0);
                            all.AddRange(setup.Team1);
                            float hold = setup.Tuning.EngageHoldMul;

                            RoundResult r = default;
                            int played = 0;
                            for (int round = 0; round < cfg.MaxRounds; round++)
                            {
                                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), cfg.TickInterval,
                                    cfg.RoundLengthSeconds, null, hold, hold, setup.Tuning, setup.Team0Tactics,
                                    setup.Team1Tactics, setup.TacticTuning);
                                while (!sim.Tick()) { }
                                r = sim.Result;
                                played = round + 1;
                                secs += r.ElapsedSeconds;
                                if (r.Reason == RoundEndReason.TeamWiped) break;
                            }
                            bool wiped = r.Reason == RoundEndReason.TeamWiped;
                            ends[wiped ? played - 1 : 3] += 1f;
                            if (wiped && r.WinningTeam == 1) playerWiped += 1f;
                            if (r.WinningTeam == 0) wins += 1f;
                            else if (r.WinningTeam < 0) wins += 0.5f;
                            runs++;
                        }
                        for (int e = 0; e < 4; e++) sumEnds[e] += ends[e];
                        sumRuns += runs;
                        string mark = mv == TeamTactics.DefaultMove && ov == TeamTactics.DefaultOp ? " (기본)" : "";
                        sb.AppendLine($"| {mn}·{on}{mark} | {Pct(ends[0], runs)} | {Pct(ends[1], runs)} | {Pct(ends[2], runs)} | " +
                                      $"{Pct(ends[3], runs)} | {Pct(playerWiped, runs)} | {Pct(wins, runs)} | {secs / runs:0}초 |");
                    }
                }
                sb.AppendLine($"| **15조합 평균** | **{Pct(sumEnds[0], sumRuns)}** | {Pct(sumEnds[1], sumRuns)} | {Pct(sumEnds[2], sumRuns)} | " +
                              $"{Pct(sumEnds[3], sumRuns)} | | | |");
                sb.AppendLine();
            }
            sb.AppendLine($"- 소요 {watch.Elapsed.TotalSeconds:0}초.");

            try { File.Delete(savePath); } catch (IOException) { }
            return sb.ToString();
        }

        private static string Pct(float n, int d) => d > 0 ? $"{n * 100f / d:0}%" : "-";

        private static string Name(MoveTactic m)
        {
            foreach (var (n, v) in MoveOpts) if (v == m) return n;
            return m.ToString();
        }

        private static string Name(OpTactic o)
        {
            foreach (var (n, v) in OpOpts) if (v == o) return n;
            return o.ToString();
        }

        private static string Names(IReadOnlyList<CharacterData> chars, int count)
        {
            var parts = new List<string>(count);
            for (int i = 0; i < count && i < chars.Count; i++) parts.Add(chars[i].DisplayName);
            return string.Join(", ", parts);
        }

        private static string PresetDesc(IGameDataProvider data, EnemyDeckData p)
        {
            var parts = new List<string>(5);
            foreach (HeroInfo hero in p.Heroes)
            {
                int id = hero?.Genetic?.CharacterId ?? 0;
                if (id == 0) continue;
                string name = id.ToString();
                foreach (CharacterData c in data.GetRows<CharacterData>())
                    if (c.Id == id) { name = c.DisplayName; break; }
                parts.Add(name);
            }
            return $"{parts.Count}명({string.Join(", ", parts)})";
        }
    }
}
