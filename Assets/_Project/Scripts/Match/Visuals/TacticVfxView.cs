using FantasyManager.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FantasyManager.Match
{
    /// <summary>
    /// What TacticVfxView should show this frame (team-tactics §9 / §9.1) — a plain value computed from read-only sim state.
    /// </summary>
    internal readonly struct TacticVfxFrame
    {
        public readonly bool FocusMark;     // FocusFire "▼" above the HP bar
        public readonly Color FocusColor;   // the attacking leader's team colour
        public readonly bool Retreat;       // Preserve ◀◀ icon (team 1 mirrored)
        public readonly int RingLevel;      // LastStand ring level 0..4
        public readonly bool Burst;         // LastStand ring flash, this frame only
        public readonly bool Crown;         // leader crown left of the HP bar

        public TacticVfxFrame(bool focusMark, Color focusColor, bool retreat, int ringLevel, bool burst, bool crown)
        {
            FocusMark = focusMark;
            FocusColor = focusColor;
            Retreat = retreat;
            RingLevel = ringLevel;
            Burst = burst;
            Crown = crown;
        }
    }

    /// <summary>
    /// Per-hero team-tactic markers (team-tactics §9.1): FocusFire "▼", Preserve ◀◀ icon and the leader crown —
    /// children added AT RUNTIME to the hero's world-space HP bar canvas (no prefab edit) — plus the LastStand look on
    /// the existing team ring (recolour / pulse via MaterialPropertyBlock, burst = a short bright scale-up).
    /// Added to the HeroView GameObject at runtime like StatusVfxView, driven by HeroView.LateUpdate from read-only sim
    /// state (<see cref="Reconcile"/>); never an observer event, never writes sim state, no per-frame allocation.
    /// </summary>
    public sealed class TacticVfxView : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        // HP bar canvas units (HpBar.prefab: 100 x 12, scale 0.015 since 2026-11-18). TODO tune at the Play Mode smoke.
        private const float BarHalfHeight = 6f;
        private const float ArrowBaseY = BarHalfHeight + 24f;
        private const float BadgeY = BarHalfHeight + 18f;
        private const float RetreatIconSize = 28f;
        private const float CrownX = -(50f + 14f);
        private const float ArrowFontSize = 44f;

        private TextMeshProUGUI _arrow;
        private RectTransform _arrowRect;
        private GameObject _badge;
        private GameObject _crown;
        private Image _crownImage;
        private Renderer _ringRenderer;
        private Transform _ringTransform;
        private Vector3 _ringBaseScale = Vector3.one;
        private MaterialPropertyBlock _ringBlock;
        private Color _teamColor = Color.white;
        private Color _arrowColor;
        private bool _ringTinted;
        private float _burstRemaining;
        private bool _focusOn;
        private bool _retreatOn;
        private bool _crownOn;
        private int _ringLevel;
        private static bool _warnedNoCrown;   // once per session, not once per hero
        private static bool _warnedNoRetreat;

        internal bool HasFocusMark => _focusOn;
        internal bool HasRetreatBadge => _retreatOn;
        internal bool HasCrown => _crownOn;
        internal int RingLevel => _ringLevel;
        internal bool IsRingTinted => _ringTinted;
        internal float BurstRemaining => _burstRemaining;

        /// <summary>
        /// Builds the HP bar children (null hpBar = no markers, e.g. tests) and remembers the team ring. font = the
        /// Hangul-capable TMP font; a null crown / retreat sprite = that icon hidden (one Warn, team-tactics §9.1).
        /// </summary>
        public void Init(HpBarView hpBar, TMP_FontAsset font, Sprite crownSprite, Sprite retreatSprite, int teamId,
            GameObject teamRing)
        {
            if (teamRing != null)
            {
                ClearAll(); // a re-Bind must not capture a pulsed scale as the new base (review L1)
                _ringRenderer = teamRing.GetComponentInChildren<Renderer>();
                _ringTransform = teamRing.transform;
                _ringBaseScale = _ringTransform.localScale;
            }
            if (crownSprite == null && !_warnedNoCrown)
            {
                _warnedNoCrown = true;
                Log.Warn("TacticVfxView: no leader crown sprite (MatchLauncher._leaderCrownSprite unassigned) — " +
                    "the in-battle crown is hidden (team-tactics §9.1).");
            }
            if (retreatSprite == null && !_warnedNoRetreat)
            {
                _warnedNoRetreat = true;
                Log.Warn("TacticVfxView: no retreat icon sprite (MatchLauncher._retreatSprite unassigned) — " +
                    "the Preserve ◀◀ icon is hidden (team-tactics §9.1).");
            }
            if (hpBar == null || _arrow != null) return; // no bar, or already built (re-Bind)

            if (font == null)
            {
                Log.Warn("TacticVfxView: no Hangul font (FloatingTextPool font unassigned) — the \"▼\" marker may not render.");
            }
            var parent = hpBar.transform as RectTransform;
            if (parent == null) return;

            _arrow = NewText("TacticMarker_Focus", parent, "▼", ArrowFontSize, Color.white, font,
                new Vector2(60f, 50f), new Vector2(0f, ArrowBaseY));
            _arrowRect = _arrow.rectTransform;

            // §9.1: ◀◀ image, no background box; team 1 mirrored (▶▶) — each points toward its own starting side.
            if (retreatSprite != null)
            {
                _badge = NewBox("TacticMarker_Retreat", parent, Color.white, new Vector2(RetreatIconSize, RetreatIconSize),
                    new Vector2(0f, BadgeY));
                Image icon = _badge.GetComponent<Image>();
                icon.sprite = retreatSprite;
                icon.preserveAspect = true;
                if (teamId == 1) _badge.transform.localScale = new Vector3(-1f, 1f, 1f);
            }

            if (crownSprite != null)
            {
                _crown = NewBox("TacticMarker_Crown", parent, Color.white, new Vector2(18f, 18f), new Vector2(CrownX, 0f));
                Image img = _crown.GetComponent<Image>();
                img.sprite = crownSprite;
                img.preserveAspect = true;
                _crownImage = img;
            }
        }

        /// <summary>HeroView.SetBodyColor forwards the team colour — what the ring returns to when the look ends.</summary>
        public void SetTeamColor(Color color) => _teamColor = color;

        /// <summary>One frame: <paramref name="time"/> / <paramref name="deltaTime"/> are REAL seconds (visual-only motion).</summary>
        internal void Reconcile(in TacticVfxFrame f, float time, float deltaTime)
        {
            // ▼ (follows the target; colour = the leader's team; bobs)
            if (_arrow != null)
            {
                if (f.FocusMark)
                {
                    SetActive(_arrow.gameObject, true);
                    if (_arrowColor != f.FocusColor)
                    {
                        _arrowColor = f.FocusColor;
                        _arrow.color = f.FocusColor;
                    }
                    _arrowRect.anchoredPosition = new Vector2(0f, ArrowBaseY + TacticVfxRules.BobOffset(time));
                }
                else
                {
                    SetActive(_arrow.gameObject, false);
                }
            }
            _focusOn = f.FocusMark;

            if (_badge != null) SetActive(_badge, f.Retreat);
            _retreatOn = f.Retreat;
            if (_crown != null) SetActive(_crown, f.Crown);
            _crownOn = f.Crown && _crown != null;

            // LastStand ring
            _ringLevel = f.RingLevel;
            if (f.Burst) _burstRemaining = TacticVfxRules.BurstSeconds;
            else if (_burstRemaining > 0f) _burstRemaining = Mathf.Max(0f, _burstRemaining - deltaTime);
            ApplyRing(time);
        }

        private void ApplyRing(float time)
        {
            if (_ringRenderer == null) return;
            bool want = _ringLevel > 0 || _burstRemaining > 0f;
            if (want)
            {
                float burst01 = _burstRemaining / TacticVfxRules.BurstSeconds;
                Color c = TacticVfxRules.RingLook(_ringLevel, time, burst01, _teamColor, out float scale);
                WriteRing(c, scale);
                _ringTinted = true;
            }
            else if (_ringTinted)
            {
                _ringTinted = false;
                WriteRing(_teamColor, 1f); // back to the team colour and size
            }
        }

        private void WriteRing(Color color, float scale)
        {
            _ringBlock ??= new MaterialPropertyBlock();
            _ringRenderer.GetPropertyBlock(_ringBlock);
            _ringBlock.SetColor(BaseColorId, color);
            _ringRenderer.SetPropertyBlock(_ringBlock);
            if (_ringTransform != null) _ringTransform.localScale = _ringBaseScale * scale;
        }

        /// <summary>Death / teardown: every marker off, the ring back to normal. Idempotent.</summary>
        public void ClearAll()
        {
            _focusOn = false;
            _retreatOn = false;
            _crownOn = false;
            _ringLevel = 0;
            _burstRemaining = 0f;
            if (_arrow != null) SetActive(_arrow.gameObject, false);
            if (_badge != null) SetActive(_badge, false);
            if (_crown != null) SetActive(_crown, false);
            if (_ringTinted && _ringRenderer != null)
            {
                _ringTinted = false;
                WriteRing(_teamColor, 1f);
            }
        }

        private static void SetActive(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on) go.SetActive(on);
        }

        // ── Runtime UI construction (once per hero, at Bind) ──

        private static TextMeshProUGUI NewText(string name, RectTransform parent, string text, float fontSize, Color color,
            TMP_FontAsset font, Vector2 size, Vector2 anchoredPos)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;
            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text;
            t.fontSize = fontSize;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            go.SetActive(false);
            return t;
        }

        private static GameObject NewBox(string name, RectTransform parent, Color color, Vector2 size, Vector2 anchoredPos)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;
            Image img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            go.SetActive(false);
            return go;
        }

        // The ring must not stay tinted on a deactivated hero (pooled / re-bound views).
        private void OnDisable()
        {
            if (_ringTinted && _ringRenderer != null)
            {
                _ringTinted = false;
                WriteRing(_teamColor, 1f);
            }
        }
    }
}
