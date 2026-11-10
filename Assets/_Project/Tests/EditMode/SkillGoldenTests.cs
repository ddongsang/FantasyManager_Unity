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
        // RECAPTURED 2026-11-09 for the intentional Flank side change (combat-ai §10.3, ADR 2026-11-09). Before
        // recapturing, forcing the legacy fixed-right side reproduced the 2026-10-29 values bit-exactly, so the
        // Flank side is the only behavior delta. The same "never regenerate" rule applies from here on.
        // RECAPTURED 2026-11-09 for the intentional combat-baseline rules (move lock §2, backpedal §3, arena
        // bounds §4, Reaction lock until death §5) from the first batchmode run after the change. No legacy-
        // equivalence check (the until-death Reaction lock has no off switch); every other EditMode test passed.
        // RECAPTURED 2026-11-10 for the intentional hit stun (combat-baseline §12 — basic-attack and skill Damage
        // hits stop the target's movement) from the first batchmode run after the change (all other EditMode tests
        // passed; stun tuning 0 is a no-op by construction). Same "never regenerate" rule afterwards.
        private const string Placeholder = "TODO_CAPTURE_ON_FIRST_RUN";
        // RECAPTURED 2026-11-10 (first batchmode run, all other tests passed) for the intentional move lock 0.4 -> 0.6 (combat-baseline §13.2);
        // Same "never regenerate" rule afterwards.
        private const string ExpectedSkill77 =
            "reason=TeamWiped;ticks=1792;a-war:0,-1045359736,1087456150;b-arc:0,-997820236,1128034938;c-mag:0,-1002940254,-1004641350;d-rog:0,1114919198,1076070178;e-hea:0,-1008443611,-1011487617;f-war:0,-1002609847,-1007141608;g-arc:0,-1005358662,-1019469518;h-mag:1156188786,-1011138210,1117841235;i-rog:0,-1035501495,-1037687522;j-hea:1144169254,-1004255609,-1044481772;t0=0;t1=1159835138";
        private const string ExpectedSkill1234 =
            "reason=TeamWiped;ticks=1646;a-war:0,1117659644,-1050267222;b-arc:0,-998187713,1130484356;c-mag:0,-1000328222,-1005179292;d-rog:0,1114253547,1099439444;e-hea:0,-1005669376,-1027794015;f-war:1131459764,-1000895251,-1007110747;g-arc:1139058531,-1003365420,-1012051402;h-mag:1157840896,-1008221116,-1044711026;i-rog:0,-1014022765,-1018711598;j-hea:1138725332,-1002705921,-1021416170;t0=0;t1=1162531442";
        // hit-stun era (lock 0.4) values:
        // 77:   "reason=TimeExpired;ticks=1801;a-war:0,-1035507573,1085057109;b-arc:1153042886,-1002287647,1137297629;" +
        //       "c-mag:0,-997621760,-1014002030;d-rog:0,1114365736,1081079790;e-hea:1131580390,-1005949254,1101385977;" +
        //       "f-war:0,-998342506,1091006783;g-arc:0,-1005015670,1114266570;h-mag:1144023112,-1016522174,1133188848;" +
        //       "i-rog:0,-1010104930,-1015394583;j-hea:0,-1001362928,1135223895;t0=1155029827;t1=1144023112"
        // 1234: "reason=TeamWiped;ticks=1688;a-war:0,-1051633220,-1052343864;b-arc:0,-997621760,1143463947;" +
        //       "c-mag:0,-997621760,-1016232850;d-rog:0,1114886412,-1091752288;e-hea:0,-1000782706,1139787290;" +
        //       "f-war:1147881616,-1000782706,1139787290;g-arc:0,-1000971740,1134483916;h-mag:1157840896,-1012494085,1122215520;" +
        //       "i-rog:0,-1006134610,-1013951939;j-hea:1126574604,-1004190119,1124274834;t0=0;t1=1162376389"
        // combat-baseline §2–§5 era (pre hit stun) values:
        // 77:   "reason=TimeExpired;ticks=1801;a-war:0,1122680285,-1035228997;b-arc:1132756651,-1000763484,1098950690;" +
        //       "c-mag:0,-997621760,-1003552768;d-rog:0,1114554607,-1077927236;e-hea:0,-1005337320,-1013972752;" +
        //       "f-war:0,-997622425,-1005040294;g-arc:0,-1001408891,-1017388044;h-mag:1154059434,-1009591956,-1011756636;" +
        //       "i-rog:0,1085674476,1102671750;j-hea:0,-1007368283,1121097643;t0=1132756651;t1=1154059434"
        // 1234: "reason=TeamWiped;ticks=1531;a-war:0,1122679717,-1035206600;b-arc:0,-997621760,1128546051;" +
        //       "c-mag:0,-997886917,-1003552768;d-rog:0,1114554607,-1077927236;e-hea:0,-1002292229,1099000457;" +
        //       "f-war:1153539092,-1002292229,1099000457;g-arc:1137947814,-1002292229,1099000457;" +
        //       "h-mag:1157840896,-1009086762,-1015623550;i-rog:0,1085710630,1102661098;j-hea:1133123236,-1000514271,-1009712364;" +
        //       "t0=0;t1=1166533562"
        // Flank-era (pre combat-baseline) values:
        // 77:   "reason=TimeExpired;ticks=1801;a-war:0,-995702663,1142310018;b-arc:1150745868,-996046124,-1001276365;" +
        //       "c-mag:0,-997085696,1151987264;d-rog:0,1114472225,1078154276;e-hea:0,-1003561834,1143570747;" +
        //       "f-war:1141289538,-998515164,-1009319781;g-arc:0,-1003131726,1136506347;h-mag:1155275717,-1003781415,1133551246;" +
        //       "i-rog:0,-1004053326,-1010836121;j-hea:1155342550,-998120862,-1010233253;t0=1150745868;t1=1165904606"
        // 1234: "reason=TimeExpired;ticks=1801;a-war:0,-997825581,1135571342;b-arc:1152749739,-1005524114,1138037835;" +
        //       "c-mag:0,-1009048128,1154619586;d-rog:0,1114554607,-1077927236;e-hea:0,-1006775257,1148088958;" +
        //       "f-war:1144274657,-1005876937,1139930299;g-arc:0,-1004926116,1142294931;h-mag:1138520443,-1005061115,1150849065;" +
        //       "i-rog:0,-1001678688,1155298791;j-hea:1149727890,-1003769671,1144748192;t0=1152749739;t1=1158436912"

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
