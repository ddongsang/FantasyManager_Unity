using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace FantasyManager.Match
{
    /// <summary>Ranged projectile look of a character (hero-visuals §9). None = melee, no projectile.</summary>
    public enum ProjectileKind
    {
        None = 0,
        Arrow = 1,
        MagicOrb = 2,
        LightOrb = 3,
    }

    /// <summary>Which hand slot a projectile launches from (hero-visuals §9, V3 smoke). None = body center + height.</summary>
    public enum MuzzleHand
    {
        None = 0,
        Right = 1, // handslot.r — staff / wand
        Left = 2,  // handslot.l — bow
    }

    /// <summary>
    /// CharacterId → model / animator override / hand props / projectile (hero-visuals §5.1).
    /// A small data ScriptableObject that is itself Addressable (address <see cref="Address"/>) and
    /// loaded through IAssetService — no scene reference. Heavy assets are AssetReferences (Q3).
    /// </summary>
    [CreateAssetMenu(menuName = "FantasyManager/Hero Visual Catalog")]
    public sealed class HeroVisualCatalog : ScriptableObject
    {
        public const string Address = "HeroVisualCatalog";

        [SerializeField] private HeroVisualEntry[] _entries;
        [SerializeField] private AssetReferenceGameObject _arrowProjectile;     // §9
        [SerializeField] private AssetReferenceGameObject _magicOrbProjectile;
        [SerializeField] private AssetReferenceGameObject _lightOrbProjectile;

        /// <summary>Linear search (≤10 entries, spawn time only). Duplicate id = first entry; miss = null.</summary>
        public HeroVisualEntry Find(int characterId)
        {
            if (_entries == null) return null;
            for (int i = 0; i < _entries.Length; i++)
            {
                HeroVisualEntry e = _entries[i];
                if (e != null && e.CharacterId == characterId) return e;
            }
            return null;
        }

        /// <summary>The projectile prefab reference of a kind; None / unknown → null.</summary>
        public AssetReferenceGameObject ProjectileRef(ProjectileKind kind)
        {
            switch (kind)
            {
                case ProjectileKind.Arrow: return _arrowProjectile;
                case ProjectileKind.MagicOrb: return _magicOrbProjectile;
                case ProjectileKind.LightOrb: return _lightOrbProjectile;
                default: return null;
            }
        }

        /// <summary>Preload input: RuntimeKey of every non-empty reference (entries + projectiles).</summary>
        public void CollectAllKeys(List<object> into)
        {
            if (into == null) return;
            if (_entries != null)
            {
                for (int i = 0; i < _entries.Length; i++)
                {
                    HeroVisualEntry e = _entries[i];
                    if (e == null) continue;
                    AddKey(into, e.Model);
                    AddKey(into, e.Animator);
                    AddKey(into, e.RightHandProp);
                    AddKey(into, e.LeftHandProp);
                }
            }
            AddKey(into, _arrowProjectile);
            AddKey(into, _magicOrbProjectile);
            AddKey(into, _lightOrbProjectile);
        }

        private static void AddKey(List<object> into, AssetReference reference)
        {
            if (reference != null && reference.RuntimeKeyIsValid()) into.Add(reference.RuntimeKey);
        }

#if UNITY_EDITOR
        private string _lastValidationReport; // log only when the problem set changes (OnValidate runs per edit)

        // Inspector-time authoring check (hero-visuals §14): ids must be ≥1 and unique (Find matches the
        // CharacterTable id), Model + Animator are required, ModelScale ≤ 0 is reset to 1 — array slots added
        // in the Inspector start at 0, not at the field initializer.
        private void OnValidate()
        {
            if (_entries == null) return;

            var problems = new List<string>();
            var seen = new HashSet<int>();
            for (int i = 0; i < _entries.Length; i++)
            {
                HeroVisualEntry e = _entries[i];
                if (e == null) continue;

                if (e.ModelScale <= 0f) e.ModelScale = 1f;
                if (e.CharacterId <= 0) problems.Add($"Element {i}: Character Id {e.CharacterId} (must be ≥ 1)");
                else if (!seen.Add(e.CharacterId)) problems.Add($"Element {i}: duplicate Character Id {e.CharacterId} (Find uses the first)");
                if (e.Model == null || !e.Model.RuntimeKeyIsValid()) problems.Add($"Element {i}: Model is empty");
                if (e.Animator == null || !e.Animator.RuntimeKeyIsValid()) problems.Add($"Element {i}: Animator is empty");
            }

            string report = problems.Count == 0 ? null : string.Join("\n", problems);
            if (report == _lastValidationReport) return;
            _lastValidationReport = report;
            if (report != null) FantasyManager.Core.Log.Warn($"HeroVisualCatalog '{name}':\n{report}");
        }
#endif
    }

    [Serializable]
    public sealed class HeroVisualEntry
    {
        public int CharacterId;
        public AssetReferenceGameObject Model;                          // KayKit character FBX
        public AssetReferenceT<AnimatorOverrideController> Animator;    // AOC_<Class> (§6.2)
        public AssetReferenceGameObject RightHandProp;                  // attached to handslot.r (empty = none)
        public AssetReferenceGameObject LeftHandProp;                   // attached to handslot.l
        [Tooltip("Local rotation (degrees) of the right-hand prop under handslot.r — fixes props held the wrong way.")]
        public Vector3 RightHandPropRotation;
        [Tooltip("Local rotation (degrees) of the left-hand prop under handslot.l — e.g. bow string toward the body.")]
        public Vector3 LeftHandPropRotation;
        public ProjectileKind Projectile;                               // None / Arrow / MagicOrb / LightOrb (§9)
        public float ModelScale = 1f;                                   // TODO tune after first import
        [Tooltip("Hand slot the projectile launches from (V3 smoke: orbs from the body center looked off). None = body center.")]
        public MuzzleHand MuzzleHand;
        [Tooltip("Color multiplied into every renderer's _BaseColor (MaterialPropertyBlock, skills §11.3). White = unchanged. " +
                 "Lets one KayKit model look like another hero (e.g. steel-blue Knight).")]
        public Color Tint = Color.white;

        /// <summary>Plain-key view of this entry (null for empty references) — the testable seam of HeroModel.</summary>
        public HeroVisualKeys ToKeys() => new HeroVisualKeys(
            KeyOf(Model), KeyOf(Animator), KeyOf(RightHandProp), KeyOf(LeftHandProp), ModelScale,
            RightHandPropRotation, LeftHandPropRotation, MuzzleHand, ResolveTint(Tint));

        /// <summary>
        /// An entry serialized before the Tint field existed (or a slot added in the Inspector) can read as
        /// (0,0,0,0) — fully transparent black is never a real tint, so treat it as "unset" = white.
        /// </summary>
        public static Color ResolveTint(Color tint) => tint.a <= 0f ? Color.white : tint;

        private static object KeyOf(AssetReference reference) =>
            reference != null && reference.RuntimeKeyIsValid() ? reference.RuntimeKey : null;
    }
}
