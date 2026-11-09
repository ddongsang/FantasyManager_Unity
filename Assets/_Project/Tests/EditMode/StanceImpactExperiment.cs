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
    /// Team-tactics design experiment (2026-11-06) — NOT a regression test. Measures how much the
    /// only live team lever (CombatStance → HoldMul) moves round outcomes on the shipped data:
    /// for each matchup, every (team0 stance × team1 stance) pair is simulated over many seeds and
    /// win rate / HP-margin / duration are tabulated next to the Balanced-vs-Balanced baseline.
    /// Explicit — runs only when selected by name. Report: Logs/cli/stance-experiment.md.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class StanceImpactExperiment
    {
        private const int Seeds = 300;
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;

        private static readonly float[] HpScales = { 1f, 2f, 3f };

        private static readonly CombatStance[] Stances =
            { CombatStance.Aggressive, CombatStance.Balanced, CombatStance.Defensive };

        // Slot layout = EnemyPreset 1 (front → back); team0 mirrors X.
        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };

        private struct Unit
        {
            public int CharId;
            public string Position, Target, Reaction; // null = class default role
            public Unit(int charId, string pos = null, string tgt = null, string rea = null)
            {
                CharId = charId; Position = pos; Target = tgt; Reaction = rea;
            }
        }

        // Preset 1 as shipped (mixed: tank + rogue + mage + archer + healer, preset roles).
        private static readonly Unit[] Mixed =
        {
            new Unit(6, "HoldLine", "Nearest", "Protector"), new Unit(4, "Flank", "LowestHP", "Opportunist"),
            new Unit(3, "Retreat", "HighestThreat", "Avenger"), new Unit(2, "Retreat", "HighestThreat", "Independent"),
            new Unit(5, "Retreat", "LowestHP", "Assistant"),
        };

        // Class-default roles.
        private static readonly Unit[] Ranged = { new Unit(6), new Unit(2), new Unit(3), new Unit(2), new Unit(5) };
        private static readonly Unit[] Melee = { new Unit(1), new Unit(6), new Unit(4), new Unit(7), new Unit(8) };

        [Test]
        public void Run()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");

            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);

            var sb = new StringBuilder();
            sb.AppendLine("# 전투 자세 영향 실험");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {Seeds}개 × 자세 조합 9개 × 매치업, 1라운드(60초)만, 스킬 포함 출시 데이터.");
            sb.AppendLine("- 승률 = team0(왼쪽) 기준. 동률은 0.5승. HP 차 = team0 남은 HP% − team1 남은 HP% (라운드 종료 시점, 판정 방식과 같음).");
            sb.AppendLine($"- 시드 잡음: 승률 50% 근처에서 표준오차 약 ±{100f * Mathf.Sqrt(0.25f / Seeds):0.0}%p.");
            sb.AppendLine("- HoldMul: " + string.Join(", ", System.Array.ConvertAll(Stances,
                s => $"{s}={TeamStanceEvaluator.ResolveHoldMul(data, s):0.##}")));
            sb.AppendLine();

            sb.AppendLine("- HP 배율 = 모든 영웅 MaxHp에 곱함(전투 속도 조절 대용). 치유·보호막 수치는 그대로라 배율이 클수록 상대적으로 약해짐.");
            sb.AppendLine("- 표 칸 = team0(행) 자세 기준 승률 / 평균 HP 차. 열 = team1 자세.");
            sb.AppendLine();

            foreach (float hpScale in HpScales)
            {
                sb.AppendLine($"# HP ×{hpScale:0}");
                sb.AppendLine();
                RunMatchup(sb, data, skills, tuning, hpScale, "M1 혼성 vs 혼성 (거울, 프리셋1 역할)", Mixed, Mixed);
                RunMatchup(sb, data, skills, tuning, hpScale, "M2 원거리 중심 vs 근접 중심 (클래스 기본 역할)", Ranged, Melee);
                RunMatchup(sb, data, skills, tuning, hpScale, "M3 근접 중심 vs 원거리 중심 (클래스 기본 역할)", Melee, Ranged);
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "stance-experiment.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] stance report written: {path}");
        }

        private static void RunMatchup(StringBuilder sb, IGameDataProvider data, SkillCatalog skills, CombatTuning tuning,
            float hpScale, string title, Unit[] left, Unit[] right)
        {
            sb.AppendLine($"## {title}");
            sb.AppendLine();
            sb.AppendLine("| team0 \\ team1 | Aggressive | Balanced | Defensive |");
            sb.AppendLine("|---|---|---|---|");

            float allDur = 0f;
            int allWipes = 0, runs = 0;
            foreach (CombatStance s0 in Stances)
            {
                var row = new StringBuilder($"| {s0} |");
                foreach (CombatStance s1 in Stances)
                {
                    float hold0 = TeamStanceEvaluator.ResolveHoldMul(data, s0);
                    float hold1 = TeamStanceEvaluator.ResolveHoldMul(data, s1);

                    float wins = 0f, marginSum = 0f, durSum = 0f;
                    int wipes = 0;
                    for (int seed = 1; seed <= Seeds; seed++)
                    {
                        var all = new List<HeroCombatant>(10);
                        float max0 = AddTeam(all, data, skills, left, 0, hpScale);
                        float max1 = AddTeam(all, data, skills, right, 1, hpScale);

                        var sim = new CombatSimulation(all, CombatRng.ForRound(seed, 1), TickInterval, RoundLength,
                            null, hold0, hold1, tuning);
                        RoundResult r = sim.RunToEnd();

                        if (r.WinningTeam == 0) wins += 1f;
                        else if (r.WinningTeam < 0) wins += 0.5f;
                        marginSum += 100f * (r.Team0SurvivingHp / max0 - r.Team1SurvivingHp / max1);
                        durSum += r.ElapsedSeconds;
                        if (r.Reason == RoundEndReason.TeamWiped) wipes++;
                    }

                    row.Append($" {100f * wins / Seeds:0}% / {marginSum / Seeds:+0;-0}%p |");
                    allDur += durSum;
                    allWipes += wipes;
                    runs += Seeds;
                }
                sb.AppendLine(row.ToString());
            }
            sb.AppendLine();
            sb.AppendLine($"평균 라운드 길이 {allDur / runs:0.0}초 · 전멸로 끝난 비율 {100f * allWipes / runs:0}%");
            sb.AppendLine();
        }

        private static float AddTeam(List<HeroCombatant> all, IGameDataProvider data, SkillCatalog skills, Unit[] units, int team,
            float hpScale)
        {
            float maxHp = 0f;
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
                if (hpScale != 1f)
                {
                    CombatStats s = c.Stats;
                    c.Stats = new CombatStats(s.MaxHp * hpScale, s.Attack, s.Defense, s.MoveSpeed, s.AttackRange,
                        s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown, s.ProjectileSpeed);
                    c.CurrentHp = c.Stats.MaxHp;
                }
                maxHp += c.Stats.MaxHp;
                all.Add(c);
            }
            return maxHp;
        }
    }
}
