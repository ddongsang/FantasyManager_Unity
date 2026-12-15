using System.Collections.Generic;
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
    /// skills spec §14.2 — SkillCatalog (row resolution, enhanced fallback, class range, misses) and
    /// two-slot assembly through CombatantFactory (genetic = expressed / initial skill, class = ClassSkillId,
    /// null catalog = no skills).
    /// </summary>
    public class SkillCatalogTests
    {
        // ── SkillCatalog ─────────────────────────────────────────────────

        [Test]
        public void Resolve_ParsesEnumsEffectsAndConditionalPower()
        {
            SkillCatalog catalog = ShippedCatalog();
            Assert.AreEqual(43, catalog.Count); // hero-roster R2b: + 8/10/13 and 108/110/113

            SkillDef leap = catalog.Find(8);
            Assert.AreEqual(SkillMoveKind.Leap, leap.MoveKind);
            Assert.AreEqual(0.6f, leap.MoveSeconds);
            Assert.AreEqual(18, leap.MoveTicks(Dt), "0.6 s at 30 Hz");
            Assert.AreEqual(SkillAutoRule.TargetBeyond, leap.AutoRule);
            Assert.AreEqual(SkillMoveKind.Blink, catalog.Find(110).MoveKind);
            SkillDef vault = catalog.Find(13);
            Assert.AreEqual(SkillMoveKind.Vault, vault.MoveKind);
            Assert.AreEqual(400f, vault.MoveDistance);
            Assert.AreEqual(SkillAutoRule.EnemyWithin, vault.AutoRule);
            Assert.AreEqual(SkillMoveKind.None, catalog.Find(1).MoveKind, "empty MoveKind = None");

            SkillDef haste = catalog.Find(5);
            Assert.AreEqual(SkillTargetSide.Self, haste.TargetSide);
            Assert.AreEqual(RadiusCenter.Caster, haste.RadiusCenter);
            Assert.AreEqual(SkillAutoRule.HasTarget, haste.AutoRule);
            Assert.AreEqual(2, haste.Effects.Length);
            Assert.AreEqual(SkillEffectType.StatMod, haste.Effects[0].Type);
            Assert.AreEqual(EffectScope.Caster, haste.Effects[0].Scope);
            Assert.AreEqual(StatKind.MoveSpeed, haste.Effects[0].Stat);
            Assert.AreEqual(1.4f, haste.Effects[0].Mul);
            Assert.AreEqual(StatKind.AttackCooldown, haste.Effects[1].Stat);
            Assert.AreEqual(0.7f, haste.Effects[1].Mul);

            SkillDef bash = catalog.Find(1);
            Assert.AreEqual(1, bash.Effects.Length, "E2 None slot dropped");
            Assert.AreEqual(SkillEffectType.Damage, bash.Effects[0].Type);
            Assert.AreEqual(2.2f, bash.Effects[0].Power);
            Assert.IsFalse(bash.IsEnhanced);
            Assert.IsFalse(bash.HasHeal);

            SkillDef fireball = catalog.Find(2);
            Assert.AreEqual(SkillDelivery.Projectile, fireball.Delivery);
            Assert.AreEqual(150f, fireball.Radius);
            Assert.AreEqual(1000f, fireball.ProjectileSpeed);

            SkillDef stab = catalog.Find(204);
            Assert.AreEqual(50f, stab.Effects[0].BonusHpBelow);
            Assert.AreEqual(2.5f, stab.Effects[0].BonusPower);

            SkillDef enhanced = catalog.Find(101);
            Assert.AreEqual(101, enhanced.Id);
            Assert.AreEqual(1, enhanced.BaseSkillId);
            Assert.IsTrue(enhanced.IsEnhanced);

            Assert.IsTrue(catalog.Find(3).HasHeal);
            Assert.IsTrue(catalog.Find(205).HasHeal);
        }

        [Test]
        public void Resolve_BonusOnNonDamage_IsDropped()
        {
            SkillData row = Row(9, "x", 9, "Ally", "Instant", 600, 0, 0, "Target", 5, "AllyHpBelow", 70,
                "Heal", "Target", 1f, 0, "", 1, "None", "Target", 0, 0, "", 1, e1BonusBelow: 50f, e1BonusPower: 9f);

            SkillDef def = SkillCatalog.Resolve(row);

            Assert.AreEqual(0f, def.Effects[0].BonusHpBelow, "conditional power is Damage-only (§2.1)");
            Assert.AreEqual(0f, def.Effects[0].BonusPower);
        }

        [Test]
        public void Find_EnhancedMissing_FallsBackToBase_WithWarn()
        {
            SkillCatalog catalog = SkillCatalog.Build(new FakeGameData().Add(ShippedRows()[0])); // only Id 1

            LogAssert.Expect(LogType.Warning, new Regex("enhanced skill Id=101 missing"));
            SkillDef def = catalog.Find(101);

            Assert.IsNotNull(def);
            Assert.AreEqual(1, def.Id);
            Assert.AreSame(def, catalog.Find(101), "same instance, warned once per id");
        }

        [Test]
        public void Find_ClassRange_HasNoFallback_UnknownAndNonPositiveAreNull()
        {
            SkillCatalog catalog = SkillCatalog.Build(new FakeGameData().Add(ShippedRows()[0], System.Array.Find(ShippedRows(), r => r.Id == 201))); // 1, 201

            Assert.IsNull(catalog.Find(301), "class range (>= 200): no -100 fallback");
            Assert.IsNull(catalog.Find(202));
            Assert.IsNull(catalog.Find(0));
            Assert.IsNull(catalog.Find(-1));
            Assert.IsNull(catalog.Find(55));
            Assert.AreEqual(201, catalog.Find(201).Id);
        }

        [Test]
        public void Build_EmptyOrStubProvider_IsEmpty()
        {
            Assert.AreEqual(0, SkillCatalog.Build(new StubGameDataProvider()).Count);
            Assert.AreEqual(0, SkillCatalog.Build(new FakeGameData()).Count);
            Assert.AreEqual(0, SkillCatalog.Build(null).Count);
        }

        // ── Tags (hero-roster §10.2.1) ───────────────────────────────────

        [Test]
        public void Resolve_Tags_ParsedByName_EnhancedSameAsBase_ClassHasNone()
        {
            SkillCatalog catalog = ShippedCatalog();

            Assert.AreEqual(SkillTag.Strike, catalog.Find(6).Tag1);
            Assert.AreEqual(SkillTag.Poison, catalog.Find(6).Tag2);
            Assert.AreEqual(SkillTag.Strike, catalog.Find(106).Tag1);
            Assert.AreEqual(SkillTag.Poison, catalog.Find(106).Tag2);
            Assert.AreEqual(SkillTag.None, catalog.Find(1).Tag2, "empty cell = no tag");
            Assert.AreEqual(SkillTag.None, catalog.Find(201).Tag1);
            Assert.AreEqual(SkillTag.None, catalog.Find(201).Tag2);
        }

        [Test]
        public void Resolve_Tags_OldJsonWithoutFields_NoTags()
        {
            SkillData row = JsonUtility.FromJson<SkillData>("{\"Id\":1,\"BaseSkillId\":1,\"Cooldown\":5}");

            SkillDef def = SkillCatalog.Resolve(row);

            Assert.AreEqual(SkillTag.None, def.Tag1);
            Assert.AreEqual(SkillTag.None, def.Tag2);
        }

        [Test]
        public void Resolve_Tags_UnknownName_WarnsAndNone()
        {
            SkillData row = ShippedRows()[0];
            row.Tag1 = "strike"; // case-sensitive
            row.Tag2 = "3";

            LogAssert.Expect(LogType.Warning, new Regex("unknown Tag1 'strike'"));
            LogAssert.Expect(LogType.Warning, new Regex("unknown Tag2 '3'"));
            SkillDef def = SkillCatalog.Resolve(row);

            Assert.AreEqual(SkillTag.None, def.Tag1);
            Assert.AreEqual(SkillTag.None, def.Tag2);
        }

        [Test]
        public void SharesTagWith_AnyCommonTag_NoneNeverMatches()
        {
            SkillCatalog c = ShippedCatalog();

            Assert.IsTrue(c.Find(16).SharesTagWith(c.Find(17)), "one shared (Dark)");
            Assert.IsTrue(c.Find(13).SharesTagWith(c.Find(16)), "first tag against second (Debuff)");
            Assert.IsTrue(c.Find(16).SharesTagWith(c.Find(13)), "second tag against first (Debuff)");
            Assert.IsTrue(c.Find(6).SharesTagWith(c.Find(14)), "second tag against second (Poison)");
            Assert.IsTrue(c.Find(8).SharesTagWith(c.Find(10)), "two shared");
            Assert.IsFalse(c.Find(1).SharesTagWith(c.Find(2)), "nothing shared (both have an empty Tag2)");
            Assert.IsFalse(c.Find(201).SharesTagWith(c.Find(202)), "no tags at all: None does not match None");
            Assert.IsFalse(c.Find(1).SharesTagWith(null));
        }

        // ── Two-slot assembly (§3.4) ─────────────────────────────────────

        private static FakeGameData FactoryData(int warriorClassSkill = 201)
        {
            var data = new FakeGameData();
            data.Add(new CharacterData
            {
                Id = 1, DisplayName = "W", BaseHP = 1000, BaseAttack = 80, BaseDefense = 50, BaseSpeed = 100,
                InitialPersonalityId = 1, InitialBasicSkillId = 1, InitialLeaderTraitId = 1, ClassId = "Warrior", Grade = "N",
            });
            data.Add(new HeroClassData { Id = 1, ClassId = "Warrior", BaseAttackRange = 200f, BaseCritMultiplier = 1.5f, ClassSkillId = warriorClassSkill });
            data.Add(ShippedRows());
            return data;
        }

        private static HeroInfo Hero(int expressedSkill)
        {
            var hero = new HeroInfo();
            hero.InitializeFirstGen("hero-1", "owner", 1, 1, expressedSkill, 1);
            return hero;
        }

        [Test]
        public void Create_GeneticIsExpressedSkill_ClassIsClassSkillId()
        {
            FakeGameData data = FactoryData();
            SkillCatalog catalog = SkillCatalog.Build(data);

            HeroCombatant c = CombatantFactory.Create(data, Hero(6), 0, new SimVec2(0f, 0f), catalog);

            Assert.AreEqual(2, c.Skills.Length);
            Assert.AreEqual(6, c.Skills[HeroCombatant.GeneticSkillIndex].Def.Id);
            Assert.AreEqual(SkillSlotKind.Genetic, c.Skills[0].Kind);
            Assert.AreEqual(201, c.Skills[HeroCombatant.ClassSkillIndex].Def.Id);
            Assert.AreEqual(SkillSlotKind.Class, c.Skills[1].Kind);
            Assert.IsTrue(c.Skills[0].AutoEnabled && c.Skills[1].AutoEnabled, "no skill tactic slots → both auto");
            Assert.AreSame(catalog.Find(6), c.Skills[0].Def, "shared SkillDef instance");
        }

        [Test]
        public void CreateFromCharacter_GeneticIsInitialSkill_ClassIsClassSkillId()
        {
            FakeGameData data = FactoryData();
            HeroCombatant e = CombatantFactory.CreateFromCharacter(data, 1, "E1_0", 1, new SimVec2(0f, 0f), SkillCatalog.Build(data));

            Assert.AreEqual(1, e.Skills[0].Def.Id, "enemy preset genetic = CharacterTable.InitialBasicSkillId");
            Assert.AreEqual(201, e.Skills[1].Def.Id);
        }

        [Test]
        public void Create_ClassSkillIdZero_ClassSlotEmpty()
        {
            FakeGameData data = FactoryData(warriorClassSkill: 0);
            HeroCombatant c = CombatantFactory.Create(data, Hero(1), 0, new SimVec2(0f, 0f), SkillCatalog.Build(data));

            Assert.AreEqual(1, c.Skills[0].Def.Id);
            Assert.IsNull(c.Skills[1].Def);
            Assert.IsFalse(c.Skills[1].AutoEnabled);
        }

        [Test]
        public void Create_NullCatalog_NoSkills()
        {
            FakeGameData data = FactoryData();

            HeroCombatant c = CombatantFactory.Create(data, Hero(1), 0, new SimVec2(0f, 0f));
            HeroCombatant e = CombatantFactory.CreateFromCharacter(data, 1, "E", 1, new SimVec2(0f, 0f));

            Assert.IsFalse(c.HasAnySkill);
            Assert.IsFalse(e.HasAnySkill);
            Assert.AreEqual(2, c.Skills.Length, "slots always exist, just empty");
        }

        [Test]
        public void Assembly_InfoForIgnoredSkillSlot_WarnForUnsupportedSkillSelector()
        {
            FakeGameData data = FactoryData(warriorClassSkill: 0);
            data.Add(new TacticActionData { Id = 7, Category = "ClassSkill", TargetSelector = "Default", DisplayName = "c" });
            data.Add(new TacticActionData { Id = 10, Category = "GeneticSkill", TargetSelector = "HighestHP", DisplayName = "g" });
            data.Add(new DefaultTacticData
            {
                Id = 1, ClassId = "Warrior", SlotIndex = 0, ConditionId = 0, ConditionTarget = "Self", ActionId = 7,
                bEnabled = true, UtilityScore = 1f,
            });

            // LOW-1: reported at attach time (once per assembly), not by RecomputeSkillAuto.
            LogAssert.Expect(LogType.Log, new Regex("ClassSkill tactic slot ignored"));
            HeroCombatant c = CombatantFactory.Create(data, Hero(1), 0, new SimVec2(0f, 0f), SkillCatalog.Build(data));
            Assert.IsNull(c.Skills[1].Def);
            Assert.IsFalse(c.Skills[1].AutoEnabled);
            Assert.IsTrue(c.Skills[0].AutoEnabled);

            // LOW-2: a skill action with a selector outside Default / LowestHP / Nearest warns at assembly.
            LogAssert.Expect(LogType.Warning, new Regex("GeneticSkill with TargetSelector 'HighestHP' is unsupported"));
            TacticSlot[] slots = CombatantFactory.ResolveTacticSlots(data, new List<TacticSlotData>
            {
                new TacticSlotData { SlotIndex = 0, ActionId = 10, ConditionTarget = "Self", Enabled = true, UtilityScore = 1f },
            });
            Assert.AreEqual(ActionCategory.GeneticSkill, slots[0].ActionCategory);
        }

        [Test]
        public void Create_MutatedSkillWithoutEnhancedRow_FallsBackToBase()
        {
            FakeGameData data = FactoryData();
            var rowsWithout101 = new FakeGameData().Add(ShippedRows()[0]);
            LogAssert.Expect(LogType.Warning, new Regex("Id=101"));

            HeroCombatant c = CombatantFactory.Create(data, Hero(101), 0, new SimVec2(0f, 0f), SkillCatalog.Build(rowsWithout101));

            Assert.AreEqual(1, c.Skills[0].Def.Id);
        }
    }
}
