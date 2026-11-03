using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// skills spec §13 (K3) — the pure / light presentation logic: one-damage-one-number gate, floating text
    /// rules, catalog lookups and colors, status aura mask, skill projectile kind, placeholder VFX + floating
    /// text pools, and the catalog preload. Everything runs without a scene or the Animator player loop.
    /// </summary>
    public class SkillPresentationTests
    {
        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object o in _made) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            _made.Clear();
        }

        private T Track<T>(T o) where T : UnityEngine.Object
        {
            _made.Add(o);
            return o;
        }

        // ── DamageNumberGate: one damage event = one number ──────────────

        [Test]
        public void Gate_RecordThenTake_ReturnsRealHpLossOnce()
        {
            var gate = new DamageNumberGate();
            HeroCombatant a = SkillTestSupport.Unit("a", 0, 0f);

            gate.Record(a, 30f, 12f);

            Assert.IsTrue(gate.TryTake(a, out float hp, out float absorbed));
            Assert.AreEqual(30f, hp);
            Assert.AreEqual(12f, absorbed);
            Assert.IsFalse(gate.TryTake(a, out _, out _), "consumed — a second source event must not show again");
            Assert.IsFalse(gate.HasPending);
        }

        [Test]
        public void Gate_WrongTarget_DoesNotConsume()
        {
            var gate = new DamageNumberGate();
            HeroCombatant a = SkillTestSupport.Unit("a", 0, 0f);
            HeroCombatant b = SkillTestSupport.Unit("b", 1, 100f);

            gate.Record(a, 5f, 0f);

            Assert.IsFalse(gate.TryTake(b, out _, out _));
            Assert.IsTrue(gate.TryTake(a, out _, out _));
        }

        [Test]
        public void Gate_Discard_DropsStaleRecord_EvadeShowsNoNumber()
        {
            var gate = new DamageNumberGate();
            HeroCombatant a = SkillTestSupport.Unit("a", 0, 0f);

            gate.Record(a, 5f, 0f);
            gate.Discard();

            Assert.IsFalse(gate.TryTake(a, out _, out _));
        }

        // ── FloatingTextRules ────────────────────────────────────────────

        [TestCase(40f, 0f, DamageSource.Basic, false, FloatingTextKind.BasicDamage)]
        [TestCase(40f, 0f, DamageSource.Basic, true, FloatingTextKind.BasicCrit)]
        [TestCase(40f, 0f, DamageSource.Skill, false, FloatingTextKind.SkillDamage)]
        [TestCase(40f, 0f, DamageSource.Skill, true, FloatingTextKind.SkillCrit)]
        [TestCase(10f, 0f, DamageSource.Dot, false, FloatingTextKind.Dot)]
        [TestCase(10f, 0f, DamageSource.Dot, true, FloatingTextKind.Dot)]
        [TestCase(0f, 25f, DamageSource.Basic, false, FloatingTextKind.Absorb)]
        [TestCase(0f, 25f, DamageSource.Skill, true, FloatingTextKind.Absorb)]
        [TestCase(0f, 25f, DamageSource.Dot, false, FloatingTextKind.Absorb)]
        [TestCase(0f, 0f, DamageSource.Basic, false, FloatingTextKind.None)]
        public void DecideDamage_KindBySourceCritAndAbsorb(float hpLost, float absorbed, DamageSource source, bool crit,
            FloatingTextKind expected)
        {
            Assert.AreEqual(expected, FloatingTextRules.DecideDamage(hpLost, absorbed, source, crit));
        }

        [Test]
        public void DecideDamage_PartialAbsorb_ShowsTheRemainingHpLoss_NotAbsorb()
        {
            Assert.AreEqual(FloatingTextKind.SkillDamage, FloatingTextRules.DecideDamage(15f, 10f, DamageSource.Skill, false));
        }

        [Test]
        public void Format_RoundsAndNeverShowsZeroForARealLoss()
        {
            Assert.AreEqual("120", FloatingTextRules.Format(FloatingTextKind.BasicDamage, 119.6f));
            Assert.AreEqual("1", FloatingTextRules.Format(FloatingTextKind.Dot, 0.2f));
            Assert.AreEqual("+150", FloatingTextRules.Format(FloatingTextKind.Heal, 150.2f));
            Assert.AreEqual("흡수", FloatingTextRules.Format(FloatingTextKind.Absorb, 0f));
            Assert.AreEqual("MISS", FloatingTextRules.Format(FloatingTextKind.Miss, 0f));
            Assert.AreEqual(string.Empty, FloatingTextRules.Format(FloatingTextKind.None, 5f));
        }

        [Test]
        public void ShouldShowHeal_SkipsNothingRestored()
        {
            Assert.IsFalse(FloatingTextRules.ShouldShowHeal(0f));
            Assert.IsFalse(FloatingTextRules.ShouldShowHeal(0.4f));
            Assert.IsTrue(FloatingTextRules.ShouldShowHeal(0.5f));
        }

        [Test]
        public void StyleOf_CritIsBiggerThanNormal_AndEveryKindHasAVisibleStyle()
        {
            Assert.Greater(FloatingTextRules.StyleOf(FloatingTextKind.BasicCrit).FontSize,
                FloatingTextRules.StyleOf(FloatingTextKind.BasicDamage).FontSize);
            Assert.Greater(FloatingTextRules.StyleOf(FloatingTextKind.SkillCrit).FontSize,
                FloatingTextRules.StyleOf(FloatingTextKind.SkillDamage).FontSize);
            Assert.Greater(FloatingTextRules.StyleOf(FloatingTextKind.SkillName).FontSize,
                FloatingTextRules.StyleOf(FloatingTextKind.BasicDamage).FontSize);
            foreach (FloatingTextKind kind in FloatingTextRules.AllKinds)
            {
                Assert.Greater(FloatingTextRules.StyleOf(kind).FontSize, 0f, kind.ToString());
                Assert.AreEqual(1f, FloatingTextRules.StyleOf(kind).Color.a, kind.ToString());
            }
        }

        [Test]
        public void Curve_HoldsThenFades_AndRisesWithEaseOut()
        {
            Assert.AreEqual(1f, FloatingTextRules.AlphaAt(0f));
            Assert.AreEqual(1f, FloatingTextRules.AlphaAt(0.3f));
            Assert.AreEqual(0f, FloatingTextRules.AlphaAt(1f), 1e-5f);
            Assert.Less(FloatingTextRules.AlphaAt(0.7f), 1f);

            Assert.AreEqual(0f, FloatingTextRules.RiseAt(0f, 2f));
            Assert.AreEqual(2f, FloatingTextRules.RiseAt(1f, 2f), 1e-5f);
            Assert.Greater(FloatingTextRules.RiseAt(0.5f, 2f), 1f, "ease-out: more than half the height by mid-life");

            Assert.AreEqual(0.5f, FloatingTextRules.Progress(0.4f, 0.8f), 1e-5f);
            Assert.AreEqual(1f, FloatingTextRules.Progress(5f, 0.8f));
            Assert.AreEqual(1f, FloatingTextRules.Progress(0f, 0f));
        }

        [Test]
        public void StaggerX_CyclesAroundZero_AndHandlesNegativeCounters()
        {
            Assert.AreEqual(-0.5f, FloatingTextRules.StaggerX(0, 0.5f));
            Assert.AreEqual(0f, FloatingTextRules.StaggerX(1, 0.5f));
            Assert.AreEqual(0.5f, FloatingTextRules.StaggerX(2, 0.5f));
            Assert.AreEqual(-0.5f, FloatingTextRules.StaggerX(3, 0.5f));
            Assert.AreEqual(0.5f, FloatingTextRules.StaggerX(-1, 0.5f));
        }

        // ── SkillVisualCatalog ───────────────────────────────────────────

        private SkillVisualCatalog MakeCatalog(params SkillVisualEntry[] skills)
        {
            var catalog = Track(ScriptableObject.CreateInstance<SkillVisualCatalog>());
            catalog.SetEntries(skills, new[]
            {
                new StatusVisualEntry(StatusKind.Poison, new Color(0.1f, 0.2f, 0.3f, 1f)),
                new StatusVisualEntry(StatusKind.Haste, new Color(1f, 1f, 1f, 0f)),
            });
            return catalog;
        }

        [TestCase(1, 1)]
        [TestCase(7, 7)]
        [TestCase(101, 1)]
        [TestCase(107, 7)]
        [TestCase(199, 99)]
        [TestCase(201, 201)]
        [TestCase(205, 205)]
        public void BaseIdOf_EnhancedMapsToBase_ClassAndBaseUnchanged(int id, int expected)
        {
            Assert.AreEqual(expected, SkillVisualCatalog.BaseIdOf(id));
        }

        [Test]
        public void Find_EnhancedId_ResolvesToBaseEntry_ClassHasNoFallback()
        {
            var strike = new SkillVisualEntry(1, null, Color.red);
            var sweep = new SkillVisualEntry(201, null, Color.green);
            SkillVisualCatalog catalog = MakeCatalog(strike, sweep);

            Assert.AreSame(strike, catalog.Find(1));
            Assert.AreSame(strike, catalog.Find(101), "enhanced skills use the base id's entry (§13.3)");
            Assert.AreSame(sweep, catalog.Find(201));
            Assert.IsNull(catalog.Find(2), "no entry authored");
            Assert.IsNull(catalog.Find(301));
        }

        [Test]
        public void Find_ExactEntryWinsOverBaseFallback()
        {
            var baseEntry = new SkillVisualEntry(1, null, Color.red);
            var exact = new SkillVisualEntry(101, null, Color.blue);
            SkillVisualCatalog catalog = MakeCatalog(baseEntry, exact);

            Assert.AreSame(exact, catalog.Find(101));
            Assert.AreSame(baseEntry, catalog.Find(1));
        }

        [Test]
        public void ResolveColor_UsesEntry_ElseDefault_NullCatalogSafe()
        {
            SkillVisualCatalog catalog = MakeCatalog(new SkillVisualEntry(1, null, new Color(0.2f, 0.4f, 0.6f, 1f)),
                new SkillVisualEntry(2, null, new Color(1f, 1f, 1f, 0f)));

            Assert.AreEqual(new Color(0.2f, 0.4f, 0.6f, 1f), SkillVisualCatalog.ResolveColor(catalog, 1));
            Assert.AreEqual(new Color(0.2f, 0.4f, 0.6f, 1f), SkillVisualCatalog.ResolveColor(catalog, 101), "enhanced -> base entry color");
            Assert.AreEqual(SkillVisualCatalog.DefaultColorFor(2), SkillVisualCatalog.ResolveColor(catalog, 2), "alpha 0 = unset");
            Assert.AreEqual(SkillVisualCatalog.DefaultColorFor(3), SkillVisualCatalog.ResolveColor(catalog, 3), "no entry");
            Assert.AreEqual(SkillVisualCatalog.DefaultColorFor(1), SkillVisualCatalog.ResolveColor(null, 1), "missing catalog = all placeholders");
        }

        [Test]
        public void ResolveStatusColor_UsesEntry_ElseDefault_EveryKindHasADefault()
        {
            SkillVisualCatalog catalog = MakeCatalog();

            Assert.AreEqual(new Color(0.1f, 0.2f, 0.3f, 1f), SkillVisualCatalog.ResolveStatusColor(catalog, StatusKind.Poison));
            Assert.AreEqual(SkillVisualCatalog.DefaultStatusColor(StatusKind.Haste),
                SkillVisualCatalog.ResolveStatusColor(catalog, StatusKind.Haste), "alpha 0 = unset");
            foreach (StatusKind kind in Enum.GetValues(typeof(StatusKind)))
            {
                Assert.AreNotEqual(Color.white, SkillVisualCatalog.DefaultStatusColor(kind), $"{kind} (incl. DefenseDown) needs a color");
                Assert.AreEqual(SkillVisualCatalog.DefaultStatusColor(kind), SkillVisualCatalog.ResolveStatusColor(null, kind));
            }
        }

        [Test]
        public void DefaultColor_EverySpecSkillHasOne()
        {
            int[] ids = { 1, 2, 3, 4, 5, 6, 7, 201, 202, 203, 204, 205 };
            foreach (int id in ids)
            {
                Assert.AreNotEqual(Color.white, SkillVisualCatalog.DefaultColorFor(id), $"skill {id}");
            }
        }

        [Test]
        public void ResolveScale_EnhancedUsesEntryScale_BaseIsOne()
        {
            SkillVisualCatalog catalog = MakeCatalog(new SkillVisualEntry(1, null, Color.red, 1.7f));
            SkillDef baseSkill = SkillTestSupport.Skill(1, SkillTestSupport.Fxs());
            SkillDef enhanced = SkillTestSupport.Skill(101, SkillTestSupport.Fxs(), baseId: 1);

            Assert.AreEqual(1f, SkillVisualCatalog.ResolveScale(catalog, baseSkill));
            Assert.AreEqual(1.7f, SkillVisualCatalog.ResolveScale(catalog, enhanced));
            Assert.AreEqual(SkillVisualEntry.DefaultEnhancedScale, SkillVisualCatalog.ResolveScale(null, enhanced), "no catalog -> default 1.3");
            Assert.AreEqual(1f, SkillVisualCatalog.ResolveScale(catalog, null));
        }

        // ── Status aura mask / skill projectile / contract ───────────────

        [Test]
        public void StatusMask_SetClearAndTheKindCountMatchesTheEnum()
        {
            Assert.AreEqual(Enum.GetValues(typeof(StatusKind)).Length, StatusVfxView.KindCount,
                "StatusVfxView.KindCount must cover every StatusKind (DefenseDown was appended in K1)");

            uint m = 0;
            m = StatusVfxView.With(m, StatusKind.DefenseDown);
            m = StatusVfxView.With(m, StatusKind.Shield);
            Assert.IsTrue(StatusVfxView.IsOn(m, StatusKind.DefenseDown));
            Assert.IsTrue(StatusVfxView.IsOn(m, StatusKind.Shield));
            Assert.IsFalse(StatusVfxView.IsOn(m, StatusKind.Haste));

            m = StatusVfxView.Without(m, StatusKind.Shield);
            Assert.IsFalse(StatusVfxView.IsOn(m, StatusKind.Shield));
            Assert.IsTrue(StatusVfxView.IsOn(m, StatusKind.DefenseDown), "other kinds stay on");
        }

        [Test]
        public void StatusVfxView_ShowIsIdempotent_HideAndClearAllTurnOff_NoPoolIsSafe()
        {
            StatusVfxView view = Track(new GameObject("Hero")).AddComponent<StatusVfxView>();

            view.Show(StatusKind.Haste);
            view.Show(StatusKind.Haste); // refresh keeps it
            view.Show(StatusKind.DefenseDown);
            Assert.IsTrue(StatusVfxView.IsOn(view.ActiveMask, StatusKind.Haste));
            Assert.IsTrue(StatusVfxView.IsOn(view.ActiveMask, StatusKind.DefenseDown));

            view.Hide(StatusKind.Haste);
            Assert.IsFalse(StatusVfxView.IsOn(view.ActiveMask, StatusKind.Haste));

            view.ClearAll();
            view.ClearAll(); // idempotent (death + round start both call it)
            Assert.AreEqual(0u, view.ActiveMask);
        }

        [Test]
        public void ComputeMask_ReadsShieldTauntStatModAndDot_AnyOfAKindKeepsIt()
        {
            HeroCombatant taunter = SkillTestSupport.Unit("t", 1, 0f);
            HeroCombatant c = SkillTestSupport.Unit("c", 0, 0f);
            Assert.AreEqual(0u, StatusVfxView.ComputeMask(c));
            Assert.AreEqual(0u, StatusVfxView.ComputeMask(null));

            c.ShieldTicks = 5;
            c.TauntedBy = taunter;
            c.TauntTicks = 3;
            c.Statuses.Add(new StatusEffect { Type = SkillEffectType.StatMod, Stat = StatKind.MoveSpeed, Value = 0.6f, TicksRemaining = 5 });
            c.Statuses.Add(new StatusEffect { Type = SkillEffectType.StatMod, Stat = StatKind.Defense, Value = 0.7f, TicksRemaining = 5 });
            c.Statuses.Add(new StatusEffect { Type = SkillEffectType.DoT, Value = 3f, TicksRemaining = 5 });
            uint mask = StatusVfxView.ComputeMask(c);
            Assert.IsTrue(StatusVfxView.IsOn(mask, StatusKind.Shield));
            Assert.IsTrue(StatusVfxView.IsOn(mask, StatusKind.Taunt));
            Assert.IsTrue(StatusVfxView.IsOn(mask, StatusKind.Slow));
            Assert.IsTrue(StatusVfxView.IsOn(mask, StatusKind.DefenseDown));
            Assert.IsTrue(StatusVfxView.IsOn(mask, StatusKind.Poison));
            Assert.IsFalse(StatusVfxView.IsOn(mask, StatusKind.Haste));

            // A second Slow source ends — the first still shows the aura (the bug the reconcile fixes).
            c.Statuses.Add(new StatusEffect { Type = SkillEffectType.StatMod, Stat = StatKind.MoveSpeed, Value = 0.8f, TicksRemaining = 9 });
            c.Statuses.RemoveAt(0);
            Assert.IsTrue(StatusVfxView.IsOn(StatusVfxView.ComputeMask(c), StatusKind.Slow));

            c.ShieldTicks = 0;
            Assert.IsFalse(StatusVfxView.IsOn(StatusVfxView.ComputeMask(c), StatusKind.Shield));
        }

        [TestCase(StatKind.MoveSpeed, 1.4f, StatusKind.Haste)]
        [TestCase(StatKind.MoveSpeed, 0.6f, StatusKind.Slow)]
        [TestCase(StatKind.AttackCooldown, 0.7f, StatusKind.Haste)]
        [TestCase(StatKind.AttackCooldown, 1.3f, StatusKind.Slow)]
        [TestCase(StatKind.Defense, 1.5f, StatusKind.DefenseUp)]
        [TestCase(StatKind.Defense, 0.7f, StatusKind.DefenseDown)]
        public void KindOfStatMod_MapsByGameplayMeaning(StatKind stat, float mul, StatusKind expected)
        {
            Assert.AreEqual(expected, StatusVfxView.KindOfStatMod(stat, mul));
        }

        [Test]
        public void Reconcile_TurnsAurasOnAndOffToMatchTheWantedMask()
        {
            StatusVfxView view = Track(new GameObject("Hero")).AddComponent<StatusVfxView>();

            view.Reconcile(StatusVfxView.With(StatusVfxView.With(0u, StatusKind.Haste), StatusKind.Poison));
            Assert.IsTrue(StatusVfxView.IsOn(view.ActiveMask, StatusKind.Haste));
            Assert.IsTrue(StatusVfxView.IsOn(view.ActiveMask, StatusKind.Poison));

            view.Reconcile(StatusVfxView.With(0u, StatusKind.Poison));
            Assert.IsFalse(StatusVfxView.IsOn(view.ActiveMask, StatusKind.Haste));
            Assert.IsTrue(StatusVfxView.IsOn(view.ActiveMask, StatusKind.Poison));

            view.Reconcile(0u);
            Assert.AreEqual(0u, view.ActiveMask);
        }

        [TestCase(ProjectileKind.None, ProjectileKind.MagicOrb)]
        [TestCase(ProjectileKind.Arrow, ProjectileKind.Arrow)]
        [TestCase(ProjectileKind.MagicOrb, ProjectileKind.MagicOrb)]
        [TestCase(ProjectileKind.LightOrb, ProjectileKind.LightOrb)]
        public void SkillProjectileKind_CasterKindElseMagicOrb(ProjectileKind caster, ProjectileKind expected)
        {
            Assert.AreEqual(expected, ProjectilePool.SkillProjectileKind(caster));
        }

        // ── Placeholder VFX pool ─────────────────────────────────────────

        [Test]
        public void VfxPool_PlayReturnReuse_AndAttachLoop()
        {
            // Inject a material (built-in Sprites/Default always ships with the editor) so the pool logic is covered
            // whether or not the URP particle shader is found — a missing shader fails loudly, never skips.
            Shader shader = Shader.Find("Sprites/Default");
            Assert.IsNotNull(shader, "built-in Sprites/Default shader missing");
            var material = Track(new Material(shader));
            PlaceholderVfxPool pool = Track(new GameObject("Pool")).AddComponent<PlaceholderVfxPool>();
            pool.Init(null, material);
            Assert.IsTrue(pool.HasMaterial);

            PlaceholderVfx burst = pool.PlayAt(PlaceholderVfxKind.Burst, new Vector3(1f, 0f, 2f), Color.red, 1.3f);
            Assert.IsNotNull(burst);
            Assert.AreEqual(1, pool.ActiveCount);
            Assert.AreEqual(new Vector3(1f, 0f, 2f), burst.transform.position);
            Assert.AreEqual(1.3f, burst.transform.localScale.x, 1e-5f);

            pool.Return(burst);
            pool.Return(burst); // idempotent
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.IsFalse(burst.gameObject.activeSelf);

            PlaceholderVfx again = pool.PlayAt(PlaceholderVfxKind.Burst, Vector3.zero, Color.blue);
            Assert.AreSame(burst, again, "pooled instance reused");

            Transform hero = Track(new GameObject("Hero")).transform;
            PlaceholderVfx loop = pool.AttachLoop(hero, new Vector3(0f, 1f, 0f), Color.green);
            Assert.IsNotNull(loop);
            Assert.AreSame(hero, loop.transform.parent);
            Assert.IsNull(pool.PlayAt(PlaceholderVfxKind.Loop, Vector3.zero, Color.white), "loops are attached, not played at a point");

            pool.ReleaseAll();
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreNotSame(hero, loop.transform.parent, "a returned loop is re-homed off the hero");
        }

        // ── Floating text pool ───────────────────────────────────────────

        [Test]
        public void FloatingTextPool_ShowFadesOutAndRecycles()
        {
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("no font assigned"));
            FloatingTextPool pool = Track(new GameObject("Text")).AddComponent<FloatingTextPool>();

            pool.Show(FloatingTextKind.BasicDamage, "42", Vector3.zero);
            pool.Show(FloatingTextKind.None, "ignored", Vector3.zero);
            pool.Show(FloatingTextKind.Miss, string.Empty, Vector3.zero);
            Assert.AreEqual(1, pool.ActiveCount);

            pool.Step(0.4f);
            Assert.AreEqual(1, pool.ActiveCount, "still within the 0.8s life");
            pool.Step(0.5f);
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreEqual(1, pool.FreeCount, "recycled, not destroyed");

            pool.Show(FloatingTextKind.Absorb, FloatingTextRules.AbsorbText, Vector3.zero);
            Assert.AreEqual(0, pool.FreeCount, "the pooled item was reused");
        }

        // ── Boot preload: a missing catalog never throws ─────────────────

        private sealed class FakeAssets : IAssetService
        {
            public SkillVisualCatalog Catalog;
            public int PreloadCalls;

            public void Load<T>(object key, Action<T> onLoaded) where T : UnityEngine.Object =>
                onLoaded(Catalog as T);

            public bool TryGet<T>(object key, out T asset) where T : UnityEngine.Object
            {
                asset = Catalog as T;
                return asset != null;
            }

            public void Preload(IReadOnlyList<object> keys, Action onComplete)
            {
                PreloadCalls++;
                onComplete?.Invoke();
            }
        }

        [Test]
        public void Preload_MissingCatalog_NoThrow_NoPreload()
        {
            var assets = new FakeAssets { Catalog = null };

            Assert.DoesNotThrow(() => SkillVisualPreload.Start(assets));
            Assert.AreEqual(0, assets.PreloadCalls);
            Assert.DoesNotThrow(() => SkillVisualPreload.Start(null));
        }

        [Test]
        public void Preload_WithCatalog_PreloadsItsKeys()
        {
            var assets = new FakeAssets { Catalog = MakeCatalog(new SkillVisualEntry(1, null, Color.red)) };

            SkillVisualPreload.Start(assets);

            Assert.AreEqual(1, assets.PreloadCalls);
        }

        [Test]
        public void HeroVisualPreload_AlsoStartsTheSkillCatalogLoad()
        {
            var assets = new FakeAssets { Catalog = MakeCatalog(new SkillVisualEntry(1, null, Color.red)) };

            HeroVisualPreload.Start(assets);

            Assert.GreaterOrEqual(assets.PreloadCalls, 1, "same boot point (skills §13.3)");
        }
    }
}
