using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Lightweight formation preview token (meta-ui spec §7.2): capsule in the
    /// class color + selection ring. No combat logic (unrelated to
    /// HeroCombatant). Authored as a prefab; FormationStage instantiates it.
    /// Colors go through MaterialPropertyBlocks — no material instancing.
    /// </summary>
    public sealed class FormationPawn : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP Lit/Unlit

        [SerializeField] private Renderer _body;
        [SerializeField] private GameObject _selectionRing;
        [SerializeField, Range(0f, 1f)] private float _dimBlend = 0.6f; // 0 = class color, 1 = full grey

        // Drop-invalid look (meta-ui §8.3 "구역 밖 표시"): alpha only shows on a TRANSPARENT body
        // material (the default URP Lit Opaque ignores it), so the color is ALSO desaturated +
        // darkened — readable on either surface type.
        [SerializeField, Range(0f, 1f)] private float _invalidAlpha = 0.4f;
        [SerializeField, Range(0f, 1f)] private float _invalidDesaturate = 0.5f;
        [SerializeField, Range(0f, 1f)] private float _invalidDarken = 0.6f;     // multiplier on RGB
        [SerializeField] private Color _invalidRingColor = new Color(0.9f, 0.15f, 0.15f, 1f);

        private MaterialPropertyBlock _block;
        private MaterialPropertyBlock _ringBlock;
        private Renderer _ringRenderer;
        private bool _ringLookedUp;
        private Color _classColor = Color.grey;
        private bool _dimmed;
        private bool _selected;
        private bool _dropInvalid;

        public string HeroId { get; private set; }

        public void Init(string heroId, Color classColor)
        {
            HeroId = heroId;
            _classColor = classColor;
            _dimmed = false;
            _dropInvalid = false;
            name = "Pawn_" + heroId;
            SetSelected(false);
            ApplyRing();
            ApplyColor();
        }

        public void SetSelected(bool selected)
        {
            _selected = selected;
            ApplyRingVisibility();
        }

        /// <summary>Greyed-out look (e.g. TacticEdit dead hero / enemy preview, S5/S6).</summary>
        public void SetDimmed(bool dimmed)
        {
            if (_dimmed == dimmed) return;
            _dimmed = dimmed;
            ApplyColor();
        }

        /// <summary>
        /// While dragging outside the zone: semi-transparent/darkened body + red ring
        /// ("dropping here removes"). false = normal look; the ring follows the selection.
        /// Cheap when unchanged (called per drag move).
        /// </summary>
        public void SetDropInvalid(bool invalid)
        {
            if (_dropInvalid == invalid) return;
            _dropInvalid = invalid;
            ApplyColor();
            ApplyRing();
        }

        private void ApplyColor()
        {
            if (_body == null) return;

            Color c = _dimmed ? Color.Lerp(_classColor, Color.grey, _dimBlend) : _classColor;
            if (_dropInvalid)
            {
                Color grey = new Color(c.grayscale, c.grayscale, c.grayscale, 1f);
                c = Color.Lerp(c, grey, _invalidDesaturate) * _invalidDarken;
                c.a = _invalidAlpha;
            }

            _block ??= new MaterialPropertyBlock();
            _body.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, c);
            _body.SetPropertyBlock(_block);
        }

        private void ApplyRing()
        {
            ApplyRingVisibility();

            Renderer ring = RingRenderer();
            if (ring == null) return;

            _ringBlock ??= new MaterialPropertyBlock();
            if (_dropInvalid)
            {
                ring.GetPropertyBlock(_ringBlock);
                _ringBlock.SetColor(BaseColorId, _invalidRingColor); // ring = URP Unlit (_BaseColor)
            }
            else
            {
                _ringBlock.Clear(); // back to the material's own color
            }
            ring.SetPropertyBlock(_ringBlock);
        }

        private void ApplyRingVisibility()
        {
            if (_selectionRing != null) _selectionRing.SetActive(_selected || _dropInvalid);
        }

        // Lazy one-time lookup (never in a per-frame path) — no extra prefab slot needed.
        private Renderer RingRenderer()
        {
            if (!_ringLookedUp)
            {
                _ringLookedUp = true;
                _ringRenderer = _selectionRing != null ? _selectionRing.GetComponentInChildren<Renderer>(true) : null;
            }
            return _ringRenderer;
        }
    }
}
