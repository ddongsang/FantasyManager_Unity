using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Match;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace FantasyManager.Editor
{
    /// <summary>
    /// hero-roster spec §2.3 (R1). Menu: FantasyManager/Visuals/Update Hero Visual Catalog (Roster).
    /// Writes the 12 roster rows (CharacterId 9..20) into HeroVisualCatalog: same id exists = overwrite, else
    /// append. Entries not in the table (1..8) are never touched. If ANY referenced asset path (model, prop,
    /// AOC) is missing, NOTHING is written and the missing list is logged.
    ///
    /// The Editor asmdef references Match, so HeroVisualCatalog is used directly; entries are still written
    /// through SerializedObject (AssetReference GUID fields), and path→GUID is injected (<c>guidOf</c>) so the
    /// logic is unit-testable without imported assets.
    /// New models/props/AOCs are made Addressable in the group the existing entries live in; the address is
    /// the asset path (same convention as the existing entries — no rename needed).
    /// </summary>
    public static class HeroVisualCatalogBuilder
    {
        public const string CatalogPath = KayKitImportPostprocessor.Root + "HeroVisualCatalog.asset";
        public const string AddressableGroupName = "Default Local Group";

        // Serialized member names (mirrors HeroVisualCatalog / HeroVisualEntry).
        public const string FieldEntries = "_entries";
        public const string FieldCharacterId = "CharacterId";
        public const string FieldModel = "Model";
        public const string FieldAnimator = "Animator";
        public const string FieldRightProp = "RightHandProp";
        public const string FieldLeftProp = "LeftHandProp";
        public const string FieldRightRot = "RightHandPropRotation";
        public const string FieldLeftRot = "LeftHandPropRotation";
        public const string FieldProjectile = "Projectile";
        public const string FieldScale = "ModelScale";
        public const string FieldMuzzle = "MuzzleHand";
        public const string FieldTint = "Tint";

        public readonly struct HeroRow
        {
            public readonly int CharacterId;
            public readonly string Model;       // path relative to KayKit/, no extension
            public readonly string RightProp;   // null = empty
            public readonly string LeftProp;    // null = empty
            public readonly Vector3 RightRot;
            public readonly Vector3 LeftRot;
            public readonly string ClassName;   // Warrior/Rogue/Archer/Mage/Healer -> AOC_<Class>
            public readonly ProjectileKind Projectile;
            public readonly MuzzleHand Muzzle;
            public readonly Color Tint;
            public readonly float Scale;

            public HeroRow(int id, string model, string right, string left, Vector3 rightRot, Vector3 leftRot,
                string className, ProjectileKind projectile, MuzzleHand muzzle, Color tint, float scale = 1f)
            {
                CharacterId = id; Model = model; RightProp = right; LeftProp = left; RightRot = rightRot;
                LeftRot = leftRot; ClassName = className; Projectile = projectile; Muzzle = muzzle; Tint = tint;
                Scale = scale;
            }

            public string ModelPath => FbxPath(Model);
            public string RightPropPath => RightProp == null ? null : FbxPath(RightProp);
            public string LeftPropPath => LeftProp == null ? null : FbxPath(LeftProp);
            public string AnimatorPath => KayKitImportPostprocessor.Root + "Animators/AOC_" + ClassName + ".overrideController";
        }

        private static string FbxPath(string relative) => KayKitImportPostprocessor.Root + relative + ".fbx";

        private const string Sk = "Models/Skeletons/";
        private const string SkP = "Props/Skeletons/";
        private const string Wp = "Props/Weapons/";
        private static readonly Vector3 Zero = Vector3.zero;
        private static readonly Vector3 BowLeftRot = new Vector3(0f, 180f, 0f); // same as the existing bow entry (Id 2)

        // Spec §2.3 table. Hand slots / rotations copy the existing entry of the same class (Warrior=1,
        // Rogue=4, Archer=2, Mage=3, Healer=5). Tints only multiply (darken) -> light-ish tones. All TODO smoke tuning.
        public static readonly HeroRow[] Rows =
        {
            new HeroRow(9, Sk + "Skeleton_Warrior", SkP + "Skeleton_Axe", SkP + "Skeleton_Shield_Large_A", Zero, Zero,
                "Warrior", ProjectileKind.None, MuzzleHand.None, Color.white),
            // TODO(smoke): tint
            new HeroRow(10, "Models/Barbarian", Wp + "hammer_C", null, Zero, Zero,
                "Warrior", ProjectileKind.None, MuzzleHand.None, new Color(0.85f, 0.65f, 0.45f)),
            new HeroRow(11, Sk + "Skeleton_Rogue", SkP + "Skeleton_Blade", SkP + "Skeleton_Blade", Zero, Zero,
                "Rogue", ProjectileKind.None, MuzzleHand.None, Color.white),
            new HeroRow(12, "Models/Rogue_Hooded", Wp + "dagger_B", null, Zero, Zero,
                "Rogue", ProjectileKind.None, MuzzleHand.None, new Color(0.7f, 0.7f, 0.72f)),
            // TODO(smoke): crossbow in the right hand (no existing entry to copy) — rotation + muzzle hand guessed.
            new HeroRow(13, Sk + "Skeleton_Minion", SkP + "Skeleton_Crossbow", null, Zero, Zero,
                "Archer", ProjectileKind.Arrow, MuzzleHand.Right, Color.white),
            new HeroRow(14, "Models/Ranger", null, Wp + "bow_B_withString", Zero, BowLeftRot,
                "Archer", ProjectileKind.Arrow, MuzzleHand.Left, new Color(0.55f, 0.75f, 0.5f)),
            new HeroRow(15, "Models/Rogue", null, Wp + "bow_A_withString", Zero, BowLeftRot,
                "Archer", ProjectileKind.Arrow, MuzzleHand.Left, new Color(0.9f, 0.75f, 0.45f)),
            new HeroRow(16, Sk + "Skeleton_Mage", SkP + "Skeleton_Staff", null, Zero, Zero,
                "Mage", ProjectileKind.MagicOrb, MuzzleHand.Right, Color.white),
            new HeroRow(17, "Models/Mage", Wp + "staff_B", null, Zero, Zero,
                "Mage", ProjectileKind.MagicOrb, MuzzleHand.Right, new Color(1f, 0.6f, 0.55f)),
            new HeroRow(18, "Models/Rogue_Hooded", Wp + "wand_A", null, Zero, Zero,
                "Mage", ProjectileKind.MagicOrb, MuzzleHand.Right, new Color(0.55f, 0.85f, 0.85f)),
            // TODO(smoke): Id 5's left prop is a book (45,-90,0); a shield uses 0 until tuned.
            new HeroRow(19, "Models/Knight", Wp + "hammer_A", Wp + "shield_C", Zero, Zero,
                "Healer", ProjectileKind.LightOrb, MuzzleHand.Right, new Color(1f, 0.9f, 0.5f)),
            new HeroRow(20, "Models/Ranger", Wp + "staff_A", null, Zero, Zero,
                "Healer", ProjectileKind.LightOrb, MuzzleHand.Right, new Color(0.8f, 1f, 0.55f)),
        };

        /// <summary>Every distinct asset path the table references (models, props, AOCs).</summary>
        public static List<string> AllPaths()
        {
            var set = new List<string>();
            foreach (HeroRow r in Rows)
            {
                AddUnique(set, r.ModelPath);
                AddUnique(set, r.RightPropPath);
                AddUnique(set, r.LeftPropPath);
                AddUnique(set, r.AnimatorPath);
            }
            return set;
        }

        /// <summary>Paths for which <paramref name="guidOf"/> returns null/empty (empty list = valid).</summary>
        public static List<string> FindMissingPaths(Func<string, string> guidOf)
        {
            var missing = new List<string>();
            foreach (string path in AllPaths())
            {
                if (string.IsNullOrEmpty(guidOf(path))) missing.Add(path);
            }
            return missing;
        }

        private static void AddUnique(List<string> list, string path)
        {
            if (!string.IsNullOrEmpty(path) && !list.Contains(path)) list.Add(path);
        }

        [MenuItem("FantasyManager/Visuals/Update Hero Visual Catalog (Roster)")]
        public static void Build()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<HeroVisualCatalog>(CatalogPath);
            if (catalog == null)
            {
                Log.Error($"HeroVisualCatalogBuilder: catalog not found at {CatalogPath} — nothing written.");
                return;
            }

            Func<string, string> guidOf = path =>
                AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets);

            var so = new SerializedObject(catalog);
            List<string> missing = Fill(so, guidOf, out int added, out int overwritten);
            if (missing.Count > 0)
            {
                Log.Error($"HeroVisualCatalogBuilder: {missing.Count} asset path(s) missing (not imported yet?) — " +
                    $"nothing written. Missing:\n{string.Join("\n", missing)}");
                return;
            }

            int newlyAddressable = EnsureAddressable(AllPaths(), guidOf);
            if (newlyAddressable < 0)
            {
                // Fill already changed the in-memory asset; reload so nothing half-done gets saved later.
                Resources.UnloadAsset(catalog);
                Log.Error("HeroVisualCatalogBuilder: aborted — catalog not saved (Addressable settings missing).");
                return;
            }
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Log.Info($"HeroVisualCatalogBuilder: +{added} entries, {overwritten} overwritten, " +
                $"{newlyAddressable} asset(s) newly marked Addressable.");
        }

        /// <summary>
        /// Writes the table into the catalog. Returns the missing paths; when non-empty NOTHING was written.
        /// Same CharacterId = overwrite, otherwise append. Other entries are never touched.
        /// </summary>
        public static List<string> Fill(SerializedObject so, Func<string, string> guidOf, out int added, out int overwritten)
        {
            added = 0;
            overwritten = 0;
            List<string> missing = FindMissingPaths(guidOf);
            if (missing.Count > 0) return missing;

            so.Update();
            SerializedProperty entries = so.FindProperty(FieldEntries);
            foreach (HeroRow row in Rows)
            {
                SerializedProperty element = FindEntry(entries, row.CharacterId);
                if (element == null)
                {
                    entries.arraySize++; // clones the last element — every field is overwritten below
                    element = entries.GetArrayElementAtIndex(entries.arraySize - 1);
                    added++;
                }
                else
                {
                    overwritten++;
                }

                element.FindPropertyRelative(FieldCharacterId).intValue = row.CharacterId;
                SetReference(element, FieldModel, guidOf(row.ModelPath));
                SetReference(element, FieldAnimator, guidOf(row.AnimatorPath));
                SetReference(element, FieldRightProp, row.RightPropPath == null ? null : guidOf(row.RightPropPath));
                SetReference(element, FieldLeftProp, row.LeftPropPath == null ? null : guidOf(row.LeftPropPath));
                element.FindPropertyRelative(FieldRightRot).vector3Value = row.RightRot;
                element.FindPropertyRelative(FieldLeftRot).vector3Value = row.LeftRot;
                element.FindPropertyRelative(FieldProjectile).enumValueIndex = (int)row.Projectile;
                element.FindPropertyRelative(FieldScale).floatValue = row.Scale;
                element.FindPropertyRelative(FieldMuzzle).enumValueIndex = (int)row.Muzzle;
                element.FindPropertyRelative(FieldTint).colorValue = row.Tint;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return missing;
        }

        /// <summary>Marks each path Addressable in the existing group (address = path). Returns how many were new.</summary>
        private static int EnsureAddressable(List<string> paths, Func<string, string> guidOf)
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings == null)
            {
                Log.Error("HeroVisualCatalogBuilder: Addressable settings not found — mark the new assets Addressable manually.");
                return -1;
            }

            AddressableAssetGroup group = settings.FindGroup(AddressableGroupName) ?? settings.DefaultGroup;
            int created = 0;
            foreach (string path in paths)
            {
                string guid = guidOf(path);
                if (settings.FindAssetEntry(guid) != null) continue;
                AddressableAssetEntry entry = settings.CreateOrMoveEntry(guid, group, false, false);
                if (entry == null) continue;
                entry.address = path; // existing convention: address = asset path
                created++;
            }
            if (created > 0)
            {
                settings.SetDirty(AddressableAssetSettings.ModificationEvent.EntryAdded, null, true);
                AssetDatabase.SaveAssets();
            }
            return created;
        }

        private static SerializedProperty FindEntry(SerializedProperty array, int characterId)
        {
            for (int i = 0; i < array.arraySize; i++)
            {
                SerializedProperty e = array.GetArrayElementAtIndex(i);
                if (e.FindPropertyRelative(FieldCharacterId).intValue == characterId) return e;
            }
            return null;
        }

        // AssetReference serializes as m_AssetGUID / m_SubObjectName / m_SubObjectType / m_SubObjectGUID.
        private static void SetReference(SerializedProperty element, string field, string guid)
        {
            SerializedProperty reference = element.FindPropertyRelative(field);
            if (reference == null) return;
            SetString(reference, "m_AssetGUID", guid ?? string.Empty);
            SetString(reference, "m_SubObjectName", string.Empty);
            SetString(reference, "m_SubObjectType", string.Empty);
            SetString(reference, "m_SubObjectGUID", string.Empty);
            SerializedProperty changed = reference.FindPropertyRelative("m_EditorAssetChanged");
            if (changed != null && changed.propertyType == SerializedPropertyType.Boolean) changed.boolValue = false;
        }

        private static void SetString(SerializedProperty parent, string name, string value)
        {
            SerializedProperty p = parent.FindPropertyRelative(name);
            if (p != null && p.propertyType == SerializedPropertyType.String) p.stringValue = value;
        }
    }
}
