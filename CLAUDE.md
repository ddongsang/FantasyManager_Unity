# CLAUDE.md

> Comprehensive starter for a new Unreal Engine project. Trim sections as you discover what you actually don't need; add to "Architecture Decisions" as you decide things.

## Project
- **Engine**: Unreal Engine 5.8 (update if changed)
- **IDE**: Visual Studio 2022
- **Primary language**: C++ for systems & performance-critical code, Blueprint for designer-facing logic
- **Platform**: Windows (PC) — single platform for now
- **Source control**: Git + Git LFS
- **CLAUDE.md is English-only**. Write all CLAUDE.md content (rules, sections, examples) in English. Korean is fine in chat responses, code comments, commit messages, and docs/specs content — but CLAUDE.md itself is the project's English single source of truth, so non-English rules are not allowed here. If you find Korean text in CLAUDE.md, translate it to English on next touch.

## Workflow Preferences
- **Check in at each phase — don't chain a multi-step task to completion.** Approving a plan (ExitPlanMode) or answering a question authorizes the *approach*, not unattended execution of every downstream step. Stop for my review at each major phase boundary. In particular: **after writing or updating a spec/design doc, stop and let me read it before delegating to `ue-cpp-implementer` or writing any code** — continue only on my explicit GO. Same gate before builds and other expensive/irreversible steps. Plan approval is never blanket approval to run spec → implement → review → build in one shot. (2026-07-09)
- **Show me a diff before applying** any change to more than one file
- **Ask before modifying**: `*.Build.cs`, `*.Target.cs`, `Config/Default*.ini`, `.uproject`
- **Never run** `git commit`, `git push`, or `git reset --hard` directly — use the `git-commit` skill which waits for my approval
- **Never offer to `git push`** — I handle push manually. After commit succeeds, just confirm the commit and stop. Don't ask "push 진행할까요?" or similar (2026-06-10)
- **Never trigger** full editor builds without asking (they take 5+ min); prefer Live Coding for tiny C++ changes
- **For C++ implementation work with a written spec**, delegate to the `ue-cpp-implementer` subagent
- **After ue-cpp-implementer finishes**, invoke `ue-cpp-reviewer` subagent to verify the implementation against the spec **before** the user builds. Reviewer is read-only and reports build risks / spec coverage / CLAUDE.md+ADR violations. Skip only for trivial one-file edits.
- **After ue-cpp-implementer + ue-cpp-reviewer**, you may automatically regenerate VS project files + run a Development Editor build in the background. If trivial build errors appear (missing include, `.generated.h` mismatch, signature drift), fix them and re-build until pass — then hand off to the user for PIE verification. **Stop and ask** if errors require a design decision (architecture choice, API rename, scope change) rather than mechanical fix. **This post-reviewer build is the one explicit exception to the "check in at each phase" gate above** — permitted because it runs only after the implementer + reviewer gates and is easily reversible. (Adopted 2026-06-10 — reduces iteration loop on heavy C++ changes; exception to the phase-gate clarified 2026-07-09.)
- **For git commits**, use the `git-commit` skill
- When unsure between C++ and Blueprint, ask me
- Before implementing any system, check that system's `docs/design/02-systems/{name}.md` for unresolved `Open Questions` and ask me to decide them first
- After any significant decision is made in conversation (architecture choice, library/plugin selection, scope cut, rejected alternative, deliberate trade-off), proactively propose an ADR-lite entry for docs/decisions.md immediately — do not wait for end-of-day. Skip for trivial details (variable names, formatting, obvious best practices).
- **Rule migration policy**: when a new convention is added (in CLAUDE.md or via an ADR), existing code is migrated **opportunistically** — touch when the file is next modified. Force a full migration only when (a) compilation breaks, or (b) the user explicitly requests it as a separate task.
- **Recommending new UE tech — explain trade-offs first**: When recommending a new UE technology or built-in system (GAS, Lyra, MetaHuman, Niagara, Chaos, Mass, Enhanced Input, World Partition, etc.), always present the following **before the user decides**:
  - (a) **Why recommend it** — how it fits our game
  - (b) **Benefits** — both learning value and game-development value
  - (c) **Costs / drawbacks** — learning curve, performance, complexity, debugging burden, mobile compatibility, etc.
  - (d) **Fit assessment** — whether we actually need it, compared to a custom implementation
  The user is actively interested in learning new UE tech, so weigh learning value as a factor too. Never recommend with just "this is good, let's use it." This also applies when the user proposes a tech themselves — provide the same balanced assessment so they don't regret it later.

