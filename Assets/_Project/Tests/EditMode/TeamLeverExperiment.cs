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
    /// Team-tactics lever prototype (team-tactics.md Q7 = 안 B, 기동 칸 T1·T2·T5) — NOT a regression test.
    /// The levers are emulated BETWEEN ticks on the native sim (combat-baseline rules + CSV values), deterministic:
    ///   T1 강행군: everyone moves at the team's fastest start speed; skill cooldowns × (new speed / own speed).
    ///   T2 유격: ranged (non Warrior/Rogue) move lock 0.6 → 0.3 s, no backpedal slow-down; ranged attack interval × mul.
    ///   T5 방진: −p damage taken per ally within 300 (max 3, healed back after the tick — a killing blow is not
    ///            undone); nobody may stray more than the leash from the team centroid.
    /// 1st pass (2026-11-11): T2 ×1.25 / T5 8 % + leash 250 → T5 dominant, T2 inferior (Logs/cli/team-levers.md history
    /// is in team-tactics.md). 2nd pass: two strengths each, judged as 4 lever SETS (none, T1, T2x, T5y).
    /// Explicit — run by name only. Report: Logs/cli/team-levers.md.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class TeamLeverExperiment
    {
        private const int Seeds = 150;                 // × 2 sides = 300 matches per cell
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;
        private const float ArenaHalfX = 1100f, ArenaHalfY = 700f;

        // Lever values — TODO provisional.
        private const float T2Lock = 0.3f;
        private const float T5Radius = 300f, T5Leash = 300f;
        private const int T5MaxAlliesDefault = 3;
        private const float Noise = 6f;                // %p — differences inside this are treated as equal (A1 / best)

        private const int KNone = 0, KT1 = 1, KT2 = 2, KT5 = 3;

        private sealed class Lever
        {
            public string Name;
            public int Kind;
            public float T1Blend = 1f;   // T1 target speed = own team avg + (fastest − avg) × blend; never slows anyone
            public float T2Mul = 1f;     // ranged attack interval multiplier (T2)
            public float T2LockSec = T2Lock;   // ranged move lock after an action (T2)
            public float T2Backpedal = 1f;     // ranged backpedal speed multiplier (T2; baseline 0.6)
            public float T5PerAlly;      // damage reduction per nearby ally (T5)
            public float T5SpeedMul = 1f;      // move speed multiplier (T5 cost)
            public float T1SpeedMul = 1f;      // T1 target speed multiplier (strength k > 1 pushes past the fastest)
            public float[] T5Tiers;            // DR by allies within radius: [0] = 1 ally (group of 2), [1] = 2+ allies (cap). Overrides T5PerAlly.
            public int T5MaxAllies = T5MaxAlliesDefault; // allies counted toward DR at most (T5) — caps the DR
            public int T5MinAllies = 1;        // DR only when at least this many allies are within the radius (T5)
            public float T5IsolatedPenalty;    // extra damage taken (fraction) by a hero below T5MinAllies (T5)
            public bool T5Leash = true;        // keep everyone within the leash of the team centroid (T5)
        }

        // 6th pass (2026-11-12): per-lever strength (march / skirmish at k1.5, phalanx k1 — phalanx alone made the
        // dominated rows in the 5th pass) + a stricter phalanx (user idea): DR only for a hero with ≥ 2 allies close
        // by, a hero left alone takes MORE damage, and no leash — so clustering is a risk the AI can fail, not a given.
        //   k-scaling as in the 5th pass: T1 target = fastest × (1 + 0.2(k−1)); T2 lock 0.6 − 0.2k, backpedal
        //   min(1, 0.6 + 0.3k), interval × (1 + 0.1k). Q10: "없음" is a baseline reference only, never judged.
        private static Lever T1(float k) =>
            new Lever { Name = $"T1 강행군 k{k:0.#}", Kind = KT1, T1Blend = 1f, T1SpeedMul = 1f + 0.2f * (k - 1f) };

        private static Lever T2(float k) =>
            new Lever { Name = $"T2 유격 k{k:0.#}", Kind = KT2, T2LockSec = 0.6f - 0.2f * k,
                T2Backpedal = Mathf.Min(1f, 0.6f + 0.3f * k), T2Mul = 1f + 0.1f * k };

        private static readonly Lever[] Levers =
        {
            new Lever { Name = "없음(참고)", Kind = KNone },                                              // 0
            T1(1f), T2(1f),                                                                                 // 1, 2
            T1(1.5f), T2(1.5f),                                                                             // 3, 4
            new Lever { Name = "T5 방진 k1", Kind = KT5, T5PerAlly = 0.05f, T5SpeedMul = 0.85f },           // 5
            new Lever { Name = "T5 방진 조건형", Kind = KT5, T5PerAlly = 0.07f, T5SpeedMul = 0.85f,         // 6
                T5MinAllies = 2, T5IsolatedPenalty = 0.15f, T5Leash = false },
            // 7th pass (2026-11-12, Q11 (b)): soften the isolation penalty so a lone flanker (rogue) is not punished hard.
            new Lever { Name = "T5 방진 조건형 벌칙7%", Kind = KT5, T5PerAlly = 0.07f, T5SpeedMul = 0.85f,  // 7
                T5MinAllies = 2, T5IsolatedPenalty = 0.07f, T5Leash = false },
            new Lever { Name = "T5 방진 조건형 벌칙0", Kind = KT5, T5PerAlly = 0.07f, T5SpeedMul = 0.85f,   // 8
                T5MinAllies = 2, T5IsolatedPenalty = 0f, T5Leash = false },
            // 8th pass (2026-11-12, Q11 (c)): penalty 7% + weaker DR per ally, or a capped DR (user idea: cap the max).
            new Lever { Name = "방진 벌칙7% 6%×3", Kind = KT5, T5PerAlly = 0.06f, T5SpeedMul = 0.85f,      // 9  (max 18%)
                T5MinAllies = 2, T5IsolatedPenalty = 0.07f, T5Leash = false },
            new Lever { Name = "방진 벌칙7% 5%×3", Kind = KT5, T5PerAlly = 0.05f, T5SpeedMul = 0.85f,      // 10 (max 15%)
                T5MinAllies = 2, T5IsolatedPenalty = 0.07f, T5Leash = false },
            new Lever { Name = "방진 벌칙7% 7%×2", Kind = KT5, T5PerAlly = 0.07f, T5SpeedMul = 0.85f,      // 11 (cap 14%)
                T5MinAllies = 2, T5MaxAllies = 2, T5IsolatedPenalty = 0.07f, T5Leash = false },
            new Lever { Name = "방진 벌칙7% 6%×2", Kind = KT5, T5PerAlly = 0.06f, T5SpeedMul = 0.85f,      // 12 (cap 12%)
                T5MinAllies = 2, T5MaxAllies = 2, T5IsolatedPenalty = 0.07f, T5Leash = false },
            // 9th pass (2026-11-12, user idea): tiered DR by group size, flat max — 2 together 8%, 3+ together 15% (cap).
            new Lever { Name = "방진 단계 8/15", Kind = KT5, T5Tiers = new[] { 0.08f, 0.15f }, T5SpeedMul = 0.85f, // 13
                T5IsolatedPenalty = 0.07f, T5Leash = false },
            new Lever { Name = "방진 단계 12/22", Kind = KT5, T5Tiers = new[] { 0.12f, 0.22f }, T5SpeedMul = 0.85f, // 14 (×1.5)
                T5IsolatedPenalty = 0.07f, T5Leash = false },
            T1(2f), T2(2f),                                                                                 // 15, 16
            // 10th pass (2026-11-12): raise the start condition — the 2-person tier made the phalanx always-on in pass 9.
            new Lever { Name = "방진 단계 0/14", Kind = KT5, T5Tiers = new[] { 0f, 0.14f }, T5SpeedMul = 0.85f,     // 17
                T5IsolatedPenalty = 0.07f, T5Leash = false },
            new Lever { Name = "방진 단계 4/12", Kind = KT5, T5Tiers = new[] { 0.04f, 0.12f }, T5SpeedMul = 0.85f,  // 18
                T5IsolatedPenalty = 0.07f, T5Leash = false },
            // 11th pass (2026-11-12, A3 (나) — keep the mirror A3 target): per-lever strengths around the k1 + 4/12 pass.
            new Lever { Name = "방진 단계 6/18", Kind = KT5, T5Tiers = new[] { 0.06f, 0.18f }, T5SpeedMul = 0.85f,  // 19 (4/12 ×1.5)
                T5IsolatedPenalty = 0.07f, T5Leash = false },
        };

        // Lever sets judged as a 3×3 game.
        private static readonly int[][] Sets =
        {
            // 12th pass: re-judge the 10th/11th candidates with the comp-level criterion (Q12).
            new[] { 1, 2, 18 },    // 강행군·유격 k1   + 방진 4/12 (10차 통과)
            new[] { 1, 2, 17 },    // 강행군·유격 k1   + 방진 0/14
            new[] { 3, 4, 18 },    // 강행군·유격 k1.5 + 방진 4/12
            new[] { 3, 4, 17 },    // 강행군·유격 k1.5 + 방진 0/14
            new[] { 3, 2, 18 },    // 강행군 k1.5 + 유격 k1 + 방진 4/12
            new[] { 3, 16, 18 },   // 강행군 k1.5 + 유격 k2 + 방진 4/12
            new[] { 1, 16, 18 },   // 강행군 k1   + 유격 k2 + 방진 4/12
            new[] { 3, 16, 19 },   // 강행군 k1.5 + 유격 k2 + 방진 6/18
        };

        // Q9 (2026-11-11, 허용): a lever that does nothing for a composition is not judged for that side.
        // T2 acts on ranged heroes only → excluded for a side with ≤ 1 ranged hero.
        private static bool Relevant(int leverIdx, int[] comp, IGameDataProvider data)
        {
            if (Levers[leverIdx].Kind != KT2) return true;
            int ranged = 0;
            foreach (int id in comp)
            {
                CharacterData ch = data.GetById<CharacterData>(id);
                if (ch != null && ch.ClassId != "Warrior" && ch.ClassId != "Rogue") ranged++;
            }
            return ranged >= 2;
        }

        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };
        private static readonly int[] Ranged = { 6, 2, 3, 2, 5 };
        private static readonly int[] AllArcher = { 2, 2, 2, 2, 2 };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };

        private sealed class Probe : ISimObserver, ISkillObserver
        {
            public readonly Dictionary<HeroCombatant, float> HpLost = new Dictionary<HeroCombatant, float>();
            public void OnAttackStarted(HeroCombatant a, HeroCombatant t, float f) { }
            public void OnAttackResolved(HeroCombatant a, HeroCombatant t, in AttackResult r) { }
            public void OnHeroDied(HeroCombatant h) { }
            public void OnSkillCast(HeroCombatant c, SkillSlotKind k, SkillDef s, HeroCombatant p, float f) { }
            public void OnSkillDetonated(HeroCombatant c, SkillDef s, SimVec2 center) { }
            public void OnSkillHit(HeroCombatant c, HeroCombatant t, SkillDef s, in AttackResult r) { }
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
                // Only cells inside one strength group (plus the "없음" reference row/column) are played.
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

            var sb = new StringBuilder();
            sb.AppendLine("# 팀 전술 기동 칸 시제품 — 12차 (판정 변경: 내 조합 기준 A1, 합리적 선택지끼리 미러 A3)");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {Seeds}개 × 양쪽 진영 = 칸당 {Seeds * 2}판. 3라운드, 이월, 전멸 종료. 현재 기준선(combat-baseline) 그대로, 레버만 틱 사이에 흉내.");
            sb.AppendLine("- 강행군 k: 목표 이속 = 최고 이속 × (1 + 0.2(k−1)), 그만큼 스킬 쿨 증가. 유격 k: 원거리 정지 0.6 − 0.2k초, 뒷걸음질 min(1, 0.6 + 0.3k), 원거리 공격 간격 × (1 + 0.1k). 방진 k1: 반경 300 안 아군 1명당 피해 −5% (최대 3명), 이속 ×0.85, 중심 300 이내 묶음. **방진 조건형**: 반경 300 안 아군이 2명 이상일 때만 1명당 −7% (최대 3명), 2명 미만이면 받는 피해 +15%, 이속 ×0.85, 묶음 없음. Q9: 원거리 1명 이하 조합은 유격 판정 제외. Q10: 없음은 참고값.");
            sb.AppendLine($"- 표 = A팀 승률(행 = 나, 열 = 상대). 잡음 ±{Noise:0}%p.");
            sb.AppendLine();

            sb.AppendLine("# 묶음별 행렬 (없음 = 참고)");
            sb.AppendLine();
            foreach (int[] set in Sets)
            {
                var g = new List<int> { 0 };
                g.AddRange(set);
                int[] idx = g.ToArray();
                for (int m = 0; m < matchups.Length; m++)
                {
                    sb.AppendLine($"## {matchups[m].name} — 묶음 {System.Array.IndexOf(Sets, set) + 1}");
                    sb.AppendLine();
                    AppendMatrix(sb, Sub(full[m], idx, idx, false), idx);
                    sb.AppendLine();
                }
            }

            // 12th pass (2026-11-12, Q12): judging per MY composition across every opponent composition × lever.
            // Picking a lever that is wrong for the opponent's comp is the player's misread (fixable between rounds),
            // not a broken lever. A1 = a lever never worth picking for my comp against anything. Mirror A3 is measured
            // only among the levers that are rational in that mirror (not dominated inside the matchup).
            var comps = new (string name, int[] comp)[] { ("원거리 혼성", Ranged), ("근접 중심", Melee), ("궁수만 5", AllArcher) };
            var overview = new StringBuilder();
            overview.AppendLine("| 묶음 | A1 열등(조합 기준) | A2 모두 최선? | 미러 A3 (합리적 선택지끼리) | 대전 안 실수 선택(참고) | A5 최선−평균 범위 |");
            overview.AppendLine("|---|---|---|---|---|---|");
            var detail = new StringBuilder();
            foreach (int[] set in Sets)
            {
                var names = new List<string>();
                foreach (int idx in set) names.Add(Levers[idx].Name);
                string setName = string.Join(" + ", names);
                detail.AppendLine($"# 묶음: {setName}");
                detail.AppendLine();

                // --- comp-level A1 / A2 ---
                var a2 = new bool[L];
                var compDominated = new List<string>();
                foreach (var (compName, comp) in comps)
                {
                    int[] rows = Filter(set, comp, data);
                    var colLabels = new List<string>();
                    var cols = new List<float[]>();
                    for (int m = 0; m < matchups.Length; m++)
                    {
                        bool mirror = ReferenceEquals(matchups[m].a, matchups[m].b);
                        if (ReferenceEquals(matchups[m].a, comp))
                        {
                            foreach (int c in Filter(set, matchups[m].b, data))
                            {
                                var v = new float[rows.Length];
                                for (int r = 0; r < rows.Length; r++) v[r] = full[m][rows[r], c];
                                cols.Add(v);
                                colLabels.Add($"{OppName(matchups[m].b)}·{Levers[c].Name}");
                            }
                        }
                        else if (!mirror && ReferenceEquals(matchups[m].b, comp))
                        {
                            foreach (int c in Filter(set, matchups[m].a, data))
                            {
                                var v = new float[rows.Length];
                                for (int r = 0; r < rows.Length; r++) v[r] = 100f - full[m][c, rows[r]];
                                cols.Add(v);
                                colLabels.Add($"{OppName(matchups[m].a)}·{Levers[c].Name}");
                            }
                        }
                    }

                    detail.AppendLine($"**내 조합 = {compName}** (열 = 상대 조합·상대 작전)");
                    detail.AppendLine();
                    var head = new StringBuilder("| 나 \\ 상대 |");
                    var sep = new StringBuilder("|---|");
                    foreach (string lbl in colLabels) { head.Append($" {lbl} |"); sep.Append("---|"); }
                    detail.AppendLine(head.ToString());
                    detail.AppendLine(sep.ToString());
                    for (int r = 0; r < rows.Length; r++)
                    {
                        var line = new StringBuilder($"| {Levers[rows[r]].Name} |");
                        foreach (float[] v in cols) line.Append($" {v[r]:0}% |");
                        detail.AppendLine(line.ToString());
                    }

                    var dom = new List<string>();
                    var bestAt = new List<string>();
                    for (int r = 0; r < rows.Length; r++)
                    {
                        for (int o = 0; o < rows.Length; o++)
                        {
                            if (o == r) continue;
                            bool lower = true;
                            foreach (float[] v in cols) if (!(v[r] < v[o] - Noise)) { lower = false; break; }
                            if (lower) { dom.Add($"{Levers[rows[r]].Name} < {Levers[rows[o]].Name}"); break; }
                        }
                        var where = new List<string>();
                        for (int c = 0; c < cols.Count; c++)
                        {
                            float max = float.MinValue;
                            foreach (float x in cols[c]) max = Mathf.Max(max, x);
                            if (cols[c][r] >= max - 0.0001f) { a2[rows[r]] = true; where.Add(colLabels[c]); }
                        }
                        bestAt.Add($"{Levers[rows[r]].Name}: {(where.Count == 0 ? "없음" : string.Join(", ", where))}");
                    }
                    foreach (string d in dom) compDominated.Add($"[{compName}] {d}");
                    detail.AppendLine();
                    detail.AppendLine($"- A1 열등(조합 기준): {(dom.Count == 0 ? "없음 ✅" : string.Join(", ", dom) + " ❌")}");
                    detail.AppendLine($"- 최선인 곳: {string.Join(" / ", bestAt)}");
                    detail.AppendLine();
                }

                // --- per-matchup detail (reference) + mirror A3 among rational levers ---
                int blunders = 0;
                float a3Min = float.MaxValue, a3Max = float.MinValue, a5Min = float.MaxValue, a5Max = float.MinValue;
                var dummyA2 = new bool[L];
                float d1 = 0f, d2 = 0f;
                var mirrorA3 = new List<string>();
                for (int m = 0; m < matchups.Length; m++)
                {
                    bool mirror = ReferenceEquals(matchups[m].a, matchups[m].b);
                    int[] aIdx = Filter(set, matchups[m].a, data);
                    int[] bIdx = Filter(set, matchups[m].b, data);
                    float baseA = full[m][0, 0];
                    float[,] M = Sub(full[m], aIdx, bIdx, false);
                    blunders += Judge(detail, matchups[m].name + (mirror ? "" : " — A 시점"), M, aIdx, bIdx, dummyA2, false,
                        baseA, ref d1, ref d2, ref a5Min, ref a5Max);
                    if (!mirror)
                    {
                        float[,] MB = Sub(full[m], bIdx, aIdx, true);
                        blunders += Judge(detail, matchups[m].name + " — B 시점", MB, bIdx, aIdx, dummyA2, false,
                            100f - baseA, ref d1, ref d2, ref a5Min, ref a5Max);
                        continue;
                    }
                    if (baseA < 45f || baseA > 55f) continue;
                    int[] rational = Rational(full[m], aIdx);
                    var parts = new List<string>();
                    foreach (int c in rational)
                    {
                        float max = float.MinValue, min = float.MaxValue;
                        foreach (int r in rational) { max = Mathf.Max(max, full[m][r, c]); min = Mathf.Min(min, full[m][r, c]); }
                        a3Min = Mathf.Min(a3Min, max - min);
                        a3Max = Mathf.Max(a3Max, max - min);
                        parts.Add($"vs {Levers[c].Name}: {max - min:0}%p");
                    }
                    var rn = new List<string>();
                    foreach (int r in rational) rn.Add(Levers[r].Name);
                    mirrorA3.Add($"{matchups[m].name} — 합리적: {string.Join("/", rn)} → {string.Join("; ", parts)}");
                }
                detail.AppendLine("**미러 A3 (합리적 선택지끼리)**");
                detail.AppendLine();
                foreach (string s in mirrorA3) detail.AppendLine($"- {s}");
                detail.AppendLine();

                bool allBest = true;
                foreach (int idx in set) allBest &= a2[idx];
                string a1Text = compDominated.Count == 0 ? "0 ✅" : $"{compDominated.Count} ({string.Join(", ", compDominated)})";
                string a3Text = a3Min == float.MaxValue ? "—" : $"{a3Min:0}~{a3Max:0}%p";
                overview.AppendLine($"| {setName} | {a1Text} | {(allBest ? "✅" : "❌")} | {a3Text} | {blunders} | {a5Min:0}~{a5Max:0}%p |");
                detail.AppendLine();
            }

            sb.AppendLine("# 묶음별 요약 (12차 판정: 내 조합 기준)");
            sb.AppendLine();
            sb.AppendLine("- 합격선: A1 조합 기준 열등 0, A2 ✅, 미러(기본끼리 45~55%) A3 20~30%p — 그 미러에서 합리적인(대전 안 열등이 아닌) 선택지끼리, A5 ≥ 10%p.");
            sb.AppendLine("- \"대전 안 실수 선택\" = 특정 상대에게 고르면 손해인 레버 수(예: 원거리 미러의 유격). 상대를 잘못 읽은 플레이어 실수로 보고 판정하지 않는다(참고값).");
            sb.AppendLine();
            sb.Append(overview);
            sb.AppendLine();
            sb.Append(detail);

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "team-levers.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] team-levers report written: {path}");
        }

        private static string OppName(int[] comp) =>
            ReferenceEquals(comp, Ranged) ? "원거리" : ReferenceEquals(comp, Melee) ? "근접" : "궁수5";

        // Levers not dominated inside a mirror (idx × idx sub-game) — the "rational" picks there.
        private static int[] Rational(float[,] full, int[] idx)
        {
            var list = new List<int>();
            foreach (int r in idx)
            {
                bool dominated = false;
                foreach (int o in idx)
                {
                    if (o == r) continue;
                    bool lower = true;
                    foreach (int c in idx) if (!(full[r, c] < full[o, c] - Noise)) { lower = false; break; }
                    if (lower) { dominated = true; break; }
                }
                if (!dominated) list.Add(r);
            }
            return list.ToArray();
        }

        private static int[] Filter(int[] set, int[] comp, IGameDataProvider data)
        {
            var list = new List<int>(set.Length);
            foreach (int idx in set) if (Levers[idx].Kind != KNone && Relevant(idx, comp, data)) list.Add(idx);
            return list.ToArray();
        }

        // rowIdx × colIdx sub-matrix (row 0 / col 0 = 없음); bView = rows are B's lever, value = B win %.
        private static float[,] Sub(float[,] full, int[] rowIdx, int[] colIdx, bool bView)
        {
            var M = new float[rowIdx.Length, colIdx.Length];
            for (int i = 0; i < rowIdx.Length; i++)
                for (int j = 0; j < colIdx.Length; j++)
                    M[i, j] = bView ? 100f - full[colIdx[j], rowIdx[i]] : full[rowIdx[i], colIdx[j]];
            return M;
        }

        private static void AppendMatrix(StringBuilder sb, float[,] M, int[] idx) => AppendMatrix(sb, M, idx, idx);

        private static void AppendMatrix(StringBuilder sb, float[,] M, int[] rowIdx, int[] colIdx)
        {
            var head = new StringBuilder("| 나 \\ 상대 |");
            var sep = new StringBuilder("|---|");
            for (int j = 0; j < colIdx.Length; j++) { head.Append($" {Levers[colIdx[j]].Name} |"); sep.Append("---|"); }
            head.Append(" 평균 |");
            sep.Append("---|");
            sb.AppendLine(head.ToString());
            sb.AppendLine(sep.ToString());
            for (int i = 0; i < rowIdx.Length; i++)
            {
                var row = new StringBuilder($"| {Levers[rowIdx[i]].Name} |");
                float sum = 0f;
                for (int j = 0; j < colIdx.Length; j++) { row.Append($" {M[i, j]:0}% |"); sum += M[i, j]; }
                row.Append($" {sum / colIdx.Length:0}% |");
                sb.AppendLine(row.ToString());
            }
        }

        // Returns the number of dominated rows. A3 range only from mirrors with an even base.
        private static int Judge(StringBuilder sb, string title, float[,] M, int[] rowIdx, int[] colIdx, bool[] a2, bool mirror,
            float baseValue, ref float a3Min, ref float a3Max, ref float a5Min, ref float a5Max)
        {
            int rk = rowIdx.Length, ck = colIdx.Length;
            var dominated = new List<string>();
            for (int i = 0; i < rk; i++)
            {
                for (int o = 0; o < rk; o++)
                {
                    if (o == i) continue;
                    bool lowerEverywhere = true;
                    for (int j = 0; j < ck; j++)
                        if (!(M[i, j] < M[o, j] - Noise)) { lowerEverywhere = false; break; }
                    if (lowerEverywhere) { dominated.Add($"{Levers[rowIdx[i]].Name} < {Levers[rowIdx[o]].Name}"); break; }
                }
            }

            var best = new StringBuilder();
            var a3 = new StringBuilder();
            var a5 = new StringBuilder();
            bool baseEven = baseValue >= 45f && baseValue <= 55f; // "없음" vs "없음" (reference) picks the even matchups
            for (int j = 0; j < ck; j++)
            {
                float max = float.MinValue, min = float.MaxValue, sum = 0f;
                for (int i = 0; i < rk; i++)
                {
                    max = Mathf.Max(max, M[i, j]);
                    min = Mathf.Min(min, M[i, j]);
                    sum += M[i, j];
                }
                var bests = new List<string>();
                for (int i = 0; i < rk; i++)
                {
                    if (M[i, j] >= max - Noise) bests.Add(Levers[rowIdx[i]].Name);
                    if (M[i, j] >= max - 0.0001f) a2[rowIdx[i]] = true;
                }
                best.Append($"vs {Levers[colIdx[j]].Name}: {string.Join("/", bests)} ({max:0}%); ");
                a3.Append($"vs {Levers[colIdx[j]].Name}: {max - min:0}%p; ");
                a5.Append($"vs {Levers[colIdx[j]].Name}: {max - sum / rk:0}%p; ");
                if (mirror && baseEven) { a3Min = Mathf.Min(a3Min, max - min); a3Max = Mathf.Max(a3Max, max - min); }
                a5Min = Mathf.Min(a5Min, max - sum / rk);
                a5Max = Mathf.Max(a5Max, max - sum / rk);
            }

            sb.AppendLine($"**{title}** (참고: 없음끼리 {baseValue:0}%)");
            sb.AppendLine();
            AppendMatrix(sb, M, rowIdx, colIdx);
            sb.AppendLine($"- 대전 안 열등(참고 — 이 상대에게 고르면 실수): {(dominated.Count == 0 ? "없음" : string.Join(", ", dominated))}");
            sb.AppendLine($"- 최선 응답(잡음 안 포함): {best}");
            sb.AppendLine($"- A3 최선−최악{(mirror && baseEven ? "" : " (판정 대상 아님)")}: {a3}");
            sb.AppendLine($"- A5 최선−평균: {a5}");
            sb.AppendLine();
            return dominated.Count;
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

        private static RoundResult Play(List<HeroCombatant> all, int seed, Lever[] lever, CombatTuning tuning, float hold)
        {
            int n = all.Count;

            // Match-start stat levers (persist across rounds).
            var cdMul = new float[n];
            for (int i = 0; i < n; i++) cdMul[i] = 1f;
            for (int team = 0; team <= 1; team++)
            {
                if (lever[team].Kind == KT1)
                {
                    float fastest = 0f, sum = 0f;
                    int count = 0;
                    foreach (HeroCombatant c in all)
                    {
                        if (c.TeamId != team) continue;
                        fastest = Mathf.Max(fastest, c.Stats.MoveSpeed);
                        sum += c.Stats.MoveSpeed;
                        count++;
                    }
                    float avg = count > 0 ? sum / count : 0f;
                    float target = (avg + (fastest - avg) * lever[team].T1Blend) * lever[team].T1SpeedMul;
                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant c = all[i];
                        if (c.TeamId != team) continue;
                        CombatStats s = c.Stats;
                        if (s.MoveSpeed >= target) continue; // never slows the already-fast heroes
                        cdMul[i] = s.MoveSpeed > 0f ? target / s.MoveSpeed : 1f;
                        c.Stats = new CombatStats(s.MaxHp, s.Attack, s.Defense, target, s.AttackRange,
                            s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown, s.ProjectileSpeed);
                    }
                }
                else if (lever[team].Kind == KT5 && lever[team].T5SpeedMul != 1f)
                {
                    foreach (HeroCombatant c in all)
                    {
                        if (c.TeamId != team) continue;
                        CombatStats s = c.Stats;
                        c.Stats = new CombatStats(s.MaxHp, s.Attack, s.Defense, s.MoveSpeed * lever[team].T5SpeedMul, s.AttackRange,
                            s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown, s.ProjectileSpeed);
                    }
                }
                else if (lever[team].Kind == KT2 && lever[team].T2Mul != 1f)
                {
                    foreach (HeroCombatant c in all)
                    {
                        if (c.TeamId != team || IsMelee(c)) continue;
                        CombatStats s = c.Stats;
                        c.Stats = new CombatStats(s.MaxHp, s.Attack, s.Defense, s.MoveSpeed, s.AttackRange,
                            s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown * lever[team].T2Mul, s.ProjectileSpeed);
                    }
                }
            }

            var probe = new Probe();
            var prevPos = new SimVec2[n];
            var prevLock = new float[n];
            var prevCd = new float[n, 2];
            RoundResult r = default;
            for (int round = 1; round <= 3; round++)
            {
                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                    probe, hold, hold, tuning);
                for (int i = 0; i < n; i++)
                {
                    prevLock[i] = all[i].MoveLockRemaining;
                    for (int s = 0; s < 2; s++) prevCd[i, s] = 0f; // round-start cooldown counts as freshly set
                }
                bool ended;
                do
                {
                    for (int i = 0; i < n; i++) prevPos[i] = all[i].Position;
                    probe.HpLost.Clear();
                    ended = sim.Tick();

                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant c = all[i];
                        Lever lv = lever[c.TeamId];
                        if (c.IsAlive && lv.Kind == KT1 && cdMul[i] != 1f)
                        {
                            for (int s = 0; s < 2; s++)
                            {
                                float cd = c.Skills[s].CooldownRemaining;
                                if (cd > prevCd[i, s] + 1e-5f) c.Skills[s].CooldownRemaining = cd * cdMul[i]; // freshly set
                                prevCd[i, s] = c.Skills[s].CooldownRemaining;
                            }
                        }
                        if (c.IsAlive && lv.Kind == KT2 && !IsMelee(c))
                        {
                            float lockNow = c.MoveLockRemaining;
                            if (lockNow > prevLock[i] + 1e-5f) c.MoveLockRemaining = Mathf.Max(0f, lockNow - (tuning.ActionMoveLockSeconds - lv.T2LockSec));
                            if (c.IsBackpedaling && tuning.BackpedalSpeedMul > 0f)
                                c.Position = prevPos[i] + (c.Position - prevPos[i]) * (lv.T2Backpedal / tuning.BackpedalSpeedMul);
                        }
                        prevLock[i] = c.MoveLockRemaining;
                    }

                    // T5: damage reduction (heal back) and leash.
                    for (int team = 0; team <= 1; team++)
                    {
                        if (lever[team].Kind != KT5) continue;
                        float per = lever[team].T5PerAlly;
                        foreach (KeyValuePair<HeroCombatant, float> kv in probe.HpLost)
                        {
                            HeroCombatant t = kv.Key;
                            if (t.TeamId != team || !t.IsAlive) continue;
                            int near = 0;
                            foreach (HeroCombatant o in all)
                            {
                                if (o == t || o.TeamId != team || !o.IsAlive) continue;
                                if (SimVec2.SqrDistance(o.Position, t.Position) <= T5Radius * T5Radius) near++;
                            }
                            float[] tiers = lever[team].T5Tiers;
                            if (tiers != null)
                            {
                                // Tiered (9th pass): DR by group size, flat cap at the last tier. Group size 1 = isolated.
                                if (near >= 1)
                                {
                                    float dr = tiers[Mathf.Min(near, tiers.Length) - 1];
                                    t.CurrentHp = Mathf.Min(t.Stats.MaxHp, t.CurrentHp + kv.Value * dr);
                                }
                                else if (lever[team].T5IsolatedPenalty > 0f)
                                    t.CurrentHp = Mathf.Max(0f, t.CurrentHp - kv.Value * lever[team].T5IsolatedPenalty);
                            }
                            else if (near >= lever[team].T5MinAllies)
                            {
                                near = Mathf.Min(near, lever[team].T5MaxAllies);
                                t.CurrentHp = Mathf.Min(t.Stats.MaxHp, t.CurrentHp + kv.Value * per * near);
                            }
                            else if (lever[team].T5IsolatedPenalty > 0f)
                            {
                                // Left alone: takes extra damage. May drop HP to 0 between ticks (the sim then treats
                                // the hero as dead next tick without a death event — acceptable for this experiment).
                                t.CurrentHp = Mathf.Max(0f, t.CurrentHp - kv.Value * lever[team].T5IsolatedPenalty);
                            }
                        }

                        if (!lever[team].T5Leash) continue;
                        float cx = 0f, cy = 0f;
                        int alive = 0;
                        foreach (HeroCombatant o in all)
                        {
                            if (o.TeamId != team || !o.IsAlive) continue;
                            cx += o.Position.X; cy += o.Position.Y; alive++;
                        }
                        if (alive == 0) continue;
                        var centroid = new SimVec2(cx / alive, cy / alive);
                        foreach (HeroCombatant o in all)
                        {
                            if (o.TeamId != team || !o.IsAlive) continue;
                            SimVec2 d = o.Position - centroid;
                            float sq = d.X * d.X + d.Y * d.Y;
                            if (sq > T5Leash * T5Leash)
                                o.Position = centroid + d * (T5Leash / Mathf.Sqrt(sq));
                        }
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
