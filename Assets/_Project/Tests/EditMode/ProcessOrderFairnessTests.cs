using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using NUnit.Framework;
using static FantasyManager.Tests.EditMode.CombatAiTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-sim-core §6.8 — side fairness: the per-round tie coin (CombatRng.TieFirstTeam), TeamSlot assignment,
    /// the equal-speed processing order (tieFirstTeam across teams, TeamSlot inside a team — never HeroId), the shared
    /// hero-pick tie-break, and the key contract: swapping sides (with the coin flipped and a mirrored layout) gives
    /// exactly the mirrored result, independent of the HeroId schemes.
    /// </summary>
    public class ProcessOrderFairnessTests
    {
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;
        private const int MaxRounds = 3;

        private static CombatSimulation Sim(List<HeroCombatant> units, int tieFirstTeam) =>
            new CombatSimulation(units, CombatRng.ForRound(1, 0), TickInterval, RoundLength, null, 1f, 1f,
                CombatTuning.Default, TeamTactics.None, TeamTactics.None, TeamTacticTuning.Default, tieFirstTeam);

        private static HeroCombatant U(string id, int team, float x = 0f, float y = 0f, float moveSpeed = 100f) =>
            Combatant(id, team, new SimVec2(x, y), Stats(moveSpeed: moveSpeed, attackRange: 0f));

        // ── TieFirstTeam ─────────────────────────────────────────────────

        [Test]
        public void TieFirstTeam_IsDeterministic_ZeroOrOne_AndFlipsEveryRound()
        {
            for (int seed = -50; seed <= 50; seed++)
            {
                for (int round = 0; round < 4; round++)
                {
                    int a = CombatRng.TieFirstTeam(seed, round);
                    Assert.AreEqual(a, CombatRng.TieFirstTeam(seed, round), "deterministic");
                    Assert.IsTrue(a == 0 || a == 1, $"seed {seed} round {round}: {a}");
                    Assert.AreEqual(1 - a, CombatRng.TieFirstTeam(seed, round + 1), $"seed {seed}: round {round} vs {round + 1}");
                }
            }
        }

        [Test]
        public void TieFirstTeam_RoundZero_IsFairOverTenThousandSeeds()
        {
            const int n = 10000;
            int ones = 0;
            for (int seed = 0; seed < n; seed++) ones += CombatRng.TieFirstTeam(seed, 0);
            double share = (double)ones / n;
            Assert.That(share, Is.InRange(0.49, 0.51), $"share of 1 = {share:P2}");
        }

        [Test]
        public void TieFirstTeam_DoesNotTouchTheRoundStream()
        {
            CombatRng a = CombatRng.ForRound(77, 1);
            CombatRng b = CombatRng.ForRound(77, 1);
            CombatRng.TieFirstTeam(77, 1);
            for (int i = 0; i < 8; i++) Assert.AreEqual(a.NextUInt(), b.NextUInt());
        }

        // ── Ctor validation ──────────────────────────────────────────────

        [TestCase(2)]
        [TestCase(-1)]
        public void Ctor_TieFirstTeamOutOfRange_Throws(int bad)
        {
            var units = new List<HeroCombatant> { U("a", 0), U("b", 1) };
            Assert.Throws<ArgumentOutOfRangeException>(() => Sim(units, bad));
        }

        // ── TeamSlot ─────────────────────────────────────────────────────

        [Test]
        public void TeamSlot_CountedPerTeam_FromInputOrder_EvenWhenInterleaved()
        {
            HeroCombatant t1a = U("t1a", 1), t0a = U("t0a", 0), t1b = U("t1b", 1), t0b = U("t0b", 0), t0c = U("t0c", 0);
            Assert.AreEqual(-1, t0a.TeamSlot, "-1 before any sim");

            Sim(new List<HeroCombatant> { t1a, t0a, t1b, t0b, t0c }, 0);

            Assert.AreEqual(0, t0a.TeamSlot);
            Assert.AreEqual(1, t0b.TeamSlot);
            Assert.AreEqual(2, t0c.TeamSlot);
            Assert.AreEqual(0, t1a.TeamSlot);
            Assert.AreEqual(1, t1b.TeamSlot);
        }

        // ── Processing order ─────────────────────────────────────────────

        [TestCase(0)]
        [TestCase(1)]
        public void Order_CrossTeamSameSpeed_FollowsTieFirstTeam_NotHeroId(int tieFirstTeam)
        {
            // HeroIds deliberately reversed vs the old ordinal rule (team 1's id sorts first).
            HeroCombatant zero = U("zzz_team0", 0, moveSpeed: 120f);
            HeroCombatant one = U("aaa_team1", 1, x: 500f, moveSpeed: 120f);
            HeroCombatant fast = U("mmm_fast", 1, x: 600f, moveSpeed: 200f);

            CombatSimulation sim = Sim(new List<HeroCombatant> { zero, one, fast }, tieFirstTeam);

            Assert.AreSame(fast, sim.Combatants[0], "speed still decides first");
            Assert.AreSame(tieFirstTeam == 0 ? zero : one, sim.Combatants[1]);
            Assert.AreSame(tieFirstTeam == 0 ? one : zero, sim.Combatants[2]);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void Order_SameTeamSameSpeed_FollowsTeamSlot_EvenWithReversedHeroIds(int tieFirstTeam)
        {
            HeroCombatant s0 = U("c", 0);
            HeroCombatant s1 = U("b", 0, y: 100f);
            HeroCombatant s2 = U("a", 0, y: 200f);
            HeroCombatant e = U("e", 1, x: 800f, moveSpeed: 50f);

            CombatSimulation sim = Sim(new List<HeroCombatant> { s0, s1, s2, e }, tieFirstTeam);

            Assert.AreSame(s0, sim.Combatants[0]);
            Assert.AreSame(s1, sim.Combatants[1]);
            Assert.AreSame(s2, sim.Combatants[2]);
            Assert.AreSame(e, sim.Combatants[3]);
        }

        // ── Hero-pick tie-break (rule 4) ─────────────────────────────────

        [Test]
        public void TieBreak_SameTeam_LowerTeamSlotWins_CrossTeam_TieFirstTeamWins()
        {
            HeroCombatant a0 = U("z", 0), a1 = U("a", 0), b0 = U("y", 1);
            Sim(new List<HeroCombatant> { a0, a1, b0 }, 0);

            Assert.IsTrue(CombatSimulation.IsTieBreakLess(a0, a1, 0), "slot 0 beats slot 1 despite the HeroId");
            Assert.IsFalse(CombatSimulation.IsTieBreakLess(a1, a0, 0));
            Assert.IsFalse(CombatSimulation.IsTieBreakLess(a0, a0, 0), "equal key never replaces the incumbent");
            Assert.IsTrue(CombatSimulation.IsTieBreakLess(a1, null, 0), "null incumbent always loses");
            Assert.IsTrue(CombatSimulation.IsTieBreakLess(a1, b0, 0));
            Assert.IsFalse(CombatSimulation.IsTieBreakLess(b0, a1, 0));
            Assert.IsTrue(CombatSimulation.IsTieBreakLess(b0, a1, 1));
        }

        [Test]
        public void NearestEnemy_EquidistantTie_PicksLowerTeamSlot_NotHeroId()
        {
            HeroCombatant self = U("self", 0);
            HeroCombatant e0 = U("zz", 1, x: 300f, y: 400f);  // slot 0, distance 500
            HeroCombatant e1 = U("aa", 1, x: 300f, y: -400f); // slot 1, distance 500, smaller HeroId
            CombatSimulation sim = Sim(new List<HeroCombatant> { self, e0, e1 }, 0);

            Assert.AreSame(e0, sim.NearestEnemy(self));
            Assert.AreSame(e0, sim.SelectEnemy(self, TargetSelector.LowestHP), "equal HP → slot 0");
        }

        // ── Side-swap mirror (the §6.8 contract) ─────────────────────────

        private static readonly (float x, float y)[] Layout =
            { (1000f, -400f), (900f, -200f), (1100f, 0f), (900f, 200f), (1000f, 400f) };
        private static readonly int[] Melee = { 1, 6, 4, 7, 8 };
        private static readonly int[] Ranged = { 6, 2, 3, 2, 5 };

        private BundledJsonProvider _data;
        private SkillCatalog _skills;
        private CombatTuning _tuning;
        private TeamTacticTuning _tacticTuning;

        [OneTimeSetUp]
        public void LoadData()
        {
            _data = new BundledJsonProvider();
            _data.LoadAll();
            Assert.IsTrue(_data.IsLoaded, "bundled game data failed to load");
            _skills = SkillCatalog.Build(_data);
            _tuning = CombatTuning.Resolve(_data);
            _tacticTuning = TeamTacticTuning.Resolve(_data);
        }

        // Two HeroId schemes that disagree with each other lexically and inside the team (team 0's ids sort in
        // REVERSE slot order) — the result must not depend on them.
        private static string Team0Id(int slot) => $"hero_{(char)('z' - slot)}{slot * 7919:x8}-4c1e";
        private static string Team1Id(int slot) => $"E1_{slot}";

        private sealed class SideSpec
        {
            public int[] Comp;
            public MoveTactic Move;
            public OpTactic Op;
        }

        private struct RoundSnap
        {
            public RoundEndReason Reason;
            public float Elapsed;
            public int Ticks;
            public int Winner;
            public float Team0Hp, Team1Hp;
        }

        private sealed class GameLog
        {
            public readonly List<RoundSnap> Rounds = new List<RoundSnap>();
            public readonly List<float[][]> Hp = new List<float[][]>();      // [round][team][slot]
            public readonly List<bool[][]> Alive = new List<bool[][]>();
            public int Winner;
        }

        private GameLog Play(SideSpec team0, SideSpec team1, int seed, bool flipCoin, bool team1ListedFirst)
        {
            var heroes = new HeroCombatant[2][];
            heroes[0] = Build(team0.Comp, 0);
            heroes[1] = Build(team1.Comp, 1);

            var all = new List<HeroCombatant>(10);
            int first = team1ListedFirst ? 1 : 0;
            all.AddRange(heroes[first]);
            all.AddRange(heroes[1 - first]);

            var t0 = new TeamTactics(team0.Move, team0.Op, heroes[0][0].HeroId);
            var t1 = new TeamTactics(team1.Move, team1.Op, heroes[1][0].HeroId);
            float hold = _tuning.EngageHoldMul;

            var log = new GameLog();
            for (int round = 0; round < MaxRounds; round++)
            {
                int coin = CombatRng.TieFirstTeam(seed, round);
                if (flipCoin) coin = 1 - coin;
                var sim = new CombatSimulation(all, CombatRng.ForRound(seed, round), TickInterval, RoundLength, null,
                    hold, hold, _tuning, t0, t1, _tacticTuning, coin);
                RoundResult r = sim.RunToEnd();

                log.Rounds.Add(new RoundSnap
                {
                    Reason = r.Reason, Elapsed = r.ElapsedSeconds, Ticks = r.TickCount, Winner = r.WinningTeam,
                    Team0Hp = r.Team0SurvivingHp, Team1Hp = r.Team1SurvivingHp,
                });
                var hp = new float[2][];
                var alive = new bool[2][];
                for (int t = 0; t < 2; t++)
                {
                    hp[t] = new float[heroes[t].Length];
                    alive[t] = new bool[heroes[t].Length];
                    for (int s = 0; s < heroes[t].Length; s++)
                    {
                        hp[t][s] = heroes[t][s].CurrentHp;
                        alive[t][s] = heroes[t][s].IsAlive;
                    }
                }
                log.Hp.Add(hp);
                log.Alive.Add(alive);
                log.Winner = r.WinningTeam;
                if (r.Reason == RoundEndReason.TeamWiped) break;
            }
            return log;
        }

        private HeroCombatant[] Build(int[] comp, int team)
        {
            var list = new HeroCombatant[comp.Length];
            for (int i = 0; i < comp.Length; i++)
            {
                float x = team == 0 ? -Layout[i].x : Layout[i].x;
                string id = team == 0 ? Team0Id(i) : Team1Id(i);
                list[i] = CombatantFactory.CreateFromCharacter(_data, comp[i], id, team, new SimVec2(x, Layout[i].y), _skills);
            }
            return list;
        }

        private static int Mirror(int winner) => winner < 0 ? winner : 1 - winner;

        private void AssertMirror(SideSpec x, SideSpec y, bool team1ListedFirstInB)
        {
            for (int seed = 1; seed <= 5; seed++)
            {
                GameLog a = Play(x, y, seed, flipCoin: false, team1ListedFirst: false); // X = team 0
                GameLog b = Play(y, x, seed, flipCoin: true, team1ListedFirst: team1ListedFirstInB); // X = team 1
                string ctx = $"seed {seed}";

                Assert.AreEqual(a.Rounds.Count, b.Rounds.Count, $"{ctx}: round count");
                Assert.AreEqual(Mirror(a.Winner), b.Winner, $"{ctx}: match winner swapped (or both draw)");
                for (int r = 0; r < a.Rounds.Count; r++)
                {
                    string rc = $"{ctx} round {r}";
                    RoundSnap ra = a.Rounds[r], rb = b.Rounds[r];
                    Assert.AreEqual(ra.Reason, rb.Reason, $"{rc}: end reason");
                    Assert.AreEqual(ra.Ticks, rb.Ticks, $"{rc}: tick count");
                    Assert.IsTrue(ra.Elapsed == rb.Elapsed, $"{rc}: Elapsed {ra.Elapsed:R} vs {rb.Elapsed:R}");
                    Assert.AreEqual(Mirror(ra.Winner), rb.Winner, $"{rc}: round winner swapped");
                    Assert.IsTrue(ra.Team0Hp == rb.Team1Hp && ra.Team1Hp == rb.Team0Hp,
                        $"{rc}: team HP sums A({ra.Team0Hp:R},{ra.Team1Hp:R}) B({rb.Team0Hp:R},{rb.Team1Hp:R})");
                    for (int t = 0; t < 2; t++)
                    {
                        for (int s = 0; s < a.Hp[r][t].Length; s++)
                        {
                            float ha = a.Hp[r][t][s], hb = b.Hp[r][1 - t][s];
                            Assert.IsTrue(ha == hb, $"{rc}: A team {t} slot {s} HP {ha:R} vs B team {1 - t} slot {s} HP {hb:R}");
                            Assert.AreEqual(a.Alive[r][t][s], b.Alive[r][1 - t][s], $"{rc}: alive, A team {t} slot {s}");
                        }
                    }
                }
            }
        }

        private static SideSpec Side(int[] comp, MoveTactic move = MoveTactic.None, OpTactic op = OpTactic.None) =>
            new SideSpec { Comp = comp, Move = move, Op = op };

        [Test]
        public void SideSwap_MeleeMirror_NoTactics_IsExactMirror() =>
            AssertMirror(Side(Melee), Side(Melee), team1ListedFirstInB: false);

        [Test]
        public void SideSwap_RangedMirror_NoTactics_IsExactMirror() =>
            AssertMirror(Side(Ranged), Side(Ranged), team1ListedFirstInB: false);

        [Test]
        public void SideSwap_MeleeVsRanged_NoTactics_IsExactMirror() =>
            AssertMirror(Side(Melee), Side(Ranged), team1ListedFirstInB: false);

        [Test]
        public void SideSwap_MeleeVsRanged_InputTeamOrderIrrelevant() =>
            AssertMirror(Side(Melee), Side(Ranged), team1ListedFirstInB: true);

        [Test]
        public void SideSwap_MeleeMirror_WithTactics_IsExactMirror() =>
            AssertMirror(Side(Melee, MoveTactic.ForcedMarch, OpTactic.FocusFire),
                Side(Melee, MoveTactic.Phalanx, OpTactic.FocusFire), team1ListedFirstInB: false);

        [Test]
        public void SideSwap_MeleeVsRanged_WithTactics_IsExactMirror() =>
            AssertMirror(Side(Melee, MoveTactic.ForcedMarch, OpTactic.FocusFire),
                Side(Ranged, MoveTactic.Phalanx, OpTactic.FocusFire), team1ListedFirstInB: false);

        // combat-ai §10.3 (2026-11-20) — a lone flanker sits exactly on its own axis (centroid == self), so its
        // detour side comes from the per-team on-axis rule. The enemy pair at different y (archer y=-400, healer
        // y=-200) makes "detour up" vs "detour down" matter, so a team-blind on-axis side breaks the mirror.
        private static readonly int[] LoneRogue = { 4 };
        private static readonly int[] ArcherHealer = { 2, 5 };

        [Test]
        public void SideSwap_LoneFlanker_IsExactMirror() =>
            AssertMirror(Side(LoneRogue), Side(ArcherHealer), team1ListedFirstInB: false);
    }
}
