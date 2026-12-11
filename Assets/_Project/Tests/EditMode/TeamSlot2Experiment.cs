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
    /// Team-tactics 2nd slot prototype, stage 1 (team-tactics.md §6.7, 2026-11-12) — NOT a regression test.
    /// 기동 slot = 없음 for both sides; only the 2nd-slot levers differ. Levers emulated BETWEEN ticks, deterministic:
    ///   T8  일점사 호령: commander = the deck LEADER (slot 0) picks its target; every other non-healer is forced onto it
    ///        (taunt fields reused as a "follow" order). Leader dies → allies cannot attack for ConfuseSec, then no order for the rest of the match.
    ///   T11 초반 폭발: first BurstSec of each round attack interval × BurstCd, speed × BurstMove; afterwards × TiredCd / × TiredMove.
    ///   T13 보존: a hero at ≤ KeepHpFrac max HP retreats from the nearest enemy and does not attack, up to KeepSec or until
    ///        healed above KeepEndFrac — once per hero per round.
    ///   T14 전력 투구: damage dealt × (1 + AllInDmg) every round; at the start of round 2/3, max HP and current HP lose AllInCost × max.
    ///   T16 결사 항전: damage dealt × (1 + LastStandPerDeath × dead allies (max 4)); damage taken × (1 + LastStandTaken) always.
    /// Extra damage is applied after the tick from the per-hero HP lost (all damage a team takes comes from the other team).
    /// Explicit — run by name only. Report: Logs/cli/team-slot2.md.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class TeamSlot2Experiment
    {
        private const int Seeds = 150;                 // × 2 sides = 300 matches per cell
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;
        private const float ArenaHalfX = 1100f, ArenaHalfY = 700f;
        private const float Noise = 6f;

        private const int KNone = 0, KT8 = 8, KT8F = 80, KT11 = 11, KT13 = 13, KT14 = 14, KT16 = 16;

        private sealed class Lever
        {
            public string Name;
            public int Kind;
            public float ConfuseSec = 2f;                                         // T8 (forced follow, 1st version)
            public float FocusBonus = 0.2f, FocusOffPenalty, LeaderTaken;         // T8F: shared-target bonus / off-target cost / leader damage taken
            public float BurstSec = 15f, BurstCd = 0.8f, BurstMove = 1.2f;        // T11
            public float TiredCd = 1.15f, TiredMove = 0.9f, TiredSec;           // TiredSec 0 = tired for the rest of the round
            public float KeepHpFrac = 0.4f, KeepEndFrac = 0.55f, KeepSec = 6f;    // T13
            public float AllInDmg = 0.2f, AllInCost;                              // T14 (AllInCost = next-round max HP cost, 1st run)
            public float AllInTaken, AllInUpfront;                                // T14 this-round costs: damage taken / HP paid at round start
            public float LastStandPerDeath = 0.12f, LastStandTaken = 0.08f;       // T16
        }

        // Stage 1 values — TODO provisional.
        private static readonly Lever[] Levers =
        {
            new Lever { Name = "없음(참고)", Kind = KNone },
            new Lever { Name = "T8 일점사", Kind = KT8 },
            new Lever { Name = "T11 초반 폭발", Kind = KT11 },
            new Lever { Name = "T13 보존", Kind = KT13 },
            new Lever { Name = "T14 전력 투구(받는 피해)", Kind = KT14, AllInTaken = 0.15f },      // 4: this round, damage taken +15 %
            new Lever { Name = "T16 결사 항전", Kind = KT16 },
            new Lever { Name = "T14 전력 투구(HP 선지불)", Kind = KT14, AllInUpfront = 0.1f },    // 6: each round start, pay 10 % max HP
            new Lever { Name = "T14 전력 투구(받는 피해 8%)", Kind = KT14, AllInTaken = 0.08f },   // 7: softer (user: 15 % lasts all round)
            // T8 rework (user 2026-11-12): bonus for hitting the leader's target instead of forced targeting.
            new Lever { Name = "T8 일점사 가(+20/−10)", Kind = KT8F, FocusBonus = 0.2f, FocusOffPenalty = 0.1f },  // 8
            new Lever { Name = "T8 일점사 가(+20/−5)", Kind = KT8F, FocusBonus = 0.2f, FocusOffPenalty = 0.05f },  // 9
            new Lever { Name = "T8 일점사 나(리더 피격 +20%)", Kind = KT8F, FocusBonus = 0.2f, LeaderTaken = 0.2f }, // 10
            // 3rd run (user 2026-11-12): T14 strength, T11 tiredness shapes.
            new Lever { Name = "T14 전력 투구(+15/선지불10)", Kind = KT14, AllInDmg = 0.15f, AllInUpfront = 0.1f },  // 11
            new Lever { Name = "T14 전력 투구(+20/선지불15)", Kind = KT14, AllInDmg = 0.2f, AllInUpfront = 0.15f },  // 12
            new Lever { Name = "T11 폭발(탈진 완화)", Kind = KT11, TiredCd = 1.05f, TiredMove = 0.95f },             // 13
            new Lever { Name = "T11 폭발 20초", Kind = KT11, BurstSec = 20f },                                        // 14
            new Lever { Name = "T11 폭발(15초 탈진 후 정상)", Kind = KT11, TiredSec = 15f },                          // 15
        };

        // Judged sets (user 2026-11-12: the all-in cost moves into the SAME round — two ways to pay it).
        private static readonly int[][] Sets =
        {
            // 3rd run: T8 = 나 fixed; T11 (탈진 완화 / 20초 / 15초 탈진 후 정상) × T14 (+15/선지불10, +20/선지불15).
            new[] { 10, 13, 3, 11, 5 },
            new[] { 10, 14, 3, 11, 5 },
            new[] { 10, 15, 3, 11, 5 },
            new[] { 10, 13, 3, 12, 5 },
            new[] { 10, 14, 3, 12, 5 },
            new[] { 10, 15, 3, 12, 5 },
        };

        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };
        private static readonly int[] Ranged = { 6, 2, 3, 2, 5 };
        private static readonly int[] AllArcher = { 2, 2, 2, 2, 2 };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };

        private sealed class Probe : ISimObserver, ISkillObserver
        {
            public readonly Dictionary<HeroCombatant, float> HpLost = new Dictionary<HeroCombatant, float>();
            public void OnAttackStarted(HeroCombatant a, HeroCombatant t, float f) { }
            public readonly List<(HeroCombatant a, HeroCombatant t, float dmg)> Hits = new List<(HeroCombatant, HeroCombatant, float)>();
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

        [Test, Timeout(14400000)]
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
            var full = new float[matchups.Length][,];
            for (int m = 0; m < matchups.Length; m++)
            {
                full[m] = new float[L, L];
                for (int i = 0; i < L; i++)
                    for (int j = 0; j < L; j++)
                        full[m][i, j] = float.NaN;
                // Only cells inside one judged set (plus the "없음" reference) are played.
                foreach (int[] set in Sets)
                {
                    var g = new List<int> { 0 };
                    g.AddRange(set);
                    foreach (int i in g)
                        foreach (int j in g)
                            if (float.IsNaN(full[m][i, j]))
                                full[m][i, j] = Cell(data, skills, tuning, hold, matchups[m].a, matchups[m].b, i, j);
                }
            }

            var usedSet = new SortedSet<int> { 0 };
            foreach (int[] set in Sets) foreach (int i in set) usedSet.Add(i);
            var all = new int[usedSet.Count];
            usedSet.CopyTo(all);

            var sb = new StringBuilder();
            sb.AppendLine("# 팀 전술 두 번째 칸 시제품 — 1단계 (기동 칸 = 없음)");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {Seeds}개 × 양쪽 진영 = 칸당 {Seeds * 2}판. 3라운드, 이월, 전멸 종료. 기준선 그대로, 레버만 틱 사이에 흉내.");
            sb.AppendLine("- T8 일점사: 지휘관 = 덱의 리더(슬롯 0)의 표적을 비힐러 전원이 따름, 리더 사망 시 2초 공격 정지 후 남은 경기 동안 호령 없음. T11 초반 폭발: 매 라운드 첫 15초 공격 간격 ×0.8·이속 ×1.2, 이후 ×1.15·×0.9. T13 보존: HP 40% 이하면 가장 가까운 적에게서 물러나며 공격 안 함, 최대 6초 또는 HP 55% 회복까지, 라운드당 영웅별 1회. T14 전력 투구(대가를 같은 라운드로): 주는 피해 +20%, 대가는 (받는 피해) 이번 라운드 받는 피해 +15% 또는 (HP 선지불) 매 라운드 시작 때 최대 HP의 10%를 현재 HP에서 지불. T8 일점사 개편(가·나): 강제 표적 없음 — 리더가 아닌 영웅이 리더의 현재 표적을 때리면 피해 +20%; 가 = 다른 적을 때리면 피해 −10% 또는 −5%, 나 = 리더가 받는 피해 +20%. 리더가 쓰러지면 효과 끝. T16 결사 항전: 쓰러진 아군 1명당 주는 피해 +12%(최대 4명), 받는 피해 +8%.");
            sb.AppendLine("- 3차 변형: T14 (+15/선지불10) = 주는 피해 +15%·선지불 10%, (+20/선지불15) = +20%·15%. T11 (탈진 완화) = 15초 후 공격 간격 ×1.05·이속 ×0.95, (20초) = 폭발 20초 후 기존 탈진, (15초 탈진 후 정상) = 15~30초 기존 탈진, 30초부터 보정 없음.");
            sb.AppendLine("- 판정(12차 기준 + 반복 제거): A1 = 내 조합 기준(모든 상대 조합 × 상대 작전), 미러 A3 = 반복 제거 후 남은 선택지끼리. 없음은 참고값.");
            sb.AppendLine($"- 표 = A팀 승률(행 = 나, 열 = 상대). 잡음 ±{Noise:0}%p.");
            sb.AppendLine();

            sb.AppendLine("# 대전별 행렬");
            sb.AppendLine();
            for (int m = 0; m < matchups.Length; m++)
            {
                sb.AppendLine($"## {matchups[m].name}");
                sb.AppendLine();
                AppendMatrix(sb, full[m], all, all, false);
                sb.AppendLine();
            }

            foreach (int[] judged in Sets)
            {
            var setNames = new List<string>();
            foreach (int i in judged) setNames.Add(Levers[i].Name);
            sb.AppendLine($"# 묶음: {string.Join(" + ", setNames)}");
            sb.AppendLine();
            for (int m = 0; m < matchups.Length; m++)
            {
                if (ReferenceEquals(matchups[m].a, matchups[m].b))
                {
                    sb.AppendLine($"**{matchups[m].name}**");
                    int[] rational = IteratedRational(full[m], judged);
                    var rn = new List<string>();
                    foreach (int r in rational) rn.Add(Levers[r].Name);
                    var parts = new List<string>();
                    foreach (int c in rational)
                    {
                        float max = float.MinValue, min = float.MaxValue;
                        foreach (int r in rational) { max = Mathf.Max(max, full[m][r, c]); min = Mathf.Min(min, full[m][r, c]); }
                        parts.Add($"vs {Levers[c].Name}: {max - min:0}%p");
                    }
                    sb.AppendLine();
                    sb.AppendLine($"- 반복 제거 후 남는 선택지: {string.Join(" / ", rn)}");
                    sb.AppendLine($"- 미러 A3(남은 선택지끼리): {string.Join("; ", parts)}");
                    sb.AppendLine($"- 상성 고리(행이 열을 {50 + Noise:0}% 이상으로 이김): {Beats(full[m], judged)}");
                    sb.AppendLine();
                }
            }

            sb.AppendLine("**내 조합 기준 판정 (A1·A2)**");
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
                sb.AppendLine($"**내 조합 = {compName}**");
                sb.AppendLine();
                var head = new StringBuilder("| 나 \\ 상대 |");
                var sep = new StringBuilder("|---|");
                foreach (string lbl in colLabels) { head.Append($" {lbl} |"); sep.Append("---|"); }
                sb.AppendLine(head.ToString());
                sb.AppendLine(sep.ToString());
                for (int r = 0; r < judged.Length; r++)
                {
                    var line = new StringBuilder($"| {Levers[judged[r]].Name} |");
                    foreach (float[] v in cols) line.Append($" {v[r]:0}% |");
                    sb.AppendLine(line.ToString());
                }
                var dom = new List<string>();
                var bestAt = new List<string>();
                for (int r = 0; r < judged.Length; r++)
                {
                    for (int o = 0; o < judged.Length; o++)
                    {
                        if (o == r) continue;
                        bool lower = true;
                        foreach (float[] v in cols) if (!(v[r] < v[o] - Noise)) { lower = false; break; }
                        if (lower) { dom.Add($"{Levers[judged[r]].Name} < {Levers[judged[o]].Name}"); break; }
                    }
                    var where = new List<string>();
                    for (int c = 0; c < cols.Count; c++)
                    {
                        float max = float.MinValue;
                        foreach (float x in cols[c]) max = Mathf.Max(max, x);
                        if (cols[c][r] >= max - 0.0001f) { a2[judged[r]] = true; where.Add(colLabels[c]); }
                    }
                    bestAt.Add($"{Levers[judged[r]].Name}: {(where.Count == 0 ? "없음" : string.Join(", ", where))}");
                }
                sb.AppendLine();
                sb.AppendLine($"- A1 열등(조합 기준): {(dom.Count == 0 ? "없음 ✅" : string.Join(", ", dom) + " ❌")}");
                sb.AppendLine($"- 최선인 곳: {string.Join(" / ", bestAt)}");
                sb.AppendLine();
            }
            var neverBest = new List<string>();
            foreach (int i in judged) if (!a2[i]) neverBest.Add(Levers[i].Name);
            sb.AppendLine($"- A2: {(neverBest.Count == 0 ? "모든 선택지가 어딘가에서 최선 ✅" : "최선인 곳이 없음 — " + string.Join(", ", neverBest) + " ❌")}");
            sb.AppendLine();
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "team-slot2.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] team-slot2 report written: {path}");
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

        private static void AppendMatrix(StringBuilder sb, float[,] M, int[] rowIdx, int[] colIdx, bool unused)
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

        private static bool IsHealer(HeroCombatant c) => c.ClassId == "Healer";

        private static void SetStats(HeroCombatant c, float maxHp, float move, float cd)
        {
            CombatStats s = c.Stats;
            c.Stats = new CombatStats(maxHp, s.Attack, s.Defense, move, s.AttackRange,
                s.EvadeChance, s.CritChance, s.CritMultiplier, cd, s.ProjectileSpeed);
        }

        private static RoundResult Play(List<HeroCombatant> all, int seed, Lever[] lever, CombatTuning tuning, float hold)
        {
            int n = all.Count;
            var baseMove = new float[n];
            var baseCd = new float[n];
            for (int i = 0; i < n; i++) { baseMove[i] = all[i].Stats.MoveSpeed; baseCd[i] = all[i].Stats.AttackCooldown; }

            var probe = new Probe();
            var prevPos = new SimVec2[n];
            var keepLeft = new float[n];       // T13: seconds of retreat left (> 0 = retreating)
            var keepUsed = new bool[n];        // T13: once per hero per round
            var commander = new HeroCombatant[2];
            var confuseLeft = new float[2];
            var forced = new HeroCombatant[n];  // T8: the target our follow order last pointed at
            RoundResult r = default;
            for (int round = 1; round <= 3; round++)
            {
                // Round-start levers.
                for (int i = 0; i < n; i++)
                {
                    HeroCombatant c = all[i];
                    Lever lv = lever[c.TeamId];
                    keepLeft[i] = 0f;
                    keepUsed[i] = false;
                    if (lv.Kind == KT11) SetStats(c, c.Stats.MaxHp, baseMove[i] * lv.BurstMove, baseCd[i] * lv.BurstCd);
                    if (lv.Kind == KT14 && lv.AllInUpfront > 0f && c.IsAlive)
                        c.CurrentHp = Mathf.Max(1f, c.CurrentHp - c.Stats.MaxHp * lv.AllInUpfront);
                    if (lv.Kind == KT14 && lv.AllInCost > 0f && round > 1 && c.IsAlive)
                    {
                        float oldMax = c.Stats.MaxHp;
                        SetStats(c, oldMax * (1f - lv.AllInCost), c.Stats.MoveSpeed, c.Stats.AttackCooldown);
                        c.CurrentHp = Mathf.Max(1f, Mathf.Min(c.Stats.MaxHp, c.CurrentHp - oldMax * lv.AllInCost));
                    }
                }
                confuseLeft[0] = confuseLeft[1] = 0f;
                for (int team = 0; team <= 1; team++)
                {
                    commander[team] = null;
                    foreach (HeroCombatant c in all)
                        if (c.TeamId == team) { if (c.IsAlive) commander[team] = c; break; } // leader = the team's slot 0
                }

                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                    probe, hold, hold, tuning);
                bool ended;
                int tick = 0;
                var phase = new int[2];   // T11 per team: 0 burst, 1 tired, 2 normal
                do
                {
                    for (int i = 0; i < n; i++) prevPos[i] = all[i].Position;
                    probe.HpLost.Clear();
                    probe.Hits.Clear();

                    // T8 before the tick: commander target → followers forced onto it (taunt fields as "follow").
                    for (int team = 0; team <= 1; team++)
                    {
                        if (lever[team].Kind != KT8) continue;
                        // Commander = the deck's LEADER (slot 0, user-designated). No successor: once the leader falls,
                        // the team is confused for ConfuseSec and then fights without the order for the rest of the match.
                        if (commander[team] != null && !commander[team].IsAlive)
                        {
                            commander[team] = null;
                            confuseLeft[team] = lever[team].ConfuseSec;
                        }
                        HeroCombatant cmd = commander[team];
                        HeroCombatant tgt = cmd != null ? cmd.CurrentTarget : null;
                        for (int i = 0; i < n; i++)
                        {
                            HeroCombatant c = all[i];
                            if (c.TeamId != team || !c.IsAlive || IsHealer(c) || c == cmd) continue;
                            if (confuseLeft[team] > 0f)
                                c.AttackCooldownRemaining = Mathf.Max(c.AttackCooldownRemaining, confuseLeft[team]);
                            // A real enemy taunt wins; our own "follow" order may be re-pointed every tick.
                            bool realTaunt = c.IsTaunted && c.TauntedBy != forced[i];
                            if (tgt != null && tgt.IsAlive && tgt.TeamId != team && !realTaunt)
                            {
                                c.TauntedBy = tgt;
                                c.TauntTicks = 2;
                                forced[i] = tgt;
                            }
                        }
                        if (confuseLeft[team] > 0f) confuseLeft[team] = Mathf.Max(0f, confuseLeft[team] - TickInterval);
                    }

                    ended = sim.Tick();
                    tick++;
                    float t = tick * TickInterval;

                    // T11: burst → tired (TiredSec, 0 = rest of round) → normal, per team.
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

                    // Extra damage (T14 dealt, T16 dealt + taken).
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
                            if (own.Kind == KT14) extra += own.AllInTaken;
                            if (own.Kind == KT8F && h == commander[h.TeamId]) extra += own.LeaderTaken;
                            if (extra > 0f) h.CurrentHp = Mathf.Max(0f, h.CurrentHp - kv.Value * extra);
                        }
                    }

                    // T8F (user 2026-11-12): no forced targeting — a non-leader hit on the LEADER's current target deals
                    // +FocusBonus; a hit on any other enemy deals −FocusOffPenalty (healed back). Ends when the leader falls.
                    foreach (var (a, tg, dmg) in probe.Hits)
                    {
                        if (a == null || tg == null || !tg.IsAlive) continue;
                        Lever lv = lever[a.TeamId];
                        if (lv.Kind != KT8F) continue;
                        HeroCombatant lead = commander[a.TeamId];
                        if (lead == null || !lead.IsAlive || a == lead) continue;
                        if (tg == lead.CurrentTarget)
                            tg.CurrentHp = Mathf.Max(0f, tg.CurrentHp - dmg * lv.FocusBonus);
                        else if (lv.FocusOffPenalty > 0f)
                            tg.CurrentHp = Mathf.Min(tg.Stats.MaxHp, tg.CurrentHp + dmg * lv.FocusOffPenalty);
                    }

                    // T13: temporary retreat.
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
                        if (c.CurrentHp >= c.Stats.MaxHp * lv.KeepEndFrac) { keepLeft[i] = 0f; continue; }
                        keepLeft[i] -= TickInterval;
                        HeroCombatant near = null;
                        float best = float.MaxValue;
                        foreach (HeroCombatant e in all)
                        {
                            if (e.TeamId == c.TeamId || !e.IsAlive) continue;
                            float d = SimVec2.SqrDistance(e.Position, c.Position);
                            if (d < best) { best = d; near = e; }
                        }
                        if (near != null)
                        {
                            SimVec2 away = prevPos[i] - near.Position;
                            float len = Mathf.Sqrt(away.X * away.X + away.Y * away.Y);
                            if (len > 1e-3f) c.Position = prevPos[i] + away * (c.EffectiveMoveSpeed * TickInterval / len);
                        }
                        c.AttackCooldownRemaining = Mathf.Max(c.AttackCooldownRemaining, TickInterval * 2f);
                    }

                    foreach (HeroCombatant c in all)
                    {
                        if (!c.IsAlive) continue;
                        c.Position = new SimVec2(Mathf.Clamp(c.Position.X, -ArenaHalfX, ArenaHalfX),
                            Mathf.Clamp(c.Position.Y, -ArenaHalfY, ArenaHalfY));
                    }
                } while (!ended);

                // T11 stats return to base before the next round's burst (set again at round start).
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
