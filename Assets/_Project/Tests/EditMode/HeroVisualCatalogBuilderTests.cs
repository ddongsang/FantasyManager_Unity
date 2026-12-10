using System.Collections.Generic;
using System.Linq;
using FantasyManager.Editor;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>hero-roster spec §2.3 (R1) — pure logic of HeroVisualCatalogBuilder (no imported assets needed).</summary>
    public class HeroVisualCatalogBuilderTests
    {
        private readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _made) if (o != null) Object.DestroyImmediate(o);
            _made.Clear();
        }

        private static string FakeGuid(string path) => "guid:" + path;

        private HeroVisualCatalog NewCatalogWithEntries1To8(out SerializedObject so)
        {
            var c = ScriptableObject.CreateInstance<HeroVisualCatalog>();
            _made.Add(c);
            so = new SerializedObject(c);
            SerializedProperty entries = so.FindProperty(HeroVisualCatalogBuilder.FieldEntries);
            entries.arraySize = 8;
            for (int i = 0; i < 8; i++)
            {
                SerializedProperty e = entries.GetArrayElementAtIndex(i);
                e.FindPropertyRelative(HeroVisualCatalogBuilder.FieldCharacterId).intValue = i + 1;
                e.FindPropertyRelative(HeroVisualCatalogBuilder.FieldModel).FindPropertyRelative("m_AssetGUID").stringValue = "orig" + (i + 1);
                e.FindPropertyRelative(HeroVisualCatalogBuilder.FieldScale).floatValue = 7f + i;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return c;
        }

        private static List<int> Ids(SerializedObject so)
        {
            so.Update();
            SerializedProperty entries = so.FindProperty(HeroVisualCatalogBuilder.FieldEntries);
            var ids = new List<int>();
            for (int i = 0; i < entries.arraySize; i++)
                ids.Add(entries.GetArrayElementAtIndex(i).FindPropertyRelative(HeroVisualCatalogBuilder.FieldCharacterId).intValue);
            return ids;
        }

        [Test]
        public void Rows_AreTwelveUniqueContiguousIds_9To20()
        {
            int[] ids = HeroVisualCatalogBuilder.Rows.Select(r => r.CharacterId).ToArray();
            Assert.AreEqual(12, ids.Length);
            CollectionAssert.AreEqual(Enumerable.Range(9, 12).ToArray(), ids.OrderBy(x => x).ToArray());
            Assert.AreEqual(12, ids.Distinct().Count());
        }

        [Test]
        public void Fill_LeavesEntries1To8Untouched_AndAdds12()
        {
            NewCatalogWithEntries1To8(out SerializedObject so);

            var missing = HeroVisualCatalogBuilder.Fill(so, FakeGuid, out int added, out int overwritten);

            Assert.IsEmpty(missing);
            Assert.AreEqual(12, added);
            Assert.AreEqual(0, overwritten);
            CollectionAssert.AreEqual(Enumerable.Range(1, 20).ToList(), Ids(so));
            SerializedProperty entries = so.FindProperty(HeroVisualCatalogBuilder.FieldEntries);
            for (int i = 0; i < 8; i++)
            {
                SerializedProperty e = entries.GetArrayElementAtIndex(i);
                Assert.AreEqual("orig" + (i + 1), e.FindPropertyRelative(HeroVisualCatalogBuilder.FieldModel).FindPropertyRelative("m_AssetGUID").stringValue);
                Assert.AreEqual(7f + i, e.FindPropertyRelative(HeroVisualCatalogBuilder.FieldScale).floatValue);
            }
        }

        [Test]
        public void Fill_WritesRowValues_AndClearsEmptyHandSlots()
        {
            NewCatalogWithEntries1To8(out SerializedObject so);
            HeroVisualCatalogBuilder.Fill(so, FakeGuid, out _, out _);

            SerializedProperty entries = so.FindProperty(HeroVisualCatalogBuilder.FieldEntries);
            SerializedProperty e14 = entries.GetArrayElementAtIndex(8 + 5); // Id 14
            Assert.AreEqual(14, e14.FindPropertyRelative(HeroVisualCatalogBuilder.FieldCharacterId).intValue);
            Assert.AreEqual(string.Empty, e14.FindPropertyRelative(HeroVisualCatalogBuilder.FieldRightProp).FindPropertyRelative("m_AssetGUID").stringValue);
            StringAssert.Contains("bow_B_withString", e14.FindPropertyRelative(HeroVisualCatalogBuilder.FieldLeftProp).FindPropertyRelative("m_AssetGUID").stringValue);
            Assert.AreEqual((int)MuzzleHand.Left, e14.FindPropertyRelative(HeroVisualCatalogBuilder.FieldMuzzle).enumValueIndex);
            Assert.AreEqual((int)ProjectileKind.Arrow, e14.FindPropertyRelative(HeroVisualCatalogBuilder.FieldProjectile).enumValueIndex);
        }

        [Test]
        public void Fill_RerunIsIdempotent()
        {
            NewCatalogWithEntries1To8(out SerializedObject so);
            HeroVisualCatalogBuilder.Fill(so, FakeGuid, out _, out _);

            HeroVisualCatalogBuilder.Fill(so, FakeGuid, out int added, out int overwritten);

            Assert.AreEqual(0, added);
            Assert.AreEqual(12, overwritten);
            CollectionAssert.AreEqual(Enumerable.Range(1, 20).ToList(), Ids(so));
        }

        [Test]
        public void Fill_AnyMissingPath_WritesNothing()
        {
            NewCatalogWithEntries1To8(out SerializedObject so);
            string broken = HeroVisualCatalogBuilder.Rows[3].ModelPath;

            var missing = HeroVisualCatalogBuilder.Fill(so, p => p == broken ? "" : FakeGuid(p), out int added, out int overwritten);

            CollectionAssert.Contains(missing, broken);
            Assert.AreEqual(0, added);
            Assert.AreEqual(0, overwritten);
            CollectionAssert.AreEqual(Enumerable.Range(1, 8).ToList(), Ids(so));
        }

        [Test]
        public void FindMissingPaths_ReportsMissingAnimator()
        {
            string aoc = HeroVisualCatalogBuilder.Rows[0].AnimatorPath;

            var missing = HeroVisualCatalogBuilder.FindMissingPaths(p => p == aoc ? null : FakeGuid(p));

            CollectionAssert.AreEqual(new[] { aoc }, missing);
        }
    }
}
