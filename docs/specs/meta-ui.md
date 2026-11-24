# 메타 UI (로비 · 컬렉션 · 덱 편집 · 전투 준비 · 30초 전술 편집) — 구현 명세 [Unity]

> 작성: 2026-09-30 (초안 v2 — 3D 편성 필드 방향 반영) · migration §7 **8단계**
> 의존 design: `docs/design/02-systems/meta-cycle.md`(로비/컬렉션/덱빌딩) · `match-ui.md`(FormationTacticSetup 3모드) · `ui-style-guide.md`(비주얼 SSOT) · `genetics.md` §10(가계도)
> 의존 spec(Unity): `match-flow.md`(매치 상태머신/`MatchAssembler`/`MatchHud`/`SimWorld`) · `combat-ai.md`(작전 슬롯/역할 3축) · `team-tactics.md`(팀 전술 2칸) · `hero-data-model.md`(`HeroInfo`/`IHeroCollection`)
> 참조(UE 아카이브, 결정 재사용): `meta-cycle.md`(UE) §2~§7 · `ui-reskin.md` · 목업 `docs/design/mockups/ui-mockup-v1.html`
> 의존 ADR: 2026-09-08 uGUI+UITK 하이브리드 · 2026-09-16 App 컴포지션 루트 · **2026-09-30 ×3(신규)**: 8단계 범위 / UITK 단일 UIDocument+ScreenStack / 편성 필드 = 로비 임시 무대 + 실제 맵

---

## 0. 범위 (Scope)

### ✅ 포함 (8단계 = 한 사이클, 구현은 §14 슬라이스 단위 게이트)
1. **UI Toolkit 기반** — 테마 USS(스타일가이드 토큰), `ScreenStack`(push/pop + 모달 레이어), 화면 컨트롤러 베이스, 공용 확인 팝업, `UiScreenCatalog`.
2. **Lobby Scene 신규** + **Scene 전환 서비스**(`SceneFlow`) + **Lobby → Match 핸드오프**(`MatchRequest`) + **MatchEnd → Lobby 복귀**.
3. **로비 화면** — 하단 메인 메뉴(컬렉션 / 덱 편집 / **매치 시작**) + 9단계 버튼 자리(가챠/영입/브리딩 = 비활성).
4. **컬렉션 뷰** — 카드 그리드(가상화) + 필터(클래스/등급) + 정렬(획득순/등급/세대). `HeroInfo.AcquiredAtTicks` 신규.
5. **영웅 상세** — 데이터 카드(스탯/클래스/세대/인자 풀/직계 부모). **표시 전용**.
6. **덱 프리셋** — 라인업 5명 + 배치 좌표(2D) + 역할 3축 + 작전 8슬롯 + 팀 전술 2칸(기동·운영), **3슬롯 탭**(`SaveData` 영속).
7. **3D 편성 필드**(공용 컴포넌트) — 바닥 평면 위 영웅 드래그 배치. **로비 편성 무대**(임시 평지, 로딩 0)와 **Match 실제 맵** 양쪽에서 동일 코드.
8. **포메이션 화면 1개, 3모드**(style-guide §8) — **DeckEdit**(로비 무대) / **Setup**(Match 실제 맵, 전투 직전) / **TacticEdit**(Match, 라운드 사이 30초, 배치 잠금).
9. **매치 측 정리** — `Formation` 상태 신설, TacticEdit 실구현(자동 stub 대체), `MatchHud` UI asmdef 이관 + "로비로" 버튼.

### ❌ 범위 밖
- **가챠 / 영입 / 브리딩 화면 / 재화 바** → **9단계**(백엔드와 함께, ADR 2026-09-30). 로비에는 버튼 자리만(비활성 + "준비 중").
- 보상/승점/시즌 → 10단계. MatchEnd는 누적 HP 표시만 유지.
- 지형(높이/장애물) → v3. 이번엔 **높이 보정 seam만**(§7.5). 벽/절벽 위치 보정 → v2 NavMesh(⏸).
- 캐릭터 아트/클래스 아이콘/초상 → placeholder(캡슐 + 클래스색, UI는 빈 박스).
- 동기 PvP 밴픽 / 20 로스터 / 상대 전술 표시 → v2.

---

## 1. 아키텍처 & 어셈블리

### 1.1 코드 배치
| 어셈블리 | 추가/변경 | 비고 |
|---|---|---|
| **Data** | `DeckPresetData` / `LineupEntryData` / `TacticSlotData`(DTO) · `MatchRequest` · `IDeckPresets` · `SaveData` 필드 2개 · `HeroInfo.AcquiredAtTicks` | 엔진 무관 `[Serializable]` POCO. Combat enum은 **문자열로** 보관(Data→Combat 참조 금지, `EnemyPresetData` 선례) |
| **Core** | `SceneFlow` · `GameServices.Register` 확장 | 인프라만(도메인 무참조 유지) |
| **Hero** | `HeroCollection.Add`에서 `AcquiredAtTicks` 스탬프 · `GetAll()` 결정적 정렬 | §3.4 |
| **Meta** | `DeckPresetService : IDeckPresets` · `LineupDefaults` · `PlayerZone`(readonly struct — 구역 경계/`FromData`/`ClampX·Y`/`EvenlySpacedY`) | refs Data+Core. 순수 C#(UnityEngine-free) |
| **Combat** | `CombatantFactory.ResolveTacticSlots(data, IReadOnlyList<TacticSlotData>)` · `ResolveRole(...)` | 기존 `LoadAiData` 해석 로직 추출·재사용. 순수 |
| **Match** | `Formation/`(신규 폴더): `FormationField` · `FormationPawn` · `IGroundHeightSampler` + `FlatGround` · `FormationStage` — 그 외 `MatchState.Formation` · `MatchAssembler.Build(lineup)` 오버로드 + `PickEnemyPreset` 공개 · `MatchController` 편성/TacticEdit API · `MatchLauncher` 흐름 재구성 · `SimWorld` 역변환/높이 | 3D 씬 컴포넌트라 UI가 아닌 Match 소속(Lobby Scene도 사용 — §1.4) |
| **UI** | `Framework/`(ScreenStack, ScreenController, ModalLayer, ConfirmPopup, UiScreenCatalog, UiRoot) · `Lobby/` · `Collection/` · `HeroDetail/` · `Formation/`(FormationScreen, TacticSlotRow) · `Match/`(`MatchHud` 이관, `MatchEntry`) | UITK 컨트롤러 + uGUI HUD |
| **App** | `GameBootstrap` — `DeckPresetService`·`SceneFlow` 생성/등록 | 컴포지션 루트 |

### 1.2 asmdef 참조 변경 ⚠️ 승인 필요
- **UI** += `FantasyManager.Match`, `Unity.TextMeshPro`, `Unity.InputSystem`(뒤로가기 액션). Match → UI 역참조 **없음**(순환 없음).
- **App** += `FantasyManager.Meta` (없으면).
- **Tests.EditMode** += `FantasyManager.Meta`, `FantasyManager.UI`(ScreenStack 순수 로직 테스트).
- **Match** += `Unity.InputSystem`(필드 포인터 입력) — 없으면.

### 1.3 파일 레이아웃 (UXML/USS)
```
Assets/_Project/UI/
  Theme/        Theme.uss (토큰 변수) · Components.uss (버튼/패널/칩/카드 공용 클래스)
  Screens/      Lobby.uxml · Collection.uxml · HeroDetail.uxml · Formation.uxml
  Components/   CollectionCard.uxml · TacticSlotRow.uxml · ConfirmPopup.uxml · LineupListItem.uxml
  Fonts/        NotoSansKR (사용자 임포트, §15-6)
  UiScreenCatalog.asset · LobbyPanelSettings.asset · MatchPanelSettings.asset  (Editor 생성 — §15)
```

### 1.4 편성 필드가 Match asmdef에 있는 이유
- 필드는 **3D 씬 오브젝트**(카메라 레이, 바닥 평면, 캡슐)이고 `SimWorld`·`PickEnemyPreset`을 쓴다 → Match 소속이 응집도 최고. Lobby Scene이 Match 어셈블리 컴포넌트를 배치하는 것은 문제 없음(asmdef는 컴파일 경계일 뿐 Scene 경계 아님).
- ⏸ 편성 코드가 커지면 `FantasyManager.Formation` asmdef 분리 — 결정 시점: v2 NavMesh 배치 보정 도입 시.

---

## 2. UI Toolkit 기반 (ADR 2026-09-30)

