# 기술 아키텍처 (Unity)

> 기술 결정의 현재 상태(목표 아키텍처). 2026-09-08 Unreal → Unity 전환으로 전면 재작성.
> v1(MVP)은 2026-11-26에 끝났고, 이 문서의 시스템 대부분은 구현되어 있다. 단계별 구현 기록은 아래 "구현 상태" 참조. 타입 이름은 spec/코드와 같다.
> 결정 근거의 시간순 로그는 `decisions.md`(특히 2026-09-08 ADR 5건), 재활용/재작성 맵은 `migration/unreal-to-unity.md` 참조.

## 엔진 및 도구
- Unity 6 (`6000.3.23f1`), URP `17.3`
- Visual Studio Community 2026 (Rider 병행 가능)
- 언어: C# (게임플레이·시스템·UI). 게임플레이 비주얼 스크립팅 미사용
- 소스 컨트롤: Git + Git LFS
- 빌드: Unity 에디터 자동 컴파일(저장 시) + Player 빌드는 batchmode CLR

## 플랫폼
- **PC**: Windows(Steam) — 우선 개발
- **모바일**: iOS / Android — 핵심 시스템 검증 후
- UI/입력은 처음부터 모바일 호환(터치 친화, 세로/가로 고려)
- **매치 길이 5분 이내** 제약(모바일 세션 친화) — ADR 2026-05-14

## 어셈블리 구조 (asmdef)
> UE의 "모듈"(`Build.cs`) 대응. 도메인당 `.asmdef` 하나로 컴파일 격리 + 의존성 계층 강제 + 테스트성. `references`가 UE `PublicDependencyModuleNames` 대응.

- `FantasyManager.Data` — POCO 모델 + JSON DTO + `IGameDataProvider`(계약) + `SaveData` **(최하위, 의존 0)**
- `FantasyManager.Core` — 서비스 로케이터, `SaveService`, 로거, 데이터 provider (Data 참조, **인프라 전용·도메인 무참조**)
- `FantasyManager.Hero` — 영웅 런타임 컬렉션 서비스(`HeroCollection`/`HeroFactory`) (Data·Core 참조)
- `FantasyManager.Combat` — 결정성 시뮬, **`CombatRng`**, 스탯, 효과, AI evaluator · `Combat/Map/` 지형·경로(격자 A*·밀어내기, 맵 없거나 장애물 0이면 전부 건너뜀 — spec `map-terrain.md`, ADR 2026-11-27)
- `FantasyManager.Genetics` — 교배, 발현
- `FantasyManager.Meta` — 가챠, 영입, 교배 슬롯, 덱, 시즌
- `FantasyManager.UI` — uGUI HUD + UI Toolkit 메뉴
- `FantasyManager.Match` — 매치 씬 런타임(상태머신·틱펌프·`HeroView`·HP바·관전 카메라·어셈블러·HUD). Data·Core·Combat + `Unity.Cinemachine`·`Unity.TextMeshPro` 참조. Match를 참조하는 쪽 = UI·App(런타임) + Editor·Tests(2026-11-30 확인 — 처음 "어떤 asmdef도 Match 미참조"였던 문장을 실제에 맞춤) — 5단계 신규(ADR 2026-09-18) · `Map/` 맵 프리팹 표시 컴포넌트(`MapAuthoring`·`MapObstacle`, 데이터만 — 에디터 내보내기가 읽음, spec `map-terrain.md` §5.1) · 경유 지점 표시 `RouteOverlay`·`RouteLineView`·`WaypointMarkerView`·`BattleRouteView`·`RoutePathPreview`(M4, §7) · 가림 디더 `FadeOnOcclude`·`OcclusionFader`(렌더러 바운드 판정, M5b §9.2)
- `FantasyManager.App` — **컴포지션 루트**(`GameBootstrap`) — 영속 서비스 생성·주입 (Core+전 도메인 참조, **최상위**)
- `FantasyManager.Editor` — 에디터 툴, CSV→JSON 임포터 + 데이터 검증기 `DataValidation/` + 맵 저작 도구 `Map/`(프리팹 → `MapTable.json` 내보내기·맵 검사·격자 표시·회색 상자 생성·생성 데이터 검증 결과 파일과 빌드 직전 검사, spec `map-terrain.md` §5 · 장애물 프리팹 생성 `ObstaclePrefabBuilder`·로비 무대 배경 `BackdropBuilder`, M5b §9) (Editor asmdef). 참조: Data·Core·Combat·Genetics (enum 이름 검증용, ADR 2026-11-27) · Match·Addressables·Addressables.Editor (맵 컴포넌트·Addressable 주소 검사, 2026-11-30)
- `FantasyManager.Tests` — EditMode/PlayMode (Test Framework)
- 계층 원칙 (2026-09-11 정정): **`Data`가 최하위**(의존 0 — POCO/DTO/`IGameDataProvider`/`SaveData`). `Core` → `Data`. `Hero`/`UI`/`Meta`/`Combat`/`Genetics` → `Data`·`Core`. `UI`는 `Combat`/`Meta`/`Genetics`도 참조. 역방향/순환 금지. (이전 "`Core` 최하위"는 provider가 Data POCO 반환 → Core→Data 불가피라 모순 → Data 최하위로 정정. `CombatRng`는 전투 전용·클라·서버 공유 sim 계약이라 **Combat 소유**, Core/공용 아님 — `decisions.md` 2026-09-11 참조.)
- **컴포지션 루트 (2026-09-16 정정)**: 서비스 조립(`GameBootstrap`)은 **`App`(최상위)** — Core+전 도메인 참조로 `new`+주입. `Core`는 인프라만(도메인 무참조), 도메인 서비스는 각 도메인 asmdef(`HeroCollection`→`Hero`). 로케이터(`GameServices`)는 인터페이스만 보유, `Register`는 `InternalsVisibleTo`로 App만. 이전 "부트스트랩=Core"는 서비스가 Core로 쏠려 god-module 되는 구조라 App 최상위로 정정 (`decisions.md` 2026-09-16).

## 앱 프레임워크 (씬 매니저 + 영속 서비스)
> UE의 GameMode/GameState/PlayerController 분리 대신, **씬 스코프 매니저 MonoBehaviour + 부트스트랩 주입 영속 C# 서비스**. ADR 2026-09-08.

