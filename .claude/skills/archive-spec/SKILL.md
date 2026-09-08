---
name: archive-spec
description: Archive a completed spec section as an immutable snapshot in docs/specs/_archive/. Triggered when the user says things like "스펙 아카이브해줘", "스펙 백업", "명세 보관해줘", "spec 백업해", "구현 끝났으니 명세 snapshot 떠줘", or similar archive phrases. Creates a copy at docs/specs/_archive/<spec-name>-<status>.md while leaving the original spec intact for further evolution. Does NOT commit — direct the user to invoke the git-commit skill separately.
---

# Spec Archiving Workflow

A sequential workflow to preserve a milestone snapshot of a living spec document.

## Purpose

Living specs (e.g., `docs/specs/genetics.md`) evolve as more sections (§2, §3, ...) are written or as design changes. When a milestone is reached (e.g., §1 is fully implemented and verified), copy the current state to an archive so future sessions can quickly reference the spec-as-implemented without digging through git history.

## When to Use This Skill

- A spec section has been **fully implemented and verified** (build passing, basic checks done)
- The spec is about to be **substantially revised** and the user wants to preserve the previous state
- The user explicitly invokes one of the trigger phrases

## When NOT to Use This Skill

- The spec is still in draft (no real implementation milestone)
- The change is minor (typo, rephrasing) — git history is enough
- The user wants a git commit (use the `git-commit` skill instead)

## Workflow

### 1. Identify the spec file

Ask the user (or infer from context) which spec to archive:
- Default candidate: most recently modified file under `docs/specs/*.md` (excluding `_archive/`)
- If multiple specs exist or the choice is unclear, ask: "어떤 spec 파일을 archive 할까요?"

Confirm the source path before proceeding.

### 2. Determine the archive path

Filename convention: `docs/specs/_archive/<spec-name>-<status>.md`

**Status suffixes** (pick one based on the milestone):
- `-implemented` — section is implemented and verified (most common)
- `-deprecated` — the approach is being replaced
- `-superseded` — spec was rewritten; keep the old version for reference
- `-draft-snapshot` — preserved before a substantial revision (rare)

If the spec covers multiple sections and only part is at the milestone, include the section marker in the filename:
- `genetics-§1-implemented.md` (only §1 done)
- `genetics-implemented.md` (whole spec done)
- `combat-§2-superseded.md`

Show the proposed filename to the user and wait for confirmation:
> "archive 파일명: `docs/specs/_archive/<name>.md` — 이대로 진행할까요?"

### 3. Ensure the archive directory exists

The directory is `docs/specs/_archive/`. If it does not exist, the Write tool will create it implicitly. No manual mkdir needed.

### 4. Copy the spec content

- Read the source spec in full
- Write the archive file with the same content
- **Do not modify** the original spec — it continues evolving
- Prepend a one-line archive header at the top of the archive file:

```markdown
> Archived from `docs/specs/<name>.md` on YYYY-MM-DD — status: <status>.
> This is an immutable snapshot. The living spec may differ.

---

<original content here>
```

### 5. Propose progress.md update

After the archive file is created, **propose a one-line update to `docs/progress.md`** before handing off. This prevents the milestone from going silently unrecorded (the cause of the 2026-06-18 §9 omission — archive was made and committed, but progress.md wasn't touched because that step lived only in the end-of-day skill).

Draft two additions and show the user before writing:

1. **"최근 완료" 섹션**: append a dated line, e.g.
   ```
   - YYYY-MM-DD: §X archive snapshot — `docs/specs/_archive/<spec>-<status>.md` (<milestone description>)
   ```

2. **"활성 명세" 섹션**: append a one-line entry, e.g.
   ```
   - `docs/specs/_archive/<spec>-<status>.md` — <milestone> 불변 스냅샷 (YYYY-MM-DD)
   ```

Wait for user approval (or edits), then apply with the Edit tool.

If the user declines or asks to skip, that's fine — note it and move to step 6.

### 6. Report and hand off

Tell the user:
- The archive path created (absolute or repo-relative)
- A sanity check: line count of the copy vs original (should match the copied portion)
- Whether progress.md was updated (or explicitly skipped)
- Reminder: this skill is documentation-only. To commit the archive (and optionally other docs), invoke the `git-commit` skill explicitly.

## Anti-patterns

- Don't archive specs that aren't at a real milestone — git history is sufficient
- Don't archive into the same directory as living specs — always under `_archive/`
- Don't modify the original spec while archiving — the archive is a copy, not a move
- Don't auto-commit — git operations are a separate concern (use the `git-commit` skill)
- Don't pick a filename without confirming with the user — naming is the part most likely to cause regret later

## Trigger phrases (Korean, as the user speaks)

These phrases all trigger this workflow:
- "스펙 아카이브해줘", "스펙 아카이빙", "스펙 백업"
- "명세 아카이브", "명세 백업해", "명세 보관"
- "spec 백업", "spec 아카이브"
- "구현 끝났으니 스펙 보관해줘", "이 명세 snapshot 떠줘"

If the user invokes this but it's unclear which spec or what status suffix to use, ask once before proceeding.
