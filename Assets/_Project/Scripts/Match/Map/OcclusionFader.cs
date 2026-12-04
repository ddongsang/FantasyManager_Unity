using System;
using System.Collections.Generic;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Occlusion dither driver (map-terrain §9.2). Added at runtime by MatchLauncher once the map loaded (never for the
    /// open map, never in the Lobby). 10 Hz: for every target point a ray Main Camera → point; every <see cref="FadeOnOcclude"/>
    /// whose renderer bounds the ray meets before the point (✅Q13, no physics) gets its occlusion time refreshed and is faded; anything not occluded for
    /// <see cref="RestoreDelaySeconds"/> is restored. Display only, no event subscriptions, no per-tick allocation.
    /// </summary>
    public sealed class OcclusionFader : MonoBehaviour
    {
        /// <summary>Tick period (10 Hz).</summary>
        public const float TickIntervalSeconds = 0.1f;

        /// <summary>TODO(Play Mode tuning): provisional — restore this long after the last occlusion.</summary>
        public const float RestoreDelaySeconds = 0.3f;

        /// <summary>TODO(Play Mode tuning): provisional — head height above a hero / pawn position.</summary>
        public const float TargetHeightMeters = 1.2f;

        private readonly List<FadeOnOcclude> _all = new();
        private readonly List<Vector3> _targets = new(16);
        private Action<List<Vector3>> _collectTargets;
        private float _accumulator;
        private bool _ready;

        /// <summary>
        /// Builds the collider → FadeOnOcclude lookup under <paramref name="mapRoot"/> (once; no GetComponent afterwards).
        /// <paramref name="collectTargets"/> fills the cleared list with the occlusion target points (already lifted to head height).
        /// </summary>
        public void Init(Transform mapRoot, Action<List<Vector3>> collectTargets)
        {
            _collectTargets = collectTargets;
            _all.Clear();
            if (mapRoot != null) _all.AddRange(mapRoot.GetComponentsInChildren<FadeOnOcclude>(true));
            _ready = collectTargets != null;
        }

        private void Update()
        {
            if (!_ready) return;
            _accumulator += Time.unscaledDeltaTime;
            if (_accumulator < TickIntervalSeconds) return;
            _accumulator %= TickIntervalSeconds; // at most one tick per frame, no catch-up burst

            float now = Time.unscaledTime;
            Occlude(now);
            Restore(now);
        }

        private void Occlude(float now)
        {
            Camera camera = Camera.main;
            if (camera == null) return; // no camera this tick: occluded things restore after the delay
            _targets.Clear();
            _collectTargets(_targets);
            if (_targets.Count == 0) return;

            Vector3 origin = camera.transform.position;
            for (int t = 0; t < _targets.Count; t++)
            {
                Vector3 to = _targets[t] - origin;
                float distance = to.magnitude;
                if (distance < 1e-4f) continue;

                var ray = new Ray(origin, to / distance);
                for (int i = 0; i < _all.Count; i++)
                {
                    FadeOnOcclude fade = _all[i];
                    if (fade != null && fade.IntersectsRay(ray, distance)) fade.MarkOccluded(now);
                }
            }
        }

        private void Restore(float now)
        {
            for (int i = 0; i < _all.Count; i++)
            {
                FadeOnOcclude fade = _all[i];
                if (fade != null && fade.IsFaded && now - fade.LastOccludedTime > RestoreDelaySeconds) fade.SetFaded(false);
            }
        }
    }
}