- **부트스트랩**: `GameBootstrap` (**`App` asmdef = 컴포지션 루트**, `RuntimeInitializeOnLoadMethod(BeforeSceneLoad)` static 클래스) — 영속 서비스 생성 + `GameServices` 로케이터에 등록. 씬을 넘어 유지(정적 서비스)
- **씬 구성**: `Lobby` / `Match` 2개 (DeckEdit 전용 씬 없음 — 덱 편집은 로비 안 "편성 무대", ADR 2026-09-30). 전환은 `SceneFlow`(Core, 동기 `LoadScene` v1 — 비동기/로딩화면은 Addressables 도입 시)
- **로비 매니저**: LobbyUI 오브젝트 = `UIDocument` + `UiRoot`(**sealed**, 레이어 3개(화면·모달·토스트 — `ToastLayer`, spec meta-ui §19)·테마·`ScreenStack`·정리 소유) + `LobbyEntry`(sealed, 첫 화면 push). 상속 대신 컴포넌트 분리 (ADR 2026-09-30, 2026-10-01 보강)
- **매치 매니저**: `MatchController` (Match 씬, **권한자**, 자체 시뮬 루프) — 매치 상태 머신 / 라운드 / 시뮬 호출 / 강제 종료. UE `AMatchGameMode` 대응
- **매치 상태**: `MatchState` (POCO/직렬화, `MatchController` 보유) — MatchPhase / CurrentRound / MatchElapsedTime / TacticEditElapsed / SpeedMultiplier / TeamA·B AccumulatedHP / Outcome. UE `AMatchGameState` 대응(단 v1은 로컬, 복제는 v2 Netcode)
- **편성 필드**: `FormationField`/`FormationPawn`/`FormationStage` (Match asmdef `Formation/`) — 3D 드래그 배치 컴포넌트 1벌을 **로비 임시 평지 무대**(덱 편집, 로딩 0)와 **Match 실제 맵**(전투 준비·TacticEdit)이 공유(상속 대신 구성). 배치는 sim 2D 저장, 높이는 `IGroundHeightSampler`로 배치 시 보정(v1 `FlatGround`). ADR 2026-09-30 · spec `meta-ui.md` §7
  - **상호작용(S4, ADR 2026-10-07)**: 포메이션 화면 = 3D 필드 + **하단 가로 보유 리스트**(위로 드래그 → 실제 폰 미리보기 → 놓은 자리 배치) + 폰 클릭 시 **컨텍스트 팝업**(역할·작전). 구역 밖/리스트 위 드롭 = 제외, 겹침은 놓을 때 가장 가까운 빈 자리(`Formation_MinSpacing`), 재배치 Esc = 원위치. 머리 위 이름 라벨 = 화면 좌표 UITK 레이어. 순수 로직 분리: `FormationMath`(레이·좌표·구역·비겹침) / `PressTracker`(필드 클릭 vs 드래그) / `ListDragGesture`(리스트 드래그 판정) / `PopupPlacement`(팝업 뒤집기·clamp) / `FormationDraft`(편집 데이터) · 경유 지점 편집(M4): 팝업 `경로 찍기`·`지우기`, 표식 끌기, 표식 옆 `×`, 찍기 모드 안내 = `field-hint`(`WaypointPickMode`). 카메라 = `StageFraming`(경기장 전체 고정 시점, UI 띠 제외, ADR 2026-11-30)
- **관전 카메라**: `SpectatorCamera` (Cinemachine) — 자동전투 관전. UE `AMatchSpectatorPawn` 대응
- **영웅 표현**: `HeroView` (GameObject 프리팹 + MonoBehaviour) — 매치 중 시각. 시뮬 상태(`HeroCombatant`, POCO)와 **분리**. UE `AHeroPawn` 대응
- **입력**: 씬별 입력 핸들러 + Input System `InputActionAsset`. UE `PlayerController` + Enhanced Input 대응

## 영속 서비스 (부트스트랩 생성, 씬 초월)
> UE `UGameInstanceSubsystem` 대응. `GameServices`(정적 로케이터 또는 경량 DI)로 접근. 정적 게임 데이터는 `IGameDataProvider` 통해서만.

- **`IGameDataProvider`** — 정적 게임 데이터 단일 책임 (ADR 2026-09-08). UE `UGameDataSubsystem` 대응
  - 구현: `BundledJsonProvider`(v1, StreamingAssets JSON) / `ServerJsonProvider`(v2, HTTP JSON). 게임 로직은 인터페이스 + POCO만 의존 → v1→v2 전환 = 구현체 교체
  - 조회 API (**제네릭, 2026-10-06 S4-0, ADR**): `GetRows<T>()`(테이블 전체·파일 순서) / `GetById<T>(int)` / `GetByKey<T>(string)` — DTO 마커 `ITableRow`/`IIntKeyedRow`/`IStringKeyedRow`로 키 타입이 행 타입에 묶여 컴파일 타임 검사. 특수 조회만 개별 유지: `GetConstant<T>`, `GetDefaultTactics(classId)`, `GetMatchReward(mode, outcome)`, `GetGachaBannerChars(bannerId)`. 중복/빈 키 = 비치명(첫 행 유지 + Error + `IsLoaded=false`)
  - CSV(원천) → JSON(런타임/전송) → POCO. 상세는 "정적 데이터"
- **`GeneticsService`** — 교배/발현 (서버 권한 마인드셋). UE `UGeneticsSubsystem`
  - `BreedChild(p1, p2, seed, now)` — 시드 RNG 결정성
  - `ExpressPersonality` / `ExpressBasicSkill` — 가중 추첨 (Dominant=3 / Recessive=1)
  - 돌연변이 후처리 (TotalCount ≥ 8, MutationRate × count, cap 2%)
  - **7단계 구현**: `BreedingService.BreedChild`는 Genetics의 **순수 static 함수**(부수효과 0, ADR 2026-09-29). 자원 차감·양친 쿨다운·슬롯·컬렉션 등록·저장 = `BreedingSlotService`(Meta, 9단계 A4) — UE `CanBreed/RequestBreed/ClaimChild` 오케스트레이션 이관
- **`PlayerWallet`** (`Meta`, `IPlayerWallet`@Data 구현) — 재화 지갑. UE `UPlayerInfoSubsystem`의 재화 부분. **2026-10-13 구현** (9단계 A1, spec `acquisition.md` §4)
  - Gold / Gem / Ticket / **Essence(다종 — `EssenceTypeTable` 키, ADR 2026-10-12)**. `CurrencyId(Type, EssenceKey)` 식별
  - `TrySpend`(전부 성공 또는 전부 실패) / `Add` / `CanAfford` + `Changed(CurrencyId)` 이벤트(값이 바뀐 재화마다). **저장 안 함** — 오케스트레이션 연산이 끝에서 1회 `Save()`
  - `SaveData.Wallet` 기여(에센스 = 키·값 리스트, 테이블에 없는 키 보존). 초기 지급 = Constant `Player_Initial_*`, 에센스 테이블 누락 시 전체 보류
  - UserId/Nickname은 지갑 밖 — `SaveData.UserId` 유지(PlayerInfo 승격은 v2 계정 시점)
- **`IClock`** (`Core`: `SystemClock` / `OffsetClock`) — 획득 서비스 공용 시간 주입. **2026-10-13 구현**. 부트스트랩이 `OffsetClock(SystemClock)` 등록 → `DebugAcquisition`(Editor)이 시계를 앞당겨 슬롯·쿨다운 대기 없이 검증. 오프셋 비영속
- **`HeroCollection`** (`Hero` asmdef, `IHeroCollection`@Data 구현) — 영웅 인스턴스 컬렉션. UE `UHeroCollectionSubsystem`. **2026-09-16 구현** (spec `hero-data-model.md`)
  - 런타임 `Dictionary<string, HeroInfo>`(HeroId=string, 원시타입 직접 직렬화 ADR 2026-09-16). `Get/Add(중복 거부)/Remove/GetAll/GetByCharacterId` + `Changed` 이벤트. `SaveData.Heroes`(List) 기여, JSON 저장. 1세대 생성 헬퍼 `HeroFactory.CreateFirstGen`
  - **순서 계약(8단계)**: `GetAll`/`GetByCharacterId`/저장 = `AcquiredAtTicks`(Add 시 엄격 단조 스탬프) → `HeroId` 동률. Dictionary 나열 순서 비의존
  - **세이브 미러(2026-10-13, 9단계 A2 수정)**: `Add/Remove` 성공 시 `SaveData.Heroes`를 즉시 갱신 → 어느 서비스가 `SaveService.Save()`를 부르든 영웅 포함(이전엔 `Save()`만 동기화해 획득 영웅 누락, ADR 2026-10-13)
  - **배지(2026-10-13, 9단계 A3)**: `HeroInfo.Badges` 비트 플래그(`HeroBadge`) — `ClearBadge(badge)` / `ClearBadge(heroId, badge)` / `CountWithBadge(badge)`, 배지마다 해제 기준 별도. NEW = 획득 시 부여, 상세 열면 해제(ADR 2026-10-13)
