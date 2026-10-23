using FantasyManager.Core;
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
        private const float AllyRingHeight = 0.01f;  // team ring disc center; SelectionRing (0.02) stays on top
        private const float EnemyRingHeight = 0.016f;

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

        // hero-visuals §7.1/§8: the 3D model is instantiated under the anchor (null = this transform);
        // the capsule (_body) stays the fallback. Team ring colors = MatchLauncher Team0Color / Team1Color
        // (kept here, not on FormationStage, so the ring look lives with the prefab slot it colors).
        [SerializeField] private Transform _modelAnchor;
        [SerializeField] private GameObject _teamRing;
        [SerializeField] private Color _allyRingColor = new Color(0.25f, 0.55f, 1f);
        [SerializeField] private Color _enemyRingColor = new Color(1f, 0.3f, 0.3f);

        private MaterialPropertyBlock _block;
        private MaterialPropertyBlock _ringBlock;
        private MaterialPropertyBlock _teamRingBlock;
        private Renderer _ringRenderer;
        private bool _ringLookedUp;
        private HeroModel _model;
        private Color _classColor = Color.grey;
        private bool _dimmed;
        private bool _selected;
        private bool _dropInvalid;

        public string HeroId { get; private set; }

        private void Awake()
        {
            EnsureModel();
        }

        /// <summary>
        /// Catalog route (hero-visuals §8). <paramref name="classColor"/> only tints the fallback capsule — the
        /// model keeps its own texture (white tint). Pawns are always freshly instantiated by FormationStage
        /// (CommitPreview re-uses the same pawn for the same hero without re-Init), but a repeated Init is
        /// still safe: HeroModel.Request supersedes the previous request.
        /// </summary>
        public void Init(string heroId, int characterId, Color classColor, IAssetService assets, bool enemy)
        {
            InitCommon(heroId, classColor, enemy);
            _model.Request(assets, characterId, _modelAnchor != null ? _modelAnchor : transform, FallbackCapsule());
        }

        /// <summary>Key route (internal: EditMode tests, fake IAssetService + plain keys).</summary>
        internal void InitWithKeys(string heroId, HeroVisualKeys keys, Color classColor, IAssetService assets, bool enemy,
            int characterId = 0)
        {
            InitCommon(heroId, classColor, enemy);
            _model.RequestKeys(assets, keys, _modelAnchor != null ? _modelAnchor : transform, FallbackCapsule(), characterId);
        }

        private void InitCommon(string heroId, Color classColor, bool enemy)
        {
            EnsureModel(); // Instantiate runs Awake first, but stay safe for an inactive prefab / AddComponent use
            HeroId = heroId;
            _classColor = classColor;
            _dimmed = false;
            _dropInvalid = false;
            name = "Pawn_" + heroId;
            _model.SetMoving(false); // Idle only on the formation stage (§8)
            ApplyTeamRing(enemy);
            SetSelected(false);
            ApplyRing();
            ApplyColor();
        }

        private void EnsureModel()
        {
            if (_model == null && !TryGetComponent(out _model)) _model = gameObject.AddComponent<HeroModel>();
        }

        private GameObject FallbackCapsule() => _body != null ? _body.gameObject : null;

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
            // Model tint (§8): white by default, grey multiply when dimmed, darkened + desaturated when drop-invalid.
            // Always routed through HeroModel — it remembers the last tint and applies it when the model arrives late.
            if (_model != null) _model.SetTint(ModelTint());

            // Capsule fallback: unchanged behaviour (class color, dim, drop-invalid with alpha).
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

        private Color ModelTint()
        {
            Color c = _dimmed ? Color.Lerp(Color.white, Color.grey, _dimBlend) : Color.white;
            if (_dropInvalid)
            {
                Color grey = new Color(c.grayscale, c.grayscale, c.grayscale, 1f);
                c = Color.Lerp(c, grey, _invalidDesaturate) * _invalidDarken;
                c.a = 1f; // model materials are Opaque — alpha would be ignored anyway
            }
            return c;
        }

        // Team ring (hero-visuals §8): ally blue / enemy red; hidden-safe when the prefab has no slot yet.
        private void ApplyTeamRing(bool enemy)
        {
            if (_teamRing == null) return;
            _teamRing.SetActive(true);
            // Ally / enemy discs at different heights: overlapping rings of the two teams z-fought (red/blue
            // flicker, V2 smoke). Same-team overlap is same color — invisible. Both stay under the selection ring.
            Vector3 p = _teamRing.transform.localPosition;
            _teamRing.transform.localPosition = new Vector3(p.x, enemy ? EnemyRingHeight : AllyRingHeight, p.z);
            Renderer r = _teamRing.GetComponentInChildren<Renderer>(true); // once per Init — not a hot path
            if (r == null) return;

            _teamRingBlock ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(_teamRingBlock);
            _teamRingBlock.SetColor(BaseColorId, enemy ? _enemyRingColor : _allyRingColor);
            r.SetPropertyBlock(_teamRingBlock);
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
