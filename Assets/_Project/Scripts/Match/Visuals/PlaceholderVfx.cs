using UnityEngine;

namespace FantasyManager.Match
{
    public enum PlaceholderVfxKind
    {
        Burst = 0, // one-shot puff: cast / impact (0.4 s)
        Ring = 1,  // one-shot expanding ring on the ground: area radius marker
        Loop = 2,  // looping aura attached to a hero: persistent status
    }

    /// <summary>
    /// One code-built placeholder VFX instance (skills spec §13.4): a single ParticleSystem configured once
    /// for its <see cref="PlaceholderVfxKind"/> and re-played from the pool with a new position / color / scale.
    /// Created and recycled only by <see cref="PlaceholderVfxPool"/>. One-shots return themselves when the
    /// particles are gone; a Loop stays until the pool is told to stop it. Cosmetic, never reads the sim.
    /// </summary>
    public sealed class PlaceholderVfx : MonoBehaviour
    {
        public const float BurstSeconds = 0.4f;
        private const float RingSeconds = 0.5f;

        private ParticleSystem _ps;
        private PlaceholderVfxPool _owner;
        private bool _playing;

        public PlaceholderVfxKind Kind { get; private set; }
        public bool IsPlaying => _playing;
        internal ParticleSystem System => _ps;

        internal static PlaceholderVfx Create(PlaceholderVfxKind kind, PlaceholderVfxPool owner, Transform parent,
            Material material)
        {
            var go = new GameObject("PlaceholderVfx_" + kind);
            go.transform.SetParent(parent, false);
            var vfx = go.AddComponent<PlaceholderVfx>();
            vfx.Kind = kind;
            vfx._owner = owner;
            vfx.Configure(material);
            go.SetActive(false);
            return vfx;
        }

        private void Configure(Material material)
        {
            _ps = gameObject.AddComponent<ParticleSystem>();
            _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // a fresh system auto-plays; duration can only change while stopped

            ParticleSystem.MainModule main = _ps.main;
            main.playOnAwake = false;
            main.maxParticles = 64;
            main.startRotation = 0f;
            main.stopAction = ParticleSystemStopAction.None;

            ParticleSystem.EmissionModule emission = _ps.emission;
            emission.enabled = true;
            ParticleSystem.ShapeModule shape = _ps.shape;
            shape.enabled = true;

            switch (Kind)
            {
                case PlaceholderVfxKind.Ring:
                    main.loop = false;
                    main.duration = RingSeconds;
                    main.startLifetime = RingSeconds;
                    main.startSpeed = 0f;
                    main.startSize = 0.2f;
                    main.scalingMode = ParticleSystemScalingMode.Shape; // radius follows the transform scale, particle size does not
                    emission.rateOverTime = 0f;
                    emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 48) });
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = 1f;           // scaled to the world radius per Play
                    shape.radiusThickness = 0f;  // emit on the edge only
                    shape.arc = 360f;
                    shape.rotation = new Vector3(90f, 0f, 0f); // circle lies on the ground (XZ)
                    break;

                case PlaceholderVfxKind.Loop:
                    main.loop = true;
                    main.duration = 1f;
                    main.startLifetime = 0.9f;
                    main.startSpeed = 0.15f;
                    main.startSize = 0.18f;
                    main.gravityModifier = -0.25f; // drifts upward
                    main.simulationSpace = ParticleSystemSimulationSpace.Local; // follows the hero
                    emission.rateOverTime = 14f;
                    shape.shapeType = ParticleSystemShapeType.Circle; // ring around the body, rising
                    shape.radius = 0.55f;
                    shape.radiusThickness = 0f;
                    shape.rotation = new Vector3(90f, 0f, 0f);
                    break;

                default: // Burst
                    main.loop = false;
                    main.duration = BurstSeconds;
                    main.startLifetime = BurstSeconds;
                    main.startSpeed = 2.5f;
                    main.startSize = 0.3f;
                    main.scalingMode = ParticleSystemScalingMode.Local;
                    emission.rateOverTime = 0f;
                    emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.15f;
                    break;
            }

            // Fade out over life (alpha 1 -> 0) and shrink a little.
            ParticleSystem.ColorOverLifetimeModule col = _ps.colorOverLifetime;
            col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = gradient;

            ParticleSystem.SizeOverLifetimeModule size = _ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.4f));

            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>Starts a (re)play. Burst / Ring: world <paramref name="position"/>. Loop: the caller parents first.</summary>
        internal void Play(Color color, float scale, float playbackSpeed)
        {
            ParticleSystem.MainModule main = _ps.main;
            main.startColor = color;
            main.simulationSpeed = Mathf.Max(0.01f, playbackSpeed);
            transform.localScale = Vector3.one * Mathf.Max(0.01f, scale);

            gameObject.SetActive(true);
            _ps.Clear(true);
            _ps.Play(true);
            _playing = true;
        }

        internal void StopAndHide()
        {
            _playing = false;
            if (_ps != null) _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            gameObject.SetActive(false);
        }

        private void Update()
        {
            // One-shots hand themselves back once every particle is gone (no per-frame allocation).
            if (!_playing || Kind == PlaceholderVfxKind.Loop) return;
            if (!_ps.IsAlive(true) && _owner != null) _owner.Return(this);
        }
    }
}
