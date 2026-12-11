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
    /// Team-tactics 2-slot prototype, stage 2 (team-tactics.md §6.8, 2026-11-12) — NOT a regression test.
    /// Each side picks one 기동 lever (T1 강행군 k1 / T2 유격 k1 / T5 방진 4/12) AND one 2nd-slot lever
    /// (T8 일점사 나 / T11 초반 폭발 15초 탈진 후 정상 / T13 보존 / T14 전력 투구 +15/선지불10 / T16 결사 항전) → 15 combos.
    /// Levers emulated BETWEEN ticks, deterministic — same emulation as TeamLeverExperiment (기동) and
    /// TeamSlot2Experiment (2nd slot), combined:
    ///   match start: 기동 stat changes first (T1 speed up to the team's fastest + longer skill cooldowns, T5 speed × 0.85,
    ///   T2 ranged attack interval × 1.1), THEN the T11 base stats are captured from those values.
    ///   per tick: 2nd-slot extra damage and the T5 damage reduction are both computed from the same HP lost (additive).
    /// Explicit — run by name only. Report: Logs/cli/team-combo.md.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class TeamComboExperiment
    {
        private const int Seeds = 150;                 // × 2 sides = 300 matches per cell
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;
        private const float ArenaHalfX = 1100f, ArenaHalfY = 700f;
        private const float Noise = 6f;
        private const float T5Radius = 300f;

        private const int MNone = 0, MT1 = 1, MT2 = 2, MT5 = 5;
        private const int KNone = 0, KT8F = 80, KT11 = 11, KT13 = 13, KT14 = 14, KT16 = 16;

        private sealed class Lever
        {
            public string Name;
            // 기동 slot (provisional values, team-tactics.md §6.6).
            public int Move;
            public float T1SpeedMul = 1f;
            public float T2LockSec = 0.4f, T2Backpedal = 0.9f, T2Mul = 1.1f;          // k1
            public float[] T5Tiers = { 0.04f, 0.12f };
            public float T5SpeedMul = 0.85f, T5IsolatedPenalty = 0.07f;
            // 2nd slot (provisional values, team-tactics.md §6.7).
            public int Kind;
            public float FocusBonus = 0.2f, LeaderTaken = 0.2f;                       // T8 나
            public float BurstSec = 15f, BurstCd = 0.8f, BurstMove = 1.2f;            // T11
            public float TiredCd = 1.15f, TiredMove = 0.9f, TiredSec = 15f;
            // T13 rework (user 2026-11-12): rest while retreating — regen without a healer, return at 70 %.
            public float KeepHpFrac = 0.4f, KeepEndFrac = 0.7f, KeepSec = 6f;         // T13
            public float KeepRegenPerSec = 0.05f, KeepTakenCut, KeepSpeedMul = 1f;
            public float KeepInjuryCd = 1f;   // 5th run: attack interval multiplier after returning, rest of the round
            public float AllInDmg = 0.15f, AllInUpfront = 0.1f;                       // T14
            public float LastStandPerDeath = 0.12f, LastStandTaken = 0.08f;           // T16
            public int Variant;                                                       // 0 = shared; 1/2 = 보존 가/나; 3/4 = 결사 6/8
        }

        private static readonly (string name, int kind)[] MoveOpts = { ("강행군", MT1), ("유격", MT2), ("방진", MT5) };
        private static readonly (string name, int kind)[] Slot2Opts =
            { ("일점사", KT8F), ("폭발", KT11), ("보존", KT13), ("전력", KT14), ("결사", KT16) };

        // 2nd stage, 6th run: 보존 (untargetable while retreating, no skills, threshold 40 %) — regen 0.5 % / 1 %/s; 결사 7 %.
        private static readonly (string tag, int variant, int kind, System.Action<Lever> set)[] Variants =
        {
            ("보존0.5", 1, KT13, l => l.KeepRegenPerSec = 0.005f),
            ("보존1", 2, KT13, l => l.KeepRegenPerSec = 0.01f),
            ("결사7", 3, KT16, l => l.LastStandPerDeath = 0.07f),
        };
        private static readonly (string name, int keep, int last)[] SetDefs =
            { ("보존 회복 0.5% (기준 40%)", 1, 3), ("보존 회복 1% (기준 40%)", 2, 3) };

        private static readonly Lever[] Levers = BuildLevers();

        private static Lever[] BuildLevers()
        {
            var list = new List<Lever> { new Lever { Name = "없음(참고)", Move = MNone, Kind = KNone } };
            foreach (var (mn, mk) in MoveOpts)
                foreach (var (sn, sk) in Slot2Opts)
                {
                    bool varied = false;
                    foreach (var (tag, variant, kind, set) in Variants)
                    {
                        if (kind != sk) continue;
                        varied = true;
                        var l = new Lever { Name = $"{mn}·{tag}", Move = mk, Kind = sk, Variant = variant };
                        set(l);
                        list.Add(l);
                    }
                    if (!varied) list.Add(new Lever { Name = $"{mn}·{sn}", Move = mk, Kind = sk });
                }
            return list.ToArray();
        }

        private static int[] SetMembers(int keep, int last)
        {
            var list = new List<int>();
            for (int i = 1; i < Levers.Length; i++)
            {
                int v = Levers[i].Variant;
                if (v == 0 || v == keep || v == last) list.Add(i);
            }
            return list.ToArray();
        }

        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };
        private static readonly int[] Ranged = { 6, 2, 3, 2, 5 };
        private static readonly int[] AllArcher = { 2, 2, 2, 2, 2 };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };

        private sealed class Probe : ISimObserver, ISkillObserver
        {
            public readonly Dictionary<HeroCombatant, float> HpLost = new Dictionary<HeroCombatant, float>();
            public readonly List<(HeroCombatant a, HeroCombatant t, float dmg)> Hits = new List<(HeroCombatant, HeroCombatant, float)>();
            public void OnAttackStarted(HeroCombatant a, HeroCombatant t, float f) { }
            public void OnAttackResolved(HeroCombatant a, HeroCombatant t, in AttackResult r) { if (!r.Evaded && r.Damage > 0f) Hits.Add((a, t, r.Damage)); }
            public void OnHeroDied(HeroCombatant h) { }
            public void OnSkillCast(HeroCombatant c, SkillSlotKind k, SkillDef s, HeroCombatant p, float f) { }
            public void OnSkillDetonated(HeroCombatant c, SkillDef s, SimVec2 center) { }
            public void OnSkillHit(HeroCombatant c, HeroCombatant t, SkillDef s, in AttackResult r) { if (!r.Evaded && r.Damage > 0f && c != null && t != null && c.TeamId != t.TeamId) Hits.Add((c, t, r.Damage)); }
            public void OnHealed(HeroCombatant c, HeroCombatant t, SkillDef s, float a) { }
            public void OnStatusApplied(HeroCombatant t, StatusKind k, SkillDef s, int ticks) { }
            public void OnStatusEnded(HeroCombatant t, StatusKind k) { }
            public void OnDotTick(HeroCombatant s, HeroCombatant t, float d) { }
            public void OnSkillMoved(HeroCombatant c, SkillDef s, SkillMoveKind k, SimVec2 from, SimVec2 to, float sec) { }

            public void OnDamageTaken(HeroCombatant t, float hpLost, float absorbed)
            {
                if (hpLost <= 0f) return;
                HpLost.TryGetValue(t, out float v);
                HpLost[t] = v + hpLost;
            }
        }

        [Test, Timeout(21600000)]
        public void Run()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            float hold = CombatTuning.Resolve(data).EngageHoldMul; // team-tactics §6 (old Balanced stance value)

            var matchups = new (string name, int[] a, int[] b)[]
            {
                ("원거리 혼성 미러", Ranged, Ranged),
                ("근접 중심 미러", Melee, Melee),
                ("근접 중심(A) vs 원거리 혼성(B)", Melee, Ranged),
                ("근접 중심(A) vs 궁수만 5(B)", Melee, AllArcher),
            };

            int L = Levers.Length;
            var all = new int[L];
            for (int i = 0; i < L; i++) all[i] = i;

            // Only pairs inside one judged set (plus the "없음" reference) are played.
            var full = new float[matchups.Length][,];
            for (int m = 0; m < matchups.Length; m++)
            {
                full[m] = new float[L, L];
                for (int i = 0; i < L; i++)
                    for (int j = 0; j < L; j++)
                        full[m][i, j] = float.NaN;
                foreach (var sd in SetDefs)
                {
                    var g = new List<int> { 0 };
                    g.AddRange(SetMembers(sd.keep, sd.last));
                    foreach (int i in g)
                        foreach (int j in g)
                            if (float.IsNaN(full[m][i, j]))
                                full[m][i, j] = Cell(data, skills, tuning, hold, matchups[m].a, matchups[m].b, i, j);
                }
            }

            var sb = new StringBuilder();
            sb.AppendLine("# 팀 전술 2칸 조합 — 2단계 (기동 3 × 두 번째 칸 5 = 15 조합)");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {Seeds}개 × 양쪽 진영 = 칸당 {Seeds * 2}판. 3라운드, 이월, 전멸 종료. 기준선 그대로, 레버만 틱 사이에 흉내.");
            sb.AppendLine("- 기동: 강행군 k1(팀 최고 이속에 맞춤, 빨라진 만큼 스킬 쿨 증가) / 유격 k1(원거리 이동 잠금 0.4초·뒷걸음질 ×0.9·공격 간격 ×1.1) / 방진 4/12(반경 300 안 2명 −4%·3명 이상 −12% 받는 피해, 혼자 +7%, 이속 ×0.85).");
            sb.AppendLine("- 두 번째 칸: 일점사 나(리더 표적을 같이 때리면 +20%, 리더 받는 피해 +20%) / 폭발(첫 15초 간격 ×0.8·이속 ×1.2, 15~30초 ×1.15·×0.9, 이후 보정 없음) / 보존(HP 40%(또는 30%) 이하 후퇴·공격·스킬 안 함, 후퇴 중 적 표적에서 제외(노리던 적은 가장 가까운 다른 영웅으로 전환, 범위 피해는 맞음), 초당 최대 HP 0.5% 또는 1% 회복, 70% 또는 6초에 복귀, 라운드당 1회; 부상 = 복귀 후 그 라운드 끝까지 공격 간격 ×1.15) / 전력(주는 피해 +15%, 매 라운드 HP 10% 선지불) / 결사(쓰러진 아군당 +7%(최대 4명), 받는 피해 +8%).");
            sb.AppendLine("- 판정: A1 = 내 조합 기준(모든 상대 조합 × 상대 작전), 미러 A3 = 반복 제거 후 남은 조합끼리, A2 = 레버 단위(그 레버가 들어간 조합이 어딘가에서 최선). 없음은 참고값.");
            sb.AppendLine($"- 표 = A팀 승률(행 = 나, 열 = 상대). 잡음 ±{Noise:0}%p.");
            sb.AppendLine();

            foreach (var sd in SetDefs)
            {
            int[] judged = SetMembers(sd.keep, sd.last);
            sb.AppendLine($"# 묶음: {sd.name}");
            sb.AppendLine();
            sb.AppendLine("## 요약 — 미러");
            sb.AppendLine();
            for (int m = 0; m < matchups.Length; m++)
            {
                if (!ReferenceEquals(matchups[m].a, matchups[m].b)) continue;
                float[,] M = full[m];
                int[] rational = IteratedRational(M, judged);
                var rn = new List<string>();
                foreach (int r in rational) rn.Add(Levers[r].Name);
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
                sb.AppendLine($"- 미러 A3(남은 조합끼리, 상대 조합별 최고−최저): 최소 {a3Min:0}%p / 평균 {a3Sum / rational.Length:0}%p / 최대 {a3Max:0}%p (목표 20~30%p)");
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
                    sb.AppendLine($"| {Levers[c].Name} | {Levers[bestR].Name} | {M[bestR, c]:0}% | {Levers[worstR].Name} | {M[worstR, c]:0}% | {M[bestR, c] - M[worstR, c]:0}%p |");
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
                var colLabels = new List<string>();
                var cols = new List<float[]>();
                for (int m = 0; m < matchups.Length; m++)
                {
                    bool mirror = ReferenceEquals(matchups[m].a, matchups[m].b);
                    bool asA = ReferenceEquals(matchups[m].a, comp);
                    bool asB = !mirror && ReferenceEquals(matchups[m].b, comp);
                    if (!asA && !asB) continue;
                    int[] opp = asA ? matchups[m].b : matchups[m].a;
                    foreach (int c in judged)
                    {
                        var v = new float[judged.Length];
                        for (int r = 0; r < judged.Length; r++)
                            v[r] = asA ? full[m][judged[r], c] : 100f - full[m][c, judged[r]];
                        cols.Add(v);
                        colLabels.Add($"{OppName(opp)}·{Levers[c].Name}");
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
                        if (lower) { dom.Add($"{Levers[judged[r]].Name} < {Levers[judged[o]].Name}"); break; }
                    }
                    for (int c = 0; c < cols.Count; c++)
                    {
                        float max = float.MinValue;
                        foreach (float x in cols[c]) max = Mathf.Max(max, x);
                        if (cols[c][r] >= max - 0.0001f) { a2[judged[r]] = true; bestCount[r]++; }
                    }
                }
                sb.AppendLine($"### 내 조합 = {compName} (상대 {cols.Count}가지)");
                sb.AppendLine();
                sb.AppendLine("| 내 작전 | 평균 승률 | 최저 | 최고 | 최선인 상대 수 |");
                sb.AppendLine("|---|---|---|---|---|");
                for (int r = 0; r < judged.Length; r++)
                {
                    float sum = 0f, lo = float.MaxValue, hi = float.MinValue;
                    foreach (float[] v in cols) { sum += v[r]; lo = Mathf.Min(lo, v[r]); hi = Mathf.Max(hi, v[r]); }
                    sb.AppendLine($"| {Levers[judged[r]].Name} | {sum / cols.Count:0}% | {lo:0}% | {hi:0}% | {bestCount[r]} |");
                }
                sb.AppendLine();
                sb.AppendLine($"- A1 열등(조합 기준): {(dom.Count == 0 ? "없음 ✅" : string.Join(", ", dom) + " ❌")}");
                sb.AppendLine();
            }
            var neverBest = new List<string>();
            foreach (int i in judged) if (!a2[i]) neverBest.Add(Levers[i].Name);
            // Lever-level A2 (user 2026-11-12): a lever passes when ANY combo containing it is best somewhere.
            var leverFail = new List<string>();
            foreach (var (mn, mk) in MoveOpts)
            {
                bool ok = false;
                foreach (int i in judged) if (Levers[i].Move == mk && a2[i]) ok = true;
                if (!ok) leverFail.Add(mn);
            }
            foreach (var (sn, sk) in Slot2Opts)
            {
                bool ok = false;
                foreach (int i in judged) if (Levers[i].Kind == sk && a2[i]) ok = true;
                if (!ok) leverFail.Add(sn);
            }
            sb.AppendLine($"- A2(레버 단위): {(leverFail.Count == 0 ? "모든 레버가 어딘가에서 최선 ✅" : "최선인 곳이 없음 — " + string.Join(", ", leverFail) + " ❌")}");
            sb.AppendLine($"- 참고 — 조합 단위로 최선인 곳이 없는 조합: {(neverBest.Count == 0 ? "없음" : string.Join(", ", neverBest))}");
            sb.AppendLine();
            }

            sb.AppendLine("# 대전별 행렬");
            sb.AppendLine();
            for (int m = 0; m < matchups.Length; m++)
            {
                sb.AppendLine($"## {matchups[m].name}");
                sb.AppendLine();
                AppendMatrix(sb, full[m], all, all);
                sb.AppendLine();
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "team-combo.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] team-combo report written: {path}");
        }

        // Mean win rate of each slot choice, averaged over the other slot and all opponent combos (mirror).
        private static void AppendSlotMeans(StringBuilder sb, float[,] M, int[] judged)
        {
            var parts = new List<string>();
            foreach (var (mn, mk) in MoveOpts)
            {
                float sum = 0f; int cnt = 0;
                foreach (int r in judged) if (Levers[r].Move == mk) foreach (int c in judged) { sum += M[r, c]; cnt++; }
                parts.Add($"{mn} {sum / cnt:0}%");
            }
            var parts2 = new List<string>();
            foreach (var (sn, sk) in Slot2Opts)
            {
                float sum = 0f; int cnt = 0;
                foreach (int r in judged) if (Levers[r].Kind == sk) foreach (int c in judged) { sum += M[r, c]; cnt++; }
                parts2.Add($"{sn} {sum / cnt:0}%");
            }
            sb.AppendLine($"- 칸별 평균 승률 — 기동: {string.Join(", ", parts)} / 두 번째 칸: {string.Join(", ", parts2)}");
        }

        private static string OppName(int[] comp) =>
            ReferenceEquals(comp, Ranged) ? "원거리" : ReferenceEquals(comp, Melee) ? "근접" : "궁수5";

        // Iterated elimination of dominated levers inside a mirror (rows and columns shrink together).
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
                    if (r != c && M[r, c] >= 50f + Noise) list.Add($"{Levers[r].Name} > {Levers[c].Name} ({M[r, c]:0}%)");
            return list.Count == 0 ? "없음" : string.Join(", ", list);
        }

        private static void AppendMatrix(StringBuilder sb, float[,] M, int[] rowIdx, int[] colIdx)
        {
            var head = new StringBuilder("| 나 \\ 상대 |");
            var sep = new StringBuilder("|---|");
            foreach (int j in colIdx) { head.Append($" {Levers[j].Name} |"); sep.Append("---|"); }
            head.Append(" 평균 |");
            sep.Append("---|");
            sb.AppendLine(head.ToString());
            sb.AppendLine(sep.ToString());
            foreach (int i in rowIdx)
            {
                var row = new StringBuilder($"| {Levers[i].Name} |");
                float sum = 0f;
                int cnt = 0;
                foreach (int j in colIdx)
                {
                    if (float.IsNaN(M[i, j])) { row.Append(" — |"); continue; }
                    row.Append($" {M[i, j]:0}% |");
                    sum += M[i, j];
                    cnt++;
                }
                row.Append(cnt > 0 ? $" {sum / cnt:0}% |" : " — |");
                sb.AppendLine(row.ToString());
            }
        }

        private static float Cell(IGameDataProvider data, SkillCatalog skills, CombatTuning tuning, float hold,
            int[] compA, int[] compB, int leverA, int leverB)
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
                    var lever = new Lever[2];
                    lever[aTeam] = Levers[leverA];
                    lever[1 - aTeam] = Levers[leverB];
                    RoundResult r = Play(all, seed, lever, tuning, hold);
                    if (r.WinningTeam == aTeam) wins += 1f;
                    else if (r.WinningTeam < 0) wins += 0.5f;
                    runs++;
                }
            }
            return 100f * wins / runs;
        }

        private static bool IsMelee(HeroCombatant c) => c.ClassId == "Warrior" || c.ClassId == "Rogue";

        private static void Injure(HeroCombatant c, Lever lv, float baseCd)
        {
            if (lv.KeepInjuryCd != 1f) SetStats(c, c.Stats.MaxHp, c.Stats.MoveSpeed, baseCd * lv.KeepInjuryCd);
        }

        private static void SetStats(HeroCombatant c, float maxHp, float move, float cd)
        {
            CombatStats s = c.Stats;
            c.Stats = new CombatStats(maxHp, s.Attack, s.Defense, move, s.AttackRange,
                s.EvadeChance, s.CritChance, s.CritMultiplier, cd, s.ProjectileSpeed);
        }

        private static RoundResult Play(List<HeroCombatant> all, int seed, Lever[] lever, CombatTuning tuning, float hold)
        {
            int n = all.Count;

            // 기동 match-start stat levers (persist across rounds).
            var skillCdMul = new float[n];
            for (int i = 0; i < n; i++) skillCdMul[i] = 1f;
            for (int team = 0; team <= 1; team++)
            {
                Lever lv = lever[team];
                if (lv.Move == MT1)
                {
                    float fastest = 0f;
                    foreach (HeroCombatant c in all) if (c.TeamId == team) fastest = Mathf.Max(fastest, c.Stats.MoveSpeed);
                    float target = fastest * lv.T1SpeedMul;
                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant c = all[i];
                        if (c.TeamId != team || c.Stats.MoveSpeed >= target) continue;
                        skillCdMul[i] = c.Stats.MoveSpeed > 0f ? target / c.Stats.MoveSpeed : 1f;
                        SetStats(c, c.Stats.MaxHp, target, c.Stats.AttackCooldown);
                    }
                }
                else if (lv.Move == MT5)
                {
                    foreach (HeroCombatant c in all)
                        if (c.TeamId == team) SetStats(c, c.Stats.MaxHp, c.Stats.MoveSpeed * lv.T5SpeedMul, c.Stats.AttackCooldown);
                }
                else if (lv.Move == MT2)
                {
                    foreach (HeroCombatant c in all)
                        if (c.TeamId == team && !IsMelee(c)) SetStats(c, c.Stats.MaxHp, c.Stats.MoveSpeed, c.Stats.AttackCooldown * lv.T2Mul);
                }
            }

            // T11 base = the stats after the 기동 changes.
            var baseMove = new float[n];
            var baseCd = new float[n];
            for (int i = 0; i < n; i++) { baseMove[i] = all[i].Stats.MoveSpeed; baseCd[i] = all[i].Stats.AttackCooldown; }

            var probe = new Probe();
            var prevPos = new SimVec2[n];
            var prevLock = new float[n];
            var prevCd = new float[n, 2];
            var keepLeft = new float[n];
            var keepUsed = new bool[n];
            var commander = new HeroCombatant[2];
            RoundResult r = default;
            for (int round = 1; round <= 3; round++)
            {
                for (int i = 0; i < n; i++)
                {
                    HeroCombatant c = all[i];
                    Lever lv = lever[c.TeamId];
                    keepLeft[i] = 0f;
                    keepUsed[i] = false;
                    if (lv.Kind == KT13 && lv.KeepInjuryCd != 1f) SetStats(c, c.Stats.MaxHp, c.Stats.MoveSpeed, baseCd[i]); // injury ends with the round
                    if (lv.Kind == KT11) SetStats(c, c.Stats.MaxHp, baseMove[i] * lv.BurstMove, baseCd[i] * lv.BurstCd);
                    if (lv.Kind == KT14 && c.IsAlive)
                        c.CurrentHp = Mathf.Max(1f, c.CurrentHp - c.Stats.MaxHp * lv.AllInUpfront);
                }
                for (int team = 0; team <= 1; team++)
                {
                    commander[team] = null;
                    foreach (HeroCombatant c in all)
                        if (c.TeamId == team) { if (c.IsAlive) commander[team] = c; break; } // leader = the team's slot 0
                }

                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                    probe, hold, hold, tuning);
                for (int i = 0; i < n; i++)
                {
                    prevLock[i] = all[i].MoveLockRemaining;
                    for (int s = 0; s < 2; s++) prevCd[i, s] = 0f;
                }
                bool ended;
                int tick = 0;
                var phase = new int[2];   // T11 per team: 0 burst, 1 tired, 2 normal
                do
                {
                    for (int i = 0; i < n; i++) prevPos[i] = all[i].Position;
                    probe.HpLost.Clear();
                    probe.Hits.Clear();

                    ended = sim.Tick();
                    tick++;
                    float t = tick * TickInterval;

                    // 기동 per tick: T1 longer skill cooldowns, T2 shorter ranged move lock + faster backpedal.
                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant c = all[i];
                        Lever lv = lever[c.TeamId];
                        if (c.IsAlive && lv.Move == MT1 && skillCdMul[i] != 1f)
                        {
                            for (int s = 0; s < 2; s++)
                            {
                                float cd = c.Skills[s].CooldownRemaining;
                                if (cd > prevCd[i, s] + 1e-5f) c.Skills[s].CooldownRemaining = cd * skillCdMul[i];
                                prevCd[i, s] = c.Skills[s].CooldownRemaining;
                            }
                        }
                        if (c.IsAlive && lv.Move == MT2 && !IsMelee(c))
                        {
                            float lockNow = c.MoveLockRemaining;
                            if (lockNow > prevLock[i] + 1e-5f) c.MoveLockRemaining = Mathf.Max(0f, lockNow - (tuning.ActionMoveLockSeconds - lv.T2LockSec));
                            if (c.IsBackpedaling && tuning.BackpedalSpeedMul > 0f)
                                c.Position = prevPos[i] + (c.Position - prevPos[i]) * (lv.T2Backpedal / tuning.BackpedalSpeedMul);
                        }
                        prevLock[i] = c.MoveLockRemaining;
                    }

                    // T11: burst → tired → normal, per team.
                    for (int team = 0; team < 2; team++)
                    {
                        Lever lv = lever[team];
                        if (lv.Kind != KT11 || phase[team] == 2) continue;
                        int next = phase[team];
                        if (phase[team] == 0 && t >= lv.BurstSec) next = 1;
                        if (next == 1 && lv.TiredSec > 0f && t >= lv.BurstSec + lv.TiredSec) next = 2;
                        if (next == phase[team]) continue;
                        phase[team] = next;
                        for (int i = 0; i < n; i++)
                        {
                            HeroCombatant c = all[i];
                            if (c.TeamId != team) continue;
                            if (next == 1) SetStats(c, c.Stats.MaxHp, baseMove[i] * lv.TiredMove, baseCd[i] * lv.TiredCd);
                            else SetStats(c, c.Stats.MaxHp, baseMove[i], baseCd[i]);
                        }
                    }

                    // Damage taken modifiers from the same HP lost: 2nd slot extra (T14, T16, T8 leader) and T5 DR / isolation.
                    if (probe.HpLost.Count > 0)
                    {
                        var deadOf = new int[2];
                        foreach (HeroCombatant c in all) if (!c.IsAlive) deadOf[c.TeamId]++;
                        foreach (KeyValuePair<HeroCombatant, float> kv in probe.HpLost)
                        {
                            HeroCombatant h = kv.Key;
                            if (!h.IsAlive) continue;
                            Lever atk = lever[1 - h.TeamId];
                            Lever own = lever[h.TeamId];
                            float extra = 0f;
                            if (atk.Kind == KT14) extra += atk.AllInDmg;
                            if (atk.Kind == KT16) extra += atk.LastStandPerDeath * Mathf.Min(4, deadOf[1 - h.TeamId]);
                            if (own.Kind == KT16) extra += own.LastStandTaken;
                            if (own.Kind == KT8F && h == commander[h.TeamId]) extra += own.LeaderTaken;
                            if (own.Kind == KT13 && own.KeepTakenCut > 0f && keepLeft[all.IndexOf(h)] > 0f) extra -= own.KeepTakenCut;
                            if (own.Move == MT5)
                            {
                                int near = 0;
                                foreach (HeroCombatant o in all)
                                {
                                    if (o == h || o.TeamId != h.TeamId || !o.IsAlive) continue;
                                    if (SimVec2.SqrDistance(o.Position, h.Position) <= T5Radius * T5Radius) near++;
                                }
                                if (near >= 1) extra -= own.T5Tiers[Mathf.Min(near, own.T5Tiers.Length) - 1];
                                else extra += own.T5IsolatedPenalty;
                            }
                            if (extra > 0f) h.CurrentHp = Mathf.Max(0f, h.CurrentHp - kv.Value * extra);
                            else if (extra < 0f) h.CurrentHp = Mathf.Min(h.Stats.MaxHp, h.CurrentHp - kv.Value * extra);
                        }
                    }

                    // T8 나: a non-leader hit on the leader's current target deals +FocusBonus. Ends when the leader falls.
                    foreach (var (a, tg, dmg) in probe.Hits)
                    {
                        if (a == null || tg == null || !tg.IsAlive) continue;
                        Lever lv = lever[a.TeamId];
                        if (lv.Kind != KT8F) continue;
                        HeroCombatant lead = commander[a.TeamId];
                        if (lead == null || !lead.IsAlive || a == lead) continue;
                        if (tg == lead.CurrentTarget) tg.CurrentHp = Mathf.Max(0f, tg.CurrentHp - dmg * lv.FocusBonus);
                    }

                    // T13: temporary retreat (overrides this tick's movement).
                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant c = all[i];
                        Lever lv = lever[c.TeamId];
                        if (lv.Kind != KT13 || !c.IsAlive) continue;
                        if (keepLeft[i] <= 0f && !keepUsed[i] && c.CurrentHp <= c.Stats.MaxHp * lv.KeepHpFrac)
                        {
                            keepLeft[i] = lv.KeepSec;
                            keepUsed[i] = true;
                        }
                        if (keepLeft[i] <= 0f) continue;
                        if (c.CurrentHp >= c.Stats.MaxHp * lv.KeepEndFrac) { keepLeft[i] = 0f; Injure(c, lv, baseCd[i]); continue; }
                        keepLeft[i] -= TickInterval;
                        if (keepLeft[i] <= 0f) Injure(c, lv, baseCd[i]);
                        c.CurrentHp = Mathf.Min(c.Stats.MaxHp, c.CurrentHp + c.Stats.MaxHp * lv.KeepRegenPerSec * TickInterval);
                        HeroCombatant nearE = null;
                        float best = float.MaxValue;
                        foreach (HeroCombatant e in all)
                        {
                            if (e.TeamId == c.TeamId || !e.IsAlive) continue;
                            float d = SimVec2.SqrDistance(e.Position, c.Position);
                            if (d < best) { best = d; nearE = e; }
                        }
                        if (nearE != null)
                        {
                            SimVec2 away = prevPos[i] - nearE.Position;
                            float len = Mathf.Sqrt(away.X * away.X + away.Y * away.Y);
                            if (len > 1e-3f) c.Position = prevPos[i] + away * (c.EffectiveMoveSpeed * lv.KeepSpeedMul * TickInterval / len);
                        }
                        c.AttackCooldownRemaining = Mathf.Max(c.AttackCooldownRemaining, TickInterval * 2f);
                        // 4th run: no skills while retreating either (3rd-run leak).
                        for (int s = 0; s < c.Skills.Length; s++)
                            if (c.Skills[s].Def != null)
                                c.Skills[s].CooldownRemaining = Mathf.Max(c.Skills[s].CooldownRemaining, TickInterval * 2f);
                    }

                    // 4th run: a retreating hero is dropped as a target — anyone aiming at it turns to its nearest other enemy.
                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant e = all[i];
                        if (!e.IsAlive || e.CurrentTarget == null) continue;
                        int ti = all.IndexOf(e.CurrentTarget);
                        if (ti < 0 || keepLeft[ti] <= 0f) continue;
                        HeroCombatant alt = null;
                        float best = float.MaxValue;
                        for (int j = 0; j < n; j++)
                        {
                            HeroCombatant o = all[j];
                            if (o.TeamId == e.TeamId || !o.IsAlive || keepLeft[j] > 0f) continue;
                            float d = SimVec2.SqrDistance(o.Position, e.Position);
                            if (d < best) { best = d; alt = o; }
                        }
                        if (alt != null) e.CurrentTarget = alt;
                    }

                    foreach (HeroCombatant c in all)
                    {
                        if (!c.IsAlive) continue;
                        c.Position = new SimVec2(Mathf.Clamp(c.Position.X, -ArenaHalfX, ArenaHalfX),
                            Mathf.Clamp(c.Position.Y, -ArenaHalfY, ArenaHalfY));
                    }
                } while (!ended);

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
    }
}
