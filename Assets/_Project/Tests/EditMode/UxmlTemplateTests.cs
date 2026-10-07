using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Guard for every project UXML (meta-ui S4 smoke, 2026-10-07): a UXML that fails to parse
    /// (e.g. a double hyphen inside an XML comment) imports as an EMPTY VisualTreeAsset and the
    /// screen silently renders blank rows. Each template must import and instantiate content.
    /// Also asserts the source has no double hyphen inside comments, so the cause is named.
    /// </summary>
    public class UxmlTemplateTests
    {
        private const string UiFolder = "Assets/_Project/UI";

        [Test]
        public void AllProjectUxml_ImportNonEmpty()
        {
            string[] guids = AssetDatabase.FindAssets("t:VisualTreeAsset", new[] { UiFolder });
            Assert.IsNotEmpty(guids, "no UXML found under " + UiFolder);

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
                Assert.IsNotNull(tree, path + " failed to load");

                TemplateContainer root = tree.Instantiate();
                Assert.Greater(root.childCount, 0, path + " imported EMPTY (UXML parse error?)");
            }
        }

        [Test]
        public void AllProjectUxml_CommentsHaveNoDoubleHyphen()
        {
            foreach (string file in Directory.GetFiles(UiFolder, "*.uxml", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                int start = 0;
                while ((start = text.IndexOf("<!--", start, System.StringComparison.Ordinal)) >= 0)
                {
                    int bodyStart = start + 4;
                    int end = text.IndexOf("-->", bodyStart, System.StringComparison.Ordinal);
                    Assert.GreaterOrEqual(end, 0, file + ": unterminated comment");
                    string body = text.Substring(bodyStart, end - bodyStart);
                    Assert.IsFalse(body.Contains("--"),
                        file + ": XML comment contains a double hyphen — the template imports EMPTY");
                    start = end + 3;
                }
            }
        }
    }
}
