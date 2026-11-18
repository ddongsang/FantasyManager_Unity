using FantasyManager.Core;
using UnityEngine;
using UnityEngine.UI;

namespace FantasyManager.Match
{
    /// <summary>
    /// The status icon row under a hero's HP bar (team-tactics §9.2): StatusIconRules.MaxSlots pre-made slots, children
    /// added AT RUNTIME to the world-space HP bar canvas (no prefab edit), reused forever. Icons fill left to right in
    /// <see cref="StatusIcon"/> order, each with a red (debuff) / green (buff) border. Driven by HeroView.LateUpdate
    /// through <see cref="Reconcile"/> (a bit mask; unchanged = no-op, no allocation); never writes sim state.
    /// </summary>
    public sealed class StatusIconRowView : MonoBehaviour
    {
        // HP bar canvas units (HpBar.prefab: 100 x 12, scale 0.015 since 2026-11-18). TODO tune at the Play Mode smoke.
        private const float BarHalfHeight = 6f;
        private const float BarHalfWidth = 50f;
        private const float SlotSize = 22f;               // 16 → 22 (Play Mode 2026-11-18: too small)
        private const float SlotGap = 2f;
        private const float BorderWidth = 2f;
        private const float RowGapBelowBar = 3f;
        private static readonly Color BackColor = new Color(0.08f, 0.08f, 0.1f, 0.85f);

        private GameObject[] _slots;
        private Image[] _borders;
        private Image[] _icons;
        private Sprite[] _sprites;
        private uint _mask;
        private int _shown;
        private readonly StatusIcon[] _slotIcon = new StatusIcon[StatusIconRules.MaxSlots];
        private static bool _warnedMissing; // once per session, not once per hero

        internal int ShownCount => _shown;
        internal uint Mask => _mask;
        internal bool HasSlots => _slots != null;

        /// <summary>The icon shown in slot <paramref name="slot"/> (0 = leftmost); only valid for slot &lt; ShownCount.</summary>
        internal StatusIcon IconInSlot(int slot) => _slotIcon[slot];

        internal bool IsSlotActive(int slot) => _slots != null && slot >= 0 && slot < _slots.Length && _slots[slot].activeSelf;

        /// <summary>
        /// Builds the slots under <paramref name="parent"/> (the HP bar canvas; null = no row, e.g. tests without a bar).
        /// <paramref name="sprites"/>: index = StatusIcon; a missing / short array or a null entry hides just that icon
        /// (one Warn, same as the crown / retreat slots, §9.2).
        /// </summary>
        public void Init(RectTransform parent, Sprite[] sprites)
        {
            _sprites = sprites;
            if (!_warnedMissing && !HasAllSprites(sprites))
            {
                _warnedMissing = true;
                Log.Warn("StatusIconRowView: MatchLauncher._statusIconSprites is missing / short / has empty entries " +
                    $"(need {StatusIconRules.IconCount}, index = StatusIcon) — those status icons are hidden (team-tactics §9.2).");
            }
            if (parent == null || _slots != null) return; // no bar, or already built (re-Bind)

            _slots = new GameObject[StatusIconRules.MaxSlots];
            _borders = new Image[StatusIconRules.MaxSlots];
            _icons = new Image[StatusIconRules.MaxSlots];
            float y = -(BarHalfHeight + RowGapBelowBar + SlotSize * 0.5f);
            for (int i = 0; i < _slots.Length; i++)
            {
                float x = -BarHalfWidth + SlotSize * 0.5f + i * (SlotSize + SlotGap);
                var root = NewImage("StatusIcon_Slot" + i, parent, new Vector2(SlotSize, SlotSize), new Vector2(x, y), false);
                var back = NewImage("Back", (RectTransform)root.transform, Vector2.zero, Vector2.zero, true);
                back.color = BackColor;
                SetInset((RectTransform)back.transform, BorderWidth);
                var icon = NewImage("Icon", (RectTransform)back.transform, Vector2.zero, Vector2.zero, true);
                icon.preserveAspect = true;
                SetInset((RectTransform)icon.transform, 0f);
                _slots[i] = root.gameObject;
                _borders[i] = root;
                _icons[i] = icon;
                root.gameObject.SetActive(false);
            }
            _mask = 0u;
            _shown = 0;
        }

        /// <summary>One frame. Unchanged mask = nothing happens. Allocation-free.</summary>
        internal void Reconcile(uint mask)
        {
            if (mask == _mask) return;
            _mask = mask;
            if (_slots == null) { _shown = 0; return; }

            int slot = 0;
            for (int i = 0; i < StatusIconRules.IconCount && slot < _slots.Length; i++)
            {
                if ((mask & (1u << i)) == 0u) continue;
                Sprite sprite = SpriteFor(i);
                if (sprite == null) continue; // that icon is not shown (missing sprite, warned once)
                var icon = (StatusIcon)i;
                _icons[slot].sprite = sprite;
                _borders[slot].color = StatusIconRules.BorderColor(icon);
                _slotIcon[slot] = icon;
                if (!_slots[slot].activeSelf) _slots[slot].SetActive(true);
                slot++;
            }
            _shown = slot;
            for (; slot < _slots.Length; slot++)
            {
                if (_slots[slot].activeSelf) _slots[slot].SetActive(false);
            }
        }

        /// <summary>Death / teardown: row off. Idempotent.</summary>
        public void ClearAll() => Reconcile(0u);

        private Sprite SpriteFor(int index) =>
            _sprites != null && index < _sprites.Length ? _sprites[index] : null;

        private static bool HasAllSprites(Sprite[] sprites)
        {
            if (sprites == null || sprites.Length < StatusIconRules.IconCount) return false;
            for (int i = 0; i < StatusIconRules.IconCount; i++)
            {
                if (sprites[i] == null) return false;
            }
            return true;
        }

        private static void SetInset(RectTransform rt, float inset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        private static Image NewImage(string name, RectTransform parent, Vector2 size, Vector2 anchoredPos, bool child)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            if (!child)
            {
                rt.sizeDelta = size;
                rt.anchoredPosition = anchoredPos;
            }
            Image img = go.AddComponent<Image>();
            img.raycastTarget = false;
            return img;
        }
    }
}
