using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// One in-flight projectile visual (hero-visuals §9). Purely cosmetic: flies from the muzzle to the target by
    /// progress (see <see cref="ProjectileMotion"/>), then returns itself to its <see cref="ProjectilePool"/>.
    /// Added to the projectile prefab at runtime when the prefab has none.
    /// </summary>
    public class ProjectileView : MonoBehaviour
    {
        // Real-time cap: a stuck projectile (e.g. clock paused mid-flight) must not linger forever.
        private const float MaxScreenSeconds = 5f;

        private ProjectilePool _owner;
        private MatchController _clock;
        private Transform _target;
        private Vector3 _from;
        private Vector3 _targetPos;
        private Vector3 _targetOffset;
        private float _flightSeconds;
        private float _progress;
        private float _screenTime;
        private bool _flying;

        internal ProjectileKind Kind { get; set; }
        internal bool IsActive { get; set; }
        internal float Progress => _progress;

        internal void Begin(ProjectilePool owner, MatchController clock, Vector3 from, Transform target,
            Vector3 targetOffset, float flightSeconds)
        {
            _owner = owner;
            _clock = clock;
            _from = from;
            _target = target;
            _targetOffset = targetOffset;
            _targetPos = target != null ? target.position + targetOffset : from;
            _flightSeconds = flightSeconds;
            _progress = 0f;
            _screenTime = 0f;
            _flying = true;

            transform.position = from;
            Vector3 dir = _targetPos - from;
            if (dir.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        }

        private void Update()
        {
            if (!_flying) return;

            float dt = Time.deltaTime;
            _screenTime += dt;
            float timeScale = _clock != null ? _clock.VisualTimeScale : 1f;
            _progress = ProjectileMotion.Advance(_progress, dt, timeScale, _flightSeconds);

            if (_target != null) _targetPos = _target.position + _targetOffset; // Unity null: target may be destroyed
            Vector3 prev = transform.position;
            Vector3 next = Vector3.Lerp(_from, _targetPos, _progress);
            transform.position = next;

            Vector3 step = next - prev;
            if (step.sqrMagnitude > 1e-8f) transform.rotation = Quaternion.LookRotation(step, Vector3.up);

            if (_progress >= 1f || _screenTime > MaxScreenSeconds) Finish();
        }

        private void Finish()
        {
            _flying = false;
            if (_owner != null) _owner.Return(this);
            else gameObject.SetActive(false);
        }

        internal void StopFlying() => _flying = false;
    }
}
