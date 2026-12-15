using System.IO;
using FantasyManager.Core;
using UnityEditor;
using UnityEngine;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Generates the 10 temporary status icon PNGs (team-tactics §9.2) by code: a simple white symbol with a dark
    /// outline plus a small ▲/▼ corner arrow, 64px, transparent background. Menu: FantasyManager/Art/Generate Status
    /// Icon Placeholders. Output: Assets/_Project/UI/Sprites/Common/icon_status_&lt;name&gt;.png, imported as
    /// Sprite (2D and UI). Idempotent: an existing file is never overwritten (so replacing the art with real icons
    /// of the same name is safe). Order = StatusIcon order = MatchLauncher._statusIconSprites index.
    /// </summary>
    public static class StatusIconPlaceholderGenerator
    {
        public const string Folder = "Assets/_Project/UI/Sprites/Common/";
        private const int Size = 64;

        private enum Symbol { Sword, Shield, Clock, Chevrons, Hourglass, Cross }

        // (file name, symbol, arrow up?, arrow is red = debuff). Order = StatusIcon enum.
        private static readonly (string name, Symbol symbol, bool up, bool debuff)[] Icons =
        {
            ("damage_given_up", Symbol.Sword, true, false),
            ("damage_taken_down", Symbol.Shield, false, false),
            ("damage_taken_up", Symbol.Shield, true, true),
            ("attack_speed_up", Symbol.Clock, true, false),
            ("attack_speed_down", Symbol.Clock, false, true),
            ("move_speed_up", Symbol.Chevrons, true, false),
            ("move_speed_down", Symbol.Chevrons, false, true),
            ("skill_cooldown_up", Symbol.Hourglass, true, true),
            ("heal_received_up", Symbol.Cross, true, false), // deck-leader §8.3.1 (HealReceivedUp = 8)
            ("skill_cooldown_down", Symbol.Hourglass, false, false), // hero-roster §10.6 (SkillCooldownDown = 9)
        };

        private static readonly Color Outline = new Color(0.08f, 0.08f, 0.1f, 1f);
        private static readonly Color Buff = new Color(0.25f, 0.8f, 0.3f, 1f);
        private static readonly Color Debuff = new Color(0.9f, 0.2f, 0.2f, 1f);

        [MenuItem("FantasyManager/Art/Generate Status Icon Placeholders")]
        public static void Generate()
        {
            int written = 0;
            for (int i = 0; i < Icons.Length; i++)
            {
                string assetPath = Folder + "icon_status_" + Icons[i].name + ".png";
                if (File.Exists(assetPath)) continue; // never overwrite (real art may have replaced it)
                Texture2D tex = Render(Icons[i].symbol, Icons[i].up, Icons[i].debuff);
                byte[] png = tex.EncodeToPNG();
                Object.DestroyImmediate(tex);
                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(assetPath, png);
                AssetDatabase.ImportAsset(assetPath);
                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer != null)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.SaveAndReimport();
                }
                written++;
            }
            AssetDatabase.Refresh();
            Log.Info($"StatusIconPlaceholderGenerator: wrote {written} of {Icons.Length} icons to {Folder} " +
                "(existing files kept). Drag them into MatchLauncher._statusIconSprites in StatusIcon order.");
        }

        private static Texture2D Render(Symbol symbol, bool arrowUp, bool debuff)
        {
            var symbolMask = new bool[Size * Size];
            var arrowMask = new bool[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    symbolMask[y * Size + x] = InSymbol(symbol, x, y);
                    arrowMask[y * Size + x] = InArrow(x, y, arrowUp);
                }
            }

            var pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int idx = y * Size + x;
                    if (arrowMask[idx]) pixels[idx] = debuff ? Debuff : Buff;
                    else if (symbolMask[idx]) pixels[idx] = Color.white;
                    else if (Near(symbolMask, x, y, 2) || Near(arrowMask, x, y, 2)) pixels[idx] = Outline;
                    else pixels[idx] = new Color(0f, 0f, 0f, 0f);
                }
            }
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static bool Near(bool[] mask, int x, int y, int r)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= Size || ny >= Size) continue;
                    if (mask[ny * Size + nx]) return true;
                }
            }
            return false;
        }

        // Corner arrow, bottom-right: apex (52, 20) for ▲, (52, 6) for ▼; base 16 wide.
        private static bool InArrow(int x, int y, bool up)
        {
            if (y < 6 || y > 20) return false;
            float t = up ? 20 - y : y - 6; // 0 at the apex, 14 at the base
            return Mathf.Abs(x - 52) <= t * (8f / 14f);
        }

        private static bool InSymbol(Symbol s, int x, int y)
        {
            switch (s)
            {
                case Symbol.Sword:
                    return Seg(x, y, 14, 14, 46, 46, 3f) || Seg(x, y, 14, 30, 30, 14, 2.5f) || Seg(x, y, 8, 8, 16, 16, 2.5f);
                case Symbol.Shield:
                {
                    if (y < 12 || y > 52) return false;
                    float half = y >= 34 ? 17f : 17f * (y - 12) / 22f;
                    return Mathf.Abs(x - 30) <= half;
                }
                case Symbol.Clock:
                {
                    float d = Mathf.Sqrt((x - 30) * (x - 30) + (y - 34) * (y - 34));
                    return (d >= 15f && d <= 20f) || Seg(x, y, 30, 34, 30, 46, 2f) || Seg(x, y, 30, 34, 40, 34, 2f);
                }
                case Symbol.Chevrons:
                    for (int k = 0; k < 2; k++)
                    {
                        if (Seg(x, y, 10 + k * 15, 48, 25 + k * 15, 36, 2.8f) || Seg(x, y, 25 + k * 15, 36, 10 + k * 15, 24, 2.8f))
                            return true;
                    }
                    return false;
                case Symbol.Cross: // heal "+" (deck-leader §8.3.1)
                    return Seg(x, y, 30, 18, 30, 50, 4f) || Seg(x, y, 14, 34, 46, 34, 4f);
                default: // Hourglass
                {
                    if (y >= 50 && y <= 54) return Mathf.Abs(x - 30) <= 16;
                    if (y >= 14 && y <= 18) return Mathf.Abs(x - 30) <= 16;
                    if (y < 18 || y > 50) return false;
                    return Mathf.Abs(x - 30) <= 16f * Mathf.Abs(y - 34) / 16f;
                }
            }
        }

        // Distance-to-segment test (thick line).
        private static bool Seg(int px, int py, float ax, float ay, float bx, float by, float halfWidth)
        {
            float vx = bx - ax, vy = by - ay;
            float wx = px - ax, wy = py - ay;
            float len2 = vx * vx + vy * vy;
            float t = len2 > 0f ? Mathf.Clamp01((wx * vx + wy * vy) / len2) : 0f;
            float dx = wx - t * vx, dy = wy - t * vy;
            return dx * dx + dy * dy <= halfWidth * halfWidth;
        }
    }
}
