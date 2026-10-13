# Unreal → Unity 마이그레이션 가이드

> 작성: 2026-09-08. UE 5.8 → Unity 6 전환의 단일 참조 문서.
> 결정 근거는 `docs/decisions.md`의 2026-09-08 ADR 5건 참조.
> 이 문서는 전환 진행에 따라 갱신됨(체크리스트/상태 표시).

## 0. 목적 / 범위

UE 5.8로 개발하던 **Pedigree Tactics(가제)** 를 Unity 6으로 재작업한다. 이 문서는:
- 기존 문서·데이터·알고리즘 중 **무엇을 재활용하고 무엇을 재작성**하는지 판정
- **UE → Unity 개념 매핑**
- **Unity 기준 재구현 순서**

를 한 곳에 정리한다. 기본 방침(ADR 2026-09-08 "엔진 전환"): **design은 재활용, 구현은 재작성, 알고리즘·데이터는 아카이브에서 추출.**

## 1. 요약 — 3부류

| 부류 | 판정 | 근거 |
|---|---|---|
| **design 문서** (`docs/design/`) | ✅ 거의 그대로 재활용 | 게임 디자인(규칙·수치·흐름)은 엔진 무관. UE 용어는 국소적 |
| **spec + architecture + CLAUDE.md** | 🔴 골격 재작성, 알고리즘 추출 | UE C++/GAS/UMG 구현 청사진. combat.md 6426줄에 UE 용어 1128회 |
| **데이터 스키마 · 알고리즘 · 아카이브** | 🟡 로직/스키마 재활용, 그릇만 교체 | CSV 수치·공식·상태흐름은 그대로, 로딩/저장만 Unity식 |

## 2. 대상 Unity 스택 (설치 확인됨)

- **엔진**: Unity `6000.3.23f1` (Unity 6.3)
- **렌더**: URP `17.3.0`
- **입력**: Input System `1.20.0` (신입력 — UE Enhanced Input과 개념 대응)
- **UI**: uGUI `2.0.0` (com.unity.ugui) + UI Toolkit(`com.unity.modules.uielements`) — **하이브리드**(ADR 2026-09-08)
- **네비**: AI Navigation `2.0.14` (NavMesh — v2 경로탐색용)
- **카메라**: Cinemachine `3.1.7`
- **테스트**: Test Framework `1.6.0`
- **기타**: Timeline, ProBuilder, Vector Graphics(SVG 아이콘 활용 가능), Visual Scripting
- **미설치(필요 시 추가)**: **Addressables**(비동기 자산 로딩 — UE `FStreamableManager` 대응), Newtonsoft JSON(복잡 JSON 필요 시. 기본은 내장 `JsonUtility`)

## 3. 3대 기반 결정 (확정)

각 상세·대안은 `docs/decisions.md` 2026-09-08 참조.

1. **전투 모델** = 순수 C# 결정성 모델 (GAS 폐기). 스탯=struct, 데미지=순수함수, 쿨다운/상태=sim-tick 고정 dt, 난수=자체 xorshift RNG.
2. **UI** = **하이브리드**. uGUI(매치 HUD + 폰 위 HP바) + UI Toolkit(데이터 주도 메뉴). HP바는 프리팹(빌보드, `HpBarView` 구동 — ADR 2026-09-10).
3. **정적 데이터** = CSV 원천 → JSON 런타임 → POCO + `IGameDataProvider`(v1 번들 / v2 서버 교체). ScriptableObject는 게임 로직 의존 안 함(선택적 에디터 검증용만).

## 4. 문서별 재활용 / 수정 판정

### ✅ 재활용 (design — 게임의 헌법)

