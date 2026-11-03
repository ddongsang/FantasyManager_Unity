using System.Collections.Generic;
using FantasyManager.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FantasyManager.Match
{
    /// <summary>
    /// Pool + shared runtime material of the code-built placeholder VFX (skills spec §13.4). Created at
    /// runtime by MatchLauncher (no scene placement). ONE cached material for every system: the project's
    /// URP "Particles/Unlit" shader with an additive, soft round sprite generated in code.
    ///
    /// Player-build note: Shader.Find only works for shaders that are in the build. If the shader is not
    /// found the pool Warns once and every Play returns null (VFX are skipped, the match is unaffected).
    /// Fix = assign an optional material (MatchLauncher field) that uses the shader, or add it to
    /// "Always Included Shaders" (ProjectSettings — user action).
    /// </summary>
    public sealed class PlaceholderVfxPool : MonoBehaviour
    {
        // URP's names first; the last is a built-in fallback that is always present.
        private static readonly string[] ShaderNames =
        {
            "Universal Render Pipeline/Particles/Unlit",
            "Universal Render Pipeline/Unlit",
            "Sprites/Default",
        };

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private readonly Stack<PlaceholderVfx>[] _free =
        {
            new Stack<PlaceholderVfx>(), new Stack<PlaceholderVfx>(), new Stack<PlaceholderVfx>(),
        };
        private readonly List<PlaceholderVfx> _active = new();

        private MatchController _clock;
        private Material _material;      // shared by every system
        private bool _ownsMaterial;
        private Texture2D _softDot;
        private bool _materialResolved;
        private bool _warnedNoShader;

        internal int ActiveCount => _active.Count;
        internal bool HasMaterial => ResolveMaterial() != null;

        /// <param name="optionalMaterial">A project material that references the particle shader (keeps it in a Player build). May be null.</param>
        public void Init(MatchController clock, Material optionalMaterial = null)
        {
            _clock = clock;
            if (optionalMaterial != null)
            {
                _material = optionalMaterial;
                _ownsMaterial = false;
                _materialResolved = true;
            }
        }

        /// <summary>One-shot Burst / Ring at a world position. null = no material (VFX skipped).</summary>
        public PlaceholderVfx PlayAt(PlaceholderVfxKind kind, Vector3 worldPosition, Color color, float scale = 1f)
        {
            if (kind == PlaceholderVfxKind.Loop) return null; // loops are attached with AttachLoop
            PlaceholderVfx vfx = Acquire(kind);
            if (vfx == null) return null;

            vfx.transform.SetParent(transform, false);
            vfx.transform.position = worldPosition;
            vfx.Play(color, scale, PlaybackSpeed());
            return vfx;
        }

        /// <summary>A looping aura parented to <paramref name="parent"/>. Release with <see cref="Return"/>.</summary>
        public PlaceholderVfx AttachLoop(Transform parent, Vector3 localOffset, Color color)
        {
            if (parent == null) return null;
            PlaceholderVfx vfx = Acquire(PlaceholderVfxKind.Loop);
            if (vfx == null) return null;

            vfx.transform.SetParent(parent, false);
            vfx.transform.localPosition = localOffset;
            vfx.Play(color, 1f, PlaybackSpeed());
            return vfx;
        }

        /// <summary>Back to the pool (idempotent; a destroyed instance is ignored).</summary>
        public void Return(PlaceholderVfx vfx)
        {
            PruneDestroyed(); // instances destroyed with their hero / the scene never come back — drop them
            if (vfx == null) return;
            if (!_active.Remove(vfx)) return; // already returned
            vfx.StopAndHide();
            // A loop was parented to a hero — re-home it, or a dying hero's destruction would take it along.
            vfx.transform.SetParent(transform, false);
            _free[(int)vfx.Kind].Push(vfx);
        }

        /// <summary>
        /// Return without re-parenting — for hero OnDisable / teardown, where SetParent is illegal ("while
        /// activating or deactivating"). The instance stays under its old parent, hidden, and AttachLoop
        /// re-parents it on reuse; if the old parent is destroyed the instance dies with it and is skipped.
        /// </summary>
        internal void ReturnInPlace(PlaceholderVfx vfx)
        {
            PruneDestroyed();
            if (vfx == null) return;
            if (!_active.Remove(vfx)) return;
            vfx.StopAndHide();
            _free[(int)vfx.Kind].Push(vfx);
        }

        private void PruneDestroyed()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                if (_active[i] == null) _active.RemoveAt(i);
            }
        }

        /// <summary>Returns everything (scene teardown helper / EditMode tests).</summary>
        public void ReleaseAll()
        {
            for (int i = _active.Count - 1; i >= 0; i--) Return(_active[i]);
        }

        private PlaceholderVfx Acquire(PlaceholderVfxKind kind)
        {
            Material mat = ResolveMaterial();
            if (mat == null) return null;

            Stack<PlaceholderVfx> free = _free[(int)kind];
            PlaceholderVfx vfx = null;
            while (free.Count > 0 && vfx == null) vfx = free.Pop(); // skip instances destroyed with the scene
            if (vfx == null) vfx = PlaceholderVfx.Create(kind, this, transform, mat);
            _active.Add(vfx);
            return vfx;
        }

        private float PlaybackSpeed() => _clock != null ? _clock.VisualTimeScale : 1f;

        private Material ResolveMaterial()
        {
            if (_materialResolved) return _material;
            _materialResolved = true;

            Shader shader = null;
            for (int i = 0; i < ShaderNames.Length && shader == null; i++) shader = Shader.Find(ShaderNames[i]);
            if (shader == null)
            {
                if (!_warnedNoShader)
                {
                    _warnedNoShader = true;
                    Log.Warn("PlaceholderVfxPool: no particle shader found (Shader.Find returned null — in a Player build " +
                        "the shader must be referenced by a material or listed in Always Included Shaders). Placeholder VFX are off.");
                }
                return null;
            }

            _softDot = BuildSoftDot();
            _material = new Material(shader) { name = "PlaceholderVfx (runtime)" };
            _ownsMaterial = true;

            // Transparent + additive so the alpha-faded soft dots glow instead of drawing opaque squares.
            // Property names are URP's; a fallback shader simply ignores the ones it lacks.
            _material.SetFloat("_Surface", 1f);
            _material.SetFloat("_Blend", 2f);
            _material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _material.SetFloat("_DstBlend", (float)BlendMode.One);
            _material.SetFloat("_ZWrite", 0f);
            _material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _material.SetOverrideTag("RenderType", "Transparent");
            _material.renderQueue = (int)RenderQueue.Transparent;
            if (_material.HasProperty(BaseMapId)) _material.SetTexture(BaseMapId, _softDot);
            if (_material.HasProperty(MainTexId)) _material.SetTexture(MainTexId, _softDot);
            if (_material.HasProperty(BaseColorId)) _material.SetColor(BaseColorId, Color.white);
            return _material;
        }

        // 32x32 radial falloff, white with alpha — avoids shipping a texture asset for a placeholder.
        private static Texture2D BuildSoftDot()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "PlaceholderVfx SoftDot", wrapMode = TextureWrapMode.Clamp };
            float half = (size - 1) * 0.5f;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                    float a = Mathf.Clamp01(1f - d);
                    byte b = (byte)Mathf.RoundToInt(a * a * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, b);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private void OnDestroy()
        {
            if (_ownsMaterial && _material != null) DestroyObject(_material);
            if (_softDot != null) DestroyObject(_softDot);
        }

        private static void DestroyObject(Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
