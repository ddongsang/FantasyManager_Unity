using System;
using System.Collections.Generic;
using FantasyManager.Core;
using UnityEditor;
using UnityEngine;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Creates / fills the SkillVisualCatalog asset (skills spec §13.1/§13.3). Menu:
    /// FantasyManager/Art/Build Skill Visual Catalog. Writes the 24 skill entries (genetic 1..19 + class
    /// 201..205) with the spec's default cast clips and placeholder colors, plus the 7 status entries. VFX
    /// references are left empty (spec §17 Q9: assets on hold).
    ///
    /// The Editor assembly cannot reference Match (where the catalog type lives), so the asset is created by
    /// type name and written through SerializedObject using the catalog's serialized field names — the tests
    /// (SkillVisualCatalogBuilderTests) pin those names and the colors against the real types.
    /// Idempotent: re-running only fills what is empty (a null clip, an unset color) and appends missing
    /// entries — clips / VFX the user already chose are never overwritten. If any clip name is missing from the
    /// Rig_Medium animation FBXs, NOTHING is written.
    /// After the first run the asset must be marked Addressable with address "SkillVisualCatalog".
    /// </summary>
    public static class SkillVisualCatalogBuilder
    {
        public const string CatalogPath = KayKitImportPostprocessor.Root + "SkillVisualCatalog.asset";
        public const string CatalogAddress = "SkillVisualCatalog";
        public const string CatalogTypeName = "FantasyManager.Match.SkillVisualCatalog, FantasyManager.Match";

        // Serialized member names (mirrors SkillVisualCatalog / SkillVisualEntry / StatusVisualEntry).
        public const string FieldSkills = "_skills";
        public const string FieldStatuses = "_statuses";
        public const string FieldBaseSkillId = "_baseSkillId";
        public const string FieldSkillClip = "_skillClip";
        public const string FieldPlaceholderColor = "_placeholderColor";
        public const string FieldEnhancedScale = "_enhancedScale";
        public const string FieldKind = "_kind";
        public const float DefaultEnhancedScale = 1.3f;

        public readonly struct SkillRow
        {
            public readonly int BaseSkillId;
            public readonly string DisplayName; // documentation only (the sim's SkillTable owns the real name)
            public readonly string ClipName;    // spec §13.1 provisional clip table
            public readonly Color Color;        // placeholder VFX color

            public SkillRow(int id, string displayName, string clipName, Color color)
            {
                BaseSkillId = id;
                DisplayName = displayName;
                ClipName = clipName;
                Color = color;
            }
        }

        public readonly struct StatusRow
        {
            public readonly string KindName; // StatusKind member name
            public readonly Color Color;
            public StatusRow(string kindName, Color color) { KindName = kindName; Color = color; }
        }

        // Spec §13.1 clip table (TODO smoke tuning). Projectile skills (2, 202, 203) use clips that fire early.
        public static readonly SkillRow[] SkillRows =
        {
            new SkillRow(1, "강타", "Melee_1H_Attack_Jump_Chop", new Color(1.00f, 0.60f, 0.20f)),
            new SkillRow(2, "화염구", "Ranged_Magic_Spellcasting", new Color(1.00f, 0.40f, 0.10f)),
            new SkillRow(3, "치유", "Ranged_Magic_Spellcasting_Long", new Color(0.40f, 1.00f, 0.50f)),
            new SkillRow(4, "방어막", "Melee_Block", new Color(0.50f, 0.80f, 1.00f)),
            new SkillRow(5, "가속", "Ranged_Magic_Raise", new Color(1.00f, 1.00f, 0.40f)),
            new SkillRow(6, "독격", "Melee_Dualwield_Attack_Stab", new Color(0.60f, 0.30f, 0.90f)),
            new SkillRow(7, "도발", "Melee_2H_Attack_Spin", new Color(1.00f, 0.25f, 0.25f)),
            // hero-roster §3.5 (R2) — placeholder colors; clips reuse names already in this table (known to exist).
            new SkillRow(9, "전투 함성", "Melee_2H_Attack_Spin", new Color(1.00f, 0.60f, 0.15f)),
            new SkillRow(11, "연막", "Ranged_Magic_Raise", new Color(0.60f, 0.60f, 0.60f)),
            new SkillRow(12, "저격", "Ranged_Bow_Release", new Color(1.00f, 1.00f, 1.00f)),
            new SkillRow(14, "독화살 비", "Ranged_Bow_Release", new Color(0.65f, 0.30f, 0.85f)),
            new SkillRow(15, "화염 폭풍", "Ranged_Magic_Spellcasting", new Color(1.00f, 0.35f, 0.10f)),
            new SkillRow(16, "마력 약화", "Ranged_Magic_Shoot", new Color(0.15f, 0.20f, 0.55f)),
            new SkillRow(17, "생명 흡수", "Ranged_Magic_Shoot", new Color(0.80f, 0.10f, 0.25f)),
            new SkillRow(18, "축복의 기도", "Ranged_Magic_Spellcasting_Long", new Color(1.00f, 0.85f, 0.20f)),
            new SkillRow(19, "성역", "Ranged_Magic_Summon", new Color(1.00f, 0.95f, 0.65f)),
            // hero-roster §4.10 (R2b) — motions per spec (10 = placeholder attack motion); placeholder colors TODO(view pass).
            new SkillRow(8, "도약 강타", "Melee_1H_Attack_Jump_Chop", new Color(0.85f, 0.55f, 0.25f)),
            new SkillRow(10, "그림자 걸음", "Melee_Dualwield_Attack_Stab", new Color(0.35f, 0.15f, 0.45f)),
            new SkillRow(13, "뒤로 도약", "Jump_Full_Short", new Color(0.55f, 0.85f, 0.55f)),
            new SkillRow(201, "휩쓸기", "Melee_2H_Attack_Spinning", new Color(0.90f, 0.90f, 0.90f)),
            new SkillRow(202, "약점 사격", "Ranged_Bow_Release", new Color(0.90f, 0.80f, 0.30f)),
            new SkillRow(203, "서리 폭발", "Ranged_Magic_Shoot", new Color(0.50f, 0.85f, 1.00f)),
            new SkillRow(204, "급소 찌르기", "Melee_Dualwield_Attack_Chop", new Color(0.75f, 0.10f, 0.30f)),
            new SkillRow(205, "치유의 빛", "Ranged_Magic_Summon", new Color(1.00f, 1.00f, 0.70f)),
        };

        public static readonly StatusRow[] StatusRows =
        {
            new StatusRow("Shield", new Color(0.50f, 0.80f, 1.00f)),
            new StatusRow("Taunt", new Color(1.00f, 0.25f, 0.25f)),
            new StatusRow("Haste", new Color(1.00f, 1.00f, 0.40f)),
            new StatusRow("Slow", new Color(0.40f, 0.60f, 1.00f)),
            new StatusRow("DefenseUp", new Color(0.80f, 0.80f, 0.85f)),
            new StatusRow("Poison", new Color(0.60f, 0.30f, 0.90f)),
            new StatusRow("DefenseDown", new Color(0.85f, 0.45f, 0.15f)),
        };

        /// <summary>Clip names the table references that no Rig_Medium animation FBX contains (empty = valid).</summary>
        public static List<string> FindMissingClipNames(Dictionary<string, AnimationClip> clips = null)
        {
            clips ??= HeroAnimatorBuilder.LoadClips();
            var missing = new List<string>();
            foreach (SkillRow row in SkillRows)
            {
                if (!clips.ContainsKey(row.ClipName) && !missing.Contains(row.ClipName)) missing.Add(row.ClipName);
            }
            return missing;
        }

        [MenuItem("FantasyManager/Art/Build Skill Visual Catalog")]
        public static void Build()
        {
            Dictionary<string, AnimationClip> clips = HeroAnimatorBuilder.LoadClips();
            List<string> missing = FindMissingClipNames(clips);
            if (missing.Count > 0)
            {
                Log.Error($"SkillVisualCatalogBuilder: {missing.Count} clip(s) not found in the Rig_Medium animation FBXs — " +
                    $"nothing written. Missing: {string.Join(", ", missing)}");
                return;
            }

            Type type = Type.GetType(CatalogTypeName);
            if (type == null)
            {
                Log.Error($"SkillVisualCatalogBuilder: type '{CatalogTypeName}' not found (compile errors?) — nothing written.");
                return;
            }

            var asset = AssetDatabase.LoadAssetAtPath(CatalogPath, type) as ScriptableObject;
            bool created = asset == null;
            if (created)
            {
                asset = ScriptableObject.CreateInstance(type);
                AssetDatabase.CreateAsset(asset, CatalogPath);
            }

            Fill(new SerializedObject(asset), clips, out int addedSkills, out int addedStatuses);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();

            Log.Info($"SkillVisualCatalogBuilder: {(created ? "created" : "updated")} {CatalogPath} " +
                $"(+{addedSkills} skill entries, +{addedStatuses} status entries). " +
                $"Mark it Addressable with address '{CatalogAddress}' (Inspector > Addressable checkbox) if it is not yet.");
        }

        /// <summary>Fills an (empty or partial) catalog through SerializedObject. Never overwrites user-set values.</summary>
        public static void Fill(SerializedObject so, Dictionary<string, AnimationClip> clips, out int addedSkills,
            out int addedStatuses)
        {
            so.Update();
            addedSkills = 0;
            addedStatuses = 0;

            SerializedProperty skills = so.FindProperty(FieldSkills);
            foreach (SkillRow row in SkillRows)
            {
                SerializedProperty element = FindSkillElement(skills, row.BaseSkillId);
                if (element == null)
                {
                    skills.arraySize++;
                    element = skills.GetArrayElementAtIndex(skills.arraySize - 1);
                    element.FindPropertyRelative(FieldBaseSkillId).intValue = row.BaseSkillId;
                    element.FindPropertyRelative(FieldEnhancedScale).floatValue = DefaultEnhancedScale;
                    element.FindPropertyRelative(FieldSkillClip).objectReferenceValue = null;
                    element.FindPropertyRelative(FieldPlaceholderColor).colorValue = new Color(1f, 1f, 1f, 0f);
                    ClearAssetReference(element, "_castVfx");   // arraySize++ clones the last element: drop its VFX refs
                    ClearAssetReference(element, "_impactVfx");
                    ClearAssetReference(element, "_projectileVfx");
                    addedSkills++;
                }

                SerializedProperty clipProp = element.FindPropertyRelative(FieldSkillClip);
                if (clipProp.objectReferenceValue == null) clipProp.objectReferenceValue = clips[row.ClipName];
                SerializedProperty colorProp = element.FindPropertyRelative(FieldPlaceholderColor);
                if (colorProp.colorValue.a <= 0f) colorProp.colorValue = row.Color;
            }

            SerializedProperty statuses = so.FindProperty(FieldStatuses);
            foreach (StatusRow row in StatusRows)
            {
                SerializedProperty element = FindStatusElement(statuses, row.KindName);
                if (element == null)
                {
                    statuses.arraySize++;
                    element = statuses.GetArrayElementAtIndex(statuses.arraySize - 1);
                    SetEnumByName(element.FindPropertyRelative(FieldKind), row.KindName);
                    element.FindPropertyRelative(FieldPlaceholderColor).colorValue = new Color(1f, 1f, 1f, 0f);
                    ClearAssetReference(element, "_loopVfx");
                    addedStatuses++;
                }

                SerializedProperty colorProp = element.FindPropertyRelative(FieldPlaceholderColor);
                if (colorProp.colorValue.a <= 0f) colorProp.colorValue = row.Color;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Problems of a catalog asset (empty = OK): duplicate base ids, a skill clip that is not a Rig_Medium FBX
        /// clip (skeleton compatibility), a clip outside the table's known ids. Empty clips are fine (placeholder).
        /// </summary>
        public static List<string> FindCatalogProblems(UnityEngine.Object catalog, IEnumerable<AnimationClip> rigClips)
        {
            var problems = new List<string>();
            var so = new SerializedObject(catalog);
            SerializedProperty skills = so.FindProperty(FieldSkills);
            var valid = new HashSet<AnimationClip>(rigClips);
            var seen = new HashSet<int>();
            for (int i = 0; i < skills.arraySize; i++)
            {
                SerializedProperty e = skills.GetArrayElementAtIndex(i);
                int id = e.FindPropertyRelative(FieldBaseSkillId).intValue;
                if (!seen.Add(id)) problems.Add($"duplicate BaseSkillId {id}");
                var clip = e.FindPropertyRelative(FieldSkillClip).objectReferenceValue as AnimationClip;
                if (clip != null && !valid.Contains(clip)) problems.Add($"skill {id}: clip '{clip.name}' is not a Rig_Medium FBX clip");
            }
            return problems;
        }

        // Addressables AssetReference serializes as m_AssetGUID / m_SubObjectName / m_SubObjectType (+ editor cache).
        private static void ClearAssetReference(SerializedProperty element, string field)
        {
            SerializedProperty reference = element.FindPropertyRelative(field);
            if (reference == null) return;
            SetString(reference, "m_AssetGUID");
            SetString(reference, "m_SubObjectName");
            SetString(reference, "m_SubObjectType");
        }

        private static void SetString(SerializedProperty parent, string name)
        {
            SerializedProperty p = parent.FindPropertyRelative(name);
            if (p != null && p.propertyType == SerializedPropertyType.String) p.stringValue = string.Empty;
        }

        private static SerializedProperty FindSkillElement(SerializedProperty array, int baseSkillId)
        {
            for (int i = 0; i < array.arraySize; i++)
            {
                SerializedProperty e = array.GetArrayElementAtIndex(i);
                if (e.FindPropertyRelative(FieldBaseSkillId).intValue == baseSkillId) return e;
            }
            return null;
        }

        private static SerializedProperty FindStatusElement(SerializedProperty array, string kindName)
        {
            for (int i = 0; i < array.arraySize; i++)
            {
                SerializedProperty e = array.GetArrayElementAtIndex(i);
                SerializedProperty kind = e.FindPropertyRelative(FieldKind);
                int index = kind.enumValueIndex;
                if (index >= 0 && index < kind.enumNames.Length && kind.enumNames[index] == kindName) return e;
            }
            return null;
        }

        private static void SetEnumByName(SerializedProperty enumProp, string name)
        {
            string[] names = enumProp.enumNames;
            int index = Array.IndexOf(names, name);
            if (index >= 0) enumProp.enumValueIndex = index;
        }
    }
}