## Critical Don'ts (UE common pitfalls)
- Never call `GetAllActorsOfClass`, `FindObject`, or `LoadObject` inside `Tick` or hot paths
- Never hard-reference large assets (Mesh, Texture, Sound, Niagara) in commonly-loaded classes — use `TSoftObjectPtr` / `TSoftClassPtr`
- Never create UObjects with `new` — use `NewObject<T>()` or `CreateDefaultSubobject<T>()`
- Never edit generated files (`*.gen.cpp`, `*.generated.h`)
- Never set `PrimaryActorTick.bCanEverTick = true` unless the actor genuinely needs per-frame logic
- Never modify Engine source

## C++ Conventions
- Class prefixes: `A` Actor, `U` UObject/Component, `F` struct, `E` enum, `I` Interface, `T` template
- Public classes need module API macro: `FantasyManager_API`
- Every `UPROPERTY` needs `Category`: `UPROPERTY(EditAnywhere, BlueprintReadOnly, Category="Combat")`
- Logging: define a module log category — never use `LogTemp` in committed code
- Smart pointers: `TWeakObjectPtr` for cached UObject refs that may die; `TSharedPtr` only for non-UObject types
- **Validity check**: prefer `IsValid(Obj)` over `Obj != nullptr` for `UObject*` / `AActor*` — catches both nullptr and pending-kill. Use raw `nullptr` only when `IsValid` is semantically meaningless (e.g., `TSoftObjectPtr` where the path string is what matters, not load state).
- **Async asset loading by default**: Prefer `FStreamableManager::RequestAsyncLoad` (via `TSoftObjectPtr::ToSoftObjectPath`) over `LoadSynchronous` / `LoadObject` for any non-trivial asset (SkeletalMesh, Sound, ParticleSystem, Texture, large DataAsset, etc.). Synchronous loading is allowed only for (a) tiny data assets, (b) editor-only utilities, (c) fallback after async load failure with a warning log. **Frequently used assets must be preloaded ahead of time** (e.g., during match-prep, level transition, login splash) so they are available without blocking when needed. Use `TSoftObjectPtr` over `TObjectPtr` for large assets that are not always referenced.
- **Enum headers**: collect enums by domain into a single per-domain header rather than one file per enum (e.g., `Player/PlayerEnums.h`, `Genetics/GeneticsEnums.h`). Inline a small enum into its owning struct's header only when it is tightly coupled (e.g., `EAlleleDominance` inside `AlleleData.h`). Avoid a single project-wide enum dump — invites recompile churn.

