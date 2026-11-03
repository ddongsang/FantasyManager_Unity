using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Editor;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// skills spec §13.1 (K3) — per-skill animation: the AOC override slot selection (pure), the runtime clone
    /// owned by HeroModel (created only when a slot has a clip, replaced on re-Request, destroyed with the model),
    /// kind -> trigger mapping, the Animator contract shared with HeroAnimatorBuilder, and the placeholder
    /// overlap check. Animator state is not observable without a player loop, so the trigger seam is asserted.
    /// </summary>
    public class SkillHeroModelTests
    {
        private sealed class FakeAssets : IAssetService
        {
            private readonly Dictionary<string, UnityEngine.Object> _cache = new Dictionary<string, UnityEngine.Object>();
            public void Put(string key, UnityEngine.Object asset) => _cache[key] = asset;

            public void Load<T>(object key, Action<T> onLoaded) where T : UnityEngine.Object =>
                onLoaded(_cache.TryGetValue(key.ToString(), out UnityEngine.Object o) ? o as T : null);

            public bool TryGet<T>(object key, out T asset) where T : UnityEngine.Object
            {
                asset = _cache.TryGetValue(key.ToString(), out UnityEngine.Object o) ? o as T : null;
                return asset != null;
            }

            public void Preload(IReadOnlyList<object> keys, Action onComplete) => onComplete?.Invoke();
        }

        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
        private FakeAssets _assets;
        private GameObject _anchor;
        private GameObject _capsule;
        private HeroModel _model;

        private AnimationClip _kick, _punch, _idle, _idleClass, _geneticSkill, _classSkill;
        private AnimatorOverrideController _classAoc;
        private SkillVisualCatalog _catalog;

        private T Track<T>(T o) where T : UnityEngine.Object
        {
            _made.Add(o);
            return o;
        }

        private AnimationClip Clip(string name) => Track(new AnimationClip { name = name });

        [SetUp]
        public void SetUp()
        {
            _assets = new FakeAssets();
            _anchor = Track(new GameObject("Anchor"));
            _capsule = Track(new GameObject("Capsule"));
            _model = Track(new GameObject("Host")).AddComponent<HeroModel>();

            GameObject modelPrefab = Track(new GameObject("FakeModel"));
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(modelPrefab.transform);
            _assets.Put("model", modelPrefab);

            _kick = Clip(HeroModel.GeneticSkillBaseClipName);
            _punch = Clip(HeroModel.ClassSkillBaseClipName);
            _idle = Clip("Idle_A");
            _idleClass = Clip("Idle_B");
            _geneticSkill = Clip("Melee_1H_Attack_Jump_Chop");
            _classSkill = Clip("Ranged_Magic_Summon");

            var ac = Track(MakeController());
            _classAoc = Track(new AnimatorOverrideController(ac) { name = "AOC_Test" });
            _classAoc[_idle] = _idleClass; // a class override the skill clone must keep
            _assets.Put("aoc", _classAoc);

            _catalog = Track(ScriptableObject.CreateInstance<SkillVisualCatalog>());
            _catalog.SetEntries(new[]
            {
                new SkillVisualEntry(1, _geneticSkill, Color.red),
                new SkillVisualEntry(201, _classSkill, Color.green),
            }, Array.Empty<StatusVisualEntry>());
            _assets.Put(SkillVisualCatalog.Address, _catalog);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object o in _made) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            _made.Clear();
        }

        // Stand-in for AC_Hero: Idle + the two skill states holding the placeholder clips, all triggers present.
        private AnimatorController MakeController()
        {
            var ac = new AnimatorController { name = "AC_HeroTest" };
            ac.AddLayer("Base Layer");
            ac.AddParameter(HeroModel.ParamMoving, AnimatorControllerParameterType.Bool);
            ac.AddParameter(HeroModel.ParamDead, AnimatorControllerParameterType.Bool);
            foreach (string t in new[]
            {
                HeroModel.ParamAttack, HeroModel.ParamAttack2, HeroModel.ParamHit, HeroModel.ParamDodgeL,
                HeroModel.ParamDodgeR, HeroModel.ParamSkillGenetic, HeroModel.ParamSkillClass,
            })
            {
                ac.AddParameter(t, AnimatorControllerParameterType.Trigger);
            }
            AnimatorStateMachine sm = ac.layers[0].stateMachine;
            sm.AddState("Idle").motion = _idle;
            sm.AddState(HeroModel.StateDeath);
            sm.AddState("SkillGenetic").motion = _kick;
            sm.AddState("SkillClass").motion = _punch;
            return ac;
        }

        private void Request(int geneticBaseId, int classBaseId) =>
            _model.RequestKeys(_assets, new HeroVisualKeys("model", "aoc", null, null, 1f), _anchor.transform, _capsule, 5,
                geneticBaseId, classBaseId);

        private static AnimationClip OverrideOf(AnimatorOverrideController aoc, AnimationClip original)
        {
            var list = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            aoc.GetOverrides(list);
            foreach (var pair in list) if (pair.Key == original) return pair.Value;
            return null;
        }

        // ── Pure: override slot selection ────────────────────────────────

        private List<KeyValuePair<AnimationClip, AnimationClip>> Overrides() =>
            new List<KeyValuePair<AnimationClip, AnimationClip>>
            {
                new KeyValuePair<AnimationClip, AnimationClip>(_idle, null),
                new KeyValuePair<AnimationClip, AnimationClip>(_kick, null),
                new KeyValuePair<AnimationClip, AnimationClip>(_punch, null),
            };

        [Test]
        public void ApplySkillClips_ReplacesOnlyTheMatchingPlaceholderSlots()
        {
            var list = Overrides();

            bool changed = HeroModel.ApplySkillClips(list, _geneticSkill, _classSkill);

            Assert.IsTrue(changed);
            Assert.IsNull(list[0].Value, "Idle untouched");
            Assert.AreSame(_geneticSkill, list[1].Value, "genetic placeholder -> genetic clip");
            Assert.AreSame(_classSkill, list[2].Value, "class placeholder -> class clip");
        }

        [Test]
        public void ApplySkillClips_OneSlotOnly_LeavesTheOtherPlaceholder()
        {
            var list = Overrides();

            Assert.IsTrue(HeroModel.ApplySkillClips(list, null, _classSkill));
            Assert.IsNull(list[1].Value);
            Assert.AreSame(_classSkill, list[2].Value);
        }

        [Test]
        public void ApplySkillClips_NoClips_ChangesNothing()
        {
            var list = Overrides();

            Assert.IsFalse(HeroModel.ApplySkillClips(list, null, null));
            Assert.IsFalse(HeroModel.ApplySkillClips(null, _geneticSkill, _classSkill));
            foreach (var pair in list) Assert.IsNull(pair.Value);
        }

        [Test]
        public void KindToTrigger_GeneticAndClassMapToTheirOwnParameter()
        {
            Assert.AreEqual("SkillGenetic", HeroModel.SkillParamFor(SkillSlotKind.Genetic));
            Assert.AreEqual("SkillClass", HeroModel.SkillParamFor(SkillSlotKind.Class));
            Assert.AreEqual(Animator.StringToHash("SkillGenetic"), HeroModel.SkillTriggerHashFor(SkillSlotKind.Genetic));
            Assert.AreEqual(Animator.StringToHash("SkillClass"), HeroModel.SkillTriggerHashFor(SkillSlotKind.Class));
            Assert.AreNotEqual(HeroModel.SkillTriggerHashFor(SkillSlotKind.Genetic), HeroModel.SkillTriggerHashFor(SkillSlotKind.Class));
        }

        // ── HeroModel runtime AOC ────────────────────────────────────────

        [Test]
        public void Request_WithSkillClips_BuildsACloneKeepingClassOverrides_AndPlugsItIn()
        {
            Request(1, 201);

            AnimatorOverrideController clone = _model.SkillOverrideController;
            Assert.IsNotNull(clone);
            Assert.AreNotSame(_classAoc, clone);
            Assert.AreSame(clone, _model.ModelInstance.GetComponent<Animator>().runtimeAnimatorController);
            Assert.AreSame(_geneticSkill, OverrideOf(clone, _kick));
            Assert.AreSame(_classSkill, OverrideOf(clone, _punch));
            Assert.AreSame(_idleClass, OverrideOf(clone, _idle), "the class AOC's own overrides survive in the clone");
            Assert.IsNull(OverrideOf(_classAoc, _kick), "the shared class AOC asset is never modified");
        }

        [Test]
        public void Request_EnhancedSkillId_UsesTheBaseIdsClip()
        {
            Request(101, 0); // enhanced strike

            Assert.IsNotNull(_model.SkillOverrideController);
            Assert.AreSame(_geneticSkill, OverrideOf(_model.SkillOverrideController, _kick));
        }

        [Test]
        public void Request_FormationStage_NoSkillIds_UsesClassAocAsIs()
        {
            Request(0, 0);

            Assert.IsNull(_model.SkillOverrideController);
            Assert.AreSame(_classAoc, _model.ModelInstance.GetComponent<Animator>().runtimeAnimatorController);
        }

        [Test]
        public void Request_NoCatalogOrNoClips_UsesClassAocAsIs()
        {
            _assets.Put(SkillVisualCatalog.Address, Track(ScriptableObject.CreateInstance<SkillVisualCatalog>())); // empty
            Request(1, 201);
            Assert.IsNull(_model.SkillOverrideController, "catalog without entries");

            _assets.Put(SkillVisualCatalog.Address, null);
            Request(1, 201);
            Assert.IsNull(_model.SkillOverrideController, "catalog not loaded -> placeholders (cosmetic only)");
            Assert.AreSame(_classAoc, _model.ModelInstance.GetComponent<Animator>().runtimeAnimatorController);
        }

        [Test]
        public void Request_EntryWithoutClip_KeepsThePlaceholderForThatSlot()
        {
            _catalog.SetEntries(new[]
            {
                new SkillVisualEntry(1, null, Color.red),           // genetic: no clip
                new SkillVisualEntry(201, _classSkill, Color.green),
            }, Array.Empty<StatusVisualEntry>());

            Request(1, 201);

            AnimatorOverrideController clone = _model.SkillOverrideController;
            Assert.IsNotNull(clone);
            Assert.IsNull(OverrideOf(clone, _kick), "no genetic clip -> the base placeholder plays");
            Assert.AreSame(_classSkill, OverrideOf(clone, _punch));
        }

        [Test]
        public void ReRequest_DestroysThePreviousClone_NoLeak()
        {
            Request(1, 201);
            AnimatorOverrideController first = _model.SkillOverrideController;
            Assert.IsNotNull(first);

            Request(1, 201);
            AnimatorOverrideController second = _model.SkillOverrideController;
            Assert.IsNotNull(second);
            Assert.IsTrue(first == null, "the replaced clone was destroyed");
            Assert.AreNotSame(first, second);

            Request(0, 0); // re-requested without skills: the clone must go too
            Assert.IsNull(_model.SkillOverrideController);
            Assert.IsTrue(second == null);
        }

        [Test]
        public void OnDestroy_DestroysTheClone()
        {
            Request(1, 201);
            AnimatorOverrideController clone = _model.SkillOverrideController;
            Assert.IsNotNull(clone);

            // Unity skips OnDestroy on a non-ExecuteAlways MonoBehaviour in EditMode, so call the message directly.
            typeof(HeroModel).GetMethod("OnDestroy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(_model, null);

            Assert.IsTrue(clone == null, "an owned UnityEngine.Object must not outlive its HeroModel");
        }

        // ── PlaySkill ────────────────────────────────────────────────────

        [Test]
        public void PlaySkill_FiresTheTriggerOfTheSlot_AndGuardsReactions()
        {
            Request(1, 201);

            _model.PlaySkill(SkillSlotKind.Class);
            Assert.AreEqual(HeroModel.SkillTriggerHashFor(SkillSlotKind.Class), _model.LastTriggerHash);
            _model.PlaySkill(SkillSlotKind.Genetic);
            Assert.AreEqual(HeroModel.SkillTriggerHashFor(SkillSlotKind.Genetic), _model.LastTriggerHash);
            Assert.AreEqual(2, _model.TriggerCount);

            Assert.IsFalse(_model.PlayHit(50f), "a Hit queued right after a cast must not cut it (guard like Attack)");
        }

        [Test]
        public void PlaySkill_BeforeModelOrWhenDead_IsIgnored()
        {
            _model.PlaySkill(SkillSlotKind.Genetic);
            Assert.AreEqual(0, _model.TriggerCount);

            Request(1, 201);
            _model.SetDead();
            _model.PlaySkill(SkillSlotKind.Genetic);
            Assert.AreEqual(0, _model.TriggerCount);
        }

        // ── Builder / model contract ─────────────────────────────────────

        [Test]
        public void AnimatorContract_SkillNamesAgreeBetweenBuilderAndHeroModel()
        {
            Assert.AreEqual(HeroAnimatorBuilder.ParamSkillGenetic, HeroModel.ParamSkillGenetic);
            Assert.AreEqual(HeroAnimatorBuilder.ParamSkillClass, HeroModel.ParamSkillClass);
            Assert.AreEqual(HeroAnimatorBuilder.GeneticSkillBaseClipName, HeroModel.GeneticSkillBaseClipName);
            Assert.AreEqual(HeroAnimatorBuilder.ClassSkillBaseClipName, HeroModel.ClassSkillBaseClipName);
            Assert.AreEqual(HeroModel.ParamSkillGenetic, HeroAnimatorBuilder.StateSkillGenetic, "state named after its trigger");
            Assert.AreEqual(HeroModel.ParamSkillClass, HeroAnimatorBuilder.StateSkillClass);
        }

        [Test]
        public void Builder_SkillPlaceholderClips_DoNotOverlapAnyOtherBaseState()
        {
            var overlaps = HeroAnimatorBuilder.FindSkillClipOverlaps();

            Assert.IsEmpty(overlaps, string.Join("; ", overlaps));
        }

        [Test]
        public void Builder_SkillPlaceholderClips_ExistInTheAnimationFbxs_AndAreRequired()
        {
            var clips = HeroAnimatorBuilder.LoadClips();

            Assert.IsTrue(clips.ContainsKey(HeroAnimatorBuilder.GeneticSkillBaseClipName));
            Assert.IsTrue(clips.ContainsKey(HeroAnimatorBuilder.ClassSkillBaseClipName));
            CollectionAssert.Contains(HeroAnimatorBuilder.RequiredClipNames(), HeroAnimatorBuilder.GeneticSkillBaseClipName);
            CollectionAssert.Contains(HeroAnimatorBuilder.RequiredClipNames(), HeroAnimatorBuilder.ClassSkillBaseClipName);
            Assert.AreNotEqual(HeroAnimatorBuilder.GeneticSkillBaseClipName, HeroAnimatorBuilder.ClassSkillBaseClipName);
        }
    }
}
