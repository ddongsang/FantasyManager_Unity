---
paths:
  - "Assets/_Project/UI/**"
  - "Assets/_Project/Scripts/UI/**"
---
# UI Toolkit gotchas

- **UXML: never put a double hyphen (`--`) inside an XML comment** — the file fails to parse and Unity imports it as an EMPTY VisualTreeAsset (screen renders blank rows, no error at Play). Don't name BEM-style USS modifiers (`.x--y`) in UXML comments. Guarded by `UxmlTemplateTests`.
- **USS: one unsupported selector drops the WHOLE stylesheet** — no sibling combinators (`+`, `~`), `:nth-child`/`:last-child`, `::` pseudo-elements, or `calc()`. A single `.a + .a` made Unity reject all of `Components.uss` and every screen lost its shared styles (2026-10-20). After any USS edit, grep `Editor.log` / the batchmode log for `.uss ... error` before handing off a Play Mode check.
- Adding a child to a `Label` disables its text auto-sizing — put chips/badges in an outer container instead.
- An expanded `DropdownField` list attaches to the panel root, outside the UIDocument — style it from the panel theme (`UnityDefaultRuntimeTheme.tss` imports `DropdownPopup.uss`), not screen USS (ADR 2026-11-16).
- The expanded `DropdownField` list WIDTH is set by Unity in code when it opens — USS can only add a `min-width` (DropdownPopup.uss), and patching the open list from C# afterwards (width auto, or a measured pixel width) did not change it in Play Mode (2026-11-26). Use a fixed min-width.
- Screen roots are absolutely positioned to fill by `ScreenController`; overlays do not share flex space.
- `ListView` row hover is painted by the default theme — override it to transparent, scoped to the list.
- Background-click-to-close must require BOTH PointerDown and Click to land on the background.
- UITK font = TTF → Create > Text Core > Font Asset > SDF (Atlas = Dynamic). TMP (uGUI) font is a different asset: Create > TextMeshPro > Font Asset > SDF + register in TMP Settings Fallback.
- Unity 6 `EventSystem` already has `InputSystemUIInputModule` on creation (no Replace button = normal).