## Blueprint Conventions
- Prefixes: `BP_` (Blueprint class), `WBP_` (Widget), `ABP_` (Anim BP), `BPI_` (Interface), `BPS_` (Struct), `BPE_` (Enum)
- No Tick in Blueprints — use Timers, Timelines, or Events
- Replace Cast chains with Blueprint Interfaces
- Keep BP functions under ~20 nodes; refactor if larger
- **UI logic in C++, WBP for layout only** (ADR 2026-07-03): For state-driven widgets, put logic in a C++ base class (`UCommonActivatableWidget` / `UUserWidget` subclass) — use `meta=(BindWidget)` UPROPERTYs to reach UMG elements (buttons, text, images) and bind delegates in a **matched lifecycle pair** (see the next rule). WBP Event Graphs should be limited to purely visual concerns (transition animations, hover/focus states, decorative timelines). This keeps UI logic testable, greppable, refactor-safe. Applies to all new WBPs going forward — existing WBP graph logic migrated opportunistically.
- **Widget delegate binding = matched lifecycle pair** (2026-07-24 — this corrects the rule above, which previously said "`NativeOnInitialized` / `NativeDestruct`" and thereby propagated a real bug): bind and unbind in the **same** pair — `NativeConstruct` ↔ `NativeDestruct` (widget added to / removed from the tree), or `NativeOnActivated` ↔ `NativeOnDeactivated` (activatable widgets). **Never** bind in `NativeOnInitialized` (runs once per instance) while unbinding in `NativeDestruct` (runs on every removal): CommonUI containers/stacks **recycle widget instances**, so after the first removal the delegate stays unbound and the reused widget silently stops responding — it still renders and still shows hover states, only clicks/updates die, which makes it very hard to diagnose. Prefer `RemoveDynamic`-then-`AddDynamic` (idempotent) so an unbalanced path can neither double-bind nor leave a stale bind.

## Folder Structure
```
/Source/FantasyManager/
  Public/    headers, organized by subsystem (e.g., Public/Character/, Public/Combat/)
  Private/   implementations, mirror Public/

/Content/
  Characters/    character meshes, anims, BPs
  Maps/          levels
  Blueprints/    gameplay BPs, organized by feature
  UI/            widgets, fonts, icons
  Materials/     materials and instances
  FX/            Niagara, particles
  Audio/         sounds, cues
  _Dev/          test assets — NEVER include in shipping
```

## Architecture Decisions (decided so far)
- **Input**: Enhanced Input system (not legacy)
- **Game Framework**: full split — GameMode + GameState + PlayerState + PlayerController + Pawn
- **UI**: UMG widgets with C++ base classes for state-heavy widgets

> Add to this section as you make architectural decisions. Each new entry should be one line. Detail goes in `docs/architecture.md` and `docs/decisions.md`.

## When Generating C++
- After adding new `UCLASS`/`USTRUCT`/`UENUM`: remind me to rebuild & restart editor if a header was added/changed
- New modules: update `*.Build.cs` `PublicDependencyModuleNames` and remind me to regenerate VS project files
- New Actor classes default to `PrimaryActorTick.bCanEverTick = false`
- After installing new VS workloads, commit the updated `.vsconfig` so the environment is reproducible

## Documentation Locations
- **Game design** (start here for "what should we build"): `docs/design/00-overview.md`
- System-specific design: `docs/design/02-systems/{name}.md`
- **Tech architecture** (start here for "how is it built"): `docs/architecture.md`
- Decision log (why we chose X over Y): `docs/decisions.md`
- Current progress and next steps: `docs/progress.md`
- Implementation specs (for subagent work): `docs/specs/{name}.md`
- **Read at session start**: `docs/progress.md` and `docs/design/00-overview.md`

## Release Stages
> Three-stage release plan. Use these labels consistently in all specs, ADRs, and design docs.

- **MVP (v1) — First playable prototype (current)**
  - Closed test (developers + a few internal beta testers)
  - Single machine / PIE / no networking infra
  - All v2 infra is stubbed: matchmaking server, dedicated server, HTTP backend, defender setup persistence
  - 5 classes (Warrior/Rogue/Archer/Mage/Healer), 3 characters (Warrior/Archer/Mage)
  - **Code-based utility AI** (3-tier sum: tactic slots + hero role + team instructions). State Tree NOT used in MVP
  - Simple straight-line movement (no NavMesh)
  - Gacha / breeding / league = code stubs, no production polish
  - Goal: progress.md "첫 플레이어블 프로토타입" milestone