> **9단계 획득 서비스 공통 (spec `acquisition.md`, A2~A4 예정)**: 영입·브리딩 슬롯은 공용 `TimedSlotData`(Data) + `SlotTimer`(Meta) 위에 구현. 스킵 통일 = `ceil(남은 h) × 시간당 젬` → 즉시 완료 **+ 바로 수령**. 추첨 = Meta 소유 `MetaRng` + 정수 `WeightedPick`, 시드·시계 주입. 모든 연산 = 검증 → 계산 → 커밋 → `Save()` 1회. 시작 버튼 = 첫 빈 슬롯 자동 배정. 아래 UE 설명은 원천 참조용 — 세부는 spec 우선.
- **`BreedingSlotService`** (`Meta`, `IBreedingSlots`@Data 구현) — 시간 진행 교배 슬롯. UE `UBreedingSlotSubsystem`. **2026-10-13 구현**(A4): `Start(slot, p1, p2)` → `BreedChild`(순수) 오케스트레이션(자원·양친 쿨다운·슬롯·저장 1회, 커밋 예외 안전) · `BreedingDataValidator` · 화면 = `BreedingSlotCard`(공용 `TimedSlotRowView` 동작 + 전용 템플릿) + 교배 편성 팝업 + 컬렉션 pick 모드 + `BreedingResultScreen`(가계도 전면, ADR 2026-10-13)
  - `BreedingSlot[]` (크기 Constant `Breeding_Slot_Count`, 잠정 3). `StartBreedingInSlot/ClaimChild/SpeedUpSlot`
  - 진행 시간 = 양친 세대별 시간 합산(1G=1h, 2G=2h, 3G=4h, 2h~8h). JSON 저장(재시작 후 진행 유지 — 저장된 종료 시각 vs 현재 시각 비교)
- **`GachaService`** (`Meta`, `IGachaService`@Data 구현) — 가챠 + 천장. UE `UGachaSubsystem`. **2026-10-13 구현**(A2): 천장 대상 없으면 폴백 + 보장 소모 + 매번 Error, 부팅 시 `GachaDataValidator`(Data) 실행. 데이터 검증은 임포트·배포 게이트 테스트와 공유
  - `PullGacha(bannerId, count)` — 캐릭터별 직접 확률 1단 추첨 + 천장(60 SSR / 120 rate-up, 배너 공유 카운터) + 10뽑 SR 보장. 티켓 소모 + `HeroFactory.CreateFirstGen`(Hero asmdef) → 컬렉션. Pity/RateUp 카운터 저장
- **`RecruitService`** (`Meta`, `IRecruitService`@Data 구현) — 태그 기반 시간제 영입 (공용 시간 슬롯). UE `URecruitSlotSubsystem`. **2026-10-13 구현**(A3): `Start(slot, tags)` · 시작 시점 결과 확정 · `RecruitDataValidator` · 화면 = 슬롯 카드(`TimedSlotRowView`, 브리딩 공용) + 빈 슬롯 모집 팝업
  - `StartRecruit(slotIndex, tagIds)` — 태그 편향 단일 추첨 → 등급 편향 랜덤 대기시간(RecruitTimeTable). `ClaimRecruit`, `SpeedUpSlot`(Gem). 저장
- **`DeckPresetService`** (`Meta`, `IDeckPresets`@Data 구현) — 덱 프리셋 슬롯. **2026-10-01 구현** (spec `meta-ui.md` §3)
  - 3슬롯(Constant `Deck_MaxPresets`) — 라인업(HeroId) + 2D 배치 + 역할 3축 + 작전 슬롯 + 팀 전술 2칸(기동·운영) 통째. `Get/IsValid/Save/SetLastUsed` + `Changed`. **Get/Save 깊은 복사**(편집 draft ↔ 저장본 분리). `SaveData.DeckPresets` 기여
  - 덱 편집은 로비 안에서 끝나므로 씬 경계 진입 인자 불필요(UE `PendingEditIndex` 폐기)
- **`SceneFlow`** (`Core`) — 씬 전환 + 씬 경계 전달. **2026-10-01 구현**
  - `LoadLobby()` / `LoadMatch(MatchRequest{PresetIndex, MatchSeed})` / `ConsumePendingMatch()`(1회성). v1 Lobby→Match 핸드오프 담당 — `MatchService`(매칭/보상 오케스트레이션)는 v2 매칭 서버 시점
- **`SeasonService`** (`Meta`, `ISeason`@Data 구현) — 시즌/랭크포인트. UE `USeasonSubsystem`. **2026-10-15 구현** (10단계 R1, spec `rewards-season.md` §4)
  - SeasonId(v1 = 1) / RP(시작 1000, 하한 0) + SeasonId 불일치 시 리셋. `ApplyDelta`는 **저장하지 않음**(정산·부트스트랩이 저장). 시즌 시작 시각 = 첫 실행 시 세이브에 고정, 길이 `Season_Length_Weeks`. v1 만료 = 표시만(롤오버·종료 보상 v2)
- **`MatchSettlementService`** (`Meta`, `IMatchSettlement`@Data 구현) — 매치 정산. UE `UMatchSubsystem::HandleMatchEnded` 대체. **2026-10-15 구현** (10단계 R1, spec §5)
  - `MatchVerdict` 판정 → `RankPointFormula`(정규화 비율 차 + 전멸 ±2, ADR 2026-10-14) → `MatchRewardTable`(AsyncPvP, `EssenceKey`) → 지갑·RP → `Save()` 1회. 부팅 시 `RewardDataValidator`. `RewardTuning` 공유
- **`IAssetService`** (Core, 구현 `AddressablesAssetService`) — 구 `AssetPreloadService` 계획(UE `UAssetPreloadSubsystem`)을 구체화. **2026-10-22 구현**(Addressables 2.9.1, ADR 2026-10-22)
  - `Load<T>` / `TryGet` / `Preload`, 같은 key는 핸들 하나 공유, 실패 = null + key당 Warn 1회(재시도 가능), v1 영구 보유, `WaitForCompletion` 금지. 영웅 비주얼은 부팅 시 `HeroVisualPreload`(Match)가 카탈로그 전체를 프리로드(spec `hero-visuals.md` §4.1)
- **`MatchService`** — 매치 외부 오케스트레이션. UE `UMatchSubsystem`
  - `RequestMatchmaking(mode)` / `StartMatch(params)` / `HandleMatchEnded(result)` / `IsInMatch`
  - v1 stub: `Stub_RequestMatchmakingServer`(즉시 더미 상대) / `Stub_FetchDefenderSetup`(빈 setup). v2 HTTP/매칭 서버로 교체
  - 매치 진입: PreloadHeroes → `LoadSceneAsync(Match)`. 종료: 보상 정산(`PlayerInfoService`) → `LoadSceneAsync(Lobby)`

