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
    /// Side-bias diagnosis (2026-11-09) — NOT a regression test. Mirror matchups should be ~50%, but the
    /// stance experiment showed team1 favoured. Isolates two suspects:
    ///   (A) process order — equal-speed heroes act in HeroId order, so team0 ("T0_") always acts first;
    ///   (B) layout chirality — Flank uses RightPerp (rotation-symmetric) but the lineup is X-mirrored
    ///       (reflection-symmetric), so the two teams' flankers circle to different relative sides.
    /// Variants swap each factor independently. Report: Logs/cli/side-bias.md.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class SideBiasExperiment
    {
        private const int Seeds = 300;
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;

        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };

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

        // Same as Mixed but the rogue does not flank — removes suspect (B).
        private static readonly Unit[] MixedNoFlank =
        {
            new Unit(6, "HoldLine", "Nearest", "Protector"), new Unit(4, "Advance", "LowestHP", "Opportunist"),
            new Unit(3, "Retreat", "HighestThreat", "Avenger"), new Unit(2, "Retreat", "HighestThreat", "Independent"),
            new Unit(5, "Retreat", "LowestHP", "Assistant"),
        };

        private struct Variant
        {
            public string Name;
            public bool SwapIds;      // team1 gets the ordinal-smaller ids → team1 acts first
            public bool PointMirror;  // team1 Y negated too → 180° rotation symmetry (matches RightPerp)
        }

        private static readonly Variant[] Variants =
        {
            new Variant { Name = "기준 (team0 먼저 행동, 좌우 거울 배치)" },
            new Variant { Name = "A 처리 순서 뒤집기 (team1 먼저 행동)", SwapIds = true },
            new Variant { Name = "B 점대칭 배치 (team1 Y도 반전)", PointMirror = true },
            new Variant { Name = "A+B 둘 다", SwapIds = true, PointMirror = true },
        };

        [Test]
        public void Run()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);

            var sb = new StringBuilder();
            sb.AppendLine("# 진영 편향 진단");
            sb.AppendLine();
            sb.AppendLine($"- 거울 매치업(같은 팀·같은 자세), 시드 {Seeds}개. 공정하면 team0 승률 ≈ 50% (표준오차 ±2.9%p).");
            sb.AppendLine("- 칸 = team0 승률 / 평균 HP 차(team0−team1, %p) / 시간종료 비율.");
            sb.AppendLine();

            foreach (float hpScale in new[] { 1f, 3f })
            {
                sb.AppendLine($"## HP ×{hpScale:0}");
                sb.AppendLine();
                sb.AppendLine("| 변형 | 혼성 Balanced | 혼성 Defensive | 혼성(측면X) Balanced | 혼성(측면X) Defensive |");
                sb.AppendLine("|---|---|---|---|---|");
                foreach (Variant v in Variants)
                {
                    sb.Append($"| {v.Name} |");
                    foreach (Unit[] comp in new[] { Mixed, MixedNoFlank })
                    {
                        foreach (CombatStance st in new[] { CombatStance.Balanced, CombatStance.Defensive })
                        {
                            sb.Append(' ').Append(Cell(data, skills, tuning, comp, st, hpScale, v)).Append(" |");
                        }
                    }
                    sb.AppendLine();
                }
                sb.AppendLine();
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "side-bias.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] side-bias report written: {path}");
        }

        private static string Cell(IGameDataProvider data, SkillCatalog skills, CombatTuning tuning, Unit[] comp,
            CombatStance stance, float hpScale, Variant v)
        {
            float hold = TeamStanceEvaluator.ResolveHoldMul(data, stance);
            float wins = 0f, margin = 0f;
            int timeouts = 0;
            for (int seed = 1; seed <= Seeds; seed++)
            {
                var all = new List<HeroCombatant>(10);
                float max0 = AddTeam(all, data, skills, comp, 0, hpScale, v);
                float max1 = AddTeam(all, data, skills, comp, 1, hpScale, v);
                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, 1), TickInterval, RoundLength,
                    null, hold, hold, tuning);
                RoundResult r = sim.RunToEnd();
                if (r.WinningTeam == 0) wins += 1f;
                else if (r.WinningTeam < 0) wins += 0.5f;
                margin += 100f * (r.Team0SurvivingHp / max0 - r.Team1SurvivingHp / max1);
                if (r.Reason != RoundEndReason.TeamWiped) timeouts++;
            }
            return $"{100f * wins / Seeds:0}% / {margin / Seeds:+0;-0} / {100f * timeouts / Seeds:0}%";
        }

        private static float AddTeam(List<HeroCombatant> all, IGameDataProvider data, SkillCatalog skills, Unit[] units,
            int team, float hpScale, Variant v)
        {
            float maxHp = 0f;
            for (int i = 0; i < units.Length; i++)
            {
                Unit u = units[i];
                float x = team == 0 ? -Layout[i].x : Layout[i].x;
                float y = (team == 1 && v.PointMirror) ? -Layout[i].y : Layout[i].y;
                // Ordinal: "A_" < "B_". Baseline: team0=A (acts first). SwapIds: team1=A.
                bool first = v.SwapIds ? team == 1 : team == 0;
                string id = $"{(first ? "A" : "B")}_{i}";
                HeroCombatant c = CombatantFactory.CreateFromCharacter(data, u.CharId, id, team,
                    new SimVec2(x, y), skills);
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
