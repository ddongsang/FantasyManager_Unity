---
name: end-of-day
description: Workflow for wrapping up a work session and preserving state for the next one. Triggered when the user says things like "퇴근", "마무리", "오늘 끝", "wrap up", "지금까지 한 거 저장", "내일 이어서 하자", or similar session-end phrases. Focuses on documentation updates only (progress.md, decisions.md, architecture.md). Git operations (commit/push) are handled separately by the git-commit skill — direct the user to invoke it explicitly.
---

# End-of-Day Workflow

A sequential checklist for wrapping up a work session. Each step requires user confirmation before proceeding.

## 1. Summarize today's work

Recall what was done in this session and report concisely:
- Tasks completed today (3–5 items)
- Files created or modified
- Major decisions made during the session
- Anything left incomplete (carries over to next session)

## 2. Propose progress.md updates

Read `docs/progress.md` and draft updates for these sections, then show the draft to the user:

**Recently done**:
- Append today's date with a one-line summary (e.g., `2026-05-15: implemented stance gauge component, added parry input`)

**Next up**:
- Check off completed items (`[x]`)
- Add newly identified next steps
- Reorder priorities if needed

**Current focus**:
- One line on what to focus on next session

**Blocked / Open Questions**:
- Add any unresolved items discovered today

**Notes for future me**:
- Leave breadcrumbs for interrupted thoughts (e.g., "Was reviewing StanceComponent regen logic. Undecided between Sekiro's ki regen style vs time-based.")

### Keeping progress.md short (apply on every update)

`docs/progress.md` is read at the start of every session, so its size is a recurring token cost. Whenever this skill updates it, also include these moves in the same draft:
- **Recently done**: keep only the latest **7** entries. Move older entries **unchanged** (do not shorten them) to the END of `docs/progress-archive.md`, appending.
- **Current focus**: keep the newest paragraph + **one** `(이전)` paragraph. Move older `(이전)` paragraphs to the archive.
- **Next up**: drop finished items (their record lives in Recently done). Finished history blocks go to the archive.
- **Blocked / Open Questions**: move resolved (`~~struck~~`) items to the archive. If a resolved item was a decision, check it is in `docs/decisions.md` — propose the entry if not.
- **Notes for future me**: keep only the **2** newest "다음 세션 시작점" notes plus notes still true and needed. Before moving a gotcha note that is still valid, propose promoting it instead of losing it: to the matching path-scoped rule in `.claude/rules/` if it only matters for one area (UI Toolkit, tests, Editor/asset authoring), or to CLAUDE.md "Project-Specific Notes" only if it applies to every session.
- **Size cap**: if `progress.md` is still over **~25 KB** afterwards (entries here are long, so bytes are a better gauge than lines), reduce Recently done to 5 entries and condense the notes.
- **Never delete history** — everything removed from `progress.md` lands in the archive, grouped under a `## <section> (moved YYYY-MM-DD)` heading.
- `docs/progress-archive.md` is **never read at session start**. Open it only when history is needed.

Show the draft to the user and wait for approval or edits.

## 3. Check for decisions.md updates

Review whether any **new architectural or design decisions** were made during the session:
- New patterns adopted (e.g., "Use custom components instead of GAS")
- Alternatives rejected (e.g., "No networking in v1")
- Library / plugin choices

If yes, propose an ADR-lite entry for `decisions.md`:
```
## YYYY-MM-DD: [Decision title]
**Context**: ...
**Decision**: ...
**Alternatives considered**: ...
**Why this**: ...
**Trade-offs accepted**: ...
```

If no, skip this step.

## 4. Check for architecture.md updates

Determine if new modules, plugins, or systems entered the codebase:
- New C++ module added
- New Subsystem
- Plugin activated
- Game framework change (GameMode swap, etc.)

If yes, propose updates to the relevant section of `architecture.md`.

## 4.5. Spec-Implementation drift catchup (ADR 2026-07-03)

CLAUDE.md 룰 "Spec-Implementation Consistency" 의 세션 마지막 안전망.

이번 세션에서 수정된 code 파일들을 훑고, 관련 spec 문단이 현재 code와 반대 결론을 유도하는 곳이 있는지 확인:

1. **대상 후보 식별**: 이번 세션의 code diff에서 방향이 바뀐 부분 (예: World → Screen space, sync → async, 필드 삭제/rename). 세부 파라미터 튜닝(숫자, 위치 조정)은 대상 아님.
2. **spec 문단 대조**: `docs/specs/{name}.md`의 관련 §에서 이 code와 반대되는 문구가 있는지 확인.
3. **drift 발견 시**: 사용자에게 정정안 제시 → 승인 → spec 문서 정정. 큰 방향 전환이면 `docs/decisions.md`에 짧은 ADR-lite도 추가 제안.
4. **없으면 명시적으로 넘어감**: "이번 세션 code 변경 중 spec drift 대상 없음" 한 줄 보고 후 다음 스텝.

이 스텝의 목적: spec drift가 있는 상태로 commit이 나가지 않도록. 다음 세션 시작 시 spec을 truth로 신뢰할 수 있게.

## 5. Next session guidance

Based on `docs/progress.md`'s `Current focus` and `Next up`, summarize the next session's starting point in one line:

> "When you return, read `docs/progress.md` and pick up from [specific next task]."

This pairs with the automatic `progress.md` read at session start for seamless continuity.

## 6. Wrap up

End with this one-line note:
> "오늘 작업 마무리됐어요. 변경사항을 git에 커밋하시려면 `커밋해줘` 라고 말씀해주세요 (git-commit 스킬이 처리). 수고하셨어요."

This naturally signals that git work is a separate concern.
Do not propose additional work — this is a closing ritual, not a kickoff.

## Never do

- **Run git commands** — this skill is documentation-only. `git add`, `git commit`, `git push` etc. belong to the git-commit skill. If the user explicitly requests a commit, hand off to git-commit
- **Execute multiple steps in one batch** — each step needs user confirmation
- **Modify progress.md without showing the user first** — always draft, then approval
- **Suggest new work** — this is a wrap-up, not a kickoff
- **Apply session-start patterns** — this is session-end; "what's next?" belongs to the next session

## Trigger phrases (Korean, as the user speaks)

These phrases all trigger the same workflow:
- "퇴근하자", "퇴근할게"
- "오늘 그만하자", "오늘 여기까지"
- "마무리", "정리하자"
- "지금까지 한 거 저장", "지금까지 한 거 정리"
- "내일 이어서", "내일 마저"
- "wrap up", "wrap it up", "call it a day"
- "세션 종료", "끝내자"

If unclear, confirm once: "퇴근 워크플로우 진행할까요?"

## Quick mode — "빨리 마무리"

When the user asks for a fast wrap-up ("빨리", "간단히 마무리"):
- Run only steps 1 and 2 (summary + progress update)
- Note that decisions.md and architecture.md updates should be handled at next session start
- Compress steps 5 (next session guidance) and 6 (closing) into one line
