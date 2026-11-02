using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Plain view of a HeroVisualEntry (hero-visuals §4/§5.1): the asset keys HeroModel hands to
    /// IAssetService (addresses or AssetReference.RuntimeKey), null = not set, plus per-prop local rotation
    /// offsets. Lets EditMode tests drive HeroModel with plain string keys and a fake IAssetService, without
    /// Addressables types.
    /// </summary>
    public readonly struct HeroVisualKeys
    {
        public readonly object Model;
        public readonly object Animator;
        public readonly object RightProp;
        public readonly object LeftProp;
        public readonly float Scale;
        public readonly Vector3 RightPropEuler; // local rotation of the prop under handslot.r (degrees)
        public readonly Vector3 LeftPropEuler;  // local rotation of the prop under handslot.l (degrees)
        public readonly MuzzleHand Muzzle;      // projectile launch hand slot (None = body center)

        /// <summary>Catalog tint (skills §11.3): multiplied into _BaseColor. White = no change.</summary>
        public readonly Color Tint;

        public HeroVisualKeys(object model, object animator, object rightProp, object leftProp, float scale,
            Vector3 rightPropEuler = default, Vector3 leftPropEuler = default, MuzzleHand muzzle = MuzzleHand.None,
            Color? tint = null)
        {
            Tint = tint ?? Color.white;
            Model = model;
            Animator = animator;
            RightProp = rightProp;
            LeftProp = leftProp;
            Scale = scale;
            RightPropEuler = rightPropEuler;
            LeftPropEuler = leftPropEuler;
            Muzzle = muzzle;
        }

        /// <summary>A model and an animator override are the minimum for a usable visual.</summary>
        public bool IsUsable => Model != null && Animator != null;
    }
}
