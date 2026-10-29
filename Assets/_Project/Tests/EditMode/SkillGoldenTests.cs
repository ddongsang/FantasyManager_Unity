using System;
using System.Collections.Generic;
using System.Text;
using FantasyManager.Combat;
using NUnit.Framework;
using UnityEngine;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// skills spec §14.2 "결정성" — a 5v5 with skills where all 7 genetic skills (+ two enhanced forms) and all
    /// 5 class skills are equipped, built from the shipped SkillTable rows through SkillCatalog. Same seed
    /// twice → bit-identical; observer null vs a recording observer → bit-identical (observers never mutate);
    /// plus the skill golden fingerprint that pins skill behavior from K1 on (the skill-era counterpart of
    /// MeleeGoldenTests). Fingerprint = exact float BITS of every hero's HP/position + round result.
    /// </summary>
    public class SkillGoldenTests
    {
        private const float Team0HoldMul = 0.8f;
        private const float Team1HoldMul = 0.9f;

        // Captured 2026-10-29 on the K1 implementation (skills spec, after review fixes; uncommitted on top of
        // 8206b2d) by the first batchmode EditMode run. Never regenerate from later code: a mismatch means
        // skill behavior changed. Placeholder stays as the "not captured" marker for future scenarios.
        private const string Placeholder = "TODO_CAPTURE_ON_FIRST_RUN";
        private const string ExpectedSkill77 =
            "reason=TimeExpired;ticks=1801;a-war:0,1091785508,1115974136;b-arc:1158420865,-992440651,-1017121112;" +
            "c-mag:1151237141,-988454332,-1018513107;d-rog:0,1107508048,-1035498767;e-hea:0,-991775902,-1010973646;" +
            "f-war:0,-991073072,-1003623200;g-arc:0,-997236920,-1004380627;h-mag:1145180349,-990463746,1133272062;" +
            "i-rog:0,-1000709948,-1027859894;j-hea:0,-989415894,-1006216324;t0=1163614092;t1=1145180349";
        private const string ExpectedSkill1234 =
            "reason=TeamWiped;ticks=1786;a-war:0,1091785508,1115974136;b-arc:0,-1013069791,1151372686;" +
            "c-mag:0,-995481830,-1001442001;d-rog:0,1107508048,-1035498767;e-hea:0,-1011556161,-1015841837;" +
            "f-war:1140948410,-1012403520,1149659430;g-arc:1127884228,-1010165900,1144899415;h-mag:1151742801,-1006160727,1141435029;" +
            "i-rog:0,-1001887691,-1032088928;j-hea:1154553597,-1010460775,1146147004;t0=0;t1=1164420850";

        private static TacticSlot AttackSlot(int index, int conditionId, ConditionCategory category, Comparator comparator,
            TacticTarget target, int param, TargetSelector selector, float utility) =>
            new TacticSlot
            {
                SlotIndex = index, ConditionId = conditionId, ConditionCategory = category, ConditionComparator = comparator,
                ConditionTarget = target, ConditionParam = param, ActionId = 1, ActionCategory = ActionCategory.Attack,
                ActionSelector = selector, Enabled = true, UtilityScore = utility,
            };

        private static HeroCombatant Hero(SkillCatalog catalog, string id, int team, float x, float y, CombatStats stats,
            HeroRoleAssignment role, TacticSlot[] slots, int geneticId, int classId)
        {
            var h = new HeroCombatant
            {
                HeroId = id, TeamId = team, ClassId = "Test", DisplayName = id,
                Stats = stats, CurrentHp = stats.MaxHp, Position = new SimVec2(x, y),
                Role = role, TacticSlots = slots,
            };
            Equip(h, catalog.Find(geneticId), catalog.Find(classId));
            return h;
        }

        // CombatStats(maxHp, attack, defense, moveSpeed, range, evade%, crit%, critMul, cooldown, projectileSpeed) —
        // shipped CharacterTable/HeroClassTable-like values per class, with MaxHp ×3 so the round lasts long
        // enough for every one of the 12 base skills to come off cooldown and meet its trigger (LOW-5).
        private static CombatStats Warrior() => new CombatStats(3000f, 80f, 50f, 100f, 200f, 0f, 5f, 1.5f, 1f, 0f);
        private static CombatStats Archer() => new CombatStats(2400f, 90f, 40f, 120f, 700f, 5f, 10f, 1.5f, 1f, 1400f);
        private static CombatStats Mage() => new CombatStats(2100f, 100f, 30f, 90f, 800f, 0f, 10f, 1.5f, 1f, 1000f);
        private static CombatStats Rogue() => new CombatStats(1800f, 95f, 35f, 140f, 150f, 5f, 15f, 1.5f, 1f, 0f);
        private static CombatStats Healer() => new CombatStats(2250f, 60f, 40f, 100f, 500f, 0f, 5f, 2f, 1f, 1000f);

        private static HeroRoleAssignment Role(PositionBehavior p, TargetPriority t, ReactionPattern r) => new HeroRoleAssignment(p, t, r);

        internal static List<HeroCombatant> Build()
        {
            SkillCatalog cat = ShippedCatalog();
            var none = Array.Empty<TacticSlot>();
            return new List<HeroCombatant>
            {
                // Team0 — genetic 1/2/5/6/3, class 201~205.
                Hero(cat, "a-war", 0, -400f, 0f, Warrior(), Role(PositionBehavior.Advance, TargetPriority.Nearest, ReactionPattern.Protector),
                    new[] { AttackSlot(0, 1, ConditionCategory.HP, Comparator.LessThan, TacticTarget.Self, 50, TargetSelector.LowestHP, 1.2f) },
                    1, 201),
                Hero(cat, "b-arc", 0, -600f, 150f, Archer(), Role(PositionBehavior.Retreat, TargetPriority.LowestHP, ReactionPattern.Assistant),
                    none, 2, 202),
                Hero(cat, "c-mag", 0, -650f, -150f, Mage(), Role(PositionBehavior.Retreat, TargetPriority.HighestThreat, ReactionPattern.Independent),
                    none, 5, 203),
                Hero(cat, "d-rog", 0, -450f, 250f, Rogue(), Role(PositionBehavior.Flank, TargetPriority.LowestHP, ReactionPattern.Opportunist),
                    none, 6, 204),
                // Healer: the genetic heal is manager-controlled (slot path, Default selector) — class heal stays auto.
                Hero(cat, "e-hea", 0, -700f, 0f, Healer(), Role(PositionBehavior.Retreat, TargetPriority.Nearest, ReactionPattern.Protector),
                    new[]
                    {
                        SkillSlot(0, ActionCategory.GeneticSkill, TargetSelector.Default, conditionId: 1,
                            condCategory: ConditionCategory.HP, comparator: Comparator.LessThan, condTarget: TacticTarget.Ally, param: 75),
                    },
                    3, 205),

                // Team1 — genetic 7/4/102/106/3, class 201~205.
                Hero(cat, "f-war", 1, 400f, 0f, Warrior(), Role(PositionBehavior.Advance, TargetPriority.Nearest, ReactionPattern.Avenger),
                    new[] { SkillSlot(0, ActionCategory.ClassSkill, TargetSelector.Default) }, // class sweep via slot
                    7, 201),
                Hero(cat, "g-arc", 1, 600f, -150f, Archer(), Role(PositionBehavior.HoldLine, TargetPriority.Nearest, ReactionPattern.Assistant),
                    none, 4, 202),
                Hero(cat, "h-mag", 1, 650f, 150f, Mage(), Role(PositionBehavior.Retreat, TargetPriority.LowestHP, ReactionPattern.Independent),
                    none, 102, 203),
                Hero(cat, "i-rog", 1, 450f, -250f, Rogue(), Role(PositionBehavior.Flank, TargetPriority.HighestThreat, ReactionPattern.Opportunist),
                    new[] { AttackSlot(0, 0, ConditionCategory.None, Comparator.None, TacticTarget.Self, 0, TargetSelector.LowestHP, 1.0f) },
                    106, 204),
                Hero(cat, "j-hea", 1, 700f, 0f, Healer(), Role(PositionBehavior.Retreat, TargetPriority.Nearest, ReactionPattern.Protector),
                    none, 3, 205),
            };
        }

        private static string Bits(float f) => BitConverter.SingleToInt32Bits(f).ToString();

        private static string Fingerprint(int seed, ISimObserver observer = null)
        {
            List<HeroCombatant> combatants = Build();
            var sim = new CombatSimulation(combatants, CombatRng.ForRound(seed, 1), Dt, RoundLength, observer,
                Team0HoldMul, Team1HoldMul, Tuning(initialRatio: 0.5f));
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

        [Test]
        public void Scenario_EquipsEveryBaseSkill()
        {
            var genetic = new HashSet<int>();
            var cls = new HashSet<int>();
            foreach (HeroCombatant h in Build())
            {
                genetic.Add(h.Skills[0].Def.BaseSkillId);
                cls.Add(h.Skills[1].Def.Id);
            }
            CollectionAssert.IsSubsetOf(new[] { 1, 2, 3, 4, 5, 6, 7 }, genetic);
            CollectionAssert.IsSubsetOf(new[] { 201, 202, 203, 204, 205 }, cls);
        }

        [TestCase(77)]
        [TestCase(1234)]
        public void SameSeedTwice_BitIdentical_ObserverDoesNotMatter(int seed)
        {
            string first = Fingerprint(seed);
            string second = Fingerprint(seed);
            var rec = new SkillRecorder();
            string observed = Fingerprint(seed, rec);

            Assert.AreEqual(first, second, "same seed → bit-identical");
            Assert.AreEqual(first, observed, "a recording observer never changes the result");
            var castIds = new SortedSet<int>();
            var castBaseIds = new SortedSet<int>();
            foreach (var c in rec.Casts)
            {
                castIds.Add(c.skill.Id);
                castBaseIds.Add(c.skill.BaseSkillId);
            }
            Debug.Log($"SKILL_SCENARIO seed={seed} casts={rec.Casts.Count} ids=[{string.Join(",", castIds)}] " +
                $"hits={rec.Hits.Count} heals={rec.Heals.Count} dots={rec.Dots.Count} statuses={rec.StatusApplied.Count}");

            // LOW-5: every base skill (enhanced forms count as their base) is actually CAST, not just equipped.
            CollectionAssert.IsSubsetOf(new[] { 1, 2, 3, 4, 5, 6, 7, 201, 202, 203, 204, 205 }, castBaseIds,
                $"cast base ids: [{string.Join(",", castBaseIds)}]");
        }

        [TestCase(77, ExpectedSkill77)]
        [TestCase(1234, ExpectedSkill1234)]
        public void Skill5v5_MatchesCapturedGolden(int seed, string expected)
        {
            string fingerprint = Fingerprint(seed);
            Debug.Log($"SKILL_GOLDEN seed={seed} {fingerprint}");

            if (expected == Placeholder)
            {
                Assert.Fail($"Skill golden not captured yet (seed {seed}). Paste into ExpectedSkill{seed}:\n{fingerprint}");
            }
            Assert.AreEqual(expected, fingerprint);
        }
    }
}
