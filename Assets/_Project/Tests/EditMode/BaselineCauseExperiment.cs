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
    /// Team-tactics design experiment (2026-11-09, team-tactics.md §7 step 2) — NOT a regression test.
    /// Why does a melee-heavy team lose ~100% to a ranged-heavy team? Each variant changes ONE suspected
    /// cause (melee move speed, ranged attack range, ranged kiting, melee warrior role, start distance,
    /// skills) and measures the melee side's win rate, averaged over both sides (melee as team0 and as
    /// team1) to cancel residual side bias. Diagnostics come from a pure ISimObserver/ISkillObserver
    /// (never mutates state). Explicit — runs only when selected by name. Report: Logs/cli/baseline-cause.md.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class BaselineCauseExperiment
    {
        private const int Seeds = 300;
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;
        private const float MeleeRangeMax = 200f;   // Warrior 200 / Rogue 150
        private const float BacklineRangeMin = 500f; // Healer 500 / Archer 700 / Mage 800

        private static readonly float[] HpScales = { 1f, 3f };

        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };

        // Class-default roles (same as the removed stance-impact experiment's M2/M3).
        private static readonly int[] Ranged = { 6, 2, 3, 2, 5 };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };

        private sealed class Variant
        {
            public string Name;
            public float MeleeSpeedMul = 1f;     // melee-range heroes of the melee team
            public float RangedRangeMul = 1f;    // backline heroes of the ranged team
            public bool RangedNoKite;            // ranged team Retreat -> HoldLine
            public bool MeleeWarriorAdvance;     // melee team HoldLine -> Advance
            public float StartXOffset;           // subtracted from |x| for both teams (closer start)
            public bool NoSkills;                // both teams: no genetic/class skill slots
            public bool MeleeNoReaction;         // melee team Reaction -> None (no retaliation/assist re-targeting)
            public bool PerHero;                 // also print the per-hero breakdown
        }

        private static readonly Variant[] Variants =
        {
            new Variant { Name = "V0 기준", PerHero = true },
            new Variant { Name = "V1 근접 이속 ×1.25", MeleeSpeedMul = 1.25f },
            new Variant { Name = "V2 근접 이속 ×1.5", MeleeSpeedMul = 1.5f },
            new Variant { Name = "V3 근접 이속 ×2", MeleeSpeedMul = 2f },
            new Variant { Name = "V4 원거리 사거리 ×0.75", RangedRangeMul = 0.75f },
            new Variant { Name = "V5 원거리 사거리 ×0.5", RangedRangeMul = 0.5f },
            new Variant { Name = "V6 원거리 물러나기 없음 (Retreat→HoldLine)", RangedNoKite = true },
            new Variant { Name = "V7 근접 전사 돌격 (HoldLine→Advance)", MeleeWarriorAdvance = true },
            new Variant { Name = "V8 가까이 시작 (양쪽 x −800)", StartXOffset = 800f, PerHero = true },
            new Variant { Name = "V9 V2 + V6", MeleeSpeedMul = 1.5f, RangedNoKite = true },
            new Variant { Name = "V10 V2 + V7", MeleeSpeedMul = 1.5f, MeleeWarriorAdvance = true },
            new Variant { Name = "V11 스킬 없음 (양쪽)", NoSkills = true, PerHero = true },
            new Variant { Name = "V12 스킬 없음 + 가까이 시작", NoSkills = true, StartXOffset = 800f },
            new Variant { Name = "V13 근접 반응 끔 (Reaction→None)", MeleeNoReaction = true, PerHero = true },
            new Variant { Name = "V14 V13 + V2", MeleeNoReaction = true, MeleeSpeedMul = 1.5f },
            new Variant { Name = "V15 V13 + V6", MeleeNoReaction = true, RangedNoKite = true },
        };

        /// <summary>Per-hero accumulator (one per (team kind, slot), summed over runs).</summary>
        private sealed class HeroAgg
        {
            public string Name;
            public float Basic, Skill, Dot, Heal, Absorbed, AliveSec, Attacks, Deaths;
            public float AliveTicks, InRangeTicks, BacklineTargetTicks, Switches;
        }

        /// <summary>Pure observation. Never mutates sim state.</summary>
        private sealed class Probe : ISimObserver, ISkillObserver
        {
            public CombatSimulation Sim;
            public int MeleeTeam;
            public float FirstMeleeHitTime = -1f;
            public float MeleeTeamHpAtFirstHit = -1f;
            public float MeleeDamageDealt, MeleeDamageToBackline, RangedDamageDealt; // all damage kinds
            public readonly Dictionary<HeroCombatant, HeroAgg> Heroes = new Dictionary<HeroCombatant, HeroAgg>();
            public readonly Dictionary<HeroCombatant, float> DeathTime = new Dictionary<HeroCombatant, float>();

            private HeroAgg Of(HeroCombatant c)
            {
                if (!Heroes.TryGetValue(c, out HeroAgg a)) { a = new HeroAgg(); Heroes[c] = a; }
                return a;
            }

            private void Dealt(HeroCombatant attacker, HeroCombatant target, float dmg)
            {
                if (attacker.TeamId == MeleeTeam)
                {
                    MeleeDamageDealt += dmg;
                    if (target.Stats.AttackRange >= BacklineRangeMin) MeleeDamageToBackline += dmg;
                }
                else RangedDamageDealt += dmg;
            }

            public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds) =>
                Of(attacker).Attacks += 1f;

            public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result)
            {
                if (result.Evaded) return;
                Of(attacker).Basic += result.Damage;
                Dealt(attacker, target, result.Damage);
                if (attacker.TeamId == MeleeTeam && FirstMeleeHitTime < 0f && attacker.Stats.AttackRange <= MeleeRangeMax)
                {
                    FirstMeleeHitTime = Sim.Elapsed;
                    float cur = 0f, max = 0f;
                    foreach (HeroCombatant c in Sim.Combatants)
                    {
                        if (c.TeamId != MeleeTeam) continue;
                        cur += c.IsAlive ? c.CurrentHp : 0f;
                        max += c.Stats.MaxHp;
                    }
                    MeleeTeamHpAtFirstHit = 100f * cur / max;
                }
            }

            public void OnHeroDied(HeroCombatant hero)
            {
                if (!DeathTime.ContainsKey(hero)) DeathTime[hero] = Sim.Elapsed;
            }

            public void OnSkillCast(HeroCombatant caster, SkillSlotKind kind, SkillDef skill, HeroCombatant primaryTarget,
                float flightSeconds) { }
            public void OnSkillDetonated(HeroCombatant caster, SkillDef skill, SimVec2 center) { }

            public void OnSkillHit(HeroCombatant caster, HeroCombatant target, SkillDef skill, in AttackResult result)
            {
                if (result.Evaded) return;
                Of(caster).Skill += result.Damage;
                Dealt(caster, target, result.Damage);
            }

            public void OnHealed(HeroCombatant caster, HeroCombatant target, SkillDef skill, float amount) =>
                Of(caster).Heal += amount;

            public void OnStatusApplied(HeroCombatant target, StatusKind kind, SkillDef skill, int ticks) { }
            public void OnStatusEnded(HeroCombatant target, StatusKind kind) { }

            public void OnDotTick(HeroCombatant source, HeroCombatant target, float damage)
            {
                Of(source).Dot += damage;
                Dealt(source, target, damage);
            }

            public void OnDamageTaken(HeroCombatant target, float hpLost, float absorbed) =>
                Of(target).Absorbed += absorbed;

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
            sb.AppendLine("# 조합 기준선 원인 실험 (근접 중심 vs 원거리 중심)");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {Seeds}개 × 양쪽 진영(근접이 team0 / team1) = 변형당 {Seeds * 2}판. 1라운드(60초), 양쪽 균형 자세, 클래스 기본 역할, 스킬 포함 출시 데이터.");
            sb.AppendLine("- 근접 팀: 오크 전사(1) · 강철 수호자(6) · 그림자 단검(4) · 바람 추적자(7) · 수호사제(8). 원거리 팀: 강철 수호자(6) · 엘프 궁수(2) · 인간 마법사(3) · 엘프 궁수(2) · 빛의 사제(5).");
            sb.AppendLine("- 변형은 원인 하나만 바꾼다. 이속 배율 = 근접 팀의 사거리 200 이하 영웅. 사거리 배율 = 원거리 팀의 사거리 500 이상 영웅.");
            sb.AppendLine("- 칸: 근접 승률(동률 0.5) / 근접 기준 HP 차 / 첫 근접 타격 시각 / 그때 근접 팀 HP / 근접이 준 피해 중 후열(사거리 500+) 몫 / 근접 피해 ÷ 원거리 피해 / 평균 길이 / 전멸 비율.");
            sb.AppendLine("- 피해 = 일반 공격 + 스킬 + 지속 피해(원본 수치, 보호막 흡수 전). 첫 근접 타격이 없던 판은 시각·HP 평균에서 뺀다(괄호 = 근접 타격이 나온 판 비율).");
            sb.AppendLine();

            var perHero = new StringBuilder();
            foreach (float hpScale in HpScales)
            {
                sb.AppendLine($"## HP ×{hpScale:0}");
                sb.AppendLine();
                sb.AppendLine("| 변형 | 근접 승률 | HP 차 | 첫 근접 타격 | 그때 근접 HP | 후열 몫 | 피해비 | 길이 | 전멸 |");
                sb.AppendLine("|---|---|---|---|---|---|---|---|---|");
                foreach (Variant v in Variants)
                {
                    sb.AppendLine(RunVariant(data, skills, tuning, hold, hpScale, v, hpScale == 1f && v.PerHero ? perHero : null));
                }
                sb.AppendLine();
            }

            sb.AppendLine("# 영웅별 (HP ×1, 판당 평균)");
            sb.AppendLine();
            sb.AppendLine("- 일반/스킬/지속 = 준 피해. 치유 = 실제 회복량. 흡수 = 받은 피해 중 보호막이 막은 양. 생존 = 라운드 중 살아 있던 초. 공격/초 = 살아 있는 동안 초당 일반 공격 시작 횟수(기본 간격 1초 → 최대 약 1). 사망 = 쓰러진 판 비율. 표적 사거리 안 = 살아 있는 틱 중 현재 표적이 사거리 안인 비율. 후열 표적 = 현재 표적이 사거리 500+ 영웅인 비율. 표적 변경 = 판당 표적이 바뀐 횟수.");
            sb.AppendLine();
            sb.Append(perHero);

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "baseline-cause.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] baseline-cause report written: {path}");
        }

        private static string RunVariant(IGameDataProvider data, SkillCatalog skills, CombatTuning tuning, float hold,
            float hpScale, Variant v, StringBuilder perHeroOut)
        {
            float wins = 0f, marginSum = 0f, durSum = 0f;
            float hitTimeSum = 0f, hitHpSum = 0f;
            float meleeDmg = 0f, meleeBack = 0f, rangedDmg = 0f;
            int wipes = 0, hitRuns = 0, runs = 0;
            var agg = new HeroAgg[2, 5]; // [0 = melee team, 1 = ranged team, slot]

            for (int meleeTeam = 0; meleeTeam <= 1; meleeTeam++)
            {
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var all = new List<HeroCombatant>(10);
                    float maxMelee = AddTeam(all, data, skills, Melee, meleeTeam, true, hpScale, v);
                    float maxRanged = AddTeam(all, data, skills, Ranged, 1 - meleeTeam, false, hpScale, v);

                    var probe = new Probe { MeleeTeam = meleeTeam };
                    var sim = new CombatSimulation(all, CombatRng.ForRound(seed, 1), TickInterval, RoundLength,
                        probe, hold, hold, tuning);
                    probe.Sim = sim;
                    // Tick manually and sample (read-only) after each tick: is the engaged target in range,
                    // is it a backline hero, how often does the target change. Same result as RunToEnd().
                    var tick = new Dictionary<HeroCombatant, HeroAgg>(10);
                    var prevTarget = new Dictionary<HeroCombatant, HeroCombatant>(10);
                    bool ended;
                    do
                    {
                        ended = sim.Tick();
                        foreach (HeroCombatant c in all)
                        {
                            if (!c.IsAlive) continue;
                            if (!tick.TryGetValue(c, out HeroAgg t)) { t = new HeroAgg(); tick[c] = t; }
                            t.AliveTicks += 1f;
                            HeroCombatant tg = c.CurrentTarget;
                            if (tg == null || !tg.IsAlive) continue;
                            if (SimVec2.SqrDistance(c.Position, tg.Position) <= c.Stats.AttackRange * c.Stats.AttackRange)
                                t.InRangeTicks += 1f;
                            if (tg.Stats.AttackRange >= BacklineRangeMin) t.BacklineTargetTicks += 1f;
                            if (prevTarget.TryGetValue(c, out HeroCombatant p) && !ReferenceEquals(p, tg)) t.Switches += 1f;
                            prevTarget[c] = tg;
                        }
                    } while (!ended);
                    RoundResult r = sim.Result;

                    float meleeHp = meleeTeam == 0 ? r.Team0SurvivingHp : r.Team1SurvivingHp;
                    float rangedHp = meleeTeam == 0 ? r.Team1SurvivingHp : r.Team0SurvivingHp;
                    if (r.WinningTeam == meleeTeam) wins += 1f;
                    else if (r.WinningTeam < 0) wins += 0.5f;
                    marginSum += 100f * (meleeHp / maxMelee - rangedHp / maxRanged);
                    durSum += r.ElapsedSeconds;
                    if (r.Reason == RoundEndReason.TeamWiped) wipes++;
                    if (probe.FirstMeleeHitTime >= 0f)
                    {
                        hitRuns++;
                        hitTimeSum += probe.FirstMeleeHitTime;
                        hitHpSum += probe.MeleeTeamHpAtFirstHit;
                    }
                    meleeDmg += probe.MeleeDamageDealt;
                    meleeBack += probe.MeleeDamageToBackline;
                    rangedDmg += probe.RangedDamageDealt;
                    runs++;

                    if (perHeroOut != null)
                    {
                        foreach (HeroCombatant c in all)
                        {
                            int kind = c.TeamId == meleeTeam ? 0 : 1;
                            int slot = c.HeroId[c.HeroId.Length - 1] - '0';
                            HeroAgg a = agg[kind, slot] ?? (agg[kind, slot] = new HeroAgg { Name = c.DisplayName });
                            probe.Heroes.TryGetValue(c, out HeroAgg h);
                            bool died = probe.DeathTime.TryGetValue(c, out float dt);
                            if (h != null)
                            {
                                a.Basic += h.Basic; a.Skill += h.Skill; a.Dot += h.Dot; a.Heal += h.Heal;
                                a.Absorbed += h.Absorbed; a.Attacks += h.Attacks;
                            }
                            if (tick.TryGetValue(c, out HeroAgg tk))
                            {
                                a.AliveTicks += tk.AliveTicks; a.InRangeTicks += tk.InRangeTicks;
                                a.BacklineTargetTicks += tk.BacklineTargetTicks; a.Switches += tk.Switches;
                            }
                            a.AliveSec += died ? dt : r.ElapsedSeconds;
                            if (died) a.Deaths += 1f;
                        }
                    }
                }
            }

            if (perHeroOut != null)
            {
                perHeroOut.AppendLine($"## {v.Name}");
                perHeroOut.AppendLine();
                perHeroOut.AppendLine("| 팀 | 영웅 | 일반 | 스킬 | 지속 | 치유 | 흡수 | 생존 | 공격/초 | 사망 | 표적 사거리 안 | 후열 표적 | 표적 변경/판 |");
                perHeroOut.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|");
                for (int kind = 0; kind <= 1; kind++)
                {
                    float tb = 0f, ts = 0f, td = 0f, th = 0f;
                    for (int slot = 0; slot < 5; slot++)
                    {
                        HeroAgg a = agg[kind, slot];
                        if (a == null) continue;
                        tb += a.Basic; ts += a.Skill; td += a.Dot; th += a.Heal;
                        float aps = a.AliveSec > 0f ? a.Attacks / a.AliveSec : 0f;
                        perHeroOut.AppendLine($"| {(kind == 0 ? "근접" : "원거리")} | {a.Name} | {a.Basic / runs:0} | {a.Skill / runs:0} | {a.Dot / runs:0} | {a.Heal / runs:0} | {a.Absorbed / runs:0} | {a.AliveSec / runs:0.0}초 | {aps:0.00} | {100f * a.Deaths / runs:0}% | {Pct(a.InRangeTicks, a.AliveTicks)} | {Pct(a.BacklineTargetTicks, a.AliveTicks)} | {a.Switches / runs:0.0} |");
                    }
                    perHeroOut.AppendLine($"| {(kind == 0 ? "근접" : "원거리")} | **합계** | {tb / runs:0} | {ts / runs:0} | {td / runs:0} | {th / runs:0} | | | | | | | |");
                }
                perHeroOut.AppendLine();
            }

            string hitTime = hitRuns > 0 ? $"{hitTimeSum / hitRuns:0.0}초 ({100f * hitRuns / runs:0}%)" : "없음";
            string hitHp = hitRuns > 0 ? $"{hitHpSum / hitRuns:0}%" : "-";
            string back = meleeDmg > 0f ? $"{100f * meleeBack / meleeDmg:0}%" : "-";
            string ratio = rangedDmg > 0f ? $"{meleeDmg / rangedDmg:0.00}" : "-";
            return $"| {v.Name} | {100f * wins / runs:0}% | {marginSum / runs:+0;-0}%p | {hitTime} | {hitHp} | {back} | {ratio} | {durSum / runs:0.0}초 | {100f * wipes / runs:0}% |";
        }

        private static string Pct(float part, float whole) => whole > 0f ? $"{100f * part / whole:0}%" : "-";

        private static float AddTeam(List<HeroCombatant> all, IGameDataProvider data, SkillCatalog skills, int[] charIds,
            int team, bool isMeleeTeam, float hpScale, Variant v)
        {
            float maxHp = 0f;
            for (int i = 0; i < charIds.Length; i++)
            {
                float ax = Layout[i].x - v.StartXOffset;
                float x = team == 0 ? -ax : ax;
                HeroCombatant c = CombatantFactory.CreateFromCharacter(data, charIds[i], $"T{team}_{i}", team,
                    new SimVec2(x, Layout[i].y), v.NoSkills ? null : skills);

                CombatStats s = c.Stats;
                float moveSpeed = s.MoveSpeed;
                float range = s.AttackRange;
                if (isMeleeTeam && s.AttackRange <= MeleeRangeMax) moveSpeed *= v.MeleeSpeedMul;
                if (!isMeleeTeam && s.AttackRange >= BacklineRangeMin) range *= v.RangedRangeMul;
                c.Stats = new CombatStats(s.MaxHp * hpScale, s.Attack, s.Defense, moveSpeed, range,
                    s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown, s.ProjectileSpeed);
                c.CurrentHp = c.Stats.MaxHp;

                HeroRoleAssignment role = c.Role;
                if (!isMeleeTeam && v.RangedNoKite && role.Position == PositionBehavior.Retreat)
                    c.Role = new HeroRoleAssignment(PositionBehavior.HoldLine, role.Target, role.Reaction);
                if (isMeleeTeam && v.MeleeNoReaction)
                    c.Role = role = new HeroRoleAssignment(role.Position, role.Target, ReactionPattern.None);
                if (isMeleeTeam && v.MeleeWarriorAdvance && role.Position == PositionBehavior.HoldLine)
                    c.Role = new HeroRoleAssignment(PositionBehavior.Advance, role.Target, role.Reaction);

                maxHp += c.Stats.MaxHp;
                all.Add(c);
            }
            return maxHp;
        }
    }
}