- **v2 — First public release**
  - Matchmaking server + HTTP backend live (replaces v1 stubs)
  - Server-side result verification (clients simulate, server re-simulates with same seed)
  - Gameplay surface complete: Rogue / Healer characters added, UI polished (match flow, tactic editor, result screen), season system live
  - **State Tree introduced for hero AI** — Utility AI integration, per-role tree assets (Guardian / Stalker / Sage trees), data-driven AI swap
  - **NavMesh + AI Pathfinding (infrastructure + basic terrain)** — terrain-based movement replaces straight-line. Match map has basic obstacles. Game-identity essential: launching without it risks "different game feel" if added later. Determinism: NavMesh path query stabilized via seed-based input or path coordinates included in server re-simulation
  - Gacha / league live with backend persistence
- **v3+ — Live operations expansion**
  - **Terrain diversity expansion** — height differences (mages on hills), line-of-sight blocking (cover walls), narrow corridors (Guardian choke point semantics), multiple match maps (3~5)
  - Class promotion system (Tier 2 / Tier 3 — Champion / Assassin / Archmage etc.)
  - Hero allele-strength utility weighting (design §8.2 "v2" — actually applies here)
  - Hit-rate + evade-rate combined formula (currently evade-only)
  - Damage variance per-class differentiation

> When writing v1 content and a v2/v3+ item surfaces, place it in the spec's `# v2 확장 여지 (백로그)` section with the appropriate stage label. Body stays light, backlog gets the details.

## Documentation Conventions
- **v2 expansion backlog**: each `docs/specs/{name}.md` ends with a standalone backlog section for v2-only items. When v2-only items surface while writing v1 content, point to them from the body with a short reference and put the details in the backlog section. Discoverability first, body stays light. Promote to a global `docs/v2-backlog.md` index only when spec count grows ≥ 5.

## Spec Writing Checklist (mandatory)
> Apply when writing every `docs/specs/{name}.md`. Skipping these causes hidden holes that surface only at PIE time — wasted debug cycles (see the 2026-06-01 §2 BeginPlay-flow gap).

1. **Lifecycle diagram** — when objects in this system are created / destroyed / handed off. Especially: **World boundaries (`OpenLevel`), Subsystem lifecycle, GameMode/GameState/Pawn relationships**.
2. **Event / delegate inventory** — every broadcast site, every listener, and whether **all call paths fire it consistently**. If a function is reached via multiple paths (normal + cheat + exception), spell out each path's broadcast behavior.
3. **Inter-system communication pattern** — which object hands what data to which, via which mechanism (GameInstance storage / URL parameter / Subsystem call / Replicated property / etc.). Pay special attention to communication that crosses World boundaries (e.g. across `OpenLevel`).
4. **Mental simulation** — right after writing the spec, trace a hypothetical user scenario in text. Example: "user presses X → ... → result screen". When you hit a "wait, how does that get there?" blank, fill the gap in the spec.
5. **Strict Open Questions** — list every undecided item under §X.13 (or the spec-end backlog). Mark provisional values with a `TODO` comment.

## Spec-Implementation Consistency (mandatory, ADR 2026-07-03)
> spec 문서와 구현 코드는 항상 일치해야 archive/PR/온보딩 가치가 있음. 이번 세션에서 match-ui.md §7이 실제 구현(Screen Space)과 방향 다른 채 여러 commit 나감 — 원인은 UI/시각 iteration heavy 사이클에서 code만 반복 조정하고 spec 갱신을 후순위로 밀친 것.

**Rule (실시간)**: 구현 중 spec 방향 전환 발생 시 반드시 같은 세션 내에 spec 문서도 정정한다. 순서:
1. Code 변경
2. **동일 turn 또는 직후 turn에 관련 spec 문단 정정** (넘어가지 말 것)
3. 큰 방향 전환이면 (예: World Space → Screen Space) `docs/decisions.md`에 ADR-lite 남김