| 문서 | 판정 | 손볼 곳 |
|---|---|---|
| `design/00-overview.md` | 그대로 | "엔진: Unreal Engine 5.8" 한 줄만 Unity로 |
| `design/02-systems/genetics.md` | 로직 100% | 하단 "데이터 모델(C++)" USTRUCT/UCLASS → C# POCO로 재표현(기계적) |
| `design/02-systems/combat.md` | 로직 100% | **§5.0 "매치 중 상태 = GAS"** 재작성(→순수 C#) + `FTacticSlot`/`FCombatPreset` 코드블록 C#화 |
| `design/02-systems/meta-cycle.md` | 로직 재활용 | GameMode 상속·OpenLevel 언급 → Scene 매니저로 remap |
| `design/02-systems/equipment.md`, `hero-acquisition.md` | 로직 재활용 | 엔진 언급 소수 |
| `design/02-systems/ui-style-guide.md` | 팔레트/타이포/컴포넌트 원칙 재활용 | "화면 ↔ C++ 위젯" 매핑표 재작성. 팔레트는 USS 변수로 이식 |
| `design/mockups/ui-mockup-v1.html` | **100% 그대로** | UI Toolkit(UXML/USS) 제작의 직접 기준 시안 |
| `design/assets/class-icons/*.svg` | 그대로 | Vector Graphics로 임포트 가능 |

### 🔴 재작성 (구현 종속)

| 문서 | 판정 | 비고 |
|---|---|---|
| `architecture.md` | 전면 재작성 | 모듈→asmdef / GAS→C# / GameMode·GameState→Scene 매니저 / UMG→하이브리드 / SaveGame→JSON / UDataTable→프로바이더 / Enhanced Input→Input System / AnimBP→Animator |
| `specs/combat.md`(6426줄) 외 live spec 전부 | 골격 재작성 + 알고리즘 추출 | GAS·UMG·Subsystem 스캐폴딩 폐기, §7 참조 알고리즘만 이식 |
| `specs/combat-visuals.md` | 재작성 | AnimBP/Montage → Animator |
| `specs/c2-input-ui.md` | 재작성 | Enhanced Input/CommonUI → Input System/하이브리드 UI |
| `specs/ui-reskin.md` | **폐기(무효)** | CommonUI 재스킨 작업. Unity에서 새로 |
| `specs/player-controller-bootstrap.md` | 재작성 | PlayerController/CheatManager → 입력 MB + 디버그 콘솔 |
| `specs/ui-color-palette.md` | 재작성 | UUIColorSettings/Library → USS 변수 + C# 상수 |
| `CLAUDE.md` | 전면 재작성 | UBT/Build.cs/GAS 함정/UPROPERTY/Blueprint 규약/ue-cpp-* 서브에이전트 전부 UE 전용 |

### 🟡 보존 (참조용)

- `specs/_archive/*`(11개) — **불변 히스토리 보존**. Unity 재구현 시 "UE에서 이 알고리즘이 실제 어떻게 동작했나"의 정답지. 재작성 대상 아님.
- `decisions.md` — 게임 디자인 ADR 유효. 엔진 ADR은 2026-09-08 "엔진 전환" ADR로 superseded.

## 5. UE → Unity 개념 매핑

| Unreal | Unity 6 | 난이도 |
|---|---|---|
| Module + `Build.cs` | Assembly Definition (`.asmdef`) | 쉬움 |
| `UObject` | C# class (필요 시 `ScriptableObject`) | 쉬움 |
| `AActor` / `APawn`(`AHeroPawn`) | GameObject 프리팹 + MonoBehaviour(`HeroView`) + 시뮬 POCO(`HeroCombatant`) 분리 | 중간 |
| `UGameInstanceSubsystem` ×10 (GameData/PlayerInfo/HeroCollection/Genetics/Breeding/Gacha/Recruit/DeckPreset/Season/AssetPreload) | 영속 C# 서비스(부트스트랩에서 생성·주입) + `IGameDataProvider` | 중간(개수 많음) |
| `AMatchGameMode`/`AMatchGameState`(상태머신·Tick) | Scene 매니저 MonoBehaviour + 상태머신 클래스 + 시뮬 루프 | 중간 |
| `AFantasyManagerGameModeBase`(로비) | 로비 Scene 부트스트랩 MB | 쉬움 |
| `ADeckEditGameMode`(상속) | 덱편집 Scene(매치 시뮬 재사용 + 편집 모드 플래그) | 중간 |
| `APlayerController` + `UCheatManager` | 입력 MB(Input System) + 디버그 콘솔/치트 명령 | 중간 |
| `ASpectatorPawn` | 관전 카메라(Cinemachine) | 쉬움 |
| **GAS** (ASC/AttributeSet/Ability/Effect/Tag) | **순수 C#** 스탯·효과·태그 (ADR 2026-09-08) | 🔴 최대 작업 |
| `UDataTable` + CSV import | CSV→JSON→POCO + `IGameDataProvider` | 중간 |
| `USaveGame` | JSON 직렬화 → `Application.persistentDataPath` | 쉬움 |
| UMG + CommonUI 스택 | uGUI(HUD/HP바) + UI Toolkit(메뉴) 하이브리드 + 화면 스택/라우터 | 중간 |
| Enhanced Input (IMC/IA) | Input System (`InputActionAsset`, 액션 맵) | 쉬움 |
| AnimBP + Montage | Animator Controller (+ 필요 시 Animancer) | 중간 |
| `FStreamableManager`/`TSoftObjectPtr` | Addressables(`AssetReference`) | 중간 |
| `OpenLevel` | `SceneManager.LoadScene` | 쉬움 |
| `FRandomStream` 결정성 RNG | 자체 결정성 RNG(xorshift, 시드) — `System.Random` 미사용 | 중간(결정성 핵심) |
| Native `FGameplayTag` | enum/`[Flags]`/string 상수 | 쉬움 |
| `FGuid` | `System.Guid` | 쉬움 |
| Niagara | VFX Graph / Shuriken | 중간 |
| `LogCombat`/`LogMatch` 등 로그 카테고리 | `ILogger`/커스텀 로거 + 조건부 심볼 | 쉬움 |
| clang-format / clang-tidy / ue-cpp-reviewer | `.editorconfig` + Roslyn 분석기 + (신설) C# 리뷰 에이전트 | 중간 |
| Unreal MCP | 해당 없음(폐기) | — |

## 6. 재작성 없이 "그대로 이식할 알고리즘 자산" (아카이브에서 추출)

엔진 무관 순수 로직 — C#로 그대로 옮긴다:

- 데미지 공식 `max(Attack − Defense×0.5, 1) × Crit × Variance(±10%)`, 회피율 모델
- **3계층 Utility 합산 + WeightedPick** (작전슬롯 + Role + TeamInstruction)
- 영웅 역할 3축(Position/Target/Reaction) 평가, Reaction Lock, Retreat stable zone(0.95~1.00)
- 시뮬 틱 30Hz + 도트 누적기 0.5s, 한쪽 전멸 시 즉시 종료
- 교배 `AllelePool.Merge`, 가중 발현 추첨(dominant 3 / recessive 1), 돌연변이, 세대 상한 N=4
- 가챠 천장(60 SSR / 120 rate-up 공유 카운터, 10뽑 SR보장), 영입 태그편향 + 시간역전
- 보상/승점 차등 공식(선형 + Wipe Bonus ±2, MaxPossibleScore 정규화), 시즌 보상 티어
- 11개 CSV 스키마 전체 + 잠정 수치

## 7. Unity 재구현 순서 (초안)

> overview의 MVP 순서(영웅 데이터 → 자동전투 → 비동기 PvP → 유전 → 영입)를 Unity 기반으로 재배치. 각 단계는 CLAUDE.md(Unity판) "단계마다 확인" 게이트 대상.

1. **프로젝트 기반** — asmdef 구조 / 부트스트랩(서비스 생성·주입) / 결정성 RNG / `IGameDataProvider` 골격 / JSON SaveGame 유틸
2. **정적 데이터 파이프라인** — CSV(11종) → JSON 변환기 → POCO 로드. `GameData` 파사드
3. **영웅 데이터 모델** — `HeroInfo`/`HeroGeneticInfo`/`AllelePool`/`ParentSnapshot` POCO + 컬렉션 서비스 + 저장
4. **전투 시뮬 코어** — 순수 C# 결정성(`CombatStats`/`BasicAttack`/`HeroCombatant`/틱 루프). 단위 테스트로 아카이브 결정성 재현
5. **매치 흐름** — Scene 상태머신 + 관전 카메라 + `HeroView`(GameObject) + 프리팹 HP바(uGUI, ADR 2026-09-10)
6. **3계층 AI** — 작전슬롯/역할/팀지침 utility 합산 + WeightedPick(아카이브 이식)
7. **유전 시스템** — 교배 merge/발현 추첨/세대 상한
8. **메타 UI** — UI Toolkit(로비/컬렉션/덱 편집/전투 준비/TacticEdit) + 3D 편성 필드 + 매치 HUD(uGUI). 목업·스타일가이드 이식 (spec `meta-ui.md`)
9. **획득 시스템** — 가챠/영입/브리딩 슬롯(시간 진행) + **획득 UI·재화 바**(ADR 2026-09-30) — ✅ **완료 2026-10-13** (spec `acquisition.md`, 슬라이스 A1~A4)
10. **보상/시즌/랭크포인트** — 매치 정산 + 시즌 티어

## 8. 다음 단계 / 오픈 이슈

- [ ] **`architecture.md` Unity판 재작성** (§5 매핑 기준)
- [ ] **`CLAUDE.md` Unity판 재작성** (C# 규약 / asmdef / 테스트 / 빌드 / 서브에이전트 재정의)
- [ ] `docs/design/00-overview.md` 엔진 줄 정정 (opportunistic)
- [ ] Addressables 도입 시점 결정 (자산 늘어날 때)
- [x] JSON 라이브러리: **`JsonUtility`(런타임) + Editor CSV→JSON 변환기** 결정 (ADR 2026-09-14). Newtonsoft는 v2 `ServerJsonProvider` 경계로 유보
- [ ] C# 정적분석/리뷰 에이전트(ue-cpp-* 대체) 정의
- [ ] Scene 구성: Lobby / Match / DeckEdit (UE의 `_Default` 레벨 대응)

## 9. 상태

- **2026-09-08**: 3대 결정 확정 + ADR 5건 + 이 문서 작성. 다음 = `architecture.md`·`CLAUDE.md` 재작성(사용자 검토 후).
