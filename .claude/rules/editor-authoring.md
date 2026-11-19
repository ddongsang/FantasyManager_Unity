---
paths:
  - "Assets/_Project/Art/**"
  - "Assets/_Project/Prefabs/**"
  - "Assets/_Project/Scenes/**"
  - "Assets/_Project/Scripts/Match/**"
---
# Editor / asset authoring gotchas

- Marking an asset Addressable sets its address to the file path — rename it to the intended key.
- Growing an Inspector array zero-fills new int/float entries (`OnValidate` warns).
- Swapping a prefab mesh Quad → Cylinder: reset Rotation 90 → 0.
- Hand-tuned scene values inherit the parent's scale — prefer placing from data in code.
- Projectile prefab root +Z = flight direction; `ProjectileView` is auto-attached by the pool.
- Attack clips: use only ones that release early in the motion (the shot fires on a fixed sim tick).
- `HeroVisualEntry.Tint` multiplies — it can only darken.
- Camera limits come from `SpectatorCameraRig` at start (`_wideDolly` -10, `_closeDolly` -4), not the Match scene; changes apply only after pressing zoom.
- `AttackMotionSettings` is static config — change it via the `DebugMatch` Inspector.
- Dynamic font SDF assets (`UI/Fonts/*.asset`) grow as new glyphs appear — keep them out of feature commits; commit occasionally as `chore:`.