## 매치 라이프사이클
> `FantasyManager.Match` 씬 + `FantasyManager.Combat`(시뮬). **5단계 구현 완료(2026-09-18, spec `match-flow.md`).** UE `Match/` 대응.

- **`MatchController`** (Match 씬, MonoBehaviour) — 상태머신 + 고정 dt 틱펌프
  - 상태 `MatchState` (**v1**: Booting / Formation(전투 준비, 8단계 S5) / RoundInProgress / RoundEnd / TacticEdit(30s `Match_TacticEdit_Seconds`, 8단계 S6) / MatchEnd). 밴픽·방어자노출·보상 단계는 v2/10단계
  - **고정 dt 틱펌프**(§전투 시뮬): `_accumulator += Time.deltaTime × _speed`, `while(≥ tickInterval) Tick()`. **배속(1x/2x/4x)은 프레임당 Tick 수만 변경 — dt 불변 → 1x·4x 결과 동일**(UE 2026-07-06 배속 결정성 버그 회피, Play Mode 검증). `_maxTicksPerFrame` death-spiral 가드
  - **다중 라운드**: 같은 `HeroCombatant` 재사용, 라운드마다 `CombatRng.ForRound(seed, i)` + 새 `CombatSimulation`. **HP·사망·위치 이어서 누적**(위치 리셋 없음, spec §5.2). 전멸 or 마지막 라운드 → MatchEnd
  - `SetSpeed(int)` — HUD 배속 순환버튼(1→2→4→1). `RoundEnd`/`TacticEdit`는 실시간 딜레이(view-only `[SerializeField]`)
- **매치 진입 (8단계 S5)**: 로비 → `SceneFlow.LoadMatch({PresetIndex, MatchSeed})` → `MatchLauncher`가 요청 소비(없으면 디버그 합성) → `MatchState.Formation` + 편성 무대 → `MatchEntry`가 전투 준비 화면 push → "전투 시작" → `StartBattle`(게이트 + 조립 선시도) → HeroView/HP바 spawn → `MatchController.Begin`. `DebugStarterTeam`이 컬렉션 빈 경우 스타터 지급(가챠=9단계 전 임시). `_debugAutoStart` = 편성 생략 디버그 경로
- **팀 어셈블**: `MatchAssembler`(순수 static, locator-free) — TeamA = **라인업 draft 기반 `Build(lineup)`**(8단계 S1 — 위치/작전/역할 override, PlayerZone clamp) 또는 기존 `Build` = `LineupDefaults.AutoFill`(획득순 앞 5명, 결과 동일), TeamB=`EnemyPreset` `seed%count` 선택(빈 슬롯 skip / 미로드 시 미러 fallback). 적 선택 = 공개 `PickEnemyPreset(seed)`(미리보기와 실제가 같은 함수)
- **시각 결합 = `ISimObserver` 콜백**(ADR 2026-09-18): sim이 `OnAttackResolved`/`OnHeroDied` 발행 → `MatchViewObserver` → `HeroView.ShowHit`/`PlayDeath`. 연속 상태(Position/CurrentHp)는 `HeroView`가 공유 참조에서 매 프레임 폴링 렌더. **C# 이벤트/폴링 결합 배제**(라이프사이클 버그 회피)
- **시각 노드**: `HeroView`(캡슐 플레이스홀더 + Facing 보간 + 사망 hide) / `HpBarView`(월드스페이스 uGUI 빌보드) / `SpectatorCameraRig`(Cinemachine Group Framing, 영웅 전원 TargetGroup 자동 프레이밍 + 접근 한계·줌 토글, ADR 2026-11-02) / **UI asmdef** `MatchHud`(라운드/타이머·작전 카운트다운/상태 + 배속 + MatchEnd 판정(`MatchVerdict` 정규화 HP %)·로비로 — 8단계 S6 이관) / **경직·공격 모션 (2026-11-10, combat-baseline §12·§13)**: `HitStunWatcher`(HeroView가 `HitStunSerial` 폴링 → `HeroModel.PlayStunHit`) + `AttackMotionSettings`(정적 View 튜닝 — 공격 꼬리 걷기 블렌드(C)·보호 비율·피격 배속, Play 진입 시 기본값 리셋, Editor에서는 `DebugMatch` Inspector로 변경)
- **라운드 사이 편집 (8단계 S6)**: `MatchEntry`가 TacticEdit에서 `FormationScreen(TacticEdit)` push(편성 카메라 전체 시점으로 전환 — `FormationStage.ActivateCameraOnly`, 화면 닫힐 때 복귀, ADR 2026-11-30, 생존 HeroView = 선택 전용 토큰 `FormationStage.AttachLiveTokens`) → draft 변경마다 `MatchController.ApplyPlayerTactics` → 순수 `MatchAssembler.ApplyTactics`(조립과 같은 해석, Team0만, Team0Tactics 교체·리더 유지) → 다음 라운드 sim이 읽음. 종료 = `EndTacticEdit`(상태 가드, 준비 완료·만료 공용). ADR 2026-10-12
- **매치 종료·정산 (10단계, spec `rewards-season.md`)**: 마지막 라운드/전멸 → `MatchController`가 MatchEnd 전이 직전에 `IMatchSettlement.Settle` **1회**(로비 경유 매치만 — 직접 Play = 테스트 실행, 정산 없음; `Begin` 상태 가드로 재정산 불가) → `MatchStatsCollector`(`CompositeSimObserver`로 view 관찰자와 합성, 표시 전용) 스냅샷 → `SetState(MatchEnd)` → `MatchEntry`가 UITK `MatchResultScreen` push(판정·점수·통계·보상, [로비로]/[한번 더]). uGUI MatchEnd 패널 폐기(ADR 2026-10-14)

## 전투 시뮬레이션 (순수 C# 결정성, ADR 2026-09-08)
> `FantasyManager.Combat`. **GAS 없음.** POCO 시뮬 + 시각 분리. UE §3 Combat 대응. 알고리즘은 `specs/_archive/combat-*`에서 이식.
> **4단계 코어(2026-09-17) + 5단계 관측 훅(2026-09-18) 구현 완료**(spec `combat-sim-core.md`·`match-flow.md`): 아래 `SimVec2`/`CombatStats`/`AttackResult`/`CombatMath`/`HeroCombatant`(코어 필드)/`CombatantFactory`(+`CreateFromCharacter`)/`CombatSimulation`(+`ISimObserver`·`Result`)/`RoundResult` 실재. AI·효과·`TacticSlots`/`HeroRole`/`CurrentTarget`은 6단계 계획. **시각 링크는 미채택**(`ISimObserver`로 디커플).

