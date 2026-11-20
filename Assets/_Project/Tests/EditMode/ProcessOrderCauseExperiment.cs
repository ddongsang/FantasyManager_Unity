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
    /// Process-order cause measurement (2026-11-20). melee-mirror-cause.md Part A showed that moving the whole
    /// ForcedMarch team EARLIER in the tick order (emulation way) cost it 8–16 %p — "acting later in a tick looks
    /// advantageous". SideBiasExperiment earlier found that flipping only the equal-speed tie-break did nothing.
    /// This experiment reorders CombatSimulation._processOrder IN PLACE by reflection (test-only, no production change;
    /// SkillExecutor shares the same list) and measures:
    ///   Part 1 — mirrors (same comp both sides, no tactics), team 0 win rate per order policy. Diagnostics: who lands
    ///            the first basic attack / first kill in round 1, melee kills that deny the victim its turn this tick
    ///            (victim later in order than the killer) vs kills of a victim that already acted.
    ///   Part 2 — melee-mirror cause cells (ForcedMarch vs Phalanx/Skirmish/None, real + Stats-way hybrid) under
    ///            per-tick alternating policies: does a candidate fix make the hybrid ≈ real?
    ///   Part 3 — the melee-mirror cause matrix rows (강행군·폭발 / 힐러만 / 없음·일점사) × 4 opponents per policy:
    ///            does "healer pacing is the cause" survive the order fix?
    /// Explicit — run by name only. Report: Logs/cli/process-order-cause.md.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class ProcessOrderCauseExperiment
    {
        private const int MirrorSeeds = 600;           // Part 1: team 0 fixed, 600 matches per cell (±4 %p)
        private const int Seeds = 150;                 // Part 2/3: × 2 sides = 300 matches per cell
        private const int MaxRounds = 3;
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;

        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };
        private static readonly int[] Ranged = { 6, 2, 3, 2, 5 };
        private static readonly int[] AllArcher = { 2, 2, 2, 2, 2 };
        private static readonly int[] AllWarrior = { 1, 1, 1, 1, 1 };

        private enum Order
        {
            Default,      // = sim: speed desc, team 0 first on ties
            TieT1First,   // speed desc, team 1 first on ties
            Team0First,   // all of team 0 (by speed), then all of team 1
            Team1First,   // all of team 1, then team 0
            AltTieTick,   // speed desc; tie-break team flips every tick (even tick → team 0 first)
            AltTeamTick,  // whole team first, flipping every tick (even tick → team 0 first)
            Coin,         // production rule (combat-sim-core §6.8): ctor tieFirstTeam = CombatRng.TieFirstTeam(seed, round)
        }

        private static readonly Order[] AllOrders =
            { Order.Default, Order.TieT1First, Order.Team0First, Order.Team1First, Order.AltTieTick, Order.AltTeamTick, Order.Coin };

        private static readonly string[] OrderNames =
        {
            "기본(같은 속도면 0팀 먼저)", "같은 속도면 1팀 먼저", "0팀 전원 먼저", "1팀 전원 먼저",
            "틱마다 동속 순서 교대", "틱마다 팀 전체 순서 교대", "§6.8 동전(실제 규칙)",
        };

        private enum Hook { Real, HealerOnly, StatsWay }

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
            public double Team0Wins;
            public int FirstAttackT0, FirstAttackAny;
            public int FirstKillT0, FirstKillAny;
            public readonly long[] DenyKills = new long[2];    // by killer team: melee kill of a victim that had NOT acted this tick
            public readonly long[] LateKills = new long[2];    // by killer team: melee kill of a victim that already acted
            public double Rounds;
        }

        private static readonly FieldInfo OrderField =
            typeof(CombatSimulation).GetField("_processOrder", BindingFlags.NonPublic | BindingFlags.Instance);

        private sealed class Probe : ISimObserver
        {
            public int Round;
            public List<HeroCombatant> Order;   // the sim's live process-order list
            public int FirstAttackTeam = -1;
            public int FirstDeadTeam = -1;
            public readonly long[] Deny = new long[2];
            public readonly long[] Late = new long[2];
            private HeroCombatant _meleeAttacker, _meleeTarget;

            public void Reset()
            {
                FirstAttackTeam = -1; FirstDeadTeam = -1; Deny[0] = Deny[1] = 0; Late[0] = Late[1] = 0;
                _meleeAttacker = _meleeTarget = null;
            }

            public void OnAttackStarted(HeroCombatant a, HeroCombatant t, float flight)
            {
                if (a == null || t == null || a.TeamId == t.TeamId) return;
                if (Round == 0 && FirstAttackTeam < 0) FirstAttackTeam = a.TeamId;
                if (flight <= 0f) { _meleeAttacker = a; _meleeTarget = t; }
                else { _meleeAttacker = _meleeTarget = null; }
            }

            public void OnAttackResolved(HeroCombatant a, HeroCombatant t, in AttackResult r) { }

            public void OnHeroDied(HeroCombatant h)
            {
                if (Round == 0 && FirstDeadTeam < 0) FirstDeadTeam = h.TeamId;
                if (h == _meleeTarget && _meleeAttacker != null && Order != null)
                {
                    int ia = Order.IndexOf(_meleeAttacker), iv = Order.IndexOf(h);
                    if (iv > ia) Deny[_meleeAttacker.TeamId]++; else Late[_meleeAttacker.TeamId]++;
                }
                _meleeAttacker = _meleeTarget = null;
            }
        }

        [Test, Timeout(3600000)] // ~5 min expected
        public void Run()
        {
            Assert.IsNotNull(OrderField, "CombatSimulation._processOrder not found");
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            TeamTacticTuning tt = TeamTacticTuning.Resolve(data);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var sb = new StringBuilder();
            sb.AppendLine("# 처리 순서 원인 측정 (2026-11-20)");
            sb.AppendLine();
            sb.AppendLine("`CombatSimulation._processOrder`를 리플렉션으로 제자리 정렬(테스트 전용, 본 코드 변경 없음). 3라운드, 30Hz, 60초.");
            sb.AppendLine();

            // ---- Part 1: mirrors ----
            sb.AppendLine("## 1. 거울전 — 0팀 승률 (전술 없음, 600판, ±4%p)");
            sb.AppendLine();
            var comps = new (string name, int[] ids)[]
            {
                ("근접 {1,6,4,7,8}", Melee), ("원거리 {6,2,3,2,5}", Ranged), ("궁수 5", AllArcher), ("전사 5", AllWarrior),
            };
            var none = new Side("없음", MoveTactic.None, OpTactic.None);
            var diags = new Diag[comps.Length, AllOrders.Length];
            sb.Append("| 순서 |");
            foreach (var c in comps) sb.Append($" {c.name} |");
            sb.AppendLine();
            sb.Append("|---|");
            foreach (var _ in comps) sb.Append("---|");
            sb.AppendLine();
            for (int o = 0; o < AllOrders.Length; o++)
            {
                sb.Append($"| {OrderNames[o]} |");
                for (int ci = 0; ci < comps.Length; ci++)
                {
                    var d = new Diag();
                    for (int seed = 1; seed <= MirrorSeeds; seed++)
                        PlayOne(data, skills, tuning, tt, comps[ci].ids, none, none, 0, seed, AllOrders[o], d);
                    diags[ci, o] = d;
                    sb.Append($" {100.0 * d.Team0Wins / d.Matches:0} |");
                }
                sb.AppendLine();
            }
            sb.AppendLine();
            sb.AppendLine("### 1-b. 진단 (라운드 1 첫 기본 공격·첫 처치를 0팀이 한 비율, 근접 처치 1판당: 차례 빼앗은 처치 / 이미 행동한 상대 처치, 0팀 · 1팀)");
            sb.AppendLine();
            for (int ci = 0; ci < comps.Length; ci++)
            {
                sb.AppendLine($"**{comps[ci].name}**");
                sb.AppendLine();
                sb.AppendLine("| 순서 | 0팀 승률 | 첫 공격 0팀 | 첫 처치 0팀 | 차례 뺏은 처치 0팀 · 1팀 | 이미 행동한 상대 처치 0팀 · 1팀 | 평균 라운드 |");
                sb.AppendLine("|---|---|---|---|---|---|---|");
                for (int o = 0; o < AllOrders.Length; o++)
                {
                    Diag d = diags[ci, o];
                    double n = d.Matches;
                    sb.AppendLine($"| {OrderNames[o]} | {100.0 * d.Team0Wins / n:0}% | {Pct(d.FirstAttackT0, d.FirstAttackAny)} | " +
                                  $"{Pct(d.FirstKillT0, d.FirstKillAny)} | {d.DenyKills[0] / n:0.00} · {d.DenyKills[1] / n:0.00} | " +
                                  $"{d.LateKills[0] / n:0.00} · {d.LateKills[1] / n:0.00} | {d.Rounds / n:0.00} |");
                }
                sb.AppendLine();
            }
            Debug.Log($"[Experiment] part 1 done {watch.Elapsed.TotalMinutes:0.0} min");

            // ---- Part 2: melee-mirror cause cells under order policies ----
            var fmFf = new Side("강행군·일점사", MoveTactic.ForcedMarch, OpTactic.FocusFire);
            var fmStats = new Side("강행군(Stats 방식)·일점사", MoveTactic.None, OpTactic.FocusFire, Hook.StatsWay);
            var phFf = new Side("방진·일점사", MoveTactic.Phalanx, OpTactic.FocusFire);
            var skFf = new Side("유격·일점사", MoveTactic.Skirmish, OpTactic.FocusFire);
            var noneFf = new Side("없음·일점사", MoveTactic.None, OpTactic.FocusFire);
            var fmOb = new Side("강행군·폭발", MoveTactic.ForcedMarch, OpTactic.OpeningBurst);
            var skOb = new Side("유격·폭발", MoveTactic.Skirmish, OpTactic.OpeningBurst);
            var healer = new Side("힐러만 최고 이속·일점사", MoveTactic.None, OpTactic.FocusFire, Hook.HealerOnly);
            Order[] fixOrders = { Order.Default, Order.AltTeamTick, Order.Coin };

            sb.AppendLine("## 2. 근접 미러 원인 칸 — 실제 강행군 vs Stats 방식(처리 순서가 앞당겨짐), 순서 정책별 (300판, ±6%p)");
            sb.AppendLine();
            sb.Append("| 대전 |");
            foreach (Order o in fixOrders) sb.Append($" {OrderNames[(int)o]}: 실제 · Stats 방식 |");
            sb.AppendLine();
            sb.Append("|---|");
            foreach (Order _ in fixOrders) sb.Append("---|");
            sb.AppendLine();
            foreach (Side opp in new[] { phFf, skFf, noneFf })
            {
                sb.Append($"| 강행군·일점사 vs {opp.Name} |");
                foreach (Order o in fixOrders)
                {
                    float real = Cell(data, skills, tuning, tt, fmFf, opp, o);
                    float hyb = Cell(data, skills, tuning, tt, fmStats, opp, o);
                    sb.Append($" {real:0} · {hyb:0} |");
                }
                sb.AppendLine();
            }
            sb.AppendLine();
            Debug.Log($"[Experiment] part 2 done {watch.Elapsed.TotalMinutes:0.0} min");

            // ---- Part 3: cause matrix rows under order policies ----
            sb.AppendLine("## 3. 강행군 쪼개기 행 — 순서 정책별 (A팀 승률, 300판)");
            sb.AppendLine();
            Side[] rows = { fmOb, healer, noneFf };
            Side[] cols = { fmOb, skOb, phFf, none };
            foreach (Order o in fixOrders)
            {
                sb.AppendLine($"**{OrderNames[(int)o]}**");
                sb.AppendLine();
                sb.Append("| A팀 \\ B팀 |");
                foreach (Side c in cols) sb.Append($" {c.Name} |");
                sb.AppendLine(" 평균 |");
                sb.Append("|---|");
                foreach (Side _ in cols) sb.Append("---|");
                sb.AppendLine("---|");
                foreach (Side r in rows)
                {
                    sb.Append($"| {r.Name} |");
                    float sum = 0f;
                    foreach (Side c in cols)
                    {
                        float w = Cell(data, skills, tuning, tt, r, c, o);
                        sum += w;
                        sb.Append($" {w:0} |");
                    }
                    sb.AppendLine($" {sum / cols.Length:0} |");
                }
                sb.AppendLine();
            }

            sb.AppendLine($"_소요 {watch.Elapsed.TotalMinutes:0.0}분_");
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "cli", "process-order-cause.md");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] process-order cause written: {path} ({watch.Elapsed.TotalMinutes:0.0} min)");
        }

        private static string Pct(int k, int n) => n > 0 ? $"{100.0 * k / n:0}%" : "—";

        // Side-swapped cell (Seeds × 2): team A's win rate, melee comp both sides.
        private static float Cell(IGameDataProvider data, SkillCatalog skills, CombatTuning tuning, TeamTacticTuning tt,
            Side a, Side b, Order order)
        {
            var d = new Diag();
            double aWins = 0;
            for (int aTeam = 0; aTeam <= 1; aTeam++)
            {
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    int winner = PlayOne(data, skills, tuning, tt, Melee, a, b, aTeam, seed, order, d);
                    if (winner == aTeam) aWins += 1;
                    else if (winner < 0) aWins += 0.5;
                }
            }
            return (float)(100.0 * aWins / d.Matches);
        }

        // One match; side a on team aTeam. Returns the winning team (-1 = draw). Records diagnostics into d.
        private static int PlayOne(IGameDataProvider data, SkillCatalog skills, CombatTuning tuning, TeamTacticTuning tt,
            int[] comp, Side a, Side b, int aTeam, int seed, Order order, Diag d)
        {
            var all = new List<HeroCombatant>(10);
            AddTeam(all, data, skills, comp, 0);
            AddTeam(all, data, skills, comp, 1);
            var tactics = new TeamTactics[2];
            tactics[aTeam] = new TeamTactics(a.Move, a.Op, LeaderId(aTeam));
            tactics[1 - aTeam] = new TeamTactics(b.Move, b.Op, LeaderId(1 - aTeam));
            var hooks = new Hook[2];
            hooks[aTeam] = a.Hook;
            hooks[1 - aTeam] = b.Hook;

            var probe = new Probe();
            probe.Reset();

            // StatsWay (emulation): Stats.MoveSpeed → match-start team max before the first ctor (order changes too).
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

            float hold = tuning.EngageHoldMul;
            RoundResult r = default;
            int rounds = 0;
            bool perTick = order == Order.AltTieTick || order == Order.AltTeamTick;
            for (int round = 0; round < MaxRounds; round++)
            {
                probe.Round = round;
                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                    probe, hold, hold, tuning, tactics[0], tactics[1], tt,
                    order == Order.Coin ? CombatRng.TieFirstTeam(seed, round) : 0);
                for (int team = 0; team <= 1; team++)
                    if (hooks[team] != Hook.Real) ApplyHook(all, team, hooks[team], statsWayRatio);
                var list = (List<HeroCombatant>)OrderField.GetValue(sim);
                probe.Order = list;
                if (order != Order.Default && order != Order.Coin && !perTick) Reorder(list, order, 0);
                rounds++;
                int tick = 0;
                while (true)
                {
                    if (perTick) Reorder(list, order, tick);
                    tick++;
                    if (sim.Tick()) break;
                }
                r = sim.Result;
                if (r.Reason == RoundEndReason.TeamWiped) break;
            }

            d.Matches++;
            d.Rounds += rounds;
            if (r.WinningTeam == 0) d.Team0Wins += 1;
            else if (r.WinningTeam < 0) d.Team0Wins += 0.5;
            if (probe.FirstAttackTeam >= 0) { d.FirstAttackAny++; if (probe.FirstAttackTeam == 0) d.FirstAttackT0++; }
            if (probe.FirstDeadTeam >= 0) { d.FirstKillAny++; if (probe.FirstDeadTeam == 1) d.FirstKillT0++; }
            for (int t = 0; t < 2; t++) { d.DenyKills[t] += probe.Deny[t]; d.LateKills[t] += probe.Late[t]; }
            return r.WinningTeam;
        }

        private static void Reorder(List<HeroCombatant> list, Order order, int tick)
        {
            bool even = (tick & 1) == 0;
            list.Sort((x, y) =>
            {
                int firstTeam = -1; // whole-team priority
                if (order == Order.Team0First || (order == Order.AltTeamTick && even)) firstTeam = 0;
                else if (order == Order.Team1First || (order == Order.AltTeamTick && !even)) firstTeam = 1;
                if (firstTeam >= 0 && x.TeamId != y.TeamId) return x.TeamId == firstTeam ? -1 : 1;

                int bySpeed = y.Stats.MoveSpeed.CompareTo(x.Stats.MoveSpeed);
                if (bySpeed != 0) return bySpeed;

                if (x.TeamId != y.TeamId)
                {
                    bool t1First = order == Order.TieT1First || (order == Order.AltTieTick && !even);
                    int lowFirst = x.TeamId.CompareTo(y.TeamId);
                    return t1First ? -lowFirst : lowFirst;
                }
                return string.CompareOrdinal(x.HeroId, y.HeroId);
            });
        }

        // Same as MeleeMirrorCauseExperiment.ApplyHook (HealerOnly / StatsWay subset).
        private static void ApplyHook(List<HeroCombatant> all, int team, Hook hook, float[] statsWayRatio)
        {
            float max = 0f;
            foreach (HeroCombatant c in all)
                if (c.TeamId == team && c.IsAlive) max = Mathf.Max(max, c.Stats.MoveSpeed);
            for (int i = 0; i < all.Count; i++)
            {
                HeroCombatant c = all[i];
                if (c.TeamId != team || !c.IsAlive) continue;
                float speed = c.Stats.MoveSpeed;
                float up = speed > 0f && max > speed ? max / speed : 1f;
                float moveMul = 1f, cdMul = 1f;
                if (hook == Hook.HealerOnly && SlotOf(c) == 4) { moveMul = up; cdMul = up; }
                else if (hook == Hook.StatsWay) cdMul = statsWayRatio[i];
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

        private static int SlotOf(HeroCombatant h)
        {
            string id = h.HeroId;
            return id[id.Length - 1] - '0';
        }

        private static string LeaderId(int team) => $"T{team}_0";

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
