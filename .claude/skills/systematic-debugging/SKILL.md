---
name: systematic-debugging
description: Root-cause-first debugging procedure for this Unity project. Triggered when the user reports a bug or broken behavior — "안 돼", "버그", "에러 나", "이상해", "작동 안 함", "왜 이래", "디버깅 스킬로 봐줘", a pasted Console error/stack trace, or a failed EditMode/batchmode run that isn't a trivial mechanical fix. Not for compile errors with an obvious one-line fix, design/visual feedback from a smoke test ("색 바꿔줘", "간격 넓혀줘"), or when the user already named the cause and the fix. Skip if the user says "스킬 없이 바로 고쳐줘".
---

# Systematic Debugging

Goal: find the root cause *before* changing code. No guess-and-patch loops.

Adapted from obra/superpowers `systematic-debugging` (2026-10-14). Step 3 is this project's own trap list, built from past misdiagnoses (UE 2026-07-03 determinism, 2026-07-24 delegate lifecycle).

## 1. Pin down the symptom
- Exact observed vs expected behavior, and where (Play Mode / EditMode test / batchmode log / Player).
- Get the evidence: Console text, `Temp/editmode-run.log` excerpt, stack trace. Ask for it if missing — don't infer.

## 2. Reproduce
- POCO logic (Combat, Genetics, Meta, Data) → write a failing EditMode test that shows the bug. Confirm it fails before fixing.
- MonoBehaviour/UI → write exact repro steps (scene, clicks, order). If it only reproduces after a scene reload or panel reopen ("works the first time, dead the Nth time"), note that — it is a strong lifecycle hint.

## 3. Check the known project traps first
Before forming new hypotheses, rule these in/out (each has bitten this project):
- **Event lifecycle**: subscribe without a matched unsubscribe, or bind once / unbind every teardown → recycled UI silently dead (2026-07-24 bug). Heuristic: "hover/render OK, click/update dead" + "from the Nth time" = suspect this first.
- **Serialization**: renamed `[SerializeField]` without `[FormerlySerializedAs]` → value reset to default; Inspector reference not wired (Unity binds by drag, not name).
- **UXML**: `--` inside an XML comment → imported as EMPTY tree, blank screen, no error.
- **Unity null**: `is null` / `?.` on a destroyed `UnityEngine.Object`.
- **Determinism**: `UnityEngine.Random` / `System.Random` / iteration over unordered collections / wall-clock or frame-delta time inside the combat sim (2026-07-03 misdiagnosis: the real cause was a world-clock cooldown, not movement discretization).
- **Placement/registration**: MonoBehaviour not on a GameObject in the loaded scene; service not registered in the App bootstrap; scene not in Build Settings; screen not in `UiScreenCatalog`. Also: a component placed on/under a GameObject that code toggles with `SetActive(false)` (e.g. `StageVisuals`) silently stops its `Update` — check `isActiveAndEnabled`, not just `enabled` (2026-10-16 I-2: TacticEdit clicks dead because `FormationField` sat on `StageVisuals`; the scene diverged from the build sheet).
- **Asmdef**: missing assembly reference or a layering break (Data → Core → domain → App).
- **Data**: CSV edited but JSON not regenerated (`CsvToJsonImporter.ConvertAll`).
- **Save**: in-memory state changed but not mirrored to `SaveData`, or old save missing a newly added section.

## 4. Hypothesize → test one at a time
- State 1–3 ranked hypotheses with the evidence for each.
- Test the top one with the cheapest probe (read code, add a temporary `Log.*` line, narrow test). Change one thing at a time.
- If three hypotheses fail, stop and report what was ruled out — ask before going wider.

## 5. Fix the root cause
- Fix the cause, not the symptom (no null-guard that just hides it).
- If the fix contradicts a spec paragraph, correct the spec in the same turn (Spec–Implementation Consistency).
- Remove temporary probe logs.

## 6. Verify with evidence
- Re-run the repro test via batchmode CLI if no Unity Editor is running (`Get-Process Unity`); otherwise ask the user to run it in Test Runner.
- Report: root cause (one sentence), fix (file:line), evidence (test name / `Exiting with code N` log line). If only Play Mode can verify, say "unverified" and give the exact smoke steps.
- If the bug class is new and likely to recur, propose adding it to step 3 of this skill.
