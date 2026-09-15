using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace FantasyManager.Editor
{
    /// <summary>
    /// UE-dependent field reshapes (static-data-pipeline spec §4.3) — pure
    /// static, unit-testable. Each strips a UE-only representation
    /// (FLinearColor string, asset path, GameplayTag) down to an
    /// engine-agnostic key/value for the Unity DTOs. Throws FormatException
    /// on malformed input so the caller (CsvToJsonImporter) can report
    /// table+row+column and fail that table's conversion (spec §4.4).
    /// </summary>
    public static class CsvFieldReshape
    {
        private static readonly Regex LinearColorPattern =
            new Regex(@"^\(R=([\d.]+),G=([\d.]+),B=([\d.]+),A=([\d.]+)\)$", RegexOptions.Compiled);

        // "(R=0.8,G=0.15,B=0.15,A=1.0)" -> "#CC2626FF" (spec Q2).
        public static string LinearColorToHex(string raw)
        {
            if (string.IsNullOrEmpty(raw)) throw new FormatException("ClassColor value is empty");

            var match = LinearColorPattern.Match(raw.Trim());
            if (!match.Success) throw new FormatException($"ClassColor value '{raw}' does not match '(R=..,G=..,B=..,A=..)'");

            int r = ToByte(match.Groups[1].Value);
            int g = ToByte(match.Groups[2].Value);
            int b = ToByte(match.Groups[3].Value);
            int a = ToByte(match.Groups[4].Value);

            return $"#{r:X2}{g:X2}{b:X2}{a:X2}";
        }

        private static int ToByte(string component)
        {
            float f = float.Parse(component, NumberStyles.Float, CultureInfo.InvariantCulture);
            int v = (int)Math.Round((double)(f * 255f), MidpointRounding.AwayFromZero);
            return Math.Clamp(v, 0, 255);
        }

        // "Combat.Ability.BasicAttack" -> "BasicAttack" (spec Q4).
        public static string StripAbilityTag(string abilityTag)
        {
            if (string.IsNullOrEmpty(abilityTag)) throw new FormatException("AbilityTag value is empty");
            int lastDot = abilityTag.LastIndexOf('.');
            return lastDot >= 0 ? abilityTag.Substring(lastDot + 1) : abilityTag;
        }

        // Generic UE asset-path leaf extractor:
        // "/Game/UI/Sprites/ClassIcons/class-warrior.class-warrior" -> "class-warrior" (spec Q3).
        public static string AssetPathToLeafKey(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) throw new FormatException("asset path value is empty");

            string afterSlash = assetPath;
            int slashIdx = assetPath.LastIndexOf('/');
            if (slashIdx >= 0) afterSlash = assetPath.Substring(slashIdx + 1);

            int dotIdx = afterSlash.LastIndexOf('.');
            return dotIdx >= 0 ? afterSlash.Substring(dotIdx + 1) : afterSlash;
        }

        // "/Game/Blueprints/Characters/BP_HeroPawn_Dragon.BP_HeroPawn_Dragon_C" -> "Dragon" (spec Q1).
        public static string SpawnClassToKey(string spawnClassPath)
        {
            const string prefix = "BP_HeroPawn_";
            const string suffix = "_C";

            string key = AssetPathToLeafKey(spawnClassPath);
            if (key.StartsWith(prefix, StringComparison.Ordinal)) key = key.Substring(prefix.Length);
            if (key.EndsWith(suffix, StringComparison.Ordinal)) key = key.Substring(0, key.Length - suffix.Length);
            return key;
        }

        // "Class_Warrior|Pers_Aggressive" -> ["Class_Warrior", "Pers_Aggressive"].
        public static string[] SplitTags(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return Array.Empty<string>();
            return raw.Split('|');
        }
    }
}
