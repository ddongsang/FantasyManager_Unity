using FantasyManager.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FantasyManager.Match
{
    /// <summary>
    /// Per-map lighting values (map-terrain §6.3, ✅design Q4) — on a map prefab root (or the Lobby backdrop root).
    /// Values only, no baking: <see cref="Apply"/> overwrites the given main light and <c>RenderSettings</c>
    /// (ambient flat / trilight, fog) and the main camera's background colour.
    /// - Match: MatchLauncher calls <see cref="Apply"/> after instantiating the map (the load order is its job), so
    ///   <c>_applyOnStart</c> stays OFF on map prefabs.
    /// - Lobby (§9.3): <c>_applyOnStart</c> ON + <c>_mainLight</c> = the Lobby scene's directional light → applied in
    ///   this component's own Start.
    /// A map without this component (grey-box maps) keeps the scene lighting — no warning.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapLighting : MonoBehaviour
    {
        [Header("Lobby use (§9.3) — keep OFF on map prefabs")]
        [Tooltip("Apply in Start with the main light below (Lobby backdrop). Map prefabs: off — MatchLauncher applies them.")]
        [SerializeField] private bool _applyOnStart;
        [Tooltip("Directional light to drive when _applyOnStart is on (drag the scene's main light).")]
        [SerializeField] private Light _mainLight;

        [Header("Main light")]
        [SerializeField] private Color _lightColor = Color.white;
        [SerializeField] private float _lightIntensity = 1f;
        [Tooltip("Main light rotation (Euler degrees, world).")]
        [SerializeField] private Vector3 _lightEuler = new Vector3(50f, -30f, 0f);

        [Header("Ambient")]
        [Tooltip("Flat = one colour (Sky Color). Trilight = Sky / Equator / Ground.")]
        [SerializeField] private bool _trilightAmbient;
        [SerializeField] private Color _ambientSky = new Color(0.5f, 0.5f, 0.55f);
        [SerializeField] private Color _ambientEquator = new Color(0.4f, 0.4f, 0.4f);
        [SerializeField] private Color _ambientGround = new Color(0.25f, 0.25f, 0.25f);

        [Header("Fog (linear)")]
        [SerializeField] private bool _fog;
        [SerializeField] private Color _fogColor = new Color(0.7f, 0.75f, 0.8f);
        [SerializeField] private float _fogStart = 20f;
        [SerializeField] private float _fogEnd = 60f;

        [Header("Camera background")]
        [Tooltip("Set Camera.main to a solid background colour (off = the camera keeps its own clear settings).")]
        [SerializeField] private bool _setCameraBackground = true;
        [SerializeField] private Color _cameraBackground = new Color(0.45f, 0.6f, 0.75f);

        private void Start()
        {
            if (_applyOnStart) Apply(_mainLight);
        }

        /// <summary>
        /// §6.3 — writes the values. <paramref name="mainLight"/> null → the main light part is skipped with a Warn
        /// (the rest still applies). No main camera → the background part is skipped silently.
        /// </summary>
        public void Apply(Light mainLight)
        {
            if (mainLight != null)
            {
                mainLight.color = _lightColor;
                mainLight.intensity = _lightIntensity;
                mainLight.transform.rotation = Quaternion.Euler(_lightEuler);
            }
            else
            {
                Log.Warn($"MapLighting '{name}': no main light assigned — main light values skipped.");
            }

            if (_trilightAmbient)
            {
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = _ambientSky;
                RenderSettings.ambientEquatorColor = _ambientEquator;
                RenderSettings.ambientGroundColor = _ambientGround;
            }
            else
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = _ambientSky;
            }

            RenderSettings.fog = _fog;
            if (_fog)
            {
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogColor = _fogColor;
                RenderSettings.fogStartDistance = _fogStart;
                RenderSettings.fogEndDistance = _fogEnd;
            }

            if (_setCameraBackground)
            {
                Camera cam = Camera.main; // Apply runs once per scene (not a hot path)
                if (cam != null)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = _cameraBackground;
                }
            }
        }
    }
}