- **`CombatSimulation`** (4단계 구현) — 고정 dt 틱루프, **단일 라운드** 진행기
  - 생성자 `(IReadOnlyList<HeroCombatant>, CombatRng, tickInterval, roundLength, ISimObserver observer=null)`(**5단계 observer 추가**); `Tick()`(1틱, 종료여부 반환)/`RunToEnd()`/`Elapsed` + **`Result`**(종료 후 `RoundResult`, 5단계). `MatchController`가 프레임 delta만큼 `Tick()` 펌핑 — **다중 라운드·HP 누적 구현됨**(§매치 라이프사이클). `observer=null`이면 순수 헤드리스(서버 재시뮬)
  - **시뮬 틱 30Hz(33.3ms) 고정**(ConstantTable `Combat_SimTickRate_Hz`). 배속(5단계)은 프레임당 `Tick()` 호출수만 늘림 → dt 동일 → 결과 동일 (UE 배속 결정성 버그 근본 회피)
  - **속도기반 순차 즉시적용**(ADR 2026-09-17): 처리순서 = MoveSpeed 내림차순(같은 속도: 팀 간 라운드별 교대 동전 `tieFirstTeam`, 팀 안 `TeamSlot` — ADR 2026-11-20, spec §6.8 진영 공정성). 스냅샷 동시는 대안 기록(spec §6.7)
  - 종료: 한쪽 전멸(즉시) 또는 시간만료 → `RoundResult`. 종료 Elapsed는 `[roundLength, roundLength+tickInterval)` 오버슈트
  - **임시 최근접 타겟팅**(사거리 밖 직선 접근 / 사거리 안 기본공격) — 3계층 AI(6단계) 진입 훅. 도트 누적기(0.5s)·`ICombatEffect`는 스킬 도입 시(계획)
- **`HeroCombatant`** (POCO, 영웅당 1개) — 매치 중 시뮬 상태
  - 4단계 코어 필드: `HeroId`/`TeamId`/`ClassId`/`DisplayName`/`CombatStats Stats`(불변)/`float CurrentHp`/`SimVec2 Position`/`float AttackCooldownRemaining`. `IsAlive`/`ApplyDamage(dmg)`(0 클램프)
  - 6단계 3계층 AI 확장(구현됨, `docs/specs/combat-ai.md`): `TacticSlot[] TacticSlots`/`HeroRoleAssignment Role`(조립 시 세팅, enum 캐시) + AI 런타임 `CurrentTarget`/`RedecideBehavior` + 카운트다운 타이머 `AttackCooldownRemaining`/`AttackedRecency`/`KilledRecency`/`MoveLockRemaining`(+`LastAttackedBy`/`LastKilledBy`/`ReactionLockedTarget` — 표적 사망까지 고정, View 전용 `IsBackpedaling`; 2026-11-09 combat-baseline) → `TickTimers(dt)`(4개 일괄 −dt, 사망 개체도 감소)/`ResetRoundAiState()`. 피격 경직 `HitStunRemaining`은 `TickTimers`가 아니라 그 영웅의 이동 단계 뒤 `TickHitStun(dt)`로 감소(맞은 틱도 항상 차단), View 전용 `HitStunSerial`/`HitStunDuration`(2026-11-10 combat-baseline §12). **시각 링크(`HeroView View`/`OnDeath`)는 미채택** — sim은 시각을 모르고 `ISimObserver`로만 통지(디커플, ADR 2026-09-18)
  - UE `AHeroPawn`의 로직 부분 대응(시각은 `HeroView`로 분리)
- **`CombatStats`** (readonly struct, 매치 중 불변) — MaxHp/Attack/Defense/**MoveSpeed**/AttackRange/EvadeChance/CritChance/CritMultiplier/AttackCooldown. 런타임 HP는 `HeroCombatant.CurrentHp`(상한 `Stats.MaxHp`). UE `UHeroAttributeSet` 대응(GAS 어트리뷰트 → 순수 struct)
- **`CombatMath`** (static) — 기본 공격 순수 함수
  - `ComputeAttackResult(in atk, in tgt, ref CombatRng rng)` → **`AttackResult`**{Evaded/Critical/Damage}. UE `ComputeAttackResultRaw` 직접 이식. 롤순서 고정 = 회피(Target)→크리(Instigator)→분산(결정성 계약)
  - 공식: `max(Attack − Defense×0.5, 1) × (Crit ? CritMul : 1) × Variance(±10%)`, 회피 우선(회피 시 이후 draw 미소비)
- **`SimVec2`** (struct, 4단계) — 엔진비의존 2D 좌표/방향. **분기비교=제곱거리**(`SqrDistance`, sqrt 회피 = 서버 재시뮬 대비, ADR 2026-09-17). `MoveTowards`(직선 접근)
- **`CombatantFactory`** (static, 4단계) — `CharacterData`+`HeroClassData` → `CombatStats`/`HeroCombatant`. `IGameDataProvider` 인자 주입(locator-free). 클래스 미스 시 인라인 fallback(회피/크리 0, 사거리 400)
- **`RoundResult`** (struct, 4단계) + `RoundEndReason`{TimeExpired/TeamWiped} — 라운드 종료 결과(사유/Elapsed/틱수/팀별 생존 HP합; 승부·승점 정식은 10단계)
- **스킬 (`Combat/Skills/`, K1 2026-10-29, spec `skills.md`)** — 계획했던 `ICombatEffect`/`StatusFlags`를 대체. `SkillCatalog`(`SkillTable` → `SkillDef`/`SkillEffectDef`, 매치당 1개) · `HeroCombatant.Skills`(고정 2칸 `SkillState[]`: 유전/클래스, 인덱스 = 우선순위) · 상태 효과 = `HeroCombatant` partial의 `List<StatusEffect>`(정수 틱 지속, 개수 제한 없음) · `SkillTargeting`/`SkillExecutor`(효과 부품 6종) · 투사체 스킬 = `SimProjectile` 확장(도착 시 항상 폭발). 관찰 = `ISkillObserver`(`ISimObserver`와 별개, sim ctor에서 1회 캐스트 — 미구현 관찰자도 동작). 스킬 없는 영웅은 기존과 비트 동일
- **스킬 연출 (`Match`, K3 2026-11-02, spec `skills.md` §13)** — `MatchViewObserver`가 `ISkillObserver`를 뷰로 라우팅(읽기 전용). `DamageNumberGate`가 `OnDamageTaken`과 원 이벤트를 짝지어 이벤트 1건당 숫자 1개 · `FloatingTextPool`/`FloatingTextRules`(떠다니는 글자) · `PlaceholderVfxPool`/`PlaceholderVfx`(자리 표시 VFX) · `StatusVfxView`(상태 오라, `HeroView.LateUpdate`가 상태로 맞춤, ADR 2026-11-02) · `HeroModel` 런타임 AOC(스킬 2칸, 영웅당 최대 1개) · `SkillVisualCatalog`(Addressable, 주소 `SkillVisualCatalog`, 부팅 프리로드).
- **`CombatRng`** — 결정성 RNG (xorshift, 시드=`MatchSeed`). **모든 매치 난수 이 헬퍼 경유.** `UnityEngine.Random`/`System.Random` 금지. UE `FCombatRng` 대응
- **`Combat/Tactics/`** (2026-11-13) — 팀 전술 2칸: 규칙 `TeamTacticRules`(순수 정적 — 피해 배율·이속/공격 간격/스킬 쿨 배율·후퇴 판정), 수치 `TeamTacticTuning`(ConstantTable, 조립 때 1회 해석), 팀 단위 조립 데이터 `TeamTactics`(기동·운영·리더 ID·임시 여부). `MatchSetup` → 라운드마다 `CombatSimulation` 생성자가 적용. 난수 없음. 피해 배율 = **주는 항은 합, 받는 항은 곱**(2026-11-25 ADR "피해 공식"). spec `team-tactics.md`
- **`Combat/Leader/`** (2026-11-25) — 덱 리더 효과: 규칙 `LeaderRules`(순수 정적), 해석 `LeaderTraitDef`·`LeaderTraitCatalog`(조립 때 1회), 관찰 `ILeaderObserver`(기여 집계·발동 순간). 피해 항은 `TeamTacticRules.DamageMul`의 같은 공식에 들어간다. 30초 창 리더 교체 = `MatchController`. spec `deck-leader.md`
- **사망 처리**(5단계): `HeroCombatant.CurrentHp ≤ 0` → `IsAlive=false`(sim 처리·타겟에서 제외) + `ISimObserver.OnHeroDied` → `MatchViewObserver` → `HeroView.PlayDeath`. 매치 종료까지 영구(부활 예외). 전멸 시 매치 즉시 종료. (`StatusFlags`는 6단계 계획)

