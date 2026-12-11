using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Melee-mirror cause measurement (2026-11-20) — why ForcedMarch wins the melee-heavy mirror in the real sim
    /// (team-preserve-final.md: only 강행군·폭발 survives, 강행군 avg 69 %) while the 5th between-tick emulation
    /// (team-combo-pass5.md) kept 9 combos (강행군·일점사 vs 방진·일점사 55 % there, 75 % in the real sim).
    /// NOT a regression test. Composition / layout / seeds / rounds = TeamTacticVerifyExperiment.
    ///   Part A — emulation vs real: the same cells through TeamComboExperiment's emulation (reflection) and the real
    ///            sim, plus a real-sim hybrid where ForcedMarch is applied the emulation way (Stats.MoveSpeed changed
    ///            at match start → the process order changes too). Gate counts: ForcedMarch skill casts per slot,
    ///            Phalanx hits taken by nearby-ally bucket (n = 0 / 1 / ≥2).
    ///   Part B — ForcedMarch decomposition: team A's 기동 slot is applied by hand after each round's sim ctor
    ///            (TeamTactics.Move = None; TacticMoveMul / TacticSkillCdMul / round-start skill cooldowns set the same
    ///            way ApplyRoundTactics does). "직접 강행군" must equal the real ForcedMarch row — hook sanity check.
    /// Explicit — run by name only. Report: Logs/cli/melee-mirror-cause.md.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class MeleeMirrorCauseExperiment
    {
        private const int Seeds = 150;                 // × 2 sides = 300 matches per cell
        private const int MaxRounds = 3;
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;
        private const float PhalanxRadius = 300f;

        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };   // 그라르 110 · 브론 100 · 시인 140 · 세라 160 · 이네스 85
        private static readonly string[] SlotNames = { "그라르", "브론", "시인", "세라", "이네스" };

        // Team A's hand-applied 기동 slot (Part B / A hybrid).
        private enum Hook
        {
            Real,          // no hook: TeamTactics.Move as given
            Full,          // speed → living max, skill cd × ratio (= real ForcedMarch)
            SpeedOnly,     // speed → living max, no cd cost
            CdOnly,        // cd × ratio, no speed change
            SyncSlowest,   // speed → living MIN (arrive together, slower), no cd change
            HealerOnly,    // only the healer (이네스) speed → max, its cd × ratio
            WarriorsOnly,  // only the warriors (그라르·브론) speed → max, their cd × ratio
            StatsWay,      // emulation way: Stats.MoveSpeed → match-start max (process order changes), cd × ratio
        }

        private struct Side
        {
            public string Name;
            public MoveTactic Move;
            public OpTactic Op;
            public Hook Hook;
            public Side(string name, MoveTactic m, OpTactic o, Hook h = Hook.Real) { Name = name; Move = m; Op = o; Hook = h; }
        }

        private sealed class Diag
        {
            public int Matches;
            public double SpreadA, SpreadB;           // round 1: last − first team-member contact time (s)
            public int SpreadAN, SpreadBN;
            public double HealerContactA, HealerContactB;
            public int HealerAN, HealerBN;
            public int FirstDeathB;                    // matches where team B lost the first hero
            public int FirstDeathAny;
            public double Round1Len;
            public double Rounds;
            public readonly double[] CastsA = new double[5];
            public readonly double[] CastsB = new double[5];
            public readonly long[] PhalanxBucketA = new long[3];   // hits taken by team A by nearby living allies 0 / 1 / ≥2
            public readonly long[] PhalanxBucketB = new long[3];
        }

        private sealed class Probe : ISimObserver, ISkillObserver
        {
            public float Now;
            public int Round;
            public List<HeroCombatant> All;
            public readonly Dictionary<HeroCombatant, float> Contact = new Dictionary<HeroCombatant, float>();
            public readonly Dictionary<HeroCombatant, float> HealerFirst = new Dictionary<HeroCombatant, float>();
            public readonly Dictionary<HeroCombatant, int> Casts = new Dictionary<HeroCombatant, int>();
            public HeroCombatant FirstDead;
            public readonly long[][] Bucket = { new long[3], new long[3] };   // by team id

            public void Reset(List<HeroCombatant> all)
            {
                All = all; Contact.Clear(); HealerFirst.Clear(); Casts.Clear(); FirstDead = null;
                for (int t = 0; t < 2; t++) for (int b = 0; b < 3; b++) Bucket[t][b] = 0;
            }

            private void Touch(HeroCombatant h)
            {
                if (Round == 0 && h != null && !Contact.ContainsKey(h)) Contact[h] = Now;
            }

            public void OnAttackStarted(HeroCombatant a, HeroCombatant t, float f)
            {
                if (a != null && t != null && a.TeamId != t.TeamId) { Touch(a); Touch(t); }
            }
            public void OnAttackResolved(HeroCombatant a, HeroCombatant t, in AttackResult r) { }
            public void OnHeroDied(HeroCombatant h) { if (FirstDead == null) FirstDead = h; }
            public void OnSkillCast(HeroCombatant c, SkillSlotKind k, SkillDef s, HeroCombatant p, float f)
            {
                Casts.TryGetValue(c, out int v);
                Casts[c] = v + 1;
            }
            public void OnSkillDetonated(HeroCombatant c, SkillDef s, SimVec2 center) { }
            public void OnSkillHit(HeroCombatant c, HeroCombatant t, SkillDef s, in AttackResult r)
            {
                if (c != null && t != null && c.TeamId != t.TeamId) { Touch(c); Touch(t); }
            }
            public void OnHealed(HeroCombatant c, HeroCombatant t, SkillDef s, float a)
            {
                if (Round == 0 && c != null && a > 0f && !HealerFirst.ContainsKey(c)) HealerFirst[c] = Now;
            }
            public void OnStatusApplied(HeroCombatant t, StatusKind k, SkillDef s, int ticks) { }
            public void OnStatusEnded(HeroCombatant t, StatusKind k) { }
            public void OnDotTick(HeroCombatant s, HeroCombatant t, float d) { }
            public void OnSkillMoved(HeroCombatant c, SkillDef s, SkillMoveKind k, SimVec2 from, SimVec2 to, float sec) { }
            public void OnDamageTaken(HeroCombatant t, float hpLost, float absorbed)
            {
                if (t == null || hpLost + absorbed <= 0f) return;
                int near = 0;
                foreach (HeroCombatant o in All)
                {
                    if (o == t || o.TeamId != t.TeamId || !o.IsAlive) continue;
                    if (SimVec2.SqrDistance(o.Position, t.Position) <= PhalanxRadius * PhalanxRadius) near++;
                }
                Bucket[t.TeamId][Mathf.Min(near, 2)]++;
            }
        }

        [Test, Timeout(3600000)] // ~5 min expected
        public void Run()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            TeamTacticTuning tt = TeamTacticTuning.Resolve(data);
            var watch = System.Diagnostics.Stopwatch.StartNew();

            var fmFf = new Side("강행군·일점사", MoveTactic.ForcedMarch, OpTactic.FocusFire);
            var phFf = new Side("방진·일점사", MoveTactic.Phalanx, OpTactic.FocusFire);
            var skFf = new Side("유격·일점사", MoveTactic.Skirmish, OpTactic.FocusFire);
            var none = new Side("없음", MoveTactic.None, OpTactic.None);
            var noneFf = new Side("없음·일점사", MoveTactic.None, OpTactic.FocusFire);
            var fmOb = new Side("강행군·폭발", MoveTactic.ForcedMarch, OpTactic.OpeningBurst);
            var skOb = new Side("유격·폭발", MoveTactic.Skirmish, OpTactic.OpeningBurst);

            var sb = new StringBuilder();
            sb.AppendLine("# 근접 미러 원인 측정 (2026-11-20)");
            sb.AppendLine();
            sb.AppendLine($"- 근접 중심 미러(그라르 110 · 브론 100 · 시인 140 · 세라 160 · 이네스 85). 시드 {Seeds}개 × 양쪽 진영 = 칸당 {Seeds * 2}판, 최대 {MaxRounds}라운드, 이월, 전멸 종료. 승률 = A팀(행). 잡음 ±6%p.");
            sb.AppendLine("- 실제 sim = `TeamTactics` → `CombatSimulation`. 흉내 = `TeamComboExperiment`의 틱 사이 흉내(현재 코드, 리플렉션 호출).");
            sb.AppendLine();

            // ── Part A ─────────────────────────────────────────────────────────────
            sb.AppendLine("## A. 흉내 vs 실제 sim");
            sb.AppendLine();
            var emu = EmulationCell.TryCreate(data, skills, tuning);
            var pairsA = new (Side a, Side b, string emuA, string emuB)[]
            {
                (fmFf, phFf, "강행군·일점사", "방진·일점사"),
                (fmFf, skFf, "강행군·일점사", "유격·일점사"),
                (fmFf, none, "강행군·일점사", "없음(참고)"),
                (phFf, skFf, "방진·일점사", "유격·일점사"),
                (phFf, none, "방진·일점사", "없음(참고)"),
            };
            var fmStats = new Side("강행군(Stats 방식)·일점사", MoveTactic.None, OpTactic.FocusFire, Hook.StatsWay);
            sb.AppendLine("| 나 \\ 상대 | 5회차 흉내 기록 | 흉내(현재 코드) | 실제 sim | 실제 sim + 강행군을 Stats 방식으로 |");
            sb.AppendLine("|---|---|---|---|---|");
            var pass5 = new Dictionary<string, string>
            {
                { "강행군·일점사|방진·일점사", "55%" }, { "강행군·일점사|유격·일점사", "75%" }, { "강행군·일점사|없음(참고)", "72%" },
                { "방진·일점사|유격·일점사", "71%" }, { "방진·일점사|없음(참고)", "71%" },
            };
            Diag diagReal = null, diagPh = null;
            foreach (var (a, b, ea, eb) in pairsA)
            {
                string emuText = emu != null ? $"{emu.Cell(ea, eb):0}%" : "(호출 실패)";
                var d = new Diag();
                float real = Cell(data, skills, tuning, tt, a, b, d);
                if (a.Name == fmFf.Name && b.Name == phFf.Name) diagReal = d;
                if (a.Name == phFf.Name && b.Name == skFf.Name) diagPh = d;
                string hybrid = "—";
                if (a.Move == MoveTactic.ForcedMarch)
                    hybrid = $"{Cell(data, skills, tuning, tt, fmStats, b, new Diag()):0}%";
                pass5.TryGetValue($"{ea}|{eb}", out string p5);
                sb.AppendLine($"| {a.Name} vs {b.Name} | {p5} | {emuText} | {real:0}% | {hybrid} |");
                Debug.Log($"[Experiment] melee-mirror-cause A {a.Name} vs {b.Name} — {watch.Elapsed.TotalMinutes:0.0} min");
            }
            sb.AppendLine();
            sb.AppendLine("### 게이트 횟수");
            sb.AppendLine();
            if (diagReal != null)
            {
                sb.AppendLine("강행군·일점사(A) vs 방진·일점사(B), 실제 sim — 경기당 스킬 시전 수(슬롯별):");
                sb.AppendLine();
                AppendCasts(sb, diagReal);
                sb.AppendLine();
                sb.AppendLine("방진 피해 항이 걸리는 비율 — 맞을 때 반경 300 안 살아 있는 아군 수(피해를 받은 횟수 기준):");
                sb.AppendLine();
                sb.AppendLine("| 대전 | 방진 팀 | 0명 (+7%) | 1명 (−4%) | 2명 이상 (−12%) |");
                sb.AppendLine("|---|---|---|---|---|");
                AppendBucket(sb, "강행군·일점사 vs 방진·일점사", "B", diagReal.PhalanxBucketB);
                if (diagPh != null) AppendBucket(sb, "방진·일점사 vs 유격·일점사", "A", diagPh.PhalanxBucketA);
                sb.AppendLine();
            }

            // ── Part B ─────────────────────────────────────────────────────────────
            sb.AppendLine("## B. 강행군 쪼개기 (A팀 = 근접 중심, 운영 = 일점사)");
            sb.AppendLine();
            var rows = new[]
            {
                fmFf,
                new Side("직접 강행군(검증용, 위와 같아야 함)", MoveTactic.None, OpTactic.FocusFire, Hook.Full),
                new Side("이속만(쿨 대가 없음)", MoveTactic.None, OpTactic.FocusFire, Hook.SpeedOnly),
                new Side("쿨 대가만(이속 그대로)", MoveTactic.None, OpTactic.FocusFire, Hook.CdOnly),
                new Side("가장 느린 영웅에 맞춤(동시 도착·느림)", MoveTactic.None, OpTactic.FocusFire, Hook.SyncSlowest),
                new Side("힐러만 최고 이속", MoveTactic.None, OpTactic.FocusFire, Hook.HealerOnly),
                new Side("전사 2명만 최고 이속", MoveTactic.None, OpTactic.FocusFire, Hook.WarriorsOnly),
                noneFf,
            };
            var cols = new[] { fmOb, skOb, phFf, none };
            var diags = new Diag[rows.Length, cols.Length];
            var wins = new float[rows.Length, cols.Length];
            for (int r = 0; r < rows.Length; r++)
            {
                for (int c = 0; c < cols.Length; c++)
                {
                    diags[r, c] = new Diag();
                    wins[r, c] = Cell(data, skills, tuning, tt, rows[r], cols[c], diags[r, c]);
                }
                Debug.Log($"[Experiment] melee-mirror-cause B {rows[r].Name} — {watch.Elapsed.TotalMinutes:0.0} min");
            }

            sb.Append("| 나 \\ 상대 |");
            foreach (Side c in cols) sb.Append($" {c.Name} |");
            sb.AppendLine(" 평균 |");
            sb.Append("|---|");
            foreach (Side _ in cols) sb.Append("---|");
            sb.AppendLine("---|");
            for (int r = 0; r < rows.Length; r++)
            {
                sb.Append($"| {rows[r].Name} |");
                float sum = 0f;
                for (int c = 0; c < cols.Length; c++) { sb.Append($" {wins[r, c]:0}% |"); sum += wins[r, c]; }
                sb.AppendLine($" {sum / cols.Length:0}% |");
            }
            sb.AppendLine();

            sb.AppendLine("### 진단 — 상대 = 유격·폭발 (근접 조합에서 유격은 사실상 '없음')");
            sb.AppendLine();
            AppendDiagTable(sb, rows, diags, 1);
            sb.AppendLine("### 진단 — 상대 = 방진·일점사");
            sb.AppendLine();
            AppendDiagTable(sb, rows, diags, 2);
            sb.AppendLine("- 도착 간격 = 1라운드에서 팀원이 처음 적과 교전(공격 시작·피격)한 시각의 최댓값 − 최솟값. 힐러 첫 치유 = 1라운드 이네스의 첫 치유 시각.");
            sb.AppendLine("- 첫 전사자 = 먼저 쓰러진 영웅이 상대 팀(B)인 경기 비율. 시전 수 = 경기 전체 A팀 스킬 시전, 슬롯 순서 그라르/브론/시인/세라/이네스.");
            sb.AppendLine();
            sb.AppendLine($"- 실행 {watch.Elapsed.TotalMinutes:0.0}분.");

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "melee-mirror-cause.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] melee-mirror-cause report written: {path}");
        }

        private static void AppendCasts(StringBuilder sb, Diag d)
        {
            sb.Append("| 팀 |");
            foreach (string n in SlotNames) sb.Append($" {n} |");
            sb.AppendLine();
            sb.AppendLine("|---|---|---|---|---|---|");
            sb.Append("| A 강행군 |");
            for (int i = 0; i < 5; i++) sb.Append($" {d.CastsA[i] / d.Matches:0.00} |");
            sb.AppendLine();
            sb.Append("| B 방진 |");
            for (int i = 0; i < 5; i++) sb.Append($" {d.CastsB[i] / d.Matches:0.00} |");
            sb.AppendLine();
        }

        private static void AppendBucket(StringBuilder sb, string name, string team, long[] b)
        {
            double total = b[0] + b[1] + b[2];
            if (total <= 0) { sb.AppendLine($"| {name} | {team} | — | — | — |"); return; }
            sb.AppendLine($"| {name} | {team} | {100.0 * b[0] / total:0}% | {100.0 * b[1] / total:0}% | {100.0 * b[2] / total:0}% |");
        }

        private static void AppendDiagTable(StringBuilder sb, Side[] rows, Diag[,] diags, int c)
        {
            sb.AppendLine("| A팀 작전 | A 도착 간격(s) | B 도착 간격(s) | A 힐러 첫 치유(s) | B 힐러 첫 치유(s) | 첫 전사자가 B | 1R 길이(s) | 라운드 수 | A 시전 수(슬롯별) |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|");
            for (int r = 0; r < rows.Length; r++)
            {
                Diag d = diags[r, c];
                string casts = string.Join(" / ", new[]
                {
                    (d.CastsA[0] / d.Matches).ToString("0.0"), (d.CastsA[1] / d.Matches).ToString("0.0"),
                    (d.CastsA[2] / d.Matches).ToString("0.0"), (d.CastsA[3] / d.Matches).ToString("0.0"),
                    (d.CastsA[4] / d.Matches).ToString("0.0"),
                });
                sb.AppendLine($"| {rows[r].Name} | {Avg(d.SpreadA, d.SpreadAN)} | {Avg(d.SpreadB, d.SpreadBN)} | " +
                              $"{Avg(d.HealerContactA, d.HealerAN)} | {Avg(d.HealerContactB, d.HealerBN)} | " +
                              $"{(d.FirstDeathAny > 0 ? 100.0 * d.FirstDeathB / d.FirstDeathAny : 0):0}% | " +
                              $"{d.Round1Len / d.Matches:0.0} | {d.Rounds / d.Matches:0.00} | {casts} |");
            }
            sb.AppendLine();
        }

        private static string Avg(double sum, int n) => n > 0 ? (sum / n).ToString("0.0") : "—";

        private static float Cell(IGameDataProvider data, SkillCatalog skills, CombatTuning tuning, TeamTacticTuning tt,
            Side a, Side b, Diag diag)
        {
            float wins = 0f;
            int runs = 0;
            var probe = new Probe();
            for (int aTeam = 0; aTeam <= 1; aTeam++)
            {
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var all = new List<HeroCombatant>(10);
                    AddTeam(all, data, skills, Melee, aTeam);
                    AddTeam(all, data, skills, Melee, 1 - aTeam);
                    var tactics = new TeamTactics[2];
                    tactics[aTeam] = new TeamTactics(a.Move, a.Op, LeaderId(aTeam));
                    tactics[1 - aTeam] = new TeamTactics(b.Move, b.Op, LeaderId(1 - aTeam));
                    var hooks = new Hook[2];
                    hooks[aTeam] = a.Hook;
                    hooks[1 - aTeam] = b.Hook;
                    probe.Reset(all);
                    RoundResult r = Play(all, seed, tactics, hooks, tuning, tt, probe, out float round1Len, out int rounds);
                    if (r.WinningTeam == aTeam) wins += 1f;
                    else if (r.WinningTeam < 0) wins += 0.5f;
                    runs++;
                    Record(diag, probe, all, aTeam, round1Len, rounds);
                }
            }
            return 100f * wins / runs;
        }

        private static void Record(Diag d, Probe p, List<HeroCombatant> all, int aTeam, float round1Len, int rounds)
        {
            d.Matches++;
            d.Round1Len += round1Len;
            d.Rounds += rounds;
            if (p.FirstDead != null)
            {
                d.FirstDeathAny++;
                if (p.FirstDead.TeamId != aTeam) d.FirstDeathB++;
            }
            for (int team = 0; team <= 1; team++)
            {
                bool isA = team == aTeam;
                float lo = float.MaxValue, hi = float.MinValue;
                int count = 0;
                for (int i = 0; i < all.Count; i++)
                {
                    HeroCombatant h = all[i];
                    if (h.TeamId != team) continue;
                    int slot = SlotOf(h);
                    p.Casts.TryGetValue(h, out int casts);
                    if (isA) d.CastsA[slot] += casts; else d.CastsB[slot] += casts;
                    if (p.Contact.TryGetValue(h, out float t)) { lo = Mathf.Min(lo, t); hi = Mathf.Max(hi, t); count++; }
                    if (slot == 4 && p.HealerFirst.TryGetValue(h, out float ht))
                    {
                        if (isA) { d.HealerContactA += ht; d.HealerAN++; } else { d.HealerContactB += ht; d.HealerBN++; }
                    }
                }
                if (count >= 2)
                {
                    if (isA) { d.SpreadA += hi - lo; d.SpreadAN++; } else { d.SpreadB += hi - lo; d.SpreadBN++; }
                }
                long[] dst = isA ? d.PhalanxBucketA : d.PhalanxBucketB;
                for (int k = 0; k < 3; k++) dst[k] += p.Bucket[team][k];
            }
        }

        private static int SlotOf(HeroCombatant h)
        {
            string id = h.HeroId;               // "T{team}_{slot}"
            return id[id.Length - 1] - '0';
        }

        private static string LeaderId(int team) => $"T{team}_0";

        // Like TeamTacticVerifyExperiment.Play: one CombatSimulation per round over the SAME combatants.
        private static RoundResult Play(List<HeroCombatant> all, int seed, TeamTactics[] tactics, Hook[] hooks,
            CombatTuning tuning, TeamTacticTuning tt, Probe probe, out float round1Len, out int rounds)
        {
            float hold = tuning.EngageHoldMul;
            round1Len = 0f;
            rounds = 0;

            // StatsWay (emulation): match-start max of ALL team heroes; Stats.MoveSpeed raised before the first ctor.
            var statsWayRatio = new float[all.Count];
            for (int i = 0; i < all.Count; i++) statsWayRatio[i] = 1f;
            for (int team = 0; team <= 1; team++)
            {
                if (hooks[team] != Hook.StatsWay) continue;
                float max = 0f;
                foreach (HeroCombatant c in all) if (c.TeamId == team) max = Mathf.Max(max, c.Stats.MoveSpeed);
                for (int i = 0; i < all.Count; i++)
                {
                    HeroCombatant c = all[i];
                    if (c.TeamId != team || c.Stats.MoveSpeed >= max || c.Stats.MoveSpeed <= 0f) continue;
                    statsWayRatio[i] = max / c.Stats.MoveSpeed;
                    CombatStats s = c.Stats;
                    c.Stats = new CombatStats(s.MaxHp, s.Attack, s.Defense, max, s.AttackRange,
                        s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown, s.ProjectileSpeed);
                }
            }

            RoundResult r = default;
            for (int round = 0; round < MaxRounds; round++)
            {
                probe.Round = round;
                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                    probe, hold, hold, tuning, tactics[0], tactics[1], tt);
                for (int team = 0; team <= 1; team++)
                    if (hooks[team] != Hook.Real) ApplyHook(all, team, hooks[team], statsWayRatio);
                rounds++;
                while (true)
                {
                    probe.Now = sim.Elapsed + TickInterval;
                    if (sim.Tick()) break;
                }
                if (round == 0) round1Len = sim.Elapsed;
                r = sim.Result;
                if (r.Reason == RoundEndReason.TeamWiped) break;
            }
            return r;
        }

        // After the ctor's ApplyRoundTactics (team Move = None → every factor 1): set the factors by hand, the same way
        // ApplyRoundTactics would (ratio over the LIVING team at round start; round-start skill cooldowns × cd factor).
        private static void ApplyHook(List<HeroCombatant> all, int team, Hook hook, float[] statsWayRatio)
        {
            float max = 0f, min = float.MaxValue;
            foreach (HeroCombatant c in all)
            {
                if (c.TeamId != team || !c.IsAlive) continue;
                max = Mathf.Max(max, c.Stats.MoveSpeed);
                min = Mathf.Min(min, c.Stats.MoveSpeed);
            }
            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant c = all[i];
                if (c.TeamId != team || !c.IsAlive) continue;
                float speed = c.Stats.MoveSpeed;
                float up = speed > 0f && max > speed ? max / speed : 1f;
                float moveMul = 1f, cdMul = 1f;
                int slot = SlotOf(c);
                switch (hook)
                {
                    case Hook.Full: moveMul = up; cdMul = up; break;
                    case Hook.SpeedOnly: moveMul = up; break;
                    case Hook.CdOnly: cdMul = up; break;
                    case Hook.SyncSlowest: moveMul = speed > 0f ? min / speed : 1f; break;
                    case Hook.HealerOnly: if (slot == 4) { moveMul = up; cdMul = up; } break;
                    case Hook.WarriorsOnly: if (c.ClassId == "Warrior") { moveMul = up; cdMul = up; } break;
                    case Hook.StatsWay: cdMul = statsWayRatio[i]; break;
                }
                c.TacticMoveMul = moveMul;
                c.TacticSkillCdMul = cdMul;
                if (cdMul != 1f)
                {
                    SkillState[] sk = c.Skills;
                    for (int s = 0; s < sk.Length; s++)
                        if (sk[s].Def != null) sk[s].CooldownRemaining *= cdMul;
                }
            }
        }

        private static void AddTeam(List<HeroCombatant> all, IGameDataProvider data, SkillCatalog skills, int[] ids, int team)
        {
            for (int i = 0; i < ids.Length; i++)
            {
                float x = team == 0 ? -Layout[i].x : Layout[i].x;
                all.Add(CombatantFactory.CreateFromCharacter(data, ids[i], $"T{team}_{i}", team,
                    new SimVec2(x, Layout[i].y), skills));
            }
        }

        /// <summary>Calls TeamComboExperiment's private emulation Cell by lever name (current code, melee mirror).</summary>
        private sealed class EmulationCell
        {
            private MethodInfo _cell;
            private string[] _names;
            private IGameDataProvider _data;
            private SkillCatalog _skills;
            private CombatTuning _tuning;

            public static EmulationCell TryCreate(IGameDataProvider data, SkillCatalog skills, CombatTuning tuning)
            {
                const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Static;
                System.Type t = typeof(TeamComboExperiment);
                MethodInfo cell = t.GetMethod("Cell", F);
                FieldInfo leversField = t.GetField("Levers", F);
                if (cell == null || leversField == null) { Debug.LogWarning("[Experiment] emulation Cell/Levers not found"); return null; }
                var levers = (System.Array)leversField.GetValue(null);
                var names = new string[levers.Length];
                for (int i = 0; i < levers.Length; i++)
                {
                    object lv = levers.GetValue(i);
                    names[i] = (string)lv.GetType().GetField("Name").GetValue(lv);
                }
                return new EmulationCell { _cell = cell, _names = names, _data = data, _skills = skills, _tuning = tuning };
            }

            public float Cell(string a, string b)
            {
                int ia = System.Array.IndexOf(_names, a), ib = System.Array.IndexOf(_names, b);
                if (ia < 0 || ib < 0) { Debug.LogWarning($"[Experiment] emulation lever not found: {a} / {b}"); return float.NaN; }
                return (float)_cell.Invoke(null, new object[] { _data, _skills, _tuning, _tuning.EngageHoldMul, Melee, Melee, ia, ib });
            }
        }
    }
}
