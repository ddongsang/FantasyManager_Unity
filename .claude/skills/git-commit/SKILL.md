---
name: git-commit
description: Stage, commit, and optionally push Unity project changes with a well-crafted commit message. Triggered when the user says things like "커밋해줘", "커밋하자", "지금까지 한 거 커밋", "git에 올려", "푸시해줘", "올려줘", or similar commit/push phrases. Handles Unity-specific concerns (binary assets via LFS, large content changes, generated artifacts). For session wrap-up tasks like updating progress.md and decisions.md, the end-of-day skill is separate — this one only handles git operations.
---

# Git Commit Workflow

Follow these steps in order. Never skip the review step. Never push without explicit confirmation.

## 1. See what changed
Run:
```bash
git status
git diff --stat
```

Report findings to the user, organized by category:
- **Code**: changes under `Assets/_Project/Scripts/` (`.cs`)
- **Content**: changes under `Assets/` (prefabs `.prefab`, scenes `.unity`, materials, UXML/USS, art, audio; binary assets tracked via LFS)
- **Config**: `Packages/manifest.json`, `ProjectSettings/*`, `*.asmdef`, `.editorconfig`
- **Docs**: `docs/`, root `*.md` files
- **Project setup**: `.claude/`, `.gitignore`, `.gitattributes`