## 3계층 AI (utility 합산, 코드 기반 v1)
> `FantasyManager.Combat` evaluator (static/POCO). UE §4~§6 대응. `specs/_archive/combat-*`에서 이식.

- **`BehaviorEvaluator`** — `Evaluate(combatant, ctx) → CombatAction`. 3계층 utility 합산 + `WeightedPick`(최고 단일 선택 X — 단조로움 방지)
- **`TacticEvaluator`** (작전 슬롯, §5) — 조건/액션 csv 기반. ConditionId=0 = always-true
- **`HeroRoleEvaluator`** (역할 3축, §6) — Position(HoldLine/Advance/Flank/Retreat/Roam) / Target(Nearest/LowestHP/HighestHP/HighestThreat) / Reaction(Independent/Protector/Assistant/Avenger/Opportunist). Retreat stable zone 0.95~1.00, Reaction Lock 1.0s
- **`ReactionEvaluator`** — `IsRecentlyAttacked/IsRecentlyKilled` (5초 timeout)
- **v2**: 데이터 주도 AI 그래프(Unity Behavior 또는 커스텀)로 리팩터, 역할별 자산. utility 계산 로직 재사용

## 로그
> UE 로그 카테고리 → C# 로거 래퍼 카테고리. `Log.Combat/Match/Genetics/Hero/General(...)`. 조건부 컴파일로 verbose 게이트. raw `Debug.Log` 남발 금지.
- General / Genetics / Hero / Combat / Match

## 디버그 / 치트
> UE `UGeneticsCheatManager`(UFUNCTION Exec) → **디버그 콘솔 명령** 또는 에디터 디버그 메뉴(`[MenuItem]`) + 개발 빌드 전용 in-game 콘솔.
- 명령: AddGold/AddEssence/SetGold/FinishSlotNow/DumpSlots/BreedHero/ExpressPersonality/DumpHeroPool/ForceMutation/EndMatchNow/AddHero/AddStarterTeam/AddRankPoint
- v1: 개발 빌드에서만 활성(`Debug.isDebugBuild` / define 심볼)

## 정적 분석 & 코드 품질
> UE clang-format/tidy + reviewer + UHT → Unity 대응. CLAUDE.md "정적 분석" 참조.
- `.editorconfig`(포맷 + 분석기 심각도) / Roslyn `Microsoft.Unity.Analyzers` / `unity-csharp-reviewer` 서브에이전트(TODO) / C# 컴파일러(UHT 대체)

## 입력
- **시스템**: Unity Input System (`InputActionAsset`) — 레거시 Input Manager 아님. UE Enhanced Input 대응
- **액션 맵**: 씬/상태별 (Lobby / Match 관전 / TacticEdit 등). UE Mapping Context 대응
- **터치**: 모바일 호환 처음부터 고려

## UI (uGUI + UI Toolkit 하이브리드, ADR 2026-09-08)
> UE UMG+CommonUI 대응. 상세 컨벤션은 CLAUDE.md "UI Conventions".
- **uGUI**: 매치 HUD(`MatchHUD`) + 폰 위 HP바(`HeroHealthBar`, **프리팹**·빌보드, `HpBarView`가 구동). 월드스페이스 우위 (HP바 저작 방식 = ADR 2026-09-10)
- **UI Toolkit(UXML/USS)**: 데이터 주도 메뉴 — 로비/컬렉션/덱빌딩/가챠/영입/브리딩/재화바. `ui-mockup-v1.html` + `ui-style-guide.md` 팔레트를 USS로 이식
- **로직/레이아웃 분리**: UI 로직 = C# 컨트롤러(`*Controller`/`*View`), 레이아웃 = UXML/USS(텍스트) 또는 uGUI 프리팹
- **바인딩 = 라이프사이클 짝** (`OnEnable↔OnDisable` / `AttachToPanel↔DetachFromPanel`, `-=` 후 `+=`) — UE 2026-07-24 재활용 위젯 버그의 Unity판 방지
- **화면 스택/라우팅**: 씬당 UIDocument 1개 + C# `ScreenStack`(`ScreenController` 생성자↔`Dispose` 구독 쌍, 모달 레이어, 뒤로가기=Pop, **오버레이 push** = 아래 화면 유지 + 딤 다이얼로그) + UXML 참조는 `UiScreenCatalog`(SO 1개). ADR 2026-09-30 · spec `meta-ui.md` §2
- **시각 언어 = 플랫 스포티(FM)** (ADR 2026-10-19 · `ui-style-guide.md` §5·§7a): 색은 `Theme.uss` 토큰이 단일 출처(잉크 띠 계열 포함), 공용 부품은 `Components.uss`, 화면 전용 스킨만 그 UXML의 `<Style>`로 따로 둠(예: `LobbySkin.uss`, `.lobby-root` 한정).
- **UI 에셋 = Claude가 쓰는 SVG**: Unity 6.3 내장 모듈이 `.svg`를 UI Toolkit Vector Image로 가져옴(패키지 불필요). 사선·칩 모양은 **흰색 한 장 + `-unity-background-image-tint-color`**, 9-slice는 쓰는 높이에 맞춰 그리고 USS `-unity-slice-*`로 자름. 위치 `Assets/_Project/UI/Sprites/{Common,LobbyFlat,Acquisition}/`. uGUI(HUD)는 SVG를 못 쓰므로 단색 Image + `white_square.png`.
- **글꼴**: UI Toolkit = TextCore Font Asset(`… SDF`), TMP(HUD) = 별도 `… TMP SDF`. Noto Sans KR Regular/Black + Barlow Condensed Bold.
- ⚠️ USS는 지원하지 않는 선택자 하나(`+`·`~`·`:nth-child`·`::`)로 **시트 전체가 무효**가 됨 → 적용 후 Editor 로그 확인(CLAUDE.md).

