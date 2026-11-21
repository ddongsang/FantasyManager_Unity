using System.Collections.Generic;
using System.IO;
using System.Text;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// team-tactics.md §12 — re-measure the 15-combo × 4-matchup matrix of TeamComboExperiment with the REAL sim
    /// tactics (TeamTactics into the CombatSimulation ctor, no between-tick emulation). NOT a regression test.
    /// Same judgement as the 5th combo run (team-combo-pass5.md, "보존 회복 0%" set): A1 (my composition),
    /// A2 (lever level), mirror A3 (after iterated elimination).
    /// Preserve simultaneous-retreat cap K (§5.1): K = 1 plays the full 900 cells; K = 2 replays only the cells where
    /// either side has Preserve (324) and reuses the K = 1 value elsewhere (Preserve-free cells do not read K).
    /// Explicit — run by name only. Report: Logs/cli/team-tactic-verify.md.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class TeamTacticVerifyExperiment
    {
        private const int Seeds = 150;                 // × 2 sides = 300 matches per cell
        private const int MaxRounds = 3;
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;
        private const float Noise = 6f;

        private static readonly (string name, MoveTactic v)[] MoveOpts =
            { ("강행군", MoveTactic.ForcedMarch), ("유격", MoveTactic.Skirmish), ("방진", MoveTactic.Phalanx) };
        private static readonly (string name, OpTactic v)[] OpOpts =
        {
            ("일점사", OpTactic.FocusFire), ("폭발", OpTactic.OpeningBurst), ("보존", OpTactic.Preserve),
            ("전력", OpTactic.AllIn), ("결사", OpTactic.LastStand),
        };

        private struct Combo { public string Name; public MoveTactic Move; public OpTactic Op; }
        private static readonly Combo[] Combos = BuildCombos();

        private static Combo[] BuildCombos()
        {
            var list = new List<Combo>();
            foreach (var (mn, mv) in MoveOpts)
                foreach (var (on, ov) in OpOpts)
                    list.Add(new Combo { Name = $"{mn}·{on}", Move = mv, Op = ov });
            return list.ToArray();
        }

        // Same compositions and layout as TeamComboExperiment.
        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };
        private static readonly int[] Ranged = { 6, 2, 3, 2, 5 };
        private static readonly int[] AllArcher = { 2, 2, 2, 2, 2 };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };

        [Test, Timeout(14400000)] // ~72 min expected; 4 h ceiling
        public void Run()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            TeamTacticTuning baseTt = TeamTacticTuning.Resolve(data);

            var matchups = new (string name, int[] a, int[] b)[]
            {
                ("원거리 혼성 미러", Ranged, Ranged),
                ("근접 중심 미러", Melee, Melee),
                ("근접 중심(A) vs 원거리 혼성(B)", Melee, Ranged),
                ("근접 중심(A) vs 궁수만 5(B)", Melee, AllArcher),
            };

            int L = Combos.Length;
            var ks = new[] { 1, 2 };
            var full = new float[ks.Length][][,];
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int played = 0;
            for (int k = 0; k < ks.Length; k++)
            {
                TeamTacticTuning tt = WithK(baseTt, ks[k]);
                full[k] = new float[matchups.Length][,];
                for (int m = 0; m < matchups.Length; m++)
                {
                    full[k][m] = new float[L, L];
                    for (int i = 0; i < L; i++)
                        for (int j = 0; j < L; j++)
                        {
                            bool preserve = Combos[i].Op == OpTactic.Preserve || Combos[j].Op == OpTactic.Preserve;
                            if (k > 0 && !preserve) { full[k][m][i, j] = full[0][m][i, j]; continue; }
                            full[k][m][i, j] = Cell(data, skills, tuning, tt, matchups[m].a, matchups[m].b, i, j);
                            played++;
                        }
                    Debug.Log($"[Experiment] team-tactic-verify K={ks[k]} {matchups[m].name} done — {played} cells, {watch.Elapsed.TotalMinutes:0.0} min");
                }
            }

            var all = new int[L];
            for (int i = 0; i < L; i++) all[i] = i;

            var sb = new StringBuilder();
            sb.AppendLine("# 팀 전술 실제 코드 재측정 (team-tactics §12)");
            sb.AppendLine();
            sb.AppendLine($"- 실제 sim 전술(`TeamTactics` → `CombatSimulation`), 틱 사이 흉내 없음. 시드 {Seeds}개 × 양쪽 진영 = 칸당 {Seeds * 2}판, 최대 {MaxRounds}라운드, 이월, 전멸 종료.");
            sb.AppendLine("- 수치 = ConstantTable(`TeamTacticTuning.Resolve`). 리더 = 각 팀 첫 영웅. 교전 거리 배율 = 양 팀 `EngageHoldMul`.");
            sb.AppendLine("- 보존 동시 후퇴 상한 K: K = 1 전체 900칸, K = 2는 보존이 한쪽이라도 있는 324칸만 다시 돌리고 나머지는 K = 1 값을 쓴다.");
            sb.AppendLine("- 판정: A1 = 내 조합 기준, 미러 A3 = 반복 제거 후 남은 조합끼리, A2 = 레버 단위. 비교 기준 = 5회차 `team-combo-pass5.md` \"보존 회복 0%\" 묶음(원거리 미러 A3 평균 20%p, 근접 16%p, A2 ✅, A1 미달 3건).");
            sb.AppendLine($"- 표 = A팀 승률(행 = 나, 열 = 상대). 잡음 ±{Noise:0}%p. 실행 {played}칸, {watch.Elapsed.TotalMinutes:0}분.");
            sb.AppendLine();

            sb.AppendLine("## K 비교 요약");
            sb.AppendLine();
            sb.AppendLine("| 항목 | K = 1 | K = 2 |");
            sb.AppendLine("|---|---|---|");
            var summaries = new Summary[ks.Length];
            for (int k = 0; k < ks.Length; k++) summaries[k] = Summarize(full[k], matchups, all);
            for (int m = 0; m < matchups.Length; m++)
            {
                if (!ReferenceEquals(matchups[m].a, matchups[m].b)) continue;
                sb.AppendLine($"| {matchups[m].name} 미러 A3 평균 (남은 조합 수) | {summaries[0].MirrorA3[m]:0}%p ({summaries[0].MirrorKept[m]}) | {summaries[1].MirrorA3[m]:0}%p ({summaries[1].MirrorKept[m]}) |");
            }
            sb.AppendLine($"| A1 열등 건수 | {summaries[0].A1Count} | {summaries[1].A1Count} |");
            sb.AppendLine($"| A2 (레버 단위) | {summaries[0].A2} | {summaries[1].A2} |");
            for (int m = 0; m < matchups.Length; m++)
                sb.AppendLine($"| 보존 평균 승률 — {matchups[m].name} | {PreserveMean(full[0][m], matchups[m]):0}% | {PreserveMean(full[1][m], matchups[m]):0}% |");
            sb.AppendLine();

            for (int k = 0; k < ks.Length; k++)
            {
                sb.AppendLine($"# K = {ks[k]}");
                sb.AppendLine();
                sb.Append(summaries[k].Text);
                sb.AppendLine("## 대전별 행렬");
                sb.AppendLine();
                for (int m = 0; m < matchups.Length; m++)
                {
                    sb.AppendLine($"### {matchups[m].name}");
                    sb.AppendLine();
                    AppendMatrix(sb, full[k][m], all, all);
                    sb.AppendLine();
                }
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "team-tactic-verify.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] team-tactic-verify report written: {path}");
        }

        /// <summary>
        /// Preserve retreat-length sweep (2026-11-16, after the §12 run showed Preserve dominant): 4 / 3 / 2 s at K = 1.
        /// Only the Preserve cells (324 per variant) are played; every other cell does not read the Preserve values, so
        /// it is taken from the K = 1 matrices of the previous report (Logs/cli/team-tactic-verify.md, rounded to 1 %p —
        /// well inside the ±6 %p noise). The 6 s column = that report as is. Report: Logs/cli/team-preserve-sweep.md.
        /// </summary>
        [Test, Timeout(14400000)] // ~45–57 min expected
        public void RunPreserveSeconds()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            TeamTacticTuning baseTt = TeamTacticTuning.Resolve(data);

            var matchups = new (string name, int[] a, int[] b)[]
            {
                ("원거리 혼성 미러", Ranged, Ranged),
                ("근접 중심 미러", Melee, Melee),
                ("근접 중심(A) vs 원거리 혼성(B)", Melee, Ranged),
                ("근접 중심(A) vs 궁수만 5(B)", Melee, AllArcher),
            };
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            float[][,] prev = LoadK1Matrices(Path.Combine(dir, "team-tactic-verify.md"), matchups);

            var seconds = new[] { 6f, 4f, 3f, 2f };
            int L = Combos.Length;
            var full = new float[seconds.Length][][,];
            full[0] = prev;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int played = 0;
            for (int v = 1; v < seconds.Length; v++)
            {
                TeamTacticTuning tt = WithPreserve(baseTt, 1, seconds[v]);
                full[v] = new float[matchups.Length][,];
                for (int m = 0; m < matchups.Length; m++)
                {
                    full[v][m] = new float[L, L];
                    for (int i = 0; i < L; i++)
                        for (int j = 0; j < L; j++)
                        {
                            bool preserve = Combos[i].Op == OpTactic.Preserve || Combos[j].Op == OpTactic.Preserve;
                            if (!preserve) { full[v][m][i, j] = prev[m][i, j]; continue; }
                            full[v][m][i, j] = Cell(data, skills, tuning, tt, matchups[m].a, matchups[m].b, i, j);
                            played++;
                        }
                    Debug.Log($"[Experiment] preserve-sweep {seconds[v]:0}s {matchups[m].name} done — {played} cells, {watch.Elapsed.TotalMinutes:0.0} min");
                }
            }

            var all = new int[L];
            for (int i = 0; i < L; i++) all[i] = i;
            var summaries = new Summary[seconds.Length];
            for (int v = 0; v < seconds.Length; v++) summaries[v] = Summarize(full[v], matchups, all);

            var sb = new StringBuilder();
            sb.AppendLine("# 보존 후퇴 시간 비교 (6 / 4 / 3 / 2초, K = 1)");
            sb.AppendLine();
            sb.AppendLine($"- 실제 sim 전술, 시드 {Seeds}개 × 양쪽 진영 = 칸당 {Seeds * 2}판. 보존이 들어간 칸만 새로 돌림({played}칸, {watch.Elapsed.TotalMinutes:0}분).");
            sb.AppendLine("- 보존이 없는 칸과 6초 열 = `team-tactic-verify.md` K = 1 행렬(1%p 단위 반올림).");
            sb.AppendLine("- 비교 기준 = 5회차 흉내: 원거리 미러 A3 평균 20%p, 근접 16%p, A2 ✅, A1 미달 3건.");
            sb.AppendLine();
            sb.AppendLine("## 요약");
            sb.AppendLine();
            var head = new StringBuilder("| 항목 |");
            var sep = new StringBuilder("|---|");
            foreach (float s in seconds) { head.Append($" {s:0}초 |"); sep.Append("---|"); }
            sb.AppendLine(head.ToString());
            sb.AppendLine(sep.ToString());
            for (int m = 0; m < matchups.Length; m++)
            {
                if (!ReferenceEquals(matchups[m].a, matchups[m].b)) continue;
                var row = new StringBuilder($"| {matchups[m].name} A3 평균 (남은 조합 수) |");
                foreach (Summary s in summaries) row.Append($" {s.MirrorA3[m]:0}%p ({s.MirrorKept[m]}) |");
                sb.AppendLine(row.ToString());
            }
            var a1 = new StringBuilder("| A1 열등 건수 |");
            var a2 = new StringBuilder("| A2 (레버 단위) |");
            foreach (Summary s in summaries) { a1.Append($" {s.A1Count} |"); a2.Append($" {s.A2} |"); }
            sb.AppendLine(a1.ToString());
            sb.AppendLine(a2.ToString());
            for (int m = 0; m < matchups.Length; m++)
            {
                var row = new StringBuilder($"| 보존 평균 승률 — {matchups[m].name} |");
                for (int v = 0; v < seconds.Length; v++) row.Append($" {PreserveMean(full[v][m], matchups[m]):0}% |");
                sb.AppendLine(row.ToString());
            }
            sb.AppendLine();

            for (int v = 1; v < seconds.Length; v++)
            {
                sb.AppendLine($"# 보존 {seconds[v]:0}초");
                sb.AppendLine();
                sb.Append(summaries[v].Text);
                sb.AppendLine("## 대전별 행렬");
                sb.AppendLine();
                for (int m = 0; m < matchups.Length; m++)
                {
                    sb.AppendLine($"### {matchups[m].name}");
                    sb.AppendLine();
                    AppendMatrix(sb, full[v][m], all, all);
                    sb.AppendLine();
                }
            }

            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "team-preserve-sweep.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] preserve-sweep report written: {path}");
        }

        // 2026-11-16/17 sweeps (team quota 1/2/3 ± "3+ alive", travel cap 200/350, return cost +5…60 %) were removed with
        // their experimental sim knobs once the rule was decided (spec §12: +10 % adopted). Their reports stay in
        // Logs/cli/team-preserve-{quota,cost,cost2}.md. NOTE: those runs left Preserve out of TacticSide.AffectsDamage, so
        // the return cost applied only when some side also had a damage tactic — RunPreserveReturnCost re-measures.

        /// <summary>
        /// Return-cost sweep with the adopted rule (2026-11-17): ReturnTaken 0 / +5 / +10 / +15 %. The "0 %" column is
        /// played too (not taken from team-tactic-verify.md, which still had the healed early return).
        /// Report: Logs/cli/team-preserve-final.md.
        /// </summary>
        [Test, Timeout(14400000)] // ~60 min expected (4 × 324 cells)
        public void RunPreserveReturnCost()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            TeamTacticTuning b = TeamTacticTuning.Resolve(data);
            SweepPreserve(data, "# 보존 복귀 후 받는 피해 — 확정 규칙 재측정 (6초, K = 1, 조기 복귀 없음)",
                "- 피해 +N% = 후퇴를 마치고 돌아온 영웅이 그 라운드 끝까지 받는 피해 +N%. 첫 열은 옛 기준(team-tactic-verify.md K = 1).",
                "team-preserve-final.md",
                new (string, TeamTacticTuning)[]
                {
                    ("옛 기준", b), ("피해 0%", WithReturnTaken(b, 0f)), ("피해 +5%", WithReturnTaken(b, 0.05f)),
                    ("피해 +10%", WithReturnTaken(b, 0.10f)), ("피해 +15%", WithReturnTaken(b, 0.15f)),
                });
        }

        // Shared Preserve-variant sweep: variants[0] = the current rule (taken from team-tactic-verify.md K = 1, not
        // played); every other variant replays only the Preserve cells (324) and reuses the rest.
        private static void SweepPreserve(IGameDataProvider data, string title, string note, string fileName,
            (string name, TeamTacticTuning tt)[] variants)
        {
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);

            var matchups = new (string name, int[] a, int[] b)[]
            {
                ("원거리 혼성 미러", Ranged, Ranged),
                ("근접 중심 미러", Melee, Melee),
                ("근접 중심(A) vs 원거리 혼성(B)", Melee, Ranged),
                ("근접 중심(A) vs 궁수만 5(B)", Melee, AllArcher),
            };
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            float[][,] prev = LoadK1Matrices(Path.Combine(dir, "team-tactic-verify.md"), matchups);

            int L = Combos.Length;
            var full = new float[variants.Length][][,];
            full[0] = prev;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int played = 0;
            for (int v = 1; v < variants.Length; v++)
            {
                TeamTacticTuning tt = variants[v].tt;
                full[v] = new float[matchups.Length][,];
                for (int m = 0; m < matchups.Length; m++)
                {
                    full[v][m] = new float[L, L];
                    for (int i = 0; i < L; i++)
                        for (int j = 0; j < L; j++)
                        {
                            bool preserve = Combos[i].Op == OpTactic.Preserve || Combos[j].Op == OpTactic.Preserve;
                            if (!preserve) { full[v][m][i, j] = prev[m][i, j]; continue; }
                            full[v][m][i, j] = Cell(data, skills, tuning, tt, matchups[m].a, matchups[m].b, i, j);
                            played++;
                        }
                    Debug.Log($"[Experiment] {fileName} {variants[v].name} {matchups[m].name} done — {played} cells, {watch.Elapsed.TotalMinutes:0.0} min");
                }
            }

            var all = new int[L];
            for (int i = 0; i < L; i++) all[i] = i;
            var summaries = new Summary[variants.Length];
            for (int v = 0; v < variants.Length; v++) summaries[v] = Summarize(full[v], matchups, all);

            var sb = new StringBuilder();
            sb.AppendLine(title);
            sb.AppendLine();
            sb.AppendLine($"- 실제 sim 전술, 시드 {Seeds}개 × 양쪽 진영 = 칸당 {Seeds * 2}판. 보존이 들어간 칸만 새로 돌림({played}칸, {watch.Elapsed.TotalMinutes:0}분).");
            sb.AppendLine(note);
            sb.AppendLine($"- 보존이 없는 칸과 '{variants[0].name}' 열 = `team-tactic-verify.md` K = 1 행렬(1%p 단위 반올림).");
            sb.AppendLine("- 비교 기준 = 5회차 흉내: 원거리 미러 A3 평균 20%p, 근접 16%p, A2 ✅, A1 미달 3건.");
            sb.AppendLine();
            sb.AppendLine("## 요약");
            sb.AppendLine();
            var head = new StringBuilder("| 항목 |");
            var sep = new StringBuilder("|---|");
            foreach (var vr in variants) { head.Append($" {vr.name} |"); sep.Append("---|"); }
            sb.AppendLine(head.ToString());
            sb.AppendLine(sep.ToString());
            for (int m = 0; m < matchups.Length; m++)
            {
                if (!ReferenceEquals(matchups[m].a, matchups[m].b)) continue;
                var row = new StringBuilder($"| {matchups[m].name} A3 평균 (남은 조합 수) |");
                foreach (Summary s in summaries) row.Append($" {s.MirrorA3[m]:0}%p ({s.MirrorKept[m]}) |");
                sb.AppendLine(row.ToString());
            }
            var a1 = new StringBuilder("| A1 열등 건수 |");
            var a2 = new StringBuilder("| A2 (레버 단위) |");
            foreach (Summary s in summaries) { a1.Append($" {s.A1Count} |"); a2.Append($" {s.A2} |"); }
            sb.AppendLine(a1.ToString());
            sb.AppendLine(a2.ToString());
            for (int m = 0; m < matchups.Length; m++)
            {
                var row = new StringBuilder($"| 보존 평균 승률 — {matchups[m].name} |");
                for (int v = 0; v < variants.Length; v++) row.Append($" {PreserveMean(full[v][m], matchups[m]):0}% |");
                sb.AppendLine(row.ToString());
            }
            sb.AppendLine();

            for (int v = 1; v < variants.Length; v++)
            {
                sb.AppendLine($"# 보존 {variants[v].name}");
                sb.AppendLine();
                sb.Append(summaries[v].Text);
                sb.AppendLine("## 대전별 행렬");
                sb.AppendLine();
                for (int m = 0; m < matchups.Length; m++)
                {
                    sb.AppendLine($"### {matchups[m].name}");
                    sb.AppendLine();
                    AppendMatrix(sb, full[v][m], all, all);
                    sb.AppendLine();
                }
            }

            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, fileName);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] report written: {path}");
        }

        private static TeamTacticTuning WithReturnTaken(TeamTacticTuning t, float returnTaken) => new TeamTacticTuning(
            t.SkirmishMoveLockSeconds, t.SkirmishBackpedalSpeedMul, t.SkirmishAttackCooldownMul,
            t.PhalanxRadius, t.PhalanxReduceOne, t.PhalanxReduceTwo, t.PhalanxIsolatedPenalty, t.PhalanxMoveSpeedMul,
            t.FocusFireBonus, t.FocusFireLeaderTaken,
            t.BurstSeconds, t.BurstAttackCooldownMul, t.BurstMoveSpeedMul,
            t.TiredSeconds, t.TiredAttackCooldownMul, t.TiredMoveSpeedMul,
            t.PreserveHpFrac, t.PreserveSeconds, returnTaken,
            t.AllInDamageBonus, t.AllInUpfrontHpFrac,
            t.LastStandPerDeath, t.LastStandMaxStacks, t.LastStandTaken,
            t.PreserveMinEngaged);

        // Reads the "# K = 1" → "### <matchup>" matrices of team-tactic-verify.md (row = combo, cells "NN%", last = mean).
        private static float[][,] LoadK1Matrices(string path, (string name, int[] a, int[] b)[] matchups)
        {
            Assert.IsTrue(File.Exists(path), $"previous report missing: {path} — run Run() first");
            string[] lines = File.ReadAllLines(path);
            int L = Combos.Length;
            var result = new float[matchups.Length][,];
            int start = System.Array.IndexOf(lines, "# K = 1");
            int end = System.Array.IndexOf(lines, "# K = 2");
            Assert.IsTrue(start >= 0 && end > start, "K = 1 section not found");
            for (int m = 0; m < matchups.Length; m++)
            {
                int h = System.Array.IndexOf(lines, $"### {matchups[m].name}", start);
                // the summary section also has "### <mirror name>" — take the LAST one before "# K = 2" (= the matrix)
                int last = -1;
                for (int i = start; i < end; i++) if (lines[i] == $"### {matchups[m].name}") last = i;
                h = last;
                Assert.IsTrue(h >= 0, $"matrix for {matchups[m].name} not found");
                var M = new float[L, L];
                for (int r = 0; r < L; r++)
                {
                    string[] cells = lines[h + 4 + r].Split('|');
                    Assert.AreEqual(Combos[r].Name, cells[1].Trim(), $"row {r} of {matchups[m].name}");
                    for (int c = 0; c < L; c++)
                        M[r, c] = float.Parse(cells[2 + c].Trim().TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture);
                }
                result[m] = M;
            }
            return result;
        }

        private static TeamTacticTuning WithPreserve(TeamTacticTuning t, int k, float seconds) => new TeamTacticTuning(
            t.SkirmishMoveLockSeconds, t.SkirmishBackpedalSpeedMul, t.SkirmishAttackCooldownMul,
            t.PhalanxRadius, t.PhalanxReduceOne, t.PhalanxReduceTwo, t.PhalanxIsolatedPenalty, t.PhalanxMoveSpeedMul,
            t.FocusFireBonus, t.FocusFireLeaderTaken,
            t.BurstSeconds, t.BurstAttackCooldownMul, t.BurstMoveSpeedMul,
            t.TiredSeconds, t.TiredAttackCooldownMul, t.TiredMoveSpeedMul,
            t.PreserveHpFrac, seconds, t.PreserveReturnTaken,
            t.AllInDamageBonus, t.AllInUpfrontHpFrac,
            t.LastStandPerDeath, t.LastStandMaxStacks, t.LastStandTaken,
            k);

        private static TeamTacticTuning WithK(TeamTacticTuning t, int k) => new TeamTacticTuning(
            t.SkirmishMoveLockSeconds, t.SkirmishBackpedalSpeedMul, t.SkirmishAttackCooldownMul,
            t.PhalanxRadius, t.PhalanxReduceOne, t.PhalanxReduceTwo, t.PhalanxIsolatedPenalty, t.PhalanxMoveSpeedMul,
            t.FocusFireBonus, t.FocusFireLeaderTaken,
            t.BurstSeconds, t.BurstAttackCooldownMul, t.BurstMoveSpeedMul,
            t.TiredSeconds, t.TiredAttackCooldownMul, t.TiredMoveSpeedMul,
            t.PreserveHpFrac, t.PreserveSeconds, t.PreserveReturnTaken,
            t.AllInDamageBonus, t.AllInUpfrontHpFrac,
            t.LastStandPerDeath, t.LastStandMaxStacks, t.LastStandTaken,
            k);

        // Mean A-side win rate of the cells where A plays Preserve (mirror: rows only; otherwise both sides, B flipped).
        private static float PreserveMean(float[,] M, (string name, int[] a, int[] b) mu)
        {
            float sum = 0f; int cnt = 0;
            bool mirror = ReferenceEquals(mu.a, mu.b);
            for (int i = 0; i < Combos.Length; i++)
                for (int j = 0; j < Combos.Length; j++)
                {
                    if (Combos[i].Op == OpTactic.Preserve) { sum += M[i, j]; cnt++; }
                    if (!mirror && Combos[j].Op == OpTactic.Preserve) { sum += 100f - M[i, j]; cnt++; }
                }
            return cnt > 0 ? sum / cnt : float.NaN;
        }

        private sealed class Summary
        {
            public readonly Dictionary<int, float> MirrorA3 = new Dictionary<int, float>();
            public readonly Dictionary<int, int> MirrorKept = new Dictionary<int, int>();
            public int A1Count;
            public string A2;
            public string Text;
        }

        private static Summary Summarize(float[][,] full, (string name, int[] a, int[] b)[] matchups, int[] judged)
        {
            var s = new Summary();
            var sb = new StringBuilder();
            int L = Combos.Length;
            sb.AppendLine("## 요약 — 미러");
            sb.AppendLine();
            for (int m = 0; m < matchups.Length; m++)
            {
                if (!ReferenceEquals(matchups[m].a, matchups[m].b)) continue;
                float[,] M = full[m];
                int[] rational = IteratedRational(M, judged);
                var rn = new List<string>();
                foreach (int r in rational) rn.Add(Combos[r].Name);
                sb.AppendLine($"### {matchups[m].name}");
                sb.AppendLine();
                sb.AppendLine($"- 반복 제거 후 남는 조합 {rational.Length}/{judged.Length}: {string.Join(" / ", rn)}");
                float a3Min = float.MaxValue, a3Max = 0f, a3Sum = 0f;
                foreach (int c in rational)
                {
                    float max = float.MinValue, min = float.MaxValue;
                    foreach (int r in rational) { max = Mathf.Max(max, M[r, c]); min = Mathf.Min(min, M[r, c]); }
                    a3Min = Mathf.Min(a3Min, max - min); a3Max = Mathf.Max(a3Max, max - min); a3Sum += max - min;
                }
                float a3Mean = a3Sum / rational.Length;
                s.MirrorA3[m] = a3Mean;
                s.MirrorKept[m] = rational.Length;
                sb.AppendLine($"- 미러 A3(남은 조합끼리, 상대 조합별 최고−최저): 최소 {a3Min:0}%p / 평균 {a3Mean:0}%p / 최대 {a3Max:0}%p (목표 20~30%p)");
                float a3AllSum = 0f;
                foreach (int c in judged)
                {
                    float max = float.MinValue, min = float.MaxValue;
                    foreach (int r in judged) { max = Mathf.Max(max, M[r, c]); min = Mathf.Min(min, M[r, c]); }
                    a3AllSum += max - min;
                }
                sb.AppendLine($"- 참고: {judged.Length}개 전부끼리의 A3 평균 {a3AllSum / judged.Length:0}%p");
                sb.AppendLine();
                sb.AppendLine("| 상대 조합 | 최선 대응 | 승률 | 최악 대응 | 승률 | A3 |");
                sb.AppendLine("|---|---|---|---|---|---|");
                foreach (int c in judged)
                {
                    int bestR = -1, worstR = -1;
                    foreach (int r in judged)
                    {
                        if (bestR < 0 || M[r, c] > M[bestR, c]) bestR = r;
                        if (worstR < 0 || M[r, c] < M[worstR, c]) worstR = r;
                    }
                    sb.AppendLine($"| {Combos[c].Name} | {Combos[bestR].Name} | {M[bestR, c]:0}% | {Combos[worstR].Name} | {M[worstR, c]:0}% | {M[bestR, c] - M[worstR, c]:0}%p |");
                }
                sb.AppendLine();
                AppendSlotMeans(sb, M, judged);
                sb.AppendLine($"- 상성 고리(행이 열을 {50 + Noise:0}% 이상으로 이김, 남은 조합끼리): {Beats(M, rational)}");
                sb.AppendLine();
            }

            sb.AppendLine("## 요약 — 내 조합 기준 (A1·A2)");
            sb.AppendLine();
            var comps = new (string name, int[] comp)[] { ("원거리 혼성", Ranged), ("근접 중심", Melee), ("궁수만 5", AllArcher) };
            var a2 = new bool[L];
            foreach (var (compName, comp) in comps)
            {
                var cols = new List<float[]>();
                for (int m = 0; m < matchups.Length; m++)
                {
                    bool mirror = ReferenceEquals(matchups[m].a, matchups[m].b);
                    bool asA = ReferenceEquals(matchups[m].a, comp);
                    bool asB = !mirror && ReferenceEquals(matchups[m].b, comp);
                    if (!asA && !asB) continue;
                    foreach (int c in judged)
                    {
                        var v = new float[judged.Length];
                        for (int r = 0; r < judged.Length; r++)
                            v[r] = asA ? full[m][judged[r], c] : 100f - full[m][c, judged[r]];
                        cols.Add(v);
                    }
                }
                var dom = new List<string>();
                var bestCount = new int[judged.Length];
                for (int r = 0; r < judged.Length; r++)
                {
                    for (int o = 0; o < judged.Length; o++)
                    {
                        if (o == r) continue;
                        bool lower = true;
                        foreach (float[] v in cols) if (!(v[r] < v[o] - Noise)) { lower = false; break; }
                        if (lower) { dom.Add($"{Combos[judged[r]].Name} < {Combos[judged[o]].Name}"); break; }
                    }
                    for (int c = 0; c < cols.Count; c++)
                    {
                        float max = float.MinValue;
                        foreach (float x in cols[c]) max = Mathf.Max(max, x);
                        if (cols[c][r] >= max - 0.0001f) { a2[judged[r]] = true; bestCount[r]++; }
                    }
                }
                s.A1Count += dom.Count;
                sb.AppendLine($"### 내 조합 = {compName} (상대 {cols.Count}가지)");
                sb.AppendLine();
                sb.AppendLine("| 내 작전 | 평균 승률 | 최저 | 최고 | 최선인 상대 수 |");
                sb.AppendLine("|---|---|---|---|---|");
                for (int r = 0; r < judged.Length; r++)
                {
                    float sum = 0f, lo = float.MaxValue, hi = float.MinValue;
                    foreach (float[] v in cols) { sum += v[r]; lo = Mathf.Min(lo, v[r]); hi = Mathf.Max(hi, v[r]); }
                    sb.AppendLine($"| {Combos[judged[r]].Name} | {sum / cols.Count:0}% | {lo:0}% | {hi:0}% | {bestCount[r]} |");
                }
                sb.AppendLine();
                sb.AppendLine($"- A1 열등(조합 기준): {(dom.Count == 0 ? "없음 ✅" : string.Join(", ", dom) + " ❌")}");
                sb.AppendLine();
            }
            var neverBest = new List<string>();
            foreach (int i in judged) if (!a2[i]) neverBest.Add(Combos[i].Name);
            var leverFail = new List<string>();
            foreach (var (mn, mv) in MoveOpts)
            {
                bool ok = false;
                foreach (int i in judged) if (Combos[i].Move == mv && a2[i]) ok = true;
                if (!ok) leverFail.Add(mn);
            }
            foreach (var (on, ov) in OpOpts)
            {
                bool ok = false;
                foreach (int i in judged) if (Combos[i].Op == ov && a2[i]) ok = true;
                if (!ok) leverFail.Add(on);
            }
            s.A2 = leverFail.Count == 0 ? "✅" : "❌ " + string.Join(", ", leverFail);
            sb.AppendLine($"- A2(레버 단위): {(leverFail.Count == 0 ? "모든 레버가 어딘가에서 최선 ✅" : "최선인 곳이 없음 — " + string.Join(", ", leverFail) + " ❌")}");
            sb.AppendLine($"- 참고 — 조합 단위로 최선인 곳이 없는 조합: {(neverBest.Count == 0 ? "없음" : string.Join(", ", neverBest))}");
            sb.AppendLine();
            s.Text = sb.ToString();
            return s;
        }

        private static void AppendSlotMeans(StringBuilder sb, float[,] M, int[] judged)
        {
            var parts = new List<string>();
            foreach (var (mn, mv) in MoveOpts)
            {
                float sum = 0f; int cnt = 0;
                foreach (int r in judged) if (Combos[r].Move == mv) foreach (int c in judged) { sum += M[r, c]; cnt++; }
                parts.Add($"{mn} {sum / cnt:0}%");
            }
            var parts2 = new List<string>();
            foreach (var (on, ov) in OpOpts)
            {
                float sum = 0f; int cnt = 0;
                foreach (int r in judged) if (Combos[r].Op == ov) foreach (int c in judged) { sum += M[r, c]; cnt++; }
                parts2.Add($"{on} {sum / cnt:0}%");
            }
            sb.AppendLine($"- 칸별 평균 승률 — 기동: {string.Join(", ", parts)} / 두 번째 칸: {string.Join(", ", parts2)}");
        }

        private static int[] IteratedRational(float[,] M, int[] idx)
        {
            var alive = new List<int>(idx);
            bool removed = true;
            while (removed && alive.Count > 1)
            {
                removed = false;
                foreach (int r in alive)
                {
                    foreach (int o in alive)
                    {
                        if (o == r) continue;
                        bool lower = true;
                        foreach (int c in alive) if (!(M[r, c] < M[o, c] - Noise)) { lower = false; break; }
                        if (lower) { alive.Remove(r); removed = true; break; }
                    }
                    if (removed) break;
                }
            }
            return alive.ToArray();
        }

        private static string Beats(float[,] M, int[] idx)
        {
            var list = new List<string>();
            foreach (int r in idx)
                foreach (int c in idx)
                    if (r != c && M[r, c] >= 50f + Noise) list.Add($"{Combos[r].Name} > {Combos[c].Name} ({M[r, c]:0}%)");
            return list.Count == 0 ? "없음" : string.Join(", ", list);
        }

        // ── Preserve diagnosis (2026-11-16) ─────────────────────────────
        /// <summary>
        /// Why does Preserve win? Per case the tested side P plays X·보존, then X·일점사 as the control, against the same
        /// fixed enemy combo (150 seeds × 2 sides each, default tuning = 6 s / K = 1). Pure external tick-by-tick
        /// observation — no sim change. Report: Logs/cli/team-preserve-diag.md.
        /// </summary>
        [Test, Timeout(3600000)]
        public void RunPreserveDiagnosis()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            TeamTacticTuning tt = TeamTacticTuning.Resolve(data);

            var cases = new (string name, int[] p, int[] e, MoveTactic pMove, string enemy)[]
            {
                ("원거리 혼성 미러 — 나 방진, 상대 방진·일점사", Ranged, Ranged, MoveTactic.Phalanx, "방진·일점사"),
                ("원거리 혼성 vs 근접 중심 — 나 방진, 상대 강행군·폭발", Ranged, Melee, MoveTactic.Phalanx, "강행군·폭발"),
                ("궁수만 5 vs 근접 중심 — 나 방진, 상대 강행군·폭발", AllArcher, Melee, MoveTactic.Phalanx, "강행군·폭발"),
                ("근접 중심 미러 — 나 강행군, 상대 강행군·폭발", Melee, Melee, MoveTactic.ForcedMarch, "강행군·폭발"),
            };
            var variants = new (string name, OpTactic op)[] { ("보존", OpTactic.Preserve), ("일점사(대조)", OpTactic.FocusFire) };

            var sb = new StringBuilder();
            sb.AppendLine("# 보존 진단 — 왜 보존이 이기나");
            sb.AppendLine();
            sb.AppendLine($"기본값(후퇴 {tt.PreserveSeconds:0}초, HP {tt.PreserveHpFrac * 100f:0}% 시작, K = {tt.PreserveMinEngaged}). " +
                          $"칸당 {Seeds} 시드 × 양쪽 = {Seeds * 2}판, 최대 {MaxRounds}라운드. 나(P)만 운영 전술을 바꾸고 상대는 고정.");
            sb.AppendLine();
            sb.AppendLine("- **40% 도달**: 내 영웅이 라운드 안에서 처음 HP 40% 이하가 된 순간(보존이면 이때 후퇴). 대조군도 같은 순간을 잰다.");
            sb.AppendLine("- **노리던 적**: 그 순간 직전 틱에 이 영웅을 표적으로 잡고 있던 살아 있는 적 수.");
            sb.AppendLine("- **다음 공격까지**: 그 적들이 (아무에게나) 다음 기본 공격을 시작할 때까지 걸린 시간. 라운드 안에 못 하면 '못 함'.");
            sb.AppendLine("- **적 표적 전환**: 적의 표적이 바뀐 횟수(이전 표적이 아직 살아 있을 때만).");
            sb.AppendLine("- **피해/초**: 전투 시간 1초당 HP 감소 합(기본 공격+스킬). 공격 빈도 = 기본 공격 시작 수 ÷ 살아 있던 영웅·초.");
            sb.AppendLine();

            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var cs in cases)
            {
                int ei = ComboIndex(cs.enemy);
                sb.AppendLine($"## {cs.name}");
                sb.AppendLine();
                sb.AppendLine("| 항목 | " + string.Join(" | ", System.Array.ConvertAll(variants, v => v.name)) + " |");
                sb.AppendLine("|---|" + string.Concat(System.Array.ConvertAll(variants, _ => "---|")));
                var results = new DiagStats[variants.Length];
                for (int v = 0; v < variants.Length; v++)
                {
                    var s = new DiagStats();
                    for (int pTeam = 0; pTeam <= 1; pTeam++)
                    {
                        for (int seed = 1; seed <= Seeds; seed++)
                        {
                            var all = new List<HeroCombatant>(10);
                            AddTeam(all, data, skills, cs.p, pTeam);
                            AddTeam(all, data, skills, cs.e, 1 - pTeam);
                            var tactics = new TeamTactics[2];
                            tactics[pTeam] = new TeamTactics(cs.pMove, variants[v].op, LeaderId(pTeam));
                            tactics[1 - pTeam] = new TeamTactics(Combos[ei].Move, Combos[ei].Op, LeaderId(1 - pTeam));
                            RoundResult r = DiagMatch(all, seed, tactics, tuning, tt, pTeam, s);
                            s.Matches++;
                            if (r.WinningTeam == pTeam) s.Wins += 1f;
                            else if (r.WinningTeam < 0) s.Wins += 0.5f;
                        }
                    }
                    results[v] = s;
                }
                AppendDiagRows(sb, results);
                sb.AppendLine();
            }
            sb.AppendLine($"소요 {watch.Elapsed.TotalMinutes:0.0}분");

            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "cli");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "team-preserve-diag.md"), sb.ToString());
        }

        /// <summary>
        /// Second Preserve diagnosis (2026-11-17): what happens to a hero AFTER it returns? "Marked" hero = Preserve: has
        /// returned from its retreat this round; control (일점사): has dropped to ≤ 40 % HP this round. Compares marked vs
        /// other (unmarked, not retreating) allies: damage taken (% MaxHp / s), enemy targeting share, time to first hit,
        /// distance to the nearest enemy at the mark, fate. Report: Logs/cli/team-preserve-diag2.md.
        /// </summary>
        [Test, Timeout(3600000)]
        public void RunPreserveReturnDiagnosis()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            TeamTacticTuning tt = TeamTacticTuning.Resolve(data);

            var cases = new (string name, int[] p, int[] e, MoveTactic pMove, string enemy)[]
            {
                ("원거리 혼성 미러 — 나 방진, 상대 방진·일점사", Ranged, Ranged, MoveTactic.Phalanx, "방진·일점사"),
                ("원거리 혼성 vs 근접 중심 — 나 방진, 상대 강행군·폭발", Ranged, Melee, MoveTactic.Phalanx, "강행군·폭발"),
                ("궁수만 5 vs 근접 중심 — 나 방진, 상대 강행군·폭발", AllArcher, Melee, MoveTactic.Phalanx, "강행군·폭발"),
                ("근접 중심 미러 — 나 강행군, 상대 강행군·폭발", Melee, Melee, MoveTactic.ForcedMarch, "강행군·폭발"),
            };
            var variants = new (string name, OpTactic op)[] { ("보존", OpTactic.Preserve), ("일점사(대조)", OpTactic.FocusFire) };

            var sb = new StringBuilder();
            sb.AppendLine("# 보존 진단 2 — 돌아온 영웅은 어떻게 되나");
            sb.AppendLine();
            sb.AppendLine($"기본값(후퇴 {tt.PreserveSeconds:0}초, K = {tt.PreserveMinEngaged}). 칸당 {Seeds} 시드 × 양쪽 = {Seeds * 2}판.");
            sb.AppendLine();
            sb.AppendLine("- **표시 영웅**: 보존 = 이번 라운드에 후퇴를 마치고 돌아온 영웅(돌아온 순간부터). 대조(일점사) = 이번 라운드에 HP 40% 이하가 된 영웅(그 순간부터).");
            sb.AppendLine("- **다른 아군**: 표시되지 않았고 후퇴 중도 아닌 살아 있는 아군.");
            sb.AppendLine("- **받는 피해**: 최대 HP 대비 %/초 (살아 있고 후퇴 중이 아닌 시간 기준).");
            sb.AppendLine("- **표적 비율**: 적의 표적 중 표시 영웅 비율 ÷ 노릴 수 있는 내 영웅 중 표시 영웅 비율. 1 = 머릿수만큼, 1보다 작으면 덜 노림.");
            sb.AppendLine();

            foreach (var cs in cases)
            {
                int ei = ComboIndex(cs.enemy);
                var res = new ReturnStats[variants.Length];
                for (int v = 0; v < variants.Length; v++)
                {
                    var s = new ReturnStats();
                    for (int pTeam = 0; pTeam <= 1; pTeam++)
                        for (int seed = 1; seed <= Seeds; seed++)
                        {
                            var all = new List<HeroCombatant>(10);
                            AddTeam(all, data, skills, cs.p, pTeam);
                            AddTeam(all, data, skills, cs.e, 1 - pTeam);
                            var tactics = new TeamTactics[2];
                            tactics[pTeam] = new TeamTactics(cs.pMove, variants[v].op, LeaderId(pTeam));
                            tactics[1 - pTeam] = new TeamTactics(Combos[ei].Move, Combos[ei].Op, LeaderId(1 - pTeam));
                            ReturnMatch(all, seed, tactics, tuning, tt, pTeam, variants[v].op == OpTactic.Preserve, s);
                            s.Matches++;
                        }
                    res[v] = s;
                }

                sb.AppendLine($"## {cs.name}");
                sb.AppendLine();
                sb.AppendLine("| 항목 | " + string.Join(" | ", System.Array.ConvertAll(variants, x => x.name)) + " |");
                sb.AppendLine("|---|" + string.Concat(System.Array.ConvertAll(variants, _ => "---|")));
                void Row(string label, System.Func<ReturnStats, string> f)
                {
                    sb.Append($"| {label} |");
                    foreach (ReturnStats s in res) sb.Append($" {f(s)} |");
                    sb.AppendLine();
                }
                static double D(double a, double b) => b > 0 ? a / b : 0;
                Row("판당 표시 영웅", s => $"{D(s.Marks, s.Matches):0.00}");
                Row("표시 순간 HP (최대 대비)", s => $"{D(s.MarkHpPct, s.Marks) * 100:0}%");
                Row("받는 피해 — 표시 영웅 (%/초)", s => $"{D(s.MarkedDmgPct, s.MarkedSec) * 100:0.00}");
                Row("받는 피해 — 다른 아군 (%/초)", s => $"{D(s.OtherDmgPct, s.OtherSec) * 100:0.00}");
                Row("표적 비율 (1 = 머릿수만큼)", s => $"{D(D(s.TgtMarked, s.TgtAll), D(s.ExpSum, s.ExpSamples)):0.00}");
                Row("표시 후 첫 피격까지 (초)", s => $"{D(s.FirstHitSum, s.FirstHitN):0.0}");
                Row("라운드 끝까지 한 번도 안 맞음", s => $"{D(s.NeverHit, s.Marks) * 100:0}%");
                Row("가장 가까운 적까지 거리 — 표시 영웅", s => $"{D(s.MarkDist, s.Marks):0}");
                Row("가장 가까운 적까지 거리 — 다른 아군 평균", s => $"{D(s.OtherDist, s.OtherDistN):0}");
                Row("표시 영웅 라운드 안 사망", s => $"{D(s.MarkedDied, s.Marks) * 100:0}%");
                Row("사망까지 걸린 시간 (초, 죽은 경우)", s => $"{D(s.DeathTimeSum, s.MarkedDied):0.0}");
                sb.AppendLine();
            }

            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "cli");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "team-preserve-diag2.md"), sb.ToString(), new UTF8Encoding(false));
        }

        private sealed class ReturnStats
        {
            public int Matches, Marks, FirstHitN, NeverHit, MarkedDied, OtherDistN, ExpSamples;
            public double MarkHpPct, MarkedDmgPct, MarkedSec, OtherDmgPct, OtherSec, TgtMarked, TgtAll, ExpSum;
            public double FirstHitSum, MarkDist, OtherDist, DeathTimeSum;
        }

        private static float NearestEnemyDist(List<HeroCombatant> all, HeroCombatant h)
        {
            float best = float.MaxValue;
            foreach (HeroCombatant e in all)
            {
                if (e.TeamId == h.TeamId || !e.IsAlive) continue;
                float d = SimVec2.SqrDistance(h.Position, e.Position);
                if (d < best) best = d;
            }
            return best == float.MaxValue ? 0f : (float)System.Math.Sqrt(best);
        }

        private static void ReturnMatch(List<HeroCombatant> all, int seed, TeamTactics[] tactics, CombatTuning tuning,
            TeamTacticTuning tt, int pTeam, bool preserve, ReturnStats s)
        {
            int n = all.Count;
            var idx = new Dictionary<HeroCombatant, int>(n);
            for (int i = 0; i < n; i++) idx[all[i]] = i;
            var prevHp = new float[n];
            var prevRet = new float[n];
            var prevAlive = new bool[n];
            var marked = new bool[n];
            var markTime = new float[n];
            var hitPending = new bool[n];
            float hold = tuning.EngageHoldMul;
            for (int round = 0; round < MaxRounds; round++)
            {
                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                    null, hold, hold, tuning, tactics[0], tactics[1], tt);
                System.Array.Clear(marked, 0, n);
                System.Array.Clear(hitPending, 0, n);
                bool done = false;
                while (!done)
                {
                    for (int i = 0; i < n; i++)
                    {
                        prevHp[i] = all[i].CurrentHp;
                        prevRet[i] = all[i].RetreatRemaining;
                        prevAlive[i] = all[i].IsAlive;
                    }
                    float now = sim.Elapsed;
                    done = sim.Tick();

                    // 1) damage + fate, by the PRE-tick mark state
                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant h = all[i];
                        if (h.TeamId != pTeam || !prevAlive[i] || prevRet[i] > 0f) continue;
                        float pct = System.Math.Max(0f, prevHp[i] - h.CurrentHp) / h.Stats.MaxHp;
                        if (marked[i])
                        {
                            s.MarkedDmgPct += pct;
                            s.MarkedSec += TickInterval;
                            if (pct > 0f && hitPending[i]) { s.FirstHitSum += now - markTime[i]; s.FirstHitN++; hitPending[i] = false; }
                            if (!h.IsAlive) { s.MarkedDied++; s.DeathTimeSum += now - markTime[i]; }
                        }
                        else
                        {
                            s.OtherDmgPct += pct;
                            s.OtherSec += TickInterval;
                        }
                    }

                    // 2) new marks
                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant h = all[i];
                        if (h.TeamId != pTeam || marked[i] || !h.IsAlive) continue;
                        bool mark = preserve
                            ? prevRet[i] > 0f && h.RetreatRemaining <= 0f
                            : h.CurrentHp <= h.Stats.MaxHp * tt.PreserveHpFrac;
                        if (!mark) continue;
                        marked[i] = true;
                        markTime[i] = now;
                        hitPending[i] = true;
                        s.Marks++;
                        s.MarkHpPct += h.CurrentHp / h.Stats.MaxHp;
                        s.MarkDist += NearestEnemyDist(all, h);
                        foreach (HeroCombatant o in all)
                        {
                            if (o == h || o.TeamId != pTeam || !o.IsTargetable || marked[idx[o]]) continue;
                            s.OtherDist += NearestEnemyDist(all, o);
                            s.OtherDistN++;
                        }
                    }

                    // 3) targeting share (post-tick)
                    int targetable = 0, markedTargetable = 0;
                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant h = all[i];
                        if (h.TeamId != pTeam || !h.IsTargetable) continue;
                        targetable++;
                        if (marked[i]) markedTargetable++;
                    }
                    if (markedTargetable > 0)
                    {
                        s.ExpSum += (double)markedTargetable / targetable;
                        s.ExpSamples++;
                        for (int j = 0; j < n; j++)
                        {
                            HeroCombatant e = all[j];
                            if (e.TeamId == pTeam || !e.IsAlive || e.CurrentTarget == null || e.CurrentTarget.TeamId != pTeam) continue;
                            s.TgtAll++;
                            if (marked[idx[e.CurrentTarget]]) s.TgtMarked++;
                        }
                    }
                }
                for (int i = 0; i < n; i++) if (hitPending[i] && all[i].IsAlive) s.NeverHit++;
                if (sim.Result.Reason == RoundEndReason.TeamWiped) break;
            }
        }

        private static int ComboIndex(string name)
        {
            for (int i = 0; i < Combos.Length; i++) if (Combos[i].Name == name) return i;
            throw new System.ArgumentException(name);
        }

        private sealed class DiagStats
        {
            public int Matches, Rounds, Retreats, RetreatTimerEnds, RetreatHealEnds, RetreatDied;
            public float Wins;
            public int LowEvents, LowAliveRoundEnd, LowAliveMatchEnd, TargetersAtEvent;
            public int GapSamples, GapLost;
            public double GapSum;
            public int EnemySwitches, EnemyAttacks, PAttacks, PDeaths, EDeaths;
            public double PDamageTaken, EDamageTaken, PHeal, CombatSeconds, PAliveSeconds, EAliveSeconds, DmgOnRetreating;
        }

        private sealed class DiagObserver : ISimObserver
        {
            public int PTeam;
            public DiagStats S;
            public float Now;
            public readonly Dictionary<HeroCombatant, float> Pending = new();

            public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds)
            {
                if (attacker.TeamId == PTeam) S.PAttacks++;
                else S.EnemyAttacks++;
                if (Pending.TryGetValue(attacker, out float t0))
                {
                    S.GapSum += Now - t0;
                    S.GapSamples++;
                    Pending.Remove(attacker);
                }
            }

            public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result)
            {
                if (target.TeamId == PTeam && target.RetreatRemaining > 0f && !result.Evaded) S.DmgOnRetreating += result.Damage;
            }

            public void OnHeroDied(HeroCombatant hero)
            {
                if (hero.TeamId == PTeam) S.PDeaths++;
                else S.EDeaths++;
            }
        }

        // Play() with tick-by-tick bookkeeping (pre-tick snapshot → Tick → diff). Read-only on the combatants.
        private static RoundResult DiagMatch(List<HeroCombatant> all, int seed, TeamTactics[] tactics, CombatTuning tuning,
            TeamTacticTuning tt, int pTeam, DiagStats s)
        {
            int n = all.Count;
            var obs = new DiagObserver { PTeam = pTeam, S = s };
            var prevHp = new float[n];
            var prevRet = new float[n];
            var prevTgt = new HeroCombatant[n];
            var low = new bool[n];
            var lowThisRound = new List<int>(n);
            var lowAllRounds = new List<int>(n * MaxRounds);
            float hold = tuning.EngageHoldMul;
            RoundResult r = default;
            for (int round = 0; round < MaxRounds; round++)
            {
                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                    obs, hold, hold, tuning, tactics[0], tactics[1], tt);
                System.Array.Clear(low, 0, n);
                lowThisRound.Clear();
                s.Rounds++;
                bool done = false;
                while (!done)
                {
                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant h = all[i];
                        prevHp[i] = h.CurrentHp;
                        prevRet[i] = h.RetreatRemaining;
                        prevTgt[i] = h.CurrentTarget;
                        if (h.IsAlive)
                        {
                            if (h.TeamId == pTeam) s.PAliveSeconds += TickInterval;
                            else s.EAliveSeconds += TickInterval;
                        }
                    }
                    obs.Now = sim.Elapsed;
                    done = sim.Tick();
                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant h = all[i];
                        float d = h.CurrentHp - prevHp[i];
                        if (h.TeamId == pTeam)
                        {
                            if (d < 0f) s.PDamageTaken -= d;
                            else if (d > 0f) s.PHeal += d;
                            if (prevRet[i] <= 0f && h.RetreatRemaining > 0f) s.Retreats++;
                            if (prevRet[i] > 0f && h.RetreatRemaining <= 0f)
                            {
                                if (!h.IsAlive) s.RetreatDied++;
                                // healed early return removed 2026-11-17 (RetreatHealEnds stays 0)
                                else s.RetreatTimerEnds++;
                            }
                            if (!low[i] && h.IsAlive && h.CurrentHp <= h.Stats.MaxHp * tt.PreserveHpFrac)
                            {
                                low[i] = true;
                                s.LowEvents++;
                                lowThisRound.Add(i);
                                lowAllRounds.Add(i);
                                for (int j = 0; j < n; j++)
                                {
                                    HeroCombatant e = all[j];
                                    if (e.TeamId == pTeam || !e.IsAlive || prevTgt[j] != h) continue;
                                    s.TargetersAtEvent++;
                                    if (!obs.Pending.ContainsKey(e)) obs.Pending[e] = obs.Now;
                                }
                            }
                        }
                        else
                        {
                            if (d < 0f) s.EDamageTaken -= d;
                            if (h.IsAlive && prevTgt[i] != null && h.CurrentTarget != null && h.CurrentTarget != prevTgt[i]
                                && prevTgt[i].IsAlive) s.EnemySwitches++;
                        }
                    }
                }
                s.CombatSeconds += sim.Elapsed;
                foreach (int i in lowThisRound) if (all[i].IsAlive) s.LowAliveRoundEnd++;
                s.GapLost += obs.Pending.Count;
                obs.Pending.Clear();
                r = sim.Result;
                if (r.Reason == RoundEndReason.TeamWiped) break;
            }
            foreach (int i in lowAllRounds) if (all[i].IsAlive) s.LowAliveMatchEnd++;
            return r;
        }

        private static void AppendDiagRows(StringBuilder sb, DiagStats[] v)
        {
            void Row(string label, System.Func<DiagStats, string> f)
            {
                sb.Append($"| {label} |");
                foreach (DiagStats s in v) sb.Append($" {f(s)} |");
                sb.AppendLine();
            }
            static double Div(double a, double b) => b > 0 ? a / b : 0;
            Row("승률", s => $"{Div(s.Wins, s.Matches) * 100:0}%");
            Row("판당 후퇴", s => $"{Div(s.Retreats, s.Matches):0.00}");
            Row("후퇴 끝: 시간 / 회복 / 사망", s => $"{s.RetreatTimerEnds} / {s.RetreatHealEnds} / {s.RetreatDied}");
            Row("판당 40% 도달", s => $"{Div(s.LowEvents, s.Matches):0.00}");
            Row("40% 도달 → 라운드 끝 생존", s => $"{Div(s.LowAliveRoundEnd, s.LowEvents) * 100:0}%");
            Row("40% 도달 → 경기 끝 생존", s => $"{Div(s.LowAliveMatchEnd, s.LowEvents) * 100:0}%");
            Row("도달 순간 노리던 적 (평균)", s => $"{Div(s.TargetersAtEvent, s.LowEvents):0.00}");
            Row("그 적의 다음 공격까지 (초)", s => $"{Div(s.GapSum, s.GapSamples):0.00}");
            Row("다음 공격 못 함 비율", s => $"{Div(s.GapLost, s.GapLost + s.GapSamples) * 100:0}%");
            Row("판당 적 표적 전환", s => $"{Div(s.EnemySwitches, s.Matches):0.0}");
            Row("받은 피해/초 (나)", s => $"{Div(s.PDamageTaken, s.CombatSeconds):0.0}");
            Row("준 피해/초 (상대 HP 감소)", s => $"{Div(s.EDamageTaken, s.CombatSeconds):0.0}");
            Row("회복/초 (나)", s => $"{Div(s.PHeal, s.CombatSeconds):0.0}");
            Row("적 공격 빈도 (회/영웅·초)", s => $"{Div(s.EnemyAttacks, s.EAliveSeconds):0.000}");
            Row("내 공격 빈도 (회/영웅·초)", s => $"{Div(s.PAttacks, s.PAliveSeconds):0.000}");
            Row("판당 사망 (나 / 상대)", s => $"{Div(s.PDeaths, s.Matches):0.00} / {Div(s.EDeaths, s.Matches):0.00}");
            Row("판당 후퇴 중 맞은 피해 (날아오던 투사체)", s => $"{Div(s.DmgOnRetreating, s.Matches):0}");
            Row("판당 전투 시간 (초)", s => $"{Div(s.CombatSeconds, s.Matches):0.0}");
        }

        private static void AppendMatrix(StringBuilder sb, float[,] M, int[] rowIdx, int[] colIdx)
        {
            var head = new StringBuilder("| 나 \\ 상대 |");
            var sep = new StringBuilder("|---|");
            foreach (int j in colIdx) { head.Append($" {Combos[j].Name} |"); sep.Append("---|"); }
            head.Append(" 평균 |");
            sep.Append("---|");
            sb.AppendLine(head.ToString());
            sb.AppendLine(sep.ToString());
            foreach (int i in rowIdx)
            {
                var row = new StringBuilder($"| {Combos[i].Name} |");
                float sum = 0f;
                foreach (int j in colIdx) { row.Append($" {M[i, j]:0}% |"); sum += M[i, j]; }
                row.Append($" {sum / colIdx.Length:0}% |");
                sb.AppendLine(row.ToString());
            }
        }

        private static float Cell(IGameDataProvider data, SkillCatalog skills, CombatTuning tuning, TeamTacticTuning tt,
            int[] compA, int[] compB, int comboA, int comboB)
        {
            float wins = 0f;
            int runs = 0;
            for (int aTeam = 0; aTeam <= 1; aTeam++)
            {
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var all = new List<HeroCombatant>(10);
                    AddTeam(all, data, skills, compA, aTeam);
                    AddTeam(all, data, skills, compB, 1 - aTeam);
                    var tactics = new TeamTactics[2];
                    tactics[aTeam] = new TeamTactics(Combos[comboA].Move, Combos[comboA].Op, LeaderId(aTeam));
                    tactics[1 - aTeam] = new TeamTactics(Combos[comboB].Move, Combos[comboB].Op, LeaderId(1 - aTeam));
                    RoundResult r = Play(all, seed, tactics, tuning, tt);
                    if (r.WinningTeam == aTeam) wins += 1f;
                    else if (r.WinningTeam < 0) wins += 0.5f;
                    runs++;
                }
            }
            return 100f * wins / runs;
        }

        private static string LeaderId(int team) => $"T{team}_0"; // the team's first hero (§7.1)

        // Like MatchController: one CombatSimulation per round over the SAME combatants (HP / death / position carry).
        private static RoundResult Play(List<HeroCombatant> all, int seed, TeamTactics[] tactics, CombatTuning tuning,
            TeamTacticTuning tt)
        {
            float hold = tuning.EngageHoldMul;
            RoundResult r = default;
            for (int round = 0; round < MaxRounds; round++)
            {
                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                    null, hold, hold, tuning, tactics[0], tactics[1], tt,
                    _useCoin ? CombatRng.TieFirstTeam(seed, round) : 0);
                _forcedMarchHook?.Invoke(all, tactics);
                while (!sim.Tick()) { }
                r = sim.Result;
                if (r.Reason == RoundEndReason.TeamWiped) break;
            }
            return r;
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

        // ── ForcedMarch variants (2026-11-20, melee-mirror reinforcement) ─────────────────────────────────────

        // Off for the older runs (their reports were taken with tieFirstTeam = 0); on for the variant run (§6.8 coin,
        // the production path).
        private static bool _useCoin;
        // Runs right after each round's sim ctor (ApplyRoundTactics done) — overrides the ForcedMarch factors.
        private static System.Action<List<HeroCombatant>, TeamTactics[]> _forcedMarchHook;
        private static long _hookHeroes, _hookChanged;

        // (own speed, living-team max, living-team mean) → (move factor, skill-cd factor). null = the real rule.
        private delegate void FmRule(float speed, float max, float mean, out float move, out float cd);

        private static float RealRatio(float speed, float max) => speed > 0f && max > speed ? max / speed : 1f;

        /// <summary>
        /// ForcedMarch reinforcement candidates (2026-11-20, design team-tactics §6.10): A = cap the speed-up,
        /// B = target the living-team MEAN speed instead of the max, C = a steeper skill-cooldown cost. Stage 1 =
        /// the melee-heavy mirror only (the failing judgement): "현재" plays all 225 cells, each variant replays only
        /// the 125 cells where either side picks ForcedMarch (others do not read the rule). Coin on (§6.8).
        /// Report: Logs/cli/forced-march-variants.md.
        /// </summary>
        [Test, Timeout(14400000)] // 975 cells, ~60 min expected
        public void RunForcedMarchVariants()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            TeamTacticTuning tt = TeamTacticTuning.Resolve(data);

            FmRule Cap(float cap) => (float s, float max, float mean, out float mv, out float cd) =>
            {
                mv = Mathf.Min(RealRatio(s, max), cap); cd = mv;
            };
            FmRule Pow(float p) => (float s, float max, float mean, out float mv, out float cd) =>
            {
                mv = RealRatio(s, max); cd = Mathf.Pow(mv, p);
            };
            var variants = new (string name, FmRule rule)[]
            {
                ("현재", null),
                ("A 상한 ×1.2", Cap(1.2f)), ("A 상한 ×1.3", Cap(1.3f)), ("A 상한 ×1.4", Cap(1.4f)),
                ("B 팀 평균", (float s, float max, float mean, out float mv, out float cd) => { mv = RealRatio(s, mean); cd = mv; }),
                ("C 쿨 ratio^1.5", Pow(1.5f)), ("C 쿨 ratio^2", Pow(2f)),
            };

            var matchups = new (string name, int[] a, int[] b)[] { ("근접 중심 미러", Melee, Melee) };
            int L = Combos.Length;
            var all = new int[L];
            for (int i = 0; i < L; i++) all[i] = i;

            var sb = new StringBuilder();
            sb.AppendLine("# 강행군 보강안 측정 — 근접 중심 미러 (2026-11-20)");
            sb.AppendLine();
            sb.AppendLine($"- 실제 sim 전술 + §6.8 동전. 시드 {Seeds}개 × 양쪽 진영 = 칸당 {Seeds * 2}판, 최대 {MaxRounds}라운드, 이월, 전멸 종료. 잡음 ±{Noise:0}%p.");
            sb.AppendLine("- 변형은 라운드 시작(sim 생성 직후) 강행군 팀의 이속·스킬 쿨 배율을 덮어쓴다. 강행군이 없는 칸은 '현재' 값을 쓴다.");
            sb.AppendLine("- A = 이속 배율 상한(쿨 대가 = 실제 배율). B = 목표 = 살아 있는 팀 평균 이속(평균보다 빠른 영웅은 그대로). C = 이속 그대로, 쿨 대가 = ratio^p.");
            sb.AppendLine();

            // Knob sanity (before the long run): the factors each variant gives the melee team at full health.
            sb.AppendLine("## 레버 확인 — 근접 조합 라운드 시작 배율 (이속 / 쿨)");
            sb.AppendLine();
            var speeds = new float[Melee.Length];
            for (int i = 0; i < Melee.Length; i++)
                speeds[i] = CombatantFactory.CreateFromCharacter(data, Melee[i], "probe", 0, default, skills).Stats.MoveSpeed;
            float smax = 0f, ssum = 0f;
            foreach (float s in speeds) { smax = Mathf.Max(smax, s); ssum += s; }
            float smean = ssum / speeds.Length;
            var head = new StringBuilder("| 변형 |");
            var sep = new StringBuilder("|---|");
            for (int i = 0; i < Melee.Length; i++) { head.Append($" 슬롯{i} ({speeds[i]:0}) |"); sep.Append("---|"); }
            sb.AppendLine(head.ToString());
            sb.AppendLine(sep.ToString());
            foreach (var (name, rule) in variants)
            {
                var row = new StringBuilder($"| {name} |");
                foreach (float s in speeds)
                {
                    float mv, cd;
                    if (rule == null) { mv = RealRatio(s, smax); cd = mv; }
                    else rule(s, smax, smean, out mv, out cd);
                    row.Append($" ×{mv:0.00} / ×{cd:0.00} |");
                }
                sb.AppendLine(row.ToString());
            }
            sb.AppendLine();

            var watch = System.Diagnostics.Stopwatch.StartNew();
            int played = 0;
            var full = new float[variants.Length][][,];
            var fired = new string[variants.Length];
            _useCoin = true;
            try
            {
                for (int v = 0; v < variants.Length; v++)
                {
                    FmRule rule = variants[v].rule;
                    _hookHeroes = 0; _hookChanged = 0;
                    _forcedMarchHook = rule == null ? null : (System.Action<List<HeroCombatant>, TeamTactics[]>)((list, tactics) => ApplyFmRule(list, tactics, rule));
                    var M = new float[L, L];
                    for (int i = 0; i < L; i++)
                        for (int j = 0; j < L; j++)
                        {
                            bool fm = Combos[i].Move == MoveTactic.ForcedMarch || Combos[j].Move == MoveTactic.ForcedMarch;
                            if (v > 0 && !fm) { M[i, j] = full[0][0][i, j]; continue; }
                            M[i, j] = Cell(data, skills, tuning, tt, Melee, Melee, i, j);
                            played++;
                        }
                    full[v] = new[] { M };
                    fired[v] = rule == null ? "—" : $"{_hookChanged}/{_hookHeroes}";
                    Debug.Log($"[Experiment] forced-march-variants {variants[v].name} done — {played} cells, {watch.Elapsed.TotalMinutes:0.0} min");
                }
            }
            finally
            {
                _forcedMarchHook = null;
                _useCoin = false;
            }

            sb.AppendLine("## 요약");
            sb.AppendLine();
            sb.AppendLine("| 변형 | 남은 조합 수 | 미러 A3 평균 | 강행군 행 평균 | 강행군·폭발 행 평균 | 배율이 바뀐 영웅(라운드 시작) |");
            sb.AppendLine("|---|---|---|---|---|---|");
            var summaries = new Summary[variants.Length];
            for (int v = 0; v < variants.Length; v++)
            {
                summaries[v] = Summarize(full[v], matchups, all);
                float[,] M = full[v][0];
                float fmSum = 0f, obSum = 0f; int fmCnt = 0, obCnt = 0;
                for (int i = 0; i < L; i++)
                {
                    if (Combos[i].Move != MoveTactic.ForcedMarch) continue;
                    for (int j = 0; j < L; j++)
                    {
                        fmSum += M[i, j]; fmCnt++;
                        if (Combos[i].Op == OpTactic.OpeningBurst) { obSum += M[i, j]; obCnt++; }
                    }
                }
                sb.AppendLine($"| {variants[v].name} | {summaries[v].MirrorKept[0]} | {summaries[v].MirrorA3[0]:0}%p | {fmSum / fmCnt:0}% | {obSum / obCnt:0}% | {fired[v]} |");
            }
            sb.AppendLine();
            sb.AppendLine($"- 실행 {played}칸, {watch.Elapsed.TotalMinutes:0}분. 판정 기준 = 남은 조합 2개 이상 + 미러 A3 20~30%p(현재 1개·0%p).");
            sb.AppendLine();

            for (int v = 0; v < variants.Length; v++)
            {
                sb.AppendLine($"# {variants[v].name}");
                sb.AppendLine();
                string text = summaries[v].Text;
                int cut = text.IndexOf("## 요약 — 내 조합 기준", System.StringComparison.Ordinal);
                sb.Append(cut >= 0 ? text.Substring(0, cut) : text);   // A1/A2 need the other matchups (stage 2)
                sb.AppendLine("## 행렬");
                sb.AppendLine();
                AppendMatrix(sb, full[v][0], all, all);
                sb.AppendLine();
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "forced-march-variants.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] forced-march-variants report written: {path}");
        }

        /// <summary>
        /// Stage 2 (2026-11-20): the cap candidates (variant A ×1.2 / ×1.25 / ×1.3) on all 4 matchups with A1 / A2.
        /// "현재" plays all 900 cells (coin on). A variant replays a cell only when a ForcedMarch side's composition can
        /// actually hit the cap — its full-team max/own ratio exceeds it (a death only lowers the living max, so the
        /// full-team ratio is the ceiling); otherwise the rule cannot change the cell and the "현재" value is reused.
        /// Report: Logs/cli/forced-march-caps.md.
        /// </summary>
        [Test, Timeout(14400000)] // ~2075 cells, ~75–90 min expected
        public void RunForcedMarchCaps()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            TeamTacticTuning tt = TeamTacticTuning.Resolve(data);

            var caps = new[] { 0f, 1.2f, 1.25f, 1.3f };   // 0 = 현재 (the real rule)
            var matchups = new (string name, int[] a, int[] b)[]
            {
                ("원거리 혼성 미러", Ranged, Ranged),
                ("근접 중심 미러", Melee, Melee),
                ("근접 중심(A) vs 원거리 혼성(B)", Melee, Ranged),
                ("근접 중심(A) vs 궁수만 5(B)", Melee, AllArcher),
            };
            float MaxRatio(int[] comp)
            {
                float mx = 0f, mn = float.MaxValue;
                foreach (int id in comp)
                {
                    float s = CombatantFactory.CreateFromCharacter(data, id, "probe", 0, default, skills).Stats.MoveSpeed;
                    mx = Mathf.Max(mx, s); mn = Mathf.Min(mn, s);
                }
                return mx / mn;
            }

            int L = Combos.Length;
            var all = new int[L];
            for (int i = 0; i < L; i++) all[i] = i;
            var full = new float[caps.Length][][,];
            var playedPer = new int[caps.Length];
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int played = 0;
            _useCoin = true;
            try
            {
                for (int v = 0; v < caps.Length; v++)
                {
                    float cap = caps[v];
                    _forcedMarchHook = cap <= 0f ? null : (System.Action<List<HeroCombatant>, TeamTactics[]>)((list, tactics) =>
                        ApplyFmRule(list, tactics, (float s, float max, float mean, out float mv, out float cd) =>
                        {
                            mv = Mathf.Min(RealRatio(s, max), cap); cd = mv;
                        }));
                    full[v] = new float[matchups.Length][,];
                    for (int m = 0; m < matchups.Length; m++)
                    {
                        bool bindA = cap > 0f && MaxRatio(matchups[m].a) > cap;
                        bool bindB = cap > 0f && MaxRatio(matchups[m].b) > cap;
                        var M = new float[L, L];
                        for (int i = 0; i < L; i++)
                            for (int j = 0; j < L; j++)
                            {
                                bool affected = (bindA && Combos[i].Move == MoveTactic.ForcedMarch)
                                    || (bindB && Combos[j].Move == MoveTactic.ForcedMarch);
                                if (v > 0 && !affected) { M[i, j] = full[0][m][i, j]; continue; }
                                M[i, j] = Cell(data, skills, tuning, tt, matchups[m].a, matchups[m].b, i, j);
                                played++; playedPer[v]++;
                            }
                        full[v][m] = M;
                        Debug.Log($"[Experiment] forced-march-caps {(cap <= 0f ? "현재" : $"×{cap:0.00}")} {matchups[m].name} done — {played} cells, {watch.Elapsed.TotalMinutes:0.0} min");
                    }
                }
            }
            finally
            {
                _forcedMarchHook = null;
                _useCoin = false;
            }

            string VName(int v) => caps[v] <= 0f ? "현재" : $"상한 ×{caps[v]:0.00}";
            var summaries = new Summary[caps.Length];
            for (int v = 0; v < caps.Length; v++) summaries[v] = Summarize(full[v], matchups, all);

            float RowMean(float[,] M, System.Func<Combo, bool> pick)
            {
                float sum = 0f; int n = 0;
                for (int i = 0; i < L; i++) if (pick(Combos[i])) for (int j = 0; j < L; j++) { sum += M[i, j]; n++; }
                return sum / n;
            }

            var sb = new StringBuilder();
            sb.AppendLine("# 강행군 상한 2단계 측정 — 4개 대전 (2026-11-20)");
            sb.AppendLine();
            sb.AppendLine($"- 실제 sim 전술 + §6.8 동전. 시드 {Seeds}개 × 양쪽 진영 = 칸당 {Seeds * 2}판, 최대 {MaxRounds}라운드. 잡음 ±{Noise:0}%p.");
            sb.AppendLine("- 상한 = 강행군 이속 배율 min(max/own, 상한), 스킬 쿨 대가 = 같은 배율. 상한이 닿지 않는 조합(팀 최대 배율 ≤ 상한)의 칸은 '현재' 값을 쓴다.");
            sb.AppendLine($"- 조합별 최대 배율: 원거리 혼성 ×{MaxRatio(Ranged):0.00}, 근접 중심 ×{MaxRatio(Melee):0.00}, 궁수만 5 ×{MaxRatio(AllArcher):0.00}.");
            sb.AppendLine($"- 실행 {played}칸, {watch.Elapsed.TotalMinutes:0}분 (변형별 {string.Join(" / ", playedPer)}).");
            sb.AppendLine();
            sb.AppendLine("## 비교 요약");
            sb.AppendLine();
            var hdr = new StringBuilder("| 항목 |");
            var sep = new StringBuilder("|---|");
            for (int v = 0; v < caps.Length; v++) { hdr.Append($" {VName(v)} |"); sep.Append("---|"); }
            sb.AppendLine(hdr.ToString());
            sb.AppendLine(sep.ToString());
            void Line(string label, System.Func<int, string> cell)
            {
                var row = new StringBuilder($"| {label} |");
                for (int v = 0; v < caps.Length; v++) row.Append($" {cell(v)} |");
                sb.AppendLine(row.ToString());
            }
            for (int m = 0; m < matchups.Length; m++)
            {
                if (!ReferenceEquals(matchups[m].a, matchups[m].b)) continue;
                int mm = m;
                Line($"{matchups[m].name} 미러 A3 평균 (남은 조합 수)", v => $"{summaries[v].MirrorA3[mm]:0}%p ({summaries[v].MirrorKept[mm]})");
            }
            Line("A1 열등 건수", v => $"{summaries[v].A1Count}");
            Line("A2 (레버 단위)", v => summaries[v].A2);
            for (int m = 0; m < matchups.Length; m++)
            {
                int mm = m;
                Line($"강행군 행 평균 — {matchups[m].name}", v => $"{RowMean(full[v][mm], c => c.Move == MoveTactic.ForcedMarch):0}%");
                Line($"강행군·일점사(기본) — {matchups[m].name}", v => $"{RowMean(full[v][mm], c => c.Move == MoveTactic.ForcedMarch && c.Op == OpTactic.FocusFire):0}%");
                Line($"강행군·전력(프리셋 1) — {matchups[m].name}", v => $"{RowMean(full[v][mm], c => c.Move == MoveTactic.ForcedMarch && c.Op == OpTactic.AllIn):0}%");
                Line($"강행군·폭발 — {matchups[m].name}", v => $"{RowMean(full[v][mm], c => c.Move == MoveTactic.ForcedMarch && c.Op == OpTactic.OpeningBurst):0}%");
            }
            sb.AppendLine();

            for (int v = 0; v < caps.Length; v++)
            {
                sb.AppendLine($"# {VName(v)}");
                sb.AppendLine();
                sb.Append(summaries[v].Text);
                sb.AppendLine("## 대전별 행렬");
                sb.AppendLine();
                for (int m = 0; m < matchups.Length; m++)
                {
                    sb.AppendLine($"### {matchups[m].name}");
                    sb.AppendLine();
                    AppendMatrix(sb, full[v][m], all, all);
                    sb.AppendLine();
                }
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "forced-march-caps.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] forced-march-caps report written: {path}");
        }

        // ── Phalanx re-measure (2026-11-21, spec team-tactics Q-I) ───────────────────────────────────────────

        private static TeamTacticTuning WithPhalanx(TeamTacticTuning t, float one, float two, float isolated) => new TeamTacticTuning(
            t.SkirmishMoveLockSeconds, t.SkirmishBackpedalSpeedMul, t.SkirmishAttackCooldownMul,
            t.PhalanxRadius, one, two, isolated, t.PhalanxMoveSpeedMul,
            t.FocusFireBonus, t.FocusFireLeaderTaken,
            t.BurstSeconds, t.BurstAttackCooldownMul, t.BurstMoveSpeedMul,
            t.TiredSeconds, t.TiredAttackCooldownMul, t.TiredMoveSpeedMul,
            t.PreserveHpFrac, t.PreserveSeconds, t.PreserveReturnTaken,
            t.AllInDamageBonus, t.AllInUpfrontHpFrac,
            t.LastStandPerDeath, t.LastStandMaxStacks, t.LastStandTaken,
            t.PreserveMinEngaged, t.ForcedMarchMaxRatio);

        /// <summary>
        /// Phalanx strength variants on all 4 matchups (2026-11-21, spec Q-I), on the production rules (ForcedMarch cap
        /// ×1.25, §6.8 coin). "현재" (4/12, isolated +7 %) plays all 900 cells; each variant replays only the cells where
        /// either side picks Phalanx (125 per matchup — the others never read the Phalanx numbers).
        /// (a) weaker reduction 3/10, 2/8 · (b) isolated penalty +12 % · (c) start condition: 1 ally gives nothing (0/12).
        /// Report: Logs/cli/phalanx-variants.md.
        /// </summary>
        [Test, Timeout(14400000)] // 2900 cells, ~115 min expected
        public void RunPhalanxVariants()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            TeamTacticTuning baseTt = TeamTacticTuning.Resolve(data);

            var variants = new (string name, TeamTacticTuning tt)[]
            {
                ($"현재 {baseTt.PhalanxReduceOne * 100:0}/{baseTt.PhalanxReduceTwo * 100:0}·혼자+{baseTt.PhalanxIsolatedPenalty * 100:0}", baseTt),
                ("(a) 3/10", WithPhalanx(baseTt, 0.03f, 0.10f, baseTt.PhalanxIsolatedPenalty)),
                ("(a) 2/8", WithPhalanx(baseTt, 0.02f, 0.08f, baseTt.PhalanxIsolatedPenalty)),
                ("(b) 혼자+12", WithPhalanx(baseTt, baseTt.PhalanxReduceOne, baseTt.PhalanxReduceTwo, 0.12f)),
                ("(c) 0/12", WithPhalanx(baseTt, 0f, baseTt.PhalanxReduceTwo, baseTt.PhalanxIsolatedPenalty)),
            };
            var matchups = new (string name, int[] a, int[] b)[]
            {
                ("원거리 혼성 미러", Ranged, Ranged),
                ("근접 중심 미러", Melee, Melee),
                ("근접 중심(A) vs 원거리 혼성(B)", Melee, Ranged),
                ("근접 중심(A) vs 궁수만 5(B)", Melee, AllArcher),
            };

            int L = Combos.Length;
            var all = new int[L];
            for (int i = 0; i < L; i++) all[i] = i;
            var full = new float[variants.Length][][,];
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int played = 0;
            _useCoin = true;
            try
            {
                for (int v = 0; v < variants.Length; v++)
                {
                    full[v] = new float[matchups.Length][,];
                    for (int m = 0; m < matchups.Length; m++)
                    {
                        var M = new float[L, L];
                        for (int i = 0; i < L; i++)
                            for (int j = 0; j < L; j++)
                            {
                                bool ph = Combos[i].Move == MoveTactic.Phalanx || Combos[j].Move == MoveTactic.Phalanx;
                                if (v > 0 && !ph) { M[i, j] = full[0][m][i, j]; continue; }
                                M[i, j] = Cell(data, skills, tuning, variants[v].tt, matchups[m].a, matchups[m].b, i, j);
                                played++;
                            }
                        full[v][m] = M;
                        Debug.Log($"[Experiment] phalanx-variants {variants[v].name} {matchups[m].name} done — {played} cells, {watch.Elapsed.TotalMinutes:0.0} min");
                    }
                }
            }
            finally { _useCoin = false; }

            var summaries = new Summary[variants.Length];
            for (int v = 0; v < variants.Length; v++) summaries[v] = Summarize(full[v], matchups, all);

            float RowMean(float[,] M, System.Func<Combo, bool> pick)
            {
                float sum = 0f; int n = 0;
                for (int i = 0; i < L; i++) if (pick(Combos[i])) for (int j = 0; j < L; j++) { sum += M[i, j]; n++; }
                return sum / n;
            }
            // Mirror: the combo with the highest row mean, and the best response against it.
            string TopAndCounter(float[,] M)
            {
                int top = 0; float topMean = float.MinValue;
                for (int i = 0; i < L; i++)
                {
                    float s = 0f; for (int j = 0; j < L; j++) s += M[i, j];
                    if (s / L > topMean) { topMean = s / L; top = i; }
                }
                int best = 0;
                for (int r = 1; r < L; r++) if (M[r, top] > M[best, top]) best = r;
                return $"{Combos[top].Name} {topMean:0}% / {Combos[best].Name} {M[best, top]:0}%";
            }

            var sb = new StringBuilder();
            sb.AppendLine("# 방진 재측정 — 4개 대전 (2026-11-21, spec Q-I)");
            sb.AppendLine();
            sb.AppendLine($"- 실제 sim 전술(강행군 상한 ×{baseTt.ForcedMarchMaxRatio:0.00}) + §6.8 동전. 시드 {Seeds}개 × 양쪽 진영 = 칸당 {Seeds * 2}판, 최대 {MaxRounds}라운드. 잡음 ±{Noise:0}%p.");
            sb.AppendLine("- 방진 수치 = 아군 1명 감소 / 2명 이상 감소 · 혼자 벌칙(받는 피해 %). 변형은 방진이 한쪽이라도 있는 칸만 다시 돌리고 나머지는 '현재' 값.");
            sb.AppendLine($"- 실행 {played}칸, {watch.Elapsed.TotalMinutes:0}분.");
            sb.AppendLine();
            sb.AppendLine("## 비교 요약");
            sb.AppendLine();
            var hdr = new StringBuilder("| 항목 |");
            var sep = new StringBuilder("|---|");
            foreach (var (name, _) in variants) { hdr.Append($" {name} |"); sep.Append("---|"); }
            sb.AppendLine(hdr.ToString());
            sb.AppendLine(sep.ToString());
            void Line(string label, System.Func<int, string> cell)
            {
                var row = new StringBuilder($"| {label} |");
                for (int v = 0; v < variants.Length; v++) row.Append($" {cell(v)} |");
                sb.AppendLine(row.ToString());
            }
            for (int m = 0; m < matchups.Length; m++)
            {
                if (!ReferenceEquals(matchups[m].a, matchups[m].b)) continue;
                int mm = m;
                Line($"{matchups[m].name} A3 (남은 조합)", v => $"{summaries[v].MirrorA3[mm]:0}%p ({summaries[v].MirrorKept[mm]})");
                Line($"{matchups[m].name} 1위 / 그 천적", v => TopAndCounter(full[v][mm]));
            }
            Line("A1 열등 건수", v => $"{summaries[v].A1Count}");
            Line("A2 (레버 단위)", v => summaries[v].A2);
            for (int m = 0; m < matchups.Length; m++)
            {
                int mm = m;
                Line($"기동 평균 강행군/유격/방진 — {matchups[m].name}", v =>
                    $"{RowMean(full[v][mm], c => c.Move == MoveTactic.ForcedMarch):0}/{RowMean(full[v][mm], c => c.Move == MoveTactic.Skirmish):0}/{RowMean(full[v][mm], c => c.Move == MoveTactic.Phalanx):0}");
                Line($"방진·일점사 — {matchups[m].name}", v => $"{RowMean(full[v][mm], c => c.Move == MoveTactic.Phalanx && c.Op == OpTactic.FocusFire):0}%");
            }
            sb.AppendLine();

            for (int v = 0; v < variants.Length; v++)
            {
                sb.AppendLine($"# {variants[v].name}");
                sb.AppendLine();
                sb.Append(summaries[v].Text);
                sb.AppendLine("## 대전별 행렬");
                sb.AppendLine();
                for (int m = 0; m < matchups.Length; m++)
                {
                    sb.AppendLine($"### {matchups[m].name}");
                    sb.AppendLine();
                    AppendMatrix(sb, full[v][m], all, all);
                    sb.AppendLine();
                }
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "phalanx-variants.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] phalanx-variants report written: {path}");
        }

        // ── FocusFire re-measure (2026-11-21, spec team-tactics Q-J) ─────────────────────────────────────────

        private static TeamTacticTuning WithFocusFire(TeamTacticTuning t, float bonus, float leaderTaken) => new TeamTacticTuning(
            t.SkirmishMoveLockSeconds, t.SkirmishBackpedalSpeedMul, t.SkirmishAttackCooldownMul,
            t.PhalanxRadius, t.PhalanxReduceOne, t.PhalanxReduceTwo, t.PhalanxIsolatedPenalty, t.PhalanxMoveSpeedMul,
            bonus, leaderTaken,
            t.BurstSeconds, t.BurstAttackCooldownMul, t.BurstMoveSpeedMul,
            t.TiredSeconds, t.TiredAttackCooldownMul, t.TiredMoveSpeedMul,
            t.PreserveHpFrac, t.PreserveSeconds, t.PreserveReturnTaken,
            t.AllInDamageBonus, t.AllInUpfrontHpFrac,
            t.LastStandPerDeath, t.LastStandMaxStacks, t.LastStandTaken,
            t.PreserveMinEngaged, t.ForcedMarchMaxRatio);

        /// <summary>
        /// FocusFire strength variants on all 4 matchups (2026-11-21, spec Q-J), on the production rules (Phalanx 2/8,
        /// ForcedMarch cap ×1.25, §6.8 coin). "현재" (bonus +20 %, leader taken +20 %) plays all 900 cells; each variant
        /// replays only the cells where either side picks FocusFire (125 per matchup — the others never read these numbers).
        /// (a) weaker bonus 15 / 10 · (b) higher leader cost 30 · (c) both 15 / 30.
        /// Report: Logs/cli/focusfire-variants.md.
        /// </summary>
        [Test, Timeout(14400000)] // 2900 cells, ~125 min expected
        public void RunFocusFireVariants()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            TeamTacticTuning baseTt = TeamTacticTuning.Resolve(data);

            var variants = new (string name, TeamTacticTuning tt)[]
            {
                ($"현재 +{baseTt.FocusFireBonus * 100:0}/리더+{baseTt.FocusFireLeaderTaken * 100:0}", baseTt),
                ("(a) +15/리더+20", WithFocusFire(baseTt, 0.15f, baseTt.FocusFireLeaderTaken)),
                ("(a) +10/리더+20", WithFocusFire(baseTt, 0.10f, baseTt.FocusFireLeaderTaken)),
                ("(b) +20/리더+30", WithFocusFire(baseTt, baseTt.FocusFireBonus, 0.30f)),
                ("(c) +15/리더+30", WithFocusFire(baseTt, 0.15f, 0.30f)),
            };
            var matchups = new (string name, int[] a, int[] b)[]
            {
                ("원거리 혼성 미러", Ranged, Ranged),
                ("근접 중심 미러", Melee, Melee),
                ("근접 중심(A) vs 원거리 혼성(B)", Melee, Ranged),
                ("근접 중심(A) vs 궁수만 5(B)", Melee, AllArcher),
            };

            int L = Combos.Length;
            var all = new int[L];
            for (int i = 0; i < L; i++) all[i] = i;
            var full = new float[variants.Length][][,];
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int played = 0;
            _useCoin = true;
            try
            {
                for (int v = 0; v < variants.Length; v++)
                {
                    full[v] = new float[matchups.Length][,];
                    for (int m = 0; m < matchups.Length; m++)
                    {
                        var M = new float[L, L];
                        for (int i = 0; i < L; i++)
                            for (int j = 0; j < L; j++)
                            {
                                bool ff = Combos[i].Op == OpTactic.FocusFire || Combos[j].Op == OpTactic.FocusFire;
                                if (v > 0 && !ff) { M[i, j] = full[0][m][i, j]; continue; }
                                M[i, j] = Cell(data, skills, tuning, variants[v].tt, matchups[m].a, matchups[m].b, i, j);
                                played++;
                            }
                        full[v][m] = M;
                        Debug.Log($"[Experiment] focusfire-variants {variants[v].name} {matchups[m].name} done — {played} cells, {watch.Elapsed.TotalMinutes:0.0} min");
                    }
                }
            }
            finally { _useCoin = false; }

            var summaries = new Summary[variants.Length];
            for (int v = 0; v < variants.Length; v++) summaries[v] = Summarize(full[v], matchups, all);

            float RowMean(float[,] M, System.Func<Combo, bool> pick)
            {
                float sum = 0f; int n = 0;
                for (int i = 0; i < L; i++) if (pick(Combos[i])) for (int j = 0; j < L; j++) { sum += M[i, j]; n++; }
                return sum / n;
            }
            string BestVs(float[,] M, int col)
            {
                int best = 0;
                for (int r = 1; r < L; r++) if (M[r, col] > M[best, col]) best = r;
                return $"{Combos[best].Name} {M[best, col]:0}%";
            }
            string TopAndCounter(float[,] M)
            {
                int top = 0; float topMean = float.MinValue;
                for (int i = 0; i < L; i++)
                {
                    float s = 0f; for (int j = 0; j < L; j++) s += M[i, j];
                    if (s / L > topMean) { topMean = s / L; top = i; }
                }
                return $"{Combos[top].Name} {topMean:0}% / {BestVs(M, top)}";
            }
            int fmFf = ComboIndex("강행군·일점사"), phFf = ComboIndex("방진·일점사");

            var sb = new StringBuilder();
            sb.AppendLine("# 일점사 재측정 — 4개 대전 (2026-11-21, spec Q-J)");
            sb.AppendLine();
            sb.AppendLine($"- 실제 sim 전술(방진 {baseTt.PhalanxReduceOne * 100:0}/{baseTt.PhalanxReduceTwo * 100:0}, 강행군 상한 ×{baseTt.ForcedMarchMaxRatio:0.00}) + §6.8 동전. 시드 {Seeds}개 × 양쪽 진영 = 칸당 {Seeds * 2}판, 최대 {MaxRounds}라운드. 잡음 ±{Noise:0}%p.");
            sb.AppendLine("- 일점사 수치 = 함께 때릴 때 주는 피해 보너스 / 리더 받는 피해 대가(%). 변형은 일점사가 한쪽이라도 있는 칸만 다시 돌리고 나머지는 '현재' 값.");
            sb.AppendLine($"- 실행 {played}칸, {watch.Elapsed.TotalMinutes:0}분.");
            sb.AppendLine();
            sb.AppendLine("## 비교 요약");
            sb.AppendLine();
            var hdr = new StringBuilder("| 항목 |");
            var sep = new StringBuilder("|---|");
            foreach (var (name, _) in variants) { hdr.Append($" {name} |"); sep.Append("---|"); }
            sb.AppendLine(hdr.ToString());
            sb.AppendLine(sep.ToString());
            void Line(string label, System.Func<int, string> cell)
            {
                var row = new StringBuilder($"| {label} |");
                for (int v = 0; v < variants.Length; v++) row.Append($" {cell(v)} |");
                sb.AppendLine(row.ToString());
            }
            for (int m = 0; m < matchups.Length; m++)
            {
                if (!ReferenceEquals(matchups[m].a, matchups[m].b)) continue;
                int mm = m;
                Line($"{matchups[m].name} A3 (남은 조합)", v => $"{summaries[v].MirrorA3[mm]:0}%p ({summaries[v].MirrorKept[mm]})");
                Line($"{matchups[m].name} 1위 / 그 천적", v => TopAndCounter(full[v][mm]));
                Line($"{matchups[m].name} 강행군·일점사 천적", v => BestVs(full[v][mm], fmFf));
                Line($"{matchups[m].name} 방진·일점사 천적", v => BestVs(full[v][mm], phFf));
            }
            Line("A1 열등 건수", v => $"{summaries[v].A1Count}");
            Line("A2 (레버 단위)", v => summaries[v].A2);
            for (int m = 0; m < matchups.Length; m++)
            {
                int mm = m;
                Line($"두 번째 칸 평균 일점사/폭발/보존/전력/결사 — {matchups[m].name}", v =>
                    $"{RowMean(full[v][mm], c => c.Op == OpTactic.FocusFire):0}/{RowMean(full[v][mm], c => c.Op == OpTactic.OpeningBurst):0}/{RowMean(full[v][mm], c => c.Op == OpTactic.Preserve):0}/{RowMean(full[v][mm], c => c.Op == OpTactic.AllIn):0}/{RowMean(full[v][mm], c => c.Op == OpTactic.LastStand):0}");
                Line($"기동 평균 강행군/유격/방진 — {matchups[m].name}", v =>
                    $"{RowMean(full[v][mm], c => c.Move == MoveTactic.ForcedMarch):0}/{RowMean(full[v][mm], c => c.Move == MoveTactic.Skirmish):0}/{RowMean(full[v][mm], c => c.Move == MoveTactic.Phalanx):0}");
            }
            sb.AppendLine();

            for (int v = 0; v < variants.Length; v++)
            {
                sb.AppendLine($"# {variants[v].name}");
                sb.AppendLine();
                sb.Append(summaries[v].Text);
                sb.AppendLine("## 대전별 행렬");
                sb.AppendLine();
                for (int m = 0; m < matchups.Length; m++)
                {
                    sb.AppendLine($"### {matchups[m].name}");
                    sb.AppendLine();
                    AppendMatrix(sb, full[v][m], all, all);
                    sb.AppendLine();
                }
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "focusfire-variants.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] focusfire-variants report written: {path}");
        }

        // Overrides the ForcedMarch factors set by ApplyRoundTactics. The round-start skill cooldowns were already
        // multiplied by the real ratio → rescale them by new/old so they equal Def-based cooldown × new factor.
        private static void ApplyFmRule(List<HeroCombatant> list, TeamTactics[] tactics, FmRule rule)
        {
            for (int team = 0; team < 2; team++)
            {
                if (tactics[team].Move != MoveTactic.ForcedMarch) continue;
                float max = 0f, sum = 0f; int n = 0;
                foreach (HeroCombatant c in list)
                {
                    if (c.TeamId != team || !c.IsAlive) continue;
                    max = Mathf.Max(max, c.Stats.MoveSpeed); sum += c.Stats.MoveSpeed; n++;
                }
                if (n == 0) continue;
                float mean = sum / n;
                foreach (HeroCombatant c in list)
                {
                    if (c.TeamId != team || !c.IsAlive) continue;
                    rule(c.Stats.MoveSpeed, max, mean, out float mv, out float cd);
                    float oldMove = c.TacticMoveMul, oldCd = c.TacticSkillCdMul;
                    _hookHeroes++;
                    if (Mathf.Abs(mv - oldMove) > 1e-4f || Mathf.Abs(cd - oldCd) > 1e-4f) _hookChanged++;
                    c.TacticMoveMul = mv;
                    c.TacticSkillCdMul = cd;
                    if (oldCd > 0f && Mathf.Abs(cd - oldCd) > 1e-6f)
                    {
                        float k = cd / oldCd;
                        SkillState[] sk = c.Skills;
                        for (int s = 0; s < sk.Length; s++)
                            if (sk[s].Def != null) sk[s].CooldownRemaining *= k;
                    }
                }
            }
        }
    }
}