## 2. Decide on commit strategy
- **Default to ONE commit** for a cohesive change (one feature, one fix, one refactor, or a docs-only pass).
- **Always split documentation into its own `docs:` commit.** If the diff mixes docs with code/content, make two commits: a `docs:` commit for the doc files + a separate commit for the code/content (e.g., `docs:` + `feat:`). Never bundle docs into a code/content commit.
- **Otherwise split only when the diff spans clearly-unrelated concerns** (e.g., an unrelated bug fix bundled with a feature). Non-doc supporting changes (config/chore) may ride along with their code commit.
- **Do not ask about single-vs-multiple** — decide by these rules and proceed. (Step 6's message-approval gate still applies.)
- **Type priority (highest first):** `docs` > `feat` > `fix` > `refactor` > `content` > `config` > `chore`
  - `docs` (top): documentation is **always its own commit** — split it out from code/content.
  - Among the remaining non-doc categories in a single commit, the highest-priority present type labels it (e.g., `feat` + `config` → `feat:`; `refactor` + `chore` → `refactor:`).
  - **Commit ORDER = this priority, highest first.** When a change produces multiple commits, commit the higher-priority type FIRST — the `docs:` commit lands **before** the `feat:`/`fix:`/etc. commit. This matches the spec-first workflow (spec/ADR committed, then the implementation that fulfills it) and the project's git history (`docs: … spec` precedes `feat: …` for each step). Do NOT put the code commit first.

## 3. Stage files
- Stage related files together with explicit paths
- Stage `docs/progress-archive.md` together with `docs/progress.md` in the same `docs:` commit (the archive receives entries moved out of progress.md by the end-of-day skill).
- Avoid `git add .` — be specific
- NEVER stage: `Saved/`, `Intermediate/`, `DerivedDataCache/`, `Binaries/`, `Build/` (should already be in `.gitignore`, but verify)

## 4. Draft commit message

Format:
```
<type>: <50 char summary, imperative mood, no period>

<body: explain WHY this change exists, not WHAT — the diff shows what>
<reference relevant spec if applicable: "Implements docs/specs/stance-system.md">

<optional footer: side effects, follow-up actions>
```

**Types**:
- `feat:` — new gameplay feature or system
- `fix:` — bug fix
- `refactor:` — restructure without behavior change
- `content:` — asset / prefab / material / scene / UXML·USS / art / audio changes
- `docs:` — documentation only (including `docs/` and design changes)
- `config:` — `Packages/manifest.json`, `ProjectSettings/*`, `.asmdef`, `.editorconfig`
- `chore:` — dependencies, build scripts, non-code maintenance

**Language preference**:
- Commit message body in Korean (한국어)
- Type prefix in English (feat:, fix:, refactor:, etc.)
- Tooling notes (e.g., `Note: verify LFS tracking`) stay in English to match standard tool output

## 5. Append Unity-specific footer reminders
If the commit changes any of these, append a reminder line to the body:
- `Packages/manifest.json` → `Note: package change — let the Editor resolve/reimport`
- New `*.asmdef` or changed assembly references → `Note: verify asmdef references (compile isolation)`
- New scene (`*.unity`) that must ship → `Note: add scene to Build Settings`
- `ProjectSettings/*` → `Note: some project settings need an Editor restart`
- Many binary assets (>10) → `Note: verify LFS tracking with 'git lfs ls-files'`

## 6. Show message to user, wait for approval
ALWAYS show the proposed message and wait for explicit confirmation in Korean (e.g., "좋아", "응", "OK", "괜찮아", "이대로 가자", "ㄱㄱ") or edits. Never commit silently.

## 7. Commit
```bash
git commit -m "<approved message>"
```
If the body is multi-line, use a heredoc or `-m` multiple times.

## 8. Push — DO NOT run, DO NOT offer (2026-06-10)
The user handles `git push` manually. After commit succeeds, stop and report the commit hash + short summary. Do **not** offer to push, do **not** ask "push 진행할까요?". If the user explicitly asks you to push, only then run `git push`.

## Examples of good messages

```
feat: 전투 시스템에 자세 게이지 추가

자세 기반 전투 구현. 공격이 적의 자세를 처형 가능 상태까지
누적. Sekiro에서 영감받았으나 명시적 "붕괴" 상태로 추격에
대한 전술적 결정 가능.

docs/specs/stance-system.md 구현
```

```
content: 플레이어 베이스 메시와 idle 애니메이션 추가

Mixamo의 프로토타이핑용 임시 메시. 수직 슬라이스 전 교체 예정.
LFS로 추적 중.
```

```
refactor: PlayerCharacter에서 데미지 적용 로직 추출

PlayerCharacter가 너무 많은 책임을 누적하고 있었음.
데미지 로직이 이제 격리되어 테스트 가능하고 NPC에도 재사용 가능.
```

```
docs: 디자인 개요에 core pillar 확정

3개 pillar 논의 및 결정: 결정의 무게, 숙련의 보상, 세계는 기억한다.
맥락은 decisions.md 항목 참조.
```

## Anti-patterns to push back on

If the user asks to commit with these, suggest improvements first:
- Messages like `update`, `fix bug`, `wip`, `stuff`, `asdf`, `수정`, `버그픽스`, `ㅁㄴㅇㄹ`
- A single huge commit mixing unrelated code + content + config (suggest splitting)
- No body when the change is non-trivial (>20 lines or affects multiple files)
- Vague messages like "fix the thing we discussed" / "그거 고침" / "어제 얘기한 거" — won't make sense in 6 months

## Never do without explicit user approval (ask each time)
- `git push --force` or `--force-with-lease`
- `git reset --hard`
- `git rebase` on shared branches
- Tagging or releasing
- Deleting branches

## Trigger phrases (Korean, as the user speaks)

These phrases all trigger the commit workflow:
- "커밋해줘", "커밋하자", "커밋"
- "지금까지 한 거 커밋", "지금 변경사항 저장"
- "git에 올려", "올려줘", "푸시해줘", "푸시"
- "백업"

For "마무리", "퇴근", "wrap up", and similar session-end phrases — these belong to the end-of-day skill, NOT this one. If the user says them and means to also commit afterwards, the end-of-day skill will direct them to invoke this skill explicitly.

If unclear whether the user wants a commit or a session wrap-up, ask: "커밋만 할까요, 아니면 퇴근 워크플로우(progress.md 정리 포함)도 같이 갈까요?"