## 정적 데이터
> UE `Content/Data/` csv + UDataTable → **CSV 원천 → JSON 런타임 → POCO** (ADR 2026-09-08). 상세는 `migration/unreal-to-unity.md`.
- **파이프라인**: `Assets/_Project/Data/*.csv`(사람 편집) → CSV→JSON 임포터(Editor) → `StreamingAssets/GameData/{Table}.json`(테이블당 1파일, `{rows:[]}` 래퍼) → `BundledJsonProvider.LoadAll()` → POCO(DTO) → `IGameDataProvider`
- **v1 구현 완료 (2026-09-15, spec `static-data-pipeline.md`)**: DTO 17종(Data, engine-agnostic) + `CsvToJsonImporter`(메뉴 트리거, quote 인식 파서 + 검증 + UE종속필드 reshape) + `BundledJsonProvider`(**Core** — `Log` 의존, `GetConstant<T>` + 리치 getter 19). JSON=`JsonUtility`(ADR 2026-09-14). UE 종속 필드는 변환기에서 reshape(FLinearColor→hex / 에셋경로→키 / GameplayTag→id).
- **v2**: 동일 JSON 스키마를 서버가 서빙(`ServerJsonProvider`). 스키마 = 클라 DTO = 서버 계약 공유
- **21개 테이블** (2026-11-25 기준, 아래는 대표 표만 — 스키마·잠정값 재활용):
  - `CharacterTable` — 1세대 영웅 카탈로그(외형/스탯/기본 발현형 + ClassId + Grade). RowKey int
  - `PersonalityDominanceTable` / `SkillBasicDominanceTable` — 인자 dominance
  - `LeaderTraitTable` — 리더 자질(리더 효과 종류·Param1~3·dominance). 필수 표 (deck-leader §3.1, 2026-11-25)
  - `ConstantTable` — 공용 상수(교배 비용/시간, 슬롯 수, 초기값, Match/Season 키). Key=문자열(의미 있는 키)
  - `HeroClassTable` — 5 클래스 정의(AttackRange/Evade/Crit/CritMul + ClassColor/ClassIcon)
  - `TacticConditionTable` / `TacticActionTable` / `DefaultTacticTable` — §5 작전 슬롯
  - `DefaultHeroRoleTable` — §6 클래스 → 3축 역할 매핑
  - `MatchRewardTable` — PvPMode × Outcome 매치 보상
  - `SeasonRewardTable` — 시즌 보상 티어
  - `EnemyPresetTable` — 데이터 드리븐 TeamB preset
- **에디터 검증**: 필요 시 검증용 ScriptableObject를 *선택적으로* 굽거나 디버그 뷰어(게임 로직은 SO 의존 안 함)

## 세이브 / 영속 데이터
- **v1 로컬**: JSON 직렬화 → `Application.persistentDataPath` (`SaveService` + `SaveData` POCO). UE SaveGame 대응
  - 단일 슬롯. 여러 서비스(PlayerInfo/HeroCollection/BreedingSlot/RecruitSlot/DeckPreset/Season/Gacha)가 하나의 `SaveData`에 자기 필드 기여
  - 저장 시점: 가챠/교배 시작·수령, 자원 변경, 앱 종료
  - **schema 2 (2026-11-25, 덱 리더)**: `SchemaVersion < 2` 세이브는 `save.v1.bak`으로 복사한 뒤 새 세이브로 초기화(클로즈드 테스트라 이전 마이그레이션 없음, ADR 2026-11-25)
- **v2 백엔드**: 서버측 영속(비동기 PvP 위해). JSON DTO 그대로 HTTP wrapper로 교체(Server-Auth 호환)

## 클래스 시스템
> `Data/HeroClassData.cs` + `HeroClassTable.csv` (5 row). UE §7 대응.
- **`HeroClassData`** (POCO) — ClassId(string 키) / DisplayName / BaseAttackRange / BaseEvadeChance / BaseCritChance / BaseCritMultiplier / BaseClassId / TierLevel(승급 v2 자리)
- **5 클래스 잠정값**: Warrior 200/0/5/1.5 · Rogue 150/5/15/1.5 · Archer 700/5/10/1.5 · Mage 800/0/10/1.5 · Healer 500/0/5/2.0
- `IGameDataProvider.GetByKey<HeroClassData>(classId)` 컬럼 조회(클래스 목록 = `GetRows<HeroClassData>()`). `InitializeForMatch`에서 AttackRange 적용 + 클래스 태그
- 미스율 → 회피율(EvadeChance만). `CombatRng.RollEvade`

## 네트워킹
- **모드**: PvP — 비동기 + 동기 목표 (ADR 2026-05-14)
- **권한 모델**: Server-Authoritative — 영웅 생성/유전/교배/전투 판정 서버 권한 (ADR 2026-05-15). v1은 클라 단독(서버 마인드셋 코딩)
- **전송 전략**:
  - 비동기 PvP: HTTP API + JSON (`UnityWebRequest`) — 상대 덱/전술 받아 클라 시뮬
  - 동기 PvP(v2): **Netcode for GameObjects**(또는 대안) — UE Replication 대응. 도입 시 장단점 먼저(CLAUDE.md 룰)
- **결정성/검증**: 시드 기반 RNG(`CombatRng`), 고정 timestep 시뮬 → 동일 입력=동일 결과 → 서버 재시뮬 검증. `UnityEngine.Random`/`System.Random` 금지
- **직렬화**: 데이터 모델은 엔진 무관 POCO → JSON(비동기) / v2 Netcode 직렬화 둘 다 대응
- **매칭/데디서버**: 선택 미정(동기 PvP 시점 결정)

## AI 시각화 — 애니메이션 + 프로젝타일
> UE combat-visuals(AnimBP+Montage) → Unity Animator. **순수 코스메틱** — 시뮬 상태 읽기만, 데미지/RNG/HP/쿨다운 미접촉.
- **Animator Controller**: 로코모션 상태머신(Idle↔Move = `IsMoving`, Any→Die = `IsDead`) + 공격 = 트리거/애니 재생. UE AnimBP Template 대응(캐릭터별 override controller)
- **상태 소스 = 시뮬**: `HeroCombatant`가 `HeroView`에 이동/사망/공격 코스메틱 신호 push
- **투사체**: `CombatProjectile` (콜리전/데미지 없음, Update 이동, 경량 호밍, 배속 스케일). Archer/Mage만 지정. 매치 종료 시 일괄 정리
- **자산**: 스켈레톤별 애니메이션 클립. placeholder(에셋스토어) 축/스케일 불일치는 Transform 보정 — v2 정식 자산에서 해소

## 사용 중인 패키지
- URP 17.3 / Input System 1.20 / uGUI 2.0 / UI Toolkit(uielements) / AI Navigation 2.0.14(v2 NavMesh) / Cinemachine 3.1.7 / Test Framework 1.6 / Timeline / ProBuilder / Vector Graphics(SVG)
- **도입 예정**: Addressables(비동기 로딩), Newtonsoft JSON(스키마 복잡 시 — 기본은 내장 `JsonUtility`), Netcode(v2 동기 PvP)

## 폴더 컨벤션
표준 레이아웃은 `CLAUDE.md`의 "Folder Structure" 참조.

## 빌드 및 실행
`CLAUDE.md`의 "Build Commands" 참조. (에디터 저장 시 자동 컴파일 / 테스트·Player 빌드는 batchmode CLI)

