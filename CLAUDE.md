# CLAUDE.md

> Operating rules for the Unity project. Migrated from the Unreal Engine version on 2026-09-08 — see `docs/migration/unreal-to-unity.md` for the reuse/rewrite map and the UE→Unity concept mapping. Trim sections as you discover what you don't need; add to "Architecture Decisions" as you decide things.

## Project
- **Engine**: Unity 6 (`6000.3.23f1`), URP `17.3`
- **IDE**: Visual Studio Community 2026 (Rider also supported)
- **Primary language**: C# (systems, gameplay, UI logic). No visual-scripting for gameplay.
- **Platform**: Windows (PC) first, mobile (iOS/Android) after core validation. Design UI/input mobile-friendly from the start.
- **Source control**: Git + Git LFS (binary art via LFS — see `.gitattributes`)
- **CLAUDE.md is English-only**. Write all CLAUDE.md content (rules, sections, examples) in English. Korean is fine in chat responses, code comments, commit messages, and docs/specs content — but CLAUDE.md itself is the project's English single source of truth. If you find Korean text in CLAUDE.md, translate it to English on next touch.

## Workflow Preferences
- **Check in at each phase — don't chain a multi-step task to completion.** Approving a plan or answering a question authorizes the *approach*, not unattended execution of every downstream step. Stop for my review at each major phase boundary. In particular: **after writing or updating a spec/design doc, stop and let me read it before writing any code** — continue only on my explicit GO. Same gate before Player builds and other expensive/irreversible steps. Plan approval is never blanket approval to run spec → implement → review → test in one shot. (2026-07-09)
- **Show me a diff before applying** any change to more than one file.
- **Ask before modifying**: `Packages/manifest.json`, `ProjectSettings/*.asset` (esp. `ProjectSettings.asset`, `EditorBuildSettings.asset`, `TagManager.asset`, input settings), any `*.asmdef`, `.gitignore`, `.gitattributes`.
- **Never run** `git commit`, `git push`, or `git reset --hard` directly — use the `git-commit` skill, which waits for my approval.
- **Never offer to `git push`** — I handle push manually. After a commit succeeds, just confirm the commit and stop. Don't ask "push 진행할까요?" or similar. (2026-06-10)
- **For git commits**, use the `git-commit` skill.
- **Never trigger Player builds** (standalone `.exe`/APK) without asking — they are slow. Note: C# **compiles automatically in the open Editor on save** (seconds), so iteration does not need a manual build. The expensive/gated operations are Player builds, large asset reimports, and destructive Editor ops.
- **For substantial C# implementation from a written spec**, delegate to the `unity-csharp-implementer` subagent (created 2026-09-11; the old `ue-cpp-implementer`/`ue-cpp-reviewer` agents were UE-specific and removed 2026-11-30). For trivial one-file edits, implement inline.
- **After implementation**, verify against the spec with the `unity-csharp-reviewer` subagent (created 2026-09-11) — read-only, reports Unity idiom traps / spec coverage / CLAUDE.md+ADR violations — **before** Play Mode testing. Skip only for trivial one-file edits.
- **After implement + review — auto-run headless CLI verification (2026-09-18, validated)**: run the compile/reimport/EditMode step **myself via Unity batchmode CLI, without asking** — but **only when no Unity Editor is running**. Detect by executable path: `Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object { $_.ExecutablePath -like '*\Editor\Unity.exe' }` (any match = Editor open → don't run). **Do NOT use `Get-Process Unity`** — the Microsoft Store Unity Hub spawns a `unity.exe serve` helper that matches by name and falsely reports an open Editor; keeping Hub open is fine (2026-11-09). A batchmode `No valid Unity Editor license` (exit 198) means the Hub sign-in/license lapsed → ask me to sign in to Hub. **Do NOT gate on `Temp/UnityLockfile`** — batchmode leaves a *stale* lockfile after it exits, so the lockfile is an unreliable signal. `$env:UNITY_PATH` is set (`…\6000.3.23f1\Editor\Unity.exe`). Run in **background** (batchmode domain reload + import is slow — minutes):
  - **Write logs and results under `Logs/cli/`, never `Temp/`** — Unity wipes `Temp/` on every launch, so a result written there vanishes (or is never kept) and the next run deletes the previous log (2026-10-22). `Logs/` is git-ignored and survives launches.
  - If CSV/`ConstantTable` changed → reimport first: `& $env:UNITY_PATH -batchmode -nographics -quit -projectPath . -executeMethod FantasyManager.Editor.CsvToJsonImporter.ConvertAll -logFile Logs/cli/import.log`
  - EditMode: `& $env:UNITY_PATH -batchmode -nographics -runTests -projectPath . -testPlatform EditMode -testResults "<abs>/Logs/cli/editmode-results.xml" -logFile Logs/cli/editmode-run.log` — this **also compiles**, so compile errors surface here. Pass an **absolute** `-testResults` path. One class only: add `-testFilter <Namespace.ClassName>`.
  - **Pass/fail signal = the process exit code + the log line `Exiting with code N`** (0 = pass). With the results path outside `Temp/`, the `-testResults` XML is written reliably — read `//test-case[@result="Failed"]` for the failing test names and messages (the log itself does not name failing tests).
  - Fix trivial errors (missing using, signature drift, serialization rename) and re-run; report pass/fail. **Stop and ask** if an error needs a design decision (architecture change, API rename, scope change) rather than a mechanical fix.
  - **If a Unity Editor is running**: the CLI can't run (project lock) — ask me to close it (then I run), or to run it in Test Runner and report. **Never force-kill the Editor.**
  - **Batchmode leaves a stale `Temp/UnityLockfile`** on exit. Per "never touch `Temp/`", leave it; Unity auto-recovers (a "another instance" prompt the user clicks through) on next Editor open. Just mention it after an auto-run.
  - **No Unity Editor MCP** exists → live control of an open Editor is impossible; batchmode is the only automation path. **Play Mode smoke stays manual** (my step).
  This compile-and-test loop is the one explicit exception to the phase-gate above — post-implement/review only, and easily reversible.
- When unsure between **plain C# vs MonoBehaviour vs ScriptableObject**, or **uGUI vs UI Toolkit**, ask me.
- Before implementing any system, check that system's `docs/design/02-systems/{name}.md` for unresolved `Open Questions` and ask me to decide them first.
- After any significant decision in conversation (architecture choice, package/library selection, scope cut, rejected alternative, deliberate trade-off), proactively propose an ADR-lite entry for `docs/decisions.md` immediately — do not wait for end-of-day. Skip for trivial details (variable names, formatting, obvious best practices).
- **Rule migration policy**: when a new convention is added (in CLAUDE.md or via an ADR), existing code is migrated **opportunistically** — touch when the file is next modified. Force a full migration only when (a) compilation breaks, or (b) I explicitly request it as a separate task.
- **Recommending new Unity tech — explain trade-offs first**: When recommending a new Unity technology or package (Addressables, UI Toolkit, DOTS/ECS, Netcode for GameObjects, Unity Behavior, Cinemachine, Timeline, Muse, Sentis, etc.), always present the following **before I decide**:
  - (a) **Why recommend it** — how it fits our game
  - (b) **Benefits** — both learning value and game-development value
  - (c) **Costs / drawbacks** — learning curve, performance, complexity, debugging burden, mobile compatibility, package maturity, etc.
  - (d) **Fit assessment** — whether we actually need it, versus a custom implementation
  I am actively interested in learning new Unity tech, so weigh learning value as a factor too. Never recommend with just "this is good, let's use it." This also applies when I propose a tech myself — give the same balanced assessment so I don't regret it later.
- **Subagent model selection** (2026-09-17): agent definitions (`.claude/agents/*.md`) default to `sonnet` for spec-driven implementation and review (well-scoped, cost-efficient). Escalate a specific run to Opus (pass the `model` override) when the task is **judgment-dense, not merely large**: determinism/correctness-critical code (combat sim, `CombatRng`, v2 server re-sim, save migration), novel architecture with no existing pattern to copy, ambiguous/under-specified work, wide cross-cutting refactors, or tricky algorithm edge cases (genetics expression, breeding merge, weighted pick). **Raw code volume/complexity alone is NOT a trigger** — a large but tightly-specified mechanical task stays on Sonnet. The main session **proposes the model at each phase's GO; I approve**. Reviews always run in an **isolated reviewer subagent** (keeps main context lean) with the model chosen by the same risk test — Opus for determinism/architecture-critical reviews. **Model generation (updated 2026-09-29, ADR)**: the `sonnet`/`opus` aliases resolve to the current generation — default **Sonnet 5.5** (`claude-sonnet-5-5`, $2/$10 per MTok), escalation target **Opus 5.5** (`claude-opus-5-5`, $4/$20 — supersedes the Opus 4.8 generation; 5.5 is newer *and* cheaper). The keep-Sonnet-default / escalate-to-Opus structure is unchanged: Opus 5.5 is still ~2× Sonnet 5.5's price, so a tightly-specified mechanical task stays on Sonnet. Note Opus 5.5's default effort is `medium` (one level below prior Opus `high`) — raise effort/thinking for determinism/correctness-critical runs (combat sim, `CombatRng`, save migration). **Main session model = per phase (2026-12-01)**: use **Opus 5.5** for design discussion, spec/ADR writing, tricky debugging, and determinism/architecture judgment; switch to **Sonnet 5.5** (app model picker) for routine work — commits (`git-commit`), `end-of-day`, small doc edits, applying smoke-test feedback, simple Q&A. Token *volume* is driven mostly by context length (long sessions re-send the whole history + this file every turn) and subagent spawns, not by model — so also start a fresh session at phase boundaries.

## Critical Don'ts (Unity common pitfalls)
- Never call `GameObject.Find`, `FindObjectsByType`, `Resources.Load`, or `GetComponent` inside `Update` / hot paths — cache in `Awake`/`Start`.
- **Never use `UnityEngine.Random` or `System.Random` in the deterministic combat sim** — all match randomness goes through the seeded `CombatRng` (ADR 2026-09-08). Determinism is required for PvP re-simulation/verification.
- Never hard-reference large assets (mesh, texture, audio, VFX) in commonly-loaded types — use Addressables `AssetReference`; preload frequently-used assets ahead of time.
- Never run gameplay/combat logic in a MonoBehaviour `Update` when it belongs in the deterministic fixed sim tick.
- Never block on synchronous asset loads (`Resources.Load`, `Addressables…WaitForCompletion()`) for non-trivial assets.
- **Never subscribe to a C# event / `UnityEvent` without a matched unsubscribe** — leaks, and recycled UI silently stops responding (Unity heir of the 2026-07-24 UE delegate-lifecycle bug). See UI Conventions.
- Never hand-edit or delete `.meta` files, and never touch anything under `Library/` / `Temp/`.
- Avoid `async void` except for top-level event handlers; avoid per-frame allocations (LINQ, boxing, closures in hot paths).

## C# Conventions
- **Naming**: PascalCase for types/methods/properties/consts; camelCase for locals/params; `_camelCase` for private fields. Expose to the Inspector via `[SerializeField] private T _field;` — do **not** use `public` fields for serialization.
- **Type choice**: prefer plain C# (POCO) for logic, data, and the combat sim (deterministic, unit-testable). Use `MonoBehaviour` only when you need scene presence / Unity lifecycle. Use `ScriptableObject` for editor-authored config — but game data flows through `IGameDataProvider`, not SO-coupled game logic (ADR 2026-09-08).
- **Namespaces**: root `FantasyManager` + per-domain sub (`FantasyManager.Combat`, `.Genetics`, `.Data`, `.Meta`, `.UI`).
- **Assemblies**: one `.asmdef` per domain module for compile isolation + testability. Editor-only code lives under an `Editor/` folder or a dedicated Editor asmdef.
- **Determinism**: every match random goes through the seeded `CombatRng` (xorshift, seeded from `MatchSeed`). Never `UnityEngine.Random` / `System.Random` in the sim.
- **Async asset loading by default**: prefer Addressables async loads over `Resources.Load` / sync loads for any non-trivial asset. Sync load only for (a) tiny data, (b) editor-only utilities, (c) fallback after async failure (with a warning). Preload frequently-used assets (match prep, scene transition, splash).
- **Events**: subscribe and unsubscribe in a **matched lifecycle pair** (`OnEnable` ↔ `OnDisable`). Do `-=` then `+=` (idempotent) so an unbalanced path can neither double-bind nor leave a stale handler.
- **Logging**: use a project logger wrapper with categories (e.g. `Log.Combat(...)`, `Log.Match(...)`) — never raw `Debug.Log` spam in committed code. Gate verbose logs behind conditional compilation.
- **Serialization / DTOs**: JSON DTOs are `[Serializable]` POCOs kept engine-agnostic (avoid `UnityEngine` types in the data model). Use `[FormerlySerializedAs]` when renaming a serialized field to avoid data loss.
- **Unity null**: remember Unity overloads `==` for destroyed objects — check `obj != null` (or `obj` truthiness) for `UnityEngine.Object`, not `is null`.
- **Enums**: group by domain in one per-domain file (e.g. `Genetics/GeneticsEnums.cs`) rather than one file per enum; inline a small enum into its owning type only when tightly coupled.

## UI Conventions (uGUI + UI Toolkit hybrid, ADR 2026-09-08)
- **Split**: **uGUI** for the match HUD + world-space HP bars (world-space strength); **UI Toolkit** (UXML/USS) for data-driven menus (collection, deck-building, gacha, recruit, breeding, currency bar). HP bars are authored as a **prefab** (World Space Canvas, billboarded); a C# `HpBarView` drives fill/position/lifecycle.
- **Logic in C#, layout in the layout layer**: UI logic goes in C# controllers (`*Controller` / `*View`). Layout is UXML/USS (authored as text — Claude writes these) or uGUI prefabs. Keep visual-only concerns (animations, hover/focus) in the layout layer.
- **Style source**: USS variables mirror `docs/design/02-systems/ui-style-guide.md` (palette, typography). One source of truth for colors.
- **Binding = matched lifecycle pair** (heir of the 2026-07-24 recycled-widget bug): bind and unbind in the **same** pair — `OnEnable` ↔ `OnDisable` for MonoBehaviour, `AttachToPanel` ↔ `DetachFromPanel` (or controller construct/dispose) for UI Toolkit. Always `-=` then `+=`. Never bind once in a construct-time callback but unbind on every teardown — pooled/reused panels then silently stop responding.
- **Naming**: `*.uxml` / `*.uss` named by screen; controller classes `<Screen>Controller`; uGUI views `<Widget>View`.
- **Prefab build sheets (uGUI Editor authoring)**: I can't author `.prefab`/scene GameObjects in the Editor (no Editor MCP), so when a uGUI prefab or scene hierarchy needs authoring I hand off a **build sheet** for the user to replicate: the full GameObject hierarchy tree plus per-node components with concrete values — RectTransform (anchor/pivot/anchoredPosition/sizeDelta), Image (sprite/color/type/fillMethod), TMP text (font/size/color/alignment), layout groups (padding/spacing/alignment). Mark nodes the controller references so the user wires them into `[SerializeField]` slots — Unity binds by **Inspector reference (drag), not by name** (unlike UE `BindWidget`), so node names are for clarity only. Precedent: the hierarchy trees in `docs/specs/ui-reskin.md` §12–18 (UE-era — adapt UMG terms → uGUI). (UI Toolkit UXML/USS needs no build sheet — I write those files directly.) Tree children are **components on the same GameObject** unless marked as child objects — label each node "GameObject / component". Include position values; HUD node names use `Txt_*` / `Btn_*`.

## Folder Structure
```
/Assets/
  _Project/
    Scripts/
      Data/        POCO models (hero model incl.) + JSON DTOs + IGameDataProvider + IHeroCollection + SaveData — lowest, no deps (asmdef)
      Core/        service registry, SaveService, logger, data provider — infra only, no domain refs, refs Data (asmdef)
      Hero/        hero runtime collection service (HeroCollection, HeroFactory) — refs Data+Core (asmdef)
      Combat/      deterministic sim: CombatRng, stats, attack, effects, AI (asmdef)
      Genetics/    breeding, expression (asmdef)
      Meta/        gacha, recruit, breeding slots, deck, season (asmdef)
      UI/          uGUI HUD + UI Toolkit menus (asmdef)
      App/         composition root — bootstrap creates+injects services; refs Core+all domains (asmdef, top of graph)
      Editor/      editor tools, CSV→JSON importer (Editor asmdef)
    Data/          CSV (human-edited source)  →  generated JSON in StreamingAssets/
    Art/           models, textures, materials, animations
    UI/            UXML, USS, fonts, icons
    Audio/
    Scenes/        Lobby, Match, DeckEdit
    Tests/         EditMode + PlayMode (Test Framework asmdef)
  Settings/        URP pipeline assets
  StreamingAssets/ baked gamedata JSON (v1 data source)
```
> Starting layout — evolve as needed. Keep our code/assets under `_Project/` separate from imported store packages.

## Architecture Decisions (decided so far)
- **Input**: Unity Input System (`InputActionAsset`), not legacy Input Manager.
- **App framework**: Scene managers + persistent C# services created/injected at bootstrap (no GameMode/GameState/PlayerController — those UE concepts map to a scene-scoped manager + services). Scenes: Lobby / Match / DeckEdit.
- **Combat**: pure C# deterministic model — no GAS, no third-party ability package (ADR 2026-09-08).
- **UI**: uGUI (match HUD + HP bars) + UI Toolkit (data menus) hybrid (ADR 2026-09-08).
- **Static data**: CSV → JSON → POCO behind `IGameDataProvider` (v1 bundled JSON / v2 server JSON) (ADR 2026-09-08).
- **Save/persistence**: JSON to `Application.persistentDataPath` (single slot v1).
- **Determinism**: custom seeded RNG (`CombatRng`, xorshift128) — owned by `Combat`, part of the client+server shared-sim contract (NOT a shared Core util). Server-authoritative logic (breeding/gacha) does not use it (ADR 2026-09-11).
- **Assembly layering**: `Data` is lowest (POCO/DTO/`IGameDataProvider`/`SaveData`, no deps); `Core` refs `Data`; domains ref `Data`+`Core` (ADR 2026-09-11).
- **Composition root**: `App` asmdef (top of graph) owns bootstrap — creates/injects services, refs Core+all domains. `Core` stays infra-only (no domain refs); domain services live in domain asmdefs; the locator (`GameServices`) holds interfaces, `Register` opened to App via `InternalsVisibleTo` (ADR 2026-09-16).
- **Pathfinding**: sim-internal grid A*, no NavMesh. Map data = prefab-authored → exported JSON; with `EnemyDeckTable.json`, these are the editor-generated exceptions to CSV→JSON, guarded by a validation result file + commit hook + pre-build check. A failed map load aborts the match (no open-map fallback) (ADR 2026-11-27).
- **Client/server split**: 3 tiers — client-only (UI) / shared deterministic sim (combat) / server-authoritative (breeding, gacha, economy). v1 runs server-auth logic client-side but designs it as server-authoritative; formal asmdef split is v2 (ADR 2026-09-11).

> Add to this section as you make architectural decisions. One line each. Detail goes in `docs/architecture.md` and `docs/decisions.md`.

## When Generating C#
- New `.asmdef` → set assembly references; put editor-only code behind an Editor asmdef/folder. Remind me if a new assembly reference is needed.
- New `[SerializeField]` / serialized field → the value persists in the scene/prefab/asset; renaming a serialized field loses its data unless you add `[FormerlySerializedAs("old")]`.
- A new `MonoBehaviour` only runs if it is on a GameObject in a loaded scene (or added at runtime) — remind me to place it.
- A new Scene that must load in a Player build has to be added to Build Settings — remind me.
- Prefer POCO + a unit test over a MonoBehaviour whenever the logic is engine-independent (especially the combat sim).

## Documentation Locations
- **Game design** (start here for "what should we build"): `docs/design/00-overview.md`
- System-specific design: `docs/design/02-systems/{name}.md`
- **Migration map** (UE → Unity reuse/rewrite + concept mapping): `docs/migration/unreal-to-unity.md`
- **Tech architecture** (start here for "how is it built"): `docs/architecture.md` *(being rewritten for Unity)*
- Decision log (why we chose X over Y): `docs/decisions.md`
- Current progress and next steps: `docs/progress.md`
- Implementation specs: `docs/specs/{name}.md` *(UE-era specs are being rewritten; `docs/specs/_archive/` is immutable reference)*
- **Read at session start**: `docs/progress.md` and `docs/design/00-overview.md`

## Release Stages
> Three-stage release plan. Use these labels consistently in all specs, ADRs, and design docs.

- **MVP (v1) — First playable prototype (closed 2026-11-26, ADR)** — leftover items are tagged in `docs/progress.md`.
  - Closed test (developers + a few internal beta testers)
  - Single machine / Play Mode / no networking infra
  - All v2 infra is stubbed: matchmaking server, dedicated server, HTTP backend, defender-setup persistence
  - 5 classes (Warrior/Rogue/Archer/Mage/Healer), 3 characters (Warrior/Archer/Mage)
  - **Code-based utility AI** (3-tier sum: tactic slots + hero role + team instructions). No visual AI graph in MVP.
  - Simple straight-line movement (no NavMesh)
  - Gacha / breeding / league = code stubs, no production polish
  - Goal: progress.md first-playable-prototype milestone
- **v2 — First public release (current)**
  - Matchmaking server + HTTP backend live (replaces v1 stubs); static data served from backend (`ServerJsonProvider`)
  - Server-side result verification (clients simulate, server re-simulates with the same seed)
  - Gameplay surface complete: Rogue / Healer characters added, UI polished, season system live
  - **Data-driven AI graph for hero AI** — the v1 code evaluator is refactored behind a data-driven graph (Unity Behavior package or a custom graph), per-role assets, data swap without code changes. Evaluate Unity Behavior vs custom at that time (trade-offs-first rule).
  - **Grid A* pathfinding inside the sim** (pure C#, `Combat`) — obstacle-aware movement replaces straight-line; NavMesh (`com.unity.ai.navigation`) is NOT used (server re-sim determinism, ADR 2026-11-27). Basic flat obstacles, 2 maps (scene-authored prefabs → exported `MapTable.json`). Per-hero waypoints (max 2). Re-evaluate NavMesh at v3+ height terrain.
  - **Enemy decks = full deck snapshots** (`EnemyDeckTable.json`: `HeroInfo` incl. genetics + lineup incl. personal tactics/waypoints), the same format v2 defender decks will use; `EnemyPresetTable.csv` is retired (ADR 2026-11-27).
  - Gacha / league live with backend persistence
- **v3+ — Live operations expansion**
  - Terrain diversity (height, line-of-sight blockers, corridors, 3–5 maps)
  - Class promotion (Tier 2 / Tier 3)
  - Hero allele-strength utility weighting
  - Hit-rate + evade-rate combined formula (currently evade-only)
  - Per-class damage variance differentiation

> When writing current-stage content and a later-stage item surfaces, place it in the spec's backlog section with the appropriate stage label. Body stays light, backlog gets the details.

## Documentation Conventions
- **v2 expansion backlog**: each `docs/specs/{name}.md` ends with a standalone backlog section for v2-only items. When a v2-only item surfaces while writing v1 content, reference it briefly from the body and put the details in the backlog. Discoverability first, body stays light. Promote to a global `docs/v2-backlog.md` index only when spec count grows ≥ 5.

## Spec Writing Checklist (mandatory)
> Apply when writing every `docs/specs/{name}.md`. Skipping these causes hidden holes that surface only at Play-Mode time — wasted debug cycles.

1. **Lifecycle diagram** — when objects in this system are created / destroyed / handed off. Especially: **Scene boundaries (`SceneManager.LoadScene`), service lifetime, scene-manager ↔ GameObject relationships**.
2. **Event inventory** — every publish site, every subscriber, and whether **all call paths fire it consistently**. If a function is reached via multiple paths (normal + cheat + exception), spell out each path's event behavior.
3. **Inter-system communication pattern** — which object hands what data to which, via which mechanism (persistent service, scene-load parameters, static provider, C# event). Pay special attention to communication that crosses scene loads.
4. **Mental simulation** — right after writing the spec, trace a hypothetical user scenario in text ("user presses X → … → result screen"). When you hit a "wait, how does that get there?" blank, fill the gap in the spec.
5. **Strict Open Questions** — list every undecided item under a §X.13 (or spec-end backlog). Tag each item's status: `❗` = blocking (must decide this phase), `⏸` = deferred (safe to park — always pair with a "decide-by" trigger/stage), `✅` = confirmed. Lead the section by stating whether anything blocks (e.g. "Blocking this phase: none"). Do **not** use bare `- [ ]` checkboxes for parked items — they read as "do this now" and get confused with real blocking decisions. Mark provisional values with a `TODO` comment.
6. **Boundaries & timing** (2026-11-13) — for every state that starts/ends (a timer, a phase, a retreat, a buff): state the exact point inside the tick where it starts, is checked, and ends, and from which tick the hero behaves normally again. For every formula: its floor/ceiling and what happens at the edge (e.g. a value already below the floor). For every parsed/optional input: empty vs invalid vs unknown behavior, per caller. List intentional exceptions explicitly (e.g. "these sites deliberately keep the old check"). Team-tactics stage 1 left 4 of these silent and the implementer had to guess.

## Spec–Implementation Consistency (mandatory, adapted from ADR 2026-07-03)
> Spec docs and implementation code must stay in sync, or the archive/PR/onboarding value is lost. In the UE project, a UI spec drifted from the actual implementation across several commits because the code was iterated repeatedly while the spec update was deprioritized. Same risk applies in Unity.

**Rule — spec first (2026-11-13)**: when implementation hits a spec **gap** (the spec is silent), **conflict** (two spec paragraphs disagree), or **error** (the spec's rule is wrong), or wants to change direction:
1. **Propose the spec correction to me first** (the paragraph + the new wording) and wait for my OK.
2. Correct the spec doc.
3. Then change the code.
4. If it is a large direction change, add an ADR-lite entry to `docs/decisions.md`.

After-the-fact spec correction (code first) is allowed **only** for internal representation details that change no observable behavior (e.g. a sentinel value, a helper split) — and even then list them separately in the report. Anything that changes a game rule, a timing, a formula, a default, or an error-handling behavior goes through steps 1–3. Precedent: team-tactics stage 1 (2026-11-13) — 9 spec deviations were decided inside code by the implementer and the spec was patched afterwards; several were game rules I never approved.

**Subagent delegation**: tell `unity-csharp-implementer` that a spec gap/conflict/error is **not** to be resolved in code — it returns those items as a question list (with its recommended answer) and skips or stubs them; the main session gets my answers, fixes the spec, then resumes the implementer.

**Scope test**: it is a "direction change" if a specific spec paragraph now leads to the opposite conclusion from the actual code. Fine parameter tuning (e.g. a position value 200 → 300) is not an immediate-correction target (an end-of-session catch-up is enough).

**End-of-session catch-up** (`end-of-day` skill): at session end, diff the code files changed this session against their related spec paragraphs. If drift is found, correct it **before** committing — the last safety net so a commit never ships with spec drift.

## Play Mode Smoke Test (mandatory)
After the code compiles and EditMode tests pass, smoke-test the new system in Play Mode within **5 minutes**.
- For anything involving a new Scene / service / scene load: enter Play Mode → trigger the entry point → walk through the flow → end. One full cycle.
- Watch the Console for state transitions and event fires. If the flow stalls anywhere, that is a spec hole — either patch the spec or land a temporary stub with a `TODO` marker.
- Intentional stub behavior (e.g. empty enemy list ending a round instantly) is fine to leave — it's testing convenience, not a defect.

## Static Analysis & Code Quality
Complementary tools — formatting, general C# traps, and Unity/spec/ADR semantics.

- **`.editorconfig`** — formatting + analyzer severities (4-space indent, etc.). Enable "Format on Save" in VS/Rider.
- **Roslyn analyzers** — `Microsoft.Unity.Analyzers` (Unity-specific traps: allocations in `Update`, `CompareTag` over `==`, empty Unity messages, incorrect lifecycle) plus the built-in .NET analyzers. Warnings only, no build block in v1.
- **`unity-csharp-reviewer` subagent** (created 2026-09-11) — spec coverage / Unity idiom traps (event-lifecycle leaks, serialization/`FormerlySerializedAs`, determinism RNG, `Update` hot-path, world-vs-screen UI) / CLAUDE.md+ADR violations. Read-only.

Coverage areas: formatting → editorconfig; general C# traps → Roslyn/Unity analyzers; Unity semantics + spec/ADR alignment → reviewer; compilation/type validity → the C# compiler (replaces UE's UHT gate).

## Build Commands
```powershell
# C# compiles automatically in the open Editor on save — no manual build for iteration.

# Run EditMode tests headless (CLI). Set $env:UNITY_PATH to the editor exe, e.g.
#   "C:\Program Files\Unity\Hub\Editor\6000.3.23f1\Editor\Unity.exe"
& "$env:UNITY_PATH" -batchmode -runTests -projectPath "$PWD" `
    -testPlatform EditMode -testResults "$PWD\Temp\editmode-results.xml" -logFile -

# PlayMode tests: -testPlatform PlayMode

# Player build (expensive, ask first): batchmode + an -executeMethod that calls BuildPipeline.BuildPlayer.
# & "$env:UNITY_PATH" -batchmode -quit -projectPath "$PWD" -buildTarget Win64 -executeMethod BuildTool.BuildWindows -logFile -
```

## Project-Specific Notes
> Gotchas / workarounds / tribal knowledge.
- **Git push (SSH)**: remote is `git@github.com:ddongsang/FantasyManager_Unity.git`, default branch `master`. Auth uses the ed25519 key `~/.ssh/SangHoonDesktop` — **no passphrase** (regenerated 2026-11-05 after a machine compromise + reformat; the old key was revoked on GitHub). No passphrase ⇒ **no ssh-agent, no Pageant** needed — plain `git push` (incl. git-lfs's extra SSH connections) just works. `~/.ssh/config` maps github.com → this key (`IdentitiesOnly yes`); `known_hosts` holds the verified GitHub ed25519 (`SHA256:+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU`); repo `core.sshCommand` = `C:/Windows/System32/OpenSSH/ssh.exe` (survives in `.git/config`). ⚠️ For `ssh-keyscan` use **Windows OpenSSH** (`C:\Windows\System32\OpenSSH\ssh-keyscan.exe`, 9.5p2+) — Git's bundled older one fails the modern KEX (`sntrup761x25519`); the real `ssh.exe` is fine. Re-create on a fresh machine: `ssh-keygen -t ed25519 -C <email> -f ~/.ssh/SangHoonDesktop -N ""` → add `.pub` at github.com/settings/ssh/new → write `~/.ssh/config` → add github to `known_hosts`.
- **Sourcetree (SSH)**: Tools → Options → General → **SSH Client = OpenSSH**. With the passphrase-less key it reads `~/.ssh/config` directly — **no Pageant, no `.ppk`, no PuTTY host-key cache, no ssh-agent service**. (History, now moot: the old *passphrase* key forced an ssh-agent, and enabling the Windows `ssh-agent` service made Sourcetree fail to launch / pushes hang on a hidden plink host-key prompt — all avoided by the passphrase-less key + OpenSSH mode.)
- **Area-specific gotchas live in `.claude/rules/`** (`ui-toolkit.md`, `tests.md`, `editor-authoring.md`) — path-scoped, so each loads only when working on matching files (UXML `--` / USS selector traps moved there 2026-11-19). Put a new gotcha that only matters for one area there, not in this file.
- **Design cross-check before UI specs**: before writing/implementing a UI spec that has a UE-era counterpart, list the UE spec's confirmed decisions (`docs/specs/match-ui.md` §12–§14, `docs/specs/meta-cycle.md`) item by item and mark each kept / changed (with user OK). S4 had 6 silent divergences found only at Play Mode.
- **No Unity Editor MCP** is configured — Editor asset operations are manual. Most of our work is code/text (C#, UXML, USS, CSV, JSON) authored directly, which keeps manual Editor work minimal by design.
