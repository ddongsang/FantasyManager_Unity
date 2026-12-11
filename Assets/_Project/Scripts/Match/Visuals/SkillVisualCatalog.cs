using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace FantasyManager.Match
{
    /// <summary>
    /// BaseSkillId -> skill visuals (skills spec §13.3). A small data ScriptableObject that is itself
    /// Addressable (address <see cref="Address"/>) and loaded at boot through IAssetService, next to the
    /// HeroVisualCatalog. Missing catalog = everything falls back to placeholders (code-built VFX, the
    /// Animator's placeholder skill clips). The VFX references are empty on purpose until real assets exist
    /// (spec §17 Q9); the clip table and placeholder colors are filled by the editor menu
    /// "FantasyManager/Art/Build Skill Visual Catalog".
    /// </summary>
    [CreateAssetMenu(menuName = "FantasyManager/Skill Visual Catalog")]
    public sealed class SkillVisualCatalog : ScriptableObject
    {
        public const string Address = "SkillVisualCatalog";

        // Serialized field names are mirrored by the editor builder (SerializedObject access by name).
        [SerializeField] private SkillVisualEntry[] _skills;
        [SerializeField] private StatusVisualEntry[] _statuses;

        /// <summary>Test / runtime seam — the editor builder fills the asset through SerializedObject.</summary>
        internal void SetEntries(SkillVisualEntry[] skills, StatusVisualEntry[] statuses)
        {
            _skills = skills;
            _statuses = statuses;
        }

        internal IReadOnlyList<SkillVisualEntry> Skills => _skills ?? Array.Empty<SkillVisualEntry>();

        /// <summary>
        /// Entry of a skill id. Enhanced skills (101..199) use their base id's entry (§13.1/§13.3); an exact
        /// id match wins when someone authored one. Linear search (~21 entries, cast time only). Miss = null.
        /// </summary>
        public SkillVisualEntry Find(int skillId)
        {
            if (_skills == null) return null;
            SkillVisualEntry byBase = null;
            int baseId = BaseIdOf(skillId);
            for (int i = 0; i < _skills.Length; i++)
            {
                SkillVisualEntry e = _skills[i];
                if (e == null) continue;
                if (e.BaseSkillId == skillId) return e;
                if (byBase == null && e.BaseSkillId == baseId) byBase = e;
            }
            return byBase;
        }

        public StatusVisualEntry FindStatus(StatusKind kind)
        {
            if (_statuses == null) return null;
            for (int i = 0; i < _statuses.Length; i++)
            {
                StatusVisualEntry e = _statuses[i];
                if (e != null && e.Kind == kind) return e;
            }
            return null;
        }

        /// <summary>Preload input: RuntimeKey of every non-empty VFX reference (clips are direct references).</summary>
        public void CollectAllKeys(List<object> into)
        {
            if (into == null) return;
            if (_skills != null)
            {
                for (int i = 0; i < _skills.Length; i++)
                {
                    SkillVisualEntry e = _skills[i];
                    if (e == null) continue;
                    AddKey(into, e.CastVfx);
                    AddKey(into, e.ImpactVfx);
                    AddKey(into, e.ProjectileVfx);
                }
            }
            if (_statuses != null)
            {
                for (int i = 0; i < _statuses.Length; i++)
                {
                    if (_statuses[i] != null) AddKey(into, _statuses[i].LoopVfx);
                }
            }
        }

        private static void AddKey(List<object> into, AssetReference reference)
        {
            if (reference != null && reference.RuntimeKeyIsValid()) into.Add(reference.RuntimeKey);
        }

        // ── Pure helpers (EditMode-testable) ─────────────────────────────

        /// <summary>
        /// Base skill id of an id: enhanced genetic skills are baseId + 100 (101..199 -> 1..99, the genetics
        /// ApplyMutation rule, skills §12); everything else (1..99, class 201+) is its own base.
        /// </summary>
        public static int BaseIdOf(int skillId) => skillId > 100 && skillId < 200 ? skillId - 100 : skillId;

        /// <summary>Entry-less / unset-color fallback (alpha 0 = never authored). TODO tune with the VFX pass.</summary>
        public static Color DefaultColorFor(int skillId)
        {
            switch (BaseIdOf(skillId))
            {
                case 1: return new Color(1.00f, 0.60f, 0.20f); // 강타
                case 2: return new Color(1.00f, 0.40f, 0.10f); // 화염구
                case 3: return new Color(0.40f, 1.00f, 0.50f); // 치유
                case 4: return new Color(0.50f, 0.80f, 1.00f); // 방어막
                case 5: return new Color(1.00f, 1.00f, 0.40f); // 가속
                case 6: return new Color(0.60f, 0.30f, 0.90f); // 독격
                case 7: return new Color(1.00f, 0.25f, 0.25f); // 도발
                case 9: return new Color(1.00f, 0.60f, 0.15f);  // 전투 함성
                case 11: return new Color(0.60f, 0.60f, 0.60f); // 연막
                case 12: return new Color(1.00f, 1.00f, 1.00f); // 저격
                case 14: return new Color(0.65f, 0.30f, 0.85f); // 독화살 비
                case 15: return new Color(1.00f, 0.35f, 0.10f); // 화염 폭풍
                case 16: return new Color(0.15f, 0.20f, 0.55f); // 마력 약화
                case 17: return new Color(0.80f, 0.10f, 0.25f); // 생명 흡수
                case 18: return new Color(1.00f, 0.85f, 0.20f); // 축복의 기도
                case 19: return new Color(1.00f, 0.95f, 0.65f); // 성역
                case 8: return new Color(0.85f, 0.55f, 0.25f);  // 도약 강타 (R2b placeholder)
                case 10: return new Color(0.35f, 0.15f, 0.45f); // 그림자 걸음 (R2b placeholder — purple/black, §4.10)
                case 13: return new Color(0.55f, 0.85f, 0.55f); // 뒤로 도약 (R2b placeholder)
                case 201: return new Color(0.90f, 0.90f, 0.90f); // 휩쓸기
                case 202: return new Color(0.90f, 0.80f, 0.30f); // 약점 사격
                case 203: return new Color(0.50f, 0.85f, 1.00f); // 서리 폭발
                case 204: return new Color(0.75f, 0.10f, 0.30f); // 급소 찌르기
                case 205: return new Color(1.00f, 1.00f, 0.70f); // 치유의 빛
                default: return new Color(1.00f, 1.00f, 1.00f);
            }
        }

        /// <summary>Default status loop color per kind (every StatusKind has one — a test enforces it).</summary>
        public static Color DefaultStatusColor(StatusKind kind)
        {
            switch (kind)
            {
                case StatusKind.Shield: return new Color(0.50f, 0.80f, 1.00f);
                case StatusKind.Taunt: return new Color(1.00f, 0.25f, 0.25f);
                case StatusKind.Haste: return new Color(1.00f, 1.00f, 0.40f);
                case StatusKind.Slow: return new Color(0.40f, 0.60f, 1.00f);
                case StatusKind.DefenseUp: return new Color(0.80f, 0.80f, 0.85f);
                case StatusKind.Poison: return new Color(0.60f, 0.30f, 0.90f);
                case StatusKind.DefenseDown: return new Color(0.85f, 0.45f, 0.15f);
                default: return Color.white;
            }
        }

        /// <summary>Placeholder color of a skill; null catalog / missing entry / unset color -> the default table.</summary>
        public static Color ResolveColor(SkillVisualCatalog catalog, int skillId)
        {
            SkillVisualEntry e = catalog != null ? catalog.Find(skillId) : null;
            return e != null && e.PlaceholderColor.a > 0f ? e.PlaceholderColor : DefaultColorFor(skillId);
        }

        /// <summary>Placeholder color of a status loop; same fallback rules as <see cref="ResolveColor"/>.</summary>
        public static Color ResolveStatusColor(SkillVisualCatalog catalog, StatusKind kind)
        {
            StatusVisualEntry e = catalog != null ? catalog.FindStatus(kind) : null;
            return e != null && e.PlaceholderColor.a > 0f ? e.PlaceholderColor : DefaultStatusColor(kind);
        }

        /// <summary>Scale of the (placeholder or real) VFX: enhanced skills use the same VFX, enlarged.</summary>
        public static float ResolveScale(SkillVisualCatalog catalog, SkillDef skill)
        {
            if (skill == null || !skill.IsEnhanced) return 1f;
            SkillVisualEntry e = catalog != null ? catalog.Find(skill.BaseSkillId) : null;
            return e != null && e.EnhancedScale > 0f ? e.EnhancedScale : SkillVisualEntry.DefaultEnhancedScale;
        }
    }

    /// <summary>One skill's visuals (skills spec §13.3). Keyed by BaseSkillId: genetic 1..19 + class 201..205.</summary>
    [Serializable]
    public sealed class SkillVisualEntry
    {
        public const float DefaultEnhancedScale = 1.3f;

        [SerializeField] private int _baseSkillId;
        [Tooltip("Empty = placeholder burst. Real VFX hookup is the later 'fill the slots' task (spec §17 Q9).")]
        [SerializeField] private AssetReferenceGameObject _castVfx;     // at the caster
        [SerializeField] private AssetReferenceGameObject _impactVfx;   // at the target / area center
        [SerializeField] private AssetReferenceGameObject _projectileVfx; // projectile skills (empty = the caster's own projectile kind)
        [Tooltip("Cast animation (direct reference — Rig_Medium clip). Empty = the Animator's placeholder skill clip.")]
        [SerializeField] private AnimationClip _skillClip;
        [Tooltip("Placeholder VFX color. Alpha 0 = unset (code default per skill).")]
        [SerializeField] private Color _placeholderColor = new Color(1f, 1f, 1f, 0f);
        [SerializeField] private float _enhancedScale = DefaultEnhancedScale;

        public int BaseSkillId => _baseSkillId;
        public AssetReferenceGameObject CastVfx => _castVfx;
        public AssetReferenceGameObject ImpactVfx => _impactVfx;
        public AssetReferenceGameObject ProjectileVfx => _projectileVfx;
        public AnimationClip SkillClip => _skillClip;
        public Color PlaceholderColor => _placeholderColor;
        public float EnhancedScale => _enhancedScale;

        public SkillVisualEntry() { }

        public SkillVisualEntry(int baseSkillId, AnimationClip skillClip, Color placeholderColor,
            float enhancedScale = DefaultEnhancedScale)
        {
            _baseSkillId = baseSkillId;
            _skillClip = skillClip;
            _placeholderColor = placeholderColor;
            _enhancedScale = enhancedScale;
        }
    }

    /// <summary>One status kind's persistent visual (skills spec §13.3/§13.5).</summary>
    [Serializable]
    public sealed class StatusVisualEntry
    {
        [SerializeField] private StatusKind _kind;
        [SerializeField] private AssetReferenceGameObject _loopVfx;
        [Tooltip("Placeholder loop color. Alpha 0 = unset (code default per kind).")]
        [SerializeField] private Color _placeholderColor = new Color(1f, 1f, 1f, 0f);

        public StatusKind Kind => _kind;
        public AssetReferenceGameObject LoopVfx => _loopVfx;
        public Color PlaceholderColor => _placeholderColor;

        public StatusVisualEntry() { }

        public StatusVisualEntry(StatusKind kind, Color placeholderColor)
        {
            _kind = kind;
            _placeholderColor = placeholderColor;
        }
    }
}
