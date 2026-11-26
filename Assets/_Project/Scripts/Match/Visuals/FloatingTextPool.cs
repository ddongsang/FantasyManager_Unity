using System.Collections.Generic;
using FantasyManager.Core;
using TMPro;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Pooled floating combat text (skills spec §13.2): skill name, heal, skill / DoT / basic damage numbers,
    /// MISS and "흡수". Code-built 3D TextMeshPro objects (no prefab), billboarded to the camera, rising and
    /// fading over <see cref="_lifetimeSeconds"/> of VISUAL time (the match speed, like the animators).
    /// Placed once in the Match scene (assign the Korean-capable font); MatchLauncher calls Init.
    /// Cosmetic only: reads no sim state. Pool lives with the scene (no statics).
    /// </summary>
    public class FloatingTextPool : MonoBehaviour
    {
        [Tooltip("Font for the popups — must contain Hangul (\"흡수\"). Assign NotoSansKR-Black TMP SDF.")]
        [SerializeField] private TMP_FontAsset _font;
        [SerializeField] private float _lifetimeSeconds = 0.8f;
        [SerializeField] private float _riseHeight = 1.2f; // world units, TODO tune
        [SerializeField] private float _staggerSpacing = 0.35f;
        [Tooltip("Hard cap of simultaneously visible popups; the oldest is recycled beyond it.")]
        [SerializeField] private int _maxActive = 48;

        private sealed class Item
        {
            public GameObject Go;
            public Transform Tf;
            public TextMeshPro Text;
            public Vector3 Origin;
            public Color BaseColor;
            public float Elapsed;
        }

        private readonly Stack<Item> _free = new();
        private readonly List<Item> _active = new();
        private MatchController _clock;
        private Camera _camera;
        private bool _warnedFont;
        private int _spawnCounter;

        /// <summary>The Hangul-capable TMP font (shared by the HP bar tactic markers, team-tactics §9.1). May be null.</summary>
        internal TMP_FontAsset Font => _font;

        internal int ActiveCount => _active.Count;
        internal int FreeCount => _free.Count;

        public void Init(MatchController clock) => _clock = clock;

        /// <summary>Shows <paramref name="text"/> at a world position (the caller picks the head height).</summary>
        public void Show(FloatingTextKind kind, string text, Vector3 worldPosition)
        {
            if (kind == FloatingTextKind.None || string.IsNullOrEmpty(text)) return;
            Spawn(FloatingTextRules.StyleOf(kind), text, worldPosition, 0f);
        }

        /// <summary>
        /// One damage number plus its orange bonus "+N" to the right (deck-leader §8.3.2). Both share one stagger slot so
        /// they stay side by side; the bonus is 0.75 x the main number's size. An empty bonus text = just the main number.
        /// </summary>
        public void ShowDamage(FloatingTextKind kind, string mainText, string bonusText, Vector3 worldPosition)
        {
            if (kind == FloatingTextKind.None || string.IsNullOrEmpty(mainText)) return;
            FloatingTextRules.Style main = FloatingTextRules.StyleOf(kind);
            if (string.IsNullOrEmpty(bonusText))
            {
                Spawn(main, mainText, worldPosition, 0f);
                return;
            }
            FloatingTextRules.Style bonus = FloatingTextRules.BonusStyle(kind);
            float stagger = FloatingTextRules.StaggerX(_spawnCounter++, _staggerSpacing);
            Spawn(main, mainText, worldPosition, stagger, advanceStagger: false);
            float dx = FloatingTextRules.BonusOffsetX(mainText, main.FontSize, bonusText, bonus.FontSize);
            Spawn(bonus, bonusText, worldPosition, stagger + dx, advanceStagger: false);
        }

        // extraX = a fixed x offset; advanceStagger = true takes the next stagger slot (a single popup).
        private void Spawn(FloatingTextRules.Style style, string text, Vector3 worldPosition, float extraX,
            bool advanceStagger = true)
        {
            if (_font == null && !_warnedFont)
            {
                _warnedFont = true;
                Log.Warn("FloatingTextPool: no font assigned — Hangul (\"흡수\") will not render. " +
                    "Assign NotoSansKR-Black TMP SDF on the pool.");
            }

            if (_active.Count >= Mathf.Max(1, _maxActive)) Recycle(0); // oldest first

            Item item = _free.Count > 0 ? _free.Pop() : Create();

            float x = advanceStagger ? extraX + FloatingTextRules.StaggerX(_spawnCounter++, _staggerSpacing) : extraX;
            item.Origin = worldPosition + new Vector3(x, 0f, 0f);
            item.BaseColor = style.Color;
            item.Elapsed = 0f;
            item.Text.SetText(text);
            item.Text.fontSize = style.FontSize;
            item.Text.color = style.Color;
            item.Tf.position = item.Origin;
            FaceCamera(item.Tf);
            item.Go.SetActive(true);
            _active.Add(item);
        }

        private void Update()
        {
            float scale = _clock != null ? _clock.VisualTimeScale : 1f;
            Step(Time.deltaTime * scale);
        }

        // Frame body (internal = EditMode seam: no player loop in EditMode). dt = visual seconds.
        internal void Step(float visualDt)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Item item = _active[i];
                if (item.Go == null) // destroyed with the scene
                {
                    _active.RemoveAt(i);
                    continue;
                }

                item.Elapsed += visualDt;
                float progress = FloatingTextRules.Progress(item.Elapsed, _lifetimeSeconds);
                if (progress >= 1f)
                {
                    Recycle(i);
                    continue;
                }

                item.Tf.position = item.Origin + Vector3.up * FloatingTextRules.RiseAt(progress, _riseHeight);
                Color c = item.BaseColor;
                c.a = FloatingTextRules.AlphaAt(progress);
                item.Text.color = c;
                FaceCamera(item.Tf);
            }
        }

        private void Recycle(int activeIndex)
        {
            Item item = _active[activeIndex];
            _active.RemoveAt(activeIndex);
            if (item.Go == null) return;
            item.Go.SetActive(false);
            _free.Push(item);
        }

        private Item Create()
        {
            var go = new GameObject("FloatingText");
            go.transform.SetParent(transform, false);
            TextMeshPro text = go.AddComponent<TextMeshPro>();
            if (_font != null) text.font = _font;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            text.rectTransform.sizeDelta = new Vector2(8f, 2f);
            go.SetActive(false);
            return new Item { Go = go, Tf = go.transform, Text = text };
        }

        // Billboard: copy the camera rotation, so the text plane is always parallel to the screen.
        private void FaceCamera(Transform t)
        {
            if (_camera == null) _camera = Camera.main; // cached; re-resolved only when lost (scene change / destroyed)
            if (_camera != null) t.rotation = _camera.transform.rotation;
        }
    }
}
