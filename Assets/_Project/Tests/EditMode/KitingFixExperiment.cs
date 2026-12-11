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
    /// Team-tactics design experiment (2026-11-09, team-tactics.md Q2 cause follow-up) — NOT a regression test.
    /// BaselineCauseExperiment showed melee heroes spend ~90% of their life out of range of their committed
    /// target. This measures candidate structural fixes, EMULATED from outside the sim between ticks
    /// (positions / RedecideBehavior only, deterministic; the real sim is untouched):
    ///   - Bounds: clamp every hero into the arena rectangle (the sim currently has no map edge).
    ///   - Retarget: while the committed target is out of range, re-evaluate it every action tick
    ///     (commitment only holds while the target is reachable).
    ///   - Plant: a hero that starts a basic attack or casts a skill does not move for WindupSeconds.
    ///   - Backpedal: a Retreat hero moving away from its target moves at BackpedalMul speed.
    /// Explicit — runs only when selected by name. Report: Logs/cli/kiting-fix.md.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class KitingFixExperiment
    {
        private const int Seeds = 300;
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;
        private const float MeleeRangeMax = 200f;

        // Arena: match-flow.md world X[-10,+11] Z[-7,+7] x 0.01 -> sim. Symmetric X for mirror fairness.
        private const float ArenaHalfX = 1100f;
        private const float ArenaHalfY = 700f;
        private const float WindupSeconds = 0.4f;   // TODO provisional
        private const float BackpedalMul = 0.6f;    // TODO provisional

        private static readonly float[] HpScales = { 1f, 3f };

        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };

        private static readonly int[] Ranged = { 6, 2, 3, 2, 5 };
        private static readonly int[] AllArcher = { 2, 2, 2, 2, 2 };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };

        private sealed class Variant
        {
            public string Name;
            public bool Bounds = true, Retarget, Plant, Backpedal;
            public float MeleeTeamRange, RangedTeamRange; // >0 = override AttackRange (everyone in range from the start)
        }

        private static readonly Variant[] Variants =
        {
            new Variant { Name = "참고: 경계 없음 (현재 시뮬)", Bounds = false },
            new Variant { Name = "B0 맵 경계" },
            new Variant { Name = "B1 경계 + 표적 재평가", Retarget = true },
            new Variant { Name = "B2 경계 + 쏠 때 멈춤", Plant = true },
            new Variant { Name = "B3 경계 + 뒷걸음질", Backpedal = true },
            new Variant { Name = "B4 경계 + 멈춤 + 뒷걸음질", Plant = true, Backpedal = true },
            new Variant { Name = "B5 전부 (재평가 + 멈춤 + 뒷걸음질)", Retarget = true, Plant = true, Backpedal = true },
            new Variant { Name = "D1 근접 팀 사거리 무한 (완벽한 접근 AI 상한)", MeleeTeamRange = 5000f },
            new Variant { Name = "D2 양쪽 사거리 무한 (순수 능력치·스킬 대결)", MeleeTeamRange = 5000f, RangedTeamRange = 5000f },
        };

        /// <summary>Marks heroes that started an attack / cast this tick. Observation only.</summary>
        private sealed class WindupProbe : ISimObserver, ISkillObserver
        {
            public readonly HashSet<HeroCombatant> Started = new HashSet<HeroCombatant>();
            public readonly Dictionary<HeroCombatant, int> Attacks = new Dictionary<HeroCombatant, int>();

            public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds)
            {
                Started.Add(attacker);
                Attacks.TryGetValue(attacker, out int n);
                Attacks[attacker] = n + 1;
            }
            public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result) { }
            public void OnHeroDied(HeroCombatant hero) { }
            public void OnSkillCast(HeroCombatant caster, SkillSlotKind kind, SkillDef skill, HeroCombatant primaryTarget,
                float flightSeconds) => Started.Add(caster);
            public void OnSkillDetonated(HeroCombatant caster, SkillDef skill, SimVec2 center) { }
            public void OnSkillHit(HeroCombatant caster, HeroCombatant target, SkillDef skill, in AttackResult result) { }
            public void OnHealed(HeroCombatant caster, HeroCombatant target, SkillDef skill, float amount) { }
            public void OnStatusApplied(HeroCombatant target, StatusKind kind, SkillDef skill, int ticks) { }
            public void OnStatusEnded(HeroCombatant target, StatusKind kind) { }
            public void OnDotTick(HeroCombatant source, HeroCombatant target, float damage) { }
            public void OnDamageTaken(HeroCombatant target, float hpLost, float absorbed) { }
            public void OnSkillMoved(HeroCombatant c, SkillDef s, SkillMoveKind k, SimVec2 from, SimVec2 to, float sec) { }
        }

        [Test]
        public void Run()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            float hold = CombatTuning.Resolve(data).EngageHoldMul; // team-tactics §6 (old Balanced stance value)

            var sb = new StringBuilder();
            sb.AppendLine("# 물러나며 쏘기 구조 수정 실험");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {Seeds}개 × 양쪽 진영 = 변형당 {Seeds * 2}판. 1라운드(60초), 양쪽 균형 자세, 클래스 기본 역할, 스킬 포함.");
            sb.AppendLine($"- 수정은 시뮬 밖에서 틱 사이에 흉내 낸다(위치·표적 재평가 플래그만 조작, 결정적). 맵 경계 = X ±{ArenaHalfX:0}, Y ±{ArenaHalfY:0}. 멈춤 = 일반 공격 시작·스킬 시전 후 {WindupSeconds}초 이동 없음(근접·원거리 모두). 뒷걸음질 = Retreat 영웅이 표적에서 멀어질 때 이속 ×{BackpedalMul}.");
            sb.AppendLine("- 칸: 근접 팀 승률(동률 0.5) / 근접 기준 HP 차 / 근접(사거리 200 이하) 영웅이 표적을 사거리 안에 둔 비율 / 그 영웅들의 초당 일반 공격 / 평균 길이 / 전멸 비율.");
            sb.AppendLine("- 목표(team-tactics.md §4 선행 조건): 대표 조합 쌍이 20~80% 안.");
            sb.AppendLine();

            foreach (float hp in HpScales)
            {
                sb.AppendLine($"# HP ×{hp:0}");
                sb.AppendLine();
                Matchup(sb, "근접 중심 vs 원거리 중심 (탱커1 궁수2 마법사1 힐러1)", Ranged, data, skills, tuning, hold, hp);
                Matchup(sb, "근접 중심 vs 궁수만 5", AllArcher, data, skills, tuning, hold, hp);
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "kiting-fix.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] kiting-fix report written: {path}");
        }

        private static void Matchup(StringBuilder sb, string title, int[] rangedTeam, IGameDataProvider data,
            SkillCatalog skills, CombatTuning tuning, float hold, float hp)
        {
            sb.AppendLine($"## {title}");
            sb.AppendLine();
            sb.AppendLine("| 변형 | 근접 승률 | HP 차 | 근접 사거리 안 | 근접 공격/초 | 길이 | 전멸 |");
            sb.AppendLine("|---|---|---|---|---|---|---|");
            foreach (Variant v in Variants)
                sb.AppendLine(RunVariant(v, rangedTeam, data, skills, tuning, hold, hp));
            sb.AppendLine();
        }

        private static string RunVariant(Variant v, int[] rangedTeam, IGameDataProvider data, SkillCatalog skills,
            CombatTuning tuning, float hold, float hp)
        {
            int windupTicks = Mathf.RoundToInt(WindupSeconds / TickInterval);
            float wins = 0f, margin = 0f, dur = 0f, aliveTicks = 0f, inRangeTicks = 0f, attacks = 0f;
            int wipes = 0, runs = 0;

            for (int meleeTeam = 0; meleeTeam <= 1; meleeTeam++)
            {
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var all = new List<HeroCombatant>(10);
                    float maxM = AddTeam(all, data, skills, Melee, meleeTeam, hp, v.MeleeTeamRange);
                    float maxR = AddTeam(all, data, skills, rangedTeam, 1 - meleeTeam, hp, v.RangedTeamRange);
                    var probe = new WindupProbe();
                    var sim = new CombatSimulation(all, CombatRng.ForRound(seed, 1), TickInterval, RoundLength,
                        probe, hold, hold, tuning);

                    var prevPos = new SimVec2[all.Count];
                    var windup = new int[all.Count];
                    bool ended;
                    do
                    {
                        for (int i = 0; i < all.Count; i++) prevPos[i] = all[i].Position;
                        probe.Started.Clear();
                        ended = sim.Tick();

                        for (int i = 0; i < all.Count; i++)
                        {
                            HeroCombatant c = all[i];
                            if (!c.IsAlive) continue;

                            if (v.Plant)
                            {
                                if (probe.Started.Contains(c)) windup[i] = windupTicks;
                                if (windup[i] > 0) { c.Position = prevPos[i]; windup[i]--; }
                            }

                            HeroCombatant tg = c.CurrentTarget;
                            if (v.Backpedal && tg != null && c.Role.Position == PositionBehavior.Retreat)
                            {
                                float before = SimVec2.SqrDistance(prevPos[i], tg.Position);
                                float after = SimVec2.SqrDistance(c.Position, tg.Position);
                                if (after > before)
                                    c.Position = prevPos[i] + (c.Position - prevPos[i]) * BackpedalMul;
                            }

                            if (v.Bounds)
                            {
                                float x = Mathf.Clamp(c.Position.X, -ArenaHalfX, ArenaHalfX);
                                float y = Mathf.Clamp(c.Position.Y, -ArenaHalfY, ArenaHalfY);
                                c.Position = new SimVec2(x, y);
                            }

                            bool inRange = tg != null && tg.IsAlive &&
                                SimVec2.SqrDistance(c.Position, tg.Position) <= c.Stats.AttackRange * c.Stats.AttackRange;
                            if (v.Retarget && !inRange) c.RedecideBehavior = true;

                            if (c.TeamId == meleeTeam && IsMeleeClass(c))
                            {
                                aliveTicks += 1f;
                                if (inRange) inRangeTicks += 1f;
                            }
                        }
                    } while (!ended);

                    RoundResult r = sim.Result;
                    foreach (HeroCombatant c in all)
                        if (c.TeamId == meleeTeam && IsMeleeClass(c) && probe.Attacks.TryGetValue(c, out int n))
                            attacks += n;

                    float mHp = meleeTeam == 0 ? r.Team0SurvivingHp : r.Team1SurvivingHp;
                    float rHp = meleeTeam == 0 ? r.Team1SurvivingHp : r.Team0SurvivingHp;
                    if (r.WinningTeam == meleeTeam) wins += 1f;
                    else if (r.WinningTeam < 0) wins += 0.5f;
                    margin += 100f * (mHp / maxM - rHp / maxR);
                    dur += r.ElapsedSeconds;
                    if (r.Reason == RoundEndReason.TeamWiped) wipes++;
                    runs++;
                }
            }

            float aliveSec = aliveTicks * TickInterval;
            return $"| {v.Name} | {100f * wins / runs:0}% | {margin / runs:+0;-0}%p | {(aliveTicks > 0 ? 100f * inRangeTicks / aliveTicks : 0f):0}% | {(aliveSec > 0 ? attacks / aliveSec : 0f):0.00} | {dur / runs:0.0}초 | {100f * wipes / runs:0}% |";
        }

        private static bool IsMeleeClass(HeroCombatant c) => c.ClassId == "Warrior" || c.ClassId == "Rogue";

        private static float AddTeam(List<HeroCombatant> all, IGameDataProvider data, SkillCatalog skills, int[] ids,
            int team, float hp, float rangeOverride)
        {
            float max = 0f;
            for (int i = 0; i < ids.Length; i++)
            {
                float x = team == 0 ? -Layout[i].x : Layout[i].x;
                HeroCombatant c = CombatantFactory.CreateFromCharacter(data, ids[i], $"T{team}_{i}", team,
                    new SimVec2(x, Layout[i].y), skills);
                CombatStats s = c.Stats;
                if (hp != 1f || rangeOverride > 0f)
                {
                    c.Stats = new CombatStats(s.MaxHp * hp, s.Attack, s.Defense, s.MoveSpeed, rangeOverride > 0f ? rangeOverride : s.AttackRange,
                        s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown, s.ProjectileSpeed);
                    c.CurrentHp = c.Stats.MaxHp;
                }
                max += c.Stats.MaxHp;
                all.Add(c);
            }
            return max;
        }
    }
}
