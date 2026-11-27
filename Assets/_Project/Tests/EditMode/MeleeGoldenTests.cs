using System;
using System.Collections.Generic;
using System.Text;
using FantasyManager.Combat;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-projectile §5/§9 — melee-only golden: a melee-only match must be BIT-identical to the
    /// pre-projectile sim (HEAD 86088fb). The expected fingerprints are captured by running THIS file on
    /// the pre-projectile code, so it deliberately uses only APIs that exist there: the 9-arg CombatStats
    /// ctor (melee = no ProjectileSpeed), the back-compat CombatSimulation ctor with observer:null and
    /// hold multipliers, RunToEnd, and the HeroCombatant/TacticSlot/HeroRoleAssignment POCOs.
    ///
    /// Scenario exercises every order-sensitive path: 3v3 melee, nonzero evade/crit/defense, distinct
    /// MoveSpeeds with one tie (processing-order tie-break by HeroId), Protector/Avenger/Opportunist
    /// reactions, LowestHP/HighestHP priorities, tactic slots (→ WeightedPick draws), HoldMul != 1.
    /// The fingerprint is exact float BITS (no tolerance).
    /// </summary>
    public class MeleeGoldenTests
    {
        // internal (not private) so MapSimTests.OpenMap_BitIdentical (map-terrain §11) replays this exact scenario.
        internal const float TickInterval = 1f / 30f;
        internal const float RoundLength = 60f;
        internal const float Team0HoldMul = 0.8f;
        internal const float Team1HoldMul = 0.9f;

        // Captured on HEAD 86088fb (pre-projectile sim) with this exact file, 2026-10-27 — P1 changes stashed,
        // batchmode -testFilter MeleeGoldenTests. Melee-only fights must stay bit-identical (combat-projectile §5).
        // Never regenerate these from the current code: a mismatch means melee behaviour changed.
        // RECAPTURED 2026-11-09 for the intentional Flank side change (combat-ai §10.3, ADR 2026-11-09). Before
        // recapturing, forcing the legacy fixed-right side reproduced the 86088fb values bit-exactly, so the
        // Flank side is the only behavior delta. The same "never regenerate" rule applies from here on.
        // RECAPTURED 2026-11-09 for the intentional combat-baseline rules (move lock §2, backpedal §3, arena
        // bounds §4, Reaction lock until death §5) from the first batchmode run after the change. Unlike the Flank
        // recapture there was no legacy-equivalence check (the until-death Reaction lock has no off switch); every
        // other EditMode test passed on that run. The same "never regenerate" rule applies from here on.
        // RECAPTURED 2026-11-10 for the intentional hit stun (combat-baseline §12 — a landed hit stops the
        // target's movement 0.25 s melee / 0.1 s ranged) from the first batchmode run after the change (all other
        // EditMode tests passed; stun tuning 0 is a no-op by construction). Same "never regenerate" rule afterwards.
        private const string Placeholder = "TODO_CAPTURE_ON_FIRST_RUN";
        // RECAPTURED 2026-11-10 (first batchmode run, all other tests passed) for the intentional move lock 0.4 -> 0.6 (combat-baseline §13.2);
        // Same "never regenerate" rule afterwards.
        internal const string Expected77 =
            "reason=TeamWiped;ticks=356;a-war:0,1114781803,1103828952;b-rog:0,1113556134,1127410359;c-brd:0,-1087615315,-1032986568;d-orc:1125612438,1113754193,1104797283;e-gob:0,1103255679,1108983440;f-trl:1135100561,1131685680,-1032554603;t0=0;t1=1140064348";
        internal const string Expected1234 =
            "reason=TeamWiped;ticks=499;a-war:0,1127262195,-1059039072;b-rog:0,1122794890,1124891093;c-brd:0,1130723130,-1033105833;d-orc:0,1127204440,-1037277889;e-gob:0,1101424535,1113160822;f-trl:1104191914,1137481440,-1025469998;t0=0;t1=1104191914";
        // hit-stun era (lock 0.4) values:
        // 77:   "reason=TeamWiped;ticks=395;a-war:0,1125997196,-1047213170;b-rog:0,1117671136,1125687286;" +
        //       "c-brd:0,1125354622,-1041155738;d-orc:1134126607,1123955162,-1044906645;" +
        //       "e-gob:0,1102728415,1111545476;f-trl:1116595166,1134693883,-1028139627;t0=0;t1=1136451334"
        // 1234: "reason=TeamWiped;ticks=379;a-war:0,1124299375,1103418722;b-rog:0,1115375761,1126991743;" +
        //       "c-brd:0,1127524460,-1035032358;d-orc:1135671250,1127502713,-1035024096;" +
        //       "e-gob:0,1108862916,1114673926;f-trl:1124892522,1135680767,-1039354047;t0=0;t1=1140275079"
        // combat-baseline §2–§5 era (pre hit stun) values:
        // 77:   "reason=TeamWiped;ticks=281;a-war:0,1108892935,1114734251;b-rog:0,1119067371,1125820700;" +
        //       "c-brd:0,1118531276,-1032006462;d-orc:1135664981,1108892935,1114734251;" +
        //       "e-gob:1087666376,1108892935,1114734251;f-trl:1135682749,1131644398,-1040587760;t0=0;t1=1144171258"
        // 1234: "reason=TeamWiped;ticks=439;a-war:0,1129023349,-1033477055;b-rog:0,1119067371,1125820700;" +
        //       "c-brd:0,1120698767,1114913564;d-orc:1110468630,1120698767,1114913564;" +
        //       "e-gob:0,1114145626,1126367059;f-trl:1128831596,1131065581,-1027852559;t0=0;t1=1131721842"
        // Flank-era (pre combat-baseline) values:
        // 77:   "reason=TeamWiped;ticks=379;a-war:0,1114837779,1125068103;b-rog:0,1114304392,1126206435;" +
        //       "c-brd:0,1117094178,1108116434;d-orc:1126425714,1117094178,1108116434;" +
        //       "e-gob:0,1112875921,1125970115;f-trl:1136702886,1130305182,-1026282688;t0=0;t1=1141462000"
        // 1234: "reason=TeamWiped;ticks=409;a-war:0,1113447092,1126427316;b-rog:0,1113447092,1126427316;" +
        //       "c-brd:0,1140453894,1133935943;d-orc:1114310080,1139551661,1133044236;" +
        //       "e-gob:0,1111623671,1126545865;f-trl:1125473681,1142691972,1137994293;t0=0;t1=1129324289"

        private static TacticSlot Slot(int index, int conditionId, ConditionCategory category, Comparator comparator,
            TacticTarget conditionTarget, int param, TargetSelector selector, float utility)
        {
            return new TacticSlot
            {
                SlotIndex = index,
                ConditionId = conditionId,
                ConditionCategory = category,
                ConditionComparator = comparator,
                ConditionTarget = conditionTarget,
                ConditionParam = param,
                ActionId = 1,
                ActionCategory = ActionCategory.Attack,
                ActionSelector = selector,
                Enabled = true,
                UtilityScore = utility,
            };
        }

        private static HeroCombatant Hero(string id, int team, float x, float y, CombatStats stats,
            HeroRoleAssignment role, TacticSlot[] slots)
        {
            return new HeroCombatant
            {
                HeroId = id, TeamId = team, ClassId = "Test", DisplayName = id,
                Stats = stats, CurrentHp = stats.MaxHp, Position = new SimVec2(x, y),
                Role = role, TacticSlots = slots,
            };
        }

        // CombatStats(maxHp, attack, defense, moveSpeed, attackRange, evade%, crit%, critMul, cooldown) — 9-arg (HEAD).
        internal static List<HeroCombatant> Build()
        {
            return new List<HeroCombatant>
            {
                // Team0 — a-war and c-brd tie on MoveSpeed 120 (HeroId tie-break).
                Hero("a-war", 0, -400f, 0f,
                    new CombatStats(420f, 62f, 30f, 120f, 200f, 5f, 10f, 1.5f, 1.0f),
                    new HeroRoleAssignment(PositionBehavior.Advance, TargetPriority.Nearest, ReactionPattern.Protector),
                    new[] { Slot(0, 1, ConditionCategory.HP, Comparator.LessThan, TacticTarget.Self, 50, TargetSelector.LowestHP, 1.2f) }),
                Hero("b-rog", 0, -450f, 150f,
                    new CombatStats(300f, 70f, 15f, 140f, 150f, 15f, 25f, 1.75f, 0.9f),
                    new HeroRoleAssignment(PositionBehavior.Flank, TargetPriority.LowestHP, ReactionPattern.Opportunist),
                    new[] { Slot(0, 0, ConditionCategory.None, Comparator.None, TacticTarget.Self, 0, TargetSelector.Nearest, 1.0f) }),
                Hero("c-brd", 0, -500f, -150f,
                    new CombatStats(360f, 55f, 25f, 120f, 220f, 8f, 12f, 1.5f, 1.1f),
                    new HeroRoleAssignment(PositionBehavior.HoldLine, TargetPriority.HighestHP, ReactionPattern.Avenger),
                    Array.Empty<TacticSlot>()),

                // Team1
                Hero("d-orc", 1, 400f, 0f,
                    new CombatStats(450f, 60f, 35f, 110f, 200f, 5f, 8f, 1.5f, 1.0f),
                    new HeroRoleAssignment(PositionBehavior.Advance, TargetPriority.Nearest, ReactionPattern.Avenger),
                    new[] { Slot(0, 2, ConditionCategory.Distance, Comparator.LessThan, TacticTarget.Enemy, 3, TargetSelector.LowestHP, 1.0f) }),
                Hero("e-gob", 1, 450f, 120f,
                    new CombatStats(280f, 66f, 10f, 150f, 150f, 20f, 20f, 2.0f, 0.8f),
                    new HeroRoleAssignment(PositionBehavior.Roam, TargetPriority.LowestHP, ReactionPattern.Protector),
                    Array.Empty<TacticSlot>()),
                Hero("f-trl", 1, 500f, -120f,
                    new CombatStats(500f, 50f, 40f, 100f, 250f, 0f, 5f, 1.5f, 1.2f),
                    new HeroRoleAssignment(PositionBehavior.Retreat, TargetPriority.Nearest, ReactionPattern.Opportunist),
                    new[] { Slot(0, 0, ConditionCategory.None, Comparator.None, TacticTarget.Self, 0, TargetSelector.HighestHP, 0.8f) }),
            };
        }

        private static string Bits(float f) => BitConverter.SingleToInt32Bits(f).ToString();

        private static string Fingerprint(int seed)
        {
            List<HeroCombatant> combatants = Build();
            var sim = new CombatSimulation(combatants, CombatRng.ForRound(seed, 1), TickInterval, RoundLength,
                null, team0HoldMul: Team0HoldMul, team1HoldMul: Team1HoldMul);
            RoundResult result = sim.RunToEnd();
            return FingerprintOf(combatants, result);
        }

        // The fingerprint string of a finished round (shared with MapSimTests.OpenMap_BitIdentical).
        internal static string FingerprintOf(List<HeroCombatant> combatants, RoundResult result)
        {
            var ordered = new List<HeroCombatant>(combatants);
            ordered.Sort((a, b) => string.CompareOrdinal(a.HeroId, b.HeroId));

            var sb = new StringBuilder();
            sb.Append("reason=").Append(result.Reason).Append(";ticks=").Append(result.TickCount).Append(';');
            foreach (HeroCombatant c in ordered)
            {
                sb.Append(c.HeroId).Append(':')
                    .Append(Bits(c.CurrentHp)).Append(',')
                    .Append(Bits(c.Position.X)).Append(',')
                    .Append(Bits(c.Position.Y)).Append(';');
            }
            sb.Append("t0=").Append(Bits(result.Team0SurvivingHp))
                .Append(";t1=").Append(Bits(result.Team1SurvivingHp));
            return sb.ToString();
        }

        [TestCase(77, Expected77)]
        [TestCase(1234, Expected1234)]
        public void MeleeOnly_3v3_MatchesPreProjectileGolden(int seed, string expected)
        {
            string fingerprint = Fingerprint(seed);
            Debug.Log($"MELEE_GOLDEN seed={seed} {fingerprint}");

            if (expected == Placeholder)
            {
                Assert.Fail($"Melee golden not captured yet (seed {seed}). Paste into Expected{seed}:\n{fingerprint}");
            }
            Assert.AreEqual(expected, fingerprint);
        }
    }
}
