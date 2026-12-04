using System.Text.RegularExpressions;
using FantasyManager.Match;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>map-terrain §11 / §9.2 (✅P3) — FadeOnOcclude material swap + bounds test. OcclusionFader (camera / targets) is a Play Mode check.</summary>
    public class FadeOnOccludeTests
    {
        private GameObject _root;
        private Material _fade, _a, _b, _c;
        private MeshRenderer _r1, _r2;

        [SetUp]
        public void SetUp()
        {
            Shader shader = Shader.Find("Sprites/Default");
            Assert.IsNotNull(shader, "built-in shader 'Sprites/Default' not found");
            _fade = new Material(shader) { name = "Fade" };
            _a = new Material(shader) { name = "A" };
            _b = new Material(shader) { name = "B" };
            _c = new Material(shader) { name = "C" };

            _root = new GameObject("Obstacle");
            _r1 = AddRenderer("R1", _a, _b);   // two slots
            _r2 = AddRenderer("R2", _c);       // one slot
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_fade);
            Object.DestroyImmediate(_a);
            Object.DestroyImmediate(_b);
            Object.DestroyImmediate(_c);
        }

        private MeshRenderer AddRenderer(string name, params Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            return r;
        }

        private FadeOnOcclude AddFade(Material fadeMaterial)
        {
            var fade = _root.AddComponent<FadeOnOcclude>();
            var so = new SerializedObject(fade);
            so.FindProperty("_fadeMaterial").objectReferenceValue = fadeMaterial;
            so.ApplyModifiedPropertiesWithoutUndo();
            return fade;
        }

        [Test]
        public void FadeOnOcclude_SwapAndRestore()
        {
            FadeOnOcclude fade = AddFade(_fade);

            fade.SetFaded(true);
            Assert.IsTrue(fade.IsFaded);
            CollectionAssert.AreEqual(new[] { _fade, _fade }, _r1.sharedMaterials);
            CollectionAssert.AreEqual(new[] { _fade }, _r2.sharedMaterials);

            fade.SetFaded(true); // same state again = no change
            CollectionAssert.AreEqual(new[] { _fade, _fade }, _r1.sharedMaterials);
            CollectionAssert.AreEqual(new[] { _fade }, _r2.sharedMaterials);

            fade.SetFaded(false);
            Assert.IsFalse(fade.IsFaded);
            CollectionAssert.AreEqual(new[] { _a, _b }, _r1.sharedMaterials);
            CollectionAssert.AreEqual(new[] { _c }, _r2.sharedMaterials);

            fade.SetFaded(false); // same state again = no change
            CollectionAssert.AreEqual(new[] { _a, _b }, _r1.sharedMaterials);
            CollectionAssert.AreEqual(new[] { _c }, _r2.sharedMaterials);
        }

        [Test]
        public void FadeOnOcclude_NoFadeMaterial_WarnsOnceAndChangesNothing()
        {
            FadeOnOcclude fade = AddFade(null);
            LogAssert.Expect(LogType.Warning, new Regex("FadeOnOcclude"));

            fade.SetFaded(true);
            fade.SetFaded(true);
            fade.SetFaded(false);

            Assert.IsFalse(fade.IsFaded);
            CollectionAssert.AreEqual(new[] { _a, _b }, _r1.sharedMaterials);
            CollectionAssert.AreEqual(new[] { _c }, _r2.sharedMaterials);
            LogAssert.NoUnexpectedReceived(); // a second Warn would be unexpected → the warning is one-time
        }

        // §9.2 ✅Q13 — occlusion uses the picture's renderer bounds, within the ray length; disabled renderers are ignored.
        [Test]
        public void FadeOnOcclude_IntersectsRay_UsesRendererBounds()
        {
            var root = new GameObject("BoundsObstacle");
            try
            {
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube); // 1 m cube at the origin
                Object.DestroyImmediate(cube.GetComponent<Collider>());          // no collider needed
                cube.transform.SetParent(root.transform, false);
                var fade = root.AddComponent<FadeOnOcclude>();

                var ray = new Ray(new Vector3(0f, 0f, -5f), Vector3.forward);    // enters the cube at 4.5 m
                Assert.IsTrue(fade.IntersectsRay(ray, 10f), "ray through the cube");
                Assert.IsFalse(fade.IntersectsRay(ray, 3f), "target stands before the cube");
                Assert.IsFalse(fade.IntersectsRay(new Ray(new Vector3(0f, 0f, -5f), Vector3.back), 10f), "ray points away");

                cube.GetComponent<MeshRenderer>().enabled = false;
                Assert.IsFalse(fade.IntersectsRay(ray, 10f), "disabled renderer is ignored");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
