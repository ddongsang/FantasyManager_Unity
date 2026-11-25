using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// team-tactics §9.2 — the status icon mask (StatusIconRules) and the row's slot reuse / order (StatusIconRowView).
    /// The HeroView frame wiring is a Play Mode smoke.
    /// </summary>
    public class StatusIconRulesTests
    {
        private static readonly TeamTacticTuning Tuning = TeamTacticTuning.Default;
        private static readonly TacticSide Neutral = new TacticSide(MoveTactic.None, OpTactic.None, null);

        private static HeroCombatant Hero(string id, int team = 0, float x = 0f, float hp = 100f) =>
            CombatAiTestSupport.Combatant(id, team, new SimVec2(x, 0f), CombatAiTestSupport.Stats(maxHp: 100f), currentHp: hp);

        private static uint Mask(HeroCombatant self, in TacticSide side, List<HeroCombatant> all, bool running = true) =>
            StatusIconRules.ComputeMask(running, self, in side, all, in Tuning);

        private static bool Has(uint mask, StatusIcon icon) => (mask & StatusIconRules.Bit(icon)) != 0u;

        private static TeamTacticTuning WithAllInBonus(float bonus)
        {
            TeamTacticTuning d = Tuning;
            return new TeamTacticTuning(d.SkirmishMoveLockSeconds, d.SkirmishBackpedalSpeedMul, d.SkirmishAttackCooldownMul,
                d.PhalanxRadius, d.PhalanxReduceOne, d.PhalanxReduceTwo, d.PhalanxIsolatedPenalty, d.PhalanxMoveSpeedMul,
                d.FocusFireBonus, d.FocusFireLeaderTaken, d.BurstSeconds, d.BurstAttackCooldownMul, d.BurstMoveSpeedMul,
                d.TiredSeconds, d.TiredAttackCooldownMul, d.TiredMoveSpeedMul, d.PreserveHpFrac, d.PreserveSeconds,
                d.PreserveReturnTaken, bonus, d.AllInUpfrontHpFrac, d.LastStandPerDeath, d.LastStandMaxStacks, d.LastStandTaken);
        }

        // ── each icon on / off from its source ──

        [Test]
        public void NoTactics_NoIcons()
        {
            HeroCombatant h = Hero("a");
            Assert.AreEqual(0u, Mask(h, in Neutral, new List<HeroCombatant> { h }));
        }

        [Test]
        public void DamageGivenUp_FromAllIn_AndLastStandWithFallen()
        {
            HeroCombatant h = Hero("a");
            var all = new List<HeroCombatant> { h };
            var allIn = new TacticSide(MoveTactic.None, OpTactic.AllIn, null);
            Assert.IsTrue(Has(Mask(h, in allIn, all), StatusIcon.DamageGivenUp));
            Assert.IsFalse(Has(Mask(h, in Neutral, all), StatusIcon.DamageGivenUp));
        }

        [Test]
        public void LastStand_ZeroFallen_GivenOffButTakenUp_OneFallen_GivenOn()
        {
            HeroCombatant h = Hero("a");
            HeroCombatant ally = Hero("b");
            var all = new List<HeroCombatant> { h, ally };
            var side = new TacticSide(MoveTactic.None, OpTactic.LastStand, null);

            uint m0 = Mask(h, in side, all);
            Assert.IsFalse(Has(m0, StatusIcon.DamageGivenUp), "0 fallen = no given term");
            Assert.IsTrue(Has(m0, StatusIcon.DamageTakenUp), "the LastStand cost is team-wide");

            ally.CurrentHp = 0f;
            Assert.IsTrue(Has(Mask(h, in side, all), StatusIcon.DamageGivenUp), ">= 1 fallen");
        }

        [Test]
        public void DamageTakenDown_Phalanx_WithAllies_TakenUp_WhenIsolated()
        {
            HeroCombatant h = Hero("a", 0, 0f);
            var clustered = new List<HeroCombatant> { h, Hero("b", 0, 10f), Hero("c", 0, 20f) };
            var phalanx = new TacticSide(MoveTactic.Phalanx, OpTactic.None, null);
            uint grouped = Mask(h, in phalanx, clustered);
            Assert.IsTrue(Has(grouped, StatusIcon.DamageTakenDown));
            Assert.IsFalse(Has(grouped, StatusIcon.DamageTakenUp));

            var alone = new List<HeroCombatant> { h, Hero("far", 0, 5000f) };
            uint isolated = Mask(h, in phalanx, alone);
            Assert.IsTrue(Has(isolated, StatusIcon.DamageTakenUp));
            Assert.IsFalse(Has(isolated, StatusIcon.DamageTakenDown));
        }

        // team-tactics §9.2 (2026-11-25): the taken icons judge the PRODUCT. LastStand +0.08 with Phalanx (2 allies)
        // −0.08 sums to 0 (the old rule: no icon) but multiplies to 1.08 × 0.92 = 0.9936 → "damage taken down".
        [Test]
        public void TakenIcons_JudgeTheProduct_NotTheSum()
        {
            HeroCombatant h = Hero("a", 0, 0f);
            var all = new List<HeroCombatant> { h, Hero("b", 0, 10f), Hero("c", 0, 20f) };
            var side = new TacticSide(MoveTactic.Phalanx, OpTactic.LastStand, null);
            Assert.AreEqual((1f + Tuning.LastStandTaken) * (1f - Tuning.PhalanxReduceTwo),
                TeamTacticRules.TakenProduct(h, in side, all, in Tuning), 1e-6f);
            uint m = Mask(h, in side, all);
            Assert.IsTrue(Has(m, StatusIcon.DamageTakenDown));
            Assert.IsFalse(Has(m, StatusIcon.DamageTakenUp));
        }

        [Test]
        public void PreserveReturnIcon_OnlyWhenRetreatReturned()
        {
            HeroCombatant h = Hero("a");
            var all = new List<HeroCombatant> { h };
            var side = new TacticSide(MoveTactic.None, OpTactic.Preserve, null);
            Assert.IsFalse(Has(Mask(h, in side, all), StatusIcon.DamageTakenUp));
            h.RetreatReturned = true;
            Assert.IsTrue(Has(Mask(h, in side, all), StatusIcon.DamageTakenUp));
        }

        [Test]
        public void FocusFireLeader_TakenUp_OthersNot_AndNoGivenIcon()
        {
            HeroCombatant leader = Hero("L");
            HeroCombatant other = Hero("o");
            var all = new List<HeroCombatant> { leader, other };
            var side = new TacticSide(MoveTactic.None, OpTactic.FocusFire, leader);

            uint lm = Mask(leader, in side, all);
            Assert.IsTrue(Has(lm, StatusIcon.DamageTakenUp));
            Assert.IsFalse(Has(lm, StatusIcon.DamageGivenUp), "the FocusFire given bonus is intentionally excluded");
            Assert.AreEqual(0u, Mask(other, in side, all));
        }

        [Test]
        public void AttackSpeed_UpAndDown_FromCooldownProduct()
        {
            HeroCombatant h = Hero("a");
            var all = new List<HeroCombatant> { h };
            h.TacticPhaseAttackCdMul = 0.8f; // OpeningBurst
            uint up = Mask(h, in Neutral, all);
            Assert.IsTrue(Has(up, StatusIcon.AttackSpeedUp));
            Assert.IsFalse(Has(up, StatusIcon.AttackSpeedDown));

            h.TacticPhaseAttackCdMul = 1f;
            h.TacticAttackCdMul = 1.1f; // Skirmish cost
            uint down = Mask(h, in Neutral, all);
            Assert.IsTrue(Has(down, StatusIcon.AttackSpeedDown));
            Assert.IsFalse(Has(down, StatusIcon.AttackSpeedUp));
        }

        [Test]
        public void MoveSpeed_UpAndDown_FromMoveProduct()
        {
            HeroCombatant h = Hero("a");
            var all = new List<HeroCombatant> { h };
            h.TacticMoveMul = 1.1f; // ForcedMarch
            Assert.IsTrue(Has(Mask(h, in Neutral, all), StatusIcon.MoveSpeedUp));
            h.TacticMoveMul = 0.85f; // Phalanx
            uint down = Mask(h, in Neutral, all);
            Assert.IsTrue(Has(down, StatusIcon.MoveSpeedDown));
            Assert.IsFalse(Has(down, StatusIcon.MoveSpeedUp));
        }

        [Test]
        public void SkillCooldownUp_OnlyAboveOne()
        {
            HeroCombatant h = Hero("a");
            var all = new List<HeroCombatant> { h };
            Assert.IsFalse(Has(Mask(h, in Neutral, all), StatusIcon.SkillCooldownUp));
            h.TacticSkillCdMul = 1.1f;
            Assert.IsTrue(Has(Mask(h, in Neutral, all), StatusIcon.SkillCooldownUp));
            h.TacticSkillCdMul = 0.9f; // never a "down" icon
            Assert.AreEqual(0u, Mask(h, in Neutral, all));
        }

        // ── net direction / epsilon ──

        [Test]
        public void PhalanxMoveWithBurst_NetUp_OnlyMoveSpeedUp()
        {
            HeroCombatant h = Hero("a");
            h.TacticMoveMul = 0.85f;
            h.TacticPhaseMoveMul = 1.2f; // 1.02
            uint m = Mask(h, in Neutral, new List<HeroCombatant> { h });
            Assert.IsTrue(Has(m, StatusIcon.MoveSpeedUp));
            Assert.IsFalse(Has(m, StatusIcon.MoveSpeedDown));
        }

        [Test]
        public void ProductExactlyOne_NeitherDirection()
        {
            HeroCombatant h = Hero("a");
            h.TacticMoveMul = 0.8f;
            h.TacticPhaseMoveMul = 1.25f; // 1.0
            h.TacticAttackCdMul = 2f;
            h.TacticPhaseAttackCdMul = 0.5f;
            Assert.AreEqual(0u, Mask(h, in Neutral, new List<HeroCombatant> { h }));
        }

        [Test]
        public void Epsilon_WithinBand_NoIcon_OutsideBand_Icon()
        {
            HeroCombatant h = Hero("a");
            var all = new List<HeroCombatant> { h };
            h.TacticMoveMul = 1.0005f;
            h.TacticAttackCdMul = 0.9995f;
            h.TacticSkillCdMul = 1.0005f;
            Assert.AreEqual(0u, Mask(h, in Neutral, all), "inside 0.001 of 1");

            h.TacticMoveMul = 1.002f;
            Assert.IsTrue(Has(Mask(h, in Neutral, all), StatusIcon.MoveSpeedUp));

            // sums: inside 0.001 of 0 = nothing; outside = icon
            var allIn = new TacticSide(MoveTactic.None, OpTactic.AllIn, null);
            h.TacticMoveMul = 1f;
            h.TacticAttackCdMul = 1f;
            h.TacticSkillCdMul = 1f;
            TeamTacticTuning tiny = WithAllInBonus(0.0005f);
            Assert.AreEqual(0u, StatusIconRules.ComputeMask(true, h, in allIn, all, in tiny));
            TeamTacticTuning small = WithAllInBonus(0.002f);
            Assert.IsTrue(Has(StatusIconRules.ComputeMask(true, h, in allIn, all, in small), StatusIcon.DamageGivenUp));
        }

        // ── display window ──

        [Test]
        public void NotShown_OutsideRound_ForDeadHero_OrNull()
        {
            HeroCombatant h = Hero("a");
            h.TacticMoveMul = 1.1f;
            var all = new List<HeroCombatant> { h };
            Assert.AreNotEqual(0u, Mask(h, in Neutral, all));
            Assert.AreEqual(0u, Mask(h, in Neutral, all, running: false));
            Assert.AreEqual(0u, StatusIconRules.ComputeMask(true, null, in Neutral, all, in Tuning));
            h.CurrentHp = 0f;
            Assert.AreEqual(0u, Mask(h, in Neutral, all));
        }

        [Test]
        public void Classification_DebuffRed_BuffGreen()
        {
            Assert.IsFalse(StatusIconRules.IsDebuff(StatusIcon.DamageGivenUp));
            Assert.IsFalse(StatusIconRules.IsDebuff(StatusIcon.DamageTakenDown));
            Assert.IsTrue(StatusIconRules.IsDebuff(StatusIcon.DamageTakenUp));
            Assert.IsFalse(StatusIconRules.IsDebuff(StatusIcon.AttackSpeedUp));
            Assert.IsTrue(StatusIconRules.IsDebuff(StatusIcon.AttackSpeedDown));
            Assert.IsFalse(StatusIconRules.IsDebuff(StatusIcon.MoveSpeedUp));
            Assert.IsTrue(StatusIconRules.IsDebuff(StatusIcon.MoveSpeedDown));
            Assert.IsTrue(StatusIconRules.IsDebuff(StatusIcon.SkillCooldownUp));
            Assert.AreEqual(StatusIconRules.DebuffBorder, StatusIconRules.BorderColor(StatusIcon.DamageTakenUp));
            Assert.AreEqual(StatusIconRules.BuffBorder, StatusIconRules.BorderColor(StatusIcon.MoveSpeedUp));
        }

        // ── row view: slot reuse / order ──

        private GameObject _host;
        private Texture2D _tex;
        private Sprite[] _sprites;

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("bar", typeof(RectTransform));
            _tex = new Texture2D(2, 2);
            _sprites = new Sprite[StatusIconRules.IconCount];
            for (int i = 0; i < _sprites.Length; i++)
            {
                _sprites[i] = Sprite.Create(_tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f));
                _sprites[i].name = "s" + i;
            }
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_host);
            foreach (Sprite s in _sprites) Object.DestroyImmediate(s);
            Object.DestroyImmediate(_tex);
        }

        private StatusIconRowView NewRow(Sprite[] sprites)
        {
            var row = _host.AddComponent<StatusIconRowView>();
            row.Init((RectTransform)_host.transform, sprites);
            return row;
        }

        [Test]
        public void Row_FillsLeftToRight_InEnumOrder_AndReusesSlots()
        {
            StatusIconRowView row = NewRow(_sprites);
            Assert.AreEqual(StatusIconRules.MaxSlots, _host.transform.childCount);

            row.Reconcile(StatusIconRules.Bit(StatusIcon.MoveSpeedDown) | StatusIconRules.Bit(StatusIcon.DamageTakenUp));
            Assert.AreEqual(2, row.ShownCount);
            Assert.AreEqual(StatusIcon.DamageTakenUp, row.IconInSlot(0));
            Assert.AreEqual(StatusIcon.MoveSpeedDown, row.IconInSlot(1));
            Assert.IsFalse(row.IsSlotActive(2));

            row.Reconcile(StatusIconRules.Bit(StatusIcon.MoveSpeedDown)); // the first one turns off: no gap
            Assert.AreEqual(1, row.ShownCount);
            Assert.AreEqual(StatusIcon.MoveSpeedDown, row.IconInSlot(0));
            Assert.IsFalse(row.IsSlotActive(1));
            Assert.AreEqual(StatusIconRules.MaxSlots, _host.transform.childCount, "no slot created or destroyed");

            row.Reconcile(0u);
            Assert.AreEqual(0, row.ShownCount);
            Assert.IsFalse(row.IsSlotActive(0));
        }

        [Test]
        public void Row_UnchangedMask_IsNoOp()
        {
            StatusIconRowView row = NewRow(_sprites);
            uint m = StatusIconRules.Bit(StatusIcon.AttackSpeedUp);
            row.Reconcile(m);
            Transform slot0 = _host.transform.GetChild(0);
            slot0.gameObject.SetActive(false); // an untouched state must stay untouched when the mask is unchanged
            row.Reconcile(m);
            Assert.IsFalse(slot0.gameObject.activeSelf, "same mask: nothing rewritten");
        }

        [Test]
        public void Row_MissingOrShortSprites_HidesOnlyThoseIcons()
        {
            var shortArray = new Sprite[3]; // index 0 real, 1 null, 2 null (a one-time Warn is logged; warnings don't fail tests)
            shortArray[0] = _sprites[0];
            StatusIconRowView row = NewRow(shortArray);
            row.Reconcile(StatusIconRules.Bit(StatusIcon.DamageGivenUp) | StatusIconRules.Bit(StatusIcon.DamageTakenUp) |
                StatusIconRules.Bit(StatusIcon.MoveSpeedUp));
            Assert.AreEqual(1, row.ShownCount);
            Assert.AreEqual(StatusIcon.DamageGivenUp, row.IconInSlot(0));
        }

        [Test]
        public void Row_NoParent_DoesNothing()
        {
            var go = new GameObject("noBar");
            try
            {
                var row = go.AddComponent<StatusIconRowView>();
                row.Init(null, _sprites);
                row.Reconcile(StatusIconRules.Bit(StatusIcon.MoveSpeedUp));
                Assert.IsFalse(row.HasSlots);
                Assert.AreEqual(0, row.ShownCount);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
