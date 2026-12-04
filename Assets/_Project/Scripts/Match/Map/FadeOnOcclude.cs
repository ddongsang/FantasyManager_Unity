using FantasyManager.Core;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Occlusion dither swap (map-terrain §9.2, ✅Q6) — on an obstacle prefab root (or any decoration; no collider needed — occlusion uses renderer bounds).
    /// <see cref="SetFaded"/>(true) replaces every material slot of the child renderers with <c>_fadeMaterial</c> (the
    /// pack's dither material, same atlas); (false) puts the original <c>sharedMaterials</c> back. Shared materials
    /// themselves are never changed, only the renderers' slots. Display only (the sim never reads it).
    /// The renderer / material snapshot is taken lazily on first use (Awake also does it) so EditMode tests work.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FadeOnOcclude : MonoBehaviour
    {
        [Tooltip("Dither material of the mesh's pack (M_DitherFade_Forest / _Hexagon). Filled by ObstaclePrefabBuilder. Empty = one Warn, no fading.")]
        [SerializeField] private Material _fadeMaterial;

        private Renderer[] _renderers;
        private Material[][] _originals;    // sharedMaterials per renderer, captured once
        private Material[][] _fadeSlots;    // the fade material repeated per slot (built on first fade)
        private bool _cached;
        private bool _faded;
        private bool _warnedNoMaterial;

        /// <summary>True while the dither material is applied.</summary>
        public bool IsFaded => _faded;

        /// <summary>Time (OcclusionFader's clock) the last occlusion was seen; written by <see cref="MarkOccluded"/>.</summary>
        public float LastOccludedTime { get; private set; }

        private void Awake() => EnsureCache();

        /// <summary>Records the occlusion time and fades. Allocation-free once the first fade built its arrays.</summary>
        public void MarkOccluded(float now)
        {
            LastOccludedTime = now;
            SetFaded(true);
        }

        /// <summary>
        /// All slots → fade material / back to the originals. Already in that state = nothing happens.
        /// Empty <c>_fadeMaterial</c> = one Warn (first call), no change.
        /// </summary>
        public void SetFaded(bool faded)
        {
            if (_fadeMaterial == null)
            {
                if (!_warnedNoMaterial)
                {
                    _warnedNoMaterial = true;
                    Log.Warn($"FadeOnOcclude: '{name}' has no _fadeMaterial — it will not fade (map-terrain §9.2).");
                }
                return;
            }
            if (_faded == faded) return;
            EnsureCache();

            if (faded && _fadeSlots == null)
            {
                _fadeSlots = new Material[_renderers.Length][];
                for (int i = 0; i < _renderers.Length; i++)
                {
                    var slots = new Material[_originals[i].Length];
                    for (int k = 0; k < slots.Length; k++) slots[k] = _fadeMaterial;
                    _fadeSlots[i] = slots;
                }
            }

            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null) continue; // Unity null: destroyed renderer
                r.sharedMaterials = faded ? _fadeSlots[i] : _originals[i];
            }
            _faded = faded;
        }

        /// <summary>
        /// True when <paramref name="ray"/> meets the world bounds of any cached, enabled renderer within
        /// <paramref name="maxDistance"/> (map-terrain §9.2, ✅Q13 — the picture, not the sim footprint collider).
        /// Bounds are read fresh each call; no allocation.
        /// </summary>
        public bool IntersectsRay(Ray ray, float maxDistance)
        {
            EnsureCache();
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r.bounds.IntersectRay(ray, out float distance) && distance <= maxDistance) return true;
            }
            return false;
        }

        private void EnsureCache()
        {
            if (_cached) return;
            _cached = true;
            _renderers = GetComponentsInChildren<Renderer>(true);
            _originals = new Material[_renderers.Length][];
            for (int i = 0; i < _renderers.Length; i++) _originals[i] = _renderers[i].sharedMaterials;
        }
    }
}
