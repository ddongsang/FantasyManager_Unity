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
    /// Team-tactics design experiment (2026-11-09, team-tactics.md Q2 cause follow-up #3) — NOT a regression test.
    /// KitingFixExperiment: stats are not the cause (infinite range for both = roughly even), contact time is,
    /// and ranged kiting alone does not explain it. This splits every living melee-class tick into a movement
    /// state (classified from outside, read-only) and swaps melee roles one at a time.
    /// Base for every variant = the user-decided direction, emulated between ticks: map bounds + no movement
    /// during attack/skill windup + Retreat backpedal at reduced speed.
    /// Explicit — runs only when selected by name. Report: Logs/cli/melee-movement.md.
    /// NOTE (2026-11-09, combat-baseline implemented): the sim now does the move lock, backpedal, bounds and the
    /// until-death Reaction lock natively. The Reaction lock emulation was removed (Lock variants are no-ops); the
    /// windup/backpedal/bounds emulation below is left in place and now stacks ON TOP of the native rules — turn
    /// it off before re-measuring against combat-baseline §0.4 (§8.3). Data (HP/attack/speed) also changed in CSV.
    /// </summary>
    [Explicit("design experiment — run by name only")]
    public class MeleeMovementExperiment
    {
        private const int Seeds = 300;
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;
        private const float ArenaHalfX = 1100f, ArenaHalfY = 700f;
        private const float WindupSeconds = 0.4f;   // TODO provisional (same as KitingFixExperiment)
        private const float BackpedalMul = 0.6f;    // TODO provisional
        private const float TowardCos = 0.95f;      // moving within ~18° of the target direction = approaching it

        // (HP scale, rounds). Real match = HP ×1 over 3 rounds; HP ×3 × 1 round is kept to check that proxy.
        private static readonly (float hp, int rounds)[] Configs = { (1f, 3), (3f, 1) };
        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };
        private static readonly int[] Ranged = { 6, 2, 3, 2, 5 };
        private static readonly int[] AllArcher = { 2, 2, 2, 2, 2 };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };

        // Movement states of a living melee-class hero, per tick (after the tick).
        private const int SInRange = 0, SApproach = 1, SApproachFleeing = 2, SProtect = 3, SFlank = 4,
            SSkillApproach = 5, SPlanted = 6, SIdle = 7, SOther = 8, StateCount = 9;
        private static readonly string[] StateNames =
            { "사거리 안", "접근(표적 정지)", "접근(표적 멀어짐)", "아군 보호 이동", "측면 우회", "스킬 접근", "동작 중 정지", "멈춤(사거리 밖)", "기타 이동" };

        private sealed class Variant
        {
            public string Name;
            public bool WarriorAdvance, RogueAdvance, NoReaction, AllNearest;
            public int Lock;          // 0 = current 1s lock, LockUntilHit, LockUntilDeath (Reaction lock rule candidates)
            public bool LockAllTeams; // false = melee team only (comparable to R4), true = both teams
            public bool SpeedTable;   // proposed per-character BaseSpeed order (Rogue > Warrior = Archer > Tank > Mage, Healer)
            public float StartShift;  // both teams start this much closer to the centre (x)
            public bool Charge;       // melee-class heroes move ×ChargeMul for the first ChargeSeconds (charge emulation)
            // "Range tax" class stat rules, applied to BOTH teams by class (melee = Warrior/Rogue, ranged = the rest).
            public float MeleeAtk = 1f, RangedAtk = 1f, MeleeCooldown = 1f, MeleeHp = 1f, MeleeDef = 1f;
        }

        // Proposed BaseSpeed by character id (2026-11-09, TODO provisional). Unlisted ids keep the CSV value.
        private static readonly Dictionary<int, float> ProposedSpeed = new Dictionary<int, float>
        {
            { 7, 160f }, { 4, 140f }, { 1, 110f }, { 2, 110f }, { 6, 100f }, { 3, 85f }, { 5, 85f }, { 8, 85f },
        };
        private const float ChargeMul = 2f, ChargeSeconds = 3f;      // TODO provisional
        private const float CloseShift = 400f;                        // gap shrinks by 800 (≈1900 → ≈1100)

        private const int LockUntilHit = 1, LockUntilDeath = 2;

        private static readonly Variant[] Variants =
        {
            new Variant { Name = "R0 기준 (경계 + 멈춤 + 뒷걸음질)" },
            // Earlier rounds of this experiment (R1–R6, L1/L1g/L2g, S2–S4, Tb1, Tc*, Td*) are recorded in
            // team-tactics.md Q2 (measurements 3–6); this pass narrows the range tax on the real 3-round flow.
            new Variant { Name = "S1 L2 + 이속 표", Lock = LockUntilDeath, SpeedTable = true },
            new Variant { Name = "Ta1 S1 + 근접 공격력 ×1.3", Lock = LockUntilDeath, SpeedTable = true, MeleeAtk = 1.3f },
            new Variant { Name = "Ta3 S1 + 근접 공격력 ×1.5", Lock = LockUntilDeath, SpeedTable = true, MeleeAtk = 1.5f },
            new Variant { Name = "Ta2 S1 + 근접 공격력 ×1.6", Lock = LockUntilDeath, SpeedTable = true, MeleeAtk = 1.6f },
            new Variant { Name = "Ta4 S1 + 근접 공격력 ×1.7", Lock = LockUntilDeath, SpeedTable = true, MeleeAtk = 1.7f },
            new Variant { Name = "Tab S1 + 근접 ×1.4 + 원거리 ×0.85", Lock = LockUntilDeath, SpeedTable = true, MeleeAtk = 1.4f, RangedAtk = 0.85f },
            new Variant { Name = "Tb2 S1 + 원거리 공격력 ×0.65", Lock = LockUntilDeath, SpeedTable = true, RangedAtk = 0.65f },
        };

        private sealed class Probe : ISimObserver, ISkillObserver
        {
            public readonly HashSet<HeroCombatant> Started = new HashSet<HeroCombatant>();
            public readonly Dictionary<HeroCombatant, int> Attacks = new Dictionary<HeroCombatant, int>();
            public readonly HashSet<(HeroCombatant, HeroCombatant)> Hits = new HashSet<(HeroCombatant, HeroCombatant)>();
            // Non-evaded hits this tick (attacker, target) — hit-stun experiment. Cleared by the caller per tick.
            public readonly List<(HeroCombatant src, HeroCombatant tgt, bool basic)> Struck = new List<(HeroCombatant, HeroCombatant, bool)>();
            public void OnAttackStarted(HeroCombatant a, HeroCombatant t, float f)
            {
                Started.Add(a);
                Attacks.TryGetValue(a, out int n);
                Attacks[a] = n + 1;
            }
            // Skill-impact totals (RunSkillImpact). Damage = HP lost + shield-absorbed, as reported per hit.
            public float BasicDmg, SkillDmg, DotDmg, Healed, Absorbed, SkillHitPct;
            public int SkillHits, Casts;
            public void OnAttackResolved(HeroCombatant a, HeroCombatant t, in AttackResult r)
            {
                Hits.Add((a, t));
                if (!r.Evaded) Struck.Add((a, t, true));
                BasicDmg += r.Damage;
            }
            public void OnHeroDied(HeroCombatant h) { }
            public void OnSkillCast(HeroCombatant c, SkillSlotKind k, SkillDef s, HeroCombatant p, float f)
            {
                Started.Add(c);
                Casts++;
            }
            public void OnSkillDetonated(HeroCombatant c, SkillDef s, SimVec2 center) { }
            public void OnSkillHit(HeroCombatant c, HeroCombatant t, SkillDef s, in AttackResult r)
            {
                Hits.Add((c, t));
                if (!r.Evaded) Struck.Add((c, t, false));
                SkillDmg += r.Damage;
                if (r.Damage > 0f) { SkillHits++; SkillHitPct += 100f * r.Damage / t.Stats.MaxHp; }
            }
            public void OnHealed(HeroCombatant c, HeroCombatant t, SkillDef s, float a) => Healed += a;
            public void OnStatusApplied(HeroCombatant t, StatusKind k, SkillDef s, int ticks) { }
            public void OnStatusEnded(HeroCombatant t, StatusKind k) { }
            public void OnDotTick(HeroCombatant s, HeroCombatant t, float d) => DotDmg += d;
            public void OnDamageTaken(HeroCombatant t, float hp, float ab) => Absorbed += ab;
            public void OnSkillMoved(HeroCombatant c, SkillDef s, SkillMoveKind k, SimVec2 from, SimVec2 to, float sec) { }
        }

        /// <summary>Per class ("Warrior"/"Rogue") accumulators for one variant × matchup.</summary>
        private sealed class ClassAgg
        {
            public readonly float[] States = new float[StateCount];
            public float Ticks, Attacks, Switches;
        }

        [Test, Timeout(1800000)] // ~5 min with all variants; default 180 s marks it Failed after the report is written
        public void Run()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            float hold = CombatTuning.Resolve(data).EngageHoldMul; // team-tactics §6 (old Balanced stance value)

            var sb = new StringBuilder();
            sb.AppendLine("# 근접 이동 분해 실험");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {Seeds}개 × 양쪽 진영 = 변형당 {Seeds * 2}판. 1라운드, 균형 자세, 스킬 포함. 모든 변형에 사용자 결정 방향을 흉내 냄: 맵 경계 X ±{ArenaHalfX:0} Y ±{ArenaHalfY:0}, 공격·스킬 후 {WindupSeconds}초 이동 없음, Retreat 뒷걸음질 ×{BackpedalMul}.");
            sb.AppendLine("- 상태 = 살아 있는 근접 클래스(전사·도적) 영웅의 매 틱 상태(틱 후 판정). 접근 = 표적 방향 ±18° 안으로 이동, 표적 멀어짐 = 이번 틱 표적이 나에게서 멀어짐. 아군 보호 이동 = 전사(HoldLine)가 표적 방향이 아닌 곳으로 이동. 측면 우회 = 도적(Flank)이 표적 방향이 아닌 곳으로 이동. 동작 중 정지 = 공격·스킬 동작으로 멈춘 틱(사거리 밖).");
            sb.AppendLine("- 표적 변경 = 판당, 영웅 1명 평균.");
            sb.AppendLine();

            var detail = new StringBuilder();
            for (int k = 0; k < Configs.Length; k++)
            {
                (float hp, int rounds) = Configs[k];
                sb.AppendLine($"# HP ×{hp:0}, {rounds}라운드 (HP·위치 이월, 전멸 시 조기 종료)");
                sb.AppendLine();
                StringBuilder d = k == 0 ? detail : null;
                Matchup(sb, d, "근접 중심 vs 원거리 혼성", Ranged, data, skills, tuning, hold, hp, rounds);
                Matchup(sb, d, "근접 중심 vs 궁수만 5", AllArcher, data, skills, tuning, hold, hp, rounds);
            }
            sb.AppendLine("# 상태 분해 (첫 설정, 살아 있는 틱 대비 %)");
            sb.AppendLine();
            sb.Append(detail);

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "melee-movement.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] melee-movement report written: {path}");
        }

        private static void Matchup(StringBuilder sb, StringBuilder detail, string title, int[] rangedTeam,
            IGameDataProvider data, SkillCatalog skills, CombatTuning tuning, float hold, float hp, int rounds)
        {
            sb.AppendLine($"## {title}");
            sb.AppendLine();
            sb.AppendLine("| 변형 | 근접 승률 | HP 차 | 전사 사거리 안 | 도적 사거리 안 | 근접 공격/초 | 길이 |");
            sb.AppendLine("|---|---|---|---|---|---|---|");
            if (detail != null)
            {
                detail.AppendLine($"## {title}");
                detail.AppendLine();
                var head = new StringBuilder("| 변형 | 클래스 |");
                var sep = new StringBuilder("|---|---|");
                foreach (string n in StateNames) { head.Append($" {n} |"); sep.Append("---|"); }
                head.Append(" 표적 변경 |");
                sep.Append("---|");
                detail.AppendLine(head.ToString());
                detail.AppendLine(sep.ToString());
            }
            foreach (Variant v in Variants)
                sb.AppendLine(RunVariant(v, detail, rangedTeam, data, skills, tuning, hold, hp, rounds));
            sb.AppendLine();
            detail?.AppendLine();
        }

        private static string RunVariant(Variant v, StringBuilder detail, int[] rangedTeam, IGameDataProvider data,
            SkillCatalog skills, CombatTuning tuning, float hold, float hp, int rounds)
        {
            int windupTicks = Mathf.RoundToInt(WindupSeconds / TickInterval);
            var war = new ClassAgg();
            var rog = new ClassAgg();
            float wins = 0f, margin = 0f, dur = 0f;
            int runs = 0;

            for (int meleeTeam = 0; meleeTeam <= 1; meleeTeam++)
            {
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var all = new List<HeroCombatant>(10);
                    float maxM = AddTeam(all, data, skills, Melee, meleeTeam, hp, v, true);
                    float maxR = AddTeam(all, data, skills, rangedTeam, 1 - meleeTeam, hp, v, false);
                    var probe = new Probe();
                    Assert.AreEqual(10, all.Count, "expected 5 v 5");
                    RoundResult r = default;
                    // Match-flow emulation: same combatants list every round → HP / death / position carry over;
                    // a new CombatSimulation per round resets AI state only. A wipe ends the match early.
                    for (int round = 1; round <= rounds; round++)
                    {
                    var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                        probe, hold, hold, tuning);

                    int n = all.Count;
                    var prevPos = new SimVec2[n];
                    var windup = new int[n];
                    var prevTarget = new HeroCombatant[n];
                    var targetPrevPos = new SimVec2[n];
                    int tick = 0;
                    int chargeTicks = Mathf.RoundToInt(ChargeSeconds / TickInterval);
                    bool ended;
                    do
                    {
                        for (int i = 0; i < n; i++)
                        {
                            prevPos[i] = all[i].Position;
                            HeroCombatant t0 = all[i].CurrentTarget;
                            targetPrevPos[i] = t0 != null ? t0.Position : default;
                        }
                        probe.Started.Clear();
                        probe.Hits.Clear();
                        ended = sim.Tick();
                        tick++;

                        // Reaction lock emulation REMOVED (combat-baseline §5 implemented, 2026-11-09): the sim now
                        // holds every Reaction lock until the target dies (L2) natively, for both teams, so the
                        // Lock / LockAllTeams variant flags no longer change anything (L1 "until hit" is no longer
                        // reproducible — it was rejected in measurement anyway).

                        for (int i = 0; i < n; i++)
                        {
                            HeroCombatant c = all[i];
                            if (!c.IsAlive) continue;

                            if (probe.Started.Contains(c)) windup[i] = windupTicks;
                            if (windup[i] > 0) { c.Position = prevPos[i]; windup[i]--; }
                            else if (v.Charge && tick <= chargeTicks && c.TeamId == meleeTeam
                                     && (c.ClassId == "Warrior" || c.ClassId == "Rogue"))
                                c.Position = prevPos[i] + (c.Position - prevPos[i]) * ChargeMul;

                            HeroCombatant tg = c.CurrentTarget;
                            if (tg != null && c.Role.Position == PositionBehavior.Retreat)
                            {
                                if (SimVec2.SqrDistance(c.Position, tg.Position) > SimVec2.SqrDistance(prevPos[i], tg.Position))
                                    c.Position = prevPos[i] + (c.Position - prevPos[i]) * BackpedalMul;
                            }
                            c.Position = new SimVec2(Mathf.Clamp(c.Position.X, -ArenaHalfX, ArenaHalfX),
                                Mathf.Clamp(c.Position.Y, -ArenaHalfY, ArenaHalfY));
                        }

                        // Classify AFTER every hero's emulated correction (targets' final positions known).
                        for (int i = 0; i < n; i++)
                        {
                            HeroCombatant c = all[i];
                            if (!c.IsAlive || c.TeamId != meleeTeam) continue;
                            ClassAgg agg = c.ClassId == "Warrior" ? war : c.ClassId == "Rogue" ? rog : null;
                            if (agg == null) continue;

                            agg.Ticks += 1f;
                            HeroCombatant tg = c.CurrentTarget;
                            if (prevTarget[i] != null && tg != null && !ReferenceEquals(prevTarget[i], tg)) agg.Switches += 1f;
                            prevTarget[i] = tg;
                            agg.States[Classify(c, tg, prevPos[i], targetPrevPos[i], windup[i] > 0 || probe.Started.Contains(c))] += 1f;
                        }
                    } while (!ended);

                    r = sim.Result;
                    dur += r.ElapsedSeconds;
                    if (r.Reason == RoundEndReason.TeamWiped) break;
                    }
                    foreach (HeroCombatant c in all)
                    {
                        if (c.TeamId != meleeTeam || !probe.Attacks.TryGetValue(c, out int k)) continue;
                        if (c.ClassId == "Warrior") war.Attacks += k;
                        else if (c.ClassId == "Rogue") rog.Attacks += k;
                    }
                    float mHp = meleeTeam == 0 ? r.Team0SurvivingHp : r.Team1SurvivingHp;
                    float rHp = meleeTeam == 0 ? r.Team1SurvivingHp : r.Team0SurvivingHp;
                    if (r.WinningTeam == meleeTeam) wins += 1f;
                    else if (r.WinningTeam < 0) wins += 0.5f;
                    margin += 100f * (mHp / maxM - rHp / maxR);
                    runs++;
                }
            }

            if (detail != null)
            {
                AppendDetail(detail, v.Name, "전사", war, runs);
                AppendDetail(detail, v.Name, "도적", rog, runs);
            }

            float aliveSec = (war.Ticks + rog.Ticks) * TickInterval;
            float aps = aliveSec > 0f ? (war.Attacks + rog.Attacks) / aliveSec : 0f;
            return $"| {v.Name} | {100f * wins / runs:0}% | {margin / runs:+0;-0}%p | {Pct(war.States[SInRange], war.Ticks)} | {Pct(rog.States[SInRange], rog.Ticks)} | {aps:0.00} | {dur / runs:0.0}초 |";
        }

        private static int Classify(HeroCombatant c, HeroCombatant tg, SimVec2 prev, SimVec2 tgPrev, bool planted)
        {
            if (tg == null || !tg.IsAlive) return SOther;
            float range = c.Stats.AttackRange;
            if (SimVec2.SqrDistance(c.Position, tg.Position) <= range * range) return SInRange;
            if (planted) return SPlanted;
            if (c.SkillApproachTarget != null) return SSkillApproach;

            SimVec2 d = c.Position - prev;
            float len = Mathf.Sqrt(d.X * d.X + d.Y * d.Y);
            if (len < 1e-3f) return SIdle;

            SimVec2 to = tg.Position - prev;
            float toLen = Mathf.Sqrt(to.X * to.X + to.Y * to.Y);
            float cos = toLen > 1e-3f ? (d.X * to.X + d.Y * to.Y) / (len * toLen) : 1f;
            if (cos >= TowardCos)
            {
                bool fleeing = SimVec2.SqrDistance(tg.Position, prev) > SimVec2.SqrDistance(tgPrev, prev) + 1e-2f;
                return fleeing ? SApproachFleeing : SApproach;
            }
            if (c.Role.Position == PositionBehavior.HoldLine) return SProtect;
            if (c.Role.Position == PositionBehavior.Flank) return SFlank;
            return SOther;
        }

        private static void AppendDetail(StringBuilder sb, string variant, string cls, ClassAgg a, int runs)
        {
            var row = new StringBuilder($"| {variant} | {cls} |");
            for (int s = 0; s < StateCount; s++) row.Append($" {Pct(a.States[s], a.Ticks)} |");
            row.Append($" {a.Switches / runs / 2f:0.0} |"); // 2 heroes per class in the melee team
            sb.AppendLine(row.ToString());
        }

        private static string Pct(float part, float whole) => whole > 0f ? $"{100f * part / whole:0}%" : "-";

        // ── Match length (2026-11-09): global HP multiplier so even matches span 2–3 rounds while an
        //    overwhelming side can still wipe in round 1. Report: Logs/cli/match-length.md. ─────────────
        private const int LengthSeeds = 150;
        private static readonly float[] GlobalHp = { 1f, 2f, 3f, 4f, 5f, 6f };

        [Test, Timeout(3600000)]
        public void RunMatchLength()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            float hold = CombatTuning.Resolve(data).EngageHoldMul; // team-tactics §6 (old Balanced stance value)

            // Current provisional rule set: bounds + plant + backpedal (emulated), L2 lock on both teams,
            // speed table, melee attack ×1.5 (TODO provisional range tax).
            var v = new Variant { Name = "base", Lock = LockUntilDeath, LockAllTeams = true, SpeedTable = true, MeleeAtk = 1.5f };
            var matchups = new (string name, int[] a, int[] b, float boost)[]
            {
                ("대등: 원거리 혼성 미러", Ranged, Ranged, 1f),
                ("대등: 근접 중심 미러", Melee, Melee, 1f),
                ("근접 중심 vs 원거리 혼성", Melee, Ranged, 1f),
                ("근접 중심 vs 궁수만 5", Melee, AllArcher, 1f),
                ("우세: 원거리 혼성 미러, A팀 HP·공격 ×1.2", Ranged, Ranged, 1.2f),
                ("압도: 원거리 혼성 미러, A팀 HP·공격 ×1.5", Ranged, Ranged, 1.5f),
                ("압도: 근접 중심 미러, A팀 HP·공격 ×1.5", Melee, Melee, 1.5f),
            };

            var sb = new StringBuilder();
            sb.AppendLine("# 경기 길이 실험 (HP 일괄 배율)");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {LengthSeeds}개 × 양쪽 진영 = 칸당 {LengthSeeds * 2}판. 3라운드(각 {RoundLength:0}초), HP·위치 이월, 전멸 시 즉시 종료. 3라운드 시간 종료 시 남은 HP 합으로 승패.");
            sb.AppendLine($"- 규칙: 맵 경계, 공격·스킬 후 {WindupSeconds}초 정지, 뒷걸음질 ×{BackpedalMul}, 복수 고정 L2(양 팀), 이속 표, 근접 공격력 ×1.5 (모두 잠정).");
            sb.AppendLine("- HP 배율은 양 팀 모든 영웅에 적용. 우세·압도 = A팀 영웅 전원의 HP와 공격력에 배율.");
            sb.AppendLine();

            foreach (var m in matchups)
            {
                sb.AppendLine($"## {m.name}");
                sb.AppendLine();
                sb.AppendLine("| HP 배율 | 1R 전멸 | 2R 전멸 | 3R 전멸 | 3R 시간 종료 | A팀 승률 | 평균 길이 |");
                sb.AppendLine("|---|---|---|---|---|---|---|");
                foreach (float hp in GlobalHp)
                {
                    var ends = new float[4];
                    float aWins = 0f, secs = 0f;
                    int runs = 0;
                    for (int aTeam = 0; aTeam <= 1; aTeam++)
                    {
                        for (int seed = 1; seed <= LengthSeeds; seed++)
                        {
                            var all = new List<HeroCombatant>(10);
                            AddTeam(all, data, skills, m.a, aTeam, hp, v, false);
                            AddTeam(all, data, skills, m.b, 1 - aTeam, hp, v, false);
                            Assert.AreEqual(10, all.Count, "expected 5 v 5");
                            if (m.boost != 1f)
                            {
                                foreach (HeroCombatant c in all)
                                {
                                    if (c.TeamId != aTeam) continue;
                                    CombatStats s = c.Stats;
                                    c.Stats = new CombatStats(s.MaxHp * m.boost, s.Attack * m.boost, s.Defense, s.MoveSpeed,
                                        s.AttackRange, s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown, s.ProjectileSpeed);
                                    c.CurrentHp = c.Stats.MaxHp;
                                }
                            }

                            RoundResult r = PlayMatch(all, seed, 3, v, tuning, hold, out int played, out float t);
                            bool wiped = r.Reason == RoundEndReason.TeamWiped;
                            ends[wiped ? played - 1 : 3] += 1f;
                            if (r.WinningTeam == aTeam) aWins += 1f;
                            else if (r.WinningTeam < 0) aWins += 0.5f;
                            secs += t;
                            runs++;
                        }
                    }
                    sb.AppendLine($"| ×{hp:0} | {Pct(ends[0], runs)} | {Pct(ends[1], runs)} | {Pct(ends[2], runs)} | {Pct(ends[3], runs)} | {Pct(aWins, runs)} | {secs / runs:0}초 |");
                }
                sb.AppendLine();
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "match-length.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] match-length report written: {path}");
        }

        // ── Skill impact (2026-11-09): does HP ×6 dilute skills? Compares HP ×1 vs ×6 (skill power ×1/×2/×3)
        //    on skill share of damage, per-hit size, and skills-on vs skills-off win rate. Report:
        //    Logs/cli/skill-impact.md. ────────────────────────────────────────────────────────────────────
        private static readonly (float hp, float power)[] SkillConfigs = { (1f, 1f), (6f, 1f), (6f, 2f), (6f, 3f) };

        [Test, Timeout(3600000)]
        public void RunSkillImpact()
        {
            var v = new Variant { Name = "base", Lock = LockUntilDeath, LockAllTeams = true, SpeedTable = true, MeleeAtk = 1.5f };
            var sb = new StringBuilder();
            sb.AppendLine("# 스킬 계수 영향 실험");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {LengthSeeds}개 × 양쪽 진영 = 칸당 {LengthSeeds * 2}판. 3라운드, 이월, 전멸 종료. 규칙은 경기 길이 실험과 같음(근접 공격력 ×1.5 포함).");
            sb.AppendLine("- 스킬 계수 = Damage·Heal·Shield·DoT 효과의 Power(와 BonusPower)에 곱함. StatMod·Taunt는 그대로.");
            sb.AppendLine("- 스킬 피해 비중 = (스킬 피해 + DoT) / 전체 피해. 힐·보호막 = 전체 피해 대비. 1타 크기 = 스킬 피해 1회가 표적 최대 HP의 몇 %인지.");
            sb.AppendLine("- 스킬 유무 승률 = 같은 편성 미러에서 A팀만 스킬 있음, B팀은 스킬 없음. 50%에서 멀수록 스킬이 판을 좌우.");
            sb.AppendLine();

            var matchups = new (string name, int[] a, int[] b)[]
            {
                ("원거리 혼성 미러", Ranged, Ranged),
                ("근접 중심 미러", Melee, Melee),
                ("근접 중심 vs 원거리 혼성", Melee, Ranged),
                ("근접 중심 vs 궁수만 5", Melee, AllArcher),
            };

            foreach (var m in matchups)
            {
                bool mirror = ReferenceEquals(m.a, m.b);
                sb.AppendLine($"## {m.name}");
                sb.AppendLine();
                sb.AppendLine("| HP / 스킬 계수 | 스킬 피해 비중 | 힐 | 보호막 흡수 | 스킬 1타 (최대 HP %) | 시전/판 | A팀 승률 | 평균 길이 | " +
                    (mirror ? "스킬 유무 승률 |" : "-|"));
                sb.AppendLine("|---|---|---|---|---|---|---|---|---|");
                foreach ((float hp, float power) in SkillConfigs)
                {
                    var data = new BundledJsonProvider();
                    data.LoadAll();
                    Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
                    ScaleSkillPower(data, power);
                    SkillCatalog skills = SkillCatalog.Build(data);
                    CombatTuning tuning = CombatTuning.Resolve(data);
                    float hold = CombatTuning.Resolve(data).EngageHoldMul; // team-tactics §6 (old Balanced stance value)

                    var probe = new Probe();
                    float aWins = 0f, secs = 0f, onOffWins = 0f;
                    int runs = 0;
                    for (int aTeam = 0; aTeam <= 1; aTeam++)
                    {
                        for (int seed = 1; seed <= LengthSeeds; seed++)
                        {
                            var all = new List<HeroCombatant>(10);
                            AddTeam(all, data, skills, m.a, aTeam, hp, v, false);
                            AddTeam(all, data, skills, m.b, 1 - aTeam, hp, v, false);
                            RoundResult r = PlayMatch(all, seed, 3, v, tuning, hold, out _, out float t, probe);
                            if (r.WinningTeam == aTeam) aWins += 1f;
                            else if (r.WinningTeam < 0) aWins += 0.5f;
                            secs += t;
                            runs++;

                            if (!mirror) continue;
                            var all2 = new List<HeroCombatant>(10);
                            AddTeam(all2, data, skills, m.a, aTeam, hp, v, false);
                            AddTeam(all2, data, null, m.b, 1 - aTeam, hp, v, false); // B: no skills
                            RoundResult r2 = PlayMatch(all2, seed, 3, v, tuning, hold, out _, out _);
                            if (r2.WinningTeam == aTeam) onOffWins += 1f;
                            else if (r2.WinningTeam < 0) onOffWins += 0.5f;
                        }
                    }
                    float total = probe.BasicDmg + probe.SkillDmg + probe.DotDmg;
                    string hit = probe.SkillHits > 0 ? $"{probe.SkillHitPct / probe.SkillHits:0.0}%" : "-";
                    sb.AppendLine($"| HP ×{hp:0} / 스킬 ×{power:0} | {Pct(probe.SkillDmg + probe.DotDmg, total)} | {Pct(probe.Healed, total)} | " +
                        $"{Pct(probe.Absorbed, total)} | {hit} | {(float)probe.Casts / runs:0} | {Pct(aWins, runs)} | {secs / runs:0}초 | " +
                        (mirror ? $"{Pct(onOffWins, runs)} |" : "- |"));
                }
                sb.AppendLine();
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "skill-impact.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] skill-impact report written: {path}");
        }

        /// <summary>Multiplies Damage/Heal/Shield/DoT Power (and BonusPower) on this provider's own rows.</summary>
        private static void ScaleSkillPower(IGameDataProvider data, float k)
        {
            if (k == 1f) return;
            foreach (SkillData row in data.GetRows<SkillData>())
            {
                if (Scaled(row.E1_Type)) { row.E1_Power *= k; row.E1_BonusPower *= k; }
                if (Scaled(row.E2_Type)) { row.E2_Power *= k; row.E2_BonusPower *= k; }
            }
        }

        private static bool Scaled(string type) =>
            type == "Damage" || type == "Heal" || type == "Shield" || type == "DoT";

        // ── Hit-stun (2026-11-10, user request): a struck hero stops moving briefly so the hit reaction does not
        //    slide. Emulated between ticks on the native sim (restore position while stunned; refresh, no stack).
        //    Report: Logs/cli/hit-stun.md. ────────────────────────────────────────────────────────────────────
        //    NOTE (2026-11-10, combat-baseline §12 implemented): the sim now applies the H7 stun (ranged 0.1 / melee
        //    0.25, restart) NATIVELY. Every H-rule below therefore STACKS ON TOP of the native stun — "H0" is now the
        //    native H7, not "no stun". Use RunBaselineCheck (no emulation) for the §12.6 re-measure.
        private sealed class StunRule
        {
            public string Name;
            public float Seconds;          // 0 = off
            public bool MeleeSourceOnly;   // only hits from Warrior/Rogue attackers stun
            public bool BasicOnly;         // only basic attacks (not skills) stun
            public float RangedSeconds;    // > 0 = separate duration for hits from non-melee attackers (Seconds = melee)
            public bool NoRefresh;         // true = a hit while already stunned does nothing
        }

        [Test, Timeout(3600000)]
        public void RunHitStun()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            float hold = CombatTuning.Resolve(data).EngageHoldMul; // team-tactics §6 (old Balanced stance value)
            var plain = new Variant { Name = "native" };

            var rules = new[]
            {
                // 2026-11-10 user comparison: H1 vs H4 vs H6 (H2/H3/H5 measured earlier, kept out to save time).
                new StunRule { Name = "H0 경직 없음 (현재)" },
                // 2026-11-10 (2nd): ranged 0.1 / melee 0.25, and "re-hit restarts the stun (+ replays the anim)"
                // vs "no refresh while stunned".
                new StunRule { Name = "H4 근접 공격만 0.3초 (갱신)", Seconds = 0.3f, MeleeSourceOnly = true },
                new StunRule { Name = "H4n 근접 공격만 0.3초 (갱신 없음)", Seconds = 0.3f, MeleeSourceOnly = true, NoRefresh = true },
                new StunRule { Name = "H7 원거리 0.1초 / 근접 0.25초 (갱신)", Seconds = 0.25f, RangedSeconds = 0.1f },
                new StunRule { Name = "H7n 원거리 0.1초 / 근접 0.25초 (갱신 없음)", Seconds = 0.25f, RangedSeconds = 0.1f, NoRefresh = true },
            };
            var matchups = new (string name, int[] a, int[] b, float boost)[]
            {
                ("근접 중심(A) vs 원거리 혼성", Melee, Ranged, 1f),
                ("근접 중심(A) vs 궁수만 5", Melee, AllArcher, 1f),
                ("대등: 원거리 혼성 미러", Ranged, Ranged, 1f),
                ("대등: 근접 중심 미러", Melee, Melee, 1f),
                ("압도: 원거리 혼성 미러, A팀 ×1.5", Ranged, Ranged, 1.5f),
            };

            var sb = new StringBuilder();
            sb.AppendLine("# 피격 경직 실험 (실제 구현 위에 경직만 흉내)");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {LengthSeeds}개 × 양쪽 진영 = 칸당 {LengthSeeds * 2}판. 3라운드, 이월, 전멸 종료. CSV 값·sim 규칙 그대로.");
            sb.AppendLine("- 경직 = 회피하지 않은 피격 순간부터 N초 이동 없음(위치 되돌림). 다시 맞으면 시간 갱신(누적 아님). DoT는 경직 없음. 공격·표적 판단은 그대로.");
            sb.AppendLine("- 정지 시간 = 살아 있는 시간 중 경직으로 멈춘 비율.");
            sb.AppendLine();

            foreach (var m in matchups)
            {
                sb.AppendLine($"## {m.name}");
                sb.AppendLine();
                sb.AppendLine("| 경직 규칙 | 1R 전멸 | 2R 전멸 | 3R 도달 | A팀 승률 | 평균 길이 | A 근접 정지 시간 | B 원거리 정지 시간 |");
                sb.AppendLine("|---|---|---|---|---|---|---|---|");
                foreach (StunRule rule in rules)
                {
                    int stunTicks = Mathf.RoundToInt(rule.Seconds / TickInterval);
                    int rangedStunTicks = Mathf.RoundToInt(rule.RangedSeconds / TickInterval);
                    var ends = new float[4];
                    float aWins = 0f, secs = 0f, aMeleeStun = 0f, aMeleeAlive = 0f, bRangedStun = 0f, bRangedAlive = 0f;
                    int runs = 0;
                    for (int aTeam = 0; aTeam <= 1; aTeam++)
                    {
                        for (int seed = 1; seed <= LengthSeeds; seed++)
                        {
                            var all = new List<HeroCombatant>(10);
                            AddTeam(all, data, skills, m.a, aTeam, 1f, plain, false);
                            AddTeam(all, data, skills, m.b, 1 - aTeam, 1f, plain, false);
                            if (m.boost != 1f)
                            {
                                foreach (HeroCombatant c in all)
                                {
                                    if (c.TeamId != aTeam) continue;
                                    CombatStats s = c.Stats;
                                    c.Stats = new CombatStats(s.MaxHp * m.boost, s.Attack * m.boost, s.Defense, s.MoveSpeed,
                                        s.AttackRange, s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown, s.ProjectileSpeed);
                                    c.CurrentHp = c.Stats.MaxHp;
                                }
                            }
                            int n = all.Count;
                            var index = new Dictionary<HeroCombatant, int>(n);
                            for (int i = 0; i < n; i++) index[all[i]] = i;
                            var probe = new Probe();
                            RoundResult r = default;
                            int played = 0;
                            for (int round = 1; round <= 3; round++)
                            {
                                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                                    probe, hold, hold, tuning);
                                var prevPos = new SimVec2[n];
                                var stun = new int[n];
                                bool ended;
                                do
                                {
                                    for (int i = 0; i < n; i++) prevPos[i] = all[i].Position;
                                    probe.Struck.Clear();
                                    ended = sim.Tick();
                                    if (stunTicks > 0)
                                    {
                                        foreach ((HeroCombatant src, HeroCombatant tgt, bool basic) in probe.Struck)
                                        {
                                            bool meleeSrc = src.ClassId == "Warrior" || src.ClassId == "Rogue";
                                            if (rule.MeleeSourceOnly && !meleeSrc) continue;
                                            if (rule.BasicOnly && !basic) continue;
                                            int t = meleeSrc || rule.RangedSeconds <= 0f ? stunTicks : rangedStunTicks;
                                            int k = index[tgt];
                                            if (rule.NoRefresh) { if (stun[k] == 0) stun[k] = t; }  // ignore hits while stunned
                                            else if (t > stun[k]) stun[k] = t;  // restart (anim replays); never shortens, never stacks
                                        }
                                    }
                                    for (int i = 0; i < n; i++)
                                    {
                                        HeroCombatant c = all[i];
                                        if (!c.IsAlive) continue;
                                        bool meleeCls = c.ClassId == "Warrior" || c.ClassId == "Rogue";
                                        bool stunned = stun[i] > 0;
                                        if (stunned) { c.Position = prevPos[i]; stun[i]--; }
                                        if (c.TeamId == aTeam && meleeCls) { aMeleeAlive++; if (stunned) aMeleeStun++; }
                                        if (c.TeamId != aTeam && !meleeCls) { bRangedAlive++; if (stunned) bRangedStun++; }
                                    }
                                } while (!ended);
                                r = sim.Result;
                                played = round;
                                secs += r.ElapsedSeconds;
                                if (r.Reason == RoundEndReason.TeamWiped) break;
                            }
                            ends[r.Reason == RoundEndReason.TeamWiped ? played - 1 : 3] += 1f;
                            if (r.WinningTeam == aTeam) aWins += 1f;
                            else if (r.WinningTeam < 0) aWins += 0.5f;
                            runs++;
                        }
                    }
                    sb.AppendLine($"| {rule.Name} | {Pct(ends[0], runs)} | {Pct(ends[1], runs)} | {Pct(ends[2] + ends[3], runs)} | " +
                        $"{Pct(aWins, runs)} | {secs / runs:0}초 | {Pct(aMeleeStun, aMeleeAlive)} | {Pct(bRangedStun, bRangedAlive)} |");
                }
                sb.AppendLine();
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "hit-stun.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] hit-stun report written: {path}");
        }

        // ── Move-lock length (2026-11-10, user request): attack clips run ~1.0–1.6 s but the lock is 0.4 s, so heroes
        //    slide during the attack follow-through. Native sim (hit stun included), only the lock constant changes.
        //    Report: Logs/cli/move-lock.md. ─────────────────────────────────────────────────────────────────────
        private static readonly float[] MoveLocks = { 0.4f, 0.6f, 0.8f, 1.0f };

        [Test, Timeout(3600000)]
        public void RunMoveLockLength()
        {
            var matchups = new (string name, int[] a, int[] b, float boost)[]
            {
                ("근접 중심(A) vs 원거리 혼성", Melee, Ranged, 1f),
                ("근접 중심(A) vs 궁수만 5", Melee, AllArcher, 1f),
                ("대등: 원거리 혼성 미러", Ranged, Ranged, 1f),
                ("대등: 근접 중심 미러", Melee, Melee, 1f),
                ("압도: 원거리 혼성 미러, A팀 HP·공격 ×1.5", Ranged, Ranged, 1.5f),
            };
            var plain = new Variant { Name = "native" };
            var sb = new StringBuilder();
            sb.AppendLine("# 이동 잠금 길이 실험 (실제 구현, 잠금 상수만 변경)");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {LengthSeeds}개 × 양쪽 진영 = 칸당 {LengthSeeds * 2}판. 3라운드, 이월, 전멸 종료. 피격 경직 포함 현재 규칙 그대로.");
            sb.AppendLine("- 참고 모션 길이(30fps): 전사 1.0~1.07초, 도적 1.17~1.6초, 궁수 1.33초, 마법사 0.93초, 힐러 0.67~0.93초. 평타 쿨다운 1.0초.");
            sb.AppendLine();

            foreach (var m in matchups)
            {
                sb.AppendLine($"## {m.name}");
                sb.AppendLine();
                sb.AppendLine("| 이동 잠금 | 1R 전멸 | 2R 전멸 | 3R 도달 | A팀 승률 | 평균 길이 |");
                sb.AppendLine("|---|---|---|---|---|---|");
                foreach (float lockSec in MoveLocks)
                {
                    var data = new BundledJsonProvider();
                    data.LoadAll();
                    Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
                    foreach (ConstantData row in data.GetRows<ConstantData>())
                        if (row.Key == "Combat_Action_MoveLock_Seconds") row.FloatValue = lockSec;
                    SkillCatalog skills = SkillCatalog.Build(data);
                    CombatTuning tuning = CombatTuning.Resolve(data);
                    Assert.AreEqual(lockSec, tuning.ActionMoveLockSeconds, 1e-6f, "override applied");
                    float hold = CombatTuning.Resolve(data).EngageHoldMul; // team-tactics §6 (old Balanced stance value)

                    var ends = new float[4];
                    float aWins = 0f, secs = 0f;
                    int runs = 0;
                    for (int aTeam = 0; aTeam <= 1; aTeam++)
                    {
                        for (int seed = 1; seed <= LengthSeeds; seed++)
                        {
                            var all = new List<HeroCombatant>(10);
                            AddTeam(all, data, skills, m.a, aTeam, 1f, plain, false);
                            AddTeam(all, data, skills, m.b, 1 - aTeam, 1f, plain, false);
                            if (m.boost != 1f)
                            {
                                foreach (HeroCombatant c in all)
                                {
                                    if (c.TeamId != aTeam) continue;
                                    CombatStats s = c.Stats;
                                    c.Stats = new CombatStats(s.MaxHp * m.boost, s.Attack * m.boost, s.Defense, s.MoveSpeed,
                                        s.AttackRange, s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown, s.ProjectileSpeed);
                                    c.CurrentHp = c.Stats.MaxHp;
                                }
                            }
                            RoundResult r = default;
                            int played = 0;
                            for (int round = 1; round <= 3; round++)
                            {
                                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                                    null, hold, hold, tuning);
                                while (!sim.Tick()) { }
                                r = sim.Result;
                                played = round;
                                secs += r.ElapsedSeconds;
                                if (r.Reason == RoundEndReason.TeamWiped) break;
                            }
                            ends[r.Reason == RoundEndReason.TeamWiped ? played - 1 : 3] += 1f;
                            if (r.WinningTeam == aTeam) aWins += 1f;
                            else if (r.WinningTeam < 0) aWins += 0.5f;
                            runs++;
                        }
                    }
                    sb.AppendLine($"| {lockSec:0.0}초 | {Pct(ends[0], runs)} | {Pct(ends[1], runs)} | {Pct(ends[2] + ends[3], runs)} | {Pct(aWins, runs)} | {secs / runs:0}초 |");
                }
                sb.AppendLine();
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "move-lock.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] move-lock report written: {path}");
        }

        // ── combat-baseline §8.3 re-measure (2026-11-09): the rules are native now and the CSV holds the new
        //    values, so this runs the plain sim (no emulation, no stat overrides) and compares with spec §0.4.
        //    Report: Logs/cli/baseline-check.md. ─────────────────────────────────────────────────────────────
        //    2026-11-10: also the §12.6 hit-stun re-measure (stun is native now) — the two melee-vs-ranged rows
        //    compare against the §12.3 adopted row (58% / 31%, ±6%p); mirror/overwhelm rows against §0.4.
        [Test, Timeout(3600000)]
        public void RunBaselineCheck()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");
            SkillCatalog skills = SkillCatalog.Build(data);
            CombatTuning tuning = CombatTuning.Resolve(data);
            float hold = CombatTuning.Resolve(data).EngageHoldMul; // team-tactics §6 (old Balanced stance value)
            var plain = new Variant { Name = "native" };

            var matchups = new (string name, int[] a, int[] b, float boost, string expected)[]
            {
                ("근접 중심(A) vs 원거리 혼성", Melee, Ranged, 1f, "A 승률 67% (§13.2 잠금 0.6)"),
                ("근접 중심(A) vs 궁수만 5", Melee, AllArcher, 1f, "A 승률 41% (§13.2 잠금 0.6)"),
                ("대등: 원거리 혼성 미러", Ranged, Ranged, 1f, "1R 0%, 2R 89%, 3R 11%"),
                ("대등: 근접 중심 미러", Melee, Melee, 1f, "1R 0%, 2R 90%, 3R 10%"),
                ("압도: 원거리 혼성 미러, A팀 HP·공격 ×1.5", Ranged, Ranged, 1.5f, "1R 97%"),
                ("압도: 근접 중심 미러, A팀 HP·공격 ×1.5", Melee, Melee, 1.5f, "1R 100%"),
            };

            var sb = new StringBuilder();
            sb.AppendLine("# combat-baseline §8.3 재측정 (실제 구현, 흉내 없음)");
            sb.AppendLine();
            sb.AppendLine($"- 시드 {LengthSeeds}개 × 양쪽 진영 = 칸당 {LengthSeeds * 2}판. 3라운드, 이월, 전멸 종료. CSV 값·sim 규칙 그대로.");
            sb.AppendLine();
            sb.AppendLine("| 대전 | 1R 전멸 | 2R 전멸 | 3R 전멸 | 3R 시간 종료 | A팀 승률 | 평균 길이 | spec §0.4 기대 |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|");
            foreach (var m in matchups)
            {
                var ends = new float[4];
                float aWins = 0f, secs = 0f;
                int runs = 0;
                for (int aTeam = 0; aTeam <= 1; aTeam++)
                {
                    for (int seed = 1; seed <= LengthSeeds; seed++)
                    {
                        var all = new List<HeroCombatant>(10);
                        AddTeam(all, data, skills, m.a, aTeam, 1f, plain, false);
                        AddTeam(all, data, skills, m.b, 1 - aTeam, 1f, plain, false);
                        Assert.AreEqual(10, all.Count, "expected 5 v 5");
                        if (m.boost != 1f)
                        {
                            foreach (HeroCombatant c in all)
                            {
                                if (c.TeamId != aTeam) continue;
                                CombatStats s = c.Stats;
                                c.Stats = new CombatStats(s.MaxHp * m.boost, s.Attack * m.boost, s.Defense, s.MoveSpeed,
                                    s.AttackRange, s.EvadeChance, s.CritChance, s.CritMultiplier, s.AttackCooldown, s.ProjectileSpeed);
                                c.CurrentHp = c.Stats.MaxHp;
                            }
                        }

                        RoundResult r = default;
                        int played = 0;
                        for (int round = 1; round <= 3; round++)
                        {
                            var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                                null, hold, hold, tuning);
                            while (!sim.Tick()) { }
                            r = sim.Result;
                            played = round;
                            secs += r.ElapsedSeconds;
                            if (r.Reason == RoundEndReason.TeamWiped) break;
                        }
                        ends[r.Reason == RoundEndReason.TeamWiped ? played - 1 : 3] += 1f;
                        if (r.WinningTeam == aTeam) aWins += 1f;
                        else if (r.WinningTeam < 0) aWins += 0.5f;
                        runs++;
                    }
                }
                sb.AppendLine($"| {m.name} | {Pct(ends[0], runs)} | {Pct(ends[1], runs)} | {Pct(ends[2], runs)} | {Pct(ends[3], runs)} | {Pct(aWins, runs)} | {secs / runs:0}초 | {m.expected} |");
            }

            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cli"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "baseline-check.md");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[Experiment] baseline-check report written: {path}");
        }

        /// <summary>Plays up to <paramref name="rounds"/> rounds with the between-tick emulation (lock, plant,
        /// backpedal, bounds). Returns the last round's result; <paramref name="played"/> = rounds played.</summary>
        private static RoundResult PlayMatch(List<HeroCombatant> all, int seed, int rounds, Variant v,
            CombatTuning tuning, float hold, out int played, out float seconds, Probe probe = null)
        {
            int windupTicks = Mathf.RoundToInt(WindupSeconds / TickInterval);
            int n = all.Count;
            probe = probe ?? new Probe();
            RoundResult r = default;
            played = 0;
            seconds = 0f;
            for (int round = 1; round <= rounds; round++)
            {
                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength,
                    probe, hold, hold, tuning);
                var prevPos = new SimVec2[n];
                var windup = new int[n];
                bool ended;
                do
                {
                    for (int i = 0; i < n; i++) prevPos[i] = all[i].Position;
                    probe.Started.Clear();
                    probe.Hits.Clear();
                    ended = sim.Tick();

                    // Reaction lock emulation removed — the sim holds the lock until death natively
                    // (combat-baseline §5, 2026-11-09); v.Lock is now a no-op.

                    for (int i = 0; i < n; i++)
                    {
                        HeroCombatant c = all[i];
                        if (!c.IsAlive) continue;
                        if (probe.Started.Contains(c)) windup[i] = windupTicks;
                        if (windup[i] > 0) { c.Position = prevPos[i]; windup[i]--; }
                        HeroCombatant tg = c.CurrentTarget;
                        if (tg != null && c.Role.Position == PositionBehavior.Retreat
                            && SimVec2.SqrDistance(c.Position, tg.Position) > SimVec2.SqrDistance(prevPos[i], tg.Position))
                            c.Position = prevPos[i] + (c.Position - prevPos[i]) * BackpedalMul;
                        c.Position = new SimVec2(Mathf.Clamp(c.Position.X, -ArenaHalfX, ArenaHalfX),
                            Mathf.Clamp(c.Position.Y, -ArenaHalfY, ArenaHalfY));
                    }
                } while (!ended);

                r = sim.Result;
                played = round;
                seconds += r.ElapsedSeconds;
                if (r.Reason == RoundEndReason.TeamWiped) break;
            }
            return r;
        }

        private static float AddTeam(List<HeroCombatant> all, IGameDataProvider data, SkillCatalog skills, int[] ids,
            int team, float hp, Variant v, bool isMelee)
        {
            float max = 0f;
            for (int i = 0; i < ids.Length; i++)
            {
                float lx = Layout[i].x - v.StartShift;
                float x = team == 0 ? -lx : lx;
                HeroCombatant c = CombatantFactory.CreateFromCharacter(data, ids[i], $"T{team}_{i}", team,
                    new SimVec2(x, Layout[i].y), skills);
                bool speedOverride = v.SpeedTable && ProposedSpeed.ContainsKey(ids[i]);
                bool meleeClass = c.ClassId == "Warrior" || c.ClassId == "Rogue";
                {
                    CombatStats s = c.Stats;
                    float spd = speedOverride ? ProposedSpeed[ids[i]] : s.MoveSpeed;
                    float atk = s.Attack * (meleeClass ? v.MeleeAtk : v.RangedAtk);
                    float cd = s.AttackCooldown * (meleeClass ? v.MeleeCooldown : 1f);
                    float mhp = s.MaxHp * hp * (meleeClass ? v.MeleeHp : 1f);
                    float def = s.Defense * (meleeClass ? v.MeleeDef : 1f);
                    c.Stats = new CombatStats(mhp, atk, def, spd, s.AttackRange,
                        s.EvadeChance, s.CritChance, s.CritMultiplier, cd, s.ProjectileSpeed);
                    c.CurrentHp = c.Stats.MaxHp;
                }
                if (isMelee)
                {
                    HeroRoleAssignment r = c.Role;
                    PositionBehavior pos = r.Position;
                    if (v.WarriorAdvance && c.ClassId == "Warrior") pos = PositionBehavior.Advance;
                    if (v.RogueAdvance && c.ClassId == "Rogue") pos = PositionBehavior.Advance;
                    ReactionPattern rea = v.NoReaction ? ReactionPattern.None : r.Reaction;
                    TargetPriority tgt = v.AllNearest && (c.ClassId == "Warrior" || c.ClassId == "Rogue")
                        ? TargetPriority.Nearest : r.Target;
                    c.Role = new HeroRoleAssignment(pos, tgt, rea);
                }
                max += c.Stats.MaxHp;
                all.Add(c);
            }
            return max;
        }
    }
}
