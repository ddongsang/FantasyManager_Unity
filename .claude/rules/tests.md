---
paths:
  - "Assets/_Project/Tests/**"
---
# EditMode test gotchas

- Golden tests: never regenerate expected values from current code — a mismatch means behavior changed. To re-extract: `git stash` → batchmode `-testFilter` → `git stash pop`. For an intended change: set a placeholder, run once, paste the value from the failure message.
- Skill golden fingerprints are never re-captured — a mismatch means skill behavior changed.
- EditMode does not call `OnDestroy` — invoke it via reflection in tests.
- A test `AnimatorOverrideController` needs a base `AnimatorController`, or Unity logs an Error and the test fails.
- `LogAssert.NoUnexpectedReceived()` trips on any log including Info — unusable in tests where normal logs are expected (e.g. LoadAll).
