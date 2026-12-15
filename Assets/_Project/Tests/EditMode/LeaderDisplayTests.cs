using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;
using FantasyManager.Match;
using FantasyManager.Meta;
using FantasyManager.UI;
using NUnit.Framework;
using UnityEngine;
using static FantasyManager.Tests.EditMode.SkillTestSupport;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// deck-leader spec L3 / L5 (display, §8) — the pure decision functions behind the formation leader chip / dropdown /
    /// description rows / popup (LeaderBarRules, TacticBarRules, FormationDraft), the leader-aware status icon mask and the
    /// floating text kinds / bonus split. The view wiring is a Play Mode smoke.
    /// </summary>
    public class LeaderDisplayTests
    {
        private static readonly TeamTacticTuning Tuning = TeamTacticTuning.Default;
        private static readonly TacticSide Neutral = new TacticSide(MoveTactic.None, OpTactic.None, null);
        private const float Eps = 1e-4f;

        // Rich text cannot read USS variables, so the fallen-hero grey is a C# hex (deck-leader §8.1, Q-L10).
        // Guard against silent drift from the one colour source (Theme.uss --color-ink-faint).
        [Test]
        public void FallenColorHex_MatchesThemeInkFaint()
        {
            string uss = System.IO.File.ReadAllText(
                System.IO.Path.Combine(Application.dataPath, "_Project/UI/Theme/Theme.uss"));
            var m = System.Text.RegularExpressions.Regex.Match(uss, @"--color-ink-faint:\s*(#[0-9A-Fa-f]{6})");
            Assert.IsTrue(m.Success, "--color-ink-faint not found in Theme.uss");
            Assert.AreEqual(m.Groups[1].Value.ToUpperInvariant(), LeaderBarRules.FallenColorHex.ToUpperInvariant());
        }

        // ── LeaderBarRules.CurrentLeaderId (chip / dropdown / description hero) ──

        [Test]
        public void CurrentLeaderId_DeckEditOrSetup_FollowsDraftLeader()
        {
            Assert.AreEqual("h2", LeaderBarRules.CurrentLeaderId(false, "matchLeader", "h2"), "the draft decides outside TacticEdit");
        }

        [Test]
        public void CurrentLeaderId_TacticEdit_IsTheMatchLeader_EmptyFallsBackToDraft()
        {
            Assert.AreEqual("a", LeaderBarRules.CurrentLeaderId(true, "a", "draftLeader"), "the match's current leader, not the draft's");
            Assert.AreEqual("h1", LeaderBarRules.CurrentLeaderId(true, null, "h1"));
            Assert.AreEqual("h1", LeaderBarRules.CurrentLeaderId(true, "", "h1"), "empty leader id = draft");
        }

        [Test]
        public void BuildOptions_Fallen_SuffixAfterDedupe_TextStaysUnique_FlagCarried()
        {
            List<LeaderOption> o = LeaderBarRules.BuildOptions(new[]
            {
                new LeaderCandidate("a", "그라르", null, fallen: true),
                new LeaderCandidate("b", "그라르", null),
                new LeaderCandidate("c", "리나", "기선 제압", fallen: true),
            });
            Assert.AreEqual("그라르 (쓰러짐)", o[0].Text);
            Assert.IsTrue(o[0].Fallen);
            Assert.AreEqual("그라르 (2)", o[1].Text, "same base text as the fallen one: numbered, not suffixed");
            Assert.IsFalse(o[1].Fallen);
            Assert.AreEqual("리나 · 기선 제압 (쓰러짐)", o[2].Text);
            Assert.AreEqual("리나", o[2].ClosedText, "closed box = name only, no suffix");
        }

        [Test]
        public void ListItemText_GreyTagOnlyForFallen()
        {
            Assert.AreEqual("<color=#A89A7C>그라르 (쓰러짐)</color>", LeaderBarRules.ListItemText("그라르 (쓰러짐)", true));
            Assert.AreEqual("그라르", LeaderBarRules.ListItemText("그라르", false));
            Assert.AreEqual("쓰러진 영웅은 리더가 될 수 없습니다", LeaderBarRules.FallenPickToast);
        }

        // ── LeaderBarRules.BuildOptions (§8.1 dropdown items) ────────────

        private static LeaderCandidate Cand(string id, string hero, string effect) => new LeaderCandidate(id, hero, effect);

        [Test]
        public void Options_TextIsNameDotEffect_ClosedTextIsTheNameOnly()
        {
            List<LeaderOption> o = LeaderBarRules.BuildOptions(new[] { Cand("a", "오크 전사 그라르", "선봉 맹세"), Cand("b", "엘프 궁수 리나", "기선 제압") });
            Assert.AreEqual(2, o.Count);
            Assert.AreEqual("오크 전사 그라르 · 선봉 맹세", o[0].Text);
            Assert.AreEqual("오크 전사 그라르", o[0].ClosedText);
            Assert.AreEqual("a", o[0].HeroId);
            Assert.AreEqual("엘프 궁수 리나 · 기선 제압", o[1].Text, "list order = the given (lineup slot) order");
        }

        [Test]
        public void Options_MissingEffect_NameOnly()
        {
            List<LeaderOption> o = LeaderBarRules.BuildOptions(new[] { Cand("a", "그라르", null), Cand("b", "리나", "") });
            Assert.AreEqual("그라르", o[0].Text);
            Assert.AreEqual("리나", o[1].Text);
        }

        [Test]
        public void Options_RepeatedText_GetNumberedFromTheSecond_InOrder()
        {
            List<LeaderOption> o = LeaderBarRules.BuildOptions(new[]
            {
                Cand("a", "인간 마법사 칼", "마력 순환"), Cand("b", "엘프 궁수 리나", "기선 제압"),
                Cand("c", "인간 마법사 칼", "마력 순환"), Cand("d", "인간 마법사 칼", "마력 순환"),
            });
            Assert.AreEqual("인간 마법사 칼 · 마력 순환", o[0].Text);
            Assert.AreEqual("인간 마법사 칼 · 마력 순환 (2)", o[2].Text);
            Assert.AreEqual("인간 마법사 칼 · 마력 순환 (3)", o[3].Text);
            Assert.AreEqual("인간 마법사 칼", o[2].ClosedText, "the closed box still shows the bare name");
            var seen = new HashSet<string>();
            foreach (LeaderOption opt in o) Assert.IsTrue(seen.Add(opt.Text), "texts are unique: " + opt.Text);
        }

        [Test]
        public void Options_EmptyOrNull_NoItems_AndIndexOfHero()
        {
            Assert.AreEqual(0, LeaderBarRules.BuildOptions(null).Count);
            Assert.AreEqual(0, LeaderBarRules.BuildOptions(new LeaderCandidate[0]).Count);
            List<LeaderOption> o = LeaderBarRules.BuildOptions(new[] { Cand("a", "A", null), Cand("b", "B", null) });
            Assert.AreEqual(1, LeaderBarRules.IndexOfHero(o, "b"));
            Assert.AreEqual(-1, LeaderBarRules.IndexOfHero(o, "zz"));
            Assert.AreEqual(-1, LeaderBarRules.IndexOfHero(o, null));
        }

        [Test]
        public void DescriptionLine_NameDescription_Variants()
        {
            Assert.AreEqual("기선 제압: 10초 동안", LeaderBarRules.DescriptionLine("기선 제압", "10초 동안"));
            Assert.AreEqual("기선 제압", LeaderBarRules.DescriptionLine("기선 제압", ""));
            Assert.AreEqual(string.Empty, LeaderBarRules.DescriptionLine("", "설명만"));
            Assert.AreEqual(string.Empty, LeaderBarRules.DescriptionLine(null, null));
        }

        [Test]
        public void PopupEffectLine_Format_AndHiddenWithoutData()
        {
            Assert.AreEqual("리더 효과 · 축복: 받는 치유 20% 증가", LeaderBarRules.PopupEffectLine("축복", "받는 치유 20% 증가"));
            Assert.AreEqual(string.Empty, LeaderBarRules.PopupEffectLine(null, "x"));
        }

        // ── TacticBarRules.DescriptionRows (§8.1.1) ──────────────────────

        [Test]
        public void DescriptionRows_ThreeRowsInOrder_MarkerKinds_EmptyHidden()
        {
            DescriptionRow[] rows = TacticBarRules.DescriptionRows("m", "o", "l");
            Assert.AreEqual(3, rows.Length);
            Assert.AreEqual(DescriptionMarker.MoveBadge, rows[0].Marker);
            Assert.AreEqual(DescriptionMarker.OpBadge, rows[1].Marker);
            Assert.AreEqual(DescriptionMarker.LeaderCrown, rows[2].Marker);
            Assert.AreEqual("m", rows[0].Text);
            Assert.AreEqual("o", rows[1].Text);
            Assert.AreEqual("l", rows[2].Text);
            Assert.IsTrue(rows[0].Visible && rows[1].Visible && rows[2].Visible);

            Assert.IsFalse(TacticBarRules.DescriptionRows("m", "o", "")[2].Visible, "empty leader row hidden");
            Assert.IsFalse(TacticBarRules.DescriptionRows("m", "o", null)[2].Visible);
            Assert.IsTrue(TacticBarRules.DescriptionRows("m", "o", null)[1].Visible);
        }

        [Test]
        public void LeaderToasts_Text()
        {
            Assert.AreEqual("리더가 그라르(으)로 바뀌었습니다", LeaderBarRules.LeaderChangedToast("그라르"));
            Assert.AreEqual("리더가 쓰러져 오크 전사 그라르이(가) 리더가 됐습니다", LeaderBarRules.LeaderAutoReplacedToast("오크 전사 그라르"));
        }

        // ── TacticBarRules.LeaderHeroId (DeckLeaderRules.Resolve) ────────

        private static List<LineupEntryData> Lineup(params string[] ids)
        {
            var list = new List<LineupEntryData>();
            for (int i = 0; i < ids.Length; i++) list.Add(new LineupEntryData { HeroId = ids[i] });
            return list;
        }

        [Test]
        public void ChipLeader_DesignatedInLineup_ElseFirst()
        {
            List<LineupEntryData> heroes = Lineup("a", "b", "c");
            Assert.AreEqual("b", TacticBarRules.LeaderHeroId(heroes, "b"));
            Assert.AreEqual("a", TacticBarRules.LeaderHeroId(heroes, ""));
            Assert.AreEqual("a", TacticBarRules.LeaderHeroId(heroes, null));
            Assert.AreEqual("a", TacticBarRules.LeaderHeroId(heroes, "gone"), "a designation outside the lineup = first hero");
            Assert.IsNull(TacticBarRules.LeaderHeroId(new List<LineupEntryData>(), "a"));
        }

        // ── FormationDraft leader (§5.3 / §8.1) ──────────────────────────

        private static FormationDraft DraftWith(string leaderId, params string[] ids)
        {
            var preset = new DeckPresetData { InUse = true, LeaderHeroId = leaderId };
            for (int i = 0; i < ids.Length; i++)
            {
                preset.Heroes.Add(new LineupEntryData { HeroId = ids[i], PosX = -300f, PosY = i * 100f });
            }
            return new FormationDraft(preset);
        }

        [Test]
        public void Draft_SetLeader_MarksDirty_AndMovesEffectiveLeader()
        {
            FormationDraft d = DraftWith("", "a", "b");
            Assert.AreEqual("a", d.EffectiveLeaderId);
            Assert.IsTrue(d.SetLeader("b"));
            Assert.AreEqual("b", d.EffectiveLeaderId);
            Assert.AreEqual("b", d.ToPreset().LeaderHeroId, "stored for save / battle draft");
            Assert.IsTrue(d.IsDirty);
        }

        [Test]
        public void Draft_SetLeader_RejectsOutsideLineup_OrAlreadyLeader()
        {
            FormationDraft d = DraftWith("b", "a", "b");
            d.MarkClean();
            Assert.IsFalse(d.SetLeader("zz"));
            Assert.IsFalse(d.SetLeader("b"), "already the leader");
            Assert.IsFalse(d.SetLeader(""));
            Assert.IsFalse(d.IsDirty);
        }

        [Test]
        public void Draft_RemoveLeader_RewritesToNewFirstHero_AndReportsIt()
        {
            FormationDraft d = DraftWith("b", "a", "b", "c");
            Assert.IsTrue(d.Remove("b", out string newLeader));
            Assert.AreEqual("a", newLeader, "new first hero");
            Assert.AreEqual("a", d.LeaderHeroId, "draft leader rewritten in place");
            Assert.AreEqual("a", d.EffectiveLeaderId);
        }

        [Test]
        public void Draft_RemoveImplicitFirstLeader_AlsoHandsOver()
        {
            FormationDraft d = DraftWith("", "a", "b");
            Assert.IsTrue(d.Remove("a", out string newLeader));
            Assert.AreEqual("b", newLeader);
            Assert.AreEqual("b", d.LeaderHeroId);
        }

        [Test]
        public void Draft_RemoveNonLeader_KeepsLeader_NoReport()
        {
            FormationDraft d = DraftWith("b", "a", "b");
            Assert.IsTrue(d.Remove("a", out string newLeader));
            Assert.IsNull(newLeader);
            Assert.AreEqual("b", d.LeaderHeroId);
        }

        [Test]
        public void Draft_RemoveLastHero_ClearsLeader_NoReport()
        {
            FormationDraft d = DraftWith("a", "a");
            Assert.IsTrue(d.Remove("a", out string newLeader));
            Assert.IsNull(newLeader, "nobody to hand over to (no toast)");
            Assert.AreEqual(string.Empty, d.LeaderHeroId);
            Assert.IsNull(d.EffectiveLeaderId);
        }

        // ── Status icons (§8.3.1) ────────────────────────────────────────

        private static LeaderTraitDef Def(LeaderEffectType type, float p1 = 0f, float p2 = 0f, float p3 = 0f) =>
            new LeaderTraitDef(1, type, p1, p2, p3);

        private static LeaderSide Lead(HeroCombatant leader, LeaderTraitDef def)
        {
            leader.LeaderTrait = def;
            return new LeaderSide(leader, def);
        }

        private static uint Mask(HeroCombatant self, in LeaderSide lead, float elapsed, List<HeroCombatant> all) =>
            StatusIconRules.ComputeMask(true, self, in Neutral, in lead, elapsed, all, in Tuning);

        private static bool Has(uint mask, StatusIcon icon) => (mask & StatusIconRules.Bit(icon)) != 0u;

        [Test]
        public void LeaderIcons_AreAppendedSlots_Buff_AndCounted()
        {
            Assert.AreEqual(8, (int)StatusIcon.HealReceivedUp);
            Assert.AreEqual(9, (int)StatusIcon.SkillCooldownDown, "appended last (hero-roster §10.6)");
            Assert.AreEqual(10, StatusIconRules.IconCount);
            Assert.GreaterOrEqual(StatusIconRules.MaxSlots, 6, "given, taken, attack, move, cooldown up + one leader icon");
            Assert.IsFalse(StatusIconRules.IsDebuff(StatusIcon.HealReceivedUp));
            Assert.AreEqual(StatusIconRules.BuffBorder, StatusIconRules.BorderColor(StatusIcon.HealReceivedUp));
            Assert.IsFalse(StatusIconRules.IsDebuff(StatusIcon.SkillCooldownDown));
            Assert.AreEqual(StatusIconRules.BuffBorder, StatusIconRules.BorderColor(StatusIcon.SkillCooldownDown));
        }

        // ── R3 leader effect icons (hero-roster §10.6) ───────────────────

        private static SkillDef Tagged(int id, SkillTag tag1, SkillTag tag2 = SkillTag.None) =>
            new SkillDef(id, id, "S" + id, SkillTargetSide.Enemy, SkillDelivery.Instant, 0f, 0f, 0f, RadiusCenter.Target,
                10f, SkillAutoRule.TargetInRange, 0f, Fxs(Fx(SkillEffectType.Damage, power: 1f)),
                tag1: tag1, tag2: tag2);

        [Test]
        public void MarkHighestHp_TakenUpOnTheMarkedHeroOnly_WhileTheOpposingLeaderLives()
        {
            HeroCombatant hunter = Unit("EL", 1, 500f);
            HeroCombatant marked = Unit("M", 0, 0f);
            HeroCombatant other = Unit("O", 0, 50f);
            var all = new List<HeroCombatant> { hunter, marked, other };
            LeaderSide foe = Lead(hunter, Def(LeaderEffectType.MarkHighestHp, 0.1f));

            uint Marked(HeroCombatant self, HeroCombatant mark) => StatusIconRules.ComputeMask(true, self, in Neutral,
                default(LeaderSide), in foe, mark, 0f, all, in Tuning);

            Assert.IsTrue(Has(Marked(marked, marked), StatusIcon.DamageTakenUp));
            Assert.IsFalse(Has(Marked(other, marked), StatusIcon.DamageTakenUp));
            Assert.IsTrue(Has(Marked(other, other), StatusIcon.DamageTakenUp), "re-pick: the icon moves");
            Assert.IsFalse(Has(Marked(marked, other), StatusIcon.DamageTakenUp));

            hunter.CurrentHp = 0f;
            Assert.IsFalse(Has(Marked(marked, marked), StatusIcon.DamageTakenUp), "leader dead = off");
        }

        [Test]
        public void LeaderAttackCdAndEnemyMoveFactors_LightTheSpeedIcons()
        {
            HeroCombatant h = Unit("A", 0, 0f);
            var all = new List<HeroCombatant> { h };

            h.LeaderAttackCdMul = 0.92f; // BloodScent / SamePersonalityHaste
            Assert.IsTrue(Has(Mask(h, default, 0f, all), StatusIcon.AttackSpeedUp));

            h.LeaderAttackCdMul = 1f;
            h.LeaderEnemyMoveMul = 0.9f; // SlowEnemyRanged
            uint slowed = Mask(h, default, 0f, all);
            Assert.IsTrue(Has(slowed, StatusIcon.MoveSpeedDown));
            Assert.IsFalse(Has(slowed, StatusIcon.AttackSpeedUp));
        }

        [Test]
        public void ProjectileDamageUp_GivenIcon_RangedAlliesOnly_WhileTheLeaderLives()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant melee = Unit("M", 0, 10f);
            HeroCombatant ranged = Unit("R", 0, 20f, projectileSpeed: 1000f);
            var all = new List<HeroCombatant> { leader, melee, ranged };
            LeaderSide side = Lead(leader, Def(LeaderEffectType.ProjectileDamageUp, 0.08f));

            Assert.IsTrue(Has(Mask(ranged, in side, 0f, all), StatusIcon.DamageGivenUp));
            Assert.IsFalse(Has(Mask(melee, in side, 0f, all), StatusIcon.DamageGivenUp));
            leader.CurrentHp = 0f;
            Assert.IsFalse(Has(Mask(ranged, in side, 0f, all), StatusIcon.DamageGivenUp));
        }

        [Test]
        public void SkillDamageUp_GivenIcon_HeroesWithASkillOnly_WhileTheLeaderLives()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant skilled = Unit("S", 0, 10f);
            HeroCombatant plain = Unit("P", 0, 20f);
            Equip(skilled, Tagged(1, SkillTag.Strike));
            var all = new List<HeroCombatant> { leader, skilled, plain };
            LeaderSide side = Lead(leader, Def(LeaderEffectType.SkillDamageUp, 0.1f));

            Assert.IsTrue(Has(Mask(skilled, in side, 0f, all), StatusIcon.DamageGivenUp));
            Assert.IsFalse(Has(Mask(plain, in side, 0f, all), StatusIcon.DamageGivenUp));
            leader.CurrentHp = 0f;
            Assert.IsFalse(Has(Mask(skilled, in side, 0f, all), StatusIcon.DamageGivenUp));
        }

        [Test]
        public void SharedSkillCooldownDown_Icon_OnTagMatchingAlliesAndTheLeader()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant match = Unit("M", 0, 10f);
            HeroCombatant other = Unit("O", 0, 20f);
            Equip(leader, Tagged(16, SkillTag.Dark, SkillTag.Debuff));
            Equip(match, Tagged(17, SkillTag.Dark, SkillTag.Heal));
            Equip(other, Tagged(1, SkillTag.Strike), cls: Tagged(201, SkillTag.Dark)); // class slot does not count
            var all = new List<HeroCombatant> { leader, match, other };
            LeaderSide side = Lead(leader, Def(LeaderEffectType.SharedSkillCooldownDown, 0.15f));

            Assert.IsTrue(Has(Mask(leader, in side, 0f, all), StatusIcon.SkillCooldownDown));
            Assert.IsTrue(Has(Mask(match, in side, 0f, all), StatusIcon.SkillCooldownDown));
            Assert.IsFalse(Has(Mask(other, in side, 0f, all), StatusIcon.SkillCooldownDown));
            leader.CurrentHp = 0f;
            Assert.IsFalse(Has(Mask(match, in side, 0f, all), StatusIcon.SkillCooldownDown));
        }

        [Test]
        public void SkillCooldownIcons_ForcedMarchWithSharedCd_ShowOnlyTheNetDirection()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            Equip(leader, Tagged(1, SkillTag.Strike));
            var all = new List<HeroCombatant> { leader };
            LeaderSide side = Lead(leader, Def(LeaderEffectType.SharedSkillCooldownDown, 0.15f));

            leader.TacticSkillCdMul = 1.25f; // 1.25 x 0.85 = 1.0625 → up only
            uint up = Mask(leader, in side, 0f, all);
            Assert.IsTrue(Has(up, StatusIcon.SkillCooldownUp));
            Assert.IsFalse(Has(up, StatusIcon.SkillCooldownDown));

            leader.TacticSkillCdMul = 1f; // 0.85 → down only
            uint down = Mask(leader, in side, 0f, all);
            Assert.IsTrue(Has(down, StatusIcon.SkillCooldownDown));
            Assert.IsFalse(Has(down, StatusIcon.SkillCooldownUp));

            leader.TacticSkillCdMul = 1f / 0.85f; // product ~1 → neither
            uint flat = Mask(leader, in side, 0f, all);
            Assert.IsFalse(Has(flat, StatusIcon.SkillCooldownUp));
            Assert.IsFalse(Has(flat, StatusIcon.SkillCooldownDown));
        }

        [Test]
        public void LeaderTakenDownAndRangedTakenDown_TakenDownIcon_OnTheirTargets()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant melee = Unit("M", 0, 10f);
            HeroCombatant ranged = Unit("R", 0, 20f, projectileSpeed: 1000f);
            var all = new List<HeroCombatant> { leader, melee, ranged };

            LeaderSide banner = Lead(leader, Def(LeaderEffectType.LeaderTakenDown, 0.15f));
            Assert.IsTrue(Has(Mask(leader, in banner, 0f, all), StatusIcon.DamageTakenDown));
            Assert.IsFalse(Has(Mask(melee, in banner, 0f, all), StatusIcon.DamageTakenDown));

            LeaderSide cover = Lead(leader, Def(LeaderEffectType.RangedTakenDown, 0.1f));
            Assert.IsTrue(Has(Mask(ranged, in cover, 0f, all), StatusIcon.DamageTakenDown));
            Assert.IsFalse(Has(Mask(melee, in cover, 0f, all), StatusIcon.DamageTakenDown));
        }

        [Test]
        public void HealReceivedUp_LitOnlyWithLivingBlessingLeader()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant ally = Unit("A", 0, 50f);
            var all = new List<HeroCombatant> { leader, ally };

            LeaderSide bless = Lead(leader, Def(LeaderEffectType.HealReceivedUp, 0.2f));
            Assert.IsTrue(Has(Mask(ally, in bless, 0f, all), StatusIcon.HealReceivedUp));
            Assert.IsTrue(Has(Mask(leader, in bless, 0f, all), StatusIcon.HealReceivedUp), "the leader itself too");

            LeaderSide other = Lead(leader, Def(LeaderEffectType.MeleeDamageUp, 0.08f));
            Assert.IsFalse(Has(Mask(ally, in other, 0f, all), StatusIcon.HealReceivedUp), "another effect");
            Assert.IsFalse(Has(Mask(ally, default, 0f, all), StatusIcon.HealReceivedUp), "no leader this round");

            leader.CurrentHp = 0f;
            Assert.IsFalse(Has(Mask(ally, in bless, 0f, all), StatusIcon.HealReceivedUp), "leader dead = off at once");
        }

        [Test]
        public void MeleeDamageUp_GivenIcon_MeleeOnly()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant melee = Unit("M", 0, 10f);
            HeroCombatant ranged = Unit("R", 0, 20f, projectileSpeed: 1000f);
            var all = new List<HeroCombatant> { leader, melee, ranged };
            LeaderSide side = Lead(leader, Def(LeaderEffectType.MeleeDamageUp, 0.08f));

            Assert.IsTrue(Has(Mask(melee, in side, 0f, all), StatusIcon.DamageGivenUp));
            Assert.IsFalse(Has(Mask(ranged, in side, 0f, all), StatusIcon.DamageGivenUp));
        }

        [Test]
        public void OpeningRush_GivenAndMoveIcons_FollowTickStartClockAndLeaderMoveMul()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            var all = new List<HeroCombatant> { leader };
            LeaderSide side = Lead(leader, Def(LeaderEffectType.OpeningRush, 10f, 0.2f, 0.1f));

            leader.LeaderMoveMul = 1.2f; // the sim sets it at tick start while the clock is under P1
            uint early = Mask(leader, in side, 9.9f, all);
            Assert.IsTrue(Has(early, StatusIcon.DamageGivenUp));
            Assert.IsTrue(Has(early, StatusIcon.MoveSpeedUp));

            leader.LeaderMoveMul = 1f;
            uint late = Mask(leader, in side, 10f, all);
            Assert.IsFalse(Has(late, StatusIcon.DamageGivenUp), "tick-start elapsed == P1 = off");
            Assert.IsFalse(Has(late, StatusIcon.MoveSpeedUp));
        }

        [Test]
        public void LeaderAura_TakenDownIcon_ByHeroPosition_BoundaryInclusive()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant near = Unit("N", 0, 400f);   // exactly the radius
            HeroCombatant far = Unit("F", 0, 401f);
            var all = new List<HeroCombatant> { leader, near, far };
            LeaderSide side = Lead(leader, Def(LeaderEffectType.LeaderAuraTakenDown, 400f, 0.1f));

            Assert.IsTrue(Has(Mask(leader, in side, 0f, all), StatusIcon.DamageTakenDown), "the leader itself (distance 0)");
            Assert.IsTrue(Has(Mask(near, in side, 0f, all), StatusIcon.DamageTakenDown));
            Assert.IsFalse(Has(Mask(far, in side, 0f, all), StatusIcon.DamageTakenDown));
        }

        [Test]
        public void GuardOath_TakenDownIcon_WhileTicksRemain()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            HeroCombatant ally = Unit("A", 0, 50f);
            var all = new List<HeroCombatant> { leader, ally };
            LeaderSide side = Lead(leader, Def(LeaderEffectType.GuardOath, 0.3f, 3f, 0.4f));

            Assert.IsFalse(Has(Mask(ally, in side, 0f, all), StatusIcon.DamageTakenDown));
            ally.GuardOathTicks = 90;
            Assert.IsTrue(Has(Mask(ally, in side, 0f, all), StatusIcon.DamageTakenDown));
            ally.GuardOathTicks = 0;
            Assert.IsFalse(Has(Mask(ally, in side, 0f, all), StatusIcon.DamageTakenDown));
        }

        [Test]
        public void ExecuteDamageUp_NeverLightsTheGivenIcon_TargetDependent()
        {
            HeroCombatant leader = Unit("L", 0, 0f);
            var all = new List<HeroCombatant> { leader };
            LeaderSide side = Lead(leader, Def(LeaderEffectType.ExecuteDamageUp, 0.5f, 0.1f));
            Assert.IsFalse(Has(Mask(leader, in side, 0f, all), StatusIcon.DamageGivenUp));
        }

        [Test]
        public void NoLeader_LeaderAwareMask_EqualsTheTacticOnlyMask()
        {
            HeroCombatant h = Unit("A", 0, 0f);
            var all = new List<HeroCombatant> { h };
            var allIn = new TacticSide(MoveTactic.None, OpTactic.AllIn, null);
            Assert.AreEqual(StatusIconRules.ComputeMask(true, h, in allIn, all, in Tuning),
                StatusIconRules.ComputeMask(true, h, in allIn, default(LeaderSide), 0f, all, in Tuning));
        }

        // ── Floating text (§8.3.1 / §8.3.2) ──────────────────────────────

        [Test]
        public void LeaderProc_KindAndText_OnlyGuardOathAndRefund()
        {
            Assert.AreEqual(FloatingTextKind.LeaderProc, FloatingTextRules.DecideLeaderProc(LeaderEffectType.GuardOath));
            Assert.AreEqual(FloatingTextKind.LeaderProc, FloatingTextRules.DecideLeaderProc(LeaderEffectType.SkillKillRefund));
            Assert.AreEqual(FloatingTextKind.LeaderProc, FloatingTextRules.DecideLeaderProc(LeaderEffectType.SkillCastRefund));
            Assert.AreEqual("수호", FloatingTextRules.LeaderProcText(LeaderEffectType.GuardOath));
            Assert.AreEqual("쿨다운↓", FloatingTextRules.LeaderProcText(LeaderEffectType.SkillKillRefund));
            Assert.AreEqual("쿨다운↓", FloatingTextRules.LeaderProcText(LeaderEffectType.SkillCastRefund), "마력 순환 (§8.3.1)");
            foreach (LeaderEffectType t in new[]
            {
                LeaderEffectType.None, LeaderEffectType.KillHeal, LeaderEffectType.MeleeDamageUp, LeaderEffectType.OpeningRush,
                LeaderEffectType.HealReceivedUp, LeaderEffectType.LeaderAuraTakenDown, LeaderEffectType.ExecuteDamageUp,
            })
            {
                Assert.AreEqual(FloatingTextKind.None, FloatingTextRules.DecideLeaderProc(t), t.ToString());
                Assert.AreEqual(string.Empty, FloatingTextRules.LeaderProcText(t), t.ToString());
            }
        }

        [Test]
        public void LeaderProcStyle_WhiteAtHealSize_AndNoNumberFormat()
        {
            FloatingTextRules.Style s = FloatingTextRules.StyleOf(FloatingTextKind.LeaderProc);
            Assert.AreEqual(Color.white, s.Color);
            Assert.AreEqual(FloatingTextRules.StyleOf(FloatingTextKind.Heal).FontSize, s.FontSize, Eps);
            Assert.AreEqual(string.Empty, FloatingTextRules.Format(FloatingTextKind.LeaderProc, 5f), "the text is passed in");
        }

        [Test]
        public void KillHeal_ShowsAsHealNumber_WithTheExistingSkipRule()
        {
            Assert.IsTrue(FloatingTextRules.LeaderEffectShowsHeal(LeaderEffectType.KillHeal));
            Assert.IsFalse(FloatingTextRules.LeaderEffectShowsHeal(LeaderEffectType.GuardOath));
            Assert.IsFalse(FloatingTextRules.LeaderEffectShowsHeal(LeaderEffectType.HealReceivedUp));
            Assert.IsFalse(FloatingTextRules.ShouldShowHeal(0.4f), "< 0.5 skipped as for any heal");
            Assert.IsTrue(FloatingTextRules.ShouldShowHeal(12f));
        }

        [Test]
        public void HealShareAndSacrificeHeal_ShowAsHealNumbers_NoNewFloatingText()
        {
            Assert.IsTrue(FloatingTextRules.LeaderEffectShowsHeal(LeaderEffectType.HealShare));
            Assert.IsTrue(FloatingTextRules.LeaderEffectShowsHeal(LeaderEffectType.SacrificeHeal));
            Assert.IsFalse(FloatingTextRules.LeaderEffectShowsHeal(LeaderEffectType.SharedSkillCooldownDown),
                "its amount is seconds, not HP");
            Assert.IsFalse(FloatingTextRules.ShouldShowHeal(0f), "a full-HP recipient shows nothing");
            foreach (LeaderEffectType t in new[]
            {
                LeaderEffectType.OpTacticAmplify, LeaderEffectType.MarkHighestHp, LeaderEffectType.SacrificeHeal,
            })
            {
                Assert.AreEqual(FloatingTextKind.None, FloatingTextRules.DecideLeaderProc(t), t.ToString());
            }
        }

        [Test]
        public void DisplayDamage_AppliedMinusAbsorbed_OverkillShownInFull()
        {
            // HP 25 target, final damage 120: the number is 120, not the 25 HP actually lost (skills §13.2).
            Assert.AreEqual(120f, FloatingTextRules.DisplayDamage(120f, 0f), Eps);
            Assert.AreEqual(60f, FloatingTextRules.DisplayDamage(120f, 60f), Eps, "shield took 60");
            Assert.AreEqual(0f, FloatingTextRules.DisplayDamage(50f, 80f), Eps, "never negative");
            Assert.AreEqual(0f, FloatingTextRules.DisplayDamage(float.NaN, 0f), Eps);
        }

        [Test]
        public void AbsorbDecision_StillOnHpLostAndAbsorbed()
        {
            // Overkill with no shield: a normal number kind. Everything absorbed: 흡수, whatever the final damage.
            Assert.AreEqual(FloatingTextKind.BasicDamage, FloatingTextRules.DecideDamage(25f, 0f, DamageSource.Basic, false));
            Assert.AreEqual(FloatingTextKind.Absorb, FloatingTextRules.DecideDamage(0f, 120f, DamageSource.Basic, false));
            Assert.AreEqual("흡수", FloatingTextRules.Format(FloatingTextKind.Absorb, FloatingTextRules.DisplayDamage(120f, 120f)));
        }

        [Test]
        public void SplitDamage_Overkill_HpTwentyFive_Final120_Bonus20_Shows100Plus20()
        {
            float s = FloatingTextRules.DisplayDamage(120f, 0f);
            FloatingTextRules.SplitDamage(s, 20f, 120f, out float main, out float bonus);
            Assert.AreEqual("100", FloatingTextRules.Format(FloatingTextKind.BasicDamage, main));
            Assert.AreEqual("+20", FloatingTextRules.FormatBonus(bonus));
        }

        [Test]
        public void SplitDamage_PartialShield_AbsorbedSixty_Shows50Plus10()
        {
            float s = FloatingTextRules.DisplayDamage(120f, 60f); // S = 60
            FloatingTextRules.SplitDamage(s, 20f, 120f, out float main, out float bonus);
            Assert.AreEqual(50f, main, Eps);
            Assert.AreEqual(10f, bonus, Eps, "B = 20 × 60 / 120");
        }

        [Test]
        public void SplitDamage_BonusRoundsBelowOne_NoPopup_MainKeepsTheWholeS()
        {
            FloatingTextRules.SplitDamage(100f, 0.4f, 100f, out float main, out float bonus);
            Assert.AreEqual(0f, bonus, Eps);
            Assert.AreEqual(100f, main, Eps, "nothing is subtracted when no bonus is shown");
            Assert.IsFalse(FloatingTextRules.ShouldShowBonus(bonus));
        }

        [Test]
        public void SplitDamage_EdgeInputs_NoBonus()
        {
            FloatingTextRules.SplitDamage(20f, -5f, 20f, out float main, out float bonus);
            Assert.AreEqual(0f, bonus, Eps);
            Assert.AreEqual(20f, main, Eps);
            FloatingTextRules.SplitDamage(20f, float.NaN, 20f, out main, out bonus);
            Assert.AreEqual(0f, bonus, Eps);
            FloatingTextRules.SplitDamage(20f, 5f, 0f, out main, out bonus);
            Assert.AreEqual(0f, bonus, Eps, "final damage 0 → B 0");
            FloatingTextRules.SplitDamage(0f, 5f, 20f, out main, out bonus);
            Assert.AreEqual(0f, bonus, Eps, "nothing shown = nothing to split");
            FloatingTextRules.SplitDamage(20f, 50f, 20f, out main, out bonus);
            Assert.AreEqual(20f, bonus, Eps, "clamped to S");
            Assert.AreEqual(0f, main, Eps);
        }

        [Test]
        public void Dot_NeverSplits()
        {
            Assert.IsFalse(FloatingTextRules.SplitsBonus(FloatingTextKind.Dot));
        }

        [Test]
        public void HealReceivedUp_AlsoLitOnTheEnemyTeam()
        {
            HeroCombatant leader = Unit("EL", 1, 0f);
            HeroCombatant ally = Unit("EA", 1, 50f);
            var all = new List<HeroCombatant> { leader, ally };
            LeaderSide bless = Lead(leader, Def(LeaderEffectType.HealReceivedUp, 0.2f));
            Assert.IsTrue(Has(Mask(ally, in bless, 0f, all), StatusIcon.HealReceivedUp), "enemy team: same rule (D8 shows effects)");
        }

        [Test]
        public void Bonus_OmittedBelowOneRounded_FormattedAsPlusN()
        {
            Assert.IsFalse(FloatingTextRules.ShouldShowBonus(0f));
            Assert.IsFalse(FloatingTextRules.ShouldShowBonus(0.4f));
            Assert.IsTrue(FloatingTextRules.ShouldShowBonus(0.6f));
            Assert.IsTrue(FloatingTextRules.ShouldShowBonus(1f));
            Assert.AreEqual("+12", FloatingTextRules.FormatBonus(12.4f));
            Assert.AreEqual("+13", FloatingTextRules.FormatBonus(12.6f));
        }

        [Test]
        public void Bonus_OnlyBasicAndSkillNumbersSplit_DotNever()
        {
            Assert.IsTrue(FloatingTextRules.SplitsBonus(FloatingTextKind.BasicDamage));
            Assert.IsTrue(FloatingTextRules.SplitsBonus(FloatingTextKind.BasicCrit));
            Assert.IsTrue(FloatingTextRules.SplitsBonus(FloatingTextKind.SkillDamage));
            Assert.IsTrue(FloatingTextRules.SplitsBonus(FloatingTextKind.SkillCrit));
            Assert.IsFalse(FloatingTextRules.SplitsBonus(FloatingTextKind.Dot));
            Assert.IsFalse(FloatingTextRules.SplitsBonus(FloatingTextKind.Absorb));
            Assert.IsFalse(FloatingTextRules.SplitsBonus(FloatingTextKind.Miss));
            Assert.IsFalse(FloatingTextRules.SplitsBonus(FloatingTextKind.Heal));
        }

        [Test]
        public void BonusStyle_OrangeAtThreeQuartersOfTheMainSize()
        {
            foreach (FloatingTextKind kind in new[] { FloatingTextKind.BasicDamage, FloatingTextKind.SkillCrit })
            {
                FloatingTextRules.Style b = FloatingTextRules.BonusStyle(kind);
                Assert.AreEqual(1f, b.Color.r, Eps);
                Assert.AreEqual(154f / 255f, b.Color.g, Eps);
                Assert.AreEqual(60f / 255f, b.Color.b, Eps);
                Assert.AreEqual(FloatingTextRules.StyleOf(kind).FontSize * 0.75f, b.FontSize, Eps, kind.ToString());
            }
        }

        [Test]
        public void BonusOffset_IsRightOfCentre_AndGrowsWithTextLength()
        {
            float shortMain = FloatingTextRules.BonusOffsetX("9", 2.8f, "+1", 2.1f);
            float longMain = FloatingTextRules.BonusOffsetX("9999", 2.8f, "+1", 2.1f);
            Assert.Greater(shortMain, 0f);
            Assert.Greater(longMain, shortMain);
        }

        // (2026-11-26: the result-screen leader phrases / rows were removed, §8.6 — aggregation only.)
    }
}