### 2.1 구조 — 단일 UIDocument + ScreenStack
```
[Scene GameObject] UIDocument + UiRoot(sealed, 카탈로그 참조) + 진입 컴포넌트(LobbyEntry / MatchEntry)
              └─ rootVisualElement (Theme.uss/Components.uss 적용)
                   ├─ #screen-layer   ← ScreenStack이 화면 push/pop (최상단만 표시)
                   ├─ #modal-layer    ← 팝업(ConfirmPopup) — 화면 위, 배경 딤 + 입력 차단
                   └─ #toast-layer    ← 토스트(ToastLayer) — 맨 위, 입력 통과 (§19, 2026-11-21)
```
- **`ScreenController`**(추상, 순수 C#, `IDisposable`):
  - ctor(`VisualTreeAsset tree`, 의존 서비스들) → `Root = tree.Instantiate()`; `Q<>` 조회 캐시 + **이벤트 구독**(`-=` 후 `+=`).
  - `OnShow()` / `OnHide()` — 스택 최상단 진입/이탈(가려짐) 훅. 데이터 새로고침은 `OnShow`.
  - `Dispose()` — **구독 전부 해제** + `Root.RemoveFromHierarchy()`. **구독 쌍 = ctor ↔ Dispose**(CLAUDE.md UI Conventions). 멱등(두 번 호출 안전). `OnDispose` 훅·각 해제자는 개별 try/catch(`Log.Error`) — 하나가 throw해도 나머지 해제 + Root 제거는 반드시 실행.
  - 구독은 `RegisterCallback`/`Subscribe` 헬퍼로 등록 → Dispose가 자동 해제(쌍 누락 방지). 테스트용 ctor(`VisualElement root`) 제공.
  - `virtual bool OnBackRequested()` — 뒤로가기 가로채기(미저장 확인 등). `true` = 처리됨(pop 안 함).
- **`ScreenStack`**(순수 C#): `Push` / `Pop` / `Top` / `Count` / `DisposeAll`. Push = 이전 Top `OnHide` + `display:none` → 새 화면 add + `OnShow`. Pop = Top `OnHide`(try/catch) → `Dispose` → 이전 화면 `display:flex` + `OnShow`(Push와 대칭). 루트 화면 Pop 불가. 같은 인스턴스 중복 Push / 이미 Dispose된 화면 Push = Warn + 무시.
  - **오버레이 Push**(`Push(screen, overlay: true)`, 2026-10-02 사용자 피드백): 이전 Top은 `OnHide`만 받고 **`display:flex` 유지**(아래에 보임). 오버레이 화면 루트 = 딤 배경(`.overlay-dim`, 아래 화면 입력 차단) + 가운데 다이얼로그. 일반 Push는 보이는 화면 전부 숨김(오버레이 위 일반 Push 포함). Pop 시 드러난 Top이 오버레이면 첫 비-오버레이까지 아래 체인을 다시 표시. 엔트리별 overlay 플래그를 스택이 보관.
- **`ModalLayer`**: ctor(`VisualElement layer`, `Func<VisualElement> confirmRootFactory`) — 패널 없이 테스트 가능. `bool ShowConfirm(title, body, okLabel, cancelLabel, Action onOk, Action onCancel = null)` — 이미 열려 있으면 false. v1 동시 1개. 팝업(`ConfirmPopup`)도 `ScreenController` 파생 → 닫힐 때 Dispose.
- **뒤로가기**: Input System `UI/Cancel`(Esc / Android Back) → `UiRoot`가 모달 먼저 닫고, 없으면 `Top.OnBackRequested()` → false면 `Pop()`.
- **`UiScreenCatalog`**(ScriptableObject, ✅Q4): 화면/컴포넌트 `VisualTreeAsset` + `Theme`/`Components` `StyleSheet` 참조 모음. 각 Scene의 `UiRoot`는 `[SerializeField]`로 **카탈로그 1개만** 참조 → 인스펙터 배선 1곳, Lobby·Match 공유.
- **`UiRoot`**(**`sealed`** MonoBehaviour, `[RequireComponent(UIDocument)]`, `[DefaultExecutionOrder(-50)]` — 사용자 결정 2026-10-01, **상속 금지**): 카탈로그 스타일·폰트 적용 · 레이어 생성 · 스택/모달 소유 · 뒤로가기 입력(`OnEnable` ↔ `OnDisable`) · `OnDestroy`에서 모달→스택 `DisposeAll`. API = `Catalog` / `Stack` / `Modal` / `Toast`(§19)(첫 접근 시 lazy·멱등 빌드) / `HandleBack()` / `IsPointerOverUi()`. **UIDocument 루트 교체 감지**(비활성→재활성/PanelSettings 변경 시 UIDocument가 루트 재생성) → 스타일 재적용 + 두 레이어를 새 루트로 이동(스택 보존).
- **진입 컴포넌트**(`sealed`, `[RequireComponent(UiRoot)]`): Scene별 첫 화면을 push — `LobbyEntry`(§5) / `MatchEntry`(§8.9). 별도 컴포넌트라 Unity 메시지(`Start`/`OnDestroy` 등)를 자유롭게 선언해도 `UiRoot` 정리를 가리지 않음. *기각: 상속(`UiRoot` 파생) — Unity는 메시지를 이름으로 찾아 호출하므로 파생 클래스가 같은 이름을 선언하면 기반 정리(`DisposeAll`)가 조용히 누락됨. virtual+`base` 호출안도 `base` 누락 위험이 남아 기각.*

### 2.2 3D 위 UI 오버레이 규칙
- 편성 화면은 3D 필드 위에 뜬다. `Formation.uxml`의 중앙 필드 영역은 **투명 + `picking-mode: Ignore`** → 포인터가 UI를 통과해 3D로 감.
- `FormationField`는 포인터가 UI 위에 있으면 무시해야 함 → `UiRoot`가 `Func<Vector2, bool> IsPointerOverUi`(패널 `Pick` 기반, 스크린→패널 좌표 변환)를 필드에 **주입**. 필드는 UI 어셈블리를 모름(참조 방향 유지).

### 2.3 테마 (`Theme.uss`)
- `:root { --color-bg: #F1E8D3; --color-panel: #FFFDF8; ... }` — style-guide §3.1 중립/주색 전부, §3.2 클래스 5색, §3.3 등급 4색(SSR = 단색 `#E3A63C` + 테두리. 그라디언트는 ⏸ — S2에서 USS 지원 확인), §3.5 의미/능력치 색.
- 동적 색(클래스/등급 틴트)은 **USS 클래스 토글**(`.cls-warrior`, `.grade-sr`) — C#에 HEX 하드코딩 금지. 단일 출처 = `Theme.uss`. (3D 캡슐 색은 예외 — 기존처럼 `HeroClassData.ClassColorHex` 파싱.)
- 반경: 패널 6px / 소형·칩 4px / 수집 카드 10px. 헤더 스트립 `.header-strip`(panel-2 배경 + 하단 1px border).
- 폰트: **Noto Sans KR**(✅Q6, 한국어 라벨) — `UiScreenCatalog.BodyFont`(UITK `FontAsset`)에 지정, `UiRoot`가 루트에 `unityFontDefinition`으로 적용(USS 경로 참조 없음). Rajdhani/Cinzel은 ⏸(확보 시).
- PanelSettings: **Scale With Screen Size**, 기준 1920×1080, Match 0.5 — 모바일 대비.

---

## 3. 데이터 모델 · 영속

### 3.1 DTO (Data, `[Serializable]`)
```
class TacticSlotData   { int SlotIndex; int ConditionId; string ConditionTarget; int ConditionParam;
                         int ActionId; bool Enabled; float UtilityScore; }          // DefaultTacticData 모양 미러
class LineupEntryData  { string HeroId; float PosX; float PosY;                       // sim 좌표 2D — 높이 없음(§7.5)
                         string RolePosition; string RoleTarget; string RoleReaction; // Combat enum 이름
                         List<TacticSlotData> TacticSlots = new(); }                  // 최대 8
class DeckPresetData   { bool InUse; List<LineupEntryData> Heroes = new();            // 최대 5
                         string MoveTactic = "ForcedMarch"; string OpTactic = "FocusFire"; }                            // MoveTactic/OpTactic enum 이름 (team-tactics §10)
class MatchRequest     { int PresetIndex; int MatchSeed; }                             // Lobby → Match (§4)
```
- `SaveData` += `List<DeckPresetData> DeckPresets = new();` + `int LastUsedPresetIndex;`. **SchemaVersion 유지(1)** — JsonUtility가 누락 필드를 기본값으로 채워 구 세이브 호환.
- `UtilityScore` = UI **편집 안 함**(클래스 기본값 복사 후 보존). 조건/대상/파라미터/행동/사용여부만 편집.
- **좌표 = sim 좌표 2D**(PlayerZone X −1000~−200, Y −700~700). 화면 픽셀·월드 좌표·높이 저장 안 함 → 해상도/맵/지형 무관(§7.5).

### 3.2 `IDeckPresets` (Data) / `DeckPresetService` (Meta)
```
interface IDeckPresets {
    int MaxPresets { get; }                        // ConstantTable Deck_MaxPresets (fallback 3)
    int LastUsedIndex { get; }
    DeckPresetData Get(int index);                 // 복사본. 범위 밖 → null
    bool IsValid(int index);                       // InUse && Heroes.Count>0
    void Save(int index, DeckPresetData preset);   // 깊은 복사 저장 + LastUsed=index + SaveService.Save() + Changed
    void SetLastUsed(int index);                   // + Save + Changed
    event Action Changed;                          // 성공 경로에서만
}
```
- ctor(`IGameDataProvider`, `SaveService`) — `DeckPresets` 크기를 `MaxPresets`로 보정(부족분 `InUse=false`).
- **깊은 복사**(Get/Save 양쪽): 편집 draft와 저장본의 참조 공유 차단 — draft 편집이 저장본을 조용히 바꾸는 버그 방지.
- `Save`는 저장 복사본을 항상 `InUse = true`로 기록(유효성은 `IsValid` = ≥1명이 판정). 범위 밖 인덱스 = `Log.Warn` + 미발행, `Get` 범위 밖 = null.
- 크기 보정은 부족분 채우기만 — 세이브에 `MaxPresets` 초과분이 있으면 **보존**하되 API로 접근 불가(데이터 유실 없음).
- `Changed`는 메모리 상태 성공 기준 — `SaveService.Save()`가 IO 예외를 삼켜도 발행(디스크 실패는 로그로만).
- 삭제된 영웅 참조: 저장본 유지, 로드 시(§7.3) 컬렉션에 없는 `HeroId`는 skip + `Log.Warn`.

### 3.3 `LineupDefaults` (Meta, 순수 static)
- `LineupEntryData CreateDefault(IGameDataProvider data, HeroInfo hero, float x, float y)` — `CharacterTable[hero.CharacterId].ClassId`로 `DefaultTacticTable`(SlotIndex 오름차순, 최대 8) + `DefaultHeroRoleTable` 행을 **문자열 그대로** 복사. `CombatantFactory.LoadAiData`와 **결과 동일**(테스트로 고정, §14.1).
- `List<LineupEntryData> AutoFill(data, heroes)` — 컬렉션 **정렬된** 앞 5명(§3.4) + 기존 `MatchAssembler` 코드 배치(PlayerZone XMax 세로 등간격)와 같은 좌표.
- `(float x, float y) NextFreeSlot(PlayerZone zone, IReadOnlyList<LineupEntryData> existing)` — 리스트에서 영웅 추가 시 기본 좌표. XMax 위 등간격 5칸 중 비어 있는 첫 칸(기존 영웅이 슬롯 간격의 절반 이내면 점유로 간주 → 드래그된 영웅도 가장 가까운 칸을 막음). 전부 점유 = 0번 칸. (Meta는 UnityEngine-free라 `Vector2` 대신 튜플.)
- `CreateDefault`는 작전 슬롯 **최대 8개**로 자름(초과 시 Warn) — `LoadAiData`는 상한 없음. 현재 CSV는 클래스당 ≤2행이라 두 경로 결과 동일. 클래스 기본 행이 8개를 넘게 되면 두 경로가 갈라짐(그때 `LoadAiData`에도 상한 적용).
- 기본 작전 행 정렬 = **(SlotIndex, Id)** — `CreateDefault`와 `LoadAiData` 동일 규칙(SlotIndex 중복 데이터에서도 결과 일치).

### 3.4 획득순 · 결정적 순서 (✅Q5)
- **`HeroInfo.AcquiredAtTicks`**(long, UTC ticks) 신규. `HeroCollection.Add`에서 **0이면 `max(UtcNow.Ticks, 직전 스탬프+1)` 기록**(엄격 단조 — 같은 프레임 일괄 지급도 추가 순서 유지. 획득 경로 무관 일괄 — 가챠/영입/브리딩/디버그 모두 Add 경유). 0이 아니면 보존. 구 세이브 = 0(Load는 스탬프 안 함). `Save`도 같은 순서로 기록(세이브 파일 안정).
- **`HeroCollection.GetAll()` 순서 = `AcquiredAtTicks` 오름차순 → 동률 `HeroId` 서수(ordinal) 비교**. 내부 `Dictionary` 나열 순서 의존 제거(규격상 비보장 — 삭제 후 추가 시 빈자리 재사용). → 재접속/삭제 후에도 동일 순서.
- 컬렉션 정렬: 획득순 = 위 순서 / 등급↓ = `CharacterTable.Grade`(N<R<SR<SSR, v1 전부 N) / 세대↓ = `Genetic.Generation` — **모든 정렬의 동률 처리 = 획득순**(안정 정렬).
- 부수 효과: `MatchAssembler`/`AutoFill`의 "앞 5명"도 결정적으로 고정.

---

## 4. Scene 흐름 · 핸드오프 (Core `SceneFlow`)
```
class SceneFlow {
    MatchRequest PendingMatch { get; }
    void LoadLobby();                         // SceneManager.LoadScene("Lobby")
    void LoadMatch(MatchRequest request);     // PendingMatch = request → LoadScene("Match")
    MatchRequest ConsumePendingMatch();       // 반환 후 null (1회성)
}
```
- `GameServices.SceneFlow`로 등록(`GameBootstrap`, 영속). ctor에 선택 인자 `Action<string> loadScene`(테스트 seam — 기본 = 동기 `SceneManager.LoadScene`). `LoadMatch(null)` = Warn + 거부.
- **동기 `LoadScene`**(v1 씬 2개·경량). 로딩 화면/비동기 = ⏸(Addressables 도입 시).
- **로딩 발생 지점 = 매치 진입/복귀 2곳뿐.** 덱 편집·컬렉션은 로비 안(로딩 0).
- Build Settings: **Lobby = 0**, Match = 1 (사용자 Editor 작업, `EditorBuildSettings.asset` — 승인 후, §15).
- 맵 구조: **v1 = Match 씬 1개(맵 내장)**. ⏸ 다중 맵 → "Match 로직 씬 + 맵 씬 additive 로드"로 분리 — 결정 시점: v3 지형/다중 맵 도입 시(바뀌는 곳 = `LoadMatch` 1곳).

---

## 5. 로비 (Lobby Scene)

### 5.1 Scene 구성 (빌드시트 §15-3)
```
Lobby.unity
  Main Camera (+CinemachineBrain)
  CM_LobbyView     (CinemachineCamera, Priority 10) — 로비 배경 뷰
  CM_StageView     (CinemachineCamera, Priority 0)  — 편성 무대 탑다운-쿼터뷰
  FormationStage   (Match asmdef) ─ Ground(Plane) · ZoneIndicator · PawnRoot · FormationField
  LobbyUI          (UIDocument + UiRoot + LobbyEntry)
  EventSystem      (Input System UI Input Module)
```
- **편성 무대 = 임시 평지**: 아레나 크기 평면 + 플레이어 배치 구역 표시 + 격자. 적/지형 없음. 로비 배경과 떨어진 위치(예: X=+100)에 둠.
- 무대 전환 = **Cinemachine Priority 스왑**(`CM_StageView` 20 ↔ 0) → 부드러운 블렌드. `FormationStage.Activate()/Deactivate()`가 담당.

### 5.2 `LobbyEntry` (UI asmdef, `sealed` MonoBehaviour, `[RequireComponent(UiRoot)]`)
- `Start()`: `GameServices.IsReady` 확인 → `DebugStarterTeam.EnsureTeam()`(빈 세이브 스타터 — 9단계 가챠가 대체) → `Push(new LobbyScreen(...))`.
- `[SerializeField] FormationStage _stage` — DeckEdit 화면에 주입.

### 5.3 `LobbyScreen` (style-guide §7, 목업 01)
- **중앙** = 대표 영웅 placeholder(컬렉션 첫 영웅 이름 + 클래스색 박스).
- **플랫 스포티 시험 반영(2026-10-19, style-guide §7 · ADR 2026-10-19)**: `Lobby.uxml`이 `LobbySkin.uss`(로비 전용, `.lobby-root` 한정)를 `<Style>`로 불러온다. 대표 영웅 = 왼쪽 아래 **이름판**(`hero-box` = 잉크 사선 띠 + 클래스 문장 칸 `hero-class-icon` + `hero-text` 안의 `hero-name`/`hero-class`)과 큰 캐릭터 그림 자리(`lobby-hero-art`, placeholder SVG). 장식 요소(배경 `lobby-bg`, 엠블럼, `MANAGER` 캡션, 메뉴 아이콘, `BATTLE` 캡션·화살표)는 이름 없음 · `picking-mode=Ignore` · C# 미바인딩. **바인딩되는 요소 이름과 `LobbyScreen` 코드는 변경 없음.** 불투명 배경이 3D 로비를 가림(3D 대 2D = style-guide §13 ⏸).
- **상단 스트립** = 플레이어 표시(`UserId` 앞 8자). 재화 칩 자리 비움(9단계).
- **9단계 반영(2026-10-13)**: 상단 재화 칩(`CurrencyBar` — Gold/Gem/Ticket/Essence) · 가챠·영입 버튼 활성(브리딩은 A4) · 컬렉션 버튼에 NEW 영웅 개수 배지 — `acquisition.md` §10.1·§10.2·§10.12.
- **하단 바**(좌→우): 가챠 · 영입 · 브리딩(비활성 + 버튼 아래 가시 라벨 "준비 중" — 런타임 UITK 패널은 tooltip 미표시) · **덱 편집** · **컬렉션** · **매치 시작**(최우측 primary).
  - 컬렉션 → `Push(CollectionScreen)`.
  - 덱 편집 → `Push(FormationScreen(DeckEdit, field: _stage.Field))` — **Scene 로드 없음**.
  - 매치 시작 → `SceneFlow.LoadMatch(new MatchRequest{ PresetIndex = LastUsed, MatchSeed = Environment.TickCount })` — 편성(Setup)은 Match 씬에서(§8). *시드 소스만 비결정, v2 = 서버 발급.*

---

## 6. 컬렉션 · 영웅 상세

### 6.1 `CollectionScreen` (목업 03)
- 목록 = UITK **`ListView`**(가상화) — 행마다 카드 N장(폭에 따라 열 수 계산, 행 단위 가상화). 100명+ 대응.
- 카드(`CollectionCard.uxml`, radius 10px): 이름(DisplayName 비면 CharacterTable 이름) / 클래스 띠 / 등급 배지 / `G{n}` / Lv. 아이콘 자리 = 빈 박스.
  - **플랫 스포티 개정(2026-10-20, style-guide §5·§7a)**: 카드 **180×240**(행 높이 `CollectionScreen.RowHeight` = 256). `card-band` = 위 164px 아트 자리(클래스색 + 클래스 아이콘), 아래 76px = 이름·등급·G·Lv. 등급 테 = 새 장식 요소 `card-frame`(바인더가 `.grade-*` 토글). 같은 카드를 소환 결과·교배 편성이 재사용.
- 툴바: 클래스 필터(DropdownField 전체+5) · 등급 필터(전체+N/R/SR/SSR) · 정렬(획득순/등급/세대) · 보유 수.
- 필터/정렬 → 행(카드 N장 묶음) 재계산 → `itemsSource` 교체. 열 수 변경(폭 변화, `GeometryChangedEvent`) 시 `ListView.Rebuild()`. 동률 = 획득순(§3.4, 명시적 인덱스 tie-break — 안정 정렬). 순수 로직은 `CollectionQuery`(필터/정렬/행 분할/열 수)로 분리·테스트.
- `IHeroCollection.Changed` 구독(ctor ↔ Dispose) → 재구성(9단계 대비 + 계약상 첫 구독자).
- **9단계 반영(2026-10-13)**: 카드에 NEW 배지(획득 후 상세를 열면 그 영웅만 해제) + 툴바 "NEW 모두 확인" 버튼(NEW 있을 때만) · 카드 바인딩은 `CollectionCardBinder`로 분리(획득 결과 화면 공유) — `acquisition.md` §10.12.
- **hover/눌림 = 카드 단위**(사용자 피드백 2026-10-02): ListView 행 항목의 기본 테마 hover/선택 배경은 투명으로 덮고, `.collection-card:hover`(주색 테두리)·`:active`로 카드만 강조.
- 카드 탭 = ListView에 ClickEvent 1개 → 대상에서 `.collection-card`까지 올라가 `userData`(heroId) 읽음(카드별 콜백 없음 — 재바인딩 누적 없음) → **`Push(HeroDetailScreen, overlay: true)`**. 클래스 필터 목록 = `GetRows<HeroClassData>()`(파일 순서, S4-0 — 하드코딩 제거). 보유 수 = 전체 보유 수.

### 6.2 `HeroDetailScreen` (목업 02, style-guide §10 — **표시 전용** ✅Q7)
- **플랫 스포티 배치(2026-10-20)**: 머리 행(등급·이름·클래스·G·Lv) 아래 **2열** — 왼쪽 = 능력치 + 장비, 오른쪽 = 인자 + 가계도(`HeroDetail.uxml` 요소 이름 그대로, 열은 배치 전용). 인자 풀 행 빌드 = `HeroDetailSections.BuildPool`(영입 결과와 공유, acquisition §10.4a).
- **오버레이 다이얼로그**(사용자 피드백 2026-10-02 — 전체 화면 아님): 컬렉션 위 딤 배경 + 가운데 패널(가로 ~60%, 최소 520px, 최대 높이 88%, 내용 스크롤). 닫기 = 헤더 ✕ / 딤 배경 클릭(배경 자체만) / Esc — 모두 같은 Pop 경로.
- 헤더: 등급 · 이름 · 클래스 · G1~G4 · Lv.
- 능력치: **HP/공/방/속 = `CharacterData` — 단색 막대, 길이 = 값 ÷ CharacterTable 전체 중 해당 스탯 최고값**(최소 4% 표시), 숫자는 값만. 강/중/약 색 코딩 없음(⏸ 스탯 등급 기획 시 — `StatTiering.TierOf`는 테스트와 함께 보관, 미사용). **클래스 보정**(사거리/회피/치명/치명배율 = `HeroClassData`)은 소제목 아래 **같은 행 모양으로 세로 나열 + 막대, 길이 = 값 ÷ 클래스 테이블(`GetRows<HeroClassData>()` — S4-0) 중 해당 수치 최고값**(사용자 결정 2026-10-02 — 성장/장비로 영웅별 증감 시 그대로 반영). 실제 0(예: 회피 0%)은 빈 막대(최소 표시 없음). 회피·치명은 CSV 퍼센트 값 그대로 %, InvariantCulture.
- 인자: 발현 성격/기본 스킬(dominance 테이블 `AlleleName`) + 풀 목록(인자명 · `xN` 보유 수) + 설명 한 줄 "xN = 풀 보유 수". **우성/열성 표기 없음**(사용자 결정 2026-10-02) — 우열은 교배 시 두 풀을 합쳐 발현을 뽑을 때만 의미(이 영웅의 발현은 이미 확정). 우열 기반 발현 확률은 교배 화면 미리보기(9단계 / v2 백로그)에서.
- 가계도(약식): 직계 부모 2 `ParentSnapshot`(외형 캐릭터 이름/클래스/세대/풀 크기). 1세대 = "1세대(부모 없음)".
- **역할 3축은 표시하지 않음**(사용자 결정 2026-10-02, style-guide §10 일치) — 역할은 영웅이 아니라 **덱 프리셋 소속**이라, 상세에 클래스 기본값을 보이면 "내 영웅의 역할"로 오해(프리셋마다 다를 수 있음). 역할 표시·편집은 포메이션 per-hero 패널(§8.4)에서만.
- 장비 1칸 = 빈 자리.

---

## 7. 3D 편성 필드 (Match asmdef `Formation/`) — 로비 무대 · 실제 맵 공용

### 7.1 `FormationField` (MonoBehaviour) — *S4 구현 반영 (2026-10-07)*
```
[SerializeField] Camera _camera;              // 레이 발사용 (CinemachineBrain 붙은 Main Camera). 없으면 Warn 1회
[SerializeField] float _simToWorldScale;      // MatchController와 같은 값 (0.01)
[SerializeField] float _pickRadiusPx = 60;    // 모바일 손가락 기준
[SerializeField] float _dragThresholdPx = 8;  // 탭 vs 드래그
Func<Vector2,bool> IsPointerOverUi { get; set; }  // UiRoot가 주입 (§2.2), LobbyEntry.OnDestroy에서 해제
IGroundHeightSampler Ground { get; }              // v1 FlatGround (§7.5)

void Configure(Transform root, float scale, IGroundHeightSampler ground);  // 무대 루트 로컬 공간에서 동작 (Lobby X=+100 / Match = identity)
void SetZone(PlayerZone zone);  bool IsInZone(SimVec2 sim);
void Clear();
void AddToken(string heroId, Transform t, bool draggable, bool selectable = true);  // 적 미리보기 = selectable:false
void RemoveToken(string heroId);  void PlaceToken(string heroId, float x, float y);
void SetEditable(bool canDrag);               // TacticEdit = false (선택만)
void SetSelected(string heroId);
bool TryScreenToSim(Vector2 screen, out SimVec2 sim);   // 리스트 드롭용 (zone clamp 없음)
bool IsRelocating { get; }  string RelocatingHeroId { get; }  Vector2 LastReleaseScreenPos { get; }
void CancelDrag(bool restorePosition);        // Esc·화면 숨김/종료 = 시작 위치로 복귀

event Action<string> TokenSelected;           // 토큰 **짧은 클릭**(놓을 때, 이동 없음) → 컨텍스트 팝업
event Action<string> TokenDragStarted;        // 재배치 시작 → 팝업 닫기
event Action EmptyFieldClicked;               // 빈 바닥 클릭 → 팝업 닫기·선택 해제
event Action<string, float, float> TokenMoved; // heroId, simX, simY (재배치 확정 시 1회, clamp 없음)
```
- **입력**(`Update`, `Pointer.current` — 마우스는 **왼쪽 버튼만**): 누름 → UI 위면 무시 → 토큰들을 화면 좌표로 투영해 **가장 가까운 토큰(≤ `_pickRadiusPx`)**(물리/콜라이더 불필요). 누름·클릭·드래그 판정 = 순수 클래스 `PressTracker`(임계값, 토큰/빈 바닥, 클릭 vs 드래그 종료). 드래그 중 = 카메라 레이 ∩ **바닥 평면**(루트 로컬) → 잡은 지점 오프셋 유지 → `SimWorld.FromWorld` → 토큰 이동(**zone clamp 없음** — 구역 밖이면 폰 `SetDropInvalid`, §8.3). 놓음 → `TokenMoved` 1회(이동했을 때만).
- 수학(레이→평면, 로컬↔sim, 최근접 픽, 구역 판정, 비겹침 해석 `ResolveNonOverlapping`) = 순수 `FormationMath`(EditMode 테스트, 비항등 루트 포함).
- 필드는 **draft를 모름** — 토큰 transform과 이벤트만 다룸. 데이터 갱신은 `FormationScreen` 책임(§8.3).

### 7.2 `FormationPawn` (MonoBehaviour, 프리팹)
- 편성용 **경량 폰**: 캡슐(클래스색, MaterialPropertyBlock `_BaseColor`) + 선택 링. `HeroCombatant`와 무관(전투 로직 없음). 이름 라벨은 프리팹이 아니라 `FormationScreen`의 화면 좌표 UITK 라벨 레이어(§8.3).
- `Init(string heroId, Color classColor)` · `SetSelected(bool)` · `SetDimmed(bool)` · `SetDropInvalid(bool)`(구역 밖 = 어둡게·회색 + 붉은 링; 본체 머티리얼이 Transparent면 알파 0.4 — 투명 정렬 문제로 **Opaque 권장**).
- 적 미리보기도 같은 프리팹(팀 색 테두리/회색).

### 7.3 `FormationStage` (MonoBehaviour, 로비 무대 루트)
- `[SerializeField] FormationField _field; CinemachineCamera _stageCam; FormationPawn _pawnPrefab; Transform _pawnRoot;`
- `Activate()` = 카메라 Priority↑ + 무대 표시 / `Deactivate()` = 역 + 토큰/폰 전부 정리.
- `SpawnPawns(IReadOnlyList<LineupEntryData>, IGameDataProvider, IHeroCollection)` / `SpawnPawn` / `DespawnPawn(heroId)` / `MovePawn` / `DespawnAll` / `SetZone` / `TryGetPawnWorld` — 폰 생성 + `_field.AddToken`. Match 씬에도 같은 컴포넌트를 둬서(§8.1) 폰 관리 코드 공유.
- **리스트 드래그 미리보기**: `SpawnPreviewPawn` / `MovePreview(x, y, dropInvalid)` / `SetPreviewVisible` / `CommitPreview(entry)`(같은 GameObject를 라인업 폰으로 확정) / `CancelPreview`(멱등). 미리보기는 필드 토큰 미등록(드래그 중 픽 불가).
- 추가 직렬화 필드: `_stageVisuals`, `_simToWorldScale`, `_activePriority`(20)/`_inactivePriority`(0). Awake에서 `Field.Configure` + 비활성 시작. `OnDestroy` 후 `Activate/Deactivate` = no-op(씬 해제 안전). CM 3.1.7 `Priority`는 `PrioritySettings`(int 암시 변환).

### 7.4 좌표 변환 (`SimWorld` 확장)
- 기존 `ToWorld(SimVec2 p, float scale)` 유지 + **`FromWorld(Vector3 w, float scale) → SimVec2`**(X,Z → X,Y) + **`ToWorld(p, scale, IGroundHeightSampler ground)`**(Y = 지형 높이).

### 7.5 높이 보정 seam (v1 평지, v3 지형)
```
interface IGroundHeightSampler { float SampleHeight(float worldX, float worldZ); }
class FlatGround : IGroundHeightSampler { float _y; ... returns _y; }     // v1
// v3: TerrainGround — 아래로 레이캐스트(지형 콜라이더) → 높이
```
- **프리셋은 2D(X,Y)만 저장** → 로비 평지에서 편집한 배치가 실제 맵에 그대로 적용되고, **높이는 배치 시점에 실제 맵에서 샘플링**. 로비 무대 = `FlatGround`, Match = v1 `FlatGround`(v3에 교체 — 바뀌는 곳 = Match 씬 샘플러 1개).
- sim은 계속 2D(결정성 무관 — 높이는 뷰 전용). 높이가 sim에 영향을 주는 규칙(고지대 보너스 등)은 v3+ 별도 설계.
- ⏸ **실제 맵 장애물 안 배치 보정**: 평지에서 둔 자리가 실제 맵에선 벽/절벽 안일 수 있음 → Match 배치 시 "가장 가까운 이동 가능 지점"으로 스냅(`NavMesh.SamplePosition`). 결정 시점: v2 NavMesh 도입. v1 평지라 해당 없음.
- ⏸ 덱 편집 무대에 실제 맵 지형 윤곽(탑다운 베이크 텍스처) 표시 — 결정 시점: v3 다중 맵 도입 시.

---

## 8. 포메이션 화면 (`FormationScreen`, 3모드) + 매치 측

> **플랫 스포티 개정(2026-10-20, style-guide §7a)**: 위 띠 = `formation-top`에 `.screen-header`(잉크 띠 84px + 금색 선, `FORMATION` 캡션), 프리셋 탭 = 평행사변형(활성 금색), 보유 영웅 줄 116px, 아래 바 = 잉크 띠 + 큰 금색 주 버튼(화살표), 이름표 = 잉크 태그 + 팀색 밑줄. 매치 HUD = 빌드 시트 `match-hud-buildsheet.md`(TacticEdit에서 위 띠가 숨겨지면 HUD 묶음이 화면 맨 위에 붙어 그 자리를 채움). 동작·요소 이름 변경 없음.

### 8.1 모드별 요소 (style-guide §8)
| 요소 | DeckEdit | Setup | TacticEdit |
|---|:---:|:---:|:---:|
| 위치 / 맵 | 로비 편성 무대(평지) | Match 실제 맵 | Match 실제 맵 |
| 진입 로딩 | 없음 | 매치 진입 로딩(원래 필요) | 없음 |
| 보유 영웅 리스트(하단 가로, 드래그 추가) | O | O | X |
| 배치 드래그 | O | O | X(선택만) |
| 프리셋 탭 3개 | O(편집 대상) | O(불러오기) | X |
| 적 편성 표시 | X | O(맵 위 실제 위치) | (전투 개체 그대로) |
| per-hero **컨텍스트 팝업**(역할 3축 + 작전 8슬롯, 필드 클릭 시) | O | O | O |
| 팀 전술 2칸 | O | O | O |
| 카운트다운 | X | X | 30s — **화면 밖, `MatchHud` 시간 칸**(§8.10) |
| 상단 바(← · 제목 · 탭) | O | O | X(HUD 헤더 자리 비움) |
| 카메라 | 로비 무대 `CM_StageView` | `CM_FormationView` | **관전 카메라 그대로** |
| 주 액션 | **저장** | **전투 시작** | **준비 완료** |
| 뒤로 | 미저장 확인 → 로비 화면 | 확인 → 로비 Scene | 불가(만료 = 자동 확정) |

- 화면 코드 1벌. 모드 + 주입 의존(`FormationField`, 폰 관리자, 콜백)으로 동작 차이. **어느 Scene이든 `FormationField`만 있으면 뜸**.
- **레이아웃 (2026-10-07 개정 — UE `match-ui` §12~§14 확정 결정 복원)**: 상단 = ← · 제목 · 프리셋 탭 / 중앙 = 3D 필드(화면 대부분) / **하단 = 보유 영웅 가로 리스트** / 최하단 바 = 팀 전술 2칸 · 설명 · 주 액션(2026-11-13). 좌·우 고정 패널 없음 — 영웅 전술은 **컨텍스트 팝업**(§8.4). *초안의 "왼쪽 세로 리스트 + 오른쪽 고정 패널"은 UE 확정 결정 대조 누락으로 생긴 이탈 → 폐기.*

### 8.2 편집 대상 = draft
- 화면은 항상 **draft(`DeckPresetData` 깊은 복사본)** 편집. 저장본/라이브 전투 개체 직접 수정 금지.
- `_dirty` — 추가/제거/이동/역할/작전/팀 전술 변경 시 set, Load/Save 시 clear. 거친 플래그(원복해도 dirty — UE 한계 수용, ⏸).
- **S4 구현 메모**: 생성자 인자 = `FormationScreenArgs`(Mode, Tree, LineupItemTree, TacticRowTree, Data, Heroes, Presets, Stage, Modal, RequestBack, Close, OnPrimary, InitialDraft). `FormationMode`/`RoleAxis` = `UiEnums.cs`. 편집 = 순수 `FormationDraft`(Load = 없는/중복/5명 초과 skip + dirty 해제, `Add(hero, x, y, zone)`, Remove, Move, SetRole, SetSlot*, SetMoveTactic/SetOpTactic(2026-11-13, 옛 SetStance), ToPreset 깊은 복사). 작전 행 ChangeEvent = `#tactic-list`에 타입별 버블링 콜백 1개 + 행 위치 `userData`. **저장 검증**: `IDeckPresets.Save`가 void라 저장 후 `IsValid` + 영웅 수 일치 확인, 실패 = "저장에 실패했습니다" + dirty 유지. 0명 = 하단 바 인라인 안내. 하단 리스트 = 가로 ScrollView + 행 풀 재사용(Unity 6.3 ListView는 가로 가상화 미지원), 행 = `.owned-row` 래퍼 + 템플릿 `.lineup-item` 자식.

### 8.3 화면 ↔ 필드 동기화
- draft 로드 → `stage.SpawnPawns(draft.Heroes)` (폰 생성 + 토큰 등록, 좌표 = `SimWorld.ToWorld(pos, scale, ground)`).
- **리스트 → 필드 드래그로 추가**(사용자 결정 2026-10-07 — design `match-ui.md` "보유 영웅 리스트 + 5명 드래그" 준수. 초안의 "탭 추가 / 드래그 = v2"는 **폐기**: 탭 추가 위치가 카메라 밖 슬롯에 생겨 불편). 리스트 항목을 누른 채 **필드 쪽(위쪽)으로** 임계값 이상 이동 → 드래그 시작(**좌우 이동 = 하단 가로 리스트 드래그 스크롤** — `ListDragGesture`의 Scrolling 상태가 이동량만큼 `scrollOffset.x`를 직접 움직임: UITK ScrollView는 마우스 끌기 스크롤을 지원하지 않고 터치 스크롤도 우리 포인터 처리와 충돌하므로 마우스·터치 공통으로 직접 구현, 사용자 스모크 2026-10-08; 휠 스크롤 유지, 아래쪽 = 취소, 드래그 확정 전엔 포인터 캡처 안 함; 하단 리스트가 낮아(≈76px) **버튼을 누른 채 리스트 위쪽 경계로 벗어나면 임계값 전이라도 드래그 시작**, 그 외 방향 이탈 = 종료; 이동으로 취소된 누름의 뒤따르는 클릭은 무시 — 스크롤하다 팝업이 뜨지 않게) → **드래그 시작 즉시 실제 캐릭터(미리보기 폰)를 spawn해 포인터 아래 바닥을 따라 이동**(구역 clamp; **이름표 고스트 없음** — design `match-ui.md` §13.14 "고스트 폐기 + 신규·재배치 원본 pawn 통일", 사용자 2026-10-07 재확인). 포인터가 UI 위이거나 레이가 바닥을 못 맞히면 미리보기 폰 숨김, 필드로 돌아오면 다시 표시 → 필드 위에서 놓으면 그 위치(`FormationField.TryScreenToSim`, 이벤트 좌표 → `PanelCoords.PanelToScreen`)에 `LineupDefaults.CreateDefault` 엔트리 추가 + 미리보기 폰을 정식 라인업 폰으로 확정 → dirty (**자동 선택·팝업 없음** — UE 결정 2026-07-06 "배치와 편집 진입 분리"). UI 위에서 놓기/Esc/포인터 취소/화면 종료 = 미리보기 폰 제거, 변경 없음. 드래그 판정은 순수 클래스 `ListDragGesture`(Pending 중 버튼 해제·리스트 이탈 = 종료).
- **구역 밖 드롭 = 제거**(사용자 2026-10-07, design/spec `match-ui` §13.14 "배치 불가 지역 드롭 = 삭제" 준수 — 초안의 구역 clamp **폐기**): 드래그 중 폰은 구역 밖까지 포인터를 따라감(clamp 없음). 리스트 신규 드롭이 구역 밖 → 미리보기 폰 제거, 변경 없음. **배치된 폰을 구역 밖으로 드래그해 놓으면 라인업에서 제외**(폰 삭제 + dirty — 오토배틀러식 "필드 밖으로 빼기"; 패널 "제외" 버튼도 유지).
- **구역 밖 표시**(사용자 2026-10-07, UE에 없던 개선): 드래그 중 포인터 위치가 구역 밖이면 폰을 **반투명 + 붉은 링**으로 표시 → "놓으면 빠짐"을 미리 알림. 구역 안으로 돌아오면 원래 모습.
- **겹침 방지 = 놓을 때 가장 가까운 빈 자리로**(사용자 2026-10-07): 구역 안 드롭 지점이 다른 폰과 `Formation_MinSpacing`(ConstantTable, 잠정 80 sim ≈ 0.8m, `TODO` 튜닝)보다 가까우면, 드롭 지점에서 **가장 가까운 비겹침 지점(구역 안)**으로 옮겨 확정. 빈 자리가 없으면 드롭 지점 그대로(5명이라 사실상 없음). 신규 드롭·재배치 모두 적용. 해석 로직은 순수 함수(`FormationMath`)로 테스트. 라인업 5명이면 드래그 시작 안 함(안내). **탭으로 추가는 없음** — 라인업에 있는 영웅 탭 = 선택만.
- **배치된 폰을 하단 리스트 위에 놓으면 라인업에서 제외**(UE 결정 2026-07-06 "라인업 슬롯→list(또는 밖) = 제외"). 구역 밖 드롭 제외와 동일 처리.
- **재배치 드래그 중 Esc = 원위치 복귀**(사용자 결정 2026-10-07 — UE 2026-07-13 "재배치 취소 = 삭제"를 **번복**; 변경 없음·dirty 아님). 빼기는 하단 리스트/구역 밖 드롭·팝업 "제외"로. 화면 숨김/종료 시 진행 중 재배치도 원위치 복귀. 리스트 신규 드래그 중 Esc = 미리보기 제거(변경 없음).
- 폰 **짧은 클릭(드래그 아님)** = `TokenSelected(heroId)` → 컨텍스트 팝업 열기 + `SetSelected`. 빈 필드 클릭 = 팝업 닫기 + 선택 해제. 드래그 시작 시 팝업 닫기.
- `TokenMoved(heroId, x, y)` → draft 좌표 갱신 + dirty.
- 팝업 "제외" → draft 제거 + `DespawnPawn` + 팝업 닫기.
- **폰 머리 위 이름 라벨**(UE §13.8 head HP의 편성 단계 부분): 영웅 이름 + 팀색(아군) + 클래스색 이름 강조. 편성 중 상시 표시. 구현 방식(월드 TMP vs 화면 좌표 UI)은 구현자 판단 — 폰이 이동하면 따라감, 구역 밖 표시 시에도 유지. S5 Match 씬 폰에도 동일.
- 필드 이벤트 구독 = 화면 ctor ↔ Dispose. 화면 Dispose 시 `stage.Deactivate()`(DeckEdit) → 폰 정리.

### 8.4 per-hero 컨텍스트 팝업 (UE `match-ui` §12 확정 2026-07-06 복원)
- **상시 노출 없음**: 선택 전 숨김 → 필드에서 폰 클릭 시 **그 폰의 화면 위치 근처**에 팝업.
- **배치 규칙**: 패널 크기 측정 후 — 가로 = 폰 오른쪽(간격 `ScreenOffset.x`, 기본 60px) → 오른쪽이 화면 밖이면 **왼쪽으로 반전** → 그래도 넘치면 clamp. 세로 = 폰 중심 기준 → 위/아래가 화면 밖이면 안쪽으로 clamp. 상단 바·하단 리스트/바와 겹치지 않게 그 사이 영역 안에서 clamp. 폰을 끌어 옮기면 닫히고, 놓은 뒤 다시 클릭해야 열림.
- 팝업 내용(아래)은 기존 패널 내용 그대로 + 닫기(✕) + "제외". Esc = 팝업 닫기(드래그 중이 아닐 때, 뒤로가기보다 우선).
- 역할 3축 = `DropdownField` ×3(옵션 = `PositionBehavior`/`TargetPriority`/`ReactionPattern` enum 이름 — 한글 표시명은 ⏸).
- 작전 슬롯 = **항상 8행**(UE `match-ui` §12.7 "8슬롯 패딩" 복원, 2026-10-07): 클래스 기본 행 뒤를 **빈 슬롯**(ConditionId 0 / ActionId 0 / **Enabled false** — 사용자 결정 2026-10-08, UE의 "빈 슬롯 bEnabled true" 대신: 켜진 체크가 사용 중처럼 보여 혼란)으로 8개까지 채움 → 빈 슬롯은 꺼져 있고 행동도 없어 sim에서 skip. **행동을 "없음"→실제 행동으로 고르면 사용 자동 켜짐, "없음"으로 되돌리면 자동 꺼짐**(수동 토글은 자유). 저장된 프리셋의 "행동 없음 + 켜짐" 슬롯은 로드 시 꺼짐으로 정규화(dirty 아님). 패딩은 `LineupDefaults.CreateDefault`(드래프트 생성 시점)에서 — 프리셋/요청에 8행이 그대로 저장·전달. 기존 2행 프리셋은 로드 시 8행으로 패딩. 행 구성 = [▲][▼] [사용 토글] [조건(TacticConditionTable DisplayName, 0=항상)] [대상(Self/Ally/Enemy)] [파라미터 IntegerField(HP%=0~100, 거리=m)] [행동(TacticActionTable DisplayName, 0=없음)]. CSV 전체 노출.
- **▲▼ 우선순위 변경**(UE design §2.3 2026-06-30 복원): 인접 슬롯과 **내용 교환 + SlotIndex 재부여**(0~7 연속), dirty. 첫 행 ▲·마지막 행 ▼ 비활성. 슬롯 추가/삭제는 없음(8 고정). ⚠️ sim 영향: 슬롯 가중치가 SlotIndex 의존(`SlotWeight(SlotIndex)`, combat-ai §5) → 순서 변경이 실제 전투 우선순위를 바꿈(의도된 효과).
- 팀 전술 = 하단 바 `DropdownField` 2개(기동 / 운영) + 설명 두 줄 — `team-tactics.md` §8 (2026-11-13, 옛 자세 드롭다운·지침 자리 3개 대체).

### 8.5 프리셋 탭 (✅Q3 상단 탭 3개)
- "프리셋 1~3"(빈 슬롯 = 흐리게 "비어 있음"). 진입 기본 = `LastUsedIndex`.
- **DeckEdit**: 탭 전환 시 dirty면 `ShowConfirm("저장 안 한 변경이 있습니다. 저장 없이 전환할까요?")`. **저장** → `IDeckPresets.Save(current, draft)`(0명이면 거부 안내). **뒤로** → dirty면 "저장 없이 나갈까요?" → Pop(무대 비활성, 로비 카메라 복귀).
- **Setup**: 탭 = 즉시 재로드(편집 transient, 저장 없음 — UE 결정). 빈 프리셋 → `AutoFill`. **전투 시작** → ≥1명 확인 → `SetLastUsed(current)`(InUse일 때만) → `onStartBattle(draft)` 콜백(§8.7). **뒤로** → 확인 → `SceneFlow.LoadLobby()`.

### 8.6 매치 상태 · 흐름 (`MatchState` += `Formation`)
```
Booting → Formation(Setup) ─전투 시작→ RoundInProgress → RoundEnd → TacticEdit(30s) → RoundInProgress … → MatchEnd
```
- `MatchLauncher.Start`:
  1. `req = SceneFlow.ConsumePendingMatch()`. **null(Match 씬 직접 Play) → 디버그 요청** 합성: `PresetIndex = LastUsed`, `MatchSeed = _debugSeed/_randomize`. `DebugStarterTeam.EnsureTeam()`.
  2. `controller.EnterFormation()` + `stage.Activate()`(Match 씬 `FormationStage` — 무대 바닥 없음, 실제 맵 위; 배치 구역 표시만) → `MatchEntry`가 상태 폴링으로 감지 → `FormationScreen(Setup, InitialPresetIndex = req.PresetIndex, MatchSeed = req.MatchSeed)` push.
  3. 화면이 draft 로드: `IsValid(PresetIndex) ? Get(PresetIndex) : AutoFill`(빈 프리셋 = 컬렉션 앞 5명 자동 + 기본 작전) → 아군 폰 spawn.
  4. **적 미리보기**(사용자 2026-10-07 유지 — 스타일가이드 §8): `MatchAssembler.PickEnemyPreset(data, seed)` → 적 폰 spawn(**selectable·draggable false**, 팀색 = 적, 이름 라벨 = 적 강조색). 탭 전환(아군 재로드) 시 **적 폰은 유지** — `RespawnPawns`는 아군 폰만 지우고 다시 만듦(S4 `TODO S5` 해소: 무대에 폰 소유 팀 구분 추가).
  - `[SerializeField] bool _debugAutoStart` — 켜면 2~4 건너뛰고 디버그 요청 draft로 바로 전투(기존 디버그 흐름 보존, 자동 검증용).
- Setup 화면 동작(§8.1·§8.5): 하단 리스트 드래그·재배치·팝업·탭·팀 전술 = DeckEdit와 동일. 주 액션 **"전투 시작"**(라인업 0명 = 인라인 안내·거부). 편집은 **이번 매치 한정**(프리셋에 저장 안 함, dirty 표시 없음). 뒤로/Esc(팝업·드래그 없을 때) → 확인 "전투 준비를 취소하고 로비로 돌아갈까요?" → `SceneFlow.LoadLobby()`.
- **전투 시작**(화면 → `MatchLauncher.StartBattle(DeckPresetData draft)`):
  1. 화면이 프리셋 유효 시에만 `IDeckPresets.SetLastUsed(tab)`(저장 아님; AutoFill 탭이면 갱신 안 함) → `OnPrimary(draft 깊은 복사)`.
  2. Launcher: `BattleStartGate`(1회만, Formation에서만 — `_debugAutoStart`면 Booting 허용) → `Build(lineup…, draft.MoveTactic, draft.OpTactic)`(빈 값·잘못된 값 = 기본 전술, team-tactics §7.1)를 **먼저** 시도(실패 = Error 로그 + 아무것도 바꾸지 않음 → 다시 누를 수 있음) → 성공 후 게이트 닫기 + `stage.Deactivate()`(아군·적 미리보기 제거, 편성 카메라 → 관전) → `SpawnTeam` ×2 → `controller.Begin`. 화면 Pop은 다음 프레임 `MatchEntry` 폴링이 처리. `Begin`에 `GameServices.Data` + draft 깊은 복사를 넘겨 TacticEdit용으로 보관(§8.8, S6).
- **적 프리셋 데이터가 없을 때**: 미리보기 없음(빈 리스트) — 전투는 기존 미러 fallback(아군 캐릭터를 X = −XMax에 복제)으로 진행(`SpawnEnemyPreview` 조기 반환 주석). v1 데이터에선 발생 안 함.
- **작전 0개 엔트리**: `FormationDraft.Load`가 클래스 기본 작전을 먼저 채운 뒤 8행 패딩(`LineupDefaults.ClassDefaultSlots`) — §8.7 "빈 리스트 = 클래스 기본"과 일치.
  - **결정성**: `MatchSetup` = f(최종 draft, seed). 편성 단계 폰은 뷰 전용이라 sim과 무관. 적 미리보기와 실제 적 = 같은 `PickEnemyPreset(seed)`.
- **카메라**: Match 씬 `CM_FormationView`(배치 구역 프레이밍, Formation 중 Priority↑) ↔ 기존 관전 카메라(Cinemachine Group Framing). 전투 시작 시 블렌드로 관전 카메라 복귀. (TacticEdit = 관전 카메라 그대로 — S6, UE 2026-07-14.)
- **HUD**: Formation 동안 uGUI `MatchHud`의 라운드/타이머/배속 숨김(`State == Formation`이면 비표시; `_speedButton` 선택 연결). UITK 패널 ↔ HUD Canvas 겹침 순서 = §8.9(S6 결정: UITK 위, TacticEdit 화면은 상단 띠 비움). **TacticEdit 중에는 배속 버튼 비활성**(흐리게 + 클릭 차단 — 실시간 창이라 배속 무의미, first-playable I-3, 2026-10-16).

### 8.7 조립 — `MatchAssembler.Build(data, heroes, IReadOnlyList<LineupEntryData> lineup, int seed, MatchConfig cfg, string moveTactic, string opTactic)`
- lineup 순서대로: `heroes.Get(HeroId)` 없으면 skip + Warn · **중복 HeroId skip + Warn · 최대 5명** → `CombatantFactory.Create(data, hero, 0, (PosX,PosY) clamp PlayerZone)` → `TacticSlots = ResolveTacticSlots(...)`(**빈 리스트 = 클래스 기본 유지**), `Role = ResolveRole(..., fallback = 클래스 기본 역할)`(**축별 fallback**: 빈 축 = 조용히 기본, 알 수 없는 이름 = Warn + 기본). `stance` 기본값 Balanced.
- 적 팀/팀 전술/Tuning = 기존 경로(교전 거리 = `Tuning.EngageHoldMul` 상수). 기존 `Build(data, heroes, seed, cfg)`는 `AutoFill` 경유로 재구현(결과 동일, 기존 테스트 유지).
- `PickEnemyPreset(data, seed)` 공개 — Setup 미리보기와 실제 조립이 **같은 함수** → 표시 = 실제.

### 8.8 TacticEdit (라운드 사이) — *S6 개정 2026-10-08 (UE `match-ui` §14 대조 반영)*
> UE 확정 결정 계승: 화면 1개 + 모드 플래그 · **카메라 = 기존 관전 카메라 그대로**(UE 2026-07-14) · **카운트다운 = `MatchHud` 시간 칸 재활용**(UE 2026-07-15 — 화면 안에 두면 HUD와 겹침) · 편집 즉시 반영 + 만료 시 그전 편집 유지(design §4.3 2026-06-30) · 준비 완료 = 조기 종료 + 이중 호출 방어(UE §14.12) · 필드 클릭 = 선택만(드래그 없음) · 사망 영웅 = 선택 대상 아님(UE §14.1). *초안의 "TacticEdit = `CM_FormationView`" / "확정 시 일괄 Apply" 는 폐기.*

- **`MatchController`**(Match asmdef):
  - `_tacticEditStubSeconds`(2s, `[SerializeField]`) **제거** → `MatchConfig.TacticEditSeconds`(ConstantTable `Match_TacticEdit_Seconds`, fallback 30 — `MatchLauncher.LoadConfig`가 읽음). `MatchConfig` 클래스 주석의 "의도적으로 안 읽음" 문구 정정. 사용 값 = `MatchConfig.TacticEditDuration`(≤0 데이터 = 30 fallback — `TickInterval`과 같은 방어). 타이머는 `Time.deltaTime`(배속 무관, UE 동일). `Update` = `internal Step(float dt)` 위임(EditMode 테스트 seam).
  - `float StateTimeRemaining { get; }` — TacticEdit 동안 남은 초(그 외 0). HUD가 폴링.
  - `Begin(MatchSetup setup, ISimObserver observer, IGameDataProvider data = null, DeckPresetData playerDraft = null)` — 선택 인자 추가(기존 호출·테스트 무변경). Launcher가 `GameServices.Data` + 전투 시작 draft(깊은 복사)를 넘김. 컨트롤러가 **보관 draft** 소유.
  - `DeckPresetData PlayerDraftCopy()` — 보관 draft 깊은 복사(없으면 null). TacticEdit 화면 입력.
  - `bool ApplyPlayerTactics(DeckPresetData draft)` — **TacticEdit 상태에서만**(그 외 = 무시 + false). 실제 적용은 순수 함수 **`MatchAssembler.ApplyTactics(data, setup, draft)`**(EditMode 테스트 대상): draft 엔트리를 HeroId로 Team0 개체와 매칭 → `TacticSlots = ResolveTacticSlots(...)`, `Role = ResolveRole(..., 클래스 기본 fallback)` — **조립(§8.7)과 같은 해석 함수** → `setup.Team0Tactics = ParseTactics(draft.MoveTactic, draft.OpTactic)`(리더 유지, team-tactics §7.2 — 2026-11-13, 옛 HoldMul 재해석). **좌표·라인업 구성은 무시**(배치 잠금). 매칭 안 되는 HeroId = skip(Warn 없음 — 화면이 만든 draft라 정상 경로에선 없음). 성공 시 보관 draft = `draft.DeepCopy()`. sim은 라운드마다 새로 생성되며 `TacticSlots`/`Role`/팀 전술을 읽음 → **다음 라운드에 반영**(라운드 진행 중엔 호출 불가 = 라운드 내 불변).
  - `bool EndTacticEdit()` — **가드**: `State != TacticEdit` → 조용히 false(준비 완료·만료가 같은 프레임에 겹쳐도 두 번째 호출 무해, UE §14.12). 아니면 기존 `AdvanceToNextRound()`. `Update`의 만료 경로도 같은 메서드 경유.
  - `float Team0MaxHp / Team1MaxHp` + `MatchOutcome Outcome`(§8.10) — 판정용.
- **편집 즉시 반영**(UE "pawn 직접 write" 동형): TacticEdit 화면은 draft가 바뀔 때마다(역할·작전 행·▲▼·팀 전술) `ApplyPlayerTactics(draft)`를 호출. 그래서 **만료 경로는 아무것도 할 필요 없음** — 편집은 이미 개체에 반영돼 있음. *(초안의 "확정 경로 2개 모두 Apply → End 순서"는 이 구조로 대체: 만료 시 편집 유실 홀이 구조적으로 없음.)*
- **화면(`FormationScreen`, TacticEdit 모드)**:
  - 입력 draft = `controller.PlayerDraftCopy()` → 두 번째 TacticEdit에도 첫 번째 편집이 보임.
  - **숨김**: 상단 바 전체(← · 제목 · 프리셋 탭 — HUD 헤더 자리 비움, §8.9), 하단 보유 영웅 리스트. **표시**: 3D 필드 선택 · 컨텍스트 팝업(역할 3축 + 작전 8행 ▲▼, 동일) · 최하단 바(팀 전술 2칸 + **"준비 완료"**). (옛 지침 자리 3개는 2026-11-13 삭제 — team-tactics §8.) 팝업 "제외" 버튼 숨김(라인업 잠금).
  - **카메라 전환 없음** — `stage.Activate()` 안 함. 대신 `stage.AttachLiveTokens(tokens)`: 필드 `Clear` → **생존** 아군 `HeroView` transform을 토큰으로 등록(`draggable:false, selectable:true`) → `SetEditable(false)` → 필드 입력만 켬(`_field.enabled = true`; 카메라 Priority·`StageVisuals`(구역 표시) 변경 없음). Dispose 시 `stage.DetachLiveTokens()`(필드 `Clear` + 입력 끔). 토큰 목록 = `MatchLauncher.CollectLiveAllies(List<(string heroId, Transform t)>)`(Team0 중 `CurrentHp > 0`만 — `SpawnTeam`에서 HeroId↔HeroView 기록).
  - **사망 영웅** = 토큰 미등록 → 선택 불가(UE §14.1 "자연 제외" 동형 — 다음 라운드 미참여라 편집 무의미). *(초안의 "흐리게 + 편집 비활성" 대체.)*
  - ~~이름 라벨 없음~~ → **아군 생존 영웅 이름표 표시, HP 바 위**(2026-11-13, 2026-11-16 개정: 화면 픽셀 기준으로 HP 바 위 가장자리에서 간격을 두고 배치 — team-tactics §8.4. 리더 칩(왕관)은 전술과 관계없이 첫 영웅에게). 적 영웅은 이름표 없이 HP 바만, 쓰러진 영웅은 이름표 없음. 선택 표시 = 팝업 헤더(이름·클래스). ⏸ HeroView 선택 링 — 스모크에서 어떤 영웅을 골랐는지 헷갈리면.
  - 팝업 배치(§8.4) 가용 영역 = 화면 상단 **HUD 헤더 높이만큼 제외** ~ 최하단 바 위(`TacticEditTopInsetPx`, 잠정 120px `TODO` 스모크 튜닝).
  - **준비 완료** = 버튼 즉시 비활성(더블 클릭 방어) → `OnPrimary(draft)` → MatchEntry가 `controller.EndTacticEdit()`. 화면 Pop은 다음 프레임 `MatchEntry` 폴링(상태 이탈).
  - **Esc/뒤로**: 팝업 열려 있으면 닫기, 아니면 아무것도 안 함(뒤로 불가 — 만료 = 자동 확정).
- 화면 Dispose(Pop) 중 팝업이 열려 있어도 편집은 이미 적용됨 → 추가 처리 없음.
- ⚠️ combat-ai §11.4 "역할·작전 라운드 간 불변" → "**라운드 내** 불변, TacticEdit에서만 교체"로 정정(§16 — 본 사이클에 반영).
- **결정성**: 라운드 k의 sim 입력 = (seed, 라운드 k 시작 시점 개체 상태) — 편집은 라운드 사이에만 들어감. v2 서버 재시뮬은 라운드별 적용 draft 기록이 필요(§18 백로그 기존 항목).

### 8.9 `MatchEntry` (UI asmdef, `sealed` MonoBehaviour, `[RequireComponent(UiRoot)]`, Match 씬)
- `[SerializeField] MatchController _controller; MatchLauncher _launcher;` — 무대는 `_launcher.Stage`(연결 1곳). `Start`에서 투명한 빈 루트 화면을 먼저 push(ScreenStack 루트는 Pop 불가라 Setup 화면을 pop하려면 필요 · `pickingMode = Ignore` → 화면이 없을 때 HUD 버튼 클릭이 uGUI로 통과) + `IsPointerOverUi` 연결(OnDestroy 해제).
- `Update()`에서 `_controller.State` **폴링** → 전이 감지: Formation 진입 → `Push(FormationScreen(Setup))` / **TacticEdit 진입 → `Push(FormationScreen(TacticEdit))`**(`InitialDraft = controller.PlayerDraftCopy()`, `OnPrimary = _ => controller.EndTacticEdit()`, `OnDraftChanged = d => controller.ApplyPlayerTactics(d)`, 토큰 = `launcher.CollectLiveAllies`) / 각 상태 이탈 → Pop. (이벤트 구독 없음 — match-flow HUD 선례.)
- **HUD ↔ UITK 그리기 순서**(S5에서 이관, 사용자 결정 2026-10-08): **UITK 패널이 HUD 위**(PanelSettings `Sort Order` > HUD Canvas `Sort Order` — 확인 팝업이 HUD를 덮어야 함). 대신 TacticEdit 화면은 **상단 띠를 비워 HUD 헤더(라운드·카운트다운·배속)가 보이게** 하고, 팝업·준비 완료 버튼이 HUD와 겹치지 않게 배치. 스모크 확인 3점: ① TacticEdit 중 HUD 카운트다운 보임 ② 팝업이 HUD 밑에 깔리지 않음 ③ 화면이 없을 때(라운드 진행·MatchEnd) 배속/"로비로" 클릭이 uGUI에 도달.

### 8.10 `MatchHud` 이관 + MatchEnd — *S6 개정 2026-10-08*
- `MatchHud.cs`(+`.meta`) → `Scripts/UI/Match/`로 **`git mv`**(GUID 보존 → Scene 참조 유지). 네임스페이스 `FantasyManager.UI`. UI asmdef는 이미 Match·TMP 참조 → **asmdef 변경 없음**. Match asmdef 쪽 `MatchHud` 참조 없음(확인).
- **시간 칸**: RoundInProgress = 라운드 남은 시간(기존) / **TacticEdit = `StateTimeRemaining`**(같은 `_timerText`, 같은 `mm:ss` 형식 — UE `Txt_Time` 재활용). 상태 라벨 = TacticEdit일 때 "작전 시간"(그 외 기존 표시). 라운드 재개 시 자동으로 라운드 시간으로 돌아감(폴링이라 리셋 불필요).
- **MatchEnd 패널**(design §5, 사용자 결정 2026-10-08 Q1=A — 판정 지금, 보상은 10단계):
  - 판정 = 순수 `MatchVerdict.Judge(hp0, max0, hp1, max1) → MatchOutcome {Win, Lose, Draw}`(Team0 기준, Match asmdef, `MatchState.cs`에 enum 동거). **남은 HP % 정규화 비교**(design §5.3 2026-06-30, 절대 HP 비교 X): `r = hp / max`(max ≤ 0 → 0), `|r0 − r1| ≤ 0.001` → Draw. `MatchController.Outcome`이 누적 HP(`Team0SurvivingHp`)·최대 HP 합(`Stats.MaxHp` 합, 조립 시 1회 계산)으로 호출.
  - 표시: 큰 판정 텍스트 "승리 / 패배 / 무승부"(색 = 성공/위험/경고 — `ui-style-guide.md` 값과 같은 `[SerializeField] Color` 기본값) + 점수 줄 "아군 HP 1234 (62%) · 적 HP 567 (28%)".
  - **"로비로" 버튼**(사용자 클릭 필수 — 자동 이동 없음, design §5.3) → `MatchHud.ReturnToLobby()` → 버튼 즉시 비활성(중복 로드 방어) → `GameServices.SceneFlow.LoadLobby()`(null이면 Error 로그 + 버튼 다시 활성).
  - 보상/승점 = 10단계(자리 없음).
- Formation 상태에선 라운드/타이머 숨김(기존).

---

## 9. 라이프사이클 다이어그램 (Checklist §1)
```
[앱 부팅] GameBootstrap(RIOLM BeforeSceneLoad)
   → Data / Save / Heroes / DeckPresets(Meta) / SceneFlow → GameServices.Register   // 영속, Scene 무관

[Lobby Scene 로드] (Build index 0)
   LobbyEntry.Start → EnsureTeam → LobbyScreen push                // CM_LobbyView
   ├─ Collection push → (HeroDetail push → pop) → pop
   ├─ Formation(DeckEdit) push → stage.Activate (CM_StageView 블렌드, 폰 spawn)
   │      편집(draft) → Save(복사) → 뒤로 → Dispose → stage.Deactivate (폰 정리, 카메라 복귀)
   └─ 매치 시작 → SceneFlow.LoadMatch({PresetIndex, Seed})   ── PendingMatch(영속 서비스)
[Lobby 언로드] UiRoot.OnDestroy → modal·stack.DisposeAll (서비스 이벤트 구독 해제 보장)

[Match Scene 로드]
   MatchLauncher.Start → Consume(or 디버그 합성) → draft 로드 → 적/아군 폰 → controller.EnterFormation
   MatchEntry(폴링) → Formation(Setup) push  (CM_FormationView)
     → 전투 시작 → SetLastUsed → Pop → launcher.StartBattle: 폰 제거 → Build(draft, seed) → HeroView spawn → Begin
   라운드 → RoundEnd → TacticEdit: Formation(TacticEdit) push (관전 카메라 그대로, 생존 HeroView를 토큰으로 — stage.AttachLiveTokens)
     편집마다 ApplyPlayerTactics(즉시 반영) · HUD 시간 칸 = 30s 카운트다운
     → 준비완료(EndTacticEdit) / 만료(컨트롤러 Update → EndTacticEdit) → Pop(DetachLiveTokens) → 다음 라운드
   MatchEnd → HUD 판정(승리/패배/무승부) → "로비로"(클릭) → SceneFlow.LoadLobby
[Match 언로드] 폰/HeroView/개체/sim/스택 파괴. GameServices만 잔존.
```
- **Scene 경계를 넘는 것 = `GameServices`뿐**(`PendingMatch` 포함). draft/폰/화면은 전부 Scene 스코프.
- **draft 수명**: Formation 화면 소유 → Dispose 시 폐기. 탈출 경로 = `IDeckPresets.Save`(복사) / `StartBattle(draft)` / `ApplyPlayerTactics(draft)` 3곳. 매치 중 **보관 draft는 `MatchController` 소유**(Begin에서 받음, Apply 성공 시 갱신, Match 씬 수명).

## 10. 이벤트 인벤토리 (Checklist §2)
| 발행 | 지점 | 모든 경로 일관? | 구독자 (쌍) |
|---|---|---|---|
| `IHeroCollection.Changed` | `Add`/`Remove` 성공 | ✅ 기존 계약 | `CollectionScreen`, `FormationScreen` 리스트 (ctor ↔ Dispose) |
| `IDeckPresets.Changed` | `Save`/`SetLastUsed` 성공 | ✅ 둘 다. 범위 밖 = 거부·미발행 | `FormationScreen` 탭 (ctor ↔ Dispose) |
| `FormationField.TokenSelected` | 포인터 누름 → 토큰 hit | ✅ 드래그 가능/불가 토큰 모두(적 미리보기 제외) | `FormationScreen` (ctor ↔ Dispose) |
| `FormationField.TokenMoved` | 드래그 **놓을 때 1회** | ✅ clamp 후 값. 이동 없는 탭 = 미발행 | `FormationScreen` (ctor ↔ Dispose) |
| UITK `ClickEvent`/`ChangeEvent<T>` | 화면 요소 | — | 각 컨트롤러 (ctor ↔ Dispose) |
| Input `UI/Cancel` | `UiRoot` | — | `UiRoot` (OnEnable ↔ OnDisable) |
| MatchController 상태 / `StateTimeRemaining` / `Outcome` | — | 폴링(이벤트 아님) | `MatchHud`, `MatchEntry` |
| `FormationScreenArgs.OnDraftChanged`(콜백, 이벤트 아님) | TacticEdit 모드 draft 변경(역할·작전 행·▲▼·팀 전술) **모든 경로** | ✅ draft 변경 지점 = `FormationDraft` 변경 메서드 경유 → 화면이 변경 후 1회 호출. 다른 모드에선 null | `MatchEntry`가 `ApplyPlayerTactics`로 연결 |
- **경로 일관성**: 프리셋 저장 = DeckEdit "저장" 1경로(Setup 전투 시작 = `SetLastUsed`만, 의도). TacticEdit 종료 = 준비 완료/만료 **둘 다 `EndTacticEdit` 경유**(상태 가드로 이중 호출 무해), 편집 적용은 종료와 무관하게 **변경 즉시**(만료 시 유실 없음). 전투 시작 = 버튼/`_debugAutoStart` **양쪽 모두 `StartBattle` 경유**.
- **Scene 언로드 안전망**: 영속 서비스 이벤트를 Scene 스코프 컨트롤러가 구독 → `UiRoot.OnDestroy`의 `DisposeAll` 필수. `FormationField`(Scene 오브젝트) 이벤트는 화면과 같은 Scene 수명 — Dispose에서 해제(파괴 순서 무관하게 C# `-=`는 안전).

## 11. 시스템 간 통신 (Checklist §3)
```
GameServices.Heroes/Data ──read──► Collection / HeroDetail / FormationScreen / LineupDefaults
GameServices.DeckPresets ◄─Save/SetLastUsed─ FormationScreen ─Get(복사)─►
LobbyScreen ──MatchRequest{Preset,Seed}──► SceneFlow.PendingMatch ──[Scene 로드]──► MatchLauncher.Consume
FormationScreen ◄──TokenSelected/TokenMoved── FormationField ◄──폰/HeroView transform── FormationStage/Launcher
FormationScreen(Setup) ──onStartBattle(draft)──► MatchLauncher.StartBattle ──► MatchAssembler.Build ──► MatchController.Begin
FormationScreen(TacticEdit) ──OnDraftChanged→ApplyPlayerTactics / OnPrimary→EndTacticEdit (MatchEntry가 연결)──► MatchController
MatchLauncher.CollectLiveAllies ──(heroId, HeroView transform)──► MatchEntry ──► FormationStage.AttachLiveTokens
MatchEntry ──폴링──► MatchController.State
MatchHud ──폴링──► MatchController.State/RoundTimeRemaining/StateTimeRemaining/Outcome
MatchHud "로비로" ──► SceneFlow.LoadLobby
```
- 크로스 Scene = `SceneFlow.PendingMatch` 1곳(1회성). **Lobby→Match로 넘기는 건 "어떤 프리셋 + 시드"뿐**, draft는 Match가 서비스에서 다시 읽음.
- `GameServices` 정적 접근 = `LobbyEntry` / `MatchEntry` / `MatchLauncher` / `MatchHud.ReturnToLobby` 진입점에서만. 컨트롤러는 ctor 주입(단위 테스트 가능).

## 12. Mental Simulation (Checklist §4)
> 신규 세이브, Lobby Scene Play.
- 부팅 → 서비스 등록, 프리셋 3슬롯 빈 상태. 로비 → 스타터 3명 지급(Add → AcquiredAt 스탬프). ✅
- **컬렉션** → 카드 3장(획득순). Mage 필터 → 1장. 탭 → 상세(1세대, 부모 없음). Esc → 컬렉션 → Esc → 로비. ✅
  - "wait, 뒤로 갈 때 `Changed` 구독 해제?" → Pop = Dispose = `-=`. ✅
- **덱 편집** → 로딩 없이 CM_StageView 블렌드, 평지 무대. 탭1(빈) → 필드 비어 있음. 리스트에서 Warrior 탭 → 무대에 캡슐 + per-hero 패널(클래스 기본). 캡슐 드래그 → 구역 끝에서 멈춤(clamp) → 놓음 → `TokenMoved` → draft 갱신 + dirty. 작전 슬롯0 조건 변경. 탭2 클릭 → 확인 팝업 → 취소. **저장** → Save(0). 뒤로 → 무대 비활성, 로비 카메라 복귀. ✅
  - "wait, 패널 위에서 드래그하면 캡슐이 움직이나?" → `IsPointerOverUi` true → 필드 무시. ✅
  - "wait, 저장 후 계속 편집하면 저장본도 바뀌나?" → 깊은 복사. ✅
- **매치 시작** → `LoadMatch({0, seed})` → Match 로딩. Launcher: draft = 프리셋0(Warrior 1명) → 실제 맵에 아군 폰 + 적 폰(PickEnemyPreset(seed)). Formation(Setup) 표시. Archer 추가(transient) → 드래그. **전투 시작** → SetLastUsed(0) → 폰 제거 → Build(draft, seed) → HeroView 2 + 적 → 라운드0. ✅
  - "wait, 미리보기 적과 실제 적이 같나?" → 같은 `PickEnemyPreset(seed)`. ✅
  - "wait, 덱 편집(평지) 좌표가 실제 맵에서 떠 있거나 묻히나?" → 2D 저장 + 배치 시 `Ground.SampleHeight`(v1 평지 = 0). ✅
- 라운드0 시간 만료(전멸 없음) → RoundEnd → TacticEdit: 카메라 **그대로**, HUD 시간 칸 "00:30"→ 감소, 상태 라벨 "작전 시간". Formation(TacticEdit) push: 상단 바·하단 리스트 없음, 생존 HeroView만 토큰. Archer 클릭 → 팝업(HUD 헤더 아래 영역) → Target=LowestHp → `OnDraftChanged` → `ApplyPlayerTactics` → Archer 개체 즉시 교체. 시간 만료 → 컨트롤러 `EndTacticEdit` → 라운드1 시작 → 다음 프레임 MatchEntry Pop(DetachLiveTokens) → HUD 시간 칸 = 라운드 시간. Archer는 LowestHp로 라운드1. ✅
  - "wait, 사망한 Warrior를 클릭하면?" → 토큰 미등록 → 빈 필드 클릭 = 팝업 닫기. ✅
  - "wait, 준비 완료와 만료가 같은 프레임이면?" → 먼저 온 쪽이 상태를 바꿈, 두 번째 `EndTacticEdit` = 가드로 false. 라운드 2번 넘어가지 않음. ✅
  - "wait, 라운드1 후 두 번째 TacticEdit 화면에 첫 편집이 보이나?" → 입력 = `PlayerDraftCopy()`(Apply 성공 시 갱신됨). ✅
- 라운드2(최종) 종료 → MatchEnd: HUD 판정 "승리"(아군 62% vs 적 28%) + "로비로" → 클릭 → 버튼 비활성 → `LoadLobby` → Lobby 재로드 → 새 스택. ✅
  - "wait, MatchEnd에서 UITK 루트가 클릭을 막나?" → 빈 루트 `pickingMode = Ignore`, 다른 화면 없음 → uGUI로 통과(스모크 확인 ③). ✅
- **Match 씬 직접 Play** → Consume null → 디버그 합성(LastUsed/AutoFill) → Setup 화면(또는 `_debugAutoStart`로 즉시 전투). ✅
- "wait, 프리셋 영웅이 (9단계 이후) 삭제되면?" → draft 로드·Build 양쪽에서 skip + Warn. ✅

---

## 13. 단위 테스트 계획 (EditMode)
- `DeckPresetService`: 크기 보정(0→3) / Save·Get 깊은 복사 / 범위 밖 거부·미발행 / Changed / SaveData round-trip(JsonUtility).
- `HeroCollection`: Add 스탬프(0일 때만) / `GetAll` 순서 = AcquiredAt→HeroId(삭제 후 추가해도 불변) / 구 세이브(0) 처리.
- `LineupDefaults.CreateDefault` ↔ `CombatantFactory.LoadAiData` **동일 결과**(드리프트 차단) · `AutoFill` 좌표 = 기존 코드 배치 · `NextFreeSlot`.
- `MatchAssembler.Build(lineup)`: 순서/좌표 · clamp · 삭제 영웅 skip · 작전/역할 override · 같은 입력 → 같은 setup · 기존 `Build` 결과 불변(회귀).
- `SimWorld.FromWorld(ToWorld(p)) == p`(왕복).
- `SceneFlow.ConsumePendingMatch` 1회성.
- `ScreenStack`(가짜 컨트롤러): Push/Pop 순서, Pop 시 Dispose 1회, 루트 Pop 불가, OnShow/OnHide 순서, DisposeAll.
- `MatchAssembler.ApplyTactics`(순수): HeroId 매칭 교체(작전·역할) / 좌표 무시 / 미매칭 skip / Team0Tactics 교체(리더 유지) / 빈 작전 리스트 = 클래스 기본 / 조립 결과와 동일 해석(같은 draft로 Build한 개체와 TacticSlots·Role 일치).
- `MatchController`(AddComponent EditMode): `ApplyPlayerTactics` TacticEdit 외 무시(false) / `EndTacticEdit` 가드(TacticEdit 외 false, 두 번째 호출 false + 라운드 1번만 증가) / `PlayerDraftCopy` 깊은 복사 + Apply 후 갱신.
- **결정성**: 같은 seed + 같은 라운드 간 draft 기록 → 같은 매치 결과 · 라운드 사이 Apply가 다음 라운드 결과를 바꿈(적용됨 증명).
- `MatchVerdict.Judge`: 비율 승/패 · 절대 HP는 지지만 비율은 이기는 경우(정규화 증명) · ±0.001 이내 Draw · max 0 처리.
- (EditMode 불가 — 스모크로) 포인터 드래그/피킹, 카메라 블렌드, UITK 레이아웃.

## 14. 구현 슬라이스 (각 끝 = CLI 검증 · S2/S4/S5/S6 끝 = Play Mode 스모크)
1. **S1 데이터·흐름(비 UI)** — DTO/`SaveData`/`AcquiredAtTicks` · `IDeckPresets`+`DeckPresetService` · `LineupDefaults` · `SceneFlow` · 등록 · `ResolveTacticSlots/ResolveRole` · `MatchAssembler.Build(lineup)`+`PickEnemyPreset` · `SimWorld` 확장 + `IGroundHeightSampler`/`FlatGround`. 테스트 §13.
2. **S2 UITK 기반 + 로비** — Theme/Components USS · ScreenStack/Controller/Modal/Catalog/UiRoot · `LobbyEntry` + `LobbyScreen`. Lobby Scene·PanelSettings·Catalog·폰트 = 빌드시트. → 스모크: 로비 + 버튼 + Esc.
3. **S3 컬렉션 + 영웅 상세**. → 스모크: 필터/정렬/상세/뒤로.
4. **S4 편성 필드 + DeckEdit** — `FormationField`/`FormationPawn`/`FormationStage` + `FormationScreen`(DeckEdit) + 로비 무대. → 스모크: 무대 전환·드래그·저장·확인 팝업.
5. **S5 Setup + 핸드오프** — `MatchState.Formation` · Launcher 흐름 · `MatchEntry` · Setup 모드 · 전투 시작. → 스모크: 로비→매치(미리보기=실제)→전투.
6. **S6 TacticEdit + HUD** — 30초 실구현(HUD 시간 칸) · `ApplyPlayerTactics`(즉시 반영) + `EndTacticEdit` 가드 · TacticEdit 모드(관전 카메라, 생존 HeroView 토큰) · `MatchHud` 이관 + MatchEnd 판정 + 로비로 · combat-ai §11.4 정정. → 스모크: 로비→편성→라운드×3(TacticEdit 2회)→판정→로비 전체 루프 1회 + HUD↔UITK 3점(§8.9).

## 15. 빌드시트 핸드오프 (Editor 작업 = 사용자)
> UXML/USS/C#은 Claude 작성. 아래 **에셋/Scene만** Editor. 슬라이스별 상세 트리(RectTransform 없음 — 3D/UIDocument 위주)는 해당 슬라이스 산출물에 첨부. **트리 표기 규칙: 들여쓴 하위 항목이 `(컴포넌트)`면 같은 GameObject에 Add Component, `[GameObject]`면 자식 오브젝트.**
1. **PanelSettings ×2**(S2/S5): `Create > UI Toolkit > Panel Settings Asset` → `UI/LobbyPanelSettings`, `UI/MatchPanelSettings`. Scale With Screen Size, 1920×1080, Match 0.5.
2. **UiScreenCatalog**(S2): `Create > FantasyManager > UI Screen Catalog` → `UI/UiScreenCatalog.asset`, 슬롯마다 UXML/USS 드래그.
3. **Lobby Scene**(S2 기본, S4 무대 추가): §5.1 트리. `FormationStage`: Plane(아레나 크기 = ConstantTable 좌표 × 0.01), 구역 표시(반투명 Quad), `CM_StageView`(구역 프레이밍), `FormationPawn` 프리팹 드래그.
4. **Match Scene**(S5, S6은 "로비로" 버튼만 추가):
```
[GameObject] MatchUI                 (UIDocument: Panel Settings = LobbyPanelSettings 재사용 가능 — 해상도 설정 동일)
   (UiRoot)       Catalog = UiScreenCatalog
   (MatchEntry)   Controller = MatchController / Launcher = MatchLauncher   (무대는 Launcher.Stage에서 가져옴 — 연결 1곳)
[GameObject] FormationStage          Position (0,0,0) — Match 아레나 원점 (로비와 달리 이동 없음)
   (FormationStage)  Field = 이 오브젝트 / Stage Cam = CM_FormationView / Pawn Prefab = FormationPawn
                     Pawn Root = PawnRoot / Stage Visuals = StageVisuals / Scale 0.01 / Active 20 / Inactive 0
   (FormationField)  Camera = Main Camera / Scale 0.01 / Pick Radius 60 / Drag Threshold 8 ← **FormationStage 오브젝트 자체에** (StageVisuals 아래 금지 — 전투 중 꺼짐, first-playable I-2)
   [GameObject] StageVisuals         (ZoneIndicator만 — Ground 없음: 실제 맵 바닥 사용)
      [GameObject] ZoneIndicator     Quad, Position (-6, 0.01, 0) Rotation (90,0,0) Scale (8,14,1), M_ZoneIndicator, Mesh Collider 삭제
   [GameObject] PawnRoot
[GameObject] CM_FormationView        Cinemachine Camera  Position (0.5, 24, -15)  Rotation (60, 0, 0)
   (CinemachineCamera) Priority Enabled ✓ 0 / Lens Vertical FOV 45 / Position·Rotation Control 없음 — 스모크로 확정(2026-10-08; 초안 (0.5,17.2,-12.05)/55°/40은 구역이 잘림)
                       (좌 = 배치 구역 world X −10..−2, 우 = 적 프리셋 world X 8..11; 맵 바닥은 world Y = 0 이어야 함 — FlatGround)
(기존) Main Camera 에 (CinemachineBrain) 있는지 확인 — 관전 카메라가 이미 Cinemachine이므로 보통 있음
(기존) EventSystem 없으면 추가 (Input System UI Input Module)
(기존) MatchLauncher  새 필드: Stage = FormationStage (필수 — 없으면 편성 입력 불가) / Debug Auto Start = 끔
(기존) MatchHud       새 필드(선택): Speed Button = 배속 버튼 GameObject (편성 중 숨김; 없으면 라벨만 숨김)
(기존) 관전 카메라     Cinemachine Priority > 0 (예: 10) 이어야 편성 카메라(0)와 전환됨
```
   **S6 추가분**(`MatchHud` 이관 후 스크립트 참조는 GUID 보존이라 그대로 — Missing이면 알려줄 것):
```
(기존) Hud (Canvas)     Sort Order 0 유지
(에셋) UI/LobbyPanelSettings.asset   Sort Order 0 → 10 (MatchUI UIDocument가 공유 — UITK가 HUD 위; 로비는 Canvas 없음)
(기존) Hud
   (기존) MatchEndPanel   (평소 비활성 — 코드가 MatchEnd에 켬)
      [GameObject] Txt_Verdict   TMP  Font = Txt_MatchEnd와 동일 / Size 72 / Bold / Center   ← MatchHud.Verdict Text
                                 anchor middle-center / anchoredPosition (0, 100) / sizeDelta (600, 120)
      (기존) Txt_MatchEnd          점수 줄 (내용만 코드가 바꿈)                              ← MatchHud.Match End Text
                                 anchoredPosition (0, 0)→(0, -20) / sizeDelta (200, 50)→(1000, 60) / Size 36 (점수 줄이 길어짐)
      [GameObject] Btn_Lobby     Button + Image  sizeDelta (320, 80) / anchor bottom-center / anchoredPosition (0, 120)
         [GameObject] Text (TMP) "로비로" / Size 36 / Center
         (Button OnClick) → Hud · MatchHud.ReturnToLobby                                ← MatchHud.Lobby Button
   (기존) Btn_Speed       OnClick = MatchHud.CycleSpeed 확인 (Missing이면 다시 선택)
```
   **TMP 한글 폰트**(uGUI HUD — UITK용 `NotoSansKR-Regular SDF`(Text Core)는 TMP에서 사용 불가): TTF 우클릭 `Create > TextMeshPro > Font Asset > SDF` → `NotoSansKR-Regular TMP SDF`(Atlas Population = Dynamic) → `TextMesh Pro/Resources/TMP Settings.asset` **Fallback Font Assets**에 등록(HUD 텍스트별 폰트 교체 불필요).
   (이름은 기존 HUD 규칙 `Txt_*`/`Btn_*`. `Txt_Verdict`·`Btn_Lobby` 위치는 기존 패널 레이아웃에 맞춰 조정 가능 — 코드는 Inspector 참조로만 찾음.)
5. **FormationPawn 프리팹**(S4): 캡슐 + 선택 링(평면 원) + `FormationPawn` 컴포넌트.
6. **폰트**(S2): Noto Sans KR TTF(Google Fonts) 임포트 → TTF 우클릭 **`Create > Text Core > Font Asset > SDF`**(TMP Font Asset 아님, Atlas = Dynamic) → 카탈로그 `Body Font` 슬롯.
7. **Build Settings**(⚠️ `EditorBuildSettings.asset` — 승인 후): Lobby(0), Match(1).

## 16. Spec 동기화 대상 (같은 사이클 정정)
- `match-flow.md` §2(Formation 상태 추가, TacticEdit 실구현) / §3.2(컬렉션 앞 5명 → draft, 결정적 순서) / §10(HUD 위치·로비 버튼) / §11(런처 = 핸드오프 + 편성) / §7.1(SimWorld 확장).
- `combat-ai.md` §11.4 역할 불변 → "라운드 내 불변, TacticEdit 교체".
- `hero-data-model.md` — `AcquiredAtTicks` + `GetAll` 순서 계약.
- migration §7 8·9단계 문구(ADR 2026-09-30).
- CLAUDE.md Folder Structure `Scenes/ Lobby, Match, DeckEdit` → DeckEdit 씬 없음(로비 무대) — 다음 CLAUDE.md 수정 시.

---

## 17. Open Questions (Checklist §5)

**이번 단계 차단 항목: 없음** — 아래 ✅ 확정으로 S1 착수 가능(GO 대기).

**✅ 확정**
- ✅ 8단계 한 사이클 + 획득 UI(가챠/영입/브리딩/재화바) 9단계 (사용자 2026-09-30, ADR).
- ✅ UITK 단일 UIDocument + ScreenStack (사용자 2026-09-30, ADR).
- ✅ Q1/Q2 **3D 편성** — 덱 편집 = **로비 임시 평지 무대(로딩 0)**, Setup/TacticEdit = **Match 실제 맵**, 배치는 **2D 저장 + 높이 배치 시 보정** (사용자 2026-09-30, ADR).
- ✅ Q3 프리셋 교체 = 상단 탭 3개.
- ✅ Q4 UXML 참조 = `UiScreenCatalog` ScriptableObject.
- ✅ Q5 획득순 = `HeroInfo.AcquiredAtTicks` + 동률 HeroId, `GetAll` 결정적 순서.
- ✅ Q6 한국어 라벨 + Noto Sans KR.
- ✅ Q7 영웅 상세 = 표시 전용.
- ✅ 맵 구조 = v1 Match 씬 1개(맵 내장).
- ✅ (UE 계승) 필터 클래스+등급 / 정렬 획득·등급·세대 / 등급 = `CharacterTable.Grade` / 프리셋 = 라인업+배치+전술 3슬롯 / 매치 진입 = 최근 프리셋 / Setup 편집 transient / 미저장 전환·닫기 = 확인 팝업 / 가계도 = 직계 부모 / 팀 지침 v1 = CombatStance만.

**⏸ 보류**
- ⏸ 장애물 안 배치 스냅(`NavMesh.SamplePosition`) — v2 NavMesh 도입 시.
- ⏸ 덱 편집 무대의 지형 윤곽 표시 · 맵 씬 additive 분리 — v3 다중 맵 도입 시.
- ⏸ `FantasyManager.Formation` asmdef 분리 — v2 배치 보정 도입 시.
- ⏸ dirty 정밀화(내용 비교) — v1 플레이테스트에서 팝업이 거슬릴 때.
- ⏸ 작전 슬롯 ▲▼/추가·삭제 — v1 후반 작전 튜닝 시.
- ⏸ 역할/작전 한글 표시명 테이블 — S4 스모크 후(enum 이름이 읽기 불편하면).
- ⏸ 능력치 강/중/약 색 코딩(현재 단색 막대, `StatTiering.TierOf` 3분위 보관 중) — 스탯 등급 기획 시.
- ⏸ 비동기 Scene 로드 + 로딩 화면 — Addressables 도입 시(v2).
- ⏸ SSR 그라디언트 · Rajdhani/Cinzel 폰트 — 아트/폰트 확보 시.
- ⏸ TacticEdit 3D 탭 선택 외 포트레이트 스트립 — S6 스모크에서 탭 선택이 불편하면.
- ⏸ TacticEdit HeroView 선택 링(현재 선택 표시 = 팝업 헤더) — S6 스모크에서 선택 대상이 헷갈리면.
- ⏸ `TacticEditTopInsetPx`(잠정 120) — S6 스모크 튜닝.
- ⏸ MatchEnd 결과 연출(애니메이션)·보상 표시 — 10단계(보상) / v2(연출).
- ✅ **S6 UE 대조 반영(사용자 2026-10-08)**: TacticEdit 카메라 = 관전 카메라 그대로 / 카운트다운 = `MatchHud` 시간 칸 / 편집 즉시 반영 / `EndTacticEdit` 가드 + 준비 완료 버튼 즉시 비활성 / 사망 영웅 선택 불가 / HUD↔UITK = UITK 위 + TacticEdit 상단 띠 비움 / MatchEnd 판정(정규화 HP %) 지금 · 보상 10단계.

**S6 차단 항목: 없음** — GO 대기.

## 18. v2+ 백로그
- ~~리스트→필드 드래그 추가~~(v1 승격 2026-10-07, §8.3) · 영웅 비교 뷰 · 컬렉션 성격 필터(인자 시스템 후).
- 프리셋 이름 편집 · 밴픽 로스터(~20) · 상황별 자동 스왑 · 동기 PvP Setup(상대 전술 표시, 60초).
- 서버 재시뮬 입력 = (draft + seed) + 라운드별 `ApplyPlayerTactics` 기록 — v2 결정성 계약.
- 가계도 전체(4세대) · 상속 출처 색 · 교배 결과 화면(9단계에서 상세 재사용).
- 다크 UI 테마 · 로비 이벤트/배너 · 비동기 로딩.
- (§19 토스트) 대기열이 길 때 처리(v2 서버 알림·퀘스트/업적 도입 시 — 예: 대기 3개 이상이면 유지 시간 단축, 같은 종류 "외 N건" 묶기) · 토스트 탭해서 바로 닫기 · 여러 줄 동시 표시(쌓기) · 행동 버튼이 붙은 토스트("되돌리기") · `ShowAlert`/`ShowReward` 공용 팝업(style-guide §9의 나머지).

---

## 19. 공용 토스트 (T1, 2026-11-21)

> 짧은 결과 문구("저장했습니다." 등)를 화면 위에 잠깐 띄웠다가 저절로 사라지게 하는 **공용 컴포넌트 1개**. style-guide §9 "토스트는 화면마다 만들지 않고 공용 컴포넌트로"의 구현. 각 화면은 `Show(text, kind)`만 부른다.
> **왜 지금**: 편성 화면의 `status-label`이 아래 바 안에 있어서 문구가 들어오면 전술 설명 레이아웃을 밀어낸다(2026-11-21 Play Mode). 같은 `status-label` 패턴이 획득 화면 5곳에도 있어 한 번에 통일한다.

### 19.1 결정 (사용자 2026-11-21)
| 항목 | 결정 |
|---|---|
| 표시 시간 | **1.8초 유지 + 0.3초 페이드아웃** (나타날 때 0.15초 페이드인 — 1.8초 안에 포함) |
| 연달아 뜰 때 | **대기열, 상한 없음** — 앞 토스트가 다 사라진 뒤 다음 것을 보여 줌. 같은 문구는 한 번만 등록(연타 방지) (§19.4) |
| 성공/실패 구분 | **아이콘만 색 구분** — 배경·글자는 같음. 성공 = `✔` `--color-win`, 실패 = `!` `--color-lose` |
| 범위 | **`status-label` 6곳 전부** — 편성 / 가챠 / 영입 / 브리딩 / 영입 시작 팝업 / 교배 시작 팝업. 라벨은 6곳 모두 없앤다 |
| 시작 팝업 막힘 사유 | **토스트로** — 시작 버튼은 흐리게 보이되 클릭 가능, 막힌 채 누르면 사유 토스트 (§19.5.1). UE `genetics.md` "회색 + 클릭 가능 → 토스트"와 같은 패턴 |

### 19.2 구조
```
rootVisualElement
  ├─ #screen-layer
  ├─ #modal-layer
  └─ #toast-layer   ← 신규. 맨 마지막에 add = 확인 팝업 딤보다 위에 그림. picking-mode Ignore
        └─ .toast (알약 1개, 재사용)
              ├─ Label .toast-icon   ("✔" / "!")
              └─ Label .toast-text
```
- **`ToastLayer`**(UI/Framework, `sealed`, 순수 C#): ctor(`VisualElement layer`) — 패널 없이 테스트 가능(`ModalLayer`와 같은 방식). 알약 요소 3개는 **ctor에서 C#으로 만들고 USS 클래스만 붙인다** — 요소가 3개뿐이라 UXML·카탈로그 칸을 두지 않음(Editor 배선 0). 모양은 전부 USS.
  - `void Show(string text, ToastKind kind)` — 화면이 부르는 유일한 호출. `void Advance(float frameSeconds)` — `UiRoot.Update` 전용 프레임 입력(§19.4 시계).
  - `void DisposeAll()` — 대기열·현재 토스트 비우고 숨김, 타이머 정지. 멱등.
  - 테스트 시임(`internal`): `void Tick(float seconds)` · `string CurrentText`(없으면 null) · `ToastKind CurrentKind` · `bool IsVisible` · `int PendingCount` · `string LastAcceptedText`(마지막으로 받아들인 `Show` 문구 — 대기열에 있어도).
- **`ToastKind`**(enum, `ToastLayer.cs` 안 — 이 타입에만 쓰임): `Success`, `Failure`.
- **`UiRoot`**: `#toast-layer` 생성(다른 두 레이어와 같은 `CreateLayer`) + `ToastLayer` 소유 + `public ToastLayer Toast`(lazy·멱등 빌드, `Stack`/`Modal`과 같음). 루트 교체 시 세 레이어 모두 새 루트로 이동. `OnDestroy` 순서 = **토스트 → 모달 → 스택** `DisposeAll`.
- **화면 주입**: 아래 6개 Args에 `public ToastLayer Toast;` 추가. `LobbyEntry`/`MatchEntry`가 `ui.Toast`를 넣고, 두 시작 팝업은 부모 화면(`RecruitScreen`/`BreedingScreen`)이 자기 `Toast`를 넘긴다.
  `FormationScreenArgs` · `GachaScreenArgs` · `RecruitScreenArgs` · `BreedingScreenArgs` · `RecruitStartPopupArgs` · `BreedingStartPopupArgs`
  - `Toast == null`이면 화면 헬퍼가 `Log.Warn("{화면}: ToastLayer missing — '{text}' not shown.")` 후 무시(배선 누락은 눈에 띄게, 크래시는 없이). EditMode 테스트는 `new ToastLayer(new VisualElement())`를 넣는다.

### 19.3 모양 (USS, `Components.uss`)
- 기존 UI와 같은 계열(2026-11-23 스모크 피드백으로 개정 — 목업의 반투명 알약은 "따로 노는" 느낌이라 기각): 편성 힌트 라벨(`.field-hint`)과 같은 **band 단색 사각 판** + 영웅 카드의 클래스 띠처럼 **왼쪽 6px 종류색 띠** + 밝은 글자 + 왼쪽 아이콘.
- `.toast`: `position: absolute` · 가로 가운데(`left:0; right:0` 안에서 `align-self: center` — 구현이 편한 방식으로) · `bottom: 300px`(편성 화면 아래 리스트 위. Play Mode 확인 2026-11-24) · `max-width: 70%` · 글자 줄바꿈 허용 · 모서리 0 · padding 10px 24px(왼쪽 18px) · 배경 `--color-band` · 아래 2px `--color-band-line` · 왼쪽 띠 `.toast--success` → `--color-win`, `.toast--failure` → `--color-lose` · `picking-mode: Ignore`(요소 3개 모두 C#에서 지정).
- `.toast-text`: 22px · `--color-panel`(힌트 라벨과 같은 글자색).
- `.toast-icon`: 22px · 굵게 · `.toast--success` → `--color-win`, `.toast--failure` → `--color-lose`. 아이콘과 글자 사이 10px.
- 페이드: `.toast` 기본 `opacity: 0; transition-property: opacity; transition-duration: 0.3s`, `.toast--visible` = `opacity: 1; transition-duration: 0.15s`(도착 상태의 duration이 쓰이므로 들어올 때 0.15초, 나갈 때 0.3초). C#은 클래스만 토글한다.
- 새 토큰 없음 — 기존 `--color-band` · `--color-band-line` · `--color-win` · `--color-lose` · `--color-panel`만 사용.
- **글리프 확인**: `✔`(U+2714)가 Noto Sans KR 아틀라스에 없을 수 있다 → 스모크 확인 항목. □로 보이면 아틀라스에 글자 추가(사용자 Editor 작업, 2026-11-21 Black 아틀라스 추가와 같은 절차). `!`는 기본 ASCII라 문제없음.

### 19.4 타이밍과 경계 (Checklist §6)
**시계** (2026-11-21 리뷰 HIGH 반영 개정): `UiRoot.Update`가 매 프레임 `Toast.Advance(Time.unscaledDeltaTime)`을 부르고, `Advance`는 dt를 **최대 0.25초로 잘라** `Tick`에 넘긴다(`Advance` = public 프레임 입력, `Tick` = internal 자르지 않는 시임). 실제 시간이라 `Time.timeScale`과 무관하다(v1은 `timeScale`을 쓰지 않음 — 전투 중 옵션 메뉴 같은 일시정지에서도 토스트가 뜰 일은 없다고 봄). 0.25초 상한 덕분에 에디터·기기가 잠깐 멈춘 뒤에도 유지 1.8초가 한 번에 끝나지 않는다. 토스트가 없으면 아무것도 하지 않는다. 테스트는 `Tick`을 직접 부르고, 상한은 `Advance`로 확인한다. *기각: UITK 스케줄러(`schedule.Execute().Every()` + Pause/Resume) — 다시 켤 때 첫 `deltaTime`에 쉬던 시간이 들어올 수 있어 토스트가 깜빡하고 사라질 위험(초안).*

**한 토스트의 수명** (현재 토스트 = 최대 1개)
1. **표시 시작**: 문구·아이콘·종류 클래스 설정 → `.toast--visible` 추가 → 유지 타이머 **1.8초**를 이 순간부터 잰다(페이드인 0.15초 포함).
2. 유지 타이머 ≤ 0 → `.toast--visible` 제거(0.3초 페이드아웃 시작) → 페이드 타이머 **0.3초**.
3. 페이드 타이머 ≤ 0 → 현재 토스트 없음. 대기열이 있으면 **같은 Tick 안에서** 맨 앞을 꺼내 1로. 없으면 타이머 정지.
- 한 `Tick`의 dt가 남은 시간보다 커도 단계를 하나만 넘긴다(긴 프레임 뒤 문구가 안 보이고 건너뛰는 일 방지). 잘린 시간은 버림.
- 한 토스트 = 2.1초. 대기열에 상한이 없으므로 N개가 한꺼번에 오면 마지막 문구는 약 2.1×N초 뒤 사라진다(예: 서버 알림·업적 10개 = 약 21초). v1에서 이렇게 몰리는 경로는 없다 — 몰릴 때의 처리(빨리 넘기기·묶어 보이기)는 §18 백로그.

**`Show(text, kind)` 규칙** (위에서부터 처음 맞는 것 하나)
| 상황 | 동작 |
|---|---|
| `text`가 null·빈 문자열·공백뿐 | 무시(로그 없음). 예전 `SetStatus(string.Empty)` 지우기 호출은 **없앤다**(§19.5) |
| 현재 토스트 없음 | 즉시 표시 시작 |
| 현재 토스트와 **문구·종류가 같음** (유지 중이든 페이드 중이든) | 대기열에 넣지 않고 현재 것을 다시 표시 시작(유지 1.8초 리셋, 페이드 중이면 다시 나타남). 같은 실패를 연타해도 쌓이지 않음 |
| 대기열 **어딘가에** 문구·종류가 같은 항목이 이미 있음 | 무시(자리 유지 — 앞으로 당기거나 뒤로 보내지 않음). A·B를 번갈아 연타해도 A·B 한 번씩만 남음 |
| 그 밖 | 대기열 맨 뒤에 추가. **상한 없음**(사용자 2026-11-21 — 서버 알림·퀘스트·업적이 한꺼번에 와도 버리지 않음) |
- 중복 판단 = 문구(`string.Equals`, Ordinal)와 종류가 **둘 다** 같을 때. 같은 문구라도 성공/실패가 다르면 별개. 이미 표시가 끝나 사라진 문구는 기억하지 않는다 — 다 사라진 뒤 같은 문구가 오면 새로 뜬다.
- 따라서 대기열에는 같은 항목이 두 번 들어가지 않고, 연타로 늘어날 수 있는 길이는 서로 다른 문구 수까지다.

**스코프**: 토스트는 **Scene 수명**(UiRoot 소유)이다. 화면 Push/Pop·Dispose·확인 팝업 열림과 무관하게 끝까지 보인다 — 의도(예: "저장했습니다." 직후 뒤로가기 → 로비에서 마저 사라짐). 토스트는 문구만 들고 있고 화면 콜백을 잡지 않으므로 화면이 먼저 사라져도 안전. Scene 언로드 = `UiRoot.OnDestroy` → `DisposeAll`로 소멸(Lobby→Match로 넘어가지 않음).
**입력**: 토스트는 클릭·드래그를 막지 않고(`picking-mode: Ignore` 전부) 뒤로가기(`UI/Cancel`)도 소비하지 않는다. `IsPointerOverUi`는 레이어 3개를 모두 무시해야 한다(편성 필드 드래그가 토스트 아래에서도 동작).

### 19.5 호출 지점 이전
| 화면 | 지금 | 바뀐 뒤 |
|---|---|---|
| `FormationScreen` | `SetStatus(LineupFullText)` ×2 · "필드 바닥 위에 놓아 주세요." · 전투 시작 막힘 "영웅을 1명 이상…" · 저장 막힘 "영웅을 1명 이상…" · "저장에 실패했습니다." | `Toast(…, Failure)` |
| | `SetStatus("저장했습니다.")` | `Toast(…, Success)` |
| | `SetStatus(string.Empty)` ×2 (화면 진입 · `OnDraftChanged`) | **삭제** — 토스트는 스스로 사라진다. draft를 바꿔도 직전 실패 토스트는 끝까지 보임(최대 2.1초, 의도) |
| `GachaScreen` | 뽑기 실패 `SetStatus(AcquisitionText.Of(reason))` / 성공·진입 시 `SetStatus(null)` | 실패 = `Toast(…, Failure)` / 지우기 호출 삭제 |
| `RecruitScreen` · `BreedingScreen` | 수령·즉시 완료 실패 → `_actionError` 저장 → `Refresh`가 라벨에 표시, 다음 행동·`OnShow`에서 지움 | 실패 = `Toast(…, Failure)`. `_actionError` 필드와 라벨 갱신 코드 삭제 |
| `RecruitStartPopup` · `BreedingStartPopup` | 라벨 = `_actionError ?? 시작 막힘 사유`, 막히면 시작 버튼 `SetEnabled(false)` | 라벨 삭제 + `_actionError` 삭제. 시작 버튼 규칙 = §19.5.1 |

#### 19.5.1 시작 팝업의 시작 버튼 (사용자 2026-11-21)
- 막힘 사유 = 지금과 같은 함수: 영입 `RecruitStartPopup.StartBlocker`(`AcquisitionText.Of`로 문구) / 교배 `BreedingUiRules.StartBlockText`. 판정 순서·문구는 바꾸지 않는다.
- **버튼은 항상 클릭 가능**(`SetEnabled`를 쓰지 않음). 사유가 있으면 `Refresh`가 `.btn--blocked` 클래스를 붙이고, 없으면 뗀다. `.btn--blocked` 모양 = 기존 `.btn--primary:disabled`와 같게(흐린 배경 + `--color-ink-faint` 글자). 단 hover/active 변화는 없앤다(눌릴 것처럼 보이지 않게).
- **클릭 시** (`OnStartClicked`, 위에서부터):
  1. 막힘 사유를 **그 순간 다시 계산**(`Refresh` 때 값을 믿지 않음 — 지갑이 그새 바뀌었을 수 있음). 사유 있음 → `Toast(사유, Failure)`, `Start`를 부르지 않음, 팝업 유지.
  2. 사유 없음 → `Start` 호출. 실패 → `Toast(AcquisitionText.Of(outcome.Reason), Failure)` + 팝업 유지(이중 방어 경로). 성공 → 지금처럼 팝업 닫힘(토스트 없음 — 진행 중 카드가 결과).
- 막힌 버튼을 연타 → 같은 문구 → §19.4 규칙으로 쌓이지 않음.
- **보이는 것의 변화(의도)**: 팝업을 연 순간에는 사유 문구가 안 보이고 버튼이 흐린 것만 보인다. 교배의 부모 자격 사유("쿨다운 중", "최종 세대")는 부모 칸 카드의 회색 + 사유 라벨(acquisition §10.9)이 계속 보여 주므로 정보가 사라지지 않는다. 골드·에센스 부족은 가운데 비용 줄과 재화 바로 알 수 있다.
- 키보드/게임패드로 버튼에 포커스한 뒤 확인을 눌러도 같은 `ClickEvent` 경로라 같은 규칙.

- 지우는 것: 6개 UXML(`Formation` · `Gacha` · `Recruit` · `Breeding` · `RecruitStartPopup` · `BreedingStartPopup`)의 `status-label` 요소, `.formation-status` · `.gacha-status` · `.recruit-status` · `.recruit-screen-status` · `.breeding-status` USS 규칙(다른 곳에서 안 쓰면). 시작 팝업 가운데 칸이 라벨 높이만큼 줄어드는 것은 스모크에서 확인.
- `FormationScreen.StatusText` 테스트 시임 삭제 → 테스트는 `ToastLayer.LastAcceptedText`/`CurrentKind`로 확인.
- 실패 사유 문구는 그대로 `AcquisitionText.Of(reason)`.

### 19.6 라이프사이클 · 이벤트 · 통신 (Checklist §1~§3)
- **수명**: `UiRoot.EnsureBuilt`(첫 `Stack`/`Modal`/`Toast` 접근)에서 생성 → Scene 끝 `UiRoot.OnDestroy`에서 `DisposeAll`. Lobby·Match 각 Scene에 하나씩, Scene을 넘지 않음.
- **이벤트**: 발행·구독 없음. 시간은 `UiRoot.Update`가 `Advance`로 밀어 넣는다(`UiRoot`가 파괴되면 자연히 멈춤). UITK `RegisterCallback`·스케줄러 없음.
- **통신**: 화면 → `_args.Toast.Show(text, kind)` (직접 호출, 단방향). 토스트는 화면을 모름. §10 이벤트 표·§11 통신도에 추가할 항목 없음(호출만).

### 19.7 Mental Simulation (Checklist §4)
- 덱 편집 → 영웅 5명 배치 → 6번째를 리스트에서 드래그 → 놓음 → `LineupFullText` 실패 토스트. 아래 바 레이아웃 그대로. 바로 한 번 더 시도 → 같은 문구 → 대기열 없이 1.8초 리셋. ✅
- 저장 → "저장했습니다."(✔ 초록) → 0.5초 뒤 Esc → `OnBackRequested` → 화면 Pop → 로비에서 토스트가 마저 사라짐. ✅
  - "wait, Esc를 토스트가 먹나?" → 소비 안 함. 모달 없음 → 스택 처리. ✅
- 저장 실패 직후 0.3초 안에 저장 성공 → 실패 토스트 끝까지(2.1초) → 성공 토스트. 성공을 2초 늦게 보는 것은 대기열 선택의 대가(§19.1). ✅
- 미저장 상태로 탭 전환 → 확인 팝업(딤) 위에 직전 토스트가 보이고, 팝업 버튼 클릭이 토스트 아래에서도 됨. ✅
- 영입 팝업, 골드 부족 → 시작 버튼 흐림(`.btn--blocked`). 누름 → `Start` 안 부름 + "골드가 부족합니다" 토스트, 팝업 유지. 다른 화면에서 골드를 얻고 돌아옴 → `wallet.Changed` → `Refresh` → 흐림 해제 → 누름 → 시작. ✅
  - "wait, `Refresh` 뒤 지갑이 바뀌었는데 이벤트가 늦으면?" → 클릭 순간 사유를 다시 계산(§19.5.1 ①). ✅
- 교배 팝업, 부모 1명만 선택 → 버튼 흐림 → 누름 → 부모 미선택 사유 토스트. 부모 2 칸 클릭 → 컬렉션 pick → 선택 → 돌아옴 → 흐림 해제. ✅
- 영입 팝업, 막힘 없음 → 누름 → 그 사이 슬롯 상태가 바뀜(이중 방어 경로) → `Start` 실패 → 팝업 유지 + 실패 토스트. ✅
- 가챠 10연 → 티켓 부족 → 실패 토스트. 결과 화면은 안 뜸. ✅
- Match 전투 준비(Setup)에서 영웅을 모두 빼고 "전투 시작" → 실패 토스트(Match Scene의 `UiRoot`). TacticEdit(30초)에는 토스트를 띄우는 경로가 없다 — 추가·제거·리스트 드래그·저장이 모두 막힌 모드라서. ✅
  - "wait, Match Scene에도 토스트가 있나?" → `MatchEntry`가 `ui.Toast` 주입(Setup·TacticEdit 둘 다). ✅

### 19.8 단위 테스트 (EditMode, `ToastLayerTests` 신규 + 기존 수정)
- `ToastLayer`: 첫 Show 즉시 표시 · 1.8초 뒤 `IsVisible` false · 2.1초 뒤 `CurrentText` null · 대기열 순서 · 같은 문구 리셋(대기열 0) · 대기열 중간에 있는 문구 다시 Show → 무시 + 순서 불변 · A·B 번갈아 10번 → `PendingCount` 1(현재 A + 대기 B) · 같은 문구 다른 종류 = 별개 · 표시가 끝난 문구 다시 Show → 새로 뜸 · 서로 다른 문구 20개 → 20개 모두 순서대로(버림 없음) · 빈/공백 무시 · 긴 dt 1회 = 한 단계만 · `Advance(5f)` = 0.25초만 흐름(유지 중이면 계속 유지) · `DisposeAll` 멱등 + 이후 Show 정상 · 종류 클래스 토글(`.toast--success`/`--failure`).
- `FormationScreenTests`: `StatusText` 단언 6곳 → `toast.LastAcceptedText` + `CurrentKind`(저장 성공 = Success, 나머지 Failure).
- 획득: 가챠 실패 · 영입/브리딩 수령 실패 → 토스트 1건.
- 두 시작 팝업: 막힘 있음 → 버튼 `enabledSelf` true + `.btn--blocked` 붙음 · 누름 → `Start` 호출 0회 + 사유 토스트 · 막힘 해소(`wallet.Changed` / 부모 선택) → 클래스 떨어짐 · 막힘 없이 `Start` 실패 → 실패 토스트 + 팝업 유지 · 성공 → 팝업 닫힘 + 토스트 0건. 기존 "버튼 비활성" 단언(`BreedingUiTests` 등)은 이 규칙으로 교체.
- (EditMode 불가 → 스모크) 페이드 모양, 위치, 글리프, 실제 시간 흐름.

### 19.9 구현 · 스모크
- **슬라이스 1개(T1)**: `ToastLayer` + `UiRoot` + USS/토큰 + 6곳 이전 + 테스트. 잘 정해진 UI 작업이라 **Sonnet 구현 / Sonnet 리뷰** 제안.
- Editor 작업(사용자): 없음(UXML·카탈로그 칸 추가 없음). 단, ✔ 글리프가 없으면 아틀라스 추가.
- **Play Mode 스모크**: ① 편성 화면 저장 → 토스트 위치·모양·페이드, 아래 바가 안 밀림 ② 라인업 가득 연타 → 쌓이지 않음 ③ 빈 라인업으로 저장("1명 이상" 실패) 직후 영웅 배치 + 저장 성공 → 실패 토스트가 끝난 뒤 성공 토스트(대기열 순서) ④ ✔ 글리프 ⑤ 영입·교배 팝업: 막힌 버튼이 흐리게 보이고(hover 변화 없음) 누르면 사유 토스트, 라벨이 빠진 가운데 칸 모양 ⑥ Match 전투 준비(Setup)에서 영웅을 모두 빼고 "전투 시작" → 실패 토스트(Match Scene 주입 확인) ⑦ 토스트가 떠 있을 때 그 아래 필드 드래그 동작.

### 19.10 Spec 동기화 (같은 사이클)
- 이 문서 §2.1 구조도에 `#toast-layer` 추가 + `UiRoot` API에 `Toast`.
- `acquisition.md` §10 가챠(실패 → 상태 라벨) · 영입 시작 팝업("골드 부족 시 비활성 + 사유", "실패 시 팝업에 사유") · 교배 시작 팝업("부족 시 사유", "실패 = 팝업 유지 + 사유", "사유 표시 + 시작 비활성") · §16 테스트 표 영입 팝업 행("실패 → 팝업 유지 + 사유") 문장 → "막히면 버튼 흐림 + 누르면 사유 토스트, 시작 실패 = 토스트 + 팝업 유지"(이 문서 §19.5.1 참조).
- `ui-style-guide.md` §9 공용 팝업에 "토스트 = `ToastLayer.Show`, 구현됨".

### 19.11 Open Questions (Checklist §5)
**이번 단계 차단 항목: 없음** — §19.1 네 가지 확정으로 구현 착수 가능(GO 대기).
- ✅ 표시 시간 1.8초 + 페이드 0.3초 / 대기열 / 아이콘만 색 구분 / 6곳 전부 (사용자 2026-11-21).
- ✅ 시작 팝업 막힘 사유도 토스트 — 버튼 흐림 + 클릭 가능, 누르면 사유 토스트(§19.5.1, 사용자 2026-11-21). *기각: 라벨 유지(초안) — 라벨을 남기면 6곳 통일이 깨지고, 부모 자격 사유는 부모 칸이 이미 보여 줌.*
- ✅ 위치 `bottom: 300px` · 글자 22px · padding — Play Mode 확인(2026-11-24): 여러 화면에서 괜찮음. 현재 값 확정.
- ✅ 대기열 상한 없음 + 같은 문구·종류는 현재·대기열 통틀어 한 번만(사용자 2026-11-21). *기각: 상한 3 + 오래된 것 버림(초안) — 서버 알림·업적이 몰리면 알림이 사라짐.*
- ⏸ 대기열이 길 때 처리(빨리 넘기기·"외 N건" 묶기) — 다시 볼 시점 = v2 서버 알림·퀘스트/업적 도입 시(§18).
- ✅ ✔ 글리프 — 정상 표시(2026-11-23 스모크 확인).

---

## 구현 상태
- **명세**: v2(3D 편성 필드) 확정. 
- **S1 구현 완료**(2026-10-01, implementer/reviewer Opus — 리뷰 BLOCKER/HIGH 0, MED 1·LOW 1 반영: 단조 스탬프 / LoadAiData (SlotIndex,Id) 정렬). **S2 구현 완료**(2026-10-02, Sonnet — 리뷰 HIGH(UiRoot 상속) → sealed 분리 반영, CLI + Play Mode 스모크 통과). **S3 구현 완료**(2026-10-02). **S4-0 완료**(2026-10-06, 제네릭 데이터 조회). **S4 구현 완료**(2026-10-07, Opus 구현 / Sonnet 리뷰 4회 — 스모크 피드백으로 UE `match-ui` §12~§14 확정 결정 복원: 하단 가로 리스트·드래그 배치·실제 폰 미리보기·구역 밖 제거·컨텍스트 팝업·자동 선택 없음·머리 위 이름 라벨 / 신규: 겹침 방지·구역 밖 표시 / 번복: 재배치 Esc = 원위치. Play Mode 스모크 통과). **S5 구현 완료**(2026-10-08, UE 대조표 선행 → Opus 구현/리뷰(결정성 유지) — 전투 준비(Match 실제 맵·적 미리보기·탭 transient·전투 시작 게이트) + 작전 8행·▲▼ 복원 + 빈 슬롯 비활성(자동 켜짐/꺼짐) + 하단 리스트 직접 드래그 스크롤(마우스·터치) + `MatchEntry`/`MatchState.Formation`. Play Mode 스모크 통과). **S6 구현 완료**(2026-10-12, UE §14 대조표 선행 → Opus 구현 / Sonnet 리뷰(BLOCKER/HIGH 0, LOW 3 반영) — TacticEdit 30초(편집 즉시 반영·관전 카메라·HUD 카운트다운·`EndTacticEdit` 가드·생존 HeroView 선택) + MatchEnd 판정(정규화 HP %)·로비로 + `MatchHud` UI 이관 + HUD↔UITK 순서(UITK 위) + TMP 한글 fallback. Play Mode 스모크 통과). **8단계 메타 UI 완료.** 이전 메모: `DeckPresetData.TeamStance` 문자열 → `CombatStance` 파싱(Balanced fallback) 필요.
- **T1 공용 토스트 완료**(2026-11-23, §19) — Sonnet 구현 / Sonnet 리뷰(HIGH 1: 스케줄러 재개 dt → `UiRoot.Update` + 0.25초 상한으로 §19.4 먼저 개정 / MED 1: 획득 테스트 추가). EditMode 1245 중 실패 0. Play Mode 스모크 ①~⑧ 통과, 모양은 스모크 피드백으로 §19.3 개정(band 사각 판 + 종류색 왼쪽 띠).
- **마지막 업데이트**: 2026-11-23