**대상 판단 기준**: "spec의 특정 문단이 실제 code와 반대되는 결론을 유도한다"면 방향 전환. 세부 파라미터 튜닝(예: 위치 200 → 300)은 즉시 정정 대상 아님(archive 직전 catchup으로 충분).

**세션 마지막 catchup** (`end-of-day` skill Step 4.5): 세션 종료 시점에 이번 세션 수정된 code 파일들과 관련 spec 문단을 대조. 놓친 drift 발견되면 정정 후에만 커밋 진행. 즉 **spec drift가 있는 상태로 commit이 나가지 않도록** 최후 안전망.

## PIE Smoke Test (mandatory)
After a build passes, smoke-test the new system in PIE within **5 minutes**.
- For anything involving a new GameMode / Subsystem / `OpenLevel`: launch PIE → call the trigger → walk through the flow → end. One full cycle.
- Watch Output Log for state transitions and event broadcasts. If the flow stalls anywhere, that's a spec hole — either patch the spec or land a temporary stub with a TODO marker.
- Intentional stub behavior (e.g. empty `EnemyHeroes` causing round to end instantly) is fine to leave for now — it's testing convenience, not a defect.

## Static Analysis Tools (ADR 2026-06-01)
Three complementary tools — combined coverage of formatting, general C++ traps, and UE/spec/ADR semantics.

- **`.clang-format`** — automatic formatting (4-space indent, Allman braces, pointer-left, 120 cols). Enable "Format on Save" in VS/Rider. UE generated files (`*.gen.cpp`, `*.generated.h`) auto-excluded.
- **`.clang-tidy`** — static analysis with UE-friendly whitelist (`modernize-*`, `bugprone-*`, `performance-*`, selected `readability-*`). Warnings only, no build block in v1. Runs via IDE integration.
- **`ue-cpp-reviewer` subagent** — spec coverage / UE idiom traps (Dynamic delegate, Replicated GetLifetimeReplicatedProps, UPROPERTY GC, etc.) / CLAUDE.md+ADR violations. Read-only. Invoke after `ue-cpp-implementer` finishes, before the user builds.

Areas of coverage (no overlap, no gap):
- Formatting → clang-format
- General C++ traps → clang-tidy
- UE macro semantics + Spec/ADR alignment → reviewer
- UE reflection validation → UHT (already built into UE build)

## Build Commands
```powershell
# Generate VS project files (after .Build.cs changes or new modules)
& "$env:UE_PATH\Engine\Binaries\DotNET\UnrealBuildTool\UnrealBuildTool.exe" -projectfiles -project="$PWD\FantasyManager.uproject" -game -engine -progress

# Build editor target (Development)
& "$env:UE_PATH\Engine\Build\BatchFiles\Build.bat" FantasyManagerEditor Win64 Development -project="$PWD\FantasyManager.uproject" -waitmutex
```

## Project-Specific Notes
> (Empty for now. Add gotchas, weird workarounds, or tribal knowledge here as you discover them.)

## Unreal MCP (Epic Official, UE 5.8+)
> ADR 2026-06-26. AI agent ↔ UE Editor integration via HTTP+SSE (localhost:8000/mcp).

- **UE Editor must be running** with MCP server auto-started. If MCP tool calls fail, check the editor is open + Editor Preferences > General > "Model Context Protocol" > Auto Start is enabled
- **Live Coding incompatible**: MCP does not propagate new `UFUNCTION` declarations. After adding/removing UFUNCTIONs, restart the editor (not just Live Coding rebuild)
- **Current toolset limitation (2026-06-26)**: Only `ToolsetRegistry.AgentSkillToolset` is shipped. Blueprint/UMG/Material/Actor creation tools are NOT available yet — those operations remain manual in the editor. Re-evaluate when Epic ships additional toolsets or when an unofficial MCP (e.g., `chongdashu/unreal-mcp`) is added
- **MCP Client Toolset plugin** (UE → external MCP server) is the *reverse* direction and is NOT enabled. We only need Unreal MCP (external AI → UE)
