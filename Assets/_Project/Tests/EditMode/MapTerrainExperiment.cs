using System;
using System.Collections.Generic;
using System.Diagnostics;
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
using Debug = UnityEngine.Debug;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Map terrain M3 measurement (map-terrain spec §16) — NOT a regression test. Open map vs the two grey-box maps
    /// (committed MapTable.json, read directly — BundledJsonProvider registration is M5):
    ///   M3-1 side fairness (mirror matchups), M3-2 real matches (starter team vs presets × 15 tactic combos),
    ///   M3-3 melee-vs-ranged matchup, M3-4 cost (sim time, A* searches per tick).
    /// The assembly path is unchanged (MatchAssembler takes no map before M5); the map is handed straight to every
    /// round's CombatSimulation. Heroes starting inside an obstacle are left to the sim's push-out (✅QM2) and counted.
    /// Explicit — run by name only. Report: Logs/cli/map-m3.md.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class MapTerrainExperiment
    {
        private const int Seeds = 300;
        private const int MaxRounds = 3;
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;

        private static readonly (string name, MoveTactic v)[] MoveOpts =
            { ("강행군", MoveTactic.ForcedMarch), ("유격", MoveTactic.Skirmish), ("방진", MoveTactic.Phalanx) };
        private static readonly (string name, OpTactic v)[] OpOpts =
        {
            ("일점사", OpTactic.FocusFire), ("폭발", OpTactic.OpeningBurst), ("보존", OpTactic.Preserve),
            ("전력", OpTactic.AllIn), ("결사", OpTactic.LastStand),
        };

        // Same layout / compositions as SideBiasExperiment and TeamTacticVerifyExperiment.
        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };
        private static readonly int[] Ranged = { 6, 2, 3, 2, 5 };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };

        private struct Unit
        {
            public int CharId;
            public string Position, Target, Reaction;
            public Unit(int charId, string pos = null, string tgt = null, string rea = null)
            {
                CharId = charId; Position = pos; Target = tgt; Reaction = rea;
            }
        }

        private static readonly Unit[] Mixed =
        {
            new Unit(6, "HoldLine", "Nearest", "Protector"), new Unit(4, "Flank", "LowestHP", "Opportunist"),
            new Unit(3, "Retreat", "HighestThreat", "Avenger"), new Unit(2, "Retreat", "HighestThreat", "Independent"),
            new Unit(5, "Retreat", "LowestHP", "Assistant"),
        };

        private static Unit[] ClassDefault(int[] ids)
        {
            var u = new Unit[ids.Length];
            for (int i = 0; i < ids.Length; i++) u[i] = new Unit(ids[i]);
            return u;
        }

        /// <summary>Per-map accumulated cost (M3-4).</summary>
        private sealed class Cost
        {
            public long Matches, Ticks, Searches, Ms;
            public int MaxPerTick;
        }

        private struct MapCase
        {
            public string Name;
            public SimMap Map;   // null = open map
        }

        private struct Outcome
        {
            public RoundResult Last;
            public int RoundsPlayed;
            public float Seconds;
        }

        [Test, Timeout(7200000)]
        public void Run()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            TeamTacticTuning tt = TeamTacticTuning.Resolve(data);

            List<MapCase> maps = LoadMaps(tuning);
            var costs = new Dictionary<string, Cost>();
            foreach (MapCase m in maps) costs[m.Name] = new Cost();

            var total = Stopwatch.StartNew();
            var sb = new StringBuilder();
            sb.AppendLine("# 맵 M3 측정 (map-terrain §16)");
            sb.AppendLine();
            sb.AppendLine($"- 맵: {string.Join(" · ", maps.ConvertAll(m => m.Name))}. 맵은 커밋된 `MapTable.json` → `MapFactory.Create`, 모든 라운드에 같은 `SimMap`.");
            sb.AppendLine($"- 경기 = {MaxRounds}라운드 × {RoundLength:0}초, HP·위치 이월, 전멸 종료, 같은 속도 선후 = `TieFirstTeam(seed, round)` (실제 매치와 같음).");
            sb.AppendLine("- 장애물 안에서 시작한 영웅은 sim 밀어내기에 맡김(✅QM2). 잡음 기준 ±6%p(시드 300).");
            sb.AppendLine();

            // ── M3-1 side fairness ──
            sb.AppendLine("## M3-1 진영 공정 (거울, 기본 전술)");
            sb.AppendLine();
            sb.AppendLine($"칸 = team0 승률 / 1R·2R·3R 전멸·시간 종료 / 평균 길이. 시드 {Seeds}. 합격 50 ± 6%p.");
            sb.AppendLine();
            var mirrors = new (string name, Unit[] comp)[]
            {
                ("혼성", Mixed), ("근접 중심", ClassDefault(Melee)), ("원거리 혼성", ClassDefault(Ranged)),
            };
            sb.Append("| 조합 |");
            foreach (MapCase m in maps) sb.Append($" {m.Name} |");
            sb.AppendLine();
            sb.Append("|---|");
            foreach (MapCase _ in maps) sb.Append("---|");
            sb.AppendLine();
            foreach (var (name, comp) in mirrors)
            {
                sb.Append($"| {name} |");
                foreach (MapCase m in maps)
                {
                    float wins = 0f, secs = 0f;
                    var ends = new float[4];
                    for (int seed = 1; seed <= Seeds; seed++)
                    {
                        var all = new List<HeroCombatant>(10);
                        AddTeam(all, data, skills, comp, 0);
                        AddTeam(all, data, skills, comp, 1);
                        Outcome o = Play(all, seed, Default(0), Default(1), tuning, tt, m, costs[m.Name]);
                        Tally(o, 0, ref wins, ref secs, ends);
                    }
                    sb.Append($" **{Pct(wins, Seeds)}** / {Ends(ends, Seeds)} / {secs / Seeds:0}초 |");
                }
                sb.AppendLine();
            }
            sb.AppendLine();
            sb.AppendLine("시작 위치가 장애물 안인 영웅(거울 배치, 양 팀 합): " + InsideList(maps, data, skills, mirrors[0].comp) + ".");
            sb.AppendLine();

            // ── M3-3 matchup ──
            sb.AppendLine("## M3-3 상성 — 근접 중심 vs 원거리 혼성 (기본 전술)");
            sb.AppendLine();
            sb.AppendLine($"진영을 바꿔 양쪽 × {Seeds / 2}시드 = {Seeds}판. 칸 = 근접 중심 승률 / 평균 길이 / 열린 맵 대비.");
            sb.AppendLine();
            sb.AppendLine("| 맵 | 근접 승률 | 평균 길이 | 열린 맵 대비 |");
            sb.AppendLine("|---|---|---|---|");
            float openMatchup = 0f;
            foreach (MapCase m in maps)
            {
                float wins = 0f, secs = 0f;
                var ends = new float[4];
                for (int seed = 1; seed <= Seeds / 2; seed++)
                {
                    for (int meleeTeam = 0; meleeTeam < 2; meleeTeam++)
                    {
                        var all = new List<HeroCombatant>(10);
                        AddTeam(all, data, skills, ClassDefault(Melee), meleeTeam);
                        AddTeam(all, data, skills, ClassDefault(Ranged), 1 - meleeTeam);
                        Outcome o = Play(all, seed, Default(0), Default(1), tuning, tt, m, costs[m.Name]);
                        Tally(o, meleeTeam, ref wins, ref secs, ends);
                    }
                }
                float pct = 100f * wins / Seeds;
                if (m.Map == null) openMatchup = pct;
                string delta = m.Map == null ? "—" : $"{pct - openMatchup:+0;-0;0}%p";
                sb.AppendLine($"| {m.Name} | {pct:0}% | {secs / Seeds:0}초 | {delta} |");
            }
            sb.AppendLine();

            // ── M3-2 real matches ──
            sb.Append(RealMatches(data, maps, costs));

            // ── M3-4 cost ──
            sb.AppendLine("## M3-4 비용");
            sb.AppendLine();
            sb.AppendLine("| 맵 | 판 수 | 판당 sim 시간 | 열린 맵 대비 | 틱당 평균 A* | 틱당 최대 A* |");
            sb.AppendLine("|---|---|---|---|---|---|");
            double openMs = 0;
            foreach (MapCase m in maps)
            {
                Cost c = costs[m.Name];
                double perMatch = c.Matches > 0 ? (double)c.Ms / c.Matches : 0;
                if (m.Map == null) openMs = perMatch;
                string ratio = m.Map == null || openMs <= 0 ? "—" : $"×{perMatch / openMs:0.0}";
                double perTick = c.Ticks > 0 ? (double)c.Searches / c.Ticks : 0;
                sb.AppendLine($"| {m.Name} | {c.Matches} | {perMatch:0.0}ms | {ratio} | {perTick:0.00} | {c.MaxPerTick} |");
            }
            sb.AppendLine();
            sb.AppendLine("합격: 판당 시간 ≤ 열린 맵 × 3, 틱당 최대 탐색 ≤ 10.");
            sb.AppendLine();
            sb.AppendLine($"- 소요 {total.Elapsed.TotalMinutes:0.0}분.");

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "map-m3.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] map-m3 report written: {path}");
        }

        // ── M3-2: starter team vs real presets through MatchAssembler, map injected into the sim ──
        private static string RealMatches(IGameDataProvider data, List<MapCase> maps, Dictionary<string, Cost> costs)
        {
            var cfg = new MatchConfig
            {
                MaxRounds = data.GetConstant("Match_MaxRounds", 3),
                RoundLengthSeconds = data.GetConstant("Match_RoundLength_Seconds", 60f),
                TickRateHz = data.GetConstant("Combat_SimTickRate_Hz", 30f),
            };
            string savePath = Path.Combine(Path.GetTempPath(), $"fm_map_m3_{Guid.NewGuid():N}.json");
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
            sb.AppendLine("## M3-2 실제 판 — 시작 팀(자동 배치·클래스 기본 AI) vs 적 덱");
            sb.AppendLine();
            sb.AppendLine($"칸당 {Seeds}판(적 덱은 실제 `PickEnemyDeck`으로 뽑히는 시드만). 승률 = 플레이어. 라운드 사이 편집 없음.");
            sb.AppendLine();

            foreach (EnemyDeckData p in presets)
            {
                int presetIndex = presets.IndexOf(p);
                sb.AppendLine($"### 적 덱 {p.Id} — 적 전술 {p.Deck?.MoveTactic}·{p.Deck?.OpTactic}");
                sb.AppendLine();

                // Per map: per-combo win rate + round-end distribution.
                var winTable = new Dictionary<string, float[]>();
                var endTable = new Dictionary<string, float[]>();
                var secTable = new Dictionary<string, float>();
                var insideNote = new List<string>();
                int comboCount = MoveOpts.Length * OpOpts.Length;
                foreach (MapCase m in maps)
                {
                    var wins = new float[comboCount];
                    var ends = new float[4];
                    float secs = 0f;
                    bool counted = false;
                    int combo = 0;
                    foreach (var (_, mv) in MoveOpts)
                    {
                        foreach (var (_, ov) in OpOpts)
                        {
                            for (int k = 0; k < Seeds; k++)
                            {
                                int seed = 1000 + k * presets.Count + presetIndex;
                                List<LineupEntryData> lineup = LineupDefaults.AutoFill(data, heroes);
                                MatchSetup setup = MatchAssembler.Build(data, heroes, lineup, seed, cfg, mv.ToString(), ov.ToString());
                                var all = new List<HeroCombatant>(setup.Team0.Count + setup.Team1.Count);
                                all.AddRange(setup.Team0);
                                all.AddRange(setup.Team1);
                                if (!counted)
                                {
                                    counted = true;
                                    if (m.Map != null) insideNote.Add($"{m.Name} {CountInside(m.Map, all)}명");
                                }
                                SimMap map = m.Map;
                                if (map != null)
                                {
                                    Assert.AreEqual(setup.Tuning.ArenaHalfX, map.HalfX, "arena drift between assembly tuning and map");
                                }
                                Outcome o = Play(all, seed, setup.Team0Tactics, setup.Team1Tactics, setup.Tuning,
                                    setup.TacticTuning, m, costs[m.Name]);
                                float w = 0f;
                                Tally(o, 0, ref w, ref secs, ends);
                                wins[combo] += w;
                            }
                            combo++;
                        }
                    }
                    winTable[m.Name] = wins;
                    endTable[m.Name] = ends;
                    secTable[m.Name] = secs;
                }

                int runs = comboCount * Seeds;
                sb.AppendLine("| 맵 | 1R 전멸 | 2R 전멸 | 3R 전멸 | 3R 시간 종료 | 플레이어 승률(15조합 평균) | 평균 길이 |");
                sb.AppendLine("|---|---|---|---|---|---|---|");
                foreach (MapCase m in maps)
                {
                    float[] e = endTable[m.Name];
                    float wsum = 0f;
                    foreach (float w in winTable[m.Name]) wsum += w;
                    sb.AppendLine($"| {m.Name} | {Pct(e[0], runs)} | {Pct(e[1], runs)} | {Pct(e[2], runs)} | {Pct(e[3], runs)} | " +
                                  $"{Pct(wsum, runs)} | {secTable[m.Name] / runs:0}초 |");
                }
                sb.AppendLine();
                if (insideNote.Count > 0) sb.AppendLine($"시작 위치가 장애물 안인 영웅(양 팀 합): {string.Join(", ", insideNote)}.");
                sb.AppendLine();

                sb.Append("| 플레이어 전술 |");
                foreach (MapCase m in maps) sb.Append($" {m.Name} |");
                sb.AppendLine();
                sb.Append("|---|");
                foreach (MapCase _ in maps) sb.Append("---|");
                sb.AppendLine();
                float[] open = winTable[maps[0].Name];
                int c = 0;
                foreach (var (mn, mv) in MoveOpts)
                {
                    foreach (var (on, ov) in OpOpts)
                    {
                        string mark = mv == TeamTactics.DefaultMove && ov == TeamTactics.DefaultOp ? " (기본)" : "";
                        sb.Append($"| {mn}·{on}{mark} |");
                        foreach (MapCase m in maps)
                        {
                            float pct = 100f * winTable[m.Name][c] / Seeds;
                            if (m.Map == null) sb.Append($" {pct:0}% |");
                            else
                            {
                                float d = pct - 100f * open[c] / Seeds;
                                string flag = Math.Abs(d) > 6f ? " ◆" : "";
                                sb.Append($" {pct:0}% ({d:+0;-0;0}){flag} |");
                            }
                        }
                        sb.AppendLine();
                        c++;
                    }
                }
                sb.AppendLine();
                sb.AppendLine("◆ = 열린 맵 대비 6%p 초과 변화.");
                sb.AppendLine();
            }

            try { File.Delete(savePath); } catch (IOException) { }
            return sb.ToString();
        }

        // ── M6d (map-terrain §10.5, ✅design Q11 2026-12-09): "does a counter exist?" — the starter team (auto placement,
        // class defaults) tries ALL 15 team-tactic combos against every enemy deck on Forest and Fortress. Pass = the best
        // combo wins >= 50% on both maps. Map passed to MatchAssembler.Build like the real match (§6.4 relocation); the
        // "inside an obstacle" count is taken from a map-less build = before relocation. Report: Logs/cli/map-m6.md.
        // Run by full name: FantasyManager.Tests.EditMode.MapTerrainExperiment.M6_EnemyDecks.
        private const float CounterPass = 50f, CounterEdge = 56f, TooWeak = 70f;

        [Test, Timeout(7200000)]
        public void M6_EnemyDecks()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            CombatTuning tuning = CombatTuning.Resolve(data);
            List<MapCase> maps = LoadMaps(tuning).FindAll(m => m.Map != null);   // §10.5: open map not run this time
            var costs = new Dictionary<string, Cost>();
            foreach (MapCase m in maps) costs[m.Name] = new Cost();

            var cfg = new MatchConfig
            {
                MaxRounds = data.GetConstant("Match_MaxRounds", 3),
                RoundLengthSeconds = data.GetConstant("Match_RoundLength_Seconds", 60f),
                TickRateHz = data.GetConstant("Combat_SimTickRate_Hz", 30f),
            };
            string savePath = Path.Combine(Path.GetTempPath(), $"fm_map_m6_{Guid.NewGuid():N}.json");
            var heroes = new HeroCollection(new SaveService(savePath));
            IReadOnlyList<CharacterData> chars = data.GetRows<CharacterData>();
            var baseNames = new List<string>();
            for (int i = 0; i < 5; i++)
            {
                var h = new HeroInfo();
                h.InitializeFirstGen($"H{i + 1}", "owner", chars[i].Id, chars[i].InitialPersonalityId,
                    chars[i].InitialBasicSkillId, chars[i].InitialLeaderTraitId);
                heroes.Add(h);
                baseNames.Add(chars[i].DisplayName);
            }
            var decks = new List<EnemyDeckData>(data.GetRows<EnemyDeckData>());
            decks.Sort((a, b) => a.Id.CompareTo(b.Id));
            Assert.IsTrue(decks.Count > 0, "no enemy decks");

            var combos = new List<(string name, MoveTactic mv, OpTactic ov)>();
            foreach (var (mn, mv) in MoveOpts)
                foreach (var (on, ov) in OpOpts) combos.Add(($"{mn}·{on}", mv, ov));
            int defaultCombo = combos.FindIndex(c => c.mv == TeamTactics.DefaultMove && c.ov == TeamTactics.DefaultOp);

            var total = Stopwatch.StartNew();
            // win[deck][map][combo] in %, plus per deck×map: 2R-wipe share, avg seconds, inside count
            var win = new float[decks.Count, maps.Count, combos.Count];
            var wipe2 = new float[decks.Count, maps.Count];
            var avgSec = new float[decks.Count, maps.Count];
            var inside = new int[decks.Count, maps.Count];
            int seedBase = SeedBase(decks.Count);

            for (int d = 0; d < decks.Count; d++)
            {
                for (int mi = 0; mi < maps.Count; mi++)
                {
                    MapCase m = maps[mi];
                    float secs = 0f;
                    var ends = new float[4];
                    for (int ci = 0; ci < combos.Count; ci++)
                    {
                        string mv = combos[ci].mv.ToString(), ov = combos[ci].ov.ToString();
                        float wins = 0f;
                        for (int k = 0; k < Seeds; k++)
                        {
                            // PickEnemyDeck = decks[seed % count] → the base must be a multiple of the deck count.
                            int seed = seedBase + k * decks.Count + d;
                            List<LineupEntryData> lineup = LineupDefaults.AutoFill(data, heroes);
                            if (ci == 0 && k == 0)
                            {
                                MatchSetup raw = MatchAssembler.Build(data, heroes, lineup, seed, cfg, mv, ov);
                                inside[d, mi] = CountInside(m.Map, new List<HeroCombatant>(raw.Team1));
                            }
                            MatchSetup setup = MatchAssembler.Build(data, heroes, lineup, seed, cfg, mv, ov, null, m.Map);
                            if (k == 0)
                            {
                                Assert.AreEqual(decks[d].Id, EnemyIdOf(setup, decks[d]), $"seed {seed} did not pick enemy deck {decks[d].Id}");
                            }
                            var all = new List<HeroCombatant>(setup.Team0.Count + setup.Team1.Count);
                            all.AddRange(setup.Team0);
                            all.AddRange(setup.Team1);
                            Outcome o = Play(all, seed, setup.Team0Tactics, setup.Team1Tactics, setup.Tuning,
                                setup.TacticTuning, m, costs[m.Name]);
                            Tally(o, 0, ref wins, ref secs, ends);
                        }
                        win[d, mi, ci] = 100f * wins / Seeds;
                    }
                    int runs = combos.Count * Seeds;
                    wipe2[d, mi] = 100f * ends[1] / runs;
                    avgSec[d, mi] = secs / runs;
                }
                Debug.Log($"[Experiment] M6d deck {decks[d].Id} done ({total.Elapsed.TotalMinutes:0.0} min)");
            }

            // ── report ──
            var sb = new StringBuilder();
            sb.AppendLine("# 맵 M6d 적 덱 측정 — 카운터가 있는가 (map-terrain §10.5)");
            sb.AppendLine();
            sb.AppendLine($"- 플레이어 = 시작 팀({string.Join("·", baseNames)}), `LineupDefaults.AutoFill`, 클래스 기본 역할·작전, 팀 전술 {combos.Count}조합 전부.");
            sb.AppendLine($"- 적 덱 {decks.Count}개 × 맵 {maps.Count}개 × 전술 {combos.Count} × 시드 {Seeds}. 적 덱은 실제 `PickEnemyDeck`으로 그 덱이 뽑히는 시드만(`{seedBase} + k × {decks.Count} + 순번`).");
            sb.AppendLine("- 맵은 `MatchAssembler.Build`에도 넘김(막힌 칸 시작 = 실제 매치처럼 옮김).");
            sb.AppendLine($"- 판정(✅design Q11): 두 맵 모두 가장 좋은 대응 ≥ {CounterPass:0}% = ✅ 카운터 있음({CounterPass:0}~{CounterEdge:0}% = 경계), 한 맵이라도 < {CounterPass:0}% = ❗ 카운터 없음, 두 맵 모두 15조합 전부 ≥ {TooWeak:0}% = ⚠ 너무 약함. 잡음 ±6%p.");
            sb.AppendLine();
            sb.AppendLine("칸 = **가장 좋은 대응** 승률(조합) / 기본 전술 승률 / 가장 나쁜 대응 / 15조합 평균.");
            sb.AppendLine();
            sb.Append("| 적 덱 | 적 전술 |");
            foreach (MapCase m in maps) sb.Append($" {m.Name} |");
            sb.AppendLine(" 판정 |");
            sb.Append("|---|---|");
            foreach (MapCase _ in maps) sb.Append("---|");
            sb.AppendLine("---|");

            var verdicts = new List<string>();
            for (int d = 0; d < decks.Count; d++)
            {
                EnemyDeckData deck = decks[d];
                sb.Append($"| {deck.Id} {deck.Name} | {deck.Deck?.MoveTactic}·{deck.Deck?.OpTactic} |");
                bool noCounter = false, edge = false, weakAll = true;
                var notes = new List<string>();
                for (int mi = 0; mi < maps.Count; mi++)
                {
                    int best = 0, worst = 0;
                    float sum = 0f;
                    for (int ci = 0; ci < combos.Count; ci++)
                    {
                        float w = win[d, mi, ci];
                        sum += w;
                        if (w > win[d, mi, best]) best = ci;
                        if (w < win[d, mi, worst]) worst = ci;
                        if (w < TooWeak) weakAll = false;
                    }
                    float bestPct = win[d, mi, best];
                    if (bestPct < CounterPass) { noCounter = true; notes.Add($"{maps[mi].Name} 최선 {bestPct:0}%({combos[best].name}) 카운터 없음"); }
                    else if (bestPct < CounterEdge) { edge = true; notes.Add($"{maps[mi].Name} 최선 {bestPct:0}%({combos[best].name}) 경계"); }
                    sb.Append($" **{bestPct:0}%**({combos[best].name}) / {win[d, mi, defaultCombo]:0}% / {win[d, mi, worst]:0}% / {sum / combos.Count:0}% |");
                }
                string verdict = noCounter ? "❗ 카운터 없음" : weakAll ? "⚠ 너무 약함" : edge ? "✅(경계)" : "✅";
                sb.AppendLine($" {verdict} |");
                var insideParts = new List<string>();
                for (int mi = 0; mi < maps.Count; mi++) insideParts.Add($"{maps[mi].Name} {inside[d, mi]}");
                var lenParts = new List<string>();
                for (int mi = 0; mi < maps.Count; mi++) lenParts.Add($"{maps[mi].Name} 2R 전멸 {wipe2[d, mi]:0}%·평균 {avgSec[d, mi]:0}초");
                verdicts.Add($"- 적 덱 {deck.Id} {deck.Name}: {verdict}" + (notes.Count > 0 ? $" — {string.Join(", ", notes)}" : "") +
                             $". {string.Join(" / ", lenParts)}. 장애물 안 시작(옮기기 전): {string.Join(", ", insideParts)}명.");
            }
            sb.AppendLine();
            sb.AppendLine("## 판정");
            sb.AppendLine();
            foreach (string v in verdicts) sb.AppendLine(v);
            sb.AppendLine();

            for (int mi = 0; mi < maps.Count; mi++)
            {
                sb.AppendLine($"## 부록 — {maps[mi].Name} 전체 (플레이어 승률)");
                sb.AppendLine();
                sb.Append("| 플레이어 전술 |");
                foreach (EnemyDeckData deck in decks) sb.Append($" {deck.Id} |");
                sb.AppendLine();
                sb.Append("|---|");
                foreach (EnemyDeckData _ in decks) sb.Append("---|");
                sb.AppendLine();
                for (int ci = 0; ci < combos.Count; ci++)
                {
                    sb.Append($"| {combos[ci].name}{(ci == defaultCombo ? " (기본)" : "")} |");
                    for (int d = 0; d < decks.Count; d++) sb.Append($" {win[d, mi, ci]:0} |");
                    sb.AppendLine();
                }
                sb.AppendLine();
            }

            sb.AppendLine("## 비용");
            sb.AppendLine();
            sb.AppendLine("| 맵 | 판 수 | 판당 sim 시간 | 틱당 평균 A* | 틱당 최대 A* |");
            sb.AppendLine("|---|---|---|---|---|");
            foreach (MapCase m in maps)
            {
                Cost c = costs[m.Name];
                double perMatch = c.Matches > 0 ? (double)c.Ms / c.Matches : 0;
                double perTick = c.Ticks > 0 ? (double)c.Searches / c.Ticks : 0;
                sb.AppendLine($"| {m.Name} | {c.Matches} | {perMatch:0.0}ms | {perTick:0.00} | {c.MaxPerTick} |");
            }
            sb.AppendLine();
            sb.AppendLine($"- 소요 {total.Elapsed.TotalMinutes:0.0}분.");

            try { File.Delete(savePath); } catch (IOException) { }
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "map-m6.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] map-m6 report written: {path}");
        }

        // ── M6d round 3 (2026-12-09, user "B로 측정"): the decks with no tactic-only counter (2, 3, 7, 10) vs. other
        // player COMPOSITIONS × 15 combos. Same seeds / map relocation as M6_EnemyDecks; only the hero collection changes.
        // Character Ids: 1 그라르 W, 2 리나 A, 3 칼 M, 4 시인 R, 5 엘렌 H, 6 브론 W, 7 세라 R, 8 이네스 H.
        // "근접 5인" repeats 그라르 (a duplicate-character hero — HeroCollection keys by HeroId only).
        // Report: Logs/cli/map-m6-comp.md. Run by full name: ...MapTerrainExperiment.M6_Compositions.
        private static readonly int[] CompDecks = { 2, 3, 7, 10 };
        private static readonly int[] AllDecks = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };
        private static readonly int[] StarterChars = { 1, 2, 3, 4, 5 };
        private static readonly (string name, int[] chars, int place)[] Comps =
        {
            ("시작 팀", StarterChars, PlaceFront),
            ("근접 5인", new[] { 1, 6, 4, 7, 1 }, PlaceFront),
            ("근접 4+힐러", new[] { 1, 6, 4, 7, 5 }, PlaceFront),
            ("전사2+힐러2+궁수", new[] { 1, 6, 5, 8, 2 }, PlaceFront),
            ("도적2+원딜2+힐러", new[] { 4, 7, 2, 3, 5 }, PlaceFront),
        };

        [Test, Timeout(7200000)]
        public void M6_Compositions()
        {
            string body = RunComps(Comps, CompDecks, out string cost);
            WriteReport("map-m6-comp.md", "# 맵 M6d 3차 — 구성 대응 (카운터 없음 덱만, map-terrain §10.5)", body + cost);
        }

        // ── M6d round 4 (2026-12-09, user question on the OpeningBurst skew): ranged / healer heroes (Archer, Mage,
        // Healer) start on the zone's BACK edge (PlayerZone.XMin) instead of the front edge — does Phalanx·FocusFire
        // then compete with OpeningBurst (whose window the back line mostly sits out)? Part A: starter team vs all 12
        // decks (compare with round 2 = front placement, same seeds). Part B: the two ranged-heavy comps vs the 4
        // no-counter decks (compare with round 3). Report: Logs/cli/map-m6-back.md.
        private static readonly (string name, int[] chars, int place)[] BackStarter =
        {
            ("시작 팀 후열", StarterChars, PlaceBack),
        };
        private static readonly (string name, int[] chars, int place)[] BackRanged =
        {
            ("전사2+힐러2+궁수 후열", new[] { 1, 6, 5, 8, 2 }, PlaceBack),
            ("도적2+원딜2+힐러 후열", new[] { 4, 7, 2, 3, 5 }, PlaceBack),
        };

        [Test, Timeout(7200000)]
        public void M6_BackLine()
        {
            string a = RunComps(BackStarter, AllDecks, out string costA);
            string b = RunComps(BackRanged, CompDecks, out string costB);
            WriteReport("map-m6-back.md", "# 맵 M6d 4차 — 원거리·힐러 후열 배치 (map-terrain §10.5)",
                "## A. 시작 팀 후열 × 적 덱 12개 (2차 = 앞줄 배치와 같은 시드)\n\n" + a +
                "## B. 원거리 구성 후열 × 카운터 없던 덱 4개 (3차 = 앞줄 배치와 같은 시드)\n\n" + b +
                "## 비용\n\nA:\n" + costA + "\nB:\n" + costB);
        }

        // ── M6d round 5 (2026-12-09, user: "전원 원거리로 바꾼 뒤 화면 끝 구석에 배치"): an ALL-ranged team packed into a
        // back corner of the placement zone, vs. only the enemy decks that use OpeningBurst (6, 12) — does the enemy's
        // 15 s burst window run out before it reaches the corner? Control = the same comp on the default front line.
        // Only 4 ranged characters exist (리나 A, 칼 M, 엘렌 H, 이네스 H) → each comp repeats one. Report: Logs/cli/map-m6-corner.md.
        private const int PlaceFront = 0, PlaceBack = 1, PlaceCornerPlusY = 2, PlaceCornerMinusY = 3;
        private static readonly int[] BurstDecks = { 6, 12 };
        private static readonly int[] RangedDps = { 2, 2, 3, 3, 5 };       // 리나·리나·칼·칼·엘렌
        private static readonly int[] RangedAll4 = { 2, 3, 5, 8, 2 };      // 리나·칼·엘렌·이네스·리나
        private static readonly (string name, int[] chars, int place)[] CornerComps =
        {
            ("딜러4+힐러 앞줄", RangedDps, PlaceFront),
            ("딜러4+힐러 +Y 구석", RangedDps, PlaceCornerPlusY),
            ("딜러4+힐러 -Y 구석", RangedDps, PlaceCornerMinusY),
            ("궁2마1힐2 앞줄", RangedAll4, PlaceFront),
            ("궁2마1힐2 +Y 구석", RangedAll4, PlaceCornerPlusY),
            ("궁2마1힐2 -Y 구석", RangedAll4, PlaceCornerMinusY),
        };
        // Corner cluster: offsets from (XMin, ±YMax), 130 apart (2×2 block + one more along the edge).
        private static readonly (float dx, float dy)[] CornerOffsets = { (0, 0), (0, 130), (130, 0), (130, 130), (0, 260) };

        [Test, Timeout(7200000)]
        public void M6_RangedCorner()
        {
            string body = RunComps(CornerComps, BurstDecks, out string cost);
            WriteReport("map-m6-corner.md", "# 맵 M6d 5차 — 전원 원거리 구석 배치 × 폭발 쓰는 적 덱 (map-terrain §10.5)",
                "- 구석 = 배치 구역 뒤 끝 모서리(X -1000, Y ±700)에서 130 간격으로 2×2 + 1명. 같은 캐릭터 중복 있음(원거리 캐릭터가 4명뿐).\n" +
                body + "## 비용\n\n" + cost);
        }

        private static void WriteReport(string file, string title, string body)
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, file);
            File.WriteAllText(path, title + "\n\n" + body, new UTF8Encoding(false));
            Debug.Log($"[Experiment] {file} report written: {path}");
        }

        private static bool IsBackLineClass(string classId) =>
            classId == "Archer" || classId == "Mage" || classId == "Healer";

        // Plays comps × decks × {Forest, Fortress} × 15 combos × Seeds; returns the result section (summary + appendix).
        private static string RunComps((string name, int[] chars, int place)[] comps, int[] deckIds, out string costText)
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            CombatTuning tuning = CombatTuning.Resolve(data);
            List<MapCase> maps = LoadMaps(tuning).FindAll(m => m.Map != null);
            var costs = new Dictionary<string, Cost>();
            foreach (MapCase m in maps) costs[m.Name] = new Cost();
            var cfg = new MatchConfig
            {
                MaxRounds = data.GetConstant("Match_MaxRounds", 3),
                RoundLengthSeconds = data.GetConstant("Match_RoundLength_Seconds", 60f),
                TickRateHz = data.GetConstant("Combat_SimTickRate_Hz", 30f),
            };
            PlayerZone zone = PlayerZone.FromData(data);
            var charById = new Dictionary<int, CharacterData>();
            foreach (CharacterData c in data.GetRows<CharacterData>()) charById[c.Id] = c;
            var decks = new List<EnemyDeckData>(data.GetRows<EnemyDeckData>());
            decks.Sort((a, b) => a.Id.CompareTo(b.Id));
            int seedBase = SeedBase(decks.Count);
            var targets = new List<int>();   // indices into the FULL sorted list (seed picks by full count)
            foreach (int id in deckIds)
            {
                int idx = decks.FindIndex(x => x.Id == id);
                Assert.GreaterOrEqual(idx, 0, $"enemy deck {id} missing");
                targets.Add(idx);
            }
            var combos = new List<(string name, MoveTactic mv, OpTactic ov)>();
            foreach (var (mn, mv) in MoveOpts)
                foreach (var (on, ov) in OpOpts) combos.Add(($"{mn}·{on}", mv, ov));
            int phalanxFocus = combos.FindIndex(c => c.mv == MoveTactic.Phalanx && c.ov == OpTactic.FocusFire);
            int marchBurst = combos.FindIndex(c => c.mv == MoveTactic.ForcedMarch && c.ov == OpTactic.OpeningBurst);

            var total = Stopwatch.StartNew();
            var win = new float[comps.Length, targets.Count, maps.Count, combos.Count];
            var savePaths = new List<string>();
            for (int p = 0; p < comps.Length; p++)
            {
                string savePath = Path.Combine(Path.GetTempPath(), $"fm_map_m6c_{Guid.NewGuid():N}.json");
                savePaths.Add(savePath);
                var heroes = new HeroCollection(new SaveService(savePath));
                int[] ids = comps[p].chars;
                var classOf = new Dictionary<string, string>();
                for (int i = 0; i < ids.Length; i++)
                {
                    CharacterData ch = charById[ids[i]];
                    var h = new HeroInfo();
                    h.InitializeFirstGen($"H{i + 1}", "owner", ch.Id, ch.InitialPersonalityId,
                        ch.InitialBasicSkillId, ch.InitialLeaderTraitId);
                    heroes.Add(h);
                    classOf[h.HeroId] = ch.ClassId;
                }
                Assert.AreEqual(ids.Length, heroes.GetAll().Count, $"comp {comps[p].name}: collection dropped a hero");
                List<LineupEntryData> lineup = LineupDefaults.AutoFill(data, heroes);
                if (comps[p].place == PlaceCornerPlusY || comps[p].place == PlaceCornerMinusY)
                {
                    float sy = comps[p].place == PlaceCornerPlusY ? 1f : -1f;
                    float edgeY = sy > 0 ? zone.YMax : zone.YMin;
                    for (int i = 0; i < lineup.Count; i++)
                    {
                        lineup[i].PosX = zone.XMin + CornerOffsets[i].dx;
                        lineup[i].PosY = edgeY - sy * CornerOffsets[i].dy;
                    }
                }
                if (comps[p].place == PlaceBack)
                {
                    int moved = 0;
                    foreach (LineupEntryData e in lineup)
                    {
                        if (IsBackLineClass(classOf[e.HeroId])) { e.PosX = zone.XMin; moved++; }
                    }
                    Assert.Greater(moved, 0, $"comp {comps[p].name}: no back-line hero moved");
                }

                for (int t = 0; t < targets.Count; t++)
                {
                    int d = targets[t];
                    for (int mi = 0; mi < maps.Count; mi++)
                    {
                        MapCase m = maps[mi];
                        for (int ci = 0; ci < combos.Count; ci++)
                        {
                            string mv = combos[ci].mv.ToString(), ov = combos[ci].ov.ToString();
                            float wins = 0f, secs = 0f;
                            var ends = new float[4];
                            for (int k = 0; k < Seeds; k++)
                            {
                                int seed = seedBase + k * decks.Count + d;
                                MatchSetup setup = MatchAssembler.Build(data, heroes, lineup, seed, cfg, mv, ov, null, m.Map);
                                if (k == 0)
                                {
                                    Assert.AreEqual(decks[d].Id, EnemyIdOf(setup, decks[d]), $"seed {seed} did not pick enemy deck {decks[d].Id}");
                                    Assert.AreEqual(ids.Length, setup.Team0.Count, $"comp {comps[p].name}: team size");
                                }
                                var all = new List<HeroCombatant>(setup.Team0.Count + setup.Team1.Count);
                                all.AddRange(setup.Team0);
                                all.AddRange(setup.Team1);
                                Outcome o = Play(all, seed, setup.Team0Tactics, setup.Team1Tactics, setup.Tuning,
                                    setup.TacticTuning, m, costs[m.Name]);
                                Tally(o, 0, ref wins, ref secs, ends);
                            }
                            win[p, t, mi, ci] = 100f * wins / Seeds;
                        }
                    }
                }
                Debug.Log($"[Experiment] M6d comp {comps[p].name} done ({total.Elapsed.TotalMinutes:0.0} min)");
            }

            var sb = new StringBuilder();
            sb.AppendLine($"- 적 덱 {string.Join("·", deckIds)} × 구성 {comps.Length}개 × 맵 {maps.Count}개 × 전술 {combos.Count} × 시드 {Seeds}. 시드·맵 옮기기는 2차와 같음(`{seedBase} + k × {decks.Count} + 순번`).");
            sb.AppendLine("- 배치 = `LineupDefaults.AutoFill`(앞줄 균등), 클래스 기본 역할·작전. '후열' 구성은 궁수·마법사·힐러만 X를 배치 구역 뒤 끝(" +
                          $"{zone.XMin:0})으로 옮김(Y는 그대로). '근접 5인'은 그라르 2명(같은 캐릭터 중복).");
            sb.AppendLine($"- 칸 = 가장 좋은 대응 승률(조합) / 방진·일점사 / 강행군·폭발 / 15조합 평균. 판정 기준은 2차와 같음(≥ {CounterPass:0}% 카운터 있음).");
            sb.AppendLine();
            for (int p = 0; p < comps.Length; p++)
            {
                var names = new List<string>();
                foreach (int id in comps[p].chars) names.Add(charById[id].DisplayName);
                sb.AppendLine($"- {comps[p].name} = {string.Join("·", names)}");
            }
            sb.AppendLine();
            sb.Append("| 적 덱 | 맵 |");
            foreach (var c in comps) sb.Append($" {c.name} |");
            sb.AppendLine(" 최선 |");
            sb.Append("|---|---|");
            foreach (var _ in comps) sb.Append("---|");
            sb.AppendLine("---|");
            for (int t = 0; t < targets.Count; t++)
            {
                EnemyDeckData deck = decks[targets[t]];
                for (int mi = 0; mi < maps.Count; mi++)
                {
                    sb.Append($"| {deck.Id} {deck.Name} | {maps[mi].Name} |");
                    float overall = -1f;
                    string overallName = "";
                    for (int p = 0; p < comps.Length; p++)
                    {
                        int best = 0;
                        float sum = 0f;
                        for (int ci = 0; ci < combos.Count; ci++)
                        {
                            sum += win[p, t, mi, ci];
                            if (win[p, t, mi, ci] > win[p, t, mi, best]) best = ci;
                        }
                        float b = win[p, t, mi, best];
                        if (b > overall) { overall = b; overallName = $"{comps[p].name} {combos[best].name}"; }
                        sb.Append($" {b:0}%({combos[best].name}) / {win[p, t, mi, phalanxFocus]:0}% / {win[p, t, mi, marchBurst]:0}% / {sum / combos.Count:0}% |");
                    }
                    string mark = overall >= CounterPass ? (overall < CounterEdge ? "✅(경계)" : "✅") : "❗";
                    sb.AppendLine($" {mark} **{overall:0}%** ({overallName}) |");
                }
            }
            sb.AppendLine();
            for (int p = 0; p < comps.Length; p++)
            {
                for (int mi = 0; mi < maps.Count; mi++)
                {
                    sb.AppendLine($"### 부록 — {comps[p].name}, {maps[mi].Name} (플레이어 승률)");
                    sb.AppendLine();
                    sb.Append("| 플레이어 전술 |");
                    foreach (int t in targets) sb.Append($" {decks[t].Id} |");
                    sb.AppendLine();
                    sb.Append("|---|");
                    foreach (int _ in targets) sb.Append("---|");
                    sb.AppendLine();
                    for (int ci = 0; ci < combos.Count; ci++)
                    {
                        sb.Append($"| {combos[ci].name} |");
                        for (int t = 0; t < targets.Count; t++) sb.Append($" {win[p, t, mi, ci]:0} |");
                        sb.AppendLine();
                    }
                    sb.AppendLine();
                }
            }

            var cs = new StringBuilder();
            foreach (MapCase m in maps)
            {
                Cost c = costs[m.Name];
                double perMatch = c.Matches > 0 ? (double)c.Ms / c.Matches : 0;
                cs.AppendLine($"- {m.Name}: {c.Matches}판, 판당 {perMatch:0.0}ms, 틱당 최대 A* {c.MaxPerTick}");
            }
            cs.AppendLine($"- 소요 {total.Elapsed.TotalMinutes:0.0}분.");
            costText = cs.ToString();

            foreach (string sp in savePaths) { try { File.Delete(sp); } catch (IOException) { } }
            return sb.ToString();
        }

        // Smallest multiple of the deck count that is >= 1000 (1000 itself when the count divides it, e.g. M3's 2 decks).
        private static int SeedBase(int deckCount) => (1000 + deckCount - 1) / deckCount * deckCount;

        // The deck the assembly actually picked: enemy combatant Ids are E{deckId}_{k} (§10.2).
        private static int EnemyIdOf(MatchSetup setup, EnemyDeckData expected)
        {
            if (setup.Team1.Count == 0) return -1;
            string id = setup.Team1[0].HeroId;
            string prefix = $"E{expected.Id}_";
            return id != null && id.StartsWith(prefix, StringComparison.Ordinal) ? expected.Id : -1;
        }

        // Like MatchController: one CombatSimulation per round over the SAME combatants (HP / death / position carry).
        private static Outcome Play(List<HeroCombatant> all, int seed, TeamTactics t0, TeamTactics t1, CombatTuning tuning,
            TeamTacticTuning tt, MapCase m, Cost cost)
        {
            float hold = tuning.EngageHoldMul;
            var o = new Outcome();
            var watch = Stopwatch.StartNew();
            for (int round = 0; round < MaxRounds; round++)
            {
                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                    null, hold, hold, tuning, t0, t1, tt, CombatRng.TieFirstTeam(seed, round), m.Map);
                bool done;
                do
                {
                    int before = m.Map != null ? m.Map.Pathfinder.SearchCount : 0;
                    done = sim.Tick();
                    cost.Ticks++;
                    if (m.Map != null)
                    {
                        int d = m.Map.Pathfinder.SearchCount - before;
                        cost.Searches += d;
                        if (d > cost.MaxPerTick) cost.MaxPerTick = d;
                    }
                } while (!done);
                o.Last = sim.Result;
                o.RoundsPlayed = round + 1;
                o.Seconds += o.Last.ElapsedSeconds;
                if (o.Last.Reason == RoundEndReason.TeamWiped) break;
            }
            cost.Ms += watch.ElapsedMilliseconds;
            cost.Matches++;
            return o;
        }

        private static void Tally(Outcome o, int team, ref float wins, ref float secs, float[] ends)
        {
            bool wiped = o.Last.Reason == RoundEndReason.TeamWiped;
            ends[wiped ? o.RoundsPlayed - 1 : 3] += 1f;
            if (o.Last.WinningTeam == team) wins += 1f;
            else if (o.Last.WinningTeam < 0) wins += 0.5f;
            secs += o.Seconds;
        }

        private static TeamTactics Default(int team) =>
            new TeamTactics(TeamTactics.DefaultMove, TeamTactics.DefaultOp, $"T{team}_0");

        private static void AddTeam(List<HeroCombatant> all, IGameDataProvider data, SkillCatalog skills, Unit[] units, int team)
        {
            for (int i = 0; i < units.Length; i++)
            {
                Unit u = units[i];
                float x = team == 0 ? -Layout[i].x : Layout[i].x;
                HeroCombatant c = CombatantFactory.CreateFromCharacter(data, u.CharId, $"T{team}_{i}", team,
                    new SimVec2(x, Layout[i].y), skills);
                if (u.Position != null)
                {
                    c.Role = CombatantFactory.ResolveRole(u.Position, u.Target, u.Reaction, CombatantFactory.FallbackRole);
                }
                all.Add(c);
            }
        }

        private static int CountInside(SimMap map, List<HeroCombatant> all)
        {
            int n = 0;
            foreach (HeroCombatant c in all) if (ObstaclePush.IsInsideAny(map, c.Position)) n++;
            return n;
        }

        private static string InsideList(List<MapCase> maps, IGameDataProvider data, SkillCatalog skills, Unit[] comp)
        {
            var parts = new List<string>();
            foreach (MapCase m in maps)
            {
                if (m.Map == null) continue;
                var all = new List<HeroCombatant>(10);
                AddTeam(all, data, skills, comp, 0);
                AddTeam(all, data, skills, comp, 1);
                parts.Add($"{m.Name} {CountInside(m.Map, all)}명");
            }
            return string.Join(", ", parts);
        }

        private static List<MapCase> LoadMaps(CombatTuning tuning)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "StreamingAssets", "GameData", "MapTable.json"));
            Assert.IsTrue(File.Exists(path), $"MapTable.json missing: {path}");
            var table = JsonUtility.FromJson<MapTable>(File.ReadAllText(path));
            Assert.IsNotNull(table?.rows, "MapTable.json has no rows");
            var rows = new List<MapData>(table.rows);
            rows.Sort((a, b) => string.CompareOrdinal(a.MapId, b.MapId));

            var maps = new List<MapCase> { new MapCase { Name = "열린 맵", Map = null } };
            foreach (MapData row in rows)
            {
                Assert.IsTrue(MapFactory.TryCreate(row, tuning, out SimMap map, out IReadOnlyList<string> errors),
                    $"map {row.MapId} rejected: {string.Join("; ", errors ?? Array.Empty<string>())}");
                Assert.IsTrue(map.HasObstacles, $"map {row.MapId} has no obstacles");
                maps.Add(new MapCase { Name = row.MapId, Map = map });
            }
            Assert.GreaterOrEqual(maps.Count, 3, "expected the two grey-box maps");
            return maps;
        }

        private static string Pct(float n, int d) => d > 0 ? $"{n * 100f / d:0}%" : "-";

        private static string Ends(float[] e, int d) =>
            $"{Pct(e[0], d)}·{Pct(e[1], d)}·{Pct(e[2], d)}·{Pct(e[3], d)}";
    }
}
