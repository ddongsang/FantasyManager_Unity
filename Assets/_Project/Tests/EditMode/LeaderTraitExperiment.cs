using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// deck-leader.md §10 (L4) measurements. Same infrastructure as TeamTacticVerifyExperiment (§12 of team-tactics):
    /// 4 matchups, 150 seeds x both sides = 300 matches per cell, CombatRng.ForRound(seed, round), the §6.8 coin
    /// (CombatRng.TieFirstTeam, the production path), up to 3 rounds with carry-over, the first hero of each team =
    /// "T{team}_0" = the leader, result = the LAST played round's WinningTeam (draw = 0.5).
    /// Side-bias handling = the cell's side A plays as team 0 for half the matches and as team 1 for the other half.
    /// NOT regression tests — Explicit, run by name only. Reports under Logs/cli/. No production code is touched.
    /// Run order: RunLeaderTraitSanity (fast) first, then the long runs.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class LeaderTraitExperiment
    {
        private const int Seeds = 150;                 // x 2 sides = 300 matches per cell
        private const int SanitySeeds = 10;            // x 2 sides = 20 matches per cell
        private const int MaxRounds = 3;
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;
        private const float Noise = 6f;
        private const float DeltaTol = 8f;                  // §10.1 (TODO provisional): |effect − control| ≤ 8%p (mirrors: 42–58%)
        private const float FormulaTol = 3f;                // §10.3 (%p)
        private const float FocusFireMax = 54f;             // §10.2 (%)
        // Calibration: RunFocusFireVariants played 2900 cells in ~125 min => ~2.6 s per 300-match cell.
        private const double SecondsPerCell = 2.6;

        // Same 15 combos / compositions / layout as TeamTacticVerifyExperiment.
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

        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };
        private static readonly int[] Ranged = { 6, 2, 3, 2, 5 };
        private static readonly int[] AllArcher = { 2, 2, 2, 2, 2 };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };

        // hero-roster R3d: the support mix gives M1 (same personality 충동 as the leader's ally) / M2 (shared Strike tag) /
        // J2 (priests) something to act on; the 5-archer mirror makes every ally share personality and skill tag.
        private static readonly int[] Support = { 4, 7, 5, 8, 1 };

        private static readonly (string name, int[] a, int[] b)[] Matchups =
        {
            ("원거리 혼성 미러", Ranged, Ranged),
            ("근접 중심 미러", Melee, Melee),
            ("근접 중심(A) vs 원거리 혼성(B)", Melee, Ranged),
            ("근접 중심(A) vs 궁수만 5(B)", Melee, AllArcher),
        };

        // R3 (ids 9~20) matchups = the four above + two that exercise the conditional effects (hero-roster §10.12).
        private static readonly (string name, int[] a, int[] b)[] MatchupsR3 =
        {
            Matchups[0], Matchups[1], Matchups[2], Matchups[3],
            ("지원 혼성(A) vs 원거리 혼성(B)", Support, Ranged),
            ("궁수만 5 미러", AllArcher, AllArcher),
        };

        // LeaderTraitTable ids 1~20 and their effects (spec §3.1, hero-roster §10.2) — asserted against the loaded table.
        // Id 3 = 마력 순환 (SkillCastRefund) since 2026-11-25 (replaces 연쇄 마법 / SkillKillRefund, spec §7.4.1).
        private const int TraitCount = 20;
        private static readonly LeaderEffectType[] TraitEffects =
        {
            LeaderEffectType.MeleeDamageUp, LeaderEffectType.OpeningRush, LeaderEffectType.SkillCastRefund,
            LeaderEffectType.KillHeal, LeaderEffectType.HealReceivedUp, LeaderEffectType.LeaderAuraTakenDown,
            LeaderEffectType.ExecuteDamageUp, LeaderEffectType.GuardOath,
            LeaderEffectType.OpTacticAmplify, LeaderEffectType.LeaderTakenDown, LeaderEffectType.MarkHighestHp,
            LeaderEffectType.BloodScent, LeaderEffectType.SlowEnemyRanged, LeaderEffectType.ProjectileDamageUp,
            LeaderEffectType.RangedTakenDown, LeaderEffectType.SamePersonalityHaste, LeaderEffectType.SkillDamageUp,
            LeaderEffectType.SharedSkillCooldownDown, LeaderEffectType.HealShare, LeaderEffectType.SacrificeHeal,
        };

        private static readonly string[] TraitNames =
        {
            "선봉 맹세", "기선 제압", "마력 순환", "전리품 사냥꾼", "축복", "깃발 아래로", "사냥 본능", "수호 맹세",
            "명령 전달", "불굴의 기수", "사냥감 지목", "피 냄새", "발묶기", "바람 가르기", "후열 엄호", "한마음",
            "주문 증폭", "같은 가르침", "생명 순환", "희생의 깃발",
        };

        private static bool HasProc(LeaderEffectType t) =>
            t == LeaderEffectType.GuardOath || t == LeaderEffectType.KillHeal ||
            t == LeaderEffectType.SkillCastRefund || t == LeaderEffectType.SkillKillRefund ||
            t == LeaderEffectType.OpTacticAmplify; // R3: F1 Preserve = a proc count (no amount)

        // ── context ──────────────────────────────────────────────────────
        private sealed class Ctx
        {
            public IGameDataProvider Data;
            public SkillCatalog Skills;
            public CombatTuning Tuning;
            public TeamTacticTuning Tt;
            public LeaderTraitDef[] Traits;     // index 0..19 = trait ids 1..20
        }

        private static Ctx Load()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            var c = new Ctx
            {
                Data = data,
                Skills = SkillCatalog.Build(data),
                Tuning = CombatTuning.Resolve(data),
                Tt = TeamTacticTuning.Resolve(data),
                Traits = new LeaderTraitDef[TraitCount],
            };
            LeaderTraitCatalog cat = LeaderTraitCatalog.Build(data);
            for (int i = 0; i < TraitCount; i++)
            {
                c.Traits[i] = cat.Find(i + 1);
                Assert.IsNotNull(c.Traits[i], $"LeaderTraitTable id {i + 1} did not resolve");
                Assert.AreEqual(TraitEffects[i], c.Traits[i].EffectType, $"LeaderTraitTable id {i + 1} effect");
            }
            return c;
        }

        // ── observer ─────────────────────────────────────────────────────
        private sealed class LeaderCounter : ISimObserver, ILeaderObserver
        {
            public readonly long[] Effect = new long[32];
            public readonly long[] Proc = new long[32];
            // R3d: events whose subject is NOT the leader (M2 needs allies sharing a tag, not just the leader itself).
            public readonly long[] EffectOther = new long[32];
            // R3d: effects that only change a factor send no event — polled once per tick. Hero-ticks, not matches.
            public long FactorAllyAttack;   // a living non-leader hero with LeaderAttackCdMul != 1 (BloodScent / SamePersonalityHaste)
            public long FactorEnemyMove;    // a living hero with LeaderEnemyMoveMul != 1 (SlowEnemyRanged)
            public void Poll(List<HeroCombatant> all)
            {
                foreach (HeroCombatant h in all)
                {
                    if (!h.IsAlive) continue;
                    bool leader = h.HeroId == "T0_0" || h.HeroId == "T1_0";
                    if (!leader && h.LeaderAttackCdMul != 1f) FactorAllyAttack++;
                    if (h.LeaderEnemyMoveMul != 1f) FactorEnemyMove++;
                }
            }
            public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds) { }
            public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result) { }
            public void OnHeroDied(HeroCombatant hero) { }
            public void OnLeaderEffect(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type, float amount)
            {
                Effect[(int)type]++;
                if (!ReferenceEquals(subject, leader)) EffectOther[(int)type]++;
            }
            public void OnLeaderProc(HeroCombatant leader, HeroCombatant subject, LeaderEffectType type) =>
                Proc[(int)type]++;
        }

        private sealed class RunStats
        {
            public long Matches, InterimPicks;
        }

        // ── match / cell ─────────────────────────────────────────────────
        private static string LeaderId(int team) => $"T{team}_0";

        private static void AddTeam(List<HeroCombatant> all, Ctx c, int[] ids, int team)
        {
            for (int i = 0; i < ids.Length; i++)
            {
                float x = team == 0 ? -Layout[i].x : Layout[i].x;
                all.Add(CombatantFactory.CreateFromCharacter(c.Data, ids[i], $"T{team}_{i}", team,
                    new SimVec2(x, Layout[i].y), c.Skills));
            }
        }

        private static bool LeaderAlive(List<HeroCombatant> all, string heroId)
        {
            foreach (HeroCombatant h in all) if (h.HeroId == heroId) return h.IsAlive;
            return false;
        }

        /// <summary>
        /// Win rate (%) of side A. Side A plays as team aTeam (0 then 1), seeds 1..seeds each. aTrait != null → A's
        /// leader (T{aTeam}_0) carries that trait; B's leader never has one. interim = the MatchController TacticEdit
        /// auto-pick replicated between rounds (see Play).
        /// </summary>
        private static float PlayCell(Ctx c, int[] compA, int[] compB, MoveTactic aMv, OpTactic aOp, MoveTactic bMv,
            OpTactic bOp, LeaderTraitDef aTrait, bool interim, TeamTacticTuning tt, int seeds, LeaderCounter counter,
            RunStats stats)
        {
            float wins = 0f;
            int runs = 0;
            for (int aTeam = 0; aTeam <= 1; aTeam++)
            {
                for (int seed = 1; seed <= seeds; seed++)
                {
                    var all = new List<HeroCombatant>(10);
                    AddTeam(all, c, compA, aTeam);
                    AddTeam(all, c, compB, 1 - aTeam);
                    if (aTrait != null)
                    {
                        foreach (HeroCombatant h in all)
                            if (h.HeroId == LeaderId(aTeam)) h.LeaderTrait = aTrait;
                    }
                    var tactics = new TeamTactics[2];
                    tactics[aTeam] = new TeamTactics(aMv, aOp, LeaderId(aTeam));
                    tactics[1 - aTeam] = new TeamTactics(bMv, bOp, LeaderId(1 - aTeam));
                    RoundResult r = Play(c, all, seed, tactics, tt, interim, counter, stats);
                    if (stats != null) stats.Matches++;
                    if (r.WinningTeam == aTeam) wins += 1f;
                    else if (r.WinningTeam < 0) wins += 0.5f;
                    runs++;
                }
            }
            return 100f * wins / runs;
        }

        // Like MatchController: one CombatSimulation per round over the SAME combatants. interim = after a round that
        // did not end the match (not wiped, not the last round) each team whose current leader is dead gets
        // LeaderRules.AutoLeader(team) via TeamTactics.WithLeader(id) — exactly what
        // MatchController.OpenLeaderWindow (both teams, window entry) does. The
        // MatchAssembler.SetLeader path only additionally refreshes the view flag IsTacticLeader, which the sim does
        // not read (it reads TeamTactics.LeaderHeroId), so it is not needed headless.
        private static RoundResult Play(Ctx c, List<HeroCombatant> all, int seed, TeamTactics[] tactics,
            TeamTacticTuning tt, bool interim, LeaderCounter counter, RunStats stats)
        {
            float hold = c.Tuning.EngageHoldMul;
            List<HeroCombatant> team0 = null, team1 = null;
            if (interim)
            {
                team0 = new List<HeroCombatant>(5);
                team1 = new List<HeroCombatant>(5);
                foreach (HeroCombatant h in all) (h.TeamId == 0 ? team0 : team1).Add(h);
            }
            RoundResult r = default;
            for (int round = 0; round < MaxRounds; round++)
            {
                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                    counter, hold, hold, c.Tuning, tactics[0], tactics[1], tt, CombatRng.TieFirstTeam(seed, round));
                while (!sim.Tick()) counter?.Poll(all);
                r = sim.Result;
                if (r.Reason == RoundEndReason.TeamWiped) break;
                if (interim && round < MaxRounds - 1)
                {
                    for (int t = 0; t < 2; t++)
                    {
                        if (LeaderAlive(all, tactics[t].LeaderHeroId)) continue;
                        string id = LeaderRules.AutoLeader(t == 0 ? team0 : team1);
                        if (id == null) continue;
                        tactics[t] = tactics[t].WithLeader(id);
                        if (stats != null) stats.InterimPicks++;
                    }
                }
            }
            return r;
        }

        private static int ComboIndex(string name)
        {
            for (int i = 0; i < Combos.Length; i++) if (Combos[i].Name == name) return i;
            throw new ArgumentException(name);
        }

        private static string OutDir()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void Announce(string run, int cells, int matchesPerCell)
        {
            double min = cells * SecondsPerCell * (matchesPerCell / 300.0) / 60.0;
            Debug.Log($"[Experiment] {run}: {cells} cells x {matchesPerCell} matches/cell = {cells * matchesPerCell} matches, " +
                      $"estimated ~{min:0.0} min (calibrated {SecondsPerCell} s per 300-match cell from RunFocusFireVariants; " +
                      "leader observer/interim overhead small).");
        }

        // ── 0. Sanity ────────────────────────────────────────────────────
        // What "the effect fired" means per effect (R3d, hero-roster §10.12 "먼저 발동 횟수 확인"):
        //   BloodScent / SamePersonalityHaste = hero-ticks where a NON-leader ally had the attack factor (the leader alone
        //   would hide a missing condition); SlowEnemyRanged = hero-ticks with the enemy move factor; SharedSkillCooldownDown =
        //   events whose subject is NOT the leader (an ally with a shared tag); the rest = OnLeaderEffect events.
        //   OpTacticAmplify counts its Preserve procs too (a proc carries no amount).
        private static void FireCounts(LeaderCounter k, LeaderEffectType t, out long main, out long proc)
        {
            proc = k.Proc[(int)t];
            switch (t)
            {
                case LeaderEffectType.BloodScent:
                case LeaderEffectType.SamePersonalityHaste:
                    main = k.FactorAllyAttack;
                    break;
                case LeaderEffectType.SlowEnemyRanged:
                    main = k.FactorEnemyMove;
                    break;
                case LeaderEffectType.SharedSkillCooldownDown:
                    main = k.EffectOther[(int)t];
                    break;
                default:
                    main = k.Effect[(int)t];
                    break;
            }
        }

        private static bool Dead(LeaderEffectType t, long main, long proc) =>
            t == LeaderEffectType.OpTacticAmplify ? main + proc == 0
                : main == 0 || (HasProc(t) && proc == 0);

        /// <summary>
        /// Does each of the 8 leader effects (ids 1~8) fire in every matchup? 4 matchups x 8 effects, 20 matches per cell,
        /// effect on side A's leader, both sides ForcedMarch/FocusFire, no interim. Report: Logs/cli/leader-sanity.md.
        /// </summary>
        [Test, Timeout(3600000)]
        public void RunLeaderTraitSanity() =>
            SanityCore(0, 8, Matchups, "leader-sanity.md", "deck-leader §10, 사전 점검");

        /// <summary>
        /// R3d: the same check for the 12 R3 effects (ids 9~20) over six matchups, plus F1 per 운영 tactic.
        /// Report: Logs/cli/leader-sanity-r3.md.
        /// </summary>
        [Test, Timeout(3600000)]
        public void RunLeaderTraitSanityR3() =>
            SanityCore(8, 12, MatchupsR3, "leader-sanity-r3.md", "hero-roster §10.12 R3d, 사전 점검");

        private void SanityCore(int first, int count, (string name, int[] a, int[] b)[] matchups, string outFile, string title)
        {
            Ctx c = Load();
            int cells = matchups.Length * count;
            Announce(title, cells, SanitySeeds * 2);
            var watch = System.Diagnostics.Stopwatch.StartNew();

            var sb = new StringBuilder();
            sb.AppendLine($"# 리더 효과 발동 확인 ({title})");
            sb.AppendLine();
            sb.AppendLine($"- 대전 {matchups.Length} x 효과 {count} = {cells}칸, 칸당 {SanitySeeds * 2}판(시드 {SanitySeeds} x 양쪽 진영). 효과는 A쪽 리더(`T{{team}}_0`)에만. 양 팀 강행군·일점사, 임시 리더 없음.");
            sb.AppendLine("- 표 = 발동 횟수(효과별 기준은 코드 주석 `FireCounts`) — 피 냄새·한마음 = 리더 아닌 아군의 틱 수, 발묶기 = 적 영웅 틱 수, 같은 가르침 = 리더 아닌 아군 대상 이벤트 수, 그 밖 = `OnLeaderEffect` 횟수. proc이 있는 효과는 `횟수 / proc 횟수`. 0이면 ❌.");
            sb.AppendLine();
            var head = new StringBuilder("| 대전 |");
            var sep = new StringBuilder("|---|");
            for (int e = first; e < first + count; e++) { head.Append($" {e + 1} {TraitNames[e]} |"); sep.Append("---|"); }
            sb.AppendLine(head.ToString());
            sb.AppendLine(sep.ToString());

            int zero = 0;
            var zeroList = new List<string>();
            for (int m = 0; m < matchups.Length; m++)
            {
                var row = new StringBuilder($"| {matchups[m].name} |");
                for (int e = first; e < first + count; e++)
                {
                    var counter = new LeaderCounter();
                    PlayCell(c, matchups[m].a, matchups[m].b, MoveTactic.ForcedMarch, OpTactic.FocusFire,
                        MoveTactic.ForcedMarch, OpTactic.FocusFire, c.Traits[e], false, c.Tt, SanitySeeds, counter, null);
                    LeaderEffectType t = TraitEffects[e];
                    FireCounts(counter, t, out long ef, out long pr);
                    bool bad = Dead(t, ef, pr);
                    if (bad) { zero++; zeroList.Add($"{matchups[m].name} × {e + 1} {TraitNames[e]}"); }
                    row.Append(HasProc(t) ? $" {ef} / {pr}{(bad ? " ❌" : "")} |" : $" {ef}{(bad ? " ❌" : "")} |");
                }
                sb.AppendLine(row.ToString());
                Debug.Log($"[Experiment] {outFile} {matchups[m].name} done — {watch.Elapsed.TotalMinutes:0.0} min");
            }

            if (first <= 8 && 8 < first + count) AppendOpTacticSanity(sb, c, matchups);

            sb.AppendLine();
            sb.AppendLine(zero == 0 ? "- 결과: 모든 칸에서 발동 ✅" : $"- 결과: 발동 0인 칸 {zero}개 ❌ — 그 대전에선 효과가 측정에 안 걸린다(조합에 해당 요소가 없음 등). 긴 측정 전에 확인.");
            foreach (string z in zeroList) sb.AppendLine($"  - ❌ {z}");
            sb.AppendLine($"- 소요 {watch.Elapsed.TotalMinutes:0.0}분.");

            string path = Path.Combine(OutDir(), outFile);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] {outFile} report written: {path} (zero cells: {zero})");
        }

        // F1 acts on the 운영 slot: one row per 운영 tactic so the Preserve (proc) / AllIn / LastStand shares are seen
        // separately (FocusFire is the main table). OpeningBurst only rewrites hero factors — no event to count.
        private static void AppendOpTacticSanity(StringBuilder sb, Ctx c, (string name, int[] a, int[] b)[] matchups)
        {
            OpTactic[] ops = { OpTactic.Preserve, OpTactic.AllIn, OpTactic.LastStand };
            string[] opNames = { "보존(proc)", "전력", "결사" };
            sb.AppendLine();
            sb.AppendLine("## 명령 전달(F1) — 운영 전술별 (A쪽 운영만 바꿈, B쪽은 일점사)");
            sb.AppendLine();
            var head = new StringBuilder("| 대전 |");
            var sep = new StringBuilder("|---|");
            foreach (string n in opNames) { head.Append($" {n} |"); sep.Append("---|"); }
            sb.AppendLine(head.ToString());
            sb.AppendLine(sep.ToString());
            foreach (var mu in matchups)
            {
                var row = new StringBuilder($"| {mu.name} |");
                for (int o = 0; o < ops.Length; o++)
                {
                    var counter = new LeaderCounter();
                    PlayCell(c, mu.a, mu.b, MoveTactic.ForcedMarch, ops[o], MoveTactic.ForcedMarch, OpTactic.FocusFire,
                        c.Traits[8], false, c.Tt, SanitySeeds, counter, null);
                    long n = ops[o] == OpTactic.Preserve ? counter.Proc[(int)LeaderEffectType.OpTacticAmplify]
                        : counter.Effect[(int)LeaderEffectType.OpTacticAmplify];
                    row.Append($" {n}{(n == 0 ? " ❌" : string.Empty)} |");
                }
                sb.AppendLine(row.ToString());
            }
            sb.AppendLine();
            sb.AppendLine("- 초반 폭발은 영웅 곱만 바뀌어 셀 이벤트가 없다 — 단위 테스트(`LeaderR3SimTests`)가 확인.");
        }

        // ── 1. §10.1 effects ─────────────────────────────────────────────
        /// <summary>
        /// §10.1: 4 matchups x (8 effects + 1 control). Both sides ForcedMarch/FocusFire; side A's leader carries the
        /// effect, B's leader none; 300 matches per cell. Control = no effect on either side. No interim leaders
        /// (the effect leader's death ends the effect for the rest of the match — the trait belongs to the leader).
        /// Report: Logs/cli/leader-effects.md.
        /// </summary>
        [Test, Timeout(14400000)]
        public void RunLeaderTraitEffects() =>
            EffectsCore(0, 8, Matchups, "leader-effects.md", "deck-leader §10.1");

        /// <summary>
        /// R3d: the same judgement for the 12 R3 effects (ids 9~20) over six matchups. A cell where the effect never fired
        /// (see the sanity run) is left out of the judgement and marked — hero-roster §10.12.
        /// Report: Logs/cli/leader-effects-r3.md.
        /// </summary>
        [Test, Timeout(14400000)]
        public void RunLeaderTraitEffectsR3() =>
            EffectsCore(8, 12, MatchupsR3, "leader-effects-r3.md", "hero-roster §10.12 R3d");

        private void EffectsCore(int first, int count, (string name, int[] a, int[] b)[] matchups, string outFile, string title)
        {
            Ctx c = Load();
            int cells = matchups.Length * (count + 1);
            Announce(title, cells, Seeds * 2);
            var watch = System.Diagnostics.Stopwatch.StartNew();

            var win = new float[matchups.Length, count];
            var fired = new bool[matchups.Length, count];
            var control = new float[matchups.Length];
            for (int m = 0; m < matchups.Length; m++)
            {
                control[m] = PlayCell(c, matchups[m].a, matchups[m].b, MoveTactic.ForcedMarch, OpTactic.FocusFire,
                    MoveTactic.ForcedMarch, OpTactic.FocusFire, null, false, c.Tt, Seeds, null, null);
                for (int k = 0; k < count; k++)
                {
                    int e = first + k;
                    var counter = new LeaderCounter();
                    win[m, k] = PlayCell(c, matchups[m].a, matchups[m].b, MoveTactic.ForcedMarch, OpTactic.FocusFire,
                        MoveTactic.ForcedMarch, OpTactic.FocusFire, c.Traits[e], false, c.Tt, Seeds, counter, null);
                    FireCounts(counter, TraitEffects[e], out long ef, out long pr);
                    fired[m, k] = !Dead(TraitEffects[e], ef, pr);
                }
                Debug.Log($"[Experiment] {outFile} {matchups[m].name} done — {watch.Elapsed.TotalMinutes:0.0} min");
            }

            var sb = new StringBuilder();
            sb.AppendLine($"# 리더 효과 개별 확인 ({title})");
            sb.AppendLine();
            sb.AppendLine($"- 대전 {matchups.Length} x (효과 {count} + 대조 1) = {cells}칸, 칸당 {Seeds * 2}판(시드 {Seeds} x 양쪽 진영, §6.8 동전, 최대 {MaxRounds}라운드, 이월). 양 팀 강행군·일점사. 효과 = A쪽 리더에만, B쪽 리더는 효과 없음. 임시 리더 없음. 잡음 ±{Noise:0}%p.");
            sb.AppendLine($"- 판정(TODO 잠정, spec §10.1 2026-11-25): 효과 쪽(A) 승률이 같은 대전의 대조 칸 대비 ±{DeltaTol:0}%p 이내면 통과. **효과가 한 번도 발동하지 않은 칸은 판정에서 빼고 `—`로 표시**한다.");
            sb.AppendLine($"- 실행 {cells}칸, {watch.Elapsed.TotalMinutes:0}분.");
            sb.AppendLine();
            sb.AppendLine("## 대조 (효과 없음 양쪽)");
            sb.AppendLine();
            sb.AppendLine("| 대전 | A 승률 |");
            sb.AppendLine("|---|---|");
            for (int m = 0; m < matchups.Length; m++) sb.AppendLine($"| {matchups[m].name} | {control[m]:0.0}% |");
            sb.AppendLine();
            sb.AppendLine("## 효과 쪽(A) 승률 (Δ = 대조 대비 %p) · 밴드 판정");
            sb.AppendLine();
            var head = new StringBuilder("| 대전 |");
            var sep = new StringBuilder("|---|");
            for (int k = 0; k < count; k++) { head.Append($" {first + k + 1} {TraitNames[first + k]} |"); sep.Append("---|"); }
            sb.AppendLine(head.ToString());
            sb.AppendLine(sep.ToString());
            var failed = new bool[count];
            var judged = new int[count];
            for (int m = 0; m < matchups.Length; m++)
            {
                var row = new StringBuilder($"| {matchups[m].name} |");
                for (int k = 0; k < count; k++)
                {
                    if (!fired[m, k])
                    {
                        row.Append($" {win[m, k]:0.0}% — (발동 0) |");
                        continue;
                    }
                    bool ok = Mathf.Abs(win[m, k] - control[m]) <= DeltaTol;
                    judged[k]++;
                    if (!ok) failed[k] = true;
                    row.Append($" {win[m, k]:0.0}% ({win[m, k] - control[m]:+0.0;-0.0;0.0}) {(ok ? "PASS" : "FAIL")} |");
                }
                sb.AppendLine(row.ToString());
            }
            sb.AppendLine();
            sb.AppendLine($"## 효과별 판정 (발동한 대전 모두 대조 대비 ±{DeltaTol:0}%p 안?)");
            sb.AppendLine();
            sb.AppendLine("| 효과 | 최저 | 최고 | 판정한 대전 수 | 판정 |");
            sb.AppendLine("|---|---|---|---|---|");
            for (int k = 0; k < count; k++)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                for (int m = 0; m < matchups.Length; m++)
                {
                    if (!fired[m, k]) continue;
                    lo = Mathf.Min(lo, win[m, k]);
                    hi = Mathf.Max(hi, win[m, k]);
                }
                string range = judged[k] == 0 ? "- | -" : $"{lo:0.0}% | {hi:0.0}%";
                string verdict = judged[k] == 0 ? "측정 불가(발동 0)" : failed[k] ? "FAIL" : "PASS";
                sb.AppendLine($"| {first + k + 1} {TraitNames[first + k]} ({c.Traits[first + k]}) | {range} | {judged[k]}/{matchups.Length} | {verdict} |");
            }

            string path = Path.Combine(OutDir(), outFile);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] {outFile} report written: {path}");
        }

        // ── 1b. §10.1.1 numeric variants ─────────────────────────────────
        private struct Variant
        {
            public string Label;
            public LeaderTraitDef Def;
        }

        /// <summary>
        /// spec §10.1.1 table — 3 candidates per effect (index 0..7 = trait ids 1..8). Only the listed numbers change; the
        /// "고정" params (OpeningRush 10 s, aura radius 400, execute threshold 50%, GuardOath 30% / 3 s) and the trait Id
        /// come from the loaded table row (= spec §3.1). No data file is edited.
        /// </summary>
        private static Variant[][] BuildVariants(Ctx c)
        {
            Variant V(int e, string label, float p1, float p2, float p3)
            {
                LeaderTraitDef b = c.Traits[e];
                return new Variant { Label = label, Def = new LeaderTraitDef(b.Id, b.EffectType, p1, p2, p3) };
            }

            LeaderTraitDef[] t = c.Traits;
            return new[]
            {
                new[] // 1 선봉 맹세 — given +P1
                {
                    V(0, "+3%", 0.03f, t[0].P2, t[0].P3), V(0, "+4%", 0.04f, t[0].P2, t[0].P3),
                    V(0, "+5%", 0.05f, t[0].P2, t[0].P3),
                },
                new[] // 2 기선 제압 — P1 s fixed, move +P2, given +P3
                {
                    V(1, "이속 10%·피해 5%", t[1].P1, 0.10f, 0.05f), V(1, "이속 15%·피해 5%", t[1].P1, 0.15f, 0.05f),
                    V(1, "이속 10%·피해 3%", t[1].P1, 0.10f, 0.03f),
                },
                new[] // 3 마력 순환 — chance P1, reduction P2
                {
                    V(2, "확률 30%·감소 50%", 0.3f, 0.5f, t[2].P3), V(2, "확률 50%·감소 50%", 0.5f, 0.5f, t[2].P3),
                    V(2, "확률 30%·감소 100%", 0.3f, 1f, t[2].P3),
                },
                new[] // 4 전리품 사냥꾼 — heal MaxHp × P1
                {
                    V(3, "4%", 0.04f, t[3].P2, t[3].P3), V(3, "5%", 0.05f, t[3].P2, t[3].P3),
                    V(3, "6%", 0.06f, t[3].P2, t[3].P3),
                },
                new[] // 5 축복 — received heal +P1
                {
                    V(4, "+40%", 0.4f, t[4].P2, t[4].P3), V(4, "+60%", 0.6f, t[4].P2, t[4].P3),
                    V(4, "+80%", 0.8f, t[4].P2, t[4].P3),
                },
                new[] // 6 깃발 아래로 — radius P1 fixed, taken −P2
                {
                    V(5, "−3%", t[5].P1, 0.03f, t[5].P3), V(5, "−4%", t[5].P1, 0.04f, t[5].P3),
                    V(5, "−5%", t[5].P1, 0.05f, t[5].P3),
                },
                new[] // 7 사냥 본능 — threshold P1 fixed, given +P2
                {
                    V(6, "+4%", t[6].P1, 0.04f, t[6].P3), V(6, "+5%", t[6].P1, 0.05f, t[6].P3),
                    V(6, "+6%", t[6].P1, 0.06f, t[6].P3),
                },
                new[] // 8 수호 맹세 — threshold P1 / P2 s fixed, taken −P3
                {
                    V(7, "−15%", t[7].P1, t[7].P2, 0.15f), V(7, "−20%", t[7].P1, t[7].P2, 0.20f),
                    V(7, "−25%", t[7].P1, t[7].P2, 0.25f),
                },
            };
        }

        /// <summary>
        /// §10.1.1: the RunLeaderTraitEffects cell (4 matchups, 300 matches, effect on side A's original leader only, no
        /// interim, both sides ForcedMarch/FocusFire) for 3 numeric candidates per effect + 4 control cells = 100 cells.
        /// Pass = |A − control| ≤ 8 %p in all 4 matchups. Recommended per effect = the passing candidate with the largest
        /// mean Δ over the 4 matchups (the most noticeable one that still passes); none passing → the candidate closest
        /// to passing (smallest max |Δ|). Report: Logs/cli/leader-variants.md.
        /// </summary>
        [Test, Timeout(14400000)]
        public void RunLeaderTraitVariants()
        {
            Ctx c = Load();
            RunVariantSweep(c, "RunLeaderTraitVariants", BuildVariants(c), Seeds, "leader-variants.md", "§10.1.1 표");
        }

        /// <summary>
        /// §10.1.1 2차 (2026-11-26): the 5 effects that had no passing candidate get lower candidates, plus the 3 passing
        /// picks re-checked; 600 matches/cell (300 seeds × 2 sides) to halve the noise. Same judgement as round 1.
        /// Report: Logs/cli/leader-variants-2.md.
        /// </summary>
        [Test, Timeout(14400000)]
        public void RunLeaderTraitVariants2()
        {
            Ctx c = Load();
            RunVariantSweep(c, "RunLeaderTraitVariants2", BuildVariants2(c), Seeds2, "leader-variants-2.md", "§10.1.1 2차 표");
        }

        private const int Seeds2 = 300; // x 2 sides = 600 matches per cell (2차)

        private static Variant[][] BuildVariants2(Ctx c)
        {
            Variant V(int e, string label, float p1, float p2, float p3)
            {
                LeaderTraitDef b = c.Traits[e];
                return new Variant { Label = label, Def = new LeaderTraitDef(b.Id, b.EffectType, p1, p2, p3) };
            }

            LeaderTraitDef[] t = c.Traits;
            return new[]
            {
                new[] { V(0, "+3% (1차 통과, 재확인)", 0.03f, t[0].P2, t[0].P3) },
                new[]
                {
                    V(1, "이속 10%·피해 3%", t[1].P1, 0.10f, 0.03f), V(1, "이속 5%·피해 3%", t[1].P1, 0.05f, 0.03f),
                    V(1, "이속 10%·피해 2%", t[1].P1, 0.10f, 0.02f),
                },
                new[]
                {
                    V(2, "확률 10%·감소 50%", 0.10f, 0.5f, t[2].P3), V(2, "확률 15%·감소 50%", 0.15f, 0.5f, t[2].P3),
                    V(2, "확률 20%·감소 30%", 0.20f, 0.3f, t[2].P3),
                },
                new[] { V(3, "4% (1차 통과, 재확인)", 0.04f, t[3].P2, t[3].P3) },
                new[]
                {
                    V(4, "+25%", 0.25f, t[4].P2, t[4].P3), V(4, "+30%", 0.30f, t[4].P2, t[4].P3),
                    V(4, "+35%", 0.35f, t[4].P2, t[4].P3),
                },
                new[]
                {
                    V(5, "−1.5%", t[5].P1, 0.015f, t[5].P3), V(5, "−2%", t[5].P1, 0.02f, t[5].P3),
                    V(5, "−2.5%", t[5].P1, 0.025f, t[5].P3),
                },
                new[] { V(6, "+4% (1차 통과, 재확인)", t[6].P1, 0.04f, t[6].P3) },
                new[]
                {
                    V(7, "−8%", t[7].P1, t[7].P2, 0.08f), V(7, "−10%", t[7].P1, t[7].P2, 0.10f),
                    V(7, "−12%", t[7].P1, t[7].P2, 0.12f),
                },
            };
        }

        private void RunVariantSweep(Ctx c, string name, Variant[][] variants, int seeds, string outFile, string tableRef)
        {
            int variantCount = 0;
            foreach (Variant[] vs in variants) variantCount += vs.Length;
            int cells = Matchups.Length * (variantCount + 1);
            Announce(name, cells, seeds * 2);
            var watch = System.Diagnostics.Stopwatch.StartNew();

            var control = new float[Matchups.Length];
            var win = new float[8][,];
            for (int e = 0; e < 8; e++) win[e] = new float[variants[e].Length, Matchups.Length];
            for (int m = 0; m < Matchups.Length; m++)
            {
                control[m] = PlayCell(c, Matchups[m].a, Matchups[m].b, MoveTactic.ForcedMarch, OpTactic.FocusFire,
                    MoveTactic.ForcedMarch, OpTactic.FocusFire, null, false, c.Tt, seeds, null, null);
                for (int e = 0; e < 8; e++)
                    for (int v = 0; v < variants[e].Length; v++)
                        win[e][v, m] = PlayCell(c, Matchups[m].a, Matchups[m].b, MoveTactic.ForcedMarch, OpTactic.FocusFire,
                            MoveTactic.ForcedMarch, OpTactic.FocusFire, variants[e][v].Def, false, c.Tt, seeds, null, null);
                Debug.Log($"[Experiment] {name} {Matchups[m].name} done — {watch.Elapsed.TotalMinutes:0.0} min");
            }

            var sb = new StringBuilder();
            sb.AppendLine("# 리더 효과 수치 변형 측정 (deck-leader §10.1.1)");
            sb.AppendLine();
            sb.AppendLine($"- 대전 4 x (후보 {variantCount} + 대조 1) = {cells}칸, 칸당 {seeds * 2}판(시드 {seeds} x 양쪽 진영, §6.8 동전, 최대 {MaxRounds}라운드, 이월). 양 팀 강행군·일점사. 효과 = A쪽 원래 리더에만, B쪽 리더는 효과 없음. 임시 리더 없음. 잡음 ±{Noise * Mathf.Sqrt(Seeds / (float)seeds):0}%p.");
            sb.AppendLine($"- 판정(TODO 잠정, §10.1): 4개 대전 모두 대조 대비 |Δ| ≤ {DeltaTol:0}%p → PASS. 추천 = PASS 후보 중 4개 대전 평균 Δ가 가장 큰 것(효과가 느껴지는 쪽), 없으면 통과에 가장 가까운 후보(최대 |Δ|가 가장 작은 것).");
            sb.AppendLine($"- 후보 수치 = spec {tableRef}, 고정 수치는 데이터 표(§3.1) 값. 데이터 파일은 바꾸지 않았다.");
            sb.AppendLine($"- 실행 {cells}칸, {watch.Elapsed.TotalMinutes:0}분.");
            sb.AppendLine();
            sb.AppendLine("## 대조 (효과 없음 양쪽)");
            sb.AppendLine();
            sb.AppendLine("| 대전 | A 승률 |");
            sb.AppendLine("|---|---|");
            for (int m = 0; m < Matchups.Length; m++) sb.AppendLine($"| {Matchups[m].name} | {control[m]:0.0}% |");
            sb.AppendLine();

            var summary = new StringBuilder();
            summary.AppendLine("## 요약 — 효과별 통과 후보와 추천");
            summary.AppendLine();
            summary.AppendLine("| 효과 | 통과 후보 | 추천 |");
            summary.AppendLine("|---|---|---|");

            for (int e = 0; e < 8; e++)
            {
                Variant[] vs = variants[e];
                sb.AppendLine($"## {e + 1} {TraitNames[e]} ({TraitEffects[e]})");
                sb.AppendLine();
                var head = new StringBuilder("| 후보 |");
                var sep = new StringBuilder("|---|");
                foreach (var mu in Matchups) { head.Append($" {mu.name} |"); sep.Append("---|"); }
                head.Append(" 평균 Δ | 최대 \\|Δ\\| | 판정 |");
                sep.Append("---|---|---|");
                sb.AppendLine(head.ToString());
                sb.AppendLine(sep.ToString());

                var passing = new List<string>();
                int best = -1, closest = -1;
                float bestMean = float.MinValue, closestMax = float.MaxValue;
                for (int v = 0; v < vs.Length; v++)
                {
                    var row = new StringBuilder($"| {vs[v].Label} `{vs[v].Def}` |");
                    bool pass = true;
                    float sum = 0f, maxAbs = 0f;
                    for (int m = 0; m < Matchups.Length; m++)
                    {
                        float d = win[e][v, m] - control[m];
                        bool ok = Mathf.Abs(d) <= DeltaTol;
                        if (!ok) pass = false;
                        sum += d;
                        maxAbs = Mathf.Max(maxAbs, Mathf.Abs(d));
                        row.Append($" {win[e][v, m]:0.0}% ({d:+0.0;-0.0;0.0}) {(ok ? "PASS" : "FAIL")} |");
                    }
                    float mean = sum / Matchups.Length;
                    row.Append($" {mean:+0.0;-0.0;0.0} | {maxAbs:0.0} | **{(pass ? "PASS" : "FAIL")}** |");
                    sb.AppendLine(row.ToString());

                    if (pass)
                    {
                        passing.Add(vs[v].Label);
                        if (mean > bestMean) { bestMean = mean; best = v; }
                    }
                    if (maxAbs < closestMax) { closestMax = maxAbs; closest = v; }
                }
                sb.AppendLine();

                string rec = best >= 0
                    ? $"**{vs[best].Label}** (평균 Δ {bestMean:+0.0;-0.0;0.0}%p)"
                    : $"통과 후보 없음 — 가장 가까운 후보: {vs[closest].Label} (최대 |Δ| {closestMax:0.0}%p)";
                summary.AppendLine($"| {e + 1} {TraitNames[e]} | {(passing.Count > 0 ? string.Join(", ", passing) : "없음")} | {rec} |");
            }

            sb.Append(summary);
            sb.AppendLine();
            sb.AppendLine("- 추천은 측정 결과일 뿐이다 — 사용자가 확정한 뒤 `LeaderTraitTable.csv`에 반영한다(spec §10.1.1).");

            string path = Path.Combine(OutDir(), outFile);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] {name} report written: {path}");
        }

        // ── 2. §10.2 FocusFire with interim leaders ──────────────────────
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
        /// §10.2: the FocusFire cells (either side picks FocusFire = 125 per matchup, 4 matchups) of the 11-21
        /// FocusFire measurement for the adopted +10 / leader +20 column, now with interim leaders (replicated between
        /// rounds, see Play). Leader effects OFF. Judgement: melee-mirror FocusFire row average (FocusFire rows x all
        /// 15 columns, as RunFocusFireVariants' "두 번째 칸 평균 일점사") ≤ 54 %.
        /// Report: Logs/cli/focusfire-interim.md.
        /// </summary>
        [Test, Timeout(14400000)]
        public void RunFocusFireInterim()
        {
            Ctx c = Load();
            TeamTacticTuning tt = WithFocusFire(c.Tt, 0.10f, 0.20f);
            int L = Combos.Length;
            int cells = 0;
            for (int i = 0; i < L; i++)
                for (int j = 0; j < L; j++)
                    if (Combos[i].Op == OpTactic.FocusFire || Combos[j].Op == OpTactic.FocusFire) cells++;
            cells *= Matchups.Length;
            Announce("RunFocusFireInterim", cells, Seeds * 2);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var stats = new RunStats();

            var M = new float[Matchups.Length][,];
            for (int m = 0; m < Matchups.Length; m++)
            {
                M[m] = new float[L, L];
                for (int i = 0; i < L; i++)
                    for (int j = 0; j < L; j++)
                    {
                        if (Combos[i].Op != OpTactic.FocusFire && Combos[j].Op != OpTactic.FocusFire)
                        {
                            M[m][i, j] = float.NaN;
                            continue;
                        }
                        M[m][i, j] = PlayCell(c, Matchups[m].a, Matchups[m].b, Combos[i].Move, Combos[i].Op,
                            Combos[j].Move, Combos[j].Op, null, true, tt, Seeds, null, stats);
                    }
                Debug.Log($"[Experiment] focusfire-interim {Matchups[m].name} done — {watch.Elapsed.TotalMinutes:0.0} min");
            }

            float[][,] old = LoadMatrices(Path.Combine(OutDir(), "focusfire-variants.md"), "(a) +10/리더+20");

            var sb = new StringBuilder();
            sb.AppendLine("# 일점사 재측정 — 임시 리더 규칙 (deck-leader §10.2)");
            sb.AppendLine();
            sb.AppendLine($"- 수치 = 일점사 +{tt.FocusFireBonus * 100:0}% / 리더 받는 피해 +{tt.FocusFireLeaderTaken * 100:0}% (확정 열). 일점사가 한쪽이라도 있는 {cells}칸만(4개 대전 x 125). 시드 {Seeds} x 양쪽 = 칸당 {Seeds * 2}판, §6.8 동전, 최대 {MaxRounds}라운드. 리더 효과 없음.");
            sb.AppendLine($"- 임시 리더: 라운드가 끝나고 경기가 계속될 때(전멸·마지막 라운드 아님) 리더가 죽은 팀마다 `LeaderRules.AutoLeader(팀)`(살아 있는 첫 영웅) → `WithLeader(id)`. 두 팀 모두 자동 지정(플레이어 미선택 경로와 같음). 총 {stats.Matches}판 중 임시 리더 지정 {stats.InterimPicks}회.");
            sb.AppendLine(old == null
                ? "- 비교 기준(11-21 `focusfire-variants.md` `(a) +10/리더+20`) 읽기 실패 — 새 값만 출력."
                : "- 비교 기준 = `focusfire-variants.md`의 `(a) +10/리더+20` 행렬(1%p 반올림, 임시 리더 없음 = 리더 죽으면 효과 없음).");
            sb.AppendLine($"- 실행 {cells}칸, {watch.Elapsed.TotalMinutes:0}분.");
            sb.AppendLine();

            int melee = 1; // "근접 중심 미러"
            float newAvg = FfRowAverage(M[melee]);
            sb.AppendLine("## 판정 — 근접 미러 일점사 평균");
            sb.AppendLine();
            if (old != null)
            {
                float oldAvg = FfRowAverage(old[melee]);
                sb.AppendLine($"- 새: **{newAvg:0.0}%** (이전 {oldAvg:0.0}%, Δ {newAvg - oldAvg:+0.0;-0.0;0.0}%p). 기준 ≤ {FocusFireMax:0}% → **{(newAvg <= FocusFireMax ? "PASS" : "FAIL")}**");
            }
            else
            {
                sb.AppendLine($"- 새: **{newAvg:0.0}%**. 기준 ≤ {FocusFireMax:0}% → **{(newAvg <= FocusFireMax ? "PASS" : "FAIL")}**");
            }
            sb.AppendLine();
            sb.AppendLine("## 대전별 일점사 행 평균 (일점사 3개 조합 x 상대 15조합)");
            sb.AppendLine();
            sb.AppendLine("| 대전 | 새 | 이전 | Δ |");
            sb.AppendLine("|---|---|---|---|");
            for (int m = 0; m < Matchups.Length; m++)
            {
                float n = FfRowAverage(M[m]);
                if (old != null) { float o = FfRowAverage(old[m]); sb.AppendLine($"| {Matchups[m].name} | {n:0.0}% | {o:0.0}% | {n - o:+0.0;-0.0;0.0}%p |"); }
                else sb.AppendLine($"| {Matchups[m].name} | {n:0.0}% | - | - |");
            }
            sb.AppendLine();
            sb.AppendLine("## 일점사 행 (새 값, 상대 = 15조합)");
            sb.AppendLine();
            for (int m = 0; m < Matchups.Length; m++)
            {
                sb.AppendLine($"### {Matchups[m].name}");
                sb.AppendLine();
                AppendMatrix(sb, M[m], old != null ? old[m] : null, true);
                sb.AppendLine();
            }

            string path = Path.Combine(OutDir(), "focusfire-interim.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] focusfire-interim report written: {path} (melee mirror FF avg {newAvg:0.0}%)");
        }

        private static float FfRowAverage(float[,] M)
        {
            float sum = 0f; int n = 0;
            for (int i = 0; i < Combos.Length; i++)
            {
                if (Combos[i].Op != OpTactic.FocusFire) continue;
                for (int j = 0; j < Combos.Length; j++) { sum += M[i, j]; n++; }
            }
            return sum / n;
        }

        // ── 3. §10.3 damage formula check ────────────────────────────────
        /// <summary>
        /// §10.3: the team-tactics §12 baseline grid (4 matchups x 15 x 15 = 900 cells) with leader effects OFF and
        /// the current damage formula (production TeamTacticTuning, §6.8 coin). NO interim leaders — the point is to
        /// isolate the formula change, so a dead FocusFire leader keeps meaning "no effect" like in 11-21. Comparison
        /// baseline = the 11-21 FocusFire measurement's "(a) +10/리더+20" matrices in Logs/cli/focusfire-variants.md
        /// (the adopted production column, full 225-cell grids, same coin/rules). Judgement per matchup and combo:
        /// the combo's mean win rate over the 15 opponents (row mean) changes by ≤ 3 %p.
        /// Report: Logs/cli/damage-formula-check.md.
        /// </summary>
        [Test, Timeout(14400000)]
        public void RunDamageFormulaCheck()
        {
            Ctx c = Load();
            int L = Combos.Length;
            int cells = Matchups.Length * L * L;
            Announce("RunDamageFormulaCheck", cells, Seeds * 2);
            var watch = System.Diagnostics.Stopwatch.StartNew();

            var M = new float[Matchups.Length][,];
            for (int m = 0; m < Matchups.Length; m++)
            {
                M[m] = new float[L, L];
                for (int i = 0; i < L; i++)
                    for (int j = 0; j < L; j++)
                        M[m][i, j] = PlayCell(c, Matchups[m].a, Matchups[m].b, Combos[i].Move, Combos[i].Op,
                            Combos[j].Move, Combos[j].Op, null, false, c.Tt, Seeds, null, null);
                Debug.Log($"[Experiment] damage-formula-check {Matchups[m].name} done — {watch.Elapsed.TotalMinutes:0.0} min");
            }

            float[][,] old = LoadMatrices(Path.Combine(OutDir(), "focusfire-variants.md"), "(a) +10/리더+20");
            bool tuningMatches = Mathf.Abs(c.Tt.FocusFireBonus - 0.10f) < 1e-4f && Mathf.Abs(c.Tt.FocusFireLeaderTaken - 0.20f) < 1e-4f;

            var sb = new StringBuilder();
            sb.AppendLine("# 피해 공식 변경 확인 (deck-leader §10.3)");
            sb.AppendLine();
            sb.AppendLine($"- 4개 대전 x 15 x 15 = {cells}칸, 칸당 {Seeds * 2}판(시드 {Seeds} x 양쪽, §6.8 동전, 최대 {MaxRounds}라운드). 리더 효과 없음, 임시 리더 없음(공식 변경만 분리). 일점사 +{c.Tt.FocusFireBonus * 100:0}/리더+{c.Tt.FocusFireLeaderTaken * 100:0}.");
            if (old == null)
                sb.AppendLine("- **11-21 기준 행렬을 기계적으로 읽지 못했다**(`Logs/cli/focusfire-variants.md`의 `# (a) +10/리더+20` 구간 없음/형식 불일치) → 새 표만 출력, 비교·판정 없음.");
            else
            {
                sb.AppendLine("- 비교 기준 = `focusfire-variants.md`의 `# (a) +10/리더+20` 행렬(11-21, 1%p 반올림). 판정 = 조합별 행 평균(상대 15조합 평균)의 변화 ±" + FormulaTol.ToString("0", CultureInfo.InvariantCulture) + "%p. 칸 하나는 300판이라 ±3%p보다 잡음이 커서(표준오차 약 3%p) 칸 단위는 참고만.");
                if (!tuningMatches) sb.AppendLine($"- ⚠ 현재 일점사 수치(+{c.Tt.FocusFireBonus * 100:0}/+{c.Tt.FocusFireLeaderTaken * 100:0})가 기준 열(+10/+20)과 다르다 — 일점사 조합 비교는 공식 변경 외 요인이 섞인다.");
            }
            sb.AppendLine($"- 실행 {cells}칸, {watch.Elapsed.TotalMinutes:0}분.");
            sb.AppendLine();

            if (old != null)
            {
                int fail = 0;
                sb.AppendLine("## 조합별 행 평균 변화 (새 − 이전, %p)");
                sb.AppendLine();
                for (int m = 0; m < Matchups.Length; m++)
                {
                    sb.AppendLine($"### {Matchups[m].name}");
                    sb.AppendLine();
                    sb.AppendLine("| 조합 | 이전 평균 | 새 평균 | Δ | 판정 | 칸 최대 \\|Δ\\| |");
                    sb.AppendLine("|---|---|---|---|---|---|");
                    for (int i = 0; i < L; i++)
                    {
                        float so = 0f, sn = 0f, maxd = 0f;
                        for (int j = 0; j < L; j++)
                        {
                            so += old[m][i, j]; sn += M[m][i, j];
                            maxd = Mathf.Max(maxd, Mathf.Abs(M[m][i, j] - old[m][i, j]));
                        }
                        float d = (sn - so) / L;
                        bool ok = Mathf.Abs(d) <= FormulaTol;
                        if (!ok) fail++;
                        sb.AppendLine($"| {Combos[i].Name} | {so / L:0.0}% | {sn / L:0.0}% | {d:+0.0;-0.0;0.0} | {(ok ? "PASS" : "FAIL")} | {maxd:0} |");
                    }
                    sb.AppendLine();
                }
                sb.AppendLine($"## 요약: 60개 (대전 x 조합) 중 ±{FormulaTol:0}%p 초과 {fail}개 → {(fail == 0 ? "PASS" : "FAIL (사용자와 논의)")}");
                sb.AppendLine();
            }

            sb.AppendLine("## 대전별 행렬 (새 값, A팀 승률)");
            sb.AppendLine();
            for (int m = 0; m < Matchups.Length; m++)
            {
                sb.AppendLine($"### {Matchups[m].name}");
                sb.AppendLine();
                AppendMatrix(sb, M[m], null, false);
                sb.AppendLine();
            }

            string path = Path.Combine(OutDir(), "damage-formula-check.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] damage-formula-check report written: {path} (old matrices {(old == null ? "NOT readable" : "compared")})");
        }

        // ── helpers ──────────────────────────────────────────────────────
        // rowsFfOnly: only the FocusFire rows (the others are NaN in RunFocusFireInterim's matrices only in cells where
        // neither side has FocusFire — those rows are skipped anyway). old (optional) is appended as "새 (이전)".
        private static void AppendMatrix(StringBuilder sb, float[,] M, float[,] old, bool rowsFfOnly)
        {
            var head = new StringBuilder("| 나 \\ 상대 |");
            var sep = new StringBuilder("|---|");
            foreach (Combo cb in Combos) { head.Append($" {cb.Name} |"); sep.Append("---|"); }
            head.Append(" 평균 |");
            sep.Append("---|");
            sb.AppendLine(head.ToString());
            sb.AppendLine(sep.ToString());
            for (int i = 0; i < Combos.Length; i++)
            {
                if (rowsFfOnly && Combos[i].Op != OpTactic.FocusFire) continue;
                var row = new StringBuilder($"| {Combos[i].Name} |");
                float sum = 0f;
                for (int j = 0; j < Combos.Length; j++)
                {
                    row.Append(old != null ? $" {M[i, j]:0}% ({old[i, j]:0}) |" : $" {M[i, j]:0}% |");
                    sum += M[i, j];
                }
                row.Append($" {sum / Combos.Length:0}% |");
                sb.AppendLine(row.ToString());
            }
        }

        // Reads "# <sectionName>" → "## 대전별 행렬" → "### <matchup>" matrices (rows = combos, cells "NN%", written by
        // TeamTacticVerifyExperiment.AppendMatrix). null on any mismatch (file/section/row names).
        private static float[][,] LoadMatrices(string path, string sectionName)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string[] lines = File.ReadAllLines(path);
                int start = Array.IndexOf(lines, "# " + sectionName);
                if (start < 0) return null;
                int end = lines.Length;
                for (int i = start + 1; i < lines.Length; i++)
                    if (lines[i].StartsWith("# ", StringComparison.Ordinal)) { end = i; break; }
                int L = Combos.Length;
                var result = new float[Matchups.Length][,];
                for (int m = 0; m < Matchups.Length; m++)
                {
                    int h = -1;
                    for (int i = start; i < end; i++) if (lines[i] == $"### {Matchups[m].name}") h = i; // LAST = the matrix
                    if (h < 0) return null;
                    var M = new float[L, L];
                    for (int r = 0; r < L; r++)
                    {
                        string[] cells = lines[h + 4 + r].Split('|');
                        if (cells[1].Trim() != Combos[r].Name) return null;
                        for (int cc = 0; cc < L; cc++)
                            M[r, cc] = float.Parse(cells[2 + cc].Trim().TrimEnd('%'), CultureInfo.InvariantCulture);
                    }
                    result[m] = M;
                }
                return result;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Experiment] LoadMatrices failed: {e.Message}");
                return null;
            }
        }
    }
}
