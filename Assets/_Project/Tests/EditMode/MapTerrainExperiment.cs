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
            var presets = new List<EnemyPresetData>(data.GetRows<EnemyPresetData>());
            presets.Sort((a, b) => a.Id.CompareTo(b.Id));
            Assert.IsTrue(presets.Count > 0, "no enemy presets");

            var sb = new StringBuilder();
            sb.AppendLine("## M3-2 실제 판 — 시작 팀(자동 배치·클래스 기본 AI) vs 적 프리셋");
            sb.AppendLine();
            sb.AppendLine($"칸당 {Seeds}판(프리셋은 실제 `PickEnemyPreset`으로 뽑히는 시드만). 승률 = 플레이어. 라운드 사이 편집 없음.");
            sb.AppendLine();

            foreach (EnemyPresetData p in presets)
            {
                int presetIndex = presets.IndexOf(p);
                sb.AppendLine($"### 프리셋 {p.Id} — 적 전술 {p.EnemyMoveTactic}·{p.EnemyOpTactic}");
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
