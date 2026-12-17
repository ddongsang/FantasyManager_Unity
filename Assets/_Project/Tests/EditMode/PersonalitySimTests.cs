using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using FantasyManager.Combat;
using FantasyManager.Data;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// hero-roster §12.9 R5b — personality in the deterministic sim: the stat pair at assembly, the 8 tactics × ◎/△ at
    /// their existing sites, the allele-count tier boundaries, m = 1 / no catalog bit-identity, the bounds (§12.8), the
    /// order with OpTacticAmplify (§12.1.4) and determinism. Rows mirror the shipped §12.1 table; tier rows = §12.1.3.
    /// </summary>
    public class PersonalitySimTests
    {
        private const float Eps = 1e-5f;
        private static readonly TeamTacticTuning T = TeamTacticTuning.Default;

        // ── fixtures ───────────────────────────────────────────────────────

        private const int Aggressive = 1, Careful = 2, Calm = 3, Defensive = 4, Balanced = 5, Impulsive = 6, Coward = 7;

        private static PersonalityAlleleData Row(int id, string boost, string reduced, float hp = 1f, float atk = 1f,
            float def = 1f, float spd = 1f) => new PersonalityAlleleData
        {
            Id = id, AlleleName = "P" + id, Dominance = "Dominant",
            HpMul = hp, AttackMul = atk, DefenseMul = def, SpeedMul = spd,
            BoostTactics = Split(boost), ReducedTactics = Split(reduced), Description = "d",
        };

        private static string[] Split(string s) => string.IsNullOrEmpty(s) ? Array.Empty<string>() : s.Split('|');

        private static PersonalityAlleleData[] ShippedRows() => new[]
        {
            Row(Aggressive, "OpeningBurst|AllIn", "Phalanx|Preserve", atk: 1.08f, def: 0.92f),
            Row(Careful, "Skirmish|FocusFire|Preserve", "ForcedMarch", atk: 0.92f, def: 1.08f),
            Row(Calm, "FocusFire|LastStand", "OpeningBurst", atk: 1.08f, spd: 0.92f),
            Row(Defensive, "Phalanx|LastStand", "ForcedMarch", hp: 1.08f, spd: 0.92f),
            Row(Balanced, "", ""),
            Row(Impulsive, "ForcedMarch|OpeningBurst", "Phalanx|FocusFire", hp: 0.92f, spd: 1.08f),
            Row(Coward, "Skirmish|Preserve", "AllIn|LastStand", atk: 0.92f, spd: 1.08f),
        };

        private static PersonalityTierData Tier(int id, int min, float boost, float reduce, float shift) =>
            new PersonalityTierData { Id = id, MinCount = min, Name = "T" + id, BoostMul = boost, ReduceMul = reduce, PreserveShift = shift };

        private static PersonalityTierData[] ShippedTiers() => new[]
        {
            Tier(1, 1, 1.3f, 0.7f, 0.12f),
            Tier(2, 4, 1.5f, 0.5f, 0.15f),
            Tier(3, 8, 1.7f, 0.3f, 0.18f),
        };

        private static PersonalityCatalog Catalog() => PersonalityCatalog.FromRows(ShippedRows(), ShippedTiers());

        private static HeroCombatant With(HeroCombatant c, int personalityId, int count = 2, PersonalityCatalog cat = null)
        {
            c.PersonalityId = personalityId;
            c.Personality = (cat ?? Catalog()).CreateProfile(personalityId, count, c.HeroId);
            Assert.IsNotNull(c.Personality, "fixture: profile expected");
            return c;
        }

        private static TacticSide Side(MoveTactic move = MoveTactic.None, OpTactic op = OpTactic.None,
            HeroCombatant leader = null) => new TacticSide(move, op, leader);

        private static float Mul(HeroCombatant a, HeroCombatant t, TacticSide atk, TacticSide tgt, List<HeroCombatant> all,
            TacticDamageKind kind = TacticDamageKind.BasicAttack) =>
            TeamTacticRules.DamageMul(a, t, kind, in atk, in tgt, all, in T);

        private static List<HeroCombatant> Units(params HeroCombatant[] u) => new List<HeroCombatant>(u);

        private static void RunTicks(CombatSimulation sim, int n)
        {
            for (int i = 0; i < n; i++) sim.Tick();
        }

        // ── assembly (CombatantFactory) ──────────────────────────────────

        private static FakeGameData FactoryData() => new FakeGameData()
            .Add(new CharacterData { Id = 7, DisplayName = "c", BaseHP = 1000, BaseAttack = 100, BaseDefense = 50,
                BaseSpeed = 200, ClassId = "Archer", Grade = "N", InitialPersonalityId = Coward })
            .Add(new HeroClassData { Id = 3, ClassId = "Archer", DisplayName = "궁수", BaseAttackRange = 700f,
                BaseClassId = "Archer", TierLevel = 1 })
            .Add(ShippedRows())
            .Add(ShippedTiers())
            .SetConstant("Combat_BasicAttack_Cooldown_Seconds", 1f);

        private static HeroInfo Hero(int personality, int count)
        {
            var hero = new HeroInfo { HeroId = "h1" };
            hero.Genetic.CharacterId = 7;
            hero.Genetic.ExpressedPersonality = personality;
            if (count > 0) hero.Genetic.PersonalityPool.AddAllele(personality, count);
            return hero;
        }

        [Test]
        public void Factory_StatPair_AppliedOnce_CurrentHpIsScaledMax()
        {
            FakeGameData data = FactoryData();
            var cat = PersonalityCatalog.Build(data);

            HeroCombatant c = CombatantFactory.Create(data, Hero(Defensive, 4), 0, new SimVec2(0f, 0f), null, null, cat);
            Assert.AreEqual((float)(1000f * 1.08f), c.Stats.MaxHp, "HP × 1.08");
            Assert.AreEqual(c.Stats.MaxHp, c.CurrentHp, "CurrentHp = the scaled MaxHp");
            Assert.AreEqual(100f, c.Stats.Attack);
            Assert.AreEqual(50f, c.Stats.Defense);
            Assert.AreEqual((float)(200f * 0.92f), c.Stats.MoveSpeed, "speed × 0.92");
            Assert.AreEqual(4, c.Personality.AlleleCount);
            Assert.AreEqual(4, c.Personality.Tier.MinCount, "count 4 → 뚜렷함");

            HeroCombatant a = CombatantFactory.Create(data, Hero(Aggressive, 2), 0, new SimVec2(0f, 0f), null, null, cat);
            Assert.AreEqual((float)(100f * 1.08f), a.Stats.Attack);
            Assert.AreEqual((float)(50f * 0.92f), a.Stats.Defense);
        }

        [Test]
        public void Factory_NoCatalog_BalancedAndUnknown_StatsUntouched()
        {
            FakeGameData data = FactoryData();
            HeroCombatant none = CombatantFactory.Create(data, Hero(Defensive, 4), 0, new SimVec2(0f, 0f));
            Assert.IsNull(none.Personality, "no catalog → no profile");
            Assert.AreEqual(1000f, none.Stats.MaxHp);
            Assert.AreEqual(200f, none.Stats.MoveSpeed);

            var cat = PersonalityCatalog.Build(data);
            HeroCombatant bal = CombatantFactory.Create(data, Hero(Balanced, 2), 0, new SimVec2(0f, 0f), null, null, cat);
            Assert.IsNotNull(bal.Personality);
            Assert.AreEqual(none.Stats.MaxHp, bal.Stats.MaxHp);
            Assert.AreEqual(none.Stats.Attack, bal.Stats.Attack);
            Assert.AreEqual(none.Stats.Defense, bal.Stats.Defense);
            Assert.AreEqual(none.Stats.MoveSpeed, bal.Stats.MoveSpeed);

            HeroCombatant zero = CombatantFactory.Create(data, Hero(0, 0), 0, new SimVec2(0f, 0f), null, null, cat);
            Assert.IsNull(zero.Personality, "PersonalityId 0 → no effect, silent");

            LogAssert.Expect(LogType.Warning, new Regex("personality Id=99 not in PersonalityDominanceTable"));
            HeroCombatant unknown = CombatantFactory.Create(data, Hero(99, 2), 0, new SimVec2(0f, 0f), null, null, cat);
            Assert.IsNull(unknown.Personality, "unknown Id → no effect");
            Assert.AreEqual(1000f, unknown.Stats.MaxHp);
        }

        [Test]
        public void Factory_Mirror_InitialPersonality_CountsAsTwo()
        {
            FakeGameData data = FactoryData();
            HeroCombatant m = CombatantFactory.CreateFromCharacter(data, 7, "m1", 1, new SimVec2(0f, 0f), null, null,
                PersonalityCatalog.Build(data));
            Assert.AreEqual(Coward, m.Personality.PersonalityId);
            Assert.AreEqual(PersonalityRules.MirrorAlleleCount, m.Personality.AlleleCount);
            Assert.AreEqual(1, m.Personality.Tier.MinCount, "mirror = 옅음");
            Assert.AreEqual((float)(100f * 0.92f), m.Stats.Attack);
            Assert.AreEqual((float)(200f * 1.08f), m.Stats.MoveSpeed);
        }

        [Test]
        public void Catalog_BadStatMultiplier_ReplacedByOne_WarnOnce()
        {
            LogAssert.Expect(LogType.Warning, new Regex("personality Id=9 has a stat multiplier"));
            var cat = PersonalityCatalog.FromRows(new[] { Row(9, "", "", atk: 0f, def: float.NaN) }, ShippedTiers());
            PersonalityProfile p1 = cat.CreateProfile(9, 2, "a");
            PersonalityProfile p2 = cat.CreateProfile(9, 2, "b");
            Assert.AreEqual(1f, p1.AttackMul);
            Assert.AreEqual(1f, p2.DefenseMul);
            LogAssert.NoUnexpectedReceived();
        }

        // ── tier boundaries (§12.1.3) ────────────────────────────────────

        [TestCase(0, 1, 1.3f, 0.7f)]
        [TestCase(1, 1, 1.3f, 0.7f)]
        [TestCase(2, 1, 1.3f, 0.7f)]
        [TestCase(3, 1, 1.3f, 0.7f)]
        [TestCase(4, 4, 1.5f, 0.5f)]
        [TestCase(7, 4, 1.5f, 0.5f)]
        [TestCase(8, 8, 1.7f, 0.3f)]
        [TestCase(20, 8, 1.7f, 0.3f)]
        public void Tier_ByAlleleCount(int count, int minCount, float boost, float reduce)
        {
            PersonalityProfile p = Catalog().CreateProfile(Coward, count, "h");
            Assert.AreEqual(minCount, p.Tier.MinCount);
            Assert.AreEqual(boost, p.OpMul(OpTactic.Preserve), "◎");
            Assert.AreEqual(reduce, p.OpMul(OpTactic.AllIn), "△");
            Assert.AreEqual(1f, p.OpMul(OpTactic.FocusFire), "normal");
            Assert.AreEqual(1f, p.MoveMul(MoveTactic.None));
            Assert.AreEqual(1f, p.OpMul(OpTactic.None));
        }

        [Test]
        public void Tier_NoTierRows_StatsOnly_EveryMIsOne()
        {
            PersonalityProfile p = PersonalityCatalog.FromRows(ShippedRows(), null).CreateProfile(Coward, 2, "h");
            Assert.IsNull(p.Tier);
            Assert.AreEqual(1f, p.OpMul(OpTactic.Preserve));
            Assert.IsFalse(p.ShiftsPreserve);
            Assert.AreEqual(0.92f, p.AttackMul);
        }

        // ── 기동 slot (ApplyMoveSlot) ────────────────────────────────────

        [Test]
        public void ForcedMarch_RatioCappedBeforePersonality_BoostMayExceedCap()
        {
            HeroCombatant fast = With(Unit("f", 0, 0f, moveSpeed: 100f), Impulsive);         // ◎ 1.3
            HeroCombatant slow = With(Unit("s", 0, 0f, moveSpeed: 100f), Careful);           // △ 0.7
            HeroCombatant deep = With(Unit("d", 0, 0f, moveSpeed: 100f), Impulsive, 8);      // ◎ 1.7
            foreach (HeroCombatant c in new[] { fast, slow, deep })
                TeamTacticRules.ApplyMoveSlot(c, MoveTactic.ForcedMarch, 200f, in T, 0.6f, 0.6f); // raw 2 → cap 1.25

            Assert.AreEqual(1.325f, fast.TacticMoveMul, Eps);
            Assert.AreEqual(fast.TacticMoveMul, fast.TacticSkillCdMul, "speed AND skill cooldown");
            Assert.AreEqual(1.175f, slow.TacticMoveMul, Eps);
            Assert.AreEqual(1.425f, deep.TacticMoveMul, Eps, "◎ exceeds the 1.25 cap");

            HeroCombatant fastest = With(Unit("x", 0, 0f, moveSpeed: 200f), Impulsive);
            TeamTacticRules.ApplyMoveSlot(fastest, MoveTactic.ForcedMarch, 200f, in T, 0.6f, 0.6f);
            Assert.AreEqual(1f, fastest.TacticMoveMul, "ratio 1 → nothing to scale");
        }

        [Test]
        public void Skirmish_DifferencesFromBase_FloorAndCap_MeleeUnaffected()
        {
            HeroCombatant r = With(Unit("r", 0, 0f, projectileSpeed: 1000f), Careful);          // ◎ 1.3
            TeamTacticRules.ApplyMoveSlot(r, MoveTactic.Skirmish, 0f, in T, 0.6f, 0.6f);
            Assert.AreEqual(0.34f, r.TacticMoveLockSeconds, Eps, "0.6 + (0.4 − 0.6) × 1.3");
            Assert.AreEqual(0.99f, r.TacticBackpedalMul, Eps, "0.6 + (0.9 − 0.6) × 1.3");
            Assert.AreEqual(1.13f, r.TacticAttackCdMul, Eps, "1 + 0.1 × 1.3");

            HeroCombatant deep = With(Unit("d", 0, 0f, projectileSpeed: 1000f), Careful, 8);    // ◎ 1.7
            TeamTacticRules.ApplyMoveSlot(deep, MoveTactic.Skirmish, 0f, in T, 0.6f, 0.6f);
            Assert.AreEqual(1f, deep.TacticBackpedalMul, "cap 1 (0.6 + 0.3 × 1.7 = 1.11)");

            HeroCombatant floor = With(Unit("f", 0, 0f, projectileSpeed: 1000f), Careful, 8);
            TeamTacticRules.ApplyMoveSlot(floor, MoveTactic.Skirmish, 0f, in T, 1f, 0.6f);
            Assert.AreEqual(0f, floor.TacticMoveLockSeconds, "floor 0 (1 + (0.4 − 1) × 1.7 < 0)");

            HeroCombatant melee = With(Unit("m", 0, 0f), Careful);
            TeamTacticRules.ApplyMoveSlot(melee, MoveTactic.Skirmish, 0f, in T, 0.6f, 0.6f);
            Assert.AreEqual(-1f, melee.TacticMoveLockSeconds, "melee: no Skirmish at all");
            Assert.AreEqual(-1f, melee.TacticBackpedalMul);
            Assert.AreEqual(1f, melee.TacticAttackCdMul);
        }

        [Test]
        public void Phalanx_MoveAndTaken_ScaledByTargetM()
        {
            HeroCombatant d = With(Unit("d", 0, 0f), Defensive);   // ◎ 1.3
            TeamTacticRules.ApplyMoveSlot(d, MoveTactic.Phalanx, 0f, in T, 0.6f, 0.6f);
            Assert.AreEqual(0.805f, d.TacticMoveMul, Eps, "−15% × 1.3 = −19.5% (§12.7 #5)");

            HeroCombatant a = Unit("a", 1, 100f);
            var all = Units(d, a, Unit("x", 0, 10f), Unit("y", 0, -10f));
            Assert.AreEqual(0.896f, Mul(a, d, Side(), Side(MoveTactic.Phalanx), all), Eps, "−8% × 1.3 = −10.4%");
            var alone = Units(d, a);
            Assert.AreEqual(1.091f, Mul(a, d, Side(), Side(MoveTactic.Phalanx), alone), Eps, "+7% × 1.3");

            HeroCombatant agg = With(Unit("g", 0, 0f), Aggressive); // △ 0.7
            Assert.AreEqual(1.049f, Mul(a, agg, Side(), Side(MoveTactic.Phalanx), Units(agg, a)), Eps, "+7% × 0.7");
        }

        // ── damage terms (§12.3: given = attacker's m, taken = target's m) ─────

        [Test]
        public void AllIn_GivenByAttackersM()
        {
            HeroCombatant t = Unit("t", 1, 100f);
            HeroCombatant boost = With(Unit("b", 0, 0f), Aggressive), reduce = With(Unit("r", 0, 0f), Coward);
            var all = Units(boost, reduce, t);
            foreach (TacticDamageKind k in new[] { TacticDamageKind.BasicAttack, TacticDamageKind.Skill, TacticDamageKind.DoT })
            {
                Assert.AreEqual(1.195f, Mul(boost, t, Side(op: OpTactic.AllIn), Side(), all, k), Eps, k.ToString());
                Assert.AreEqual(1.105f, Mul(reduce, t, Side(op: OpTactic.AllIn), Side(), all, k), Eps, k.ToString());
            }
            HeroCombatant plain = Unit("p", 0, 0f);
            Assert.AreEqual(1f, Mul(plain, boost, Side(), Side(op: OpTactic.AllIn), Units(plain, boost)),
                "the TARGET's AllIn personality adds nothing");
        }

        [Test]
        public void LastStand_GivenAndTaken_Scaled()
        {
            HeroCombatant calm = With(Unit("c", 0, 0f), Calm);          // ◎ 1.3
            HeroCombatant t = Unit("t", 1, 100f);
            var all = Units(calm, t, Unit("d1", 0, -500f, currentHp: 0f), Unit("d2", 0, -600f, currentHp: 0f));
            Assert.AreEqual(1.182f, Mul(calm, t, Side(op: OpTactic.LastStand), Side(), all), Eps, "+0.14 × 1.3");

            HeroCombatant e = Unit("e", 1, 100f);
            Assert.AreEqual(1.104f, Mul(e, calm, Side(), Side(op: OpTactic.LastStand), Units(calm, e)), Eps, "+8% × 1.3");
            HeroCombatant coward = With(Unit("w", 0, 0f), Coward);      // △ 0.7
            Assert.AreEqual(1.056f, Mul(e, coward, Side(), Side(op: OpTactic.LastStand), Units(coward, e)), Eps, "+8% × 0.7");
        }

        [Test]
        public void FocusFire_BonusScaled_LeaderTakenNeverScaled()
        {
            HeroCombatant leader = With(Unit("L", 0, -10f), Careful);   // ◎ FocusFire — its own taken cost stays +20%
            HeroCombatant a = With(Unit("a", 0, 0f), Careful);          // ◎ 1.3
            HeroCombatant imp = With(Unit("i", 0, 0f), Impulsive);      // △ 0.7
            HeroCombatant t = Unit("t", 1, 100f);
            leader.CurrentTarget = t;
            var all = Units(leader, a, imp, t);
            TacticSide focus = Side(op: OpTactic.FocusFire, leader: leader);
            Assert.AreEqual(1.13f, Mul(a, t, focus, Side(), all), Eps);
            Assert.AreEqual(1.07f, Mul(imp, t, focus, Side(), all), Eps);
            Assert.AreEqual(1f, Mul(a, t, focus, Side(), all, TacticDamageKind.DoT), "never for DoT");

            HeroCombatant e = Unit("e", 1, 100f);
            Assert.AreEqual(TeamTacticRules.TakenFactor(T.FocusFireLeaderTaken),
                Mul(e, leader, Side(), Side(op: OpTactic.FocusFire, leader: leader), Units(leader, e)),
                "leader's +20% is never scaled");
        }

        [Test]
        public void Preserve_ReturnTaken_ScaledByTargetM()
        {
            HeroCombatant c = With(Unit("c", 0, 0f), Coward);           // ◎ 1.3
            c.RetreatReturned = true;
            HeroCombatant e = Unit("e", 1, 100f);
            Assert.AreEqual(1.13f, Mul(e, c, Side(), Side(op: OpTactic.Preserve), Units(c, e)), Eps, "§12.7 #3: +13%");
        }

        [Test]
        public void StatusIconHelpers_EqualTheSimTerms()
        {
            HeroCombatant a = With(Unit("a", 0, 0f), Aggressive);
            HeroCombatant d = With(Unit("d", 0, 0f), Defensive);
            HeroCombatant e = Unit("e", 1, 100f);
            var all = Units(a, d, e);
            TacticSide allIn = Side(op: OpTactic.AllIn);
            Assert.AreEqual(Mul(a, e, allIn, Side(), all), (float)(1f + TeamTacticRules.GivenTeamSum(a, in allIn, all, in T)));
            TacticSide phalanx = Side(MoveTactic.Phalanx);
            Assert.AreEqual(Mul(e, d, Side(), phalanx, all), TeamTacticRules.TakenProduct(d, in phalanx, all, in T));
        }

        // ── sim sites ────────────────────────────────────────────────────

        [Test]
        public void OpeningBurst_BothPhasesScaled_PerHero()
        {
            HeroCombatant agg = With(Unit("A", 0, 0f, range: 1f), Aggressive); // ◎ 1.3
            HeroCombatant calm = With(Unit("C", 0, 0f, range: 1f), Calm);      // △ 0.7
            HeroCombatant plain = Unit("P", 0, 0f, range: 1f);
            var burst = new TeamTactics(MoveTactic.None, OpTactic.OpeningBurst);
            CombatSimulation sim = TacticSim(Units(agg, calm, plain, Unit("E", 1, 3000f, range: 1f)), burst, TeamTactics.None);

            Assert.AreEqual(1.26f, agg.TacticPhaseMoveMul, Eps);
            Assert.AreEqual(0.74f, agg.TacticPhaseAttackCdMul, Eps);
            Assert.AreEqual(1.14f, calm.TacticPhaseMoveMul, Eps);
            Assert.AreEqual(T.BurstMoveSpeedMul, plain.TacticPhaseMoveMul, "m = 1 → the plain value");

            RunTicks(sim, 5);
            Assert.AreEqual(1.26f, agg.TacticPhaseMoveMul, Eps, "tick-start refresh keeps the scaled value");

            RunTicks(sim, 465); // tick 470 starts ≈ 15.63 s — tired phase
            Assert.AreEqual(0.87f, agg.TacticPhaseMoveMul, Eps, "1 − 0.1 × 1.3");
            Assert.AreEqual(1.195f, agg.TacticPhaseAttackCdMul, Eps, "1 + 0.15 × 1.3");
            Assert.AreEqual(T.TiredAttackCooldownMul, plain.TacticPhaseAttackCdMul);
        }

        [Test]
        public void AllIn_Payment_ScaledByM_FloorUnchanged()
        {
            HeroCombatant agg = With(Unit("A", 0, 0f, maxHp: 1000f, range: 1f), Aggressive);  // ◎ 1.3
            HeroCombatant cow = With(Unit("W", 0, 0f, maxHp: 1000f, range: 1f), Coward);      // △ 0.7
            HeroCombatant low = With(Unit("L", 0, 0f, maxHp: 1000f, currentHp: 50f, range: 1f), Aggressive);
            TacticSim(Units(agg, cow, low, Unit("E", 1, 3000f, range: 1f)),
                new TeamTactics(MoveTactic.None, OpTactic.AllIn), TeamTactics.None);
            Assert.AreEqual(TeamTacticRules.AllInPaidHp(1000f, 1000f, (float)(0.1f * 1.3f)), agg.CurrentHp);
            Assert.AreEqual(870f, agg.CurrentHp, 1e-3f);
            Assert.AreEqual(930f, cow.CurrentHp, 1e-3f);
            Assert.AreEqual(1f, low.CurrentHp, "the 1 HP floor is unchanged");
        }

        // Preserve threshold: 0.4 ± shift. Two teammates so the simultaneous-retreat cap allows one.
        private static bool Retreats(int personality, int count, float hpFrac, TeamTactics tactics = default,
            HeroCombatant leader = null)
        {
            HeroCombatant h = Unit("H", 0, 0f, maxHp: 1000f, currentHp: 1000f * hpFrac, range: 1f);
            if (personality != 0) With(h, personality, count);
            HeroCombatant ally = leader ?? Unit("L", 0, -50f, range: 1f);
            TeamTactics t = tactics.Op == OpTactic.None ? new TeamTactics(MoveTactic.None, OpTactic.Preserve) : tactics;
            CombatSimulation sim = TacticSim(Units(h, ally, Unit("E", 1, 3000f, range: 1f)), t, TeamTactics.None);
            sim.Tick();
            return h.RetreatUsed;
        }

        [Test]
        public void Preserve_Threshold_ShiftByTier()
        {
            Assert.IsFalse(Retreats(0, 0, 0.5f), "baseline 40%");
            Assert.IsTrue(Retreats(Coward, 2, 0.5f), "◎ 옅음: 52% (§12.7 #3)");
            Assert.IsFalse(Retreats(Coward, 2, 0.55f));
            Assert.IsTrue(Retreats(Coward, 8, 0.55f), "◎ 아주 뚜렷함: 58% (§12.7 #4)");
            Assert.IsTrue(Retreats(0, 0, 0.35f), "baseline retreats at 35%");
            Assert.IsFalse(Retreats(Aggressive, 2, 0.35f), "△ 옅음: 28%");
            Assert.IsTrue(Retreats(Aggressive, 2, 0.28f), "boundary inclusive at the shifted threshold");
        }

        // ── order with OpTacticAmplify (§12.1.4) ─────────────────────────

        private static LeaderTraitDef Amplify() => new LeaderTraitDef(9, LeaderEffectType.OpTacticAmplify, 1.5f, 0.5f, 0f);

        [Test]
        public void Amplify_Preserve_ShiftAddedToLeadersThreshold()
        {
            HeroCombatant leader = Unit("L", 0, -50f, range: 1f);
            leader.LeaderTrait = Amplify();
            var t = new TeamTactics(MoveTactic.None, OpTactic.Preserve, "L");
            Assert.IsFalse(Retreats(0, 0, 0.6f, t, leader), "P2 alone = 50%");

            HeroCombatant leader2 = Unit("L", 0, -50f, range: 1f);
            leader2.LeaderTrait = Amplify();
            Assert.IsTrue(Retreats(Coward, 2, 0.6f, t, leader2), "P2 0.5 + 0.12 = 62%");

            HeroCombatant leader3 = Unit("L", 0, -50f, range: 1f);
            leader3.LeaderTrait = Amplify();
            Assert.IsFalse(Retreats(Coward, 2, 0.63f, t, leader3));
        }

        [Test]
        public void Amplify_OpeningBurst_AmplifiesThePersonalityResult()
        {
            HeroCombatant leader = Unit("L", 0, 0f, range: 1f);
            leader.LeaderTrait = Amplify();
            HeroCombatant agg = With(Unit("A", 0, 0f, range: 1f), Aggressive); // ◎ 1.3
            var burst = new TeamTactics(MoveTactic.None, OpTactic.OpeningBurst, "L");
            CombatSimulation sim = TacticSim(Units(leader, agg, Unit("E", 1, 3000f, range: 1f)), burst, TeamTactics.None);

            float mv = LeaderRules.AmplifiedPhaseMul(PersonalityRules.ScaleFactor(T.BurstMoveSpeedMul, 1.3f, out _), 1.5f);
            float cd = LeaderRules.AmplifiedPhaseMul(PersonalityRules.ScaleFactor(T.BurstAttackCooldownMul, 1.3f, out _), 1.5f);
            Assert.AreEqual(mv, agg.TacticPhaseMoveMul, "personality first, then amplify (ctor step 9)");
            Assert.AreEqual(cd, agg.TacticPhaseAttackCdMul);
            Assert.AreEqual(1.39f, mv, Eps);
            Assert.AreEqual(0.61f, cd, Eps);
            Assert.AreEqual(LeaderRules.AmplifiedPhaseMul(T.BurstMoveSpeedMul, 1.5f), leader.TacticPhaseMoveMul, "m = 1 hero");

            RunTicks(sim, 3);
            Assert.AreEqual(mv, agg.TacticPhaseMoveMul, "tick-start refresh, same order");
        }

        [Test]
        public void Amplify_FocusFire_ShareOfThePersonalityScaledBonus()
        {
            HeroCombatant leader = Unit("L", 0, -10f);
            leader.LeaderTrait = Amplify();
            HeroCombatant a = With(Unit("a", 0, 0f), Careful); // ◎ 1.3
            HeroCombatant t = Unit("t", 1, 100f);
            leader.CurrentTarget = t;
            var all = Units(leader, a, t);
            TacticSide focus = Side(op: OpTactic.FocusFire, leader: leader);
            var lead = new LeaderSide(leader, leader.LeaderTrait);
            LeaderSide none = default;
            float mul = TeamTacticRules.DamageMul(a, t, TacticDamageKind.BasicAttack, in focus, Side(), in lead, in none, 0f,
                all, in T, out DamageTerms terms);
            float bonus = PersonalityRules.ScaleTerm(T.FocusFireBonus, 1.3f);
            Assert.AreEqual(bonus, terms.FocusBonus);
            Assert.AreEqual(LeaderRules.OpAmplifyTerm(bonus, 1.5f), terms.LeaderGiven, "amplify share of the scaled term");
            Assert.AreEqual(1.195f, mul, Eps, "0.13 + 0.065");

            TacticSide allIn = Side(op: OpTactic.AllIn);
            HeroCombatant agg = With(Unit("g", 0, 0f), Aggressive);
            Assert.AreEqual(0.2925f, TeamTacticRules.GivenTeamSum(agg, in allIn, in lead, 0f, Units(leader, agg, t), in T),
                Eps, "status-icon given sum: AllIn 0.195 + amplify share 0.0975");
        }

        // ── bit identity / determinism ───────────────────────────────────

        private static string Bits(float f) => BitConverter.SingleToInt32Bits(f).ToString();

        private static List<HeroCombatant> Fighters(Func<HeroCombatant, HeroCombatant> decorate)
        {
            var list = new List<HeroCombatant>();
            for (int i = 0; i < 3; i++)
            {
                list.Add(decorate(Unit("A" + i, 0, -300f, y: i * 120f, maxHp: 3000f, attack: 120f, defense: 10f,
                    moveSpeed: 150f + i * 20f, range: i == 0 ? 120f : 600f, cooldown: 1f, evade: 5f, crit: 10f,
                    projectileSpeed: i == 0 ? 0f : 1500f, role: new HeroRoleAssignment(PositionBehavior.HoldLine,
                        TargetPriority.Nearest, ReactionPattern.Independent))));
                list.Add(decorate(Unit("B" + i, 1, 300f, y: i * 120f, maxHp: 3000f, attack: 120f, defense: 10f,
                    moveSpeed: 150f + i * 20f, range: i == 0 ? 120f : 600f, cooldown: 1f, evade: 5f, crit: 10f,
                    projectileSpeed: i == 0 ? 0f : 1500f, role: new HeroRoleAssignment(PositionBehavior.HoldLine,
                        TargetPriority.Nearest, ReactionPattern.Independent))));
            }
            return list;
        }

        private static string RunFingerprint(List<HeroCombatant> units, TeamTactics t0, TeamTactics t1, int seed)
        {
            CombatSimulation sim = TacticSim(units, t0, t1, seed: seed, roundLength: 30f);
            int guard = 0;
            while (!sim.Tick() && ++guard < 2000) { }
            var sb = new StringBuilder();
            sb.Append(sim.Result.Reason).Append(';').Append(sim.Result.TickCount).Append(';');
            foreach (HeroCombatant c in units)
            {
                sb.Append(c.HeroId).Append(':').Append(Bits(c.CurrentHp)).Append(',').Append(Bits(c.Position.X))
                    .Append(',').Append(Bits(c.Position.Y)).Append(';');
            }
            return sb.ToString();
        }

        [Test]
        public void NoCatalog_Equals_BalancedProfile_BitIdentical_EveryTacticPair()
        {
            PersonalityCatalog cat = Catalog();
            foreach (MoveTactic move in Enum.GetValues(typeof(MoveTactic)))
            {
                foreach (OpTactic op in Enum.GetValues(typeof(OpTactic)))
                {
                    var t0 = new TeamTactics(move, op, "A1");
                    var t1 = new TeamTactics(move, op, "B1");
                    string plain = RunFingerprint(Fighters(c => c), t0, t1, 7);
                    string balanced = RunFingerprint(Fighters(c => With(c, Balanced, 2, cat)), t0, t1, 7);
                    Assert.AreEqual(plain, balanced, $"{move}/{op}: Balanced (every m = 1) must be bit-identical");
                }
            }
        }

        [Test]
        public void Determinism_SameSeedTwice_WithPersonalities()
        {
            PersonalityCatalog cat = Catalog();
            int[] ids = { Aggressive, Careful, Calm, Defensive, Impulsive, Coward };
            foreach (MoveTactic move in new[] { MoveTactic.ForcedMarch, MoveTactic.Skirmish, MoveTactic.Phalanx })
            {
                foreach (OpTactic op in new[] { OpTactic.FocusFire, OpTactic.OpeningBurst, OpTactic.Preserve, OpTactic.AllIn,
                             OpTactic.LastStand })
                {
                    int n = 0;
                    Func<HeroCombatant, HeroCombatant> deco = c => With(c, ids[n++ % ids.Length], 4, cat);
                    var t0 = new TeamTactics(move, op, "A1");
                    var t1 = new TeamTactics(move, op, "B1");
                    n = 0;
                    string first = RunFingerprint(Fighters(deco), t0, t1, 11);
                    n = 0;
                    string second = RunFingerprint(Fighters(deco), t0, t1, 11);
                    Assert.AreEqual(first, second, $"{move}/{op}");
                }
            }
        }

        // ── bounds (§12.8) ───────────────────────────────────────────────

        [Test]
        public void ScaledFactorAtOrBelowZero_IsOne_WarnOncePerHeroSite()
        {
            // BoostMul 8 (the validator rejects nothing above 1 for BoostMul) → Phalanx move 1 − 0.15 × 8 < 0.
            var cat = PersonalityCatalog.FromRows(ShippedRows(), new[] { Tier(1, 1, 8f, 0.5f, 0.1f) });
            HeroCombatant d = With(Unit("d", 0, 0f), Defensive, 2, cat);
            LogAssert.Expect(LogType.Warning, new Regex("hero 'd'.*PhalanxMove"));
            TeamTacticRules.ApplyMoveSlot(d, MoveTactic.Phalanx, 0f, in T, 0.6f, 0.6f);
            Assert.AreEqual(1f, d.TacticMoveMul);
            TeamTacticRules.ApplyMoveSlot(d, MoveTactic.Phalanx, 0f, in T, 0.6f, 0.6f);
            Assert.AreEqual(1f, d.TacticMoveMul);
            LogAssert.NoUnexpectedReceived();
        }
    }
}
