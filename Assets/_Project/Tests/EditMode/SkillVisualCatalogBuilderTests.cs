using System;
using System.Collections.Generic;
using System.Linq;
using FantasyManager.Combat;
using FantasyManager.Editor;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// skills spec §13.1/§13.3 (K3) — the editor builder that fills the SkillVisualCatalog: its clip table is
    /// valid against the Rig_Medium FBXs, its colors / names mirror the runtime types it cannot reference, the
    /// SerializedObject fill is complete + idempotent + never overwrites user values, and (when the asset
    /// exists) the real catalog's clips are skeleton-compatible with no duplicate ids.
    /// </summary>
    public class SkillVisualCatalogBuilderTests
    {
        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object o in _made) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            _made.Clear();
        }

        private SkillVisualCatalog NewCatalog()
        {
            var c = ScriptableObject.CreateInstance<SkillVisualCatalog>();
            _made.Add(c);
            return c;
        }

        [Test]
        public void ClipTable_EveryNameExistsInTheRigMediumFbxs()
        {
            var missing = SkillVisualCatalogBuilder.FindMissingClipNames();

            Assert.IsEmpty(missing, "Clip names not found in the animation FBXs: " + string.Join(", ", missing));
        }

        [Test]
        public void SkillRows_AreTheTwelveSpecSkills_Unique()
        {
            int[] expected = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 201, 202, 203, 204, 205 }; // hero-roster R2: +9, R2b: +3
            CollectionAssert.AreEquivalent(expected, SkillVisualCatalogBuilder.SkillRows.Select(r => r.BaseSkillId).ToArray());
        }

        [Test]
        public void BuilderColors_MirrorTheRuntimeDefaults()
        {
            foreach (var row in SkillVisualCatalogBuilder.SkillRows)
            {
                Assert.AreEqual(SkillVisualCatalog.DefaultColorFor(row.BaseSkillId), row.Color, $"skill {row.BaseSkillId}");
            }
            foreach (var row in SkillVisualCatalogBuilder.StatusRows)
            {
                var kind = (StatusKind)Enum.Parse(typeof(StatusKind), row.KindName);
                Assert.AreEqual(SkillVisualCatalog.DefaultStatusColor(kind), row.Color, row.KindName);
            }
        }

        [Test]
        public void StatusRows_CoverEveryStatusKind()
        {
            CollectionAssert.AreEquivalent(Enum.GetNames(typeof(StatusKind)),
                SkillVisualCatalogBuilder.StatusRows.Select(r => r.KindName).ToArray());
        }

        [Test]
        public void SerializedFieldNames_MatchTheRuntimeTypes()
        {
            // The builder writes by name; a rename in SkillVisualCatalog must fail here, not at the menu.
            var so = new SerializedObject(NewCatalog());
            Assert.IsNotNull(so.FindProperty(SkillVisualCatalogBuilder.FieldSkills));
            Assert.IsNotNull(so.FindProperty(SkillVisualCatalogBuilder.FieldStatuses));
            Assert.AreEqual(SkillVisualCatalog.Address, SkillVisualCatalogBuilder.CatalogAddress);
            Assert.IsNotNull(Type.GetType(SkillVisualCatalogBuilder.CatalogTypeName), "type lookup used by the menu");

            SerializedProperty skills = so.FindProperty(SkillVisualCatalogBuilder.FieldSkills);
            skills.arraySize = 1;
            SerializedProperty e = skills.GetArrayElementAtIndex(0);
            Assert.IsNotNull(e.FindPropertyRelative(SkillVisualCatalogBuilder.FieldBaseSkillId));
            Assert.IsNotNull(e.FindPropertyRelative(SkillVisualCatalogBuilder.FieldSkillClip));
            Assert.IsNotNull(e.FindPropertyRelative(SkillVisualCatalogBuilder.FieldPlaceholderColor));
            Assert.IsNotNull(e.FindPropertyRelative(SkillVisualCatalogBuilder.FieldEnhancedScale));

            SerializedProperty statuses = so.FindProperty(SkillVisualCatalogBuilder.FieldStatuses);
            statuses.arraySize = 1;
            Assert.IsNotNull(statuses.GetArrayElementAtIndex(0).FindPropertyRelative(SkillVisualCatalogBuilder.FieldKind));
        }

        [Test]
        public void Fill_FromEmpty_WritesTwelveSkillsAndSevenStatuses_WithClipsAndColors()
        {
            SkillVisualCatalog catalog = NewCatalog();
            var clips = HeroAnimatorBuilder.LoadClips();

            SkillVisualCatalogBuilder.Fill(new SerializedObject(catalog), clips, out int addedSkills, out int addedStatuses);

            Assert.AreEqual(24, addedSkills);
            Assert.AreEqual(7, addedStatuses);
            foreach (var row in SkillVisualCatalogBuilder.SkillRows)
            {
                SkillVisualEntry e = catalog.Find(row.BaseSkillId);
                Assert.IsNotNull(e, $"skill {row.BaseSkillId}");
                Assert.AreSame(clips[row.ClipName], e.SkillClip, $"skill {row.BaseSkillId} clip");
                Assert.AreEqual(row.Color, e.PlaceholderColor);
                Assert.AreEqual(SkillVisualEntry.DefaultEnhancedScale, e.EnhancedScale, 1e-5f);
            }
            foreach (StatusKind kind in Enum.GetValues(typeof(StatusKind)))
            {
                Assert.IsNotNull(catalog.FindStatus(kind), $"status {kind}");
            }
            Assert.AreSame(catalog.Find(1), catalog.Find(101), "enhanced 101 uses base entry 1 (§13.1)");
        }

        [Test]
        public void Fill_IsIdempotent_AndKeepsUserChosenValues()
        {
            SkillVisualCatalog catalog = NewCatalog();
            var clips = HeroAnimatorBuilder.LoadClips();
            SkillVisualCatalogBuilder.Fill(new SerializedObject(catalog), clips, out _, out _);

            // The user picks another clip + color for skill 1.
            AnimationClip custom = clips[SkillVisualCatalogBuilder.SkillRows[1].ClipName];
            var so = new SerializedObject(catalog);
            SerializedProperty first = so.FindProperty(SkillVisualCatalogBuilder.FieldSkills).GetArrayElementAtIndex(0);
            int id = first.FindPropertyRelative(SkillVisualCatalogBuilder.FieldBaseSkillId).intValue;
            first.FindPropertyRelative(SkillVisualCatalogBuilder.FieldSkillClip).objectReferenceValue = custom;
            first.FindPropertyRelative(SkillVisualCatalogBuilder.FieldPlaceholderColor).colorValue = new Color(0.1f, 0.2f, 0.3f, 1f);
            so.ApplyModifiedPropertiesWithoutUndo();

            SkillVisualCatalogBuilder.Fill(new SerializedObject(catalog), clips, out int addedSkills, out int addedStatuses);

            Assert.AreEqual(0, addedSkills);
            Assert.AreEqual(0, addedStatuses);
            Assert.AreEqual(24, catalog.Skills.Count, "no duplicates after a second run");
            Assert.AreSame(custom, catalog.Find(id).SkillClip, "a user-set clip is never overwritten");
            Assert.AreEqual(new Color(0.1f, 0.2f, 0.3f, 1f), catalog.Find(id).PlaceholderColor);
        }

        [Test]
        public void FilledCatalog_HasNoProblems_AllClipsAreRigMediumClips()
        {
            SkillVisualCatalog catalog = NewCatalog();
            var clips = HeroAnimatorBuilder.LoadClips();
            SkillVisualCatalogBuilder.Fill(new SerializedObject(catalog), clips, out _, out _);

            var problems = SkillVisualCatalogBuilder.FindCatalogProblems(catalog, clips.Values);

            Assert.IsEmpty(problems, string.Join("; ", problems));
        }

        [Test]
        public void FindCatalogProblems_FlagsDuplicateIds_AndForeignClips()
        {
            SkillVisualCatalog catalog = NewCatalog();
            var foreign = new AnimationClip { name = "NotFromTheRig" };
            _made.Add(foreign);
            catalog.SetEntries(new[]
            {
                new SkillVisualEntry(1, foreign, Color.red),
                new SkillVisualEntry(1, null, Color.blue),
            }, Array.Empty<StatusVisualEntry>());

            var problems = SkillVisualCatalogBuilder.FindCatalogProblems(catalog, HeroAnimatorBuilder.LoadClips().Values);

            Assert.AreEqual(2, problems.Count, string.Join("; ", problems));
            Assert.IsTrue(problems.Any(p => p.Contains("duplicate")));
            Assert.IsTrue(problems.Any(p => p.Contains("NotFromTheRig")));
        }

        // The real asset (after the user ran the menu): clips must be skeleton-compatible, ids unique.
        // Not created yet = nothing to check (the menu + Addressable mark are the user's step).
        [Test]
        public void ShippedCatalogAsset_WhenPresent_IsValid()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(SkillVisualCatalogBuilder.CatalogPath);
            if (asset == null) Assert.Ignore("SkillVisualCatalog.asset not created yet (menu: FantasyManager/Art/Build Skill Visual Catalog).");

            var problems = SkillVisualCatalogBuilder.FindCatalogProblems(asset, HeroAnimatorBuilder.LoadClips().Values);

            Assert.IsEmpty(problems, string.Join("; ", problems));
        }
    }
}
