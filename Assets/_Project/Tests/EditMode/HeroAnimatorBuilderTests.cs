using FantasyManager.Editor;
using FantasyManager.Match;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>hero-visuals §6.2/§6.4/§3.2 — catches clip-name typos before Play Mode.</summary>
    public class HeroAnimatorBuilderTests
    {
        [Test]
        public void ClipTable_EveryNameExistsInTheAnimationFbxs()
        {
            var missing = HeroAnimatorBuilder.FindMissingClipNames();

            Assert.IsEmpty(missing, "Clip names not found as AnimationClip sub-assets: " + string.Join(", ", missing));
        }

        [Test]
        public void ClipTable_CoversTheFiveClasses()
        {
            string[] expected = { "Warrior", "Archer", "Mage", "Rogue", "Healer" };
            Assert.AreEqual(expected.Length, HeroAnimatorBuilder.Classes.Length);
            for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], HeroAnimatorBuilder.Classes[i].ClassName);
        }

        [Test]
        public void AnimatorContract_BuilderAndHeroModelAgree()
        {
            Assert.AreEqual(HeroAnimatorBuilder.ParamMoving, HeroModel.ParamMoving);
            Assert.AreEqual(HeroAnimatorBuilder.ParamAttack, HeroModel.ParamAttack);
            Assert.AreEqual(HeroAnimatorBuilder.ParamAttack2, HeroModel.ParamAttack2);
            Assert.AreEqual(HeroAnimatorBuilder.ParamHit, HeroModel.ParamHit);
            Assert.AreEqual(HeroAnimatorBuilder.ParamDodgeL, HeroModel.ParamDodgeL);
            Assert.AreEqual(HeroAnimatorBuilder.ParamDodgeR, HeroModel.ParamDodgeR);
            Assert.AreEqual(HeroAnimatorBuilder.ParamDead, HeroModel.ParamDead);
            Assert.AreEqual(HeroAnimatorBuilder.StateDeath, HeroModel.StateDeath);
            Assert.AreEqual(HeroAnimatorBuilder.TagAttack, HeroModel.TagAttack);
            Assert.AreEqual(HeroAnimatorBuilder.TagReact, HeroModel.TagReact);
            // combat-baseline §13: speed params, basic-attack state names (builder state names are literals), Hit clip.
            Assert.AreEqual(HeroAnimatorBuilder.ParamAttackSpeed, HeroModel.ParamAttackSpeed);
            Assert.AreEqual(HeroAnimatorBuilder.ParamHitSpeed, HeroModel.ParamHitSpeed);
            Assert.AreEqual(HeroAnimatorBuilder.HitClip, HeroModel.HitClipName);
            Assert.AreEqual(HeroAnimatorBuilder.ParamAttack, HeroModel.StateAttack, "state 'Attack' is named like its trigger");
            Assert.AreEqual(HeroAnimatorBuilder.ParamAttack2, HeroModel.StateAttack2);
            Assert.AreEqual(HeroAnimatorBuilder.ParamHit, HeroModel.StateHit);
        }

        [TestCase("Idle_A", true)]
        [TestCase("Walking_A", true)]
        [TestCase("Running_B", true)]
        [TestCase("Ranged_Bow_Idle", true)]
        [TestCase("Melee_Blocking", true)]
        [TestCase("Ranged_Bow_Aiming_Idle", true)]
        [TestCase("Melee_1H_Attack_Chop", false)]
        [TestCase("Death_A", false)]
        [TestCase("Hit_A", false)]
        public void LoopRule_MatchesSpec(string clip, bool loop)
        {
            Assert.AreEqual(loop, KayKitImportPostprocessor.IsLoopClip(clip));
        }

        // The imported clips really carry the flag (the postprocessor hook persisted it — V1 review M3).
        [TestCase("Idle_A", true)]
        [TestCase("Walking_A", true)]
        [TestCase("Ranged_Bow_Idle", true)]
        [TestCase("Death_A", false)]
        [TestCase("Melee_1H_Attack_Chop", false)]
        public void ImportedClip_LoopFlag(string clip, bool loop)
        {
            var clips = HeroAnimatorBuilder.LoadClips();
            Assert.IsTrue(clips.TryGetValue(clip, out var c), $"clip {clip} not imported");
            Assert.AreEqual(loop, UnityEditor.AnimationUtility.GetAnimationClipSettings(c).loopTime);
        }
    }
}