## 구현 상태
- **2026-09-08**: 문서 재작성 완료(ADR 5건 + 마이그레이션 + CLAUDE.md + 이 문서). Unity 코드 미구현.
- **2026-09-14**: **재구현 1단계 "프로젝트 기반" 구현·검증 완료**(spec `docs/specs/project-foundation.md`) — asmdef 8 도메인(Data 최하위→Core→도메인) + `GameBootstrap`/`GameServices`(정적 로케이터·단일 `BeforeSceneLoad`) + `CombatRng`(Combat 소유) + `IGameDataProvider` 골격+`StubGameDataProvider` + `SaveService`/`SaveData` + `Log`(2계층). EditMode 10종 + Play Mode 스모크 통과. 계층/CombatRng 소유는 ADR 2026-09-11. **다음 = migration §7 2단계 "정적 데이터 파이프라인"**(CSV→JSON→POCO + `BundledJsonProvider` 실구현).
- **2026-09-15**: **재구현 2단계 "정적 데이터 파이프라인" 구현·검증 완료**(spec `docs/specs/static-data-pipeline.md`) — DTO 17종(Data) + `IGameDataProvider` 리치 getter 19 + `BundledJsonProvider`(Core, Stub 교체) + Editor 변환기 4파일. csv 17 → JSON 17(`StreamingAssets/GameData/`). JSON=`JsonUtility`(ADR 2026-09-14). EditMode 23종 + Play Mode 스모크 통과. **다음 = migration §7 3단계 "영웅 데이터 모델"**.
- **2026-09-16**: **재구현 3단계 "영웅 데이터 모델" 구현·커밋 완료**(spec `docs/specs/hero-data-model.md`, 커밋 `bde0d35`) — 데이터 POCO 5종(원시타입 직접 직렬화) + `IHeroCollection`(Data) + `HeroCollection`/`HeroFactory`(신설 `Hero` asmdef) + `SaveData.Heroes`/`UserId`. 구조 정비: `App` asmdef(꼭대기 컴포지션 루트)로 `GameBootstrap` 이동. ADR 2건. EditMode 35종 + Play Mode 스모크 통과. **다음 = migration §7 4단계 "전투 시뮬 코어"**.
- **2026-09-17**: **재구현 4단계 "전투 시뮬 코어" 구현·검증 완료**(spec `docs/specs/combat-sim-core.md`) — 순수 C# 결정성 코어 8종(`SimVec2`/`CombatStats`/`AttackResult`/`CombatMath`/`HeroCombatant`/`CombatantFactory`/`CombatSimulation`/`RoundResult`), 전 코드 **UnityEngine-free**(서버 재시뮬 계약). 속도기반 순차 즉시적용(스냅샷 동시는 대안 기록) + 롤순서 고정 + 제곱거리 분기 + sim-tick 쿨다운. ADR 2건(2026-09-17). ConstantTable `Combat_SimTickRate_Hz=30`. EditMode 신규 14종 → 전체 49/49 통과(헤드리스 CLI). 임시 최근접 타겟팅(3계층 AI=6단계), DoT/스킬 미구현(소스 없음). **다음 = migration §7 5단계 "매치 흐름"**(Scene 상태머신 + `HeroView` + 프리팹 HP바 + 관전 카메라 + `Tick()` 펌핑 + 다중 라운드 HP 누적).
- **2026-10-01**: **8단계 "메타 UI" S1/6 구현·검증**(spec `meta-ui.md`) — 프리셋(`DeckPresetService`@Meta)/`SceneFlow`(Core)/`AcquiredAtTicks` 결정적 순서/`MatchAssembler.Build(lineup)`+`PickEnemyPreset`/`CombatantFactory.ResolveTacticSlots·ResolveRole`/`SimWorld` 역변환+높이 seam. EditMode CLI 전건 통과. **다음 = S2 UITK 기반 + 로비**.
- **2026-10-02**: **8단계 S2/6 구현·검증** — UITK 기반(Theme/Components USS, `ScreenController`/`ScreenStack`/`ModalLayer`/`ConfirmPopup`, `UiScreenCatalog` SO, `UiRoot` sealed 컴포넌트) + 로비(`LobbyEntry`/`LobbyScreen`) + Lobby 씬(Build index 0). CLI + Play Mode 스모크 통과. **다음 = S3 컬렉션 + 영웅 상세**.
- **2026-10-02**: **8단계 S3/6** — 컬렉션(행 단위 가상화 카드 그리드 + 필터/정렬 `CollectionQuery`) + 영웅 상세(오버레이 팝업). Play Mode 스모크 통과. **다음 = S4 3D 편성 필드 + 덱 편집**.
- **2026-10-06**: **S4-0** — 정적 데이터 조회 제네릭 3종(`GetRows<T>/GetById<T>/GetByKey<T>`) 일괄 이전(ADR).
- **2026-10-07**: **8단계 S4/6** — 3D 편성 필드(로비 무대) + 포메이션 화면 DeckEdit(하단 리스트 드래그 배치·컨텍스트 팝업·프리셋 탭·저장). UE 확정 결정 복원(ADR 2026-10-07). Play Mode 스모크 통과. **다음 = S5 전투 준비 + 핸드오프**.
- **2026-10-08**: **8단계 S5/6** — 로비→매치 핸드오프 완성: `MatchState.Formation` → 전투 준비(Match 실제 맵·적 미리보기·탭 transient) → `MatchLauncher.StartBattle`(`BattleStartGate`, 조립 선시도) → 전투. `MatchEntry`(UI)가 상태 폴링으로 화면 push/pop. 작전 슬롯 8행·▲▼, 빈 슬롯 비활성, 하단 리스트 직접 드래그 스크롤(ADR 2026-10-08). **다음 = S6 TacticEdit + HUD**.
- **2026-10-12**: **8단계 S6/6 — 8단계 완료** — TacticEdit 30초(편집 즉시 반영, 관전 카메라, HUD 카운트다운, `EndTacticEdit` 가드) + MatchEnd 판정·로비로 + `MatchHud` UI asmdef 이관. **다음 = 9단계 획득**.
- **2026-10-13**: **9단계 A1/4(기반) 구현·검증**(spec `acquisition.md`) — `PlayerWallet`(Meta, 에센스 다종) + `IClock`/`OffsetClock`(Core) + `MetaRng`/`WeightedPick`/`SlotTimer`/`AcquisitionTuning` + 세이브 섹션 4개 + `CurrencyBar`/로비 재화 칩 + `DebugAcquisition`. asmdef Meta += Hero·Genetics. 등급 단일 출처 = `CharacterTable.Grade`. CLI 전건 + Play Mode 스모크 통과. **다음 = A2 가챠**.
- **2026-10-13**: **9단계 A2/4(가챠) 구현·검증** — `GachaService` + 소환/결과 화면(`AcquireResultScreen` 영입 공용, `CollectionCardBinder` 분리) + `GachaDataValidator`. `HeroCollection` 세이브 즉시 미러로 획득 영웅 누락 수정. CLI 전건 + Play Mode 스모크 통과. **다음 = A3 영입**.
- **2026-10-13**: **9단계 A3/4(영입) 구현·검증** — `RecruitService` + `RecruitDataValidator` + 영입 화면(슬롯 카드 + 모집 팝업, 스모크 피드백 2회 개정) + 영웅 NEW 배지(`HeroBadge`). 수령·뽑기 커밋 예외 안전. CLI 전건 + Play Mode 스모크 통과. **다음 = A4 브리딩**.
- **2026-10-13**: **9단계 A4/4(브리딩) 구현·검증 — 9단계 완료** — `BreedingSlotService` + `BreedingDataValidator` + 브리딩 화면/편성 팝업/컬렉션 pick 모드/`BreedingResultScreen` + `HeroDetailSections` 추출. 슬롯 카드 = 공용 동작 + 화면별 템플릿. CLI 전건 + Play Mode 스모크 통과. **다음 = 10단계 보상/시즌**.
- **2026-10-20**: **UI 플랫 스포티 리스킨(전 화면) + A5 영입 결과 리빌** — Theme 토큰·공용 부품·SVG 에셋·글꼴 2종 추가, 로비~매치 결과 전 화면 적용, 매치 HUD는 빌드 시트(사용자 수작업). `RecruitResultScreen`(acquisition §10.4a) + `HeroDetailSections.BuildPool` 공유. EditMode + Play Mode 통과.
