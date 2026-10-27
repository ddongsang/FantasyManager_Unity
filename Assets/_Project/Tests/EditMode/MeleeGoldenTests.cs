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
        private const float TickInterval = 1f / 30f;
        private const float RoundLength = 60f;
        private const float Team0HoldMul = 0.8f;
        private const float Team1HoldMul = 0.9f;

        // Captured on HEAD 86088fb (pre-projectile sim) with this exact file, 2026-10-27 — P1 changes stashed,
        // batchmode -testFilter MeleeGoldenTests. Melee-only fights must stay bit-identical (combat-projectile §5).
        // Never regenerate these from the current code: a mismatch means melee behaviour changed.
        private const string Expected77 =
            "reason=TeamWiped;ticks=319;a-war:0,1112188099,1110976558;b-rog:0,1119770076,-1032227914;" +
            "c-brd:0,1126756201,-1045572442;d-orc:1127464892,1126111466,-1052516114;" +
            "e-gob:1106313812,1112188099,1110976558;f-trl:1131424978,1133728436,-1022430526;t0=0;t1=1138820716";
        private const string Expected1234 =
            "reason=TeamWiped;ticks=298;a-war:0,1112188099,1110976558;b-rog:0,1119304038,-1031617182;" +
            "c-brd:0,1102378132,1123331304;d-orc:1124828526,1102378132,1123331304;" +
            "e-gob:1110670032,1112188099,1110976558;f-trl:1140457472,1129620877,1086871856;t0=0;t1=1143675144";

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
        private static List<HeroCombatant> Build()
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
            Assert.AreEqual(expected, fingerprint);
        }
    }
}
